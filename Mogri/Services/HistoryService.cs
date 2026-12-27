using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LiteDB;
using Mogri.Helpers;
using Mogri.Interfaces.Services;
using Mogri.Models;
using Microsoft.Maui.Storage;

namespace Mogri.Services;

/// <summary>
/// Stores and reconciles generation history metadata in a synchronized LiteDB database.
/// </summary>
public class HistoryService : IHistoryService, IDisposable
{
    private readonly string _dbPath;
    private readonly string? _cacheDirectory;
    private readonly IFileService _fileService;
    private readonly SemaphoreSlim _dbLock = new(1, 1);
    private readonly SemaphoreSlim _initLock = new(1, 1);
    private LiteDatabase? _database;
    private bool _indexesEnsured;
    private volatile bool _hasReconciled;
    private int _hasPendingChanges;
    private const string CollectionName = "history";

    public HistoryService(IFileService fileService, string? dbPath = null, string? cacheDirectory = null)
    {
        _dbPath = dbPath ?? Path.Combine(FileSystem.AppDataDirectory, "history.db");
        _cacheDirectory = cacheDirectory;
        _fileService = fileService;
    }

    private LiteDatabase getDatabaseLocked()
    {
        return _database ??= new LiteDatabase(_dbPath, LiteDbMapperFactory.CreateHistoryMapper());
    }

    private ILiteCollection<HistoryEntity> getCollectionLocked(LiteDatabase db)
    {
        var col = db.GetCollection<HistoryEntity>(CollectionName);
        if (!_indexesEnsured)
        {
            col.DropIndex(nameof(HistoryEntity.UserPrompt));
            col.EnsureIndex(x => x.ImageFileName);
            col.EnsureIndex(x => x.CreatedAt);
            col.EnsureIndex(x => x.IsHidden);
            _indexesEnsured = true;
        }

        return col;
    }

    private async Task<T> executeWithDbLockAsync<T>(Func<LiteDatabase, T> operation)
    {
        await _dbLock.WaitAsync().ConfigureAwait(false);
        try
        {
            return await Task.Run(() => operation(getDatabaseLocked())).ConfigureAwait(false);
        }
        finally
        {
            _dbLock.Release();
        }
    }

    private async Task executeWithDbLockAsync(Action<LiteDatabase> operation)
    {
        await _dbLock.WaitAsync().ConfigureAwait(false);
        try
        {
            await Task.Run(() => operation(getDatabaseLocked())).ConfigureAwait(false);
        }
        finally
        {
            _dbLock.Release();
        }
    }

    public async Task<bool> InitializeAsync()
    {
        await _initLock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_hasReconciled)
            {
                return Interlocked.Exchange(ref _hasPendingChanges, 0) != 0;
            }

            // Phase 0: Scan cache directory outside the DB lock.
            var (cacheDir, diskFilesMap, jpegThumbnails, legacyPngThumbnails) = await Task.Run(() =>
            {
                var resolvedCacheDir = _cacheDirectory ?? FileSystem.CacheDirectory;
                if (!Directory.Exists(resolvedCacheDir))
                {
                    return (
                        resolvedCacheDir,
                        (Dictionary<string, FileInfo>?)null,
                        new HashSet<string>(StringComparer.Ordinal),
                        new HashSet<string>(StringComparer.Ordinal));
                }

                var filesMap = new Dictionary<string, FileInfo>(StringComparer.Ordinal);
                var jpegThumbs = new HashSet<string>(StringComparer.Ordinal);
                var legacyThumbs = new HashSet<string>(StringComparer.Ordinal);

                foreach (var filePath in Directory.EnumerateFiles(resolvedCacheDir))
                {
                    var fileName = Path.GetFileName(filePath);
                    if (fileName.StartsWith(Constants.ThumbnailPrefix, StringComparison.Ordinal))
                    {
                        if (fileName.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase))
                        {
                            jpegThumbs.Add(fileName);
                        }
                        else if (fileName.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                        {
                            legacyThumbs.Add(fileName);
                        }

                        continue;
                    }

                    if (fileName.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                    {
                        filesMap[fileName] = new FileInfo(filePath);
                    }
                }

                return (resolvedCacheDir, filesMap, jpegThumbs, legacyThumbs);
            }).ConfigureAwait(false);

            if (diskFilesMap == null)
            {
                _hasReconciled = true;
                return Interlocked.Exchange(ref _hasPendingChanges, 0) != 0;
            }

            // Phase 1: Reconcile, deduplicate, migrate relative filenames, and prune inside DB lock.
            var (hasChanges, missingFiles) = await executeWithDbLockAsync(db =>
            {
                var col = getCollectionLocked(db);
                var rawRows = db.GetCollection(CollectionName)
                    .Query()
                    .Select("{ _id: $._id, ImageFileName: $.ImageFileName, ThumbnailFileName: $.ThumbnailFileName, IsHidden: $.IsHidden }")
                    .ToList();

                var toRemove = new List<ObjectId>();
                var toMigrate = new List<(ObjectId Id, string ImageFileName, string ThumbnailFileName, bool IsHidden)>();
                var knownFileNames = new HashSet<string>(StringComparer.Ordinal);
                var groupedRows = new Dictionary<string, List<(ObjectId Id, string ImageFileName, string ThumbnailFileName, bool IsHidden)>>(StringComparer.Ordinal);

                foreach (var row in rawRows)
                {
                    if (!row.TryGetValue("_id", out var idValue) || idValue.IsNull)
                    {
                        continue;
                    }

                    var id = idValue.AsObjectId;
                    var rawImageFileName = row.TryGetValue(nameof(HistoryEntity.ImageFileName), out var imageValue) && imageValue.IsString
                        ? imageValue.AsString
                        : string.Empty;
                    var rawThumbnailFileName = row.TryGetValue(nameof(HistoryEntity.ThumbnailFileName), out var thumbnailValue) && thumbnailValue.IsString
                        ? thumbnailValue.AsString
                        : string.Empty;
                    var isHidden = row.TryGetValue(nameof(HistoryEntity.IsHidden), out var hiddenValue) && hiddenValue.IsBoolean && hiddenValue.AsBoolean;

                    var normalizedName = Path.GetFileName(rawImageFileName);
                    if (string.IsNullOrWhiteSpace(normalizedName))
                    {
                        toRemove.Add(id);
                        continue;
                    }

                    if (!groupedRows.TryGetValue(normalizedName, out var group))
                    {
                        group = new List<(ObjectId, string, string, bool)>();
                        groupedRows[normalizedName] = group;
                    }

                    group.Add((id, rawImageFileName, rawThumbnailFileName, isHidden));
                }

                foreach (var kvp in groupedRows)
                {
                    var normalizedName = kvp.Key;
                    var group = kvp.Value;

                    if (!diskFilesMap.ContainsKey(normalizedName))
                    {
                        foreach (var entry in group)
                        {
                            toRemove.Add(entry.Id);
                        }
                        continue;
                    }

                    knownFileNames.Add(normalizedName);
                    // Fail closed: if any duplicate entry was hidden in Vault, keep it hidden.
                    var effectiveIsHidden = group.Any(entry => entry.IsHidden);
                    var expectedThumbnailName = resolveExpectedThumbnailFileName(normalizedName, jpegThumbnails, legacyPngThumbnails);

                    var survivor = group
                        .OrderByDescending(entry => entry.IsHidden)
                        .ThenByDescending(entry => string.Equals(entry.ImageFileName, normalizedName, StringComparison.Ordinal))
                        .First();

                    foreach (var entry in group)
                    {
                        if (entry.Id != survivor.Id)
                        {
                            toRemove.Add(entry.Id);
                        }
                    }

                    if (!string.Equals(survivor.ImageFileName, normalizedName, StringComparison.Ordinal) ||
                        !string.Equals(survivor.ThumbnailFileName, expectedThumbnailName, StringComparison.Ordinal) ||
                        survivor.IsHidden != effectiveIsHidden)
                    {
                        toMigrate.Add((survivor.Id, normalizedName, expectedThumbnailName, effectiveIsHidden));
                    }
                }

                var phaseChanges = false;
                if (toRemove.Count > 0 || toMigrate.Count > 0)
                {
                    db.BeginTrans();
                    try
                    {
                        foreach (var id in toRemove)
                        {
                            col.Delete(id);
                        }

                        foreach (var migration in toMigrate)
                        {
                            var storedItem = col.FindById(migration.Id);
                            if (storedItem == null)
                            {
                                continue;
                            }

                            storedItem.ImageFileName = migration.ImageFileName;
                            storedItem.ThumbnailFileName = migration.ThumbnailFileName;
                            storedItem.IsHidden = migration.IsHidden;
                            col.Update(storedItem);
                        }

                        db.Commit();
                        phaseChanges = true;
                    }
                    catch
                    {
                        db.Rollback();
                        throw;
                    }
                }

                var filesToRead = diskFilesMap
                    .Where(kvp => !knownFileNames.Contains(kvp.Key))
                    .ToList();

                return (phaseChanges, filesToRead);
            }).ConfigureAwait(false);

            // Phase 2: Read PNG metadata outside the DB lock.
            var newEntities = new List<HistoryEntity>();
            foreach (var kvp in missingFiles)
            {
                var fileName = kvp.Key;
                var fileInfo = kvp.Value;

                try
                {
                    var positive = string.Empty;
                    var negative = string.Empty;

                    var settings = await PngMetadataHelper.ReadSettingsAsync(fileInfo.FullName).ConfigureAwait(false);
                    if (settings != null)
                    {
                        positive = settings.Prompt;
                        negative = settings.NegativePrompt;
                    }

                    newEntities.Add(new HistoryEntity
                    {
                        Id = ObjectId.NewObjectId(),
                        ImageFileName = fileName,
                        ThumbnailFileName = resolveExpectedThumbnailFileName(fileName, jpegThumbnails, legacyPngThumbnails),
                        UserPrompt = positive,
                        NegativePrompt = negative,
                        CreatedAt = fileInfo.CreationTime
                    });
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Failed to process history file {fileInfo.FullName}: {ex}");
                }
            }

            // Phase 3: Insert new entities inside DB lock, skipping any deleted or inserted concurrently.
            if (newEntities.Count > 0)
            {
                var insertedAny = await executeWithDbLockAsync(db =>
                {
                    var col = getCollectionLocked(db);
                    var entitiesToInsert = newEntities
                        .Where(entity => File.Exists(Path.Combine(cacheDir, entity.ImageFileName)) &&
                                         !col.Exists(x => x.ImageFileName == entity.ImageFileName))
                        .ToList();

                    if (entitiesToInsert.Count == 0)
                    {
                        return false;
                    }

                    db.BeginTrans();
                    try
                    {
                        col.InsertBulk(entitiesToInsert);
                        db.Commit();
                        return true;
                    }
                    catch
                    {
                        db.Rollback();
                        throw;
                    }
                }).ConfigureAwait(false);

                hasChanges |= insertedAny;
            }

            _hasReconciled = true;
            return hasChanges || (Interlocked.Exchange(ref _hasPendingChanges, 0) != 0);
        }
        finally
        {
            _initLock.Release();
        }
    }

    public async Task AddItemAsync(HistoryEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);

        var normalizedImageName = Path.GetFileName(entity.ImageFileName);
        if (string.IsNullOrWhiteSpace(normalizedImageName))
        {
            return;
        }

        var normalizedThumbnailName = string.IsNullOrWhiteSpace(entity.ThumbnailFileName)
            ? HistoryThumbnailHelper.GetJpegThumbnailFileName(normalizedImageName)
            : Path.GetFileName(entity.ThumbnailFileName);

        var inserted = await executeWithDbLockAsync(db =>
        {
            var col = getCollectionLocked(db);
            if (col.Exists(x => x.ImageFileName == normalizedImageName))
            {
                return false;
            }

            col.Insert(new HistoryEntity
            {
                Id = entity.Id ?? ObjectId.NewObjectId(),
                ImageFileName = normalizedImageName,
                ThumbnailFileName = normalizedThumbnailName,
                UserPrompt = entity.UserPrompt ?? string.Empty,
                NegativePrompt = entity.NegativePrompt ?? string.Empty,
                CreatedAt = entity.CreatedAt == default ? DateTime.Now : entity.CreatedAt,
                IsHidden = entity.IsHidden
            });
            return true;
        }).ConfigureAwait(false);

        if (inserted)
        {
            Interlocked.Exchange(ref _hasPendingChanges, 1);
        }
    }

    private static string resolveExpectedThumbnailFileName(
        string normalizedImageName,
        HashSet<string> jpegThumbnails,
        HashSet<string> legacyPngThumbnails)
    {
        var jpegThumbnailName = HistoryThumbnailHelper.GetJpegThumbnailFileName(normalizedImageName);
        if (jpegThumbnails.Contains(jpegThumbnailName))
        {
            return jpegThumbnailName;
        }

        var legacyPngThumbnailName = HistoryThumbnailHelper.GetLegacyPngThumbnailFileName(normalizedImageName);
        if (legacyPngThumbnails.Contains(legacyPngThumbnailName))
        {
            return legacyPngThumbnailName;
        }

        return jpegThumbnailName;
    }

    public Task<IEnumerable<HistoryEntity>> SearchAsync(string query, int skip, int take, bool isHidden = false)
    {
        return executeWithDbLockAsync(db =>
        {
            var col = getCollectionLocked(db);
            IEnumerable<HistoryEntity> result;
            var hiddenFilter = CreateHiddenFilter(isHidden);

            if (string.IsNullOrWhiteSpace(query))
            {
                result = col.Query()
                    .Where(hiddenFilter)
                    .OrderByDescending(x => x.CreatedAt)
                    .Skip(skip)
                    .Limit(take)
                    .ToEnumerable();
            }
            else
            {
                var lowerQuery = query.ToLower();
                bool isExact = false;
                var cleanQuery = lowerQuery;

                if (lowerQuery.Length > 2 && ((lowerQuery.StartsWith("\"") && lowerQuery.EndsWith("\"")) || (lowerQuery.StartsWith("'") && lowerQuery.EndsWith("'"))))
                {
                    isExact = true;
                    cleanQuery = lowerQuery.Substring(1, lowerQuery.Length - 2);
                }

                // Fetch all matching records to sort them by relevance in memory
                var candidates = col.Query()
                    .Where(hiddenFilter)
                    .Where(x => (x.UserPrompt != null && x.UserPrompt.ToLower().Contains(cleanQuery)) ||
                                (x.NegativePrompt != null && x.NegativePrompt.ToLower().Contains(cleanQuery)))
                    .ToEnumerable();

                if (isExact)
                {
                    candidates = candidates.Where(x => IsWholeWordMatch(x.UserPrompt ?? string.Empty, cleanQuery) || IsWholeWordMatch(x.NegativePrompt ?? string.Empty, cleanQuery));
                }

                result = candidates
                    .Select(x =>
                    {
                        var score1 = GetStringScore(x.UserPrompt ?? string.Empty, cleanQuery);
                        var score2 = GetStringScore(x.NegativePrompt ?? string.Empty, cleanQuery);
                        var finalScore = Math.Min(score1, score2);
                        return (Item: x, Score: finalScore);
                    })
                    .OrderBy(x => x.Score)
                    .ThenByDescending(x => x.Item.CreatedAt)
                    .Skip(skip)
                    .Take(take) // Using Take instead of Limit for IEnumerable
                    .Select(x => x.Item);
            }

            // Materialize list while holding DB lock
            return (IEnumerable<HistoryEntity>)result.ToList();
        });
    }

    private static BsonExpression CreateHiddenFilter(bool isHidden)
    {
        var fieldName = nameof(HistoryEntity.IsHidden);
        var predicate = isHidden
            ? $"$.{fieldName} = true"
            : $"$.{fieldName} = false OR IS_NULL($.{fieldName})";

        return BsonExpression.Create(predicate);
    }

    public Task SetItemsHiddenAsync(IEnumerable<HistoryEntity> items, bool isHidden)
    {
        if (items is null)
        {
            return Task.CompletedTask;
        }

        var itemList = items.Where(item => item?.Id is not null).ToList();
        if (itemList.Count == 0)
        {
            return Task.CompletedTask;
        }

        return executeWithDbLockAsync(db =>
        {
            var col = getCollectionLocked(db);
            var updatedItems = new List<HistoryEntity>();

            db.BeginTrans();
            try
            {
                foreach (var item in itemList)
                {
                    var storedItem = col.FindById(item.Id);
                    if (storedItem is null)
                    {
                        continue;
                    }

                    storedItem.IsHidden = isHidden;
                    col.Update(storedItem);
                    updatedItems.Add(item);
                }

                db.Commit();
            }
            catch
            {
                db.Rollback();
                throw;
            }

            foreach (var item in updatedItems)
            {
                item.IsHidden = isHidden;
            }
        });
    }

    public async Task DeleteItemsAsync(IEnumerable<HistoryEntity> items)
    {
        if (items is null)
        {
            return;
        }

        var itemList = items.Where(item => item is not null).ToList();
        if (itemList.Count == 0)
        {
            return;
        }

        // Delete files first outside DB lock
        foreach (var item in itemList)
        {
            if (_fileService != null)
            {
                if (!string.IsNullOrWhiteSpace(item.ImageFileName))
                {
                    await _fileService.DeleteFileFromInternalStorageAsync(item.ImageFileName).ConfigureAwait(false);
                }

                if (!string.IsNullOrWhiteSpace(item.ThumbnailFileName))
                {
                    await _fileService.DeleteFileFromInternalStorageAsync(item.ThumbnailFileName).ConfigureAwait(false);
                }

                if (!string.IsNullOrWhiteSpace(item.ImageFileName))
                {
                    var jpegThumbnail = HistoryThumbnailHelper.GetJpegThumbnailFileName(item.ImageFileName);
                    if (!string.IsNullOrWhiteSpace(jpegThumbnail) &&
                        !string.Equals(jpegThumbnail, Path.GetFileName(item.ThumbnailFileName), StringComparison.OrdinalIgnoreCase) &&
                        await _fileService.FileExistsInInternalStorageAsync(jpegThumbnail).ConfigureAwait(false))
                    {
                        await _fileService.DeleteFileFromInternalStorageAsync(jpegThumbnail).ConfigureAwait(false);
                    }

                    var legacyPngThumbnail = HistoryThumbnailHelper.GetLegacyPngThumbnailFileName(item.ImageFileName);
                    if (!string.IsNullOrWhiteSpace(legacyPngThumbnail) &&
                        !string.Equals(legacyPngThumbnail, Path.GetFileName(item.ThumbnailFileName), StringComparison.OrdinalIgnoreCase) &&
                        await _fileService.FileExistsInInternalStorageAsync(legacyPngThumbnail).ConfigureAwait(false))
                    {
                        await _fileService.DeleteFileFromInternalStorageAsync(legacyPngThumbnail).ConfigureAwait(false);
                    }
                }
            }
        }

        // Then delete from DB inside a single transaction
        await executeWithDbLockAsync(db =>
        {
            var col = getCollectionLocked(db);

            db.BeginTrans();
            try
            {
                foreach (var item in itemList)
                {
                    if (item.Id is not null)
                    {
                        col.Delete(item.Id);
                    }
                }

                db.Commit();
            }
            catch
            {
                db.Rollback();
                throw;
            }
        }).ConfigureAwait(false);
    }

    public void Dispose()
    {
        // Keep semaphores alive so Android Activity recreation in the same process can reopen the DB safely.
        _dbLock.Wait();
        try
        {
            _database?.Dispose();
            _database = null;
            _indexesEnsured = false;
            _hasReconciled = false;
            Interlocked.Exchange(ref _hasPendingChanges, 0);
        }
        finally
        {
            _dbLock.Release();
        }
    }

    private bool IsWholeWordMatch(string text, string query)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(query)) return false;

        int index = text.IndexOf(query, StringComparison.OrdinalIgnoreCase);

        while (index != -1)
        {
            bool startOk = index == 0 || !char.IsLetterOrDigit(text[index - 1]);
            bool endOk = (index + query.Length == text.Length) || !char.IsLetterOrDigit(text[index + query.Length]);

            if (startOk && endOk) return true;

            index = text.IndexOf(query, index + 1, StringComparison.OrdinalIgnoreCase);
        }
        return false;
    }

    private int GetStringScore(string text, string query)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(query)) return 3;

        if (text.StartsWith(query, StringComparison.OrdinalIgnoreCase)) return 0;

        int index = text.IndexOf(query, StringComparison.OrdinalIgnoreCase);

        if (index == -1) return 3;

        while (index != -1)
        {
            if (index > 0 && !char.IsLetterOrDigit(text[index - 1]))
            {
                return 1;
            }
            index = text.IndexOf(query, index + 1, StringComparison.OrdinalIgnoreCase);
        }

        return 2;
    }
}
