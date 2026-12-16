using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Screenbox.Core.Models.Serialization;

namespace Screenbox.Core.Services.Subtitles;

/// <summary>
/// Pure filesystem store for caching downloaded subtitles inside a writable app-local directory
/// when UWP sandbox permissions block writing next to the original video file.
/// </summary>
public sealed class LocalSubtitleCacheStore
{
    private const string ManifestFileName = "manifest.json";

    private readonly string _rootCacheDirectory;
    private readonly SemaphoreSlim _manifestLock = new(1, 1);

    public LocalSubtitleCacheStore(string rootCacheDirectory)
    {
        _rootCacheDirectory = rootCacheDirectory;
    }

    public static string ComputeCacheKey(string? mediaHash, string? mediaPath)
    {
        if (!string.IsNullOrWhiteSpace(mediaHash))
        {
            return $"hash_{mediaHash.Trim().ToLowerInvariant()}";
        }

        string pathKey = !string.IsNullOrWhiteSpace(mediaPath)
            ? mediaPath.Trim().ToLowerInvariant()
            : "unknown";
        byte[] hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(pathKey));
        return "path_" + Convert.ToHexString(hashBytes[..8]).ToLowerInvariant();
    }

    public async Task<string> SaveAsync(
        string? mediaHash,
        string? mediaPath,
        string subtitleFileName,
        byte[] content,
        CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(_rootCacheDirectory);

        string cacheKey = ComputeCacheKey(mediaHash, mediaPath);
        string entryDir = Path.Combine(_rootCacheDirectory, cacheKey);
        Directory.CreateDirectory(entryDir);

        string safeFileName = SanitizeFileName(subtitleFileName);
        string targetPath = Path.Combine(entryDir, safeFileName);
        await File.WriteAllBytesAsync(targetPath, content, cancellationToken).ConfigureAwait(false);

        await UpdateManifestAsync(cacheKey, safeFileName, mediaPath, mediaHash, cancellationToken).ConfigureAwait(false);
        return targetPath;
    }

    public async Task<IReadOnlyList<string>> GetCachedFilePathsAsync(
        string? mediaHash,
        string? mediaPath,
        CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(_rootCacheDirectory))
        {
            return [];
        }

        HashSet<string> candidateKeys = new(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(mediaHash))
        {
            candidateKeys.Add(ComputeCacheKey(mediaHash, null));
        }

        if (!string.IsNullOrWhiteSpace(mediaPath))
        {
            candidateKeys.Add(ComputeCacheKey(null, mediaPath));
        }

        SubtitleCacheManifestDto manifest = await ReadManifestAsync(cancellationToken).ConfigureAwait(false);
        foreach (SubtitleCacheEntryDto entry in manifest.Entries)
        {
            bool hashMatch = !string.IsNullOrWhiteSpace(mediaHash) &&
                             string.Equals(entry.MediaHash, mediaHash, StringComparison.OrdinalIgnoreCase);
            bool pathMatch = !string.IsNullOrWhiteSpace(mediaPath) &&
                             string.Equals(entry.MediaPath, mediaPath, StringComparison.OrdinalIgnoreCase);
            if (hashMatch || pathMatch)
            {
                candidateKeys.Add(entry.CacheKey);
            }
        }

        List<string> files = [];
        foreach (string key in candidateKeys)
        {
            string entryDir = Path.Combine(_rootCacheDirectory, key);
            if (!Directory.Exists(entryDir))
            {
                continue;
            }

            foreach (string filePath in Directory.EnumerateFiles(entryDir))
            {
                if (!files.Contains(filePath, StringComparer.OrdinalIgnoreCase))
                {
                    files.Add(filePath);
                }
            }
        }

        return files;
    }

    private async Task UpdateManifestAsync(
        string cacheKey,
        string fileName,
        string? mediaPath,
        string? mediaHash,
        CancellationToken cancellationToken)
    {
        await _manifestLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            SubtitleCacheManifestDto manifest = await ReadManifestInternalAsync(cancellationToken).ConfigureAwait(false);

            bool exists = manifest.Entries.Any(e =>
                string.Equals(e.CacheKey, cacheKey, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(e.FileName, fileName, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(e.MediaPath, mediaPath, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(e.MediaHash, mediaHash, StringComparison.OrdinalIgnoreCase));

            if (!exists)
            {
                manifest.Entries.Add(new SubtitleCacheEntryDto
                {
                    CacheKey = cacheKey,
                    FileName = fileName,
                    MediaPath = mediaPath,
                    MediaHash = mediaHash
                });

                string manifestPath = Path.Combine(_rootCacheDirectory, ManifestFileName);
                string json = JsonSerializer.Serialize(manifest, SubtitleJsonContext.Default.SubtitleCacheManifestDto);
                await File.WriteAllTextAsync(manifestPath, json, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            _manifestLock.Release();
        }
    }

    private async Task<SubtitleCacheManifestDto> ReadManifestAsync(CancellationToken cancellationToken)
    {
        await _manifestLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await ReadManifestInternalAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _manifestLock.Release();
        }
    }

    private async Task<SubtitleCacheManifestDto> ReadManifestInternalAsync(CancellationToken cancellationToken)
    {
        string manifestPath = Path.Combine(_rootCacheDirectory, ManifestFileName);
        if (!File.Exists(manifestPath))
        {
            return new SubtitleCacheManifestDto();
        }

        try
        {
            string json = await File.ReadAllTextAsync(manifestPath, cancellationToken).ConfigureAwait(false);
            return JsonSerializer.Deserialize(json, SubtitleJsonContext.Default.SubtitleCacheManifestDto)
                   ?? new SubtitleCacheManifestDto();
        }
        catch (Exception)
        {
            return new SubtitleCacheManifestDto();
        }
    }

    private static string SanitizeFileName(string fileName)
    {
        string name = Path.GetFileName(fileName);
        if (string.IsNullOrWhiteSpace(name))
        {
            return "subtitle.srt";
        }

        foreach (char c in Path.GetInvalidFileNameChars())
        {
            name = name.Replace(c, '_');
        }

        return name;
    }
}
