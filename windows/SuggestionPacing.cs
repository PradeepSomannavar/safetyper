using System.Text.RegularExpressions;

namespace Safetyper.Windows;

internal static partial class SuggestionPacing
{
    public static int Delay(SuggestionTiming timing) => timing == SuggestionTiming.AfterPause ? 850 : 280;

    public static bool CanSuggest(string line, SuggestionTiming timing) =>
        timing != SuggestionTiming.SentenceEnd || SentenceEnding().IsMatch(line);

    public static bool SameAfterDismissal(string original, string edited) =>
        string.Equals(Comparable(original), Comparable(edited), StringComparison.OrdinalIgnoreCase);

    private static string Comparable(string text) =>
        Spaces().Replace(text.Trim().TrimEnd('.', '!', '?', '。', '！', '？').TrimEnd(), " ");

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex("""[.!?。！？]["'”’…)\]]*\s*$""")]
    private static partial Regex SentenceEnding();
}
