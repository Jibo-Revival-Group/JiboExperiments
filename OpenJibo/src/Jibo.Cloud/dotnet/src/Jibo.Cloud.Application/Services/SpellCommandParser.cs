using System.Text.RegularExpressions;

namespace Jibo.Cloud.Application.Services;

public static class SpellCommandParser
{
    private static readonly string[] CommandLeadPhrases =
    [
        "hey jibo",
        "hello jibo",
        "hi jibo",
        "jibo",
        "o",
        "oh",
        "so",
        "well",
        "um",
        "uh",
        "hmm",
        "erm",
        "ah",
        "please",
        "ok jibo",
        "okay jibo"
    ];

    private static readonly string[] PrefixPatterns =
    [
        "what is the spelling of",
        "what s the spelling of",
        "what's the spelling of",
        "how do you spell",
        "how does one spell",
        "could you spell",
        "can you spell",
        "how to spell",
        "spell"
    ];

    private static readonly Regex HowIsSpelledPattern = new(
        @"^how is (?<word>.+?) (?:spelled|spelt)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static bool TryParse(string? transcript, out string? word)
    {
        word = null;
        var normalized = NormalizeCommandPhrase(transcript);
        if (string.IsNullOrWhiteSpace(normalized)) return false;

        foreach (var prefix in PrefixPatterns)
        {
            if (normalized.Equals(prefix, StringComparison.Ordinal))
                return true;

            if (!normalized.StartsWith($"{prefix} ", StringComparison.Ordinal))
                continue;

            word = CleanWord(normalized[(prefix.Length + 1)..]);
            return true;
        }

        var match = HowIsSpelledPattern.Match(normalized);
        if (!match.Success) return false;

        word = CleanWord(match.Groups["word"].Value);
        return true;
    }

    internal static string? ParseCompoundTarget(string clause)
    {
        if (!TryParse(clause, out var word) || word is null) return null;

        // Leave conjunctions available as boundaries between complete requests.
        var words = word.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length > 1 && words.Any(part => part is "and" or "then" or "but" or "or") ? null : word;
    }

    private static string? CleanWord(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;

        var cleaned = value.Trim().TrimEnd('?', '.', '!', ',');
        if (string.IsNullOrWhiteSpace(cleaned)) return null;

        var normalized = cleaned.ToLowerInvariant();
        if (!normalized.Any(char.IsLetter)) return null;

        return cleaned;
    }

    private static string NormalizeCommandPhrase(string? value)
    {
        var normalized = TranscriptTextNormalizer.NormalizeLooseText(value);
        return TranscriptTextNormalizer.StripLeadingPhrases(normalized, CommandLeadPhrases);
    }
}
