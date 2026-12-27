using System.ComponentModel;
using System.Buffers.Binary;
using System.Text;
using Mogri.Enums;
using Mogri.Helpers;
using Mogri.Interfaces.ViewModels;
using Mogri.Models;
using Mogri.ViewModels;
using Xunit;

namespace Mogri.Tests.Helpers;

public class PngMetadataHelperTests
{
    private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    [Fact]
    public async Task WriteSettings_ThenReadSettings_RoundTrips()
    {
        var original = CreateMinimalPng();
        var settings = new PromptSettings
        {
            Prompt = "a cat",
            NegativePrompt = "blur",
            Steps = 28,
            Sampler = "Euler a",
            Scheduler = "karras",
            GuidanceScale = 6.5,
            Seed = 12345,
            Width = 960,
            Height = 640,
            DenoisingStrength = 0.45,
            ModelType = ModelType.Flux,
            EnableUpscaling = true,
            Upscaler = "R-ESRGAN 4x+",
            UpscaleLevel = 2,
            UpscaleSteps = 15,
            EnableTiling = true,
            Model = new ModelViewModel { DisplayName = "My Model", Key = "my-model" }
        };

        var written = PngMetadataHelper.WriteSettings(original, settings);

        await using var stream = new MemoryStream(written);
        var result = await PngMetadataHelper.ReadSettingsFromStreamAsync(stream);

        Assert.NotNull(result);
        Assert.Equal(settings.Prompt, result.Prompt);
        Assert.Equal(settings.NegativePrompt, result.NegativePrompt);
        Assert.Equal(settings.Steps, result.Steps);
        Assert.Equal(settings.Sampler, result.Sampler);
        Assert.Equal(settings.Scheduler, result.Scheduler);
        Assert.Equal(settings.GuidanceScale, result.GuidanceScale);
        Assert.Equal(settings.Seed, result.Seed);
        Assert.Equal(settings.Width, result.Width);
        Assert.Equal(settings.Height, result.Height);
        Assert.Equal(settings.ActualWidth, result.ActualWidth);
        Assert.Equal(settings.ActualHeight, result.ActualHeight);
        Assert.Equal(settings.DenoisingStrength, result.DenoisingStrength);
        Assert.Equal(settings.ModelType, result.ModelType);
        Assert.Equal(settings.EnableUpscaling, result.EnableUpscaling);
        Assert.Equal(settings.Upscaler, result.Upscaler);
        Assert.Equal(settings.UpscaleLevel, result.UpscaleLevel);
        Assert.Equal(settings.UpscaleSteps, result.UpscaleSteps);
        Assert.Equal(settings.EnableTiling, result.EnableTiling);
    }

    [Fact]
    public void WriteSettings_PreservesOriginalImageData()
    {
        var original = CreateMinimalPng();

        var result = PngMetadataHelper.WriteSettings(original, new PromptSettings { Prompt = "a cat" });

        Assert.True(result.AsSpan(0, 8).SequenceEqual(PngSignature));
        var chunkTypes = GetChunkTypes(result).ToList();
        Assert.Contains("IHDR", chunkTypes);
        Assert.Contains("tEXt", chunkTypes);
        Assert.Contains("IEND", chunkTypes);
        Assert.True(result.Length > original.Length);
    }

    [Fact]
    public async Task ReadSettingsFromStreamAsync_NonPngData_ReturnsNull()
    {
        await using var stream = new MemoryStream([1, 2, 3, 4, 5]);

        var result = await PngMetadataHelper.ReadSettingsFromStreamAsync(stream);

        Assert.Null(result);
    }

    [Fact]
    public async Task ReadSettingsFromStreamAsync_PngWithNoTextChunks_ReturnsNull()
    {
        var png = CreateMinimalPng();
        await using var stream = new MemoryStream(png);

        var result = await PngMetadataHelper.ReadSettingsFromStreamAsync(stream);

        Assert.Null(result);
    }

    [Fact]
    public async Task ReadSettingsFromStreamAsync_EmptyStream_ReturnsNull()
    {
        await using var stream = new MemoryStream(Array.Empty<byte>());

        var result = await PngMetadataHelper.ReadSettingsFromStreamAsync(stream);

        Assert.Null(result);
    }

    [Fact]
    public void WriteSettings_NullImageBytes_ReturnsEmptyArray()
    {
        var result = PngMetadataHelper.WriteSettings(null!, new PromptSettings());

        Assert.Empty(result);
    }

    [Fact]
    public void WriteSettings_TooShortImageBytes_ReturnsOriginal()
    {
        var original = new byte[] { 1, 2, 3, 4 };

        var result = PngMetadataHelper.WriteSettings(original, new PromptSettings());

        Assert.Same(original, result);
    }

    [Fact]
    public void WriteSettings_WithUnsupportedCapabilities_OmitsUnsupportedMetadata()
    {
        // Arrange
        var settings = new PromptSettings
        {
            EnableUpscaling = true,
            Upscaler = "4x-UltraSharp.pth",
            UpscaleLevel = 4,
            UpscaleSteps = 20,
            DistilledCfgScale = 3.5,
            EnableTiling = true,
            ModelType = ModelType.Flux
        };
        settings.NormalizeForBackend(new BackendCapabilities
        {
            SupportsUpscaling = true,
            SupportsConfigurableUpscaleScale = false,
            SupportsHiresFix = false,
            SupportsDistilledCfgScale = false,
            SupportsSeamless = false
        });

        // Act
        var written = PngMetadataHelper.WriteSettings(CreateMinimalPng(), settings);
        var serializedPng = Encoding.Latin1.GetString(written);

        // Assert
        Assert.Contains("\"upscaler\":\"4x-UltraSharp.pth\"", serializedPng);
        Assert.DoesNotContain("\"upscaleLevel\"", serializedPng);
        Assert.DoesNotContain("\"upscaleSteps\"", serializedPng);
        Assert.DoesNotContain("\"distilledCfg\"", serializedPng);
        Assert.DoesNotContain("\"enableTiling\"", serializedPng);
    }

    [Fact]
    public async Task ReadSettingsFromStreamAsync_LegacyParametersChunk_ParsesViaForgeMetadataParser()
    {
        const string legacy = "a photo of a cat, detailed fur\n" +
            "Negative prompt: blur, noise\n" +
            "Steps: 30, Sampler: DPM++ 2M, CFG scale: 7.0, Seed: 12345, Size: 1024x1024, Denoising strength: 0.5";

        var png = CreateMinimalPng(("parameters", legacy));
        await using var stream = new MemoryStream(png);

        var result = await PngMetadataHelper.ReadSettingsFromStreamAsync(stream);

        Assert.NotNull(result);
        Assert.Equal("a photo of a cat, detailed fur", result.Prompt);
        Assert.Equal("blur, noise", result.NegativePrompt);
        Assert.Equal(30, result.Steps);
        Assert.Equal("DPM++ 2M", result.Sampler);
        Assert.Equal(7.0, result.GuidanceScale);
        Assert.Equal(12345, result.Seed);
        Assert.Equal(1024, result.Width);
        Assert.Equal(1024, result.Height);
        Assert.Equal(0.5, result.DenoisingStrength);
    }

    [Fact]
    public async Task WriteSettings_WithLorasAndPromptStyles_SerializesNestedCollections()
    {
        // Arrange
        var original = CreateMinimalPng();
        var settings = new PromptSettings
        {
            Prompt = "a fox",
            Loras =
            [
                new LoraViewModel { Name = "detail", Alias = "Detail", Strength = 0.8 }
            ],
            PromptStyles =
            [
                new TestPromptStyleViewModel { Name = "Cinematic", Prompt = "cinematic lighting", NegativePrompt = "flat" }
            ]
        };

        // Act
        var written = PngMetadataHelper.WriteSettings(original, settings);
        await using var stream = new MemoryStream(written);
        var result = await PngMetadataHelper.ReadSettingsFromStreamAsync(stream);
        var serializedPng = Encoding.Latin1.GetString(written);

        // Assert
        Assert.NotNull(result);
        Assert.Equal("a fox, cinematic lighting", result.Prompt);
        Assert.Equal("flat", result.NegativePrompt);
        var lora = Assert.Single(result.Loras);
        Assert.Equal("detail", lora.Name);
        Assert.Equal("Detail", lora.Alias);
        Assert.Equal(0.8, lora.Strength);
        Assert.Contains("\"styles\":[\"Cinematic\"]", serializedPng);
    }

    [Fact]
    public async Task ReadSettingsFromStreamAsync_CorruptMdSettingsBeforeParameters_FallsBackToParameters()
    {
        // Arrange
        const string legacy = "a dog in snow\n" +
            "Negative prompt: blurry\n" +
            "Steps: 22, CFG scale: 6.5, Seed: 777";
        var png = CreateMinimalPng(
            ("md_settings", "{not valid json"),
            ("parameters", legacy));
        await using var stream = new MemoryStream(png);

        // Act
        var result = await PngMetadataHelper.ReadSettingsFromStreamAsync(stream);

        // Assert
        Assert.NotNull(result);
        Assert.Equal("a dog in snow", result.Prompt);
        Assert.Equal("blurry", result.NegativePrompt);
        Assert.Equal(22, result.Steps);
        Assert.Equal(6.5, result.GuidanceScale);
        Assert.Equal(777, result.Seed);
    }

    [Theory]
    [InlineData(20u * 1024u * 1024u)]
    [InlineData(uint.MaxValue)]
    public async Task ReadSettingsFromStreamAsync_OversizedTextChunkHeader_ReturnsNullWithoutThrowing(uint claimedLength)
    {
        // Arrange
        using var buffer = new MemoryStream();
        buffer.Write(PngSignature);
        Span<byte> lengthBytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(lengthBytes, claimedLength);
        buffer.Write(lengthBytes);
        buffer.Write(Encoding.ASCII.GetBytes("tEXt"));
        buffer.Position = 0;

        // Act
        var result = await PngMetadataHelper.ReadSettingsFromStreamAsync(buffer);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task CreateStreamWithSettings_MatchesWriteSettingsAndSupportsSeekAndChunkedReads()
    {
        // Arrange
        var original = CreateMinimalPng();
        var settings = new PromptSettings
        {
            Prompt = "a sunlit canyon",
            NegativePrompt = "fog",
            Steps = 25,
            Seed = 4242,
            Width = 1024,
            Height = 768
        };
        var expected = PngMetadataHelper.WriteSettings(original, settings);

        // Act
        using var stream = PngMetadataHelper.CreateStreamWithSettings(original, settings);
        var actualBytes = ReadChunked(stream, chunkSize: 5);

        stream.Seek(0, SeekOrigin.Begin);
        var roundTripped = await PngMetadataHelper.ReadSettingsFromStreamAsync(stream);

        // Assert
        Assert.Equal(expected, actualBytes);
        Assert.NotNull(roundTripped);
        Assert.Equal(settings.Prompt, roundTripped!.Prompt);
        Assert.Equal(settings.Seed, roundTripped.Seed);
    }

    private static byte[] ReadChunked(Stream stream, int chunkSize)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[chunkSize];
        int bytesRead;
        while ((bytesRead = stream.Read(chunk, 0, chunk.Length)) > 0)
        {
            buffer.Write(chunk, 0, bytesRead);
        }

        return buffer.ToArray();
    }

    [Fact]
    public void CreateStreamWithSettings_NullOrShortInput_ReturnsMatchingBytes()
    {
        // Arrange
        var shortBytes = new byte[] { 1, 2, 3, 4 };

        // Act
        using var nullStream = PngMetadataHelper.CreateStreamWithSettings(null!, new PromptSettings());
        using var shortStream = PngMetadataHelper.CreateStreamWithSettings(shortBytes, new PromptSettings());
        using var shortCopy = new MemoryStream();
        shortStream.CopyTo(shortCopy);

        // Assert
        Assert.Equal(0, nullStream.Length);
        Assert.Equal(shortBytes, shortCopy.ToArray());
    }

    [Fact]
    public async Task ReadSettingsFromStreamAsync_NonSeekableChunkedStreamWithMdSettings_ReadsSettings()
    {
        // Arrange
        var original = CreateMinimalPng();
        var settings = new PromptSettings
        {
            Prompt = "a lighthouse",
            NegativePrompt = "fog",
            Steps = 18,
            Seed = 404
        };
        var png = PngMetadataHelper.WriteSettings(original, settings);
        await using var stream = new NonSeekableChunkedStream(png, maxReadSize: 3);

        // Act
        var result = await PngMetadataHelper.ReadSettingsFromStreamAsync(stream);

        // Assert
        Assert.NotNull(result);
        Assert.Equal("a lighthouse", result.Prompt);
        Assert.Equal("fog", result.NegativePrompt);
        Assert.Equal(18, result.Steps);
        Assert.Equal(404, result.Seed);
    }

    [Fact]
    public async Task ReadSettingsFromStreamAsync_NonSeekableChunkedStreamWithLegacyParameters_ReadsSettings()
    {
        // Arrange
        const string legacy = "mountain lake\n" +
            "Negative prompt: clouds\n" +
            "Steps: 24, CFG scale: 5.5, Seed: 808";
        var png = CreateMinimalPng(("parameters", legacy));
        await using var stream = new NonSeekableChunkedStream(png, maxReadSize: 3);

        // Act
        var result = await PngMetadataHelper.ReadSettingsFromStreamAsync(stream);

        // Assert
        Assert.NotNull(result);
        Assert.Equal("mountain lake", result.Prompt);
        Assert.Equal("clouds", result.NegativePrompt);
        Assert.Equal(24, result.Steps);
        Assert.Equal(5.5, result.GuidanceScale);
        Assert.Equal(808, result.Seed);
    }

    [Fact]
    public async Task ReadSettingsAsync_WhenCancellationRequested_ThrowsOperationCanceledException()
    {
        // Arrange
        var tempFilePath = Path.Combine(Path.GetTempPath(), $"mogri-png-cancel-{Guid.NewGuid():N}.png");
        await File.WriteAllBytesAsync(tempFilePath, CreateMinimalPng(("parameters", "a cat\nSteps: 10")));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        try
        {
            // Act & Assert
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                PngMetadataHelper.ReadSettingsAsync(tempFilePath, cts.Token));
        }
        finally
        {
            if (File.Exists(tempFilePath))
            {
                File.Delete(tempFilePath);
            }
        }
    }

    private sealed class NonSeekableChunkedStream : Stream
    {
        private readonly MemoryStream _inner;
        private readonly int _maxReadSize;

        public NonSeekableChunkedStream(byte[] data, int maxReadSize)
        {
            _inner = new MemoryStream(data, writable: false);
            _maxReadSize = maxReadSize;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count)
        {
            return _inner.Read(buffer, offset, Math.Min(count, _maxReadSize));
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            return _inner.ReadAsync(buffer, offset, Math.Min(count, _maxReadSize), cancellationToken);
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var sliced = buffer.Length > _maxReadSize ? buffer[.._maxReadSize] : buffer;
            return _inner.ReadAsync(sliced, cancellationToken);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    private sealed class TestPromptStyleViewModel : IPromptStyleViewModel
    {
        public object? EntityId { get; set; }

        public string Name { get; set; } = string.Empty;

        public string Prompt { get; set; } = string.Empty;

        public string NegativePrompt { get; set; } = string.Empty;

        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { }
            remove { }
        }
    }

    private static byte[] CreateMinimalPng(params (string Keyword, string Text)[] textChunks)
    {
        using var stream = new MemoryStream();

        stream.Write(PngSignature);

        // IHDR data: width=1, height=1, bit depth=8, color type=2, compression=0, filter=0, interlace=0
        WriteChunk(stream, "IHDR", [
            0, 0, 0, 1,
            0, 0, 0, 1,
            8,
            2,
            0,
            0,
            0
        ]);

        foreach (var textChunk in textChunks)
        {
            var keywordBytes = Encoding.Latin1.GetBytes(textChunk.Keyword);
            var textBytes = Encoding.Latin1.GetBytes(textChunk.Text);
            var data = new byte[keywordBytes.Length + 1 + textBytes.Length];
            Array.Copy(keywordBytes, 0, data, 0, keywordBytes.Length);
            data[keywordBytes.Length] = 0;
            Array.Copy(textBytes, 0, data, keywordBytes.Length + 1, textBytes.Length);

            WriteChunk(stream, "tEXt", data);
        }

        WriteChunk(stream, "IEND", Array.Empty<byte>());
        return stream.ToArray();
    }

    private static IEnumerable<string> GetChunkTypes(byte[] pngData)
    {
        var offset = 8;
        while (offset + 8 <= pngData.Length)
        {
            var length = BinaryPrimitives.ReadUInt32BigEndian(pngData.AsSpan(offset, 4));
            var type = Encoding.ASCII.GetString(pngData, offset + 4, 4);
            yield return type;

            offset += 12 + (int)length;
            if (type == "IEND")
            {
                yield break;
            }
        }
    }

    private static void WriteChunk(Stream stream, string type, byte[] data)
    {
        Span<byte> lengthBuffer = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(lengthBuffer, (uint)data.Length);
        stream.Write(lengthBuffer);

        var typeBytes = Encoding.ASCII.GetBytes(type);
        stream.Write(typeBytes, 0, typeBytes.Length);

        if (data.Length > 0)
        {
            stream.Write(data, 0, data.Length);
        }

        // CRC is not validated by current parser, but chunk layout requires 4 bytes.
        stream.Write(new byte[4], 0, 4);
    }
}
