using LiteDB;
using Moq;
using Mogri.Helpers;
using Mogri.Interfaces.Services;
using Mogri.Models;
using Mogri.Services;
using SkiaSharp;
using Xunit;

namespace Mogri.Tests.Services;

public class HistoryServiceTests
{
    [Fact]
    public async Task SearchAsync_EmptyQuery_FiltersByHiddenState()
    {
        // Arrange
        using var fixture = CreateFixture();
        var visibleItem = CreateEntity("visible.png", "visible prompt", false);
        var hiddenItem = CreateEntity("hidden.png", "hidden prompt", true);
        fixture.Insert(visibleItem, hiddenItem);

        // Act
        var visibleResults = (await fixture.Service.SearchAsync(string.Empty, 0, 10)).ToList();
        var hiddenResults = (await fixture.Service.SearchAsync(string.Empty, 0, 10, isHidden: true)).ToList();

        // Assert
        Assert.Single(visibleResults);
        Assert.Equal(visibleItem.ImageFileName, visibleResults[0].ImageFileName);
        Assert.False(visibleResults[0].IsHidden);
        Assert.Single(hiddenResults);
        Assert.Equal(hiddenItem.ImageFileName, hiddenResults[0].ImageFileName);
        Assert.True(hiddenResults[0].IsHidden);
    }

    [Fact]
    public async Task SearchAsync_TextQuery_FiltersByHiddenState()
    {
        // Arrange
        using var fixture = CreateFixture();
        var visibleItem = CreateEntity("visible.png", "red cat", false);
        var hiddenItem = CreateEntity("hidden.png", "red cat", true);
        var unrelatedHiddenItem = CreateEntity("unrelated.png", "blue dog", true);
        fixture.Insert(visibleItem, hiddenItem, unrelatedHiddenItem);

        // Act
        var visibleResults = (await fixture.Service.SearchAsync("cat", 0, 10)).ToList();
        var hiddenResults = (await fixture.Service.SearchAsync("cat", 0, 10, isHidden: true)).ToList();

        // Assert
        Assert.Single(visibleResults);
        Assert.Equal(visibleItem.ImageFileName, visibleResults[0].ImageFileName);
        Assert.Single(hiddenResults);
        Assert.Equal(hiddenItem.ImageFileName, hiddenResults[0].ImageFileName);
    }

    [Fact]
    public async Task SearchAsync_LegacyItemWithoutHiddenField_IsIncludedAsVisible()
    {
        // Arrange
        using var fixture = CreateFixture();
        fixture.InsertLegacy("legacy.png", "legacy prompt");
        fixture.EnsureHiddenIndex();

        // Act
        var visibleResults = (await fixture.Service.SearchAsync(string.Empty, 0, 10)).ToList();
        var textResults = (await fixture.Service.SearchAsync("legacy", 0, 10)).ToList();
        var hiddenResults = (await fixture.Service.SearchAsync(string.Empty, 0, 10, isHidden: true)).ToList();

        // Assert
        Assert.Single(visibleResults);
        Assert.Equal("legacy.png", visibleResults[0].ImageFileName);
        Assert.Single(textResults);
        Assert.Equal("legacy.png", textResults[0].ImageFileName);
        Assert.Empty(hiddenResults);
    }

    [Fact]
    public async Task SetItemsHiddenAsync_BatchUpdatesVisibility()
    {
        // Arrange
        using var fixture = CreateFixture();
        var firstItem = CreateEntity("first.png", "first prompt", false);
        var secondItem = CreateEntity("second.png", "second prompt", false);
        fixture.Insert(firstItem, secondItem);

        // Act
        await fixture.Service.SetItemsHiddenAsync([firstItem, secondItem], true);

        // Assert
        var visibleResults = (await fixture.Service.SearchAsync(string.Empty, 0, 10)).ToList();
        var hiddenResults = (await fixture.Service.SearchAsync(string.Empty, 0, 10, isHidden: true)).ToList();
        Assert.Empty(visibleResults);
        Assert.Equal(2, hiddenResults.Count);
        Assert.All(hiddenResults, item => Assert.True(item.IsHidden));
    }

    [Fact]
    public async Task SetItemsHiddenAsync_WithEmptyOrMissingItems_LeavesStoredItemsUnchanged()
    {
        // Arrange
        using var fixture = CreateFixture();
        var existingItem = CreateEntity("existing.png", "existing prompt", false);
        var missingItem = CreateEntity("missing.png", "missing prompt", false);
        fixture.Insert(existingItem);

        // Act
        await fixture.Service.SetItemsHiddenAsync(Array.Empty<HistoryEntity>(), true);
        await fixture.Service.SetItemsHiddenAsync([missingItem], true);

        // Assert
        var visibleResults = (await fixture.Service.SearchAsync(string.Empty, 0, 10)).ToList();
        var hiddenResults = (await fixture.Service.SearchAsync(string.Empty, 0, 10, isHidden: true)).ToList();
        Assert.Single(visibleResults);
        Assert.Equal(existingItem.ImageFileName, visibleResults[0].ImageFileName);
        Assert.Empty(hiddenResults);
    }

    [Fact]
    public async Task InitializeAsync_MigratesAbsolutePathsAndPreservesHiddenStateAcrossContainerChange()
    {
        // Arrange
        using var fixture = CreateFixture();
        var oldContainerPath = Path.Combine("/var/mobile/Containers/Data/Application/OLD-UUID/Library/Caches", "vault-image.png");
        var oldThumbnailPath = Path.Combine("/var/mobile/Containers/Data/Application/OLD-UUID/Library/Caches", $"{Constants.ThumbnailPrefix}vault-image.png");
        fixture.WritePngFile(fixture.CacheDirectory, "vault-image.png", "secret prompt", "blurry");
        fixture.Insert(new HistoryEntity
        {
            Id = ObjectId.NewObjectId(),
            ImageFileName = oldContainerPath,
            ThumbnailFileName = oldThumbnailPath,
            UserPrompt = "secret prompt",
            NegativePrompt = "blurry",
            CreatedAt = DateTime.UtcNow,
            IsHidden = true
        });
        var secondContainerDir = fixture.CreateAlternateCacheDirectory("vault-image.png", "secret prompt", "blurry");

        // Act
        var migratedChanges = await fixture.Service.InitializeAsync();
        fixture.Service.Dispose();
        var secondContainerService = fixture.CreateServiceForCacheDirectory(secondContainerDir);
        var secondContainerChanges = await secondContainerService.InitializeAsync();
        var hiddenResults = (await secondContainerService.SearchAsync(string.Empty, 0, 10, isHidden: true)).ToList();
        var visibleResults = (await secondContainerService.SearchAsync(string.Empty, 0, 10, isHidden: false)).ToList();

        // Assert
        Assert.True(migratedChanges);
        Assert.False(secondContainerChanges);
        Assert.Empty(visibleResults);
        Assert.Single(hiddenResults);
        Assert.Equal("vault-image.png", hiddenResults[0].ImageFileName);
        Assert.Equal(HistoryThumbnailHelper.GetJpegThumbnailFileName("vault-image.png"), hiddenResults[0].ThumbnailFileName);
        Assert.True(hiddenResults[0].IsHidden);
    }

    [Fact]
    public async Task InitializeAsync_WithDuplicateKeys_DeduplicatesAndPreservesHiddenState()
    {
        // Arrange
        using var fixture = CreateFixture();
        fixture.WritePngFile(fixture.CacheDirectory, "dup.png", "dup prompt", string.Empty);
        var absolutePath = Path.Combine("/old/container/path", "dup.png");
        fixture.Insert(
            CreateEntity("dup.png", "dup prompt", false),
            new HistoryEntity
            {
                Id = ObjectId.NewObjectId(),
                ImageFileName = absolutePath,
                ThumbnailFileName = Path.Combine("/old/container/path", $"{Constants.ThumbnailPrefix}dup.png"),
                UserPrompt = "dup prompt",
                CreatedAt = DateTime.UtcNow,
                IsHidden = true
            });

        // Act
        var hasChanges = await fixture.Service.InitializeAsync();
        var hiddenResults = (await fixture.Service.SearchAsync(string.Empty, 0, 10, isHidden: true)).ToList();
        var visibleResults = (await fixture.Service.SearchAsync(string.Empty, 0, 10, isHidden: false)).ToList();

        // Assert
        Assert.True(hasChanges);
        Assert.Empty(visibleResults);
        Assert.Single(hiddenResults);
        Assert.Equal("dup.png", hiddenResults[0].ImageFileName);
        Assert.Equal(HistoryThumbnailHelper.GetJpegThumbnailFileName("dup.png"), hiddenResults[0].ThumbnailFileName);
        Assert.True(hiddenResults[0].IsHidden);
    }

    [Fact]
    public async Task InitializeAsync_WithLegacyDocumentMissingHiddenField_MigratesCleanly()
    {
        // Arrange
        using var fixture = CreateFixture();
        fixture.WritePngFile(fixture.CacheDirectory, "legacy-abs.png", "legacy prompt", string.Empty);
        var oldAbsolutePath = Path.Combine("/old/container/path", "legacy-abs.png");
        fixture.InsertLegacy(oldAbsolutePath, "legacy prompt");

        // Act
        var hasChanges = await fixture.Service.InitializeAsync();
        var visibleResults = (await fixture.Service.SearchAsync(string.Empty, 0, 10)).ToList();
        var hiddenResults = (await fixture.Service.SearchAsync(string.Empty, 0, 10, isHidden: true)).ToList();

        // Assert
        Assert.True(hasChanges);
        Assert.Empty(hiddenResults);
        Assert.Single(visibleResults);
        Assert.Equal("legacy-abs.png", visibleResults[0].ImageFileName);
        Assert.Equal(HistoryThumbnailHelper.GetJpegThumbnailFileName("legacy-abs.png"), visibleResults[0].ThumbnailFileName);
        Assert.False(visibleResults[0].IsHidden);
    }

    [Fact]
    public async Task InitializeAsync_AddsNewDiskFilesWithRelativeNamesAndPrunesMissing()
    {
        // Arrange
        using var fixture = CreateFixture();
        fixture.WritePngFile(fixture.CacheDirectory, "new.png", "a scenic mountain", "blurry");
        fixture.WritePngFile(fixture.CacheDirectory, $"{Constants.ThumbnailPrefix}new.png", "ignored thumb", string.Empty);
        fixture.Insert(CreateEntity("missing.png", "gone", false));

        // Act
        var hasChanges = await fixture.Service.InitializeAsync();
        var visibleResults = (await fixture.Service.SearchAsync(string.Empty, 0, 10)).ToList();

        // Assert
        Assert.True(hasChanges);
        Assert.Single(visibleResults);
        Assert.Equal("new.png", visibleResults[0].ImageFileName);
        Assert.Equal($"{Constants.ThumbnailPrefix}new.png", visibleResults[0].ThumbnailFileName);
        Assert.Equal("a scenic mountain", visibleResults[0].UserPrompt);
        Assert.Equal("blurry", visibleResults[0].NegativePrompt);
    }

    [Fact]
    public async Task ConcurrentOperations_DoNotThrowIOException()
    {
        // Arrange
        using var fixture = CreateFixture();
        var seededItems = fixture.SeedFilesAndEntities(6);

        // Act
        var tasks = BuildConcurrentOperations(fixture.Service, seededItems);
        var exception = await Record.ExceptionAsync(() => Task.WhenAll(tasks));

        // Assert
        Assert.Null(exception);
    }

    [Fact]
    public async Task AddItemAsync_InsertsNormalizedEntityAndMarksPendingChanges()
    {
        // Arrange
        using var fixture = CreateFixture();
        await fixture.Service.InitializeAsync();
        var entity = new HistoryEntity
        {
            ImageFileName = "/old/path/generated.png",
            ThumbnailFileName = string.Empty,
            UserPrompt = "mountain lake",
            NegativePrompt = "blurry",
            CreatedAt = DateTime.UtcNow,
            IsHidden = false
        };

        // Act
        await fixture.Service.AddItemAsync(entity);
        var hasChanges = await fixture.Service.InitializeAsync();
        var hasChangesAgain = await fixture.Service.InitializeAsync();
        var results = (await fixture.Service.SearchAsync(string.Empty, 0, 10)).ToList();

        // Assert
        Assert.True(hasChanges);
        Assert.False(hasChangesAgain);
        var stored = Assert.Single(results);
        Assert.Equal("generated.png", stored.ImageFileName);
        Assert.Equal(HistoryThumbnailHelper.GetJpegThumbnailFileName("generated.png"), stored.ThumbnailFileName);
        Assert.Equal("mountain lake", stored.UserPrompt);
        Assert.Equal("blurry", stored.NegativePrompt);
    }

    [Fact]
    public async Task InitializeAsync_ReconcilesDiskAtMostOncePerLaunch()
    {
        // Arrange
        using var fixture = CreateFixture();
        fixture.WritePngFile(fixture.CacheDirectory, "first.png", "first prompt", string.Empty);

        // Act
        var firstRunChanged = await fixture.Service.InitializeAsync();
        fixture.WritePngFile(fixture.CacheDirectory, "added-later.png", "later prompt", string.Empty);
        var secondRunChanged = await fixture.Service.InitializeAsync();
        var results = (await fixture.Service.SearchAsync(string.Empty, 0, 10)).ToList();

        // Assert
        Assert.True(firstRunChanged);
        Assert.False(secondRunChanged);
        Assert.Single(results);
        Assert.Equal("first.png", results[0].ImageFileName);
    }

    [Fact]
    public async Task SearchAsync_ExactWholeWordAndRelevanceScoring_CaseInsensitive()
    {
        // Arrange
        using var fixture = CreateFixture();
        var prefixItem = CreateEntity("prefix.png", "Cat playing outside", false);
        var wordItem = CreateEntity("word.png", "A sleepy CAT resting", false);
        var substringItem = CreateEntity("sub.png", "application catalog", false);
        fixture.Insert(substringItem, wordItem, prefixItem);

        // Act
        var scoredResults = (await fixture.Service.SearchAsync("cat", 0, 10)).ToList();
        var exactResults = (await fixture.Service.SearchAsync("\"CAT\"", 0, 10)).ToList();

        // Assert
        Assert.Equal(["prefix.png", "word.png", "sub.png"], scoredResults.Select(x => x.ImageFileName).ToArray());
        Assert.Equal(["prefix.png", "word.png"], exactResults.Select(x => x.ImageFileName).ToArray());
    }

    [Fact]
    public async Task DeleteItemsAsync_DeletesBothPrimaryAndAlternateThumbnails()
    {
        // Arrange
        var deletedFiles = new List<string>();
        var fileService = new Mock<IFileService>();
        fileService
            .Setup(f => f.FileExistsInInternalStorageAsync(HistoryThumbnailHelper.GetLegacyPngThumbnailFileName("pic.png")))
            .ReturnsAsync(true);
        fileService
            .Setup(f => f.DeleteFileFromInternalStorageAsync(It.IsAny<string>()))
            .Callback<string>(deletedFiles.Add)
            .ReturnsAsync(true);

        var rootDir = Path.Combine(Path.GetTempPath(), $"mogri-history-del-{Guid.NewGuid():N}");
        Directory.CreateDirectory(rootDir);
        try
        {
            using var service = new HistoryService(fileService.Object, Path.Combine(rootDir, "history.db"), rootDir);
            var item = new HistoryEntity
            {
                Id = ObjectId.NewObjectId(),
                ImageFileName = "pic.png",
                ThumbnailFileName = HistoryThumbnailHelper.GetJpegThumbnailFileName("pic.png"),
                UserPrompt = "test",
                CreatedAt = DateTime.UtcNow
            };
            await service.AddItemAsync(item);

            // Act
            await service.DeleteItemsAsync([item]);

            // Assert
            Assert.Contains("pic.png", deletedFiles);
            Assert.Contains(HistoryThumbnailHelper.GetJpegThumbnailFileName("pic.png"), deletedFiles);
            Assert.Contains(HistoryThumbnailHelper.GetLegacyPngThumbnailFileName("pic.png"), deletedFiles);
        }
        finally
        {
            if (Directory.Exists(rootDir))
            {
                Directory.Delete(rootDir, recursive: true);
            }
        }
    }

    [Fact]
    public void LiteDbMapperFactory_CreateHistoryMapper_RoundTripsAllFieldsAndGeneratesObjectId()
    {
        // Arrange
        var mapper = LiteDbMapperFactory.CreateHistoryMapper();
        var createdAt = new DateTime(2026, 5, 1, 12, 30, 0, DateTimeKind.Utc);
        var entity = new HistoryEntity
        {
            ImageFileName = "sample.png",
            ThumbnailFileName = "t.sample.jpg",
            UserPrompt = "a lighthouse",
            NegativePrompt = "fog",
            CreatedAt = createdAt,
            IsHidden = true
        };
        using var stream = new MemoryStream();

        // Act
        HistoryEntity? loaded;
        using (var db = new LiteDatabase(stream, mapper))
        {
            var collection = db.GetCollection<HistoryEntity>("history");
            collection.Insert(entity);
            loaded = collection.FindById(entity.Id);
        }

        // Assert
        Assert.NotNull(entity.Id);
        Assert.NotNull(loaded);
        Assert.Equal(entity.Id, loaded!.Id);
        Assert.Equal("sample.png", loaded.ImageFileName);
        Assert.Equal("t.sample.jpg", loaded.ThumbnailFileName);
        Assert.Equal("a lighthouse", loaded.UserPrompt);
        Assert.Equal("fog", loaded.NegativePrompt);
        Assert.Equal(createdAt, loaded.CreatedAt.ToUniversalTime());
        Assert.True(loaded.IsHidden);
    }

    [Fact]
    public void CreateHistoryMapper_ReadsDatabaseWrittenByDefaultBsonMapper()
    {
        // Arrange
        var createdAt = new DateTime(2026, 6, 15, 8, 45, 0, DateTimeKind.Utc);
        var original = new HistoryEntity
        {
            ImageFileName = "legacy.png",
            ThumbnailFileName = "t.legacy.png",
            UserPrompt = "mountain lake",
            NegativePrompt = "blur",
            CreatedAt = createdAt,
            IsHidden = true
        };
        using var stream = new MemoryStream();
        using (var legacyDb = new LiteDatabase(stream))
        {
            var legacyCollection = legacyDb.GetCollection<HistoryEntity>("history");
            legacyCollection.Insert(original);
        }

        stream.Position = 0;

        // Act
        HistoryEntity? loaded;
        using (var explicitDb = new LiteDatabase(stream, LiteDbMapperFactory.CreateHistoryMapper()))
        {
            var explicitCollection = explicitDb.GetCollection<HistoryEntity>("history");
            loaded = explicitCollection.FindById(original.Id);
        }

        // Assert
        Assert.NotNull(loaded);
        Assert.Equal(original.Id, loaded!.Id);
        Assert.Equal("legacy.png", loaded.ImageFileName);
        Assert.Equal("t.legacy.png", loaded.ThumbnailFileName);
        Assert.Equal("mountain lake", loaded.UserPrompt);
        Assert.Equal("blur", loaded.NegativePrompt);
        Assert.Equal(createdAt, loaded.CreatedAt.ToUniversalTime());
        Assert.True(loaded.IsHidden);
    }

    private static Task[] BuildConcurrentOperations(HistoryService service, IReadOnlyList<HistoryEntity> seededItems)
    {
        return
        [
            service.InitializeAsync(),
            service.InitializeAsync(),
            service.SearchAsync(string.Empty, 0, 20),
            service.SearchAsync("prompt", 0, 20),
            service.SearchAsync(string.Empty, 0, 20, isHidden: true),
            service.SetItemsHiddenAsync([seededItems[0], seededItems[1]], true),
            service.SetItemsHiddenAsync([seededItems[2]], false),
            service.DeleteItemsAsync([seededItems[5]])
        ];
    }

    private static HistoryServiceFixture CreateFixture()
    {
        return new HistoryServiceFixture();
    }

    private static HistoryEntity CreateEntity(string fileName, string prompt, bool isHidden)
    {
        return new HistoryEntity
        {
            Id = ObjectId.NewObjectId(),
            ImageFileName = fileName,
            ThumbnailFileName = $"{Constants.ThumbnailPrefix}{fileName}",
            UserPrompt = prompt,
            CreatedAt = DateTime.UtcNow,
            IsHidden = isHidden
        };
    }

    private sealed class HistoryServiceFixture : IDisposable
    {
        private const string CollectionName = "history";
        private readonly string _rootDirectory;
        private readonly string _databasePath;
        private readonly List<HistoryService> _services = new();

        public HistoryServiceFixture()
        {
            _rootDirectory = Path.Combine(Path.GetTempPath(), $"mogri-history-{Guid.NewGuid():N}");
            CacheDirectory = Path.Combine(_rootDirectory, "cache-primary");
            Directory.CreateDirectory(CacheDirectory);
            _databasePath = Path.Combine(_rootDirectory, "history.db");
            Service = CreateServiceForCacheDirectory(CacheDirectory);
        }

        public string CacheDirectory { get; }

        public HistoryService Service { get; }

        public HistoryService CreateServiceForCacheDirectory(string cacheDirectory)
        {
            var service = new HistoryService(new Mock<IFileService>().Object, _databasePath, cacheDirectory);
            _services.Add(service);
            return service;
        }

        public string CreateAlternateCacheDirectory(string fileName, string prompt, string negativePrompt)
        {
            var dir = Path.Combine(_rootDirectory, $"cache-alt-{Guid.NewGuid():N}");
            Directory.CreateDirectory(dir);
            WritePngFile(dir, fileName, prompt, negativePrompt);
            return dir;
        }

        public void WritePngFile(string directory, string fileName, string prompt, string negativePrompt)
        {
            using var bitmap = new SKBitmap(1, 1);
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            var settings = new PromptSettings
            {
                Prompt = prompt,
                NegativePrompt = negativePrompt
            };
            var pngWithMetadata = PngMetadataHelper.WriteSettings(data.ToArray(), settings);
            File.WriteAllBytes(Path.Combine(directory, fileName), pngWithMetadata);
        }

        public List<HistoryEntity> SeedFilesAndEntities(int count)
        {
            var entities = new List<HistoryEntity>(count);
            for (var i = 0; i < count; i++)
            {
                var fileName = $"concurrent-{i}.png";
                var prompt = $"prompt {i}";
                WritePngFile(CacheDirectory, fileName, prompt, string.Empty);
                entities.Add(CreateEntity(fileName, prompt, false));
            }

            Insert(entities.ToArray());
            return entities;
        }

        public void Insert(params HistoryEntity[] items)
        {
            using var database = new LiteDatabase(_databasePath);
            var collection = database.GetCollection<HistoryEntity>(CollectionName);
            collection.InsertBulk(items);
        }

        public void InsertLegacy(string fileName, string prompt)
        {
            using var database = new LiteDatabase(_databasePath);
            var collection = database.GetCollection(CollectionName);
            collection.Insert(new BsonDocument
            {
                ["_id"] = ObjectId.NewObjectId(),
                [nameof(HistoryEntity.ImageFileName)] = fileName,
                [nameof(HistoryEntity.ThumbnailFileName)] = $"thumbnail-{fileName}",
                [nameof(HistoryEntity.UserPrompt)] = prompt,
                [nameof(HistoryEntity.CreatedAt)] = DateTime.UtcNow
            });
        }

        public void EnsureHiddenIndex()
        {
            using var database = new LiteDatabase(_databasePath);
            var collection = database.GetCollection<HistoryEntity>(CollectionName);
            collection.EnsureIndex(x => x.IsHidden);
        }

        public void Dispose()
        {
            foreach (var service in _services)
            {
                service.Dispose();
            }

            if (Directory.Exists(_rootDirectory))
            {
                Directory.Delete(_rootDirectory, recursive: true);
            }
        }
    }
}
