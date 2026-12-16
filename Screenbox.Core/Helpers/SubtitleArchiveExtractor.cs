using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using Screenbox.Core.Models.Subtitles;

namespace Screenbox.Core.Helpers;

/// <summary>
/// Extracts and validates subtitle files from plain text, gzip, or zip download payloads.
/// </summary>
public static class SubtitleArchiveExtractor
{
    private static readonly string[] PreferredExtensions = [".srt", ".ass", ".ssa", ".vtt", ".sub"];

    /// <summary>
    /// Extracts a supported subtitle file from <paramref name="rawBytes"/>.
    /// Handles ZIP archives, GZIP streams, and raw subtitle files.
    /// </summary>
    public static DownloadedSubtitlePayload? Extract(
        byte[] rawBytes,
        string? suggestedFileName = null,
        string? preferredTitleHint = null)
    {
        if (rawBytes is null || rawBytes.Length == 0)
        {
            return null;
        }

        byte[] payload = rawBytes;
        if (IsGzip(payload))
        {
            payload = DecompressGzip(payload);
            if (payload.Length == 0)
            {
                return null;
            }
        }

        if (IsZip(payload))
        {
            return ExtractFromZip(payload, suggestedFileName, preferredTitleHint);
        }

        if (LooksLikeHtml(payload))
        {
            return null;
        }

        string extension = ResolveSubtitleExtension(suggestedFileName, payload);
        string safeName = SanitizeFileName(
            !string.IsNullOrWhiteSpace(suggestedFileName) ? suggestedFileName : $"subtitle{extension}",
            extension);

        return new DownloadedSubtitlePayload
        {
            FileName = safeName,
            Extension = extension,
            Content = payload
        };
    }

    private static DownloadedSubtitlePayload? ExtractFromZip(
        byte[] zipBytes,
        string? suggestedFileName,
        string? preferredTitleHint)
    {
        using MemoryStream ms = new(zipBytes);
        using ZipArchive archive = new(ms, ZipArchiveMode.Read, leaveOpen: false);

        List<ZipArchiveEntry> candidates = archive.Entries
            .Where(e =>
                !string.IsNullOrEmpty(e.Name) &&
                !e.FullName.Contains("__MACOSX", StringComparison.OrdinalIgnoreCase) &&
                e.Length > 0 &&
                IsSupportedSubtitleExtension(Path.GetExtension(e.Name)))
            .ToList();

        if (candidates.Count == 0)
        {
            return null;
        }

        ZipArchiveEntry bestEntry = candidates
            .OrderByDescending(e => ScoreEntry(e, preferredTitleHint))
            .ThenByDescending(e => e.Length)
            .First();

        using Stream entryStream = bestEntry.Open();
        using MemoryStream output = new();
        entryStream.CopyTo(output);
        byte[] extractedBytes = output.ToArray();
        if (extractedBytes.Length == 0 || LooksLikeHtml(extractedBytes))
        {
            return null;
        }

        string extension = NormalizeExtension(Path.GetExtension(bestEntry.Name));
        string rawName = !string.IsNullOrWhiteSpace(bestEntry.Name) ? bestEntry.Name : suggestedFileName ?? $"subtitle{extension}";
        string safeName = SanitizeFileName(rawName, extension);

        return new DownloadedSubtitlePayload
        {
            FileName = safeName,
            Extension = extension,
            Content = extractedBytes
        };
    }

    private static int ScoreEntry(ZipArchiveEntry entry, string? preferredTitleHint)
    {
        string ext = NormalizeExtension(Path.GetExtension(entry.Name));
        int score = ext switch
        {
            ".srt" => 100,
            ".ass" => 85,
            ".vtt" => 80,
            ".ssa" => 70,
            ".sub" => 50,
            _ => 0
        };

        if (!string.IsNullOrWhiteSpace(preferredTitleHint))
        {
            string[] tokens = preferredTitleHint.Split([' ', '.', '_', '-'], StringSplitOptions.RemoveEmptyEntries);
            foreach (string token in tokens)
            {
                if (token.Length >= 2 && entry.Name.Contains(token, StringComparison.OrdinalIgnoreCase))
                {
                    score += 10;
                }
            }
        }

        return score;
    }

    private static bool IsZip(ReadOnlySpan<byte> bytes) =>
        bytes.Length >= 4 &&
        bytes[0] == 0x50 && bytes[1] == 0x4B &&
        ((bytes[2] == 0x03 && bytes[3] == 0x04) || (bytes[2] == 0x05 && bytes[3] == 0x06));

    private static bool IsGzip(ReadOnlySpan<byte> bytes) =>
        bytes.Length >= 2 && bytes[0] == 0x1F && bytes[1] == 0x8B;

    private static byte[] DecompressGzip(byte[] gzipBytes)
    {
        try
        {
            using MemoryStream input = new(gzipBytes);
            using GZipStream gzip = new(input, CompressionMode.Decompress);
            using MemoryStream output = new();
            gzip.CopyTo(output);

            return output.ToArray();
        }
        catch (InvalidDataException)
        {
            return [];
        }
    }

    private static bool LooksLikeHtml(byte[] bytes)
    {
        int probeLen = Math.Min(bytes.Length, 256);
        string prefix = Encoding.UTF8.GetString(bytes, 0, probeLen).TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        return prefix.StartsWith("<!DOCTYPE html", StringComparison.OrdinalIgnoreCase) ||
               prefix.StartsWith("<html", StringComparison.OrdinalIgnoreCase);
    }

    private static string ResolveSubtitleExtension(string? fileName, byte[] content)
    {
        if (!string.IsNullOrWhiteSpace(fileName))
        {
            string ext = NormalizeExtension(Path.GetExtension(fileName));
            if (IsSupportedSubtitleExtension(ext))
            {
                return ext;
            }
        }

        int probeLen = Math.Min(content.Length, 512);
        string head = Encoding.UTF8.GetString(content, 0, probeLen).TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        if (head.StartsWith("WEBVTT", StringComparison.OrdinalIgnoreCase))
        {
            return ".vtt";
        }

        if (head.Contains("[Script Info]", StringComparison.OrdinalIgnoreCase) ||
            head.Contains("[V4+ Styles]", StringComparison.OrdinalIgnoreCase))
        {
            return ".ass";
        }

        return ".srt";
    }

    private static bool IsSupportedSubtitleExtension(string extension)
    {
        if (string.IsNullOrEmpty(extension))
        {
            return false;
        }

        string normalized = NormalizeExtension(extension);
        return PreferredExtensions.Contains(normalized, StringComparer.OrdinalIgnoreCase);
    }

    private static string NormalizeExtension(string extension)
    {
        if (string.IsNullOrWhiteSpace(extension))
        {
            return ".srt";
        }

        string lower = extension.Trim().ToLowerInvariant();
        if (lower == ".ssa")
        {
            return ".ass";
        }

        return lower.StartsWith('.') ? lower : "." + lower;
    }

    private static string SanitizeFileName(string fileName, string extension)
    {
        string baseName = Path.GetFileNameWithoutExtension(fileName);
        if (string.IsNullOrWhiteSpace(baseName))
        {
            baseName = "subtitle";
        }

        foreach (char invalid in Path.GetInvalidFileNameChars())
        {
            baseName = baseName.Replace(invalid, '_');
        }

        baseName = baseName.Trim();
        if (baseName.Length > 120)
        {
            baseName = baseName[..120];
        }

        return $"{baseName}{extension}";
    }
}
