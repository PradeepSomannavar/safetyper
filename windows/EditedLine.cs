namespace Safetyper.Windows;

internal readonly record struct EditedLine(int Offset, string Text)
{
    public static EditedLine? Find(string before, string after)
    {
        // The unchanged suffix starts just after the latest change, even when
        // a user is editing an earlier line in a multi-line draft.
        var prefix = 0;
        while (prefix < Math.Min(before.Length, after.Length) && before[prefix] == after[prefix])
            prefix++;
        var oldEnd = before.Length;
        var newEnd = after.Length;
        while (oldEnd > prefix && newEnd > prefix && before[oldEnd - 1] == after[newEnd - 1])
        {
            oldEnd--;
            newEnd--;
        }
        if (newEnd == 0 || after[newEnd - 1] is '\r' or '\n')
            return null;

        var start = newEnd - 1;
        while (start > 0 && after[start - 1] is not ('\r' or '\n'))
            start--;
        var end = newEnd;
        while (end < after.Length && after[end] is not ('\r' or '\n'))
            end++;
        var trimmed = after.AsSpan(start, end - start).TrimStart();
        start = end - trimmed.Length;
        trimmed = trimmed.TrimEnd();
        if (trimmed.IsEmpty || trimmed.Length > 600)
            return null;
        var line = trimmed.ToString();
        return line.Any(char.IsLetter) ? new EditedLine(start, line) : null;
    }
}
