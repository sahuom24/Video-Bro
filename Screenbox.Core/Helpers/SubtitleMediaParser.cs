using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace Screenbox.Core.Helpers;

/// <summary>
/// Parsed movie or TV episode metadata extracted from a video filename.
/// </summary>
public sealed record ParsedMediaMetadata(string Title, int? Year, int? Season, int? Episode);

/// <summary>
/// Parses clean movie or TV episode title, year, season, and episode numbers from release filenames.
/// </summary>
public static partial class SubtitleMediaParser
{
    private static readonly HashSet<string> JunkTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "2160p", "1080p", "1080i", "720p", "576p", "480p", "360p",
        "4k", "8k", "uhd", "hd", "sd", "fhd", "qhd",
        "bluray", "blu-ray", "bdrip", "brrip", "bdremux", "remux",
        "web-dl", "webdl", "webrip", "web", "hdrip", "hdtv", "dvdrip", "dvdscr", "cam", "ts", "hdcam",
        "x264", "x265", "h264", "h265", "h.264", "h.265", "hevc", "av1", "avc", "vc1", "xvid", "divx", "vp9",
        "10bit", "8bit", "hdr", "hdr10", "hdr10+", "dv", "dovi", "sdr",
        "aac", "aac2.0", "aac5.1", "ac3", "eac3", "dd5.1", "ddp5.1", "ddp5", "dd5", "dd+", "dts", "dts-hd", "dtshd", "truehd", "atmos", "flac", "mp3", "opus",
        "proper", "repack", "rerip", "internal", "extended", "unrated", "theatrical", "remastered", "imax", "hybrid", "multi", "dual", "dubbed", "subbed"
    };

    [GeneratedRegex(@"(?i)(?:^|[\s._\-\(\[])S(?<season>\d{1,2})[\s._\-]*E(?<episode>\d{1,3})(?:[\s._\-]*E\d{1,3})?(?=$|[\s._\-\)\]])")]
    private static partial Regex SeasonEpisodePattern();

    [GeneratedRegex(@"(?i)(?:^|[\s._\-\(\[])(?<season>\d{1,2})x(?<episode>\d{1,3})(?=$|[\s._\-\)\]])")]
    private static partial Regex CrossEpisodePattern();

    [GeneratedRegex(@"(?i)(?:^|[\s._\-])Season[\s._\-]*(?<season>\d{1,2})[\s._\-]*Episode[\s._\-]*(?<episode>\d{1,3})(?=$|[\s._\-])")]
    private static partial Regex VerboseEpisodePattern();

    [GeneratedRegex(@"[\[\{][^\]\}]*[\]\}]")]
    private static partial Regex BracketGroupPattern();

    [GeneratedRegex(@"(?<!\d)(19[2-9]\d|20[0-3]\d)(?!\d)")]
    private static partial Regex YearPattern();

    [GeneratedRegex(@"(?i)-[A-Za-z0-9]{2,15}$")]
    private static partial Regex TrailingGroupTagPattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex MultiWhitespacePattern();

    /// <summary>
    /// Extracts clean title, optional release year, and optional season/episode numbers from <paramref name="fileName"/>.
    /// </summary>
    public static ParsedMediaMetadata ParseFileName(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return new ParsedMediaMetadata(string.Empty, null, null, null);
        }

        string stem = Path.GetFileNameWithoutExtension(fileName.Trim());
        if (string.IsNullOrWhiteSpace(stem))
        {
            stem = fileName.Trim();
        }

        // Strip trailing release group suffix like "-SPARKS" or "-RARBG" before tokenizing.
        stem = TrailingGroupTagPattern().Replace(stem, string.Empty);

        // Remove bracketed metadata tags ([YTS.MX], [1080p], etc.), keeping parenthesized years intact.
        stem = BracketGroupPattern().Replace(stem, " ");

        int? season = null;
        int? episode = null;
        string workingTitleSegment = stem;

        Match? episodeMatch = MatchEpisodePattern(stem);
        if (episodeMatch is not null)
        {
            season = int.Parse(episodeMatch.Groups["season"].Value, CultureInfo.InvariantCulture);
            episode = int.Parse(episodeMatch.Groups["episode"].Value, CultureInfo.InvariantCulture);
            workingTitleSegment = stem[..episodeMatch.Index];
        }

        // Normalize separators while keeping decimal audio/video markers cleanly splittable.
        string normalized = workingTitleSegment
            .Replace('.', ' ')
            .Replace('_', ' ')
            .Replace('(', ' ')
            .Replace(')', ' ');

        normalized = MultiWhitespacePattern().Replace(normalized, " ").Trim(' ', '-', '.', '_');
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return new ParsedMediaMetadata(string.Empty, null, season, episode);
        }

        string[] rawTokens = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        int cutIndex = FindMetadataCutIndex(rawTokens);
        List<string> keptTokens = [];
        for (int i = 0; i < cutIndex; i++)
        {
            keptTokens.Add(rawTokens[i]);
        }

        int? year = null;
        if (keptTokens.Count > 1)
        {
            // Look from the end for a release year token while preserving title years like "2001 A Space Odyssey" or "Blade Runner 2049 (2017)".
            for (int i = keptTokens.Count - 1; i >= 1; i--)
            {
                Match yearMatch = YearPattern().Match(keptTokens[i]);
                if (yearMatch.Success && yearMatch.Value.Length == keptTokens[i].Length)
                {
                    year = int.Parse(yearMatch.Value, CultureInfo.InvariantCulture);
                    keptTokens.RemoveAt(i);
                    break;
                }
            }
        }
        else if (cutIndex < rawTokens.Length)
        {
            Match yearMatch = YearPattern().Match(rawTokens[cutIndex]);
            if (yearMatch.Success)
            {
                year = int.Parse(yearMatch.Value, CultureInfo.InvariantCulture);
            }
        }

        if (year is null && cutIndex < rawTokens.Length)
        {
            for (int i = cutIndex; i < rawTokens.Length; i++)
            {
                Match yearMatch = YearPattern().Match(rawTokens[i]);
                if (yearMatch.Success && yearMatch.Value.Length == rawTokens[i].Length)
                {
                    year = int.Parse(yearMatch.Value, CultureInfo.InvariantCulture);
                    break;
                }
            }
        }

        string cleanTitle = string.Join(' ', keptTokens).Trim(' ', '-', ':');
        if (string.IsNullOrWhiteSpace(cleanTitle))
        {
            cleanTitle = Path.GetFileNameWithoutExtension(fileName.Trim());
        }

        return new ParsedMediaMetadata(cleanTitle, year, season, episode);
    }

    private static Match? MatchEpisodePattern(string input)
    {
        Match match = SeasonEpisodePattern().Match(input);
        if (match.Success)
        {
            return match;
        }

        match = VerboseEpisodePattern().Match(input);
        if (match.Success)
        {
            return match;
        }

        match = CrossEpisodePattern().Match(input);
        return match.Success ? match : null;
    }

    private static int FindMetadataCutIndex(string[] tokens)
    {
        for (int i = 0; i < tokens.Length; i++)
        {
            string token = tokens[i];
            if (i > 0 && JunkTokens.Contains(token))
            {
                return i;
            }

            if (i > 0 && i + 1 < tokens.Length &&
                string.Equals(token, "web", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(tokens[i + 1], "dl", StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }

            if (i > 0 &&
                token.Length is >= 2 and <= 6 &&
                token.EndsWith('p') &&
                int.TryParse(token[..^1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int height) &&
                height is 360 or 480 or 576 or 720 or 1080 or 2160 or 4320)
            {
                return i;
            }
        }

        return tokens.Length;
    }
}
