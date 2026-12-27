using LiteDB;
using Mogri.Helpers;
using Mogri.Models;
using Mogri.Services;
using Xunit;

namespace Mogri.Tests.Services;

public class PromptStyleServiceTests
{
    [Fact]
    public async Task GetAllAsync_OnFreshDatabase_LazilySeedsDefaultStyles()
    {
        // Arrange
        using var fixture = CreateFixture();

        // Act
        var styles = await fixture.Service.GetAllAsync();

        // Assert
        Assert.Equal(5, styles.Count);
        Assert.Contains(styles, s => s.Name == "Coloring Book");
        Assert.Contains(styles, s => s.Name == "Professional Photo");
        Assert.Contains(styles, s => s.Name == "Cinematic");
        Assert.Contains(styles, s => s.Name == "Watercolor");
        Assert.Contains(styles, s => s.Name == "1980s Cartoon");
    }

    [Fact]
    public async Task GetAllAsync_AfterDeletingAllStyles_DoesNotReseedInSameSession()
    {
        // Arrange
        using var fixture = CreateFixture();
        var initialStyles = await fixture.Service.GetAllAsync();
        await fixture.DeleteAllAsync(initialStyles);

        // Act
        var remainingStyles = await fixture.Service.GetAllAsync();

        // Assert
        Assert.Empty(remainingStyles);
    }

    [Fact]
    public async Task SeedDefaultsIfEmptyAsync_WhenStylesAlreadyExist_DoesNotDuplicate()
    {
        // Arrange
        using var fixture = CreateFixture();
        var customStyle = new PromptStyleEntity
        {
            Name = "Custom Style",
            Prompt = "custom prompt",
            NegativePrompt = "custom negative"
        };
        await fixture.Service.SaveAsync(customStyle);

        // Act
        await fixture.Service.SeedDefaultsIfEmptyAsync();
        var styles = await fixture.Service.GetAllAsync();

        // Assert
        Assert.Single(styles);
        Assert.Equal("Custom Style", styles[0].Name);
    }

    [Fact]
    public async Task ConcurrentOperations_DoNotThrowIOException()
    {
        // Arrange
        using var fixture = CreateFixture();
        var customStyle = new PromptStyleEntity
        {
            Id = ObjectId.NewObjectId(),
            Name = "Concurrent Style",
            Prompt = "prompt",
            NegativePrompt = "negative"
        };

        // Act
        var tasks = BuildConcurrentOperations(fixture.Service, customStyle);
        var exception = await Record.ExceptionAsync(() => Task.WhenAll(tasks));

        // Assert
        Assert.Null(exception);
    }

    [Fact]
    public void LiteDbMapperFactory_CreatePromptStyleMapper_RoundTripsAllFieldsAndGeneratesObjectId()
    {
        // Arrange
        var mapper = LiteDbMapperFactory.CreatePromptStyleMapper();
        var entity = new PromptStyleEntity
        {
            Name = "Noir",
            Prompt = "high contrast black and white",
            NegativePrompt = "color, saturated"
        };
        using var stream = new MemoryStream();

        // Act
        PromptStyleEntity? loaded;
        using (var db = new LiteDatabase(stream, mapper))
        {
            var collection = db.GetCollection<PromptStyleEntity>("promptstyles");
            collection.Insert(entity);
            loaded = collection.FindById(entity.Id);
        }

        // Assert
        Assert.NotNull(entity.Id);
        Assert.NotNull(loaded);
        Assert.Equal(entity.Id, loaded!.Id);
        Assert.Equal("Noir", loaded.Name);
        Assert.Equal("high contrast black and white", loaded.Prompt);
        Assert.Equal("color, saturated", loaded.NegativePrompt);
    }

    [Fact]
    public void CreatePromptStyleMapper_ReadsDatabaseWrittenByDefaultBsonMapper()
    {
        // Arrange
        var original = new PromptStyleEntity
        {
            Name = "Cinematic",
            Prompt = "dramatic lighting",
            NegativePrompt = "flat"
        };
        using var stream = new MemoryStream();
        using (var legacyDb = new LiteDatabase(stream))
        {
            var legacyCollection = legacyDb.GetCollection<PromptStyleEntity>("promptstyles");
            legacyCollection.Insert(original);
        }

        stream.Position = 0;

        // Act
        PromptStyleEntity? loaded;
        using (var explicitDb = new LiteDatabase(stream, LiteDbMapperFactory.CreatePromptStyleMapper()))
        {
            var explicitCollection = explicitDb.GetCollection<PromptStyleEntity>("promptstyles");
            loaded = explicitCollection.FindById(original.Id);
        }

        // Assert
        Assert.NotNull(loaded);
        Assert.Equal(original.Id, loaded!.Id);
        Assert.Equal("Cinematic", loaded.Name);
        Assert.Equal("dramatic lighting", loaded.Prompt);
        Assert.Equal("flat", loaded.NegativePrompt);
    }

    private static Task[] BuildConcurrentOperations(PromptStyleService service, PromptStyleEntity customStyle)
    {
        return
        [
            service.SeedDefaultsIfEmptyAsync(),
            service.GetAllAsync(),
            service.GetAllAsync(),
            service.SaveAsync(customStyle),
            service.DeleteAsync(customStyle.Id),
            service.GetAllAsync()
        ];
    }

    private static PromptStyleServiceFixture CreateFixture()
    {
        return new PromptStyleServiceFixture();
    }

    private sealed class PromptStyleServiceFixture : IDisposable
    {
        private readonly string _databaseDirectory;

        public PromptStyleServiceFixture()
        {
            _databaseDirectory = Path.Combine(Path.GetTempPath(), $"mogri-styles-{Guid.NewGuid():N}");
            Directory.CreateDirectory(_databaseDirectory);
            var databasePath = Path.Combine(_databaseDirectory, "promptstyles.db");
            Service = new PromptStyleService(databasePath);
        }

        public PromptStyleService Service { get; }

        public async Task DeleteAllAsync(IEnumerable<PromptStyleEntity> styles)
        {
            foreach (var style in styles)
            {
                await Service.DeleteAsync(style.Id);
            }
        }

        public void Dispose()
        {
            Service.Dispose();

            if (Directory.Exists(_databaseDirectory))
            {
                Directory.Delete(_databaseDirectory, recursive: true);
            }
        }
    }
}
