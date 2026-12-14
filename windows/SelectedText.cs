using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace Safetyper.Windows;

internal readonly record struct SelectedText(int Offset, string Text)
{
    public const int Limit = 1200;

    public static bool TryReadForCommand(AutomationElement element, string field, out SelectedText? selected)
    {
        selected = null;
        try
        {
            if (!element.TryGetCurrentPattern(TextPattern.Pattern, out var pattern) ||
                pattern is not TextPattern editor)
                return true;

            var ranges = editor.GetSelection();
            if (ranges.Length == 0)
                return true;
            if (ranges.Length != 1)
                return false;
            if (ranges[0].GetText(1).Length == 0)
                return true;

            selected = Read(element, field);
            return selected is not null;
        }
        catch (Exception ex) when (CorrectionContext.IsAutomationError(ex))
        {
            return true;
        }
    }

    public static SelectedText? Read(AutomationElement element, string field)
    {
        try
        {
            if (!element.TryGetCurrentPattern(TextPattern.Pattern, out var pattern) ||
                pattern is not TextPattern editor || editor.GetSelection() is not [var selection])
                return null;
            var text = selection.GetText(Limit + 1);
            if (text.Length == 0 || text.Length > Limit)
                return null;

            var before = editor.DocumentRange;
            before.MoveEndpointByRange(TextPatternRangeEndpoint.End, selection, TextPatternRangeEndpoint.Start);
            return Find(field, before.GetText(12_001), text);
        }
        catch (Exception ex) when (CorrectionContext.IsAutomationError(ex))
        {
            return null;
        }
    }

    public static SelectedText? Find(string field, string prefix, string selection)
    {
        if (selection.Length == 0 || selection.Length > Limit || string.IsNullOrWhiteSpace(selection))
            return null;
        var normalized = field.ReplaceLineEndings("\n");
        prefix = prefix.ReplaceLineEndings("\n");
        selection = selection.ReplaceLineEndings("\n");
        if (!normalized.StartsWith(prefix, StringComparison.Ordinal) ||
            !normalized.AsSpan(prefix.Length).StartsWith(selection, StringComparison.Ordinal))
            return null;

        var start = OffsetInField(field, prefix.Length);
        var end = OffsetInField(field, prefix.Length + selection.Length);
        return new SelectedText(start, field[start..end]);
    }

    private static int OffsetInField(string field, int normalizedOffset)
    {
        var offset = 0;
        for (var count = 0; count < normalizedOffset; count++, offset++)
            if (field[offset] == '\r' && offset + 1 < field.Length && field[offset + 1] == '\n')
                offset++;
        return offset;
    }
}
