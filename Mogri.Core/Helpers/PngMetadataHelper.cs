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
        try
        {
            var dto = PngMetadataDto.FromPromptSettings(settings);
            // System.Text.Json default escapes non-ASCII characters to \uXXXX, 
            // which is safe for Latin-1 encoding (see https://www.w3.org/TR/PNG/#11tEXt)
            var json = JsonSerializer.Serialize(dto, PngMetadataJsonSerializerContext.Default.PngMetadataDto);
            return InsertTextChunk(originalImage, "md_settings", json);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to write md_settings: {ex.Message}");
            return originalImage;
        }
    }

    private static byte[] InsertTextChunk(byte[] originalImage, string keyword, string text)
    {
        // Simple check for valid PNG
        if (originalImage == null || originalImage.Length < 33 || !originalImage.AsSpan(0, 8).SequenceEqual(PngSignature))
        {
            return originalImage ?? Array.Empty<byte>();
        }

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

        // Insert after IHDR (assumed to be at index 33)
        // Signature (8) + IHDR Length (4) + IHDR Type (4) + IHDR Data (13) + IHDR CRC (4) = 33
        var result = new byte[originalImage.Length + chunkLength];
        Array.Copy(originalImage, 0, result, 0, 33);
        Array.Copy(chunk, 0, result, 33, chunkLength);
        Array.Copy(originalImage, 33, result, 33 + chunkLength, originalImage.Length - 33);

        return result;
    }

}
