using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Screenbox.Core.Helpers;
using Screenbox.Core.Models.Serialization;
using Screenbox.Core.Models.Subtitles;

namespace Screenbox.Core.Services.Subtitles;

/// <summary>
/// No-account-required public OpenSubtitles provider using the OpenSubtitles v3 public endpoint
/// paired with IMDb ID resolution and 64-bit OpenSubtitles media hash matching.
/// </summary>
public sealed class StremioOpenSubtitlesProvider : ISubtitleProvider
{
    private const string BaseUrl = "https://opensubtitles-v3.strem.io/subtitles";

    private readonly HttpClient _httpClient;
    private readonly IImdbTitleLookupService _imdbLookup;

    public string Id => "opensubtitles-public";

    public string DisplayName => "OpenSubtitles (Public)";

    public bool RequiresApiKey => false;

    public bool IsConfigured => true;

    public StremioOpenSubtitlesProvider(HttpClient httpClient, IImdbTitleLookupService imdbLookup)
    {
        _httpClient = httpClient;
        _imdbLookup = imdbLookup;
    }

    public async Task<IReadOnlyList<OnlineSubtitleResult>> SearchAsync(
        SubtitleSearchQuery query,
        CancellationToken cancellationToken = default)
    {
        string? imdbId = !string.IsNullOrWhiteSpace(query.ImdbId)
            ? query.ImdbId
            : await _imdbLookup.FindImdbIdAsync(query.Title, query.Year, query.IsEpisode, cancellationToken).ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(imdbId))
        {
            return [];
        }

        string mediaType = query.IsEpisode ? "series" : "movie";
        string resourceId = query.IsEpisode
            ? $"{imdbId}:{query.Season!.Value.ToString(CultureInfo.InvariantCulture)}:{query.Episode!.Value.ToString(CultureInfo.InvariantCulture)}"
            : imdbId;

        string extraSegment = string.Empty;
        if (!string.IsNullOrWhiteSpace(query.OpenSubtitlesHash) && query.FileSizeBytes is > 0)
        {
            extraSegment = $"/videoHash={Uri.EscapeDataString(query.OpenSubtitlesHash)}&videoSize={query.FileSizeBytes.Value.ToString(CultureInfo.InvariantCulture)}";
        }

        string url = $"{BaseUrl}/{mediaType}/{resourceId}{extraSegment}.json";
        using HttpRequestMessage request = new(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation("User-Agent", "VideoBro/1.0");
        request.Headers.TryAddWithoutValidation("Accept", "application/json");

        using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        string json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        StremioSubtitlesResponseDto? dto = JsonSerializer.Deserialize(json, SubtitleJsonContext.Default.StremioSubtitlesResponseDto);
        return ParseSearchResponse(dto, query.Languages);
    }

    public async Task<DownloadedSubtitlePayload?> DownloadAsync(
        OnlineSubtitleResult result,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(result.DownloadKeyOrUrl))
        {
            return null;
        }

        using HttpRequestMessage request = new(HttpMethod.Get, result.DownloadKeyOrUrl);
        request.Headers.TryAddWithoutValidation("User-Agent", "VideoBro/1.0");

        using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        byte[] rawBytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        return SubtitleArchiveExtractor.Extract(rawBytes, result.FileName, result.ReleaseName);
    }

    public static IReadOnlyList<OnlineSubtitleResult> ParseSearchResponse(
        StremioSubtitlesResponseDto? dto,
        IReadOnlyList<string>? requestedLanguages)
    {
        if (dto?.Subtitles is null || dto.Subtitles.Count == 0)
        {
            return [];
        }

        List<OnlineSubtitleResult> results = [];
        foreach (StremioSubtitleItemDto item in dto.Subtitles)
        {
            if (string.IsNullOrWhiteSpace(item.Url))
            {
                continue;
            }

            if (!SubtitleLanguageHelper.MatchesLanguageFilter(item.Lang, requestedLanguages))
            {
                continue;
            }

            string langCode = SubtitleLanguageHelper.NormalizeToTwoLetter(item.Lang);
            string fileName = !string.IsNullOrWhiteSpace(item.SubtitleFileName)
                ? item.SubtitleFileName
                : (!string.IsNullOrWhiteSpace(item.MovieReleaseName) ? $"{item.MovieReleaseName}.srt" : $"subtitle_{item.Id ?? "0"}.srt");

            string ext = Path.GetExtension(fileName).TrimStart('.').ToLowerInvariant();
            if (string.IsNullOrEmpty(ext))
            {
                ext = "srt";
            }

            bool isHashMatch = string.Equals(item.MatchType, "h", StringComparison.OrdinalIgnoreCase);

            results.Add(new OnlineSubtitleResult
            {
                ProviderId = "opensubtitles-public",
                ProviderDisplayName = "OpenSubtitles (Public)",
                SubtitleId = item.Id ?? item.Url,
                FileName = fileName,
                ReleaseName = !string.IsNullOrWhiteSpace(item.MovieReleaseName) ? item.MovieReleaseName : fileName,
                LanguageCode = langCode,
                LanguageName = SubtitleLanguageHelper.GetDisplayName(langCode),
                IsHashMatch = isHashMatch,
                IsHearingImpaired = item.HearingImpaired ?? false,
                Format = ext,
                DownloadKeyOrUrl = item.Url
            });
        }

        return results;
    }
}
