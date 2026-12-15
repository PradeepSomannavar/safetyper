using System.Text.Json;

namespace Safetyper.Windows;

internal enum EmailAction { Draft, Finish }

internal readonly record struct EmailAdvice(EmailAction? Action, string? Rewrite);

internal static class EmailActions
{
    public static bool CanAssess(string? site, string editorName, string body) =>
        string.Equals(site, "mail.google.com", StringComparison.OrdinalIgnoreCase) &&
        editorName.Contains("Message Body", StringComparison.OrdinalIgnoreCase) &&
        body.Trim().Length is >= 12 and <= 1200;

    public static EmailAdvice ReadAdvice(string line, string response, IReadOnlyList<string> dictionary)
    {
        using var output = JsonDocument.Parse(response);
        var root = output.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("action", out var action) || action.ValueKind != JsonValueKind.String)
            return default;

        switch (action.GetString())
        {
            case "draft":
                return new EmailAdvice(EmailAction.Draft, null);
            case "finish":
                return new EmailAdvice(EmailAction.Finish, null);
            case "rewrite":
                if (!root.TryGetProperty("rewrite", out var proposed) || !root.TryGetProperty("names", out var names))
                    return default;
                var rewrite = RewritePolicy.Accept(line, JsonSerializer.Serialize(new { rewrite = proposed, names }));
                var matches = ProtectedTerms.MatchEntries(line, dictionary);
                return rewrite is not null && ProtectedTerms.Preserves(line, rewrite, matches)
                    ? new EmailAdvice(null, rewrite) : default;
            default:
                return default;
        }
    }

    public static string? ReadGenerated(string original, EmailAction action, string response,
        IReadOnlyList<string> dictionary)
    {
        if (string.IsNullOrWhiteSpace(original))
            return null;
        using var output = JsonDocument.Parse(response);
        if (output.RootElement.ValueKind != JsonValueKind.Object)
            return null;
        JsonElement value = default;
        var hasBody = output.RootElement.TryGetProperty("body", out value) ||
            output.RootElement.TryGetProperty("text", out value) ||
            output.RootElement.TryGetProperty("email", out value) ||
            output.RootElement.TryGetProperty("draft", out value);
        if (!hasBody || value.ValueKind != JsonValueKind.String)
            return null;

        var text = value.GetString()!.Trim();
        if (text.Length == 0 || text.Length > 2400 ||
            text.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t')) ||
            text.StartsWith("Subject:", StringComparison.OrdinalIgnoreCase) || text.Contains("```", StringComparison.Ordinal))
            return null;

        var ending = original.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        text = text.ReplaceLineEndings(ending);
        if (action == EmailAction.Finish)
        {
            var prefix = FinishPrefix(original);
            if (text.StartsWith(prefix.Trim(), StringComparison.OrdinalIgnoreCase))
                return null;
            var last = prefix.TrimEnd()[^1];
            var separator = prefix.EndsWith(ending, StringComparison.Ordinal) || last is '.' or '?' or '!'
                ? (prefix.EndsWith(ending, StringComparison.Ordinal) ? "" : ending + ending)
                : (char.IsWhiteSpace(prefix[^1]) ? "" : " ");
            text = prefix + separator + text;
        }

        var matches = ProtectedTerms.MatchEntries(original, dictionary);
        return RewritePolicy.PreservesLiterals(original, text, allowDroppedEmails: true) &&
            ProtectedTerms.Preserves(original, text, matches) ? text : null;
    }

    private static string FinishPrefix(string original)
    {
        var lastStart = original.TrimEnd().LastIndexOfAny(['\r', '\n']) + 1;
        var last = original.AsSpan(lastStart).Trim();
        return lastStart > 0 && last.StartsWith("[") && last.EndsWith("]") &&
            original.AsSpan(0, lastStart).Trim().Length > 0 ? original[..lastStart] : original;
    }
}
