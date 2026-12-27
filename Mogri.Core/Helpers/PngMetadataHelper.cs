using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Mogri.Json;
using Mogri.Models;
using Mogri.Services;

namespace Mogri.Helpers;

/// <summary>
/// Helper for reading and writing image generation metadata to PNG files.
/// Prioritizes the custom JSON format ("md_settings") but maintains backward
/// compatibility with the legacy A1111/Forge plain text format ("parameters").
/// </summary>
public static class PngMetadataHelper
{
    private const uint MaxTextChunkLength = 16 * 1024 * 1024;
    private const int SkipBufferSize = 8192;

    private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    /// <summary>
    /// Reads prompt settings from a PNG file, prioritizing the JSON "md_settings" chunk
    /// before falling back to the legacy "parameters" text chunk.
    /// </summary>
    public static async Task<PromptSettings?> ReadSettingsAsync(string filePath, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(filePath))
            return null;

        try
        {
            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            return await ReadSettingsFromStreamAsync(stream, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Reads prompt settings from a PNG stream, prioritizing the JSON "md_settings" chunk
    /// before falling back to the legacy "parameters" text chunk.
    /// </summary>
    public static async Task<PromptSettings?> ReadSettingsFromStreamAsync(Stream stream, CancellationToken cancellationToken = default)
    {
        if (stream == null)
        {
            return null;
        }

        var buffer = new byte[8];
        if (!await tryReadExactAsync(stream, buffer, 8, cancellationToken).ConfigureAwait(false) ||
            !buffer.AsSpan().SequenceEqual(PngSignature))
        {
            return null;
        }

        byte[]? skipBuffer = null;
        string? legacyParameters = null;

        while (true)
        {
            // Read Length (4 bytes)
            if (!await tryReadExactAsync(stream, buffer, 4, cancellationToken).ConfigureAwait(false)) break;
            var length = BinaryPrimitives.ReadUInt32BigEndian(buffer);

            // Read Type (4 bytes)
            if (!await tryReadExactAsync(stream, buffer, 4, cancellationToken).ConfigureAwait(false)) break;
            var type = Encoding.ASCII.GetString(buffer, 0, 4);

            // PNG specification caps chunk lengths at 2^31 - 1.
            if (length > int.MaxValue || type == "IEND")
            {
                break;
            }

            if (type == "tEXt")
            {
                if (length > MaxTextChunkLength ||
                    (stream.CanSeek && length > stream.Length - stream.Position))
                {
                    break;
                }

                // Read Data
                var data = new byte[(int)length];
                if (!await tryReadExactAsync(stream, data, data.Length, cancellationToken).ConfigureAwait(false)) break;

                // tEXt format: Keyword + null + Text
                var dataStr = Encoding.Latin1.GetString(data);
                var nullIndex = dataStr.IndexOf('\0');
                if (nullIndex > 0)
                {
                    var keyword = dataStr.Substring(0, nullIndex);
                    var text = dataStr.Substring(nullIndex + 1);

                    if (keyword == "md_settings")
                    {
                        var parsed = tryDeserializeSettings(text);
                        if (parsed != null)
                        {
                            return parsed;
                        }
                    }
                    else if (keyword == "parameters")
                    {
                        legacyParameters ??= text;
                    }
                }
            }
            else
            {
                // Skip data
                skipBuffer ??= stream.CanSeek ? null : new byte[SkipBufferSize];
                if (!await trySkipBytesAsync(stream, length, skipBuffer, cancellationToken).ConfigureAwait(false)) break;
            }

            // Skip CRC (4 bytes)
            skipBuffer ??= stream.CanSeek ? null : new byte[SkipBufferSize];
            if (!await trySkipBytesAsync(stream, 4, skipBuffer, cancellationToken).ConfigureAwait(false)) break;
        }

        // Fallback to legacy format
        if (!string.IsNullOrEmpty(legacyParameters))
        {
            return ForgeMetadataParser.Parse(legacyParameters);
        }

        return null;
    }

    private static async Task<bool> tryReadExactAsync(Stream stream, byte[] buffer, int count, CancellationToken cancellationToken)
    {
        try
        {
            await stream.ReadExactlyAsync(buffer.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (EndOfStreamException)
        {
            return false;
        }
    }

    private static async Task<bool> trySkipBytesAsync(Stream stream, long count, byte[]? skipBuffer, CancellationToken cancellationToken)
    {
        if (count == 0)
        {
            return true;
        }

        if (stream.CanSeek)
        {
            if (count > stream.Length - stream.Position)
            {
                return false;
            }

            stream.Seek(count, SeekOrigin.Current);
            return true;
        }

        var buffer = skipBuffer ?? new byte[SkipBufferSize];
        var remaining = count;
        while (remaining > 0)
        {
            var toRead = (int)Math.Min(remaining, buffer.Length);
            var read = await stream.ReadAsync(buffer.AsMemory(0, toRead), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                return false;
            }

            remaining -= read;
        }

        return true;
    }

    private static PromptSettings? tryDeserializeSettings(string json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return null;
        }

        try
        {
            var dto = JsonSerializer.Deserialize(json, PngMetadataJsonSerializerContext.Default.PngMetadataDto);
            return dto?.ToPromptSettings();
        }
        catch (JsonException ex)
        {
            // Fallback to legacy if parsing failed
            System.Diagnostics.Debug.WriteLine($"Failed to parse md_settings JSON: {ex.Message}");
            return null;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Unexpected error reading md_settings: {ex.Message}");
            return null;
        }
    }


    /// <summary>
    /// Writes PromptSettings as a JSON "md_settings" chunk into the PNG image.
    /// </summary>
    public static byte[] WriteSettings(byte[] originalImage, PromptSettings settings)
    {
        if (originalImage == null)
        {
            return Array.Empty<byte>();
        }

        var chunk = tryBuildSettingsTextChunk(originalImage, settings);
        if (chunk == null)
        {
            return originalImage;
        }

        // Insert after IHDR (assumed to be at index 33)
        // Signature (8) + IHDR Length (4) + IHDR Type (4) + IHDR Data (13) + IHDR CRC (4) = 33
        var result = new byte[originalImage.Length + chunk.Length];
        Array.Copy(originalImage, 0, result, 0, 33);
        Array.Copy(chunk, 0, result, 33, chunk.Length);
        Array.Copy(originalImage, 33, result, 33 + chunk.Length, originalImage.Length - 33);

        return result;
    }

    /// <summary>
    /// Returns a seekable read-only stream containing <paramref name="originalImage"/> with a JSON
    /// "md_settings" tEXt chunk injected after IHDR without copying the full image buffer.
    /// </summary>
    public static Stream CreateStreamWithSettings(byte[] originalImage, PromptSettings settings)
    {
        if (originalImage == null)
        {
            return new MemoryStream(Array.Empty<byte>(), writable: false);
        }

        var chunk = tryBuildSettingsTextChunk(originalImage, settings);
        if (chunk == null)
        {
            return new MemoryStream(originalImage, writable: false);
        }

        return new SegmentedReadOnlyStream(originalImage, chunk, insertOffset: 33);
    }

    private static byte[]? tryBuildSettingsTextChunk(byte[] originalImage, PromptSettings settings)
    {
        // Simple check for valid PNG
        if (originalImage.Length < 33 || !originalImage.AsSpan(0, 8).SequenceEqual(PngSignature))
        {
            return null;
        }

        try
        {
            var dto = PngMetadataDto.FromPromptSettings(settings);
            // System.Text.Json default escapes non-ASCII characters to \uXXXX, 
            // which is safe for Latin-1 encoding (see https://www.w3.org/TR/PNG/#11tEXt)
            var json = JsonSerializer.Serialize(dto, PngMetadataJsonSerializerContext.Default.PngMetadataDto);
            return buildTextChunk("md_settings", json);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to write md_settings: {ex.Message}");
            return null;
        }
    }

    private static byte[] buildTextChunk(string keyword, string text)
    {
        var keywordBytes = Encoding.Latin1.GetBytes(keyword);
        var textBytes = Encoding.Latin1.GetBytes(text);

        // Length of data = keyword + null separator + text
        var dataLength = keywordBytes.Length + 1 + textBytes.Length;
        var chunkLength = 4 + 4 + dataLength + 4; // Length + Type + Data + CRC

        var chunk = new byte[chunkLength];

        // Write Length
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(0, 4), (uint)dataLength);

        // Write Type
        Encoding.ASCII.GetBytes("tEXt", 0, 4, chunk, 4);

        // Write Data
        Array.Copy(keywordBytes, 0, chunk, 8, keywordBytes.Length);
        chunk[8 + keywordBytes.Length] = 0; // Null separator
        Array.Copy(textBytes, 0, chunk, 8 + keywordBytes.Length + 1, textBytes.Length);

        // Calculate CRC on Type + Data
        var crc = System.IO.Hashing.Crc32.HashToUInt32(chunk.AsSpan(4, 4 + dataLength));
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(chunkLength - 4, 4), crc);

        return chunk;
    }

    /// <summary>
    /// Seekable read-only stream presenting an original byte array with an inserted chunk without copying.
    /// </summary>
    private sealed class SegmentedReadOnlyStream(byte[] original, byte[] insertedChunk, int insertOffset) : Stream
    {
        private readonly long _length = (long)original.Length + insertedChunk.Length;
        private long _position;

        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => _length;

        public override long Position
        {
            get => _position;
            set
            {
                if (value < 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(value));
                }

                _position = value;
            }
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            ValidateBufferArguments(buffer, offset, count);
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            if (buffer.IsEmpty || _position >= _length)
            {
                return 0;
            }

            var totalRead = 0;
            var secondSegmentStart = (long)insertOffset + insertedChunk.Length;

            while (totalRead < buffer.Length && _position < _length)
            {
                ReadOnlySpan<byte> source;
                if (_position < insertOffset)
                {
                    source = original.AsSpan((int)_position, insertOffset - (int)_position);
                }
                else if (_position < secondSegmentStart)
                {
                    var chunkOffset = (int)(_position - insertOffset);
                    source = insertedChunk.AsSpan(chunkOffset);
                }
                else
                {
                    var tailOffset = insertOffset + (int)(_position - secondSegmentStart);
                    source = original.AsSpan(tailOffset);
                }

                var toCopy = Math.Min(source.Length, buffer.Length - totalRead);
                source[..toCopy].CopyTo(buffer.Slice(totalRead, toCopy));
                totalRead += toCopy;
                _position += toCopy;
            }

            return totalRead;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(Read(buffer, offset, count));
        }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.FromResult(Read(buffer.Span));
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            var nextPosition = origin switch
            {
                SeekOrigin.Begin => offset,
                SeekOrigin.Current => _position + offset,
                SeekOrigin.End => _length + offset,
                _ => throw new ArgumentOutOfRangeException(nameof(origin))
            };

            if (nextPosition < 0)
            {
                throw new IOException("An attempt was made to move the position before the beginning of the stream.");
            }

            _position = nextPosition;
            return _position;
        }

        public override void Flush()
        {
        }

        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

}
