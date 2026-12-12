using System.Text.Json;
using System.Text.RegularExpressions;

namespace Safetyper.Windows;

internal static partial class RewritePolicy
{
    private static readonly HashSet<string> OpeningWords = new(StringComparer.Ordinal)
    {
        "A", "An", "Are", "Can", "Could", "Did", "Do", "Does", "Had", "Has", "Have", "Hey", "Hi",
        "How", "I", "If", "Is", "It", "Let", "May", "My", "Our", "Please", "Shall", "Should", "So",
        "Thanks", "That", "The", "There", "These", "They", "This", "Those", "Was", "We", "Were",
        "What", "When", "Where", "Which", "Who", "Why", "Will", "Would", "You", "Your",
    };

    // Capture literal values, including signed quantities, decimal separators and alphanumeric IDs.
    [GeneratedRegex(@"https?://[^\s<>]+|`[^`\r\n]+`|(?<![\w@])@[\w.-]+|[\w.+%-]+@[\w.-]+\.[\p{L}]{2,}|(?<!\w)[+-]?\p{Sc}?\p{Nd}+(?:[.,:/-]\p{Nd}+)*(?:[%‰])?(?!\w)|\w*\p{Nd}\w*")]
    private static partial Regex Literals();

    [GeneratedRegex(@"[\p{L}\p{M}\p{N}_]+(?:['’.-][\p{L}\p{M}\p{N}_]+)*")]
    private static partial Regex Words();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    public static string? Accept(string original, string response)
    {
        using var document = JsonDocument.Parse(response);
        var result = document.RootElement;
        if (result.ValueKind != JsonValueKind.Object || result.EnumerateObject().Count() != 2 ||
            !result.TryGetProperty("rewrite", out var text) || text.ValueKind != JsonValueKind.String ||
            !result.TryGetProperty("names", out var names) || names.ValueKind != JsonValueKind.Array)
            return null;

        var rewrite = text.GetString()!.Trim();
        if (rewrite.Length == 0 || rewrite.Length > original.Length + 80 || rewrite.Any(char.IsControl) ||
            !ProtectedLiterals(original).SequenceEqual(ProtectedLiterals(rewrite)))
            return null;

        foreach (var name in names.EnumerateArray())
        {
            if (name.ValueKind != JsonValueKind.String || name.GetString() is not { Length: > 0 } value)
                return null;

            var pattern = Whole(value);
            const RegexOptions options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
            var originals = Regex.Matches(original, pattern, options);
            if (originals.Count == 0 || originals.Any(match => match.Value != originals[0].Value) ||
                originals.Count != Regex.Count(rewrite, pattern, options))
                return null;
            rewrite = Regex.Replace(rewrite, pattern, _ => originals[0].Value, options);
        }

        if (string.Equals(Comparable(original), Comparable(rewrite), StringComparison.OrdinalIgnoreCase))
            return null;

        var words = Words().Matches(original);
        for (var index = 0; index < words.Count; index++)
        {
            var word = words[index];
            if (word.Value.Length < 2 || !word.Value.Any(char.IsUpper) || word.Value.Any(char.IsNumber) ||
                (index == 0 && OpeningWords.Contains(word.Value)))
                continue;
            if (!SameOccurrences(original, rewrite, word.Value))
                return null;
        }
        return rewrite;
    }

    private static string Comparable(string value) =>
        Spaces().Replace(value.Trim().TrimEnd('.', '?', '!'), " ").Replace('’', '\'');

    private static IEnumerable<string> ProtectedLiterals(string line) =>
        Literals().Matches(line).Select(match => match.Value.TrimEnd('.', ',', ';', '!', '?', ')'));

    private static bool SameOccurrences(string original, string rewrite, string value)
    {
        var whole = Whole(value);
        var originalCount = Regex.Count(original, whole);
        return originalCount != 0 && originalCount == Regex.Count(rewrite, whole);
    }

    private static string Whole(string value) =>
        $@"(?<![\p{{L}}\p{{M}}\p{{N}}_]){Regex.Escape(value)}(?![\p{{L}}\p{{M}}\p{{N}}_])";
}
