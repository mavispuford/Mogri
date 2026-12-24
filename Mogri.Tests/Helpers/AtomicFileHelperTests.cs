using System.Text;
using Mogri.Helpers;
using Xunit;

namespace Mogri.Tests.Helpers;

public sealed class AtomicFileHelperTests : IDisposable
{
    private readonly string _tempDirectory;

    public AtomicFileHelperTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), $"mogri-atomic-file-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDirectory);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task EnsureFileExtractedAsync_WhenFileMissing_WritesAtomicallyAndRemovesTempFile()
    {
        // Arrange
        var destinationPath = Path.Combine(_tempDirectory, "nested", "model.onnx");
        var tempPath = $"{destinationPath}.tmp";
        var expectedBytes = Encoding.UTF8.GetBytes("onnx-model-contents");

        // Act
        await AtomicFileHelper.EnsureFileExtractedAsync(
            destinationPath,
            () => Task.FromResult<Stream>(new MemoryStream(expectedBytes)));

        // Assert
        Assert.True(File.Exists(destinationPath));
        Assert.False(File.Exists(tempPath));
        Assert.Equal(expectedBytes, await File.ReadAllBytesAsync(destinationPath));
    }

    [Fact]
    public async Task EnsureFileExtractedAsync_WhenFileAlreadyExists_SkipsExtraction()
    {
        // Arrange
        var destinationPath = Path.Combine(_tempDirectory, "model.onnx");
        var existingBytes = Encoding.UTF8.GetBytes("existing-content");
        await File.WriteAllBytesAsync(destinationPath, existingBytes);
        var opened = false;

        // Act
        await AtomicFileHelper.EnsureFileExtractedAsync(
            destinationPath,
            () =>
            {
                opened = true;
                return Task.FromResult<Stream>(new MemoryStream(Encoding.UTF8.GetBytes("new-content")));
            });

        // Assert
        Assert.False(opened);
        Assert.Equal(existingBytes, await File.ReadAllBytesAsync(destinationPath));
    }

    [Fact]
    public async Task EnsureFileExtractedAsync_WhenCopyFails_RemovesTempFileAndDoesNotCreateDestination()
    {
        // Arrange
        var destinationPath = Path.Combine(_tempDirectory, "model.onnx");
        var tempPath = $"{destinationPath}.tmp";

        // Act
        await Assert.ThrowsAsync<IOException>(() =>
            AtomicFileHelper.EnsureFileExtractedAsync(
                destinationPath,
                () => Task.FromResult<Stream>(new ThrowingReadStream())));

        // Assert
        Assert.False(File.Exists(destinationPath));
        Assert.False(File.Exists(tempPath));
    }

    [Fact]
    public async Task EnsureFileExtractedAsync_WhenCancelled_RemovesTempFileAndDoesNotCreateDestination()
    {
        // Arrange
        var destinationPath = Path.Combine(_tempDirectory, "model.onnx");
        var tempPath = $"{destinationPath}.tmp";
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        // Act
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            AtomicFileHelper.EnsureFileExtractedAsync(
                destinationPath,
                () => Task.FromResult<Stream>(new MemoryStream(Encoding.UTF8.GetBytes("content"))),
                cts.Token));

        // Assert
        Assert.False(File.Exists(destinationPath));
        Assert.False(File.Exists(tempPath));
    }

    private sealed class ThrowingReadStream : Stream
    {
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
        public override int Read(byte[] buffer, int offset, int count) => throw new IOException("Simulated read failure");
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            ValueTask.FromException<int>(new IOException("Simulated async read failure"));
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
