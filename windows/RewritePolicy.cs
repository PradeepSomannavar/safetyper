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

    // Only allow a leading transposition into a recognizable editing command.
    // Reported names are validated separately before this exception is considered.
    private static readonly HashSet<string> PromptOpeners = new(StringComparer.OrdinalIgnoreCase)
    {
        "Compare", "Create", "Describe", "Draft", "Explain", "Generate", "List", "Rewrite",
        "Review", "Summarize", "Translate", "Write",
    };

    // Strict literals that must always survive intact: URLs, inline code, @handles, and emails.
    [GeneratedRegex(@"https?://[^\s<>]+|`[^`\r\n]+`|(?<![\w@])@[\w.-]+|[\w.+%-]+@[\w.-]+\.[\p{L}]{2,}")]
    private static partial Regex StrictLiterals();

    // Multi-digit or formatted numbers (prices, times, exit codes, dates, versions) that shouldn't silently change value.
    [GeneratedRegex(@"(?<!\w)[+−-]?\p{Sc}?\p{Nd}+(?:[.,:/]\p{Nd}+)+(?:\s*[aApP]\.?[mM]\.?)?(?!\w)|(?<!\w)\p{Sc}\p{Nd}+(?:[.,]\p{Nd}+)?(?!\w)|(?<!\w)\p{Nd}{2,}(?:[%‰])?(?!\w)")]
    private static partial Regex SignificantNumbers();

    [GeneratedRegex(@"[\p{L}\p{M}\p{N}_]+(?:['’.-][\p{L}\p{M}\p{N}_]+)*")]
    private static partial Regex Words();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    public static string? Accept(string original, string response, bool selection = false)
    {
        using var document = JsonDocument.Parse(response);
        var result = document.RootElement;
        if (result.ValueKind != JsonValueKind.Object)
            return null;

        JsonElement text = default;
        var hasText = result.TryGetProperty("rewrite", out text) || result.TryGetProperty("text", out text);
        if (!hasText || text.ValueKind != JsonValueKind.String)
            return null;

        JsonElement names = default;
        var hasNames = (result.TryGetProperty("names", out names) || result.TryGetProperty("name", out names)) &&
            names.ValueKind == JsonValueKind.Array;

        var rewrite = text.GetString()!.Trim();
        if (selection && rewrite.Length != 0)
        {
            var leading = original.Length - original.TrimStart().Length;
            var trailing = original.TrimEnd().Length;
            var ending = original.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" :
                original.Contains('\r') ? "\r" : "\n";
            rewrite = original[..leading] + rewrite.ReplaceLineEndings(ending) + original[trailing..];
        }
        if (rewrite.Length == 0 || rewrite.Length > original.Length + (selection ? 240 : 120) ||
            rewrite.Any(character => char.IsControl(character) && !(selection && character is '\r' or '\n' or '\t')) ||
            (selection && original.ReplaceLineEndings("\n").Count(character => character == '\n') !=
                rewrite.ReplaceLineEndings("\n").Count(character => character == '\n')) ||
            !PreservesLiterals(original, rewrite))
            return null;

        if (hasNames && names.GetArrayLength() <= 4)
        {
            foreach (var name in names.EnumerateArray())
            {
                if (name.ValueKind != JsonValueKind.String || name.GetString() is not { Length: > 0 } value ||
                    value.Contains(' '))
                    continue;

                var pattern = Whole(value);
                const RegexOptions options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
                var originals = Regex.Matches(original, pattern, options);
                if (originals.Count == 0 || originals.Any(match => match.Value != originals[0].Value))
                    continue;
                if (originals.Count == Regex.Count(rewrite, pattern, options))
                    rewrite = Regex.Replace(rewrite, pattern, _ => originals[0].Value, options);
            }
        }

        if (string.Equals(Comparable(original), Comparable(rewrite), StringComparison.OrdinalIgnoreCase))
            return null;

        var words = Words().Matches(original);
        for (var index = 0; index < words.Count; index++)
        {
            var word = words[index];
            if (word.Value.Length < 2 || !word.Value.Any(char.IsUpper) || word.Value.Any(char.IsNumber) ||
                IsSentenceStart(original, word.Index) ||
                OpeningWords.Contains(word.Value) ||
                (index == 0 && IsOpeningTypo(word.Value, rewrite)))
                continue;
            if (!SameOccurrences(original, rewrite, word.Value))
                return null;
        }
        return rewrite;
    }

    private static bool IsSentenceStart(string text, int index)
    {
        var i = index - 1;
        while (i >= 0 && (text[i] == ' ' || text[i] == '\t' || text[i] == '"' || text[i] == '\'' || text[i] == '('))
            i--;
        return i < 0 || text[i] is '.' or '!' or '?' or '\n' or '\r' or ':';
    }

    private static string Comparable(string value) =>
        Spaces().Replace(value.Trim().TrimEnd('.', '?', '!'), " ").Replace('’', '\'');

    private static bool IsOpeningTypo(string original, string rewrite)
    {
        var first = Words().Match(rewrite);
        if (!first.Success || !PromptOpeners.Contains(first.Value) || first.Length != original.Length)
            return false;

        var before = original.ToUpperInvariant();
        var after = first.Value.ToUpperInvariant();
        var index = 0;
        while (index < before.Length && before[index] == after[index])
            index++;

        return index + 1 < before.Length && before[index] == after[index + 1] &&
            before[index + 1] == after[index] && before.AsSpan(index + 2).SequenceEqual(after.AsSpan(index + 2));
    }

    [GeneratedRegex(@"\b(?:actually|wait\s+no|no\s+wait|no\s+actually|make\s+it|i\s+mean|instead)\b", RegexOptions.IgnoreCase)]
    private static partial Regex SelfCorrectionMarker();

    internal static bool HasSelfCorrection(string text) => SelfCorrectionMarker().IsMatch(text);

    private static IEnumerable<string> ProtectedStrictLiterals(string line) =>
        StrictLiterals().Matches(line).Select(match => match.Value.TrimEnd('.', ',', ';', '!', '?', ')'));

    internal static bool PreservesLiterals(string original, string candidate, bool allowDroppedEmails = false)
    {
        var strictExpected = ProtectedStrictLiterals(original).ToArray();
        var strictActual = ProtectedStrictLiterals(candidate).ToArray();
        foreach (var token in strictExpected)
        {
            if (allowDroppedEmails && token.Contains('@') && !token.StartsWith('@'))
                continue;
            var exactCase = token.StartsWith("http", StringComparison.OrdinalIgnoreCase) || token.StartsWith('`');
            var comparison = exactCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            if (!strictActual.Any(actual => string.Equals(actual, token, comparison)))
                return false;
        }

        if (SelfCorrectionMarker().IsMatch(original))
            return true;

        var normalizedCandidate = Spaces().Replace(candidate, " ");
        foreach (Match number in SignificantNumbers().Matches(original))
        {
            var token = Spaces().Replace(number.Value.TrimEnd('.', ',', ';', '!', '?', ')'), " ");
            if (!normalizedCandidate.Contains(token, StringComparison.OrdinalIgnoreCase))
                return false;
        }
        return true;
    }

    private static bool SameOccurrences(string original, string rewrite, string value)
    {
        var whole = Whole(value);
        var originalCount = Regex.Count(original, whole);
        return originalCount != 0 && originalCount == Regex.Count(rewrite, whole);
    }

    private static string Whole(string value) =>
        $@"(?<![\p{{L}}\p{{M}}\p{{N}}_]){Regex.Escape(value)}(?![\p{{L}}\p{{M}}\p{{N}}_])";
}
