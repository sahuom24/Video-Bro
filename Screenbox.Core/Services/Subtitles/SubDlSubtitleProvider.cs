using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Screenbox.Core.Contexts;
using Screenbox.Core.Helpers;
using Screenbox.Core.Models.Serialization;
using Screenbox.Core.Models.Subtitles;

namespace Screenbox.Core.Services.Subtitles;

/// <summary>
/// Subtitle provider backed by the SubDL REST API (<c>api.subdl.com/api/v1/subtitles</c>),
/// active when a free SubDL API key is configured in Settings.
/// </summary>
public sealed class SubDlSubtitleProvider : ISubtitleProvider
{
    private const string ApiUrl = "https://api.subdl.com/api/v1/subtitles";
    private const string DownloadBaseUrl = "https://dl.subdl.com";

    private readonly HttpClient _httpClient;
    private readonly PlaybackSettingsContext _playbackSettings;

    public string Id => "subdl";

    public string DisplayName => "SubDL";

    public bool RequiresApiKey => true;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_playbackSettings.SubDlApiKey);

    public SubDlSubtitleProvider(HttpClient httpClient, PlaybackSettingsContext playbackSettings)
    {
        _httpClient = httpClient;
        _playbackSettings = playbackSettings;
    }

    public async Task<IReadOnlyList<OnlineSubtitleResult>> SearchAsync(
        SubtitleSearchQuery query,
        CancellationToken cancellationToken = default)
    {
        string apiKey = _playbackSettings.SubDlApiKey.Trim();
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return [];
        }

        List<string> queryParts = [$"api_key={Uri.EscapeDataString(apiKey)}"];
        if (!string.IsNullOrWhiteSpace(query.ImdbId))
        {
            queryParts.Add($"imdb_id={Uri.EscapeDataString(query.ImdbId)}");
        }
        else if (!string.IsNullOrWhiteSpace(query.Title))
        {
            queryParts.Add($"film_name={Uri.EscapeDataString(query.Title)}");
        }

        if (query.Year.HasValue && !query.IsEpisode)
        {
            queryParts.Add($"year={query.Year.Value.ToString(CultureInfo.InvariantCulture)}");
        }

        if (query.Season is > 0)
        {
            queryParts.Add($"season_number={query.Season.Value.ToString(CultureInfo.InvariantCulture)}");
        }

        if (query.Episode is > 0)
        {
            queryParts.Add($"episode_number={query.Episode.Value.ToString(CultureInfo.InvariantCulture)}");
        }

        queryParts.Add($"type={(query.IsEpisode ? "tv" : "movie")}");

        string[] languages = query.Languages
            .Where(l => !string.Equals(l, "all", StringComparison.OrdinalIgnoreCase))
            .Select(SubtitleLanguageHelper.NormalizeToTwoLetter)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (languages.Length > 0)
        {
            queryParts.Add($"languages={Uri.EscapeDataString(string.Join(',', languages))}");
        }

        string url = $"{ApiUrl}?{string.Join('&', queryParts)}";
        using HttpRequestMessage request = new(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation("User-Agent", "VideoBro/1.0");

        using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        string json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        SubDlSearchResponseDto? dto = JsonSerializer.Deserialize(json, SubtitleJsonContext.Default.SubDlSearchResponseDto);
        return ParseSearchResponse(dto);
    }

    public async Task<DownloadedSubtitlePayload?> DownloadAsync(
        OnlineSubtitleResult result,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(result.DownloadKeyOrUrl))
        {
            return null;
        }

        string url = result.DownloadKeyOrUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? result.DownloadKeyOrUrl
            : $"{DownloadBaseUrl}{result.DownloadKeyOrUrl}";

        using HttpRequestMessage request = new(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation("User-Agent", "VideoBro/1.0");

        using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        byte[] rawBytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        return SubtitleArchiveExtractor.Extract(rawBytes, result.FileName, result.ReleaseName);
    }

    public static IReadOnlyList<OnlineSubtitleResult> ParseSearchResponse(SubDlSearchResponseDto? dto)
    {
        if (dto is not { Status: true } || dto.Subtitles is null || dto.Subtitles.Count == 0)
        {
            return [];
        }

        List<OnlineSubtitleResult> results = [];
        foreach (SubDlSubtitleItemDto item in dto.Subtitles)
        {
            if (string.IsNullOrWhiteSpace(item.Url))
            {
                continue;
            }

            string release = !string.IsNullOrWhiteSpace(item.ReleaseName)
                ? item.ReleaseName
                : item.Name ?? "subtitle";
            string fileName = !string.IsNullOrWhiteSpace(item.Name)
                ? item.Name
                : $"{release}.srt";
            if (!Path.HasExtension(fileName))
            {
                fileName += ".srt";
            }

            string langCode = SubtitleLanguageHelper.NormalizeToTwoLetter(item.Lang);
            results.Add(new OnlineSubtitleResult
            {
                ProviderId = "subdl",
                ProviderDisplayName = "SubDL",
                SubtitleId = item.Url,
                FileName = fileName,
                ReleaseName = release,
                LanguageCode = langCode,
                LanguageName = SubtitleLanguageHelper.GetDisplayName(langCode),
                IsHashMatch = false,
                IsHearingImpaired = item.HearingImpaired ?? false,
                Format = Path.GetExtension(fileName).TrimStart('.').ToLowerInvariant() is { Length: > 0 } ext ? ext : "srt",
                DownloadKeyOrUrl = item.Url
            });
        }

        return results;
    }
}
