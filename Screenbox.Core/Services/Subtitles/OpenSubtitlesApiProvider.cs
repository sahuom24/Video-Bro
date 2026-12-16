using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Screenbox.Core.Contexts;
using Screenbox.Core.Helpers;
using Screenbox.Core.Models.Serialization;
using Screenbox.Core.Models.Subtitles;

namespace Screenbox.Core.Services.Subtitles;

/// <summary>
/// Subtitle provider backed by the official OpenSubtitles REST API v1 (<c>api.opensubtitles.com/api/v1</c>).
/// Uses an optional user-configured free API key and optional account credentials from Settings.
/// </summary>
public sealed class OpenSubtitlesApiProvider : ISubtitleProvider
{
    private const string BaseUrl = "https://api.opensubtitles.com/api/v1";
    private const string UserAgentHeader = "VideoBro v1.0";

    private readonly HttpClient _httpClient;
    private readonly PlaybackSettingsContext _playbackSettings;
    private string? _cachedAuthToken;
    private string? _cachedCredentialsKey;

    public string Id => "opensubtitles-api";

    public string DisplayName => "OpenSubtitles API";

    public bool RequiresApiKey => true;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_playbackSettings.OpenSubtitlesApiKey);

    public OpenSubtitlesApiProvider(HttpClient httpClient, PlaybackSettingsContext playbackSettings)
    {
        _httpClient = httpClient;
        _playbackSettings = playbackSettings;
    }

    public async Task<IReadOnlyList<OnlineSubtitleResult>> SearchAsync(
        SubtitleSearchQuery query,
        CancellationToken cancellationToken = default)
    {
        string apiKey = _playbackSettings.OpenSubtitlesApiKey.Trim();
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return [];
        }

        List<string> queryParts = [];
        if (!string.IsNullOrWhiteSpace(query.OpenSubtitlesHash))
        {
            queryParts.Add($"moviehash={Uri.EscapeDataString(query.OpenSubtitlesHash)}");
        }

        if (!string.IsNullOrWhiteSpace(query.Title))
        {
            queryParts.Add($"query={Uri.EscapeDataString(query.Title)}");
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

        string[] languages = query.Languages
            .Where(l => !string.Equals(l, "all", StringComparison.OrdinalIgnoreCase))
            .Select(SubtitleLanguageHelper.NormalizeToTwoLetter)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (languages.Length > 0)
        {
            queryParts.Add($"languages={Uri.EscapeDataString(string.Join(',', languages))}");
        }

        if (queryParts.Count == 0)
        {
            return [];
        }

        string url = $"{BaseUrl}/subtitles?{string.Join('&', queryParts)}";
        using HttpRequestMessage request = new(HttpMethod.Get, url);
        ApplyStandardHeaders(request, apiKey);

        using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        string json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        OpenSubtitlesSearchResponseDto? dto = JsonSerializer.Deserialize(json, SubtitleJsonContext.Default.OpenSubtitlesSearchResponseDto);
        return ParseSearchResponse(dto);
    }

    public async Task<DownloadedSubtitlePayload?> DownloadAsync(
        OnlineSubtitleResult result,
        CancellationToken cancellationToken = default)
    {
        string apiKey = _playbackSettings.OpenSubtitlesApiKey.Trim();
        if (string.IsNullOrWhiteSpace(apiKey) || !long.TryParse(result.DownloadKeyOrUrl, NumberStyles.Integer, CultureInfo.InvariantCulture, out long fileId))
        {
            return null;
        }

        string? bearerToken = await EnsureAuthTokenAsync(apiKey, cancellationToken).ConfigureAwait(false);

        OpenSubtitlesDownloadRequestDto bodyDto = new() { FileId = fileId };
        string requestJson = JsonSerializer.Serialize(bodyDto, SubtitleJsonContext.Default.OpenSubtitlesDownloadRequestDto);

        using HttpRequestMessage downloadInfoRequest = new(HttpMethod.Post, $"{BaseUrl}/download")
        {
            Content = new StringContent(requestJson, Encoding.UTF8, "application/json")
        };
        ApplyStandardHeaders(downloadInfoRequest, apiKey);
        if (!string.IsNullOrEmpty(bearerToken))
        {
            downloadInfoRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
        }

        using HttpResponseMessage downloadInfoResponse = await _httpClient.SendAsync(downloadInfoRequest, cancellationToken).ConfigureAwait(false);
        downloadInfoResponse.EnsureSuccessStatusCode();

        string infoJson = await downloadInfoResponse.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        OpenSubtitlesDownloadResponseDto? downloadInfo = JsonSerializer.Deserialize(infoJson, SubtitleJsonContext.Default.OpenSubtitlesDownloadResponseDto);
        if (string.IsNullOrWhiteSpace(downloadInfo?.Link))
        {
            return null;
        }

        using HttpRequestMessage fileRequest = new(HttpMethod.Get, downloadInfo.Link);
        using HttpResponseMessage fileResponse = await _httpClient.SendAsync(fileRequest, cancellationToken).ConfigureAwait(false);
        fileResponse.EnsureSuccessStatusCode();

        byte[] rawBytes = await fileResponse.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        string suggestedName = !string.IsNullOrWhiteSpace(downloadInfo.FileName) ? downloadInfo.FileName : result.FileName;
        return SubtitleArchiveExtractor.Extract(rawBytes, suggestedName, result.ReleaseName);
    }

    public static IReadOnlyList<OnlineSubtitleResult> ParseSearchResponse(OpenSubtitlesSearchResponseDto? dto)
    {
        if (dto?.Data is null || dto.Data.Count == 0)
        {
            return [];
        }

        List<OnlineSubtitleResult> results = [];
        foreach (OpenSubtitlesItemDto item in dto.Data)
        {
            OpenSubtitlesAttributesDto? attr = item.Attributes;
            OpenSubtitlesFileDto? firstFile = attr?.Files?.FirstOrDefault(f => f.FileId > 0);
            if (attr is null || firstFile is null)
            {
                continue;
            }

            string fileName = !string.IsNullOrWhiteSpace(firstFile.FileName)
                ? firstFile.FileName
                : (!string.IsNullOrWhiteSpace(attr.Release) ? $"{attr.Release}.srt" : $"subtitle_{firstFile.FileId}.srt");
            string langCode = SubtitleLanguageHelper.NormalizeToTwoLetter(attr.Language);

            results.Add(new OnlineSubtitleResult
            {
                ProviderId = "opensubtitles-api",
                ProviderDisplayName = "OpenSubtitles API",
                SubtitleId = item.Id ?? firstFile.FileId.ToString(CultureInfo.InvariantCulture),
                FileName = fileName,
                ReleaseName = attr.Release ?? fileName,
                LanguageCode = langCode,
                LanguageName = SubtitleLanguageHelper.GetDisplayName(langCode),
                IsHashMatch = attr.MovieHashMatch ?? false,
                IsHearingImpaired = attr.HearingImpaired ?? false,
                Format = System.IO.Path.GetExtension(fileName).TrimStart('.').ToLowerInvariant() is { Length: > 0 } ext ? ext : "srt",
                DownloadCount = attr.DownloadCount,
                Rating = attr.Ratings,
                DownloadKeyOrUrl = firstFile.FileId.ToString(CultureInfo.InvariantCulture)
            });
        }

        return results;
    }

    private async Task<string?> EnsureAuthTokenAsync(string apiKey, CancellationToken cancellationToken)
    {
        string username = _playbackSettings.OpenSubtitlesUsername.Trim();
        string password = _playbackSettings.OpenSubtitlesPassword;
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password))
        {
            return null;
        }

        string credentialsKey = $"{apiKey}|{username}|{password}";
        if (!string.IsNullOrEmpty(_cachedAuthToken) && string.Equals(_cachedCredentialsKey, credentialsKey, StringComparison.Ordinal))
        {
            return _cachedAuthToken;
        }

        OpenSubtitlesLoginRequestDto loginDto = new()
        {
            Username = username,
            Password = password
        };
        string loginJson = JsonSerializer.Serialize(loginDto, SubtitleJsonContext.Default.OpenSubtitlesLoginRequestDto);

        using HttpRequestMessage loginRequest = new(HttpMethod.Post, $"{BaseUrl}/login")
        {
            Content = new StringContent(loginJson, Encoding.UTF8, "application/json")
        };
        ApplyStandardHeaders(loginRequest, apiKey);

        using HttpResponseMessage response = await _httpClient.SendAsync(loginRequest, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        string responseJson = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        OpenSubtitlesLoginResponseDto? parsed = JsonSerializer.Deserialize(responseJson, SubtitleJsonContext.Default.OpenSubtitlesLoginResponseDto);
        if (!string.IsNullOrWhiteSpace(parsed?.Token))
        {
            _cachedAuthToken = parsed.Token;
            _cachedCredentialsKey = credentialsKey;
        }

        return parsed?.Token;
    }

    private static void ApplyStandardHeaders(HttpRequestMessage request, string apiKey)
    {
        request.Headers.TryAddWithoutValidation("Api-Key", apiKey);
        request.Headers.TryAddWithoutValidation("User-Agent", UserAgentHeader);
        request.Headers.TryAddWithoutValidation("Accept", "application/json");
    }
}
