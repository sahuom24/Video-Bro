using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using Screenbox.Core.Enums;

namespace Screenbox.Core.Helpers;

/// <summary>
/// Parsed display strings and resume progress metadata for media library and Continue Watching cards.
/// </summary>
public readonly record struct MediaCardDisplayMetadata(
    string DisplayTitle,
    string EpisodeOrYearBadge,
    string QualitySummary,
    string CardSubtitle,
    double ResumeProgressPercent,
    bool HasResumeProgress);

/// <summary>
/// Formats raw release filenames into clean titles, episode/year badges, quality pills,
/// and clamped resume progress indicators without mutating underlying <see cref="MediaViewModel"/> metadata.
/// </summary>
public static partial class MediaCardMetadataHelper
{
    [GeneratedRegex(@"(?i)(?:^|[\s._\-\(\[])(?<res>2160p|1080p|720p|480p|4K|8K)(?=$|[\s._\-\)\]])")]
    private static partial Regex ResolutionPattern();

    [GeneratedRegex(@"(?i)(?:^|[\s._\-\(\[])(?<codec>H\.?265|HEVC|x265|AV1|H\.?264|x264)(?=$|[\s._\-\)\]])")]
    private static partial Regex CodecPattern();

    [GeneratedRegex(@"(?i)(?:^|[\s._\-\(\[])(?<hdr>HDR10\+|HDR10|HDR|DoVi|DV)(?=$|[\s._\-\)\]])")]
    private static partial Regex HdrPattern();

    /// <summary>
    /// Formats clean card metadata for display in cinema home and video library views.
    /// </summary>
    public static MediaCardDisplayMetadata BuildCardMetadata(
        string? nameOrFileName,
        string? rawFileName,
        MediaPlaybackType mediaType,
        TimeSpan duration,
        TimeSpan resumePosition = default,
        string? musicArtistCaption = null)
    {
        if (mediaType == MediaPlaybackType.Music)
        {
            string musicTitle = string.IsNullOrWhiteSpace(nameOrFileName) ? rawFileName ?? string.Empty : nameOrFileName;
            string musicSub = !string.IsNullOrWhiteSpace(musicArtistCaption)
                ? musicArtistCaption
                : (duration > TimeSpan.Zero ? Humanizer.ToDuration(duration) : string.Empty);
            (double musicProgress, bool hasMusicProgress) = ComputeResumeProgress(resumePosition, duration);
            return new MediaCardDisplayMetadata(musicTitle, string.Empty, string.Empty, musicSub, musicProgress, hasMusicProgress);
        }

        string candidateForParse = !string.IsNullOrWhiteSpace(rawFileName)
            ? rawFileName
            : (nameOrFileName ?? string.Empty);

        ParsedMediaMetadata parsed = SubtitleMediaParser.ParseFileName(candidateForParse);

        string displayTitle;
        if (!string.IsNullOrWhiteSpace(parsed.Title) &&
            (LooksLikeReleaseFileName(candidateForParse) || string.IsNullOrWhiteSpace(nameOrFileName) ||
             string.Equals(nameOrFileName, rawFileName, StringComparison.Ordinal)))
        {
            displayTitle = parsed.Title;
        }
        else if (!string.IsNullOrWhiteSpace(nameOrFileName))
        {
            displayTitle = LooksLikeReleaseFileName(nameOrFileName) && !string.IsNullOrWhiteSpace(parsed.Title)
                ? parsed.Title
                : nameOrFileName;
        }
        else
        {
            displayTitle = candidateForParse;
        }

        string badge = BuildBadge(parsed, candidateForParse);
        string quality = ExtractQualitySummary(candidateForParse);
        (double progressPercent, bool hasResume) = ComputeResumeProgress(resumePosition, duration);
        string cardSubtitle = BuildSubtitle(duration, resumePosition, hasResume, quality);

        return new MediaCardDisplayMetadata(
            displayTitle,
            badge,
            quality,
            cardSubtitle,
            progressPercent,
            hasResume);
    }

    /// <summary>
    /// Computes clamped playback resume progress percentage (0..100) and visibility flag.
    /// </summary>
    public static (double ProgressPercent, bool HasResume) ComputeResumeProgress(TimeSpan position, TimeSpan duration)
    {
        if (duration <= TimeSpan.Zero || position < TimeSpan.FromSeconds(2))
        {
            return (0, false);
        }

        double ratio = position.TotalSeconds / duration.TotalSeconds;
        if (ratio >= 0.98)
        {
            return (0, false);
        }

        double percent = Math.Clamp(ratio * 100.0, 2.0, 99.0);
        return (percent, true);
    }

    /// <summary>
    /// Extracts compact resolution, codec, and HDR tags (e.g. <c>1080p · H.265</c>) from a filename.
    /// </summary>
    public static string ExtractQualitySummary(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return string.Empty;
        }

        List<string> tags = [];
        Match resMatch = ResolutionPattern().Match(fileName);
        if (resMatch.Success)
        {
            string res = resMatch.Groups["res"].Value;
            tags.Add(res.Equals("2160p", StringComparison.OrdinalIgnoreCase) || res.Equals("4k", StringComparison.OrdinalIgnoreCase)
                ? "4K"
                : res.ToLowerInvariant());
        }

        Match hdrMatch = HdrPattern().Match(fileName);
        if (hdrMatch.Success)
        {
            string hdr = hdrMatch.Groups["hdr"].Value.ToUpperInvariant();
            tags.Add(hdr == "DOVI" || hdr == "DV" ? "Dolby Vision" : hdr);
        }

        Match codecMatch = CodecPattern().Match(fileName);
        if (codecMatch.Success)
        {
            string normalizedCodec = codecMatch.Groups["codec"].Value.ToUpperInvariant() switch
            {
                "H265" or "H.265" or "HEVC" or "X265" => "H.265",
                "H264" or "H.264" or "X264" => "H.264",
                "AV1" => "AV1",
                var other => other
            };
            tags.Add(normalizedCodec);
        }

        return tags.Count > 0 ? string.Join(" · ", tags) : string.Empty;
    }

    private static string BuildBadge(ParsedMediaMetadata parsed, string rawName)
    {
        if (parsed.Season is { } s && parsed.Episode is { } e)
        {
            return string.Format(CultureInfo.InvariantCulture, "S{0:00} E{1:00}", s, e);
        }

        if (parsed.Year is { } y)
        {
            return y.ToString(CultureInfo.InvariantCulture);
        }

        Match resMatch = ResolutionPattern().Match(rawName);
        if (resMatch.Success)
        {
            string val = resMatch.Groups["res"].Value;
            return val.Equals("2160p", StringComparison.OrdinalIgnoreCase) || val.Equals("4k", StringComparison.OrdinalIgnoreCase)
                ? "4K"
                : val.ToUpperInvariant();
        }

        return string.Empty;
    }

    private static string BuildSubtitle(TimeSpan duration, TimeSpan resumePosition, bool hasResume, string quality)
    {
        List<string> parts = [];
        if (hasResume && duration > TimeSpan.Zero)
        {
            parts.Add($"{Humanizer.ToDuration(resumePosition)} / {Humanizer.ToDuration(duration)}");
        }
        else if (duration > TimeSpan.Zero)
        {
            parts.Add(Humanizer.ToDuration(duration));
        }

        if (!string.IsNullOrWhiteSpace(quality))
        {
            parts.Add(quality);
        }

        return string.Join(" · ", parts);
    }

    private static bool LooksLikeReleaseFileName(string value)
    {
        if (value.Contains('.', StringComparison.Ordinal))
        {
            string ext = System.IO.Path.GetExtension(value);
            if (!string.IsNullOrEmpty(ext) && FilesHelpers.IsSupported(ext))
            {
                return true;
            }
        }

        ParsedMediaMetadata parsed = SubtitleMediaParser.ParseFileName(value);
        return (parsed.Season.HasValue && parsed.Episode.HasValue) ||
               ResolutionPattern().IsMatch(value) ||
               CodecPattern().IsMatch(value);
    }
}
