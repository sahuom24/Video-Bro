using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Contexts;
using Screenbox.Core.Helpers;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Models.Subtitles;
using Screenbox.Core.ViewModels;
using Windows.Storage;

namespace Screenbox.Core.Services.Subtitles;

/// <summary>
/// Aggregates configured <see cref="ISubtitleProvider"/> implementations to search, rank, download,
/// and cache online subtitles for the active video.
/// </summary>
public sealed class OnlineSubtitleService : IOnlineSubtitleService
{
    private readonly IReadOnlyList<ISubtitleProvider> _providers;
    private readonly IFilesService _filesService;
    private readonly ISubtitleCacheService _cacheService;
    private readonly PlaybackSettingsContext _playbackSettings;
    private readonly ILogger<OnlineSubtitleService> _logger;

    public OnlineSubtitleService(
        IEnumerable<ISubtitleProvider> providers,
        IFilesService filesService,
        ISubtitleCacheService cacheService,
        PlaybackSettingsContext playbackSettings,
        ILogger<OnlineSubtitleService> logger)
    {
        _providers = providers.ToArray();
        _filesService = filesService;
        _cacheService = cacheService;
        _playbackSettings = playbackSettings;
        _logger = logger;
    }

    public async Task<SubtitleSearchQuery> BuildQueryForMediaAsync(
        MediaViewModel? media,
        string? languageOverride = null,
        CancellationToken cancellationToken = default)
    {
        string rawName = media?.Name ?? string.Empty;
        string? openSubtitlesHash = null;
        long? fileSize = null;

        if (media?.Source is IFileMediaSource fileSource)
        {
            StorageFile? file = await _filesService.ResolveFileAsync(fileSource).ConfigureAwait(false);
            if (file is not null)
            {
                rawName = file.Name;
                (string Hash, long FileSize)? hashResult =
                    await OpenSubtitlesHasher.TryComputeFileHashAsync(file, cancellationToken).ConfigureAwait(false);
                if (hashResult.HasValue)
                {
                    openSubtitlesHash = hashResult.Value.Hash;
                    fileSize = hashResult.Value.FileSize;
                }
            }
            else if (!string.IsNullOrWhiteSpace(fileSource.Path))
            {
                rawName = Path.GetFileName(fileSource.Path);
            }
        }

        ParsedMediaMetadata parsed = SubtitleMediaParser.ParseFileName(rawName);
        string title = parsed.Title;
        int? year = parsed.Year;
        int? season = parsed.Season;
        int? episode = parsed.Episode;

        if (media?.MediaInfo.VideoProperties is { } video)
        {
            if (!string.IsNullOrWhiteSpace(video.ShowName) && string.IsNullOrWhiteSpace(title))
            {
                title = video.ShowName.Trim();
            }

            if (year is null && video.Year > 0)
            {
                year = (int)video.Year;
            }

            if (season is null && int.TryParse(video.Season, out int parsedSeason) && parsedSeason > 0)
            {
                season = parsedSeason;
            }

            if (episode is null && int.TryParse(video.Episode, out int parsedEpisode) && parsedEpisode > 0)
            {
                episode = parsedEpisode;
            }
        }

        string langSetting = !string.IsNullOrWhiteSpace(languageOverride)
            ? languageOverride
            : _playbackSettings.PreferredOnlineSubtitleLanguage;

        return new SubtitleSearchQuery
        {
            Title = title,
            Year = year,
            Season = season,
            Episode = episode,
            OpenSubtitlesHash = openSubtitlesHash,
            FileSizeBytes = fileSize,
            OriginalFileName = rawName,
            Languages = SubtitleLanguageHelper.ParsePreferredLanguages(langSetting)
        };
    }

    public async Task<SubtitleSearchOutcome> SearchAsync(
        SubtitleSearchQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        List<ISubtitleProvider> activeProviders = _providers.Where(p => p.IsConfigured).ToList();
        if (activeProviders.Count == 0)
        {
            return new SubtitleSearchOutcome
            {
                ProviderErrors = (string[])["No subtitle providers are configured."]
            };
        }

        Task<(ISubtitleProvider Provider, IReadOnlyList<OnlineSubtitleResult> Results, string? Error)>[] tasks = activeProviders
            .Select(provider => QueryProviderSafeAsync(provider, query, cancellationToken))
            .ToArray();

        var outcomes = await Task.WhenAll(tasks).ConfigureAwait(false);

        List<OnlineSubtitleResult> combined = [];
        List<string> errors = [];
        List<string> queriedNames = [];

        foreach ((ISubtitleProvider provider, IReadOnlyList<OnlineSubtitleResult> results, string? error) in outcomes)
        {
            queriedNames.Add(provider.DisplayName);
            if (!string.IsNullOrEmpty(error))
            {
                errors.Add($"{provider.DisplayName}: {error}");
            }

            combined.AddRange(results);
        }

        List<OnlineSubtitleResult> ranked = RankAndDeduplicate(combined, query);
        return new SubtitleSearchOutcome
        {
            Results = ranked,
            ProviderErrors = errors,
            QueriedProviders = queriedNames
        };
    }

    public async Task<SubtitleDownloadOutcome> DownloadAndSaveAsync(
        OnlineSubtitleResult result,
        IStorageFile? sourceVideoFile,
        string? mediaLocation,
        string? mediaHash,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(result);

        ISubtitleProvider provider = _providers.FirstOrDefault(p => string.Equals(p.Id, result.ProviderId, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Unknown subtitle provider '{result.ProviderId}'.");

        DownloadedSubtitlePayload payload = await provider.DownloadAsync(result, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"'{provider.DisplayName}' returned an empty or unsupported subtitle payload.");

        return await _cacheService.SaveDownloadedSubtitleAsync(
            payload,
            sourceVideoFile,
            mediaLocation,
            mediaHash,
            result.LanguageCode,
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<(ISubtitleProvider Provider, IReadOnlyList<OnlineSubtitleResult> Results, string? Error)> QueryProviderSafeAsync(
        ISubtitleProvider provider,
        SubtitleSearchQuery query,
        CancellationToken cancellationToken)
    {
        try
        {
            IReadOnlyList<OnlineSubtitleResult> results = await provider.SearchAsync(query, cancellationToken).ConfigureAwait(false);
            return (provider, results, null);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Subtitle search failed for provider '{ProviderId}'.", provider.Id);
            return (provider, [], ex.Message);
        }
    }

    private static List<OnlineSubtitleResult> RankAndDeduplicate(
        IEnumerable<OnlineSubtitleResult> items,
        SubtitleSearchQuery query)
    {
        string[] fileTokens = !string.IsNullOrWhiteSpace(query.OriginalFileName)
            ? Path.GetFileNameWithoutExtension(query.OriginalFileName)
                .Split([' ', '.', '_', '-', '[', ']', '(', ')'], StringSplitOptions.RemoveEmptyEntries)
            : [];

        return items
            .GroupBy(i => $"{i.ProviderId}|{i.SubtitleId}|{i.FileName}", StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(x => x.IsHashMatch).First())
            .OrderByDescending(r => r.IsHashMatch)
            .ThenByDescending(r => ScoreReleaseMatch(r, fileTokens))
            .ThenByDescending(r => r.DownloadCount ?? 0)
            .ThenByDescending(r => r.Rating ?? 0)
            .Take(80)
            .ToList();
    }

    private static int ScoreReleaseMatch(OnlineSubtitleResult item, string[] fileTokens)
    {
        int score = item.ProviderId switch
        {
            "opensubtitles-api" => 25,
            "opensubtitles-legacy" => 20,
            "opensubtitles-public" => 15,
            "subdl" => 10,
            _ => 0
        };

        string release = item.ReleaseName + " " + item.FileName;
        foreach (string token in fileTokens)
        {
            if (token.Length >= 3 && release.Contains(token, StringComparison.OrdinalIgnoreCase))
            {
                score += 6;
            }
        }

        if (!item.IsHearingImpaired)
        {
            score += 2;
        }

        return score;
    }
}
