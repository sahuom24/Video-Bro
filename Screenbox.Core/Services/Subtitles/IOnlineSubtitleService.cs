using System.Threading;
using System.Threading.Tasks;
using Screenbox.Core.Models.Subtitles;
using Screenbox.Core.ViewModels;
using Windows.Storage;

namespace Screenbox.Core.Services.Subtitles;

/// <summary>
/// Coordinates online subtitle metadata preparation, multi-provider search, and UWP-safe download/caching.
/// </summary>
public interface IOnlineSubtitleService
{
    Task<SubtitleSearchQuery> BuildQueryForMediaAsync(
        MediaViewModel? media,
        string? languageOverride = null,
        CancellationToken cancellationToken = default);

    Task<SubtitleSearchOutcome> SearchAsync(
        SubtitleSearchQuery query,
        CancellationToken cancellationToken = default);

    Task<SubtitleDownloadOutcome> DownloadAndSaveAsync(
        OnlineSubtitleResult result,
        IStorageFile? sourceVideoFile,
        string? mediaLocation,
        string? mediaHash,
        CancellationToken cancellationToken = default);
}
