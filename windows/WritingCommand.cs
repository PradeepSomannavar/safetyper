using System.Text.Json;

namespace Safetyper.Windows;

internal enum WritingCommand { Polish, DraftEmail, ImprovePrompt, OrganizeNotes, MakeConcise, MakeProfessional }

internal static class WritingCommands
{
    public static string? ReadResult(string original, string response, IReadOnlyList<string> dictionary,
        bool allowDroppedEmails = false)
    {
        using var output = JsonDocument.Parse(response);
        if (output.RootElement.ValueKind != JsonValueKind.Object)
            return null;
        JsonElement value = default;
        var hasText = output.RootElement.TryGetProperty("text", out value) ||
            output.RootElement.TryGetProperty("rewrite", out value) ||
            output.RootElement.TryGetProperty("result", out value) ||
            output.RootElement.TryGetProperty("body", out value);
        if (!hasText || value.ValueKind != JsonValueKind.String)
            return null;
        var text = value.GetString()!.Trim();
        if (text.Length == 0 || text.Length > 2400 || text.Contains("```", StringComparison.Ordinal) ||
            text.Any(character => char.IsControl(character) && character is not ('\r' or '\n' or '\t')))
            return null;
        var left = original.Length - original.TrimStart().Length;
        var right = original.TrimEnd().Length;
        var ending = original.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" :
            original.Contains('\r') ? "\r" : "\n";
        text = original[..left] + text.ReplaceLineEndings(ending) + original[right..];
        var terms = ProtectedTerms.MatchEntries(original, dictionary);
        return text == original || !RewritePolicy.PreservesLiterals(original, text, allowDroppedEmails) ||
            !ProtectedTerms.Preserves(original, text, terms) ? null : text;
    }
}
