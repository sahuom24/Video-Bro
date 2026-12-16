using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Screenbox.Core.Helpers;
using Screenbox.Core.Models.Serialization;
using Screenbox.Core.Models.Subtitles;

namespace Screenbox.Core.Services.Subtitles;

/// <summary>
/// No-account-required subtitle provider querying <c>rest.opensubtitles.org</c> by 64-bit media hash,
/// movie title, or TV series/season/episode, and extracting gzipped/zipped subtitle downloads.
/// </summary>
public sealed class OpenSubtitlesLegacyRestProvider : ISubtitleProvider
{
    private const string SearchBaseUrl = "https://rest.opensubtitles.org/search";
    private const string UserAgentHeader = "TemporaryUserAgent";

    private readonly HttpClient _httpClient;

    public string Id => "opensubtitles-legacy";

    public string DisplayName => "OpenSubtitles (Direct)";

    public bool RequiresApiKey => false;

    public bool IsConfigured => true;

    public OpenSubtitlesLegacyRestProvider(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<IReadOnlyList<OnlineSubtitleResult>> SearchAsync(
        SubtitleSearchQuery query,
        CancellationToken cancellationToken = default)
    {
        List<OnlineSubtitleResult> combined = [];

        string[] threeLetterLangs = query.Languages
            .Where(l => !string.Equals(l, "all", StringComparison.OrdinalIgnoreCase))
            .Select(SubtitleLanguageHelper.NormalizeToThreeLetter)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        string? langParam = threeLetterLangs.Length > 0 ? string.Join(',', threeLetterLangs) : null;

        // 1. Exact media hash query first when available
        if (!string.IsNullOrWhiteSpace(query.OpenSubtitlesHash))
        {
            List<string> hashSegments = [];
            if (query.FileSizeBytes is > 0)
            {
                hashSegments.Add($"moviebytesize-{query.FileSizeBytes.Value.ToString(CultureInfo.InvariantCulture)}");
            }

            hashSegments.Add($"moviehash-{Uri.EscapeDataString(query.OpenSubtitlesHash)}");
            if (!string.IsNullOrEmpty(langParam))
            {
                hashSegments.Add($"sublanguageid-{Uri.EscapeDataString(langParam)}");
            }

            IReadOnlyList<OnlineSubtitleResult> hashResults = await FetchEndpointAsync(
                $"{SearchBaseUrl}/{string.Join('/', hashSegments)}",
                cancellationToken).ConfigureAwait(false);
            combined.AddRange(hashResults);
        }

        // 2. Title / SxxExx query (always helpful as fallback or companion results)
        if (!string.IsNullOrWhiteSpace(query.Title))
        {
            // rest.opensubtitles.org expects parameters sorted alphabetically by key name.
            List<string> querySegments = [];
            if (query.Episode is > 0)
            {
                querySegments.Add($"episode-{query.Episode.Value.ToString(CultureInfo.InvariantCulture)}");
            }

            string cleanTitle = query.Title.Trim();
            string titleTerm = query.Year.HasValue && !query.IsEpisode
                ? $"{cleanTitle} {query.Year.Value.ToString(CultureInfo.InvariantCulture)}"
                : cleanTitle;
            querySegments.Add($"query-{Uri.EscapeDataString(titleTerm)}");

            if (query.Season is > 0)
            {
                querySegments.Add($"season-{query.Season.Value.ToString(CultureInfo.InvariantCulture)}");
            }

            if (!string.IsNullOrEmpty(langParam))
            {
                querySegments.Add($"sublanguageid-{Uri.EscapeDataString(langParam)}");
            }

            IReadOnlyList<OnlineSubtitleResult> textResults = await FetchEndpointAsync(
                $"{SearchBaseUrl}/{string.Join('/', querySegments)}",
                cancellationToken).ConfigureAwait(false);
            combined.AddRange(textResults);
        }

        return combined;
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
        request.Headers.TryAddWithoutValidation("User-Agent", UserAgentHeader);

        using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        byte[] rawBytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        return SubtitleArchiveExtractor.Extract(rawBytes, result.FileName, result.ReleaseName);
    }

    public static IReadOnlyList<OnlineSubtitleResult> ParseSearchResponse(List<OpenSubtitlesLegacyRestItemDto>? items)
    {
        if (items is null || items.Count == 0)
        {
            return [];
        }

        List<OnlineSubtitleResult> results = [];
        foreach (OpenSubtitlesLegacyRestItemDto item in items)
        {
            if (string.IsNullOrWhiteSpace(item.SubDownloadLink))
            {
                continue;
            }

            string fileName = !string.IsNullOrWhiteSpace(item.SubFileName)
                ? item.SubFileName
                : $"subtitle_{item.IdSubtitleFile ?? "0"}.srt";
            string releaseName = !string.IsNullOrWhiteSpace(item.MovieReleaseName)
                ? item.MovieReleaseName
                : Path.GetFileNameWithoutExtension(fileName);

            string rawLang = !string.IsNullOrWhiteSpace(item.Iso639) ? item.Iso639 : item.SubLanguageId ?? "en";
            string langCode = SubtitleLanguageHelper.NormalizeToTwoLetter(rawLang);
            bool isHashMatch = string.Equals(item.MatchedBy, "moviehash", StringComparison.OrdinalIgnoreCase);
            bool isHi = string.Equals(item.SubHearingImpaired, "1", StringComparison.OrdinalIgnoreCase);

            int? downloads = int.TryParse(item.SubDownloadsCnt, NumberStyles.Integer, CultureInfo.InvariantCulture, out int dl)
                ? dl
                : null;
            double? rating = double.TryParse(item.SubRating, NumberStyles.Float, CultureInfo.InvariantCulture, out double rt) && rt > 0
                ? rt
                : null;

            string format = !string.IsNullOrWhiteSpace(item.SubFormat)
                ? item.SubFormat.Trim().ToLowerInvariant()
                : Path.GetExtension(fileName).TrimStart('.').ToLowerInvariant();
            if (string.IsNullOrEmpty(format))
            {
                format = "srt";
            }

            results.Add(new OnlineSubtitleResult
            {
                ProviderId = "opensubtitles-legacy",
                ProviderDisplayName = "OpenSubtitles (Direct)",
                SubtitleId = item.IdSubtitleFile ?? item.SubDownloadLink,
                FileName = fileName,
                ReleaseName = releaseName,
                LanguageCode = langCode,
                LanguageName = SubtitleLanguageHelper.GetDisplayName(langCode),
                IsHashMatch = isHashMatch,
                IsHearingImpaired = isHi,
                Format = format,
                DownloadCount = downloads,
                Rating = rating,
                DownloadKeyOrUrl = item.SubDownloadLink
            });
        }

        return results;
    }

    private async Task<IReadOnlyList<OnlineSubtitleResult>> FetchEndpointAsync(string url, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation("User-Agent", UserAgentHeader);
        request.Headers.TryAddWithoutValidation("Accept", "application/json");

        using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            return [];
        }

        string json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(json) || json.TrimStart().StartsWith('<'))
        {
            return [];
        }

        List<OpenSubtitlesLegacyRestItemDto>? items =
            JsonSerializer.Deserialize(json, SubtitleJsonContext.Default.ListOpenSubtitlesLegacyRestItemDto);
        return ParseSearchResponse(items);
    }
}
