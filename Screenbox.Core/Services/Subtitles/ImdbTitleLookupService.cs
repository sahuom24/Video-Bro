using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Screenbox.Core.Models.Serialization;

namespace Screenbox.Core.Services.Subtitles;

/// <summary>
/// Queries IMDb's public suggestion JSON endpoint to resolve IMDb IDs without requiring an API key.
/// </summary>
public sealed class ImdbTitleLookupService : IImdbTitleLookupService
{
    private readonly HttpClient _httpClient;
    private readonly ConcurrentDictionary<string, string?> _cache = new(StringComparer.OrdinalIgnoreCase);

    public ImdbTitleLookupService(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<string?> FindImdbIdAsync(
        string title,
        int? year,
        bool isSeries,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        string cleanTitle = title.Trim();
        string cacheKey = $"{cleanTitle}|{year?.ToString() ?? ""}|{isSeries}";
        if (_cache.TryGetValue(cacheKey, out string? cachedId))
        {
            return cachedId;
        }

        string searchText = year.HasValue ? $"{cleanTitle} {year.Value}" : cleanTitle;
        string encoded = Uri.EscapeDataString(searchText.ToLowerInvariant());
        string requestUrl = $"https://v3.sg.media-imdb.com/suggestion/x/{encoded}.json";

        using HttpRequestMessage request = new(HttpMethod.Get, requestUrl);
        request.Headers.TryAddWithoutValidation("User-Agent", "VideoBro/1.0");
        request.Headers.TryAddWithoutValidation("Accept", "application/json");

        using HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        string json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        ImdbSuggestionResponseDto? dto = JsonSerializer.Deserialize(json, SubtitleJsonContext.Default.ImdbSuggestionResponseDto);
        string? imdbId = SelectBestImdbId(dto, cleanTitle, year, isSeries);
        if (imdbId is not null)
        {
            _cache[cacheKey] = imdbId;
        }

        return imdbId;
    }

    public static string? SelectBestImdbId(
        ImdbSuggestionResponseDto? dto,
        string title,
        int? year,
        bool isSeries)
    {
        if (dto?.Results is null || dto.Results.Count == 0)
        {
            return null;
        }

        IEnumerable<ImdbSuggestionItemDto> validItems = dto.Results
            .Where(item => !string.IsNullOrWhiteSpace(item.Id) && item.Id.StartsWith("tt", StringComparison.OrdinalIgnoreCase));

        ImdbSuggestionItemDto? best = validItems
            .OrderByDescending(item => ScoreCandidate(item, title, year, isSeries))
            .FirstOrDefault();

        return best?.Id;
    }

    private static int ScoreCandidate(ImdbSuggestionItemDto item, string title, int? year, bool isSeries)
    {
        int score = 0;

        if (!string.IsNullOrWhiteSpace(item.KindId))
        {
            bool looksLikeSeries = item.KindId.Contains("Series", StringComparison.OrdinalIgnoreCase) ||
                                   item.KindId.Contains("tv", StringComparison.OrdinalIgnoreCase);
            bool looksLikeMovie = string.Equals(item.KindId, "movie", StringComparison.OrdinalIgnoreCase) ||
                                  string.Equals(item.KindId, "feature", StringComparison.OrdinalIgnoreCase) ||
                                  string.Equals(item.KindId, "tvMovie", StringComparison.OrdinalIgnoreCase);

            if (isSeries && looksLikeSeries)
            {
                score += 60;
            }
            else if (!isSeries && looksLikeMovie)
            {
                score += 60;
            }
            else if (!isSeries && looksLikeSeries)
            {
                score -= 20;
            }
            else if (isSeries && looksLikeMovie)
            {
                score -= 20;
            }
        }

        if (!string.IsNullOrWhiteSpace(item.Title))
        {
            if (string.Equals(item.Title.Trim(), title.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                score += 50;
            }
            else if (item.Title.Contains(title.Trim(), StringComparison.OrdinalIgnoreCase) ||
                     title.Contains(item.Title.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                score += 25;
            }
        }

        if (year.HasValue && item.Year.HasValue)
        {
            int diff = Math.Abs(year.Value - item.Year.Value);
            if (diff == 0)
            {
                score += 40;
            }
            else if (diff == 1)
            {
                score += 15;
            }
            else
            {
                score -= 10;
            }
        }

        return score;
    }
}
