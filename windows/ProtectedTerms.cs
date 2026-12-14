using System.Text.RegularExpressions;

namespace Safetyper.Windows;

internal static class ProtectedTerms
{
    public const int MaxEntries = 100;
    public const int MaxLength = 80;
    private const RegexOptions MatchOptions = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    public static bool TryParse(string text, out string[] entries)
    {
        entries = text.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return entries.Length <= MaxEntries &&
            entries.All(entry => entry.Length <= MaxLength && !entry.Any(char.IsControl));
    }

    public static string[] MatchEntries(string draft, IReadOnlyList<string> entries) =>
        entries.Where(entry => Regex.IsMatch(draft, Pattern(entry), MatchOptions)).ToArray();

    public static string[] OriginalSpellings(string draft, IReadOnlyList<string> entries) =>
        entries.SelectMany(entry => Regex.Matches(draft, Pattern(entry), MatchOptions).Select(match => match.Value))
            .Distinct(StringComparer.Ordinal).ToArray();

    public static bool Preserves(string original, string rewrite, IReadOnlyList<string> entries) =>
        entries.All(entry => OriginalSpellingsWithRepeats(original, entry)
            .SequenceEqual(OriginalSpellingsWithRepeats(rewrite, entry), StringComparer.Ordinal));

    private static IEnumerable<string> OriginalSpellingsWithRepeats(string draft, string entry) =>
        Regex.Matches(draft, Pattern(entry), MatchOptions).Select(match => match.Value);

    private static string Pattern(string entry) =>
        $@"(?<![\p{{L}}\p{{M}}\p{{N}}_]){Regex.Escape(entry)}(?![\p{{L}}\p{{M}}\p{{N}}_])";
}
