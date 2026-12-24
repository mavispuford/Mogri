namespace Mogri.Helpers;

/// <summary>
/// Provides atomic file extraction so interrupted writes never leave corrupt files at the destination path.
/// </summary>
public static class AtomicFileHelper
{
    private const int DefaultBufferSize = 81920;

    public static async Task EnsureFileExtractedAsync(
        string destinationPath,
        Func<Task<Stream>> openSourceStreamAsync,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationPath);
        ArgumentNullException.ThrowIfNull(openSourceStreamAsync);

        if (File.Exists(destinationPath))
        {
            return;
        }

        var directory = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        // Reuse a deterministic temp path so a hard kill cannot accumulate orphaned multi-MB files.
        var tempPath = $"{destinationPath}.tmp";

        try
        {
            await using (var sourceStream = await openSourceStreamAsync().ConfigureAwait(false))
            await using (var destinationStream = new FileStream(
                tempPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None,
                DefaultBufferSize,
                useAsync: true))
            {
                await sourceStream.CopyToAsync(destinationStream, DefaultBufferSize, cancellationToken).ConfigureAwait(false);
                await destinationStream.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            File.Move(tempPath, destinationPath, overwrite: true);
        }
        catch
        {
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch
            {
                // Best-effort cleanup of partial temp file; preserve the original exception.
            }

            throw;
        }
    }
}
