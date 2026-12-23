using System;
using System.Collections.Generic;
using Screenbox.Core.Models.Subtitles;

namespace Screenbox.Core.Helpers;

/// <summary>
/// Normalizes ISO-639 language codes and display labels for subtitle searching and matching.
/// </summary>
public static class SubtitleLanguageHelper
{
    public static IReadOnlyList<SubtitleLanguageOption> CommonLanguages { get; } = new SubtitleLanguageOption[]
    {
        new("en", "English"),
        new("es", "Spanish"),
        new("fr", "French"),
        new("de", "German"),
        new("hi", "Hindi"),
        new("ja", "Japanese"),
        new("ko", "Korean"),
        new("pt", "Portuguese"),
        new("it", "Italian"),
        new("ar", "Arabic"),
        new("ru", "Russian"),
        new("zh", "Chinese"),
        new("tr", "Turkish"),
        new("nl", "Dutch"),
        new("pl", "Polish"),
        new("id", "Indonesian"),
        new("all", "All languages")
    };

    private static readonly Dictionary<string, (string TwoLetter, string ThreeLetter, string DisplayName)> Map =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["en"] = ("en", "eng", "English"),
            ["eng"] = ("en", "eng", "English"),
            ["english"] = ("en", "eng", "English"),

            ["es"] = ("es", "spa", "Spanish"),
            ["spa"] = ("es", "spa", "Spanish"),
            ["spanish"] = ("es", "spa", "Spanish"),

            ["fr"] = ("fr", "fre", "French"),
            ["fre"] = ("fr", "fre", "French"),
            ["fra"] = ("fr", "fre", "French"),
            ["french"] = ("fr", "fre", "French"),

            ["de"] = ("de", "ger", "German"),
            ["ger"] = ("de", "ger", "German"),
            ["deu"] = ("de", "ger", "German"),
            ["german"] = ("de", "ger", "German"),

            ["hi"] = ("hi", "hin", "Hindi"),
            ["hin"] = ("hi", "hin", "Hindi"),
            ["hindi"] = ("hi", "hin", "Hindi"),

            ["ja"] = ("ja", "jpn", "Japanese"),
            ["jpn"] = ("ja", "jpn", "Japanese"),
            ["japanese"] = ("ja", "jpn", "Japanese"),

            ["ko"] = ("ko", "kor", "Korean"),
            ["kor"] = ("ko", "kor", "Korean"),
            ["korean"] = ("ko", "kor", "Korean"),

            ["pt"] = ("pt", "por", "Portuguese"),
            ["por"] = ("pt", "por", "Portuguese"),
            ["pt-br"] = ("pt", "pob", "Portuguese (BR)"),
            ["pob"] = ("pt", "pob", "Portuguese (BR)"),
            ["portuguese"] = ("pt", "por", "Portuguese"),

            ["it"] = ("it", "ita", "Italian"),
            ["ita"] = ("it", "ita", "Italian"),
            ["italian"] = ("it", "ita", "Italian"),

            ["ar"] = ("ar", "ara", "Arabic"),
            ["ara"] = ("ar", "ara", "Arabic"),
            ["arabic"] = ("ar", "ara", "Arabic"),

            ["ru"] = ("ru", "rus", "Russian"),
            ["rus"] = ("ru", "rus", "Russian"),
            ["russian"] = ("ru", "rus", "Russian"),

            ["zh"] = ("zh", "chi", "Chinese"),
            ["chi"] = ("zh", "chi", "Chinese"),
            ["zho"] = ("zh", "chi", "Chinese"),
            ["chinese"] = ("zh", "chi", "Chinese"),

            ["tr"] = ("tr", "tur", "Turkish"),
            ["tur"] = ("tr", "tur", "Turkish"),
            ["turkish"] = ("tr", "tur", "Turkish"),

            ["nl"] = ("nl", "dut", "Dutch"),
            ["dut"] = ("nl", "dut", "Dutch"),
            ["nld"] = ("nl", "dut", "Dutch"),
            ["dutch"] = ("nl", "dut", "Dutch"),

            ["pl"] = ("pl", "pol", "Polish"),
            ["pol"] = ("pl", "pol", "Polish"),
            ["polish"] = ("pl", "pol", "Polish"),

            ["id"] = ("id", "ind", "Indonesian"),
            ["ind"] = ("id", "ind", "Indonesian"),
            ["indonesian"] = ("id", "ind", "Indonesian"),

            // Additional common OpenSubtitles ISO-639-1 / ISO-639-2B / ISO-639-2T codes
            ["bg"] = ("bg", "bul", "Bulgarian"), ["bul"] = ("bg", "bul", "Bulgarian"),
            ["bn"] = ("bn", "ben", "Bengali"), ["ben"] = ("bn", "ben", "Bengali"),
            ["ca"] = ("ca", "cat", "Catalan"), ["cat"] = ("ca", "cat", "Catalan"),
            ["cs"] = ("cs", "cze", "Czech"), ["cze"] = ("cs", "cze", "Czech"), ["ces"] = ("cs", "cze", "Czech"),
            ["da"] = ("da", "dan", "Danish"), ["dan"] = ("da", "dan", "Danish"),
            ["el"] = ("el", "ell", "Greek"), ["ell"] = ("el", "ell", "Greek"), ["gre"] = ("el", "ell", "Greek"),
            ["et"] = ("et", "est", "Estonian"), ["est"] = ("et", "est", "Estonian"),
            ["fa"] = ("fa", "per", "Persian"), ["per"] = ("fa", "per", "Persian"), ["fas"] = ("fa", "per", "Persian"),
            ["fi"] = ("fi", "fin", "Finnish"), ["fin"] = ("fi", "fin", "Finnish"),
            ["he"] = ("he", "heb", "Hebrew"), ["heb"] = ("he", "heb", "Hebrew"),
            ["hr"] = ("hr", "hrv", "Croatian"), ["hrv"] = ("hr", "hrv", "Croatian"),
            ["hu"] = ("hu", "hun", "Hungarian"), ["hun"] = ("hu", "hun", "Hungarian"),
            ["is"] = ("is", "ice", "Icelandic"), ["ice"] = ("is", "ice", "Icelandic"), ["isl"] = ("is", "ice", "Icelandic"),
            ["lt"] = ("lt", "lit", "Lithuanian"), ["lit"] = ("lt", "lit", "Lithuanian"),
            ["lv"] = ("lv", "lav", "Latvian"), ["lav"] = ("lv", "lav", "Latvian"),
            ["mk"] = ("mk", "mac", "Macedonian"), ["mac"] = ("mk", "mac", "Macedonian"), ["mkd"] = ("mk", "mac", "Macedonian"),
            ["ms"] = ("ms", "may", "Malay"), ["may"] = ("ms", "may", "Malay"), ["msa"] = ("ms", "may", "Malay"),
            ["no"] = ("no", "nor", "Norwegian"), ["nor"] = ("no", "nor", "Norwegian"), ["nob"] = ("no", "nor", "Norwegian"),
            ["ro"] = ("ro", "rum", "Romanian"), ["rum"] = ("ro", "rum", "Romanian"), ["ron"] = ("ro", "rum", "Romanian"),
            ["sk"] = ("sk", "slo", "Slovak"), ["slo"] = ("sk", "slo", "Slovak"), ["slk"] = ("sk", "slo", "Slovak"),
            ["sl"] = ("sl", "slv", "Slovenian"), ["slv"] = ("sl", "slv", "Slovenian"),
            ["sq"] = ("sq", "alb", "Albanian"), ["alb"] = ("sq", "alb", "Albanian"), ["sqi"] = ("sq", "alb", "Albanian"),
            ["sr"] = ("sr", "srp", "Serbian"), ["srp"] = ("sr", "srp", "Serbian"), ["scc"] = ("sr", "srp", "Serbian"),
            ["sv"] = ("sv", "swe", "Swedish"), ["swe"] = ("sv", "swe", "Swedish"),
            ["ta"] = ("ta", "tam", "Tamil"), ["tam"] = ("ta", "tam", "Tamil"),
            ["te"] = ("te", "tel", "Telugu"), ["tel"] = ("te", "tel", "Telugu"),
            ["th"] = ("th", "tha", "Thai"), ["tha"] = ("th", "tha", "Thai"),
            ["uk"] = ("uk", "ukr", "Ukrainian"), ["ukr"] = ("uk", "ukr", "Ukrainian"),
            ["ur"] = ("ur", "urd", "Urdu"), ["urd"] = ("ur", "urd", "Urdu"),
            ["vi"] = ("vi", "vie", "Vietnamese"), ["vie"] = ("vi", "vie", "Vietnamese"),
            ["zht"] = ("zh", "chi", "Chinese (Traditional)"), ["zhe"] = ("zh", "chi", "Chinese")
        };

    public static string NormalizeToTwoLetter(string? rawLanguage)
    {
        if (string.IsNullOrWhiteSpace(rawLanguage))
        {
            return "en";
        }

        string trimmed = rawLanguage.Trim();
        if (string.Equals(trimmed, "all", StringComparison.OrdinalIgnoreCase))
        {
            return "all";
        }

        if (Map.TryGetValue(trimmed, out var info))
        {
            return info.TwoLetter;
        }

        int dashIndex = trimmed.IndexOf('-');
        if (dashIndex > 0)
        {
            string prefix = trimmed[..dashIndex].ToLowerInvariant();
            return Map.TryGetValue(prefix, out var prefixInfo) ? prefixInfo.TwoLetter : prefix;
        }

        return trimmed.ToLowerInvariant();
    }

    public static string NormalizeToThreeLetter(string? rawLanguage)
    {
        if (string.IsNullOrWhiteSpace(rawLanguage))
        {
            return "eng";
        }

        string trimmed = rawLanguage.Trim();
        if (Map.TryGetValue(trimmed, out var info))
        {
            return info.ThreeLetter;
        }

        return trimmed.ToLowerInvariant();
    }

    public static string GetDisplayName(string? rawLanguage)
    {
        if (string.IsNullOrWhiteSpace(rawLanguage))
        {
            return "Unknown";
        }

        string trimmed = rawLanguage.Trim();
        if (Map.TryGetValue(trimmed, out var info))
        {
            return info.DisplayName;
        }

        return trimmed.ToUpperInvariant();
    }

    public static IReadOnlyList<string> ParsePreferredLanguages(string? commaSeparatedLanguages)
    {
        if (string.IsNullOrWhiteSpace(commaSeparatedLanguages))
        {
            return (string[])["en"];
        }

        string[] parts = commaSeparatedLanguages.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        List<string> normalized = [];
        foreach (string part in parts)
        {
            string code = NormalizeToTwoLetter(part);
            if (!normalized.Exists(existing => string.Equals(existing, code, StringComparison.OrdinalIgnoreCase)))
            {
                normalized.Add(code);
            }
        }

        return normalized.Count > 0 ? normalized : (string[])["en"];
    }

    /// <summary>
    /// Returns the index in <see cref="CommonLanguages"/> matching <paramref name="languageCode"/>, or 0 if not found.
    /// </summary>
    public static int FindCommonLanguageIndex(string? languageCode)
    {
        if (string.IsNullOrWhiteSpace(languageCode))
        {
            return 0;
        }

        string trimmed = languageCode.Trim();
        for (int i = 0; i < CommonLanguages.Count; i++)
        {
            if (string.Equals(CommonLanguages[i].Code, trimmed, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        string normalized = NormalizeToTwoLetter(trimmed);
        for (int i = 0; i < CommonLanguages.Count; i++)
        {
            if (string.Equals(CommonLanguages[i].Code, normalized, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return 0;
    }

    public static bool MatchesLanguageFilter(string? candidateLanguage, IReadOnlyList<string>? requestedLanguages)
    {
        if (requestedLanguages is null || requestedLanguages.Count == 0)
        {
            return true;
        }

        foreach (string lang in requestedLanguages)
        {
            if (string.Equals(lang, "all", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        string candidateTwo = NormalizeToTwoLetter(candidateLanguage);
        foreach (string requested in requestedLanguages)
        {
            string requestedTwo = NormalizeToTwoLetter(requested);
            if (string.Equals(candidateTwo, requestedTwo, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
