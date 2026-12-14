namespace Safetyper.Windows;

internal readonly record struct RewriteContext(string? Before, string? After)
{
    private const int LineLimit = 240;
    public bool HasText => Before is not null || After is not null;

    public static RewriteContext Capture(string field, int offset, int length)
    {
        if (offset < 0 || length <= 0 || offset > field.Length - length)
            return default;

        var lineStart = offset;
        while (lineStart > 0 && !IsBreak(field[lineStart - 1]))
            lineStart--;
        var lineEnd = offset + length;
        while (lineEnd < field.Length && !IsBreak(field[lineEnd]))
            lineEnd++;

        return new RewriteContext(
            lineStart > 0 ? ReadBefore(field, lineStart) : null,
            lineEnd < field.Length ? ReadAfter(field, lineEnd) : null);
    }

    private static string? ReadBefore(string field, int lineStart)
    {
        var end = lineStart - 1;
        if (end > 0 && field[end] == '\n' && field[end - 1] == '\r')
            end--;
        var start = end;
        while (start > 0 && !IsBreak(field[start - 1]))
            start--;
        return BoundedLine(field.AsSpan(start, end - start));
    }

    private static string? ReadAfter(string field, int lineEnd)
    {
        var start = lineEnd + 1;
        if (start < field.Length && field[lineEnd] == '\r' && field[start] == '\n')
            start++;
        var end = start;
        while (end < field.Length && !IsBreak(field[end]))
            end++;
        return BoundedLine(field.AsSpan(start, end - start));
    }

    private static string? BoundedLine(ReadOnlySpan<char> line)
    {
        line = line.Trim();
        return line.IsEmpty || line.Length > LineLimit ? null : line.ToString();
    }

    private static bool IsBreak(char character) => character is '\r' or '\n';
}
