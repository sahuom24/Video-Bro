using System;
using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Windows.Storage;

namespace Screenbox.Core.Helpers;

/// <summary>
/// Computes the standard 64-bit OpenSubtitles media hash (file size + sum of first 64 KB + sum of last 64 KB).
/// </summary>
public static class OpenSubtitlesHasher
{
    public const int ChunkSizeBytes = 65536;

    /// <summary>
    /// Computes the 16-character lowercase hexadecimal OpenSubtitles hash for <paramref name="stream"/>.
    /// </summary>
    /// <param name="stream">A readable, seekable stream of at least 65,536 bytes.</param>
    /// <returns>The 16-character lowercase hexadecimal hash.</returns>
    public static string ComputeHash(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead || !stream.CanSeek)
        {
            throw new ArgumentException("Stream must be readable and seekable.", nameof(stream));
        }

        long streamLength = stream.Length;
        if (streamLength < ChunkSizeBytes)
        {
            throw new ArgumentException($"Stream must be at least {ChunkSizeBytes} bytes to compute an OpenSubtitles hash.", nameof(stream));
        }

        ulong hash = unchecked((ulong)streamLength);
        byte[] buffer = new byte[ChunkSizeBytes];

        stream.Position = 0;
        ReadExactly(stream, buffer);
        hash = unchecked(hash + SumLittleEndianUInt64Words(buffer));

        stream.Position = streamLength - ChunkSizeBytes;
        ReadExactly(stream, buffer);
        hash = unchecked(hash + SumLittleEndianUInt64Words(buffer));

        return hash.ToString("x16", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Computes the 64-bit OpenSubtitles hash and byte length when <paramref name="stream"/> is valid and seekable;
    /// otherwise returns <see langword="null"/>.
    /// </summary>
    public static async Task<(string Hash, long FileSize)?> TryComputeHashAsync(
        Stream? stream,
        CancellationToken cancellationToken = default)
    {
        if (stream is null || !stream.CanRead || !stream.CanSeek)
        {
            return null;
        }

        long streamLength;
        try
        {
            streamLength = stream.Length;
        }
        catch (Exception)
        {
            return null;
        }

        if (streamLength < ChunkSizeBytes)
        {
            return null;
        }

        byte[] head = new byte[ChunkSizeBytes];
        byte[] tail = new byte[ChunkSizeBytes];

        stream.Position = 0;
        await ReadExactlyAsync(stream, head, cancellationToken).ConfigureAwait(false);

        stream.Position = streamLength - ChunkSizeBytes;
        await ReadExactlyAsync(stream, tail, cancellationToken).ConfigureAwait(false);

        ulong hash = unchecked((ulong)streamLength);
        hash = unchecked(hash + SumLittleEndianUInt64Words(head));
        hash = unchecked(hash + SumLittleEndianUInt64Words(tail));

        return (hash.ToString("x16", CultureInfo.InvariantCulture), streamLength);
    }

    /// <summary>
    /// Safely opens a UWP <see cref="IStorageFile"/> read stream and computes its OpenSubtitles hash and file size.
    /// Returns <see langword="null"/> if the file is inaccessible, non-seekable, or smaller than 64 KB.
    /// </summary>
    public static async Task<(string Hash, long FileSize)?> TryComputeFileHashAsync(
        IStorageFile? file,
        CancellationToken cancellationToken = default)
    {
        if (file is null)
        {
            return null;
        }

        try
        {
            using var randomAccessStream = await file.OpenReadAsync().AsTask(cancellationToken).ConfigureAwait(false);
            using Stream stream = randomAccessStream.AsStreamForRead();
            return await TryComputeHashAsync(stream, cancellationToken).ConfigureAwait(false);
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

    private static ulong SumLittleEndianUInt64Words(ReadOnlySpan<byte> buffer)
    {
        ulong sum = 0;
        for (int offset = 0; offset <= buffer.Length - sizeof(ulong); offset += sizeof(ulong))
        {
            sum = unchecked(sum + BinaryPrimitives.ReadUInt64LittleEndian(buffer.Slice(offset, sizeof(ulong))));
        }

        return sum;
    }

    private static void ReadExactly(Stream stream, byte[] buffer)
    {
        int totalRead = 0;
        while (totalRead < buffer.Length)
        {
            int read = stream.Read(buffer, totalRead, buffer.Length - totalRead);
            if (read <= 0)
            {
                throw new EndOfStreamException("Unexpected end of stream while computing OpenSubtitles hash.");
            }

            totalRead += read;
        }
    }

    private static async Task ReadExactlyAsync(Stream stream, byte[] buffer, CancellationToken cancellationToken)
    {
        int totalRead = 0;
        while (totalRead < buffer.Length)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(totalRead, buffer.Length - totalRead), cancellationToken)
                .ConfigureAwait(false);
            if (read <= 0)
            {
                throw new EndOfStreamException("Unexpected end of stream while computing OpenSubtitles hash.");
            }

            totalRead += read;
        }
    }
}
