using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using LiteDB;
using Microsoft.Maui.Storage;
using Mogri.Helpers;
using Mogri.Interfaces.Services;
using Mogri.Models;

namespace Mogri.Services;

/// <summary>
/// Stores and retrieves prompt styles from a synchronized local LiteDB database.
/// </summary>
public class PromptStyleService : IPromptStyleService, IDisposable
{
    private readonly string _dbPath;
    private readonly SemaphoreSlim _dbLock = new(1, 1);
    private LiteDatabase? _database;
    private bool _indexesEnsured;
    private bool _defaultsSeeded;
    private const string CollectionName = "promptstyles";

    public PromptStyleService(string? dbPath = null)
    {
        _dbPath = dbPath ?? Path.Combine(FileSystem.AppDataDirectory, "promptstyles.db");
    }

    private LiteDatabase getDatabaseLocked()
    {
        return _database ??= new LiteDatabase(_dbPath, LiteDbMapperFactory.CreatePromptStyleMapper());
    }

    private ILiteCollection<PromptStyleEntity> getCollectionLocked(LiteDatabase db)
    {
        var col = db.GetCollection<PromptStyleEntity>(CollectionName);
        if (!_indexesEnsured)
        {
            col.EnsureIndex(x => x.Name);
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

    private void ensureDefaultsSeededLocked(ILiteCollection<PromptStyleEntity> col)
    {
        if (_defaultsSeeded)
        {
            return;
        }

        if (col.Count() == 0)
        {
            var defaultStyles = new List<PromptStyleEntity>
            {
                new()
                {
                    Name = "Coloring Book",
                    Prompt = "coloring book page, line art, strong outlines, black and white, minimalist, white background, flat vector",
                    NegativePrompt = "color, filled, gradients, solids"
                },
                new()
                {
                    Name = "Professional Photo",
                    Prompt = "Canon DSLR camera, professional photography, sharp focus, studio lighting",
                    NegativePrompt = "amateur, blurry, low quality"
                },
                new()
                {
                    Name = "Cinematic",
                    Prompt = "cinematic lighting, dramatic atmosphere, film grain, color grading",
                    NegativePrompt = "amateur, low budget"
                },
                new()
                {
                    Name = "Watercolor",
                    Prompt = "watercolor painting, soft edges, paper texture, artistic",
                    NegativePrompt = "photorealistic, sharp lines, photo, photography"
                },
                new()
                {
                    Name = "1980s Cartoon",
                    Prompt = "1980s cartoon, VHS, retro, Limited Animation, animation cel, larger than life aesthetic, highly detailed, vibrant colors, airbrushed shadows, intense lighting",
                    NegativePrompt = "photorealistic"
                }
            };

            col.InsertBulk(defaultStyles);
        }

        _defaultsSeeded = true;
    }

    public Task<List<PromptStyleEntity>> GetAllAsync()
    {
        return executeWithDbLockAsync(db =>
        {
            var col = getCollectionLocked(db);
            ensureDefaultsSeededLocked(col);
            return col.Query()
                .OrderBy(x => x.Name)
                .ToList();
        });
    }

    public Task SaveAsync(PromptStyleEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);

        return executeWithDbLockAsync(db =>
        {
            var col = getCollectionLocked(db);
            col.Upsert(entity);
        });
    }

    public Task DeleteAsync(ObjectId id)
    {
        ArgumentNullException.ThrowIfNull(id);

        return executeWithDbLockAsync(db =>
        {
            var col = getCollectionLocked(db);
            col.Delete(id);
        });
    }

    public Task SeedDefaultsIfEmptyAsync()
    {
        return executeWithDbLockAsync(db =>
        {
            var col = getCollectionLocked(db);
            ensureDefaultsSeededLocked(col);
        });
    }

    public void Dispose()
    {
        // Keep semaphore alive so Android Activity recreation in the same process can reopen the DB safely.
        _dbLock.Wait();
        try
        {
            _database?.Dispose();
            _database = null;
            _indexesEnsured = false;
        }
        finally
        {
            _dbLock.Release();
        }
    }
}