using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Helpers;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Playback;
using Windows.Media.Editing;
using Windows.Media.Playback;
using Windows.Storage;
using Windows.Storage.FileProperties;
using Windows.Storage.Streams;

namespace Screenbox.Core.Services;

/// <summary>
/// Extracts embedded artwork and video frame thumbnails via Windows Storage, MediaComposition,
/// and cached active-player snapshot fallback for formats lacking native shell codecs (such as H.265/AV1 MKV).
/// </summary>
public sealed class MediaThumbnailService : IMediaThumbnailService
{
    private const string CacheFolderName = "Thumbs";
    private readonly IFilesService _filesService;
    private readonly ILogger<MediaThumbnailService> _logger;
    private readonly SemaphoreSlim _extractGate = new(2, 2);

    public MediaThumbnailService(IFilesService filesService, ILogger<MediaThumbnailService> logger)
    {
        _filesService = filesService;
        _logger = logger;
    }

    /// <summary>
    /// Retrieves a thumbnail image stream from the specified <paramref name="file"/>.
    /// </summary>
    public async Task<IRandomAccessStream?> GetThumbnailStreamAsync(
        StorageFile file,
        uint requestedSize = 1280,
        CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested || !file.IsAvailable)
        {
            return null;
        }

        bool isVideo = file.IsSupportedVideo();
        string? cacheKey = null;
        if (isVideo)
        {
            cacheKey = await TryGetFileCacheKeyAsync(file);
            if (cacheKey is not null && await TryOpenCachedThumbnailAsync(cacheKey) is { } cachedStream)
            {
                return cachedStream;
            }
        }

        if (isVideo && await TryGetShellThumbnailAsync(file, ThumbnailMode.VideosView, requestedSize, cancellationToken) is { } videoThumb)
        {
            return videoThumb;
        }

        if (await TryGetShellThumbnailAsync(file, ThumbnailMode.SingleItem, requestedSize, cancellationToken) is { } singleThumb)
        {
            return singleThumb;
        }

        if (isVideo && !cancellationToken.IsCancellationRequested)
        {
            return await TryExtractViaMediaCompositionAsync(file, cacheKey, cancellationToken);
        }

        return null;
    }

    /// <summary>
    /// Retrieves a thumbnail image stream from the specified <paramref name="fileSource"/>.
    /// </summary>
    public async Task<IRandomAccessStream?> GetThumbnailStreamAsync(
        IFileMediaSource fileSource,
        uint requestedSize = 1280,
        CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return null;
        }

        StorageFile? file = await _filesService.ResolveFileAsync(fileSource);
        if (file is null)
        {
            return null;
        }

        return await GetThumbnailStreamAsync(file, requestedSize, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IRandomAccessStream?> GetThumbnailStreamAsync(
        IMediaSource source,
        uint requestedSize = 1280,
        CancellationToken cancellationToken = default)
    {
        if (source is IFileMediaSource fileSource)
        {
            return await GetThumbnailStreamAsync(fileSource, requestedSize, cancellationToken);
        }

        return null;
    }

    /// <inheritdoc/>
    public async Task<IRandomAccessStream?> CaptureFromActivePlayerAsync(
        IMediaSource source,
        IMediaPlayer player,
        CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested ||
            player.NaturalVideoHeight == 0 ||
            player.PlaybackState is not (MediaPlaybackState.Playing or MediaPlaybackState.Paused))
        {
            return null;
        }

        string? cacheDir = TryGetCacheDirectory();
        if (string.IsNullOrEmpty(cacheDir))
        {
            return null;
        }

        string cacheKey = await ResolveSourceCacheKeyAsync(source);
        if (await TryOpenCachedThumbnailAsync(cacheKey) is { } existing)
        {
            return existing;
        }

        string tempDir = Path.Combine(cacheDir, $"tmp_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            if (!player.TryTakeSnapshot(tempDir, 640))
            {
                return null;
            }

            // Wait briefly for LibVLC async snapshot write to flush.
            string? snapshotFile = null;
            for (int attempt = 0; attempt < 6; attempt++)
            {
                if (cancellationToken.IsCancellationRequested) return null;
                string[] files = Directory.GetFiles(tempDir);
                if (files.Length > 0 && new FileInfo(files[0]).Length > 0)
                {
                    snapshotFile = files[0];
                    break;
                }

                await Task.Delay(80, cancellationToken);
            }

            if (snapshotFile is null)
            {
                return null;
            }

            string targetPath = Path.Combine(cacheDir, $"{cacheKey}.thumb");
            File.Copy(snapshotFile, targetPath, overwrite: true);
            StorageFile cached = await StorageFile.GetFileFromPathAsync(targetPath);
            return await cached.OpenReadAsync();
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Active player thumbnail capture failed for '{Location}'.", source.Location);
            return null;
        }
        finally
        {
            try
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
            catch
            {
                // Best-effort cleanup of temp snapshot folder.
            }
        }
    }

    private async Task<IRandomAccessStream?> TryGetShellThumbnailAsync(
        StorageFile file,
        ThumbnailMode mode,
        uint requestedSize,
        CancellationToken cancellationToken)
    {
        try
        {
            StorageItemThumbnail? source = await file.GetThumbnailAsync(
                mode,
                requestedSize,
                ThumbnailOptions.UseCurrentScale);

            if (cancellationToken.IsCancellationRequested)
            {
                source?.Dispose();
                return null;
            }

            if (source is { Type: ThumbnailType.Image })
            {
                return source;
            }

            source?.Dispose();
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception e) when (IsExpectedThumbnailHResult(e.HResult))
        {
            // Expected transient WinRT shell thumbnail failures.
        }
        catch (Exception e)
        {
            _logger.LogDebug(e, "Shell thumbnail ({Mode}) unavailable for '{FileType}'.", mode, file.FileType);
        }

        return null;
    }

    private async Task<IRandomAccessStream?> TryExtractViaMediaCompositionAsync(
        StorageFile file,
        string? cacheKey,
        CancellationToken cancellationToken)
    {
        bool acquired = false;
        try
        {
            await _extractGate.WaitAsync(cancellationToken);
            acquired = true;

            if (cancellationToken.IsCancellationRequested)
            {
                return null;
            }

            MediaClip clip = await MediaClip.CreateFromFileAsync(file);
            if (cancellationToken.IsCancellationRequested)
            {
                return null;
            }

            var composition = new MediaComposition();
            composition.Clips.Add(clip);

            TimeSpan capturePoint = clip.OriginalDuration > TimeSpan.FromSeconds(10)
                ? TimeSpan.FromTicks(Math.Clamp(clip.OriginalDuration.Ticks / 10, TimeSpan.FromSeconds(2).Ticks, TimeSpan.FromSeconds(30).Ticks))
                : TimeSpan.FromMilliseconds(Math.Max(0, clip.OriginalDuration.TotalMilliseconds * 0.2));

            var thumbStream = await composition.GetThumbnailAsync(
                capturePoint,
                640,
                0,
                VideoFramePrecision.NearestKeyFrame);

            if (thumbStream is null)
            {
                return null;
            }

            if (cacheKey is not null)
            {
                await TrySaveStreamToCacheAsync(cacheKey, thumbStream);
                thumbStream.Seek(0);
            }

            return thumbStream;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "MediaComposition thumbnail fallback skipped for '{FileType}'.", file.FileType);
            return null;
        }
        finally
        {
            if (acquired)
            {
                _extractGate.Release();
            }
        }
    }

    private async Task<string> ResolveSourceCacheKeyAsync(IMediaSource source)
    {
        if (source is IFileMediaSource fileSource)
        {
            StorageFile? resolved = await _filesService.ResolveFileAsync(fileSource);
            if (resolved is not null && await TryGetFileCacheKeyAsync(resolved) is { } fileKey)
            {
                return fileKey;
            }
        }

        return HashKey(source.Location);
    }

    private static async Task<string?> TryGetFileCacheKeyAsync(StorageFile file)
    {
        try
        {
            BasicProperties props = await file.GetBasicPropertiesAsync();
            string basis = string.IsNullOrEmpty(file.Path) ? file.Name : file.Path;
            return HashKey($"{basis}|{props.Size}|{props.DateModified.UtcTicks}");
        }
        catch
        {
            return string.IsNullOrEmpty(file.Path) ? null : HashKey(file.Path);
        }
    }

    private static async Task<IRandomAccessStream?> TryOpenCachedThumbnailAsync(string cacheKey)
    {
        string? cacheDir = TryGetCacheDirectory();
        if (string.IsNullOrEmpty(cacheDir))
        {
            return null;
        }

        string path = Path.Combine(cacheDir, $"{cacheKey}.thumb");
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            StorageFile cached = await StorageFile.GetFileFromPathAsync(path);
            return await cached.OpenReadAsync();
        }
        catch
        {
            return null;
        }
    }

    private static async Task TrySaveStreamToCacheAsync(string cacheKey, IRandomAccessStream source)
    {
        string? cacheDir = TryGetCacheDirectory();
        if (string.IsNullOrEmpty(cacheDir))
        {
            return;
        }

        try
        {
            string targetPath = Path.Combine(cacheDir, $"{cacheKey}.thumb");
            using Stream readStream = source.AsStreamForRead();
            readStream.Position = 0;
            using FileStream fs = File.Create(targetPath);
            await readStream.CopyToAsync(fs);
        }
        catch
        {
            // Non-fatal: cache write failure still returns the live thumbnail stream.
        }
    }

    private static string? TryGetCacheDirectory()
    {
        try
        {
            string dir = Path.Combine(ApplicationData.Current.LocalCacheFolder.Path, CacheFolderName);
            Directory.CreateDirectory(dir);
            return dir;
        }
        catch
        {
            // ApplicationData.Current is unavailable in non-packaged unit tests.
            return null;
        }
    }

    private static string HashKey(string input)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static bool IsExpectedThumbnailHResult(int hresult)
    {
        const int E_PENDING = unchecked((int)0x8000000A);
        const int RPC_S_SERVER_UNAVAILABLE = unchecked((int)0x800706BA);
        return hresult == E_PENDING || hresult == RPC_S_SERVER_UNAVAILABLE;
    }
}
