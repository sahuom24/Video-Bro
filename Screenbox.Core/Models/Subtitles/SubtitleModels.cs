using System;
using System.Collections.Generic;
using Windows.Storage;

namespace Screenbox.Core.Models.Subtitles;

/// <summary>
/// Represents search parameters for querying online subtitle providers.
/// </summary>
public sealed class SubtitleSearchQuery
{
    public string Title { get; init; } = string.Empty;

    public int? Year { get; init; }

    public int? Season { get; init; }

    public int? Episode { get; init; }

    public string? OpenSubtitlesHash { get; init; }

    public long? FileSizeBytes { get; init; }

    public IReadOnlyList<string> Languages { get; init; } = (string[])["en"];

    public string? OriginalFileName { get; init; }

    public string? ImdbId { get; init; }

    public bool IsEpisode => Season is > 0 && Episode is > 0;
}

/// <summary>
/// Represents a single subtitle match returned by an online subtitle provider.
/// </summary>
[WinRT.GeneratedBindableCustomProperty]
public sealed partial class OnlineSubtitleResult
{
    public required string ProviderId { get; init; }

    public required string ProviderDisplayName { get; init; }

    public required string SubtitleId { get; init; }

    public required string FileName { get; init; }

    public string ReleaseName { get; init; } = string.Empty;

    public string LanguageCode { get; init; } = "en";

    public string LanguageName { get; init; } = "English";

    public bool IsHashMatch { get; init; }

    public bool IsHearingImpaired { get; init; }

    public string Format { get; init; } = "srt";

    public string FormatDisplay => string.IsNullOrWhiteSpace(Format) ? "SRT" : Format.ToUpperInvariant();

    public int? DownloadCount { get; init; }

    public double? Rating { get; init; }

    public string DownloadKeyOrUrl { get; init; } = string.Empty;

    public string DisplayTitle =>
        !string.IsNullOrWhiteSpace(ReleaseName) &&
        !string.Equals(ReleaseName, FileName, StringComparison.OrdinalIgnoreCase)
            ? ReleaseName
            : FileName;
}

/// <summary>
/// Represents the aggregated result of an online subtitle search across providers.
/// </summary>
public sealed class SubtitleSearchOutcome
{
    public IReadOnlyList<OnlineSubtitleResult> Results { get; init; } = [];

    public IReadOnlyList<string> ProviderErrors { get; init; } = [];

    public IReadOnlyList<string> QueriedProviders { get; init; } = [];
}

/// <summary>
/// Represents downloaded and extracted subtitle payload bytes ready to persist and load.
/// </summary>
public sealed class DownloadedSubtitlePayload
{
    public required string FileName { get; init; }

    public required string Extension { get; init; }

    public required byte[] Content { get; init; }
}

/// <summary>
/// Represents the persisted subtitle file after downloading and saving locally.
/// </summary>
public sealed class SubtitleDownloadOutcome
{
    public required StorageFile File { get; init; }

    public required bool SavedNextToVideo { get; init; }

    public required string SavedLocationPath { get; init; }
}

/// <summary>
/// Represents a selectable subtitle language filter entry.
/// </summary>
/// <summary>
/// Represents a subtitle search language choice selectable in the UI.
/// </summary>
[WinRT.GeneratedBindableCustomProperty]
public sealed partial class SubtitleLanguageOption
{
    public SubtitleLanguageOption(string code, string displayName)
    {
        Code = code;
        DisplayName = displayName;
    }

    public string Code { get; }

    public string DisplayName { get; }
}
