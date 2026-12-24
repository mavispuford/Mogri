using Mogri.Helpers;
using SkiaSharp;
using Xunit;

namespace Mogri.Tests.Helpers;

public class NoiseShaderHelperTests : IDisposable
{
    public void Dispose()
    {
        NoiseShaderHelper.Cleanup();
    }

    [Theory]
    [InlineData(0d)]
    [InlineData(-0.5d)]
    public void CreateNoiseShader_WithNonPositiveStrength_ReturnsNull(double strength)
    {
        // Arrange
        var color = SKColors.CornflowerBlue;

        // Act
        using var shader = NoiseShaderHelper.CreateNoiseShader(color, strength);

        // Assert
        Assert.Null(shader);
    }

    [Theory]
    [InlineData(0d)]
    [InlineData(-0.2d)]
    public void CreateNeutralNoiseOverlayShader_WithNonPositiveStrength_ReturnsNull(double strength)
    {
        // Arrange
        var overlayStrength = strength;

        // Act
        using var shader = NoiseShaderHelper.CreateNeutralNoiseOverlayShader(overlayStrength);

        // Assert
        Assert.Null(shader);
    }

    [Fact]
    public void CreateNoiseShader_WithPositiveStrength_ReturnsUsableShader()
    {
        // Arrange
        using var bitmap = new SKBitmap(8, 8, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);

        // Act
        using var shader = NoiseShaderHelper.CreateNoiseShader(SKColors.Red, 0.5d);
        using var paint = new SKPaint { Shader = shader };
        canvas.DrawRect(0, 0, 8, 8, paint);

        // Assert
        Assert.NotNull(shader);
        Assert.Equal((byte)255, bitmap.GetPixel(4, 4).Alpha);
    }

    [Fact]
    public void CreateNeutralNoiseOverlayShader_WithPositiveStrength_ReturnsUsableShader()
    {
        // Arrange
        using var bitmap = new SKBitmap(8, 8, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);

        // Act
        using var shader = NoiseShaderHelper.CreateNeutralNoiseOverlayShader(0.5d);
        using var paint = new SKPaint { Shader = shader };
        canvas.DrawRect(0, 0, 8, 8, paint);

        // Assert
        Assert.NotNull(shader);
        Assert.Equal((byte)255, bitmap.GetPixel(4, 4).Alpha);
    }

    [Fact]
    public async Task CreateShaders_ConcurrentlyWithCleanup_DoesNotThrow()
    {
        // Arrange
        const int iterations = 25;

        // Act
        var exception = await Record.ExceptionAsync(() => runConcurrentShaderCreationAndCleanupAsync(iterations));

        // Assert
        Assert.Null(exception);
    }

    private static async Task runConcurrentShaderCreationAndCleanupAsync(int iterations)
    {
        var noiseTask = Task.Run(() =>
        {
            for (var i = 0; i < iterations; i++)
            {
                using var shader = NoiseShaderHelper.CreateNoiseShader(SKColors.Green, 0.6d);
                Assert.NotNull(shader);
            }
        });

        var overlayTask = Task.Run(() =>
        {
            for (var i = 0; i < iterations; i++)
            {
                using var shader = NoiseShaderHelper.CreateNeutralNoiseOverlayShader(0.6d);
                Assert.NotNull(shader);
            }
        });

        var cleanupTask = Task.Run(() =>
        {
            for (var i = 0; i < iterations; i++)
            {
                NoiseShaderHelper.Cleanup();
            }
        });

        await Task.WhenAll(noiseTask, overlayTask, cleanupTask);
    }
}
