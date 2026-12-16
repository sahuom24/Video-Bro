using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Screenbox.Core.Models.Serialization;

[JsonSourceGenerationOptions(
    GenerationMode = JsonSourceGenerationMode.Metadata,
    PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(OpenSubtitlesSearchResponseDto))]
[JsonSerializable(typeof(OpenSubtitlesLoginRequestDto))]
[JsonSerializable(typeof(OpenSubtitlesLoginResponseDto))]
[JsonSerializable(typeof(OpenSubtitlesDownloadRequestDto))]
[JsonSerializable(typeof(OpenSubtitlesDownloadResponseDto))]
[JsonSerializable(typeof(StremioSubtitlesResponseDto))]
[JsonSerializable(typeof(ImdbSuggestionResponseDto))]
[JsonSerializable(typeof(SubDlSearchResponseDto))]
[JsonSerializable(typeof(List<OpenSubtitlesLegacyRestItemDto>))]
[JsonSerializable(typeof(SubtitleCacheManifestDto))]
public sealed partial class SubtitleJsonContext : JsonSerializerContext
{
}

public sealed class OpenSubtitlesSearchResponseDto
{
    [JsonPropertyName("data")]
    public List<OpenSubtitlesItemDto>? Data { get; set; }
}

public sealed class OpenSubtitlesItemDto
{
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("attributes")]
    public OpenSubtitlesAttributesDto? Attributes { get; set; }
}

public sealed class OpenSubtitlesAttributesDto
{
    [JsonPropertyName("language")]
    public string? Language { get; set; }

    [JsonPropertyName("download_count")]
    public int? DownloadCount { get; set; }

    [JsonPropertyName("ratings")]
    public double? Ratings { get; set; }

    [JsonPropertyName("hearing_impaired")]
    public bool? HearingImpaired { get; set; }

    [JsonPropertyName("moviehash_match")]
    public bool? MovieHashMatch { get; set; }

    [JsonPropertyName("release")]
    public string? Release { get; set; }

    [JsonPropertyName("files")]
    public List<OpenSubtitlesFileDto>? Files { get; set; }
}

public sealed class OpenSubtitlesFileDto
{
    [JsonPropertyName("file_id")]
    public long FileId { get; set; }

    [JsonPropertyName("file_name")]
    public string? FileName { get; set; }
}

public sealed class OpenSubtitlesLoginRequestDto
{
    [JsonPropertyName("username")]
    public string Username { get; set; } = string.Empty;

    [JsonPropertyName("password")]
    public string Password { get; set; } = string.Empty;
}

public sealed class OpenSubtitlesLoginResponseDto
{
    [JsonPropertyName("token")]
    public string? Token { get; set; }
}

public sealed class OpenSubtitlesDownloadRequestDto
{
    [JsonPropertyName("file_id")]
    public long FileId { get; set; }
}

public sealed class OpenSubtitlesDownloadResponseDto
{
    [JsonPropertyName("link")]
    public string? Link { get; set; }

    [JsonPropertyName("file_name")]
    public string? FileName { get; set; }
}

public sealed class StremioSubtitlesResponseDto
{
    [JsonPropertyName("subtitles")]
    public List<StremioSubtitleItemDto>? Subtitles { get; set; }
}

public sealed class StremioSubtitleItemDto
{
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("url")]
    public string? Url { get; set; }

    [JsonPropertyName("lang")]
    public string? Lang { get; set; }

    [JsonPropertyName("m")]
    public string? MatchType { get; set; }

    [JsonPropertyName("subtitleFileName")]
    public string? SubtitleFileName { get; set; }

    [JsonPropertyName("movieReleaseName")]
    public string? MovieReleaseName { get; set; }

    [JsonPropertyName("hearingImpaired")]
    public bool? HearingImpaired { get; set; }
}

public sealed class ImdbSuggestionResponseDto
{
    [JsonPropertyName("d")]
    public List<ImdbSuggestionItemDto>? Results { get; set; }
}

public sealed class ImdbSuggestionItemDto
{
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("l")]
    public string? Title { get; set; }

    [JsonPropertyName("qid")]
    public string? KindId { get; set; }

    [JsonPropertyName("y")]
    public int? Year { get; set; }
}

public sealed class SubDlSearchResponseDto
{
    [JsonPropertyName("status")]
    public bool Status { get; set; }

    [JsonPropertyName("subtitles")]
    public List<SubDlSubtitleItemDto>? Subtitles { get; set; }
}

public sealed class SubDlSubtitleItemDto
{
    [JsonPropertyName("release_name")]
    public string? ReleaseName { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("lang")]
    public string? Lang { get; set; }

    [JsonPropertyName("url")]
    public string? Url { get; set; }

    [JsonPropertyName("hi")]
    public bool? HearingImpaired { get; set; }
}

public sealed class SubtitleCacheManifestDto
{
    [JsonPropertyName("entries")]
    public List<SubtitleCacheEntryDto> Entries { get; set; } = [];
}

public sealed class OpenSubtitlesLegacyRestItemDto
{
    [JsonPropertyName("MatchedBy")]
    public string? MatchedBy { get; set; }

    [JsonPropertyName("IDSubtitleFile")]
    public string? IdSubtitleFile { get; set; }

    [JsonPropertyName("SubFileName")]
    public string? SubFileName { get; set; }

    [JsonPropertyName("MovieReleaseName")]
    public string? MovieReleaseName { get; set; }

    [JsonPropertyName("SubLanguageID")]
    public string? SubLanguageId { get; set; }

    [JsonPropertyName("ISO639")]
    public string? Iso639 { get; set; }

    [JsonPropertyName("SubHearingImpaired")]
    public string? SubHearingImpaired { get; set; }

    [JsonPropertyName("SubFormat")]
    public string? SubFormat { get; set; }

    [JsonPropertyName("SubDownloadsCnt")]
    public string? SubDownloadsCnt { get; set; }

    [JsonPropertyName("SubRating")]
    public string? SubRating { get; set; }

    [JsonPropertyName("SubDownloadLink")]
    public string? SubDownloadLink { get; set; }
}

public sealed class SubtitleCacheEntryDto
{
    [JsonPropertyName("cache_key")]
    public string CacheKey { get; set; } = string.Empty;

    [JsonPropertyName("file_name")]
    public string FileName { get; set; } = string.Empty;

    [JsonPropertyName("media_path")]
    public string? MediaPath { get; set; }

    [JsonPropertyName("media_hash")]
    public string? MediaHash { get; set; }
}
