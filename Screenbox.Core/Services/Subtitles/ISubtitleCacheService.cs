using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Screenbox.Core.Models.Subtitles;
using Windows.Storage;

namespace Screenbox.Core.Services.Subtitles;

/// <summary>
/// Persists downloaded subtitle files beside the source video when writable, or seamlessly falls back
/// to the app-local cache folder when UWP sandbox permissions restrict folder writes.
/// </summary>
public interface ISubtitleCacheService
{
    Task<SubtitleDownloadOutcome> SaveDownloadedSubtitleAsync(
        DownloadedSubtitlePayload payload,
        IStorageFile? sourceVideoFile,
        string? mediaLocation,
        string? mediaHash,
        string languageCode,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<StorageFile>> GetCachedSubtitlesAsync(
        IStorageFile? sourceVideoFile,
        string? mediaLocation,
        string? mediaHash,
        CancellationToken cancellationToken = default);
}
