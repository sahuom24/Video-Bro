using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Screenbox.Core.Models.Subtitles;

namespace Screenbox.Core.Services.Subtitles;

/// <summary>
/// Pluggable provider contract for searching and downloading online subtitles.
/// </summary>
public interface ISubtitleProvider
{
    string Id { get; }

    string DisplayName { get; }

    bool RequiresApiKey { get; }

    bool IsConfigured { get; }

    Task<IReadOnlyList<OnlineSubtitleResult>> SearchAsync(
        SubtitleSearchQuery query,
        CancellationToken cancellationToken = default);

    Task<DownloadedSubtitlePayload?> DownloadAsync(
        OnlineSubtitleResult result,
        CancellationToken cancellationToken = default);
}
