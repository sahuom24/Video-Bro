using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Models.Subtitles;
using Windows.Storage;

namespace Screenbox.Core.Services.Subtitles;

/// <summary>
/// UWP-safe subtitle persistence service that tries saving beside the video file first and
/// transparently falls back to <c>ApplicationData.Current.LocalFolder\SubtitlesCache</c> on permission blocks.
/// </summary>
public sealed class SubtitleCacheService : ISubtitleCacheService
{
    private readonly ILogger<SubtitleCacheService> _logger;

    /// <summary>
    /// Gets or sets the fallback cache root directory. Defaults lazily to <c>ApplicationData.Current.LocalFolder\SubtitlesCache</c>.
    /// </summary>
    public string CacheRootPath { get; set; } = string.Empty;

    public SubtitleCacheService(ILogger<SubtitleCacheService> logger)
    {
        _logger = logger;
    }

    [WinRT.DynamicWindowsRuntimeCast(typeof(StorageFile))]
    public async Task<SubtitleDownloadOutcome> SaveDownloadedSubtitleAsync(
        DownloadedSubtitlePayload payload,
        IStorageFile? sourceVideoFile,
        string? mediaLocation,
        string? mediaHash,
        string languageCode,
        CancellationToken cancellationToken = default)
    {
        string targetFileName = BuildTargetFileName(sourceVideoFile?.Name ?? mediaLocation, payload, languageCode);

        // 1. Try saving beside the video file if UWP storage permissions allow folder write.
        if (sourceVideoFile is StorageFile videoStorageFile)
        {
            StorageFile? sidecarFile = await TrySaveNextToVideoAsync(videoStorageFile, targetFileName, payload.Content, cancellationToken)
                .ConfigureAwait(false);
            if (sidecarFile is not null)
            {
                return new SubtitleDownloadOutcome
                {
                    File = sidecarFile,
                    SavedNextToVideo = true,
                    SavedLocationPath = sidecarFile.Path
                };
            }
        }

        // 2. Fallback: save inside LocalFolder\SubtitlesCache keyed by hash/path.
        LocalSubtitleCacheStore store = new(ResolveCacheRootPath());
        string cachedPath = await store.SaveAsync(
            mediaHash,
            mediaLocation ?? sourceVideoFile?.Path,
            targetFileName,
            payload.Content,
            cancellationToken).ConfigureAwait(false);

        StorageFile cachedFile = await StorageFile.GetFileFromPathAsync(cachedPath).AsTask(cancellationToken).ConfigureAwait(false);
        return new SubtitleDownloadOutcome
        {
            File = cachedFile,
            SavedNextToVideo = false,
            SavedLocationPath = cachedPath
        };
    }

    public async Task<IReadOnlyList<StorageFile>> GetCachedSubtitlesAsync(
        IStorageFile? sourceVideoFile,
        string? mediaLocation,
        string? mediaHash,
        CancellationToken cancellationToken = default)
    {
        LocalSubtitleCacheStore store = new(ResolveCacheRootPath());
        IReadOnlyList<string> paths = await store.GetCachedFilePathsAsync(
            mediaHash,
            mediaLocation ?? sourceVideoFile?.Path,
            cancellationToken).ConfigureAwait(false);

        if (paths.Count == 0)
        {
            return [];
        }

        List<StorageFile> files = [];
        foreach (string path in paths)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            try
            {
                StorageFile file = await StorageFile.GetFileFromPathAsync(path).AsTask(cancellationToken).ConfigureAwait(false);
                files.Add(file);
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Could not open cached subtitle file '{Path}'.", path);
            }
        }

        return files;
    }

    internal static string BuildTargetFileName(
        string? videoNameOrPath,
        DownloadedSubtitlePayload payload,
        string languageCode)
    {
        string ext = string.IsNullOrWhiteSpace(payload.Extension) ? ".srt" : payload.Extension;
        if (!ext.StartsWith('.'))
        {
            ext = "." + ext;
        }

        string videoStem = !string.IsNullOrWhiteSpace(videoNameOrPath)
            ? Path.GetFileNameWithoutExtension(videoNameOrPath)
            : Path.GetFileNameWithoutExtension(payload.FileName);

        if (string.IsNullOrWhiteSpace(videoStem))
        {
            videoStem = "subtitle";
        }

        foreach (char c in Path.GetInvalidFileNameChars())
        {
            videoStem = videoStem.Replace(c, '_');
        }

        string langSuffix = string.IsNullOrWhiteSpace(languageCode) || string.Equals(languageCode, "all", StringComparison.OrdinalIgnoreCase)
            ? string.Empty
            : $".{languageCode.Trim().ToLowerInvariant()}";

        return $"{videoStem}{langSuffix}{ext}";
    }

    private async Task<StorageFile?> TrySaveNextToVideoAsync(
        StorageFile videoStorageFile,
        string targetFileName,
        byte[] content,
        CancellationToken cancellationToken)
    {
        try
        {
            StorageFolder? parent = await videoStorageFile.GetParentAsync().AsTask(cancellationToken).ConfigureAwait(false);
            if (parent is null)
            {
                return null;
            }

            StorageFile subtitleFile = await parent
                .CreateFileAsync(targetFileName, CreationCollisionOption.ReplaceExisting)
                .AsTask(cancellationToken)
                .ConfigureAwait(false);

            await FileIO.WriteBytesAsync(subtitleFile, content).AsTask(cancellationToken).ConfigureAwait(false);
            return subtitleFile;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Cannot write subtitle beside '{VideoName}' due to UWP sandbox permissions; falling back to app-local cache.", videoStorageFile.Name);
            return null;
        }
    }

    private string ResolveCacheRootPath()
    {
        if (!string.IsNullOrWhiteSpace(CacheRootPath))
        {
            return CacheRootPath;
        }

        try
        {
            CacheRootPath = Path.Combine(ApplicationData.Current.LocalFolder.Path, "SubtitlesCache");
        }
        catch (Exception)
        {
            CacheRootPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "VideoBro",
                "SubtitlesCache");
        }

        return CacheRootPath;
    }
}
