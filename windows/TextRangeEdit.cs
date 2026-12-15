using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace Safetyper.Windows;

internal static class TextRangeEdit
{
    public static bool IsPlainEmail(AutomationElement field)
    {
        if (!field.TryGetCurrentPattern(TextPattern.Pattern, out var pattern) || pattern is not TextPattern editor)
            return false;
        var range = editor.DocumentRange;
        var weight = range.GetAttributeValue(TextPattern.FontWeightAttribute);
        var underline = range.GetAttributeValue(TextPattern.UnderlineStyleAttribute);
        return !HasFormattingBoundary(field, range) &&
            !range.GetChildren().Any(element => element.Current.ControlType == ControlType.Image ||
                element.Current.ControlType == ControlType.Table || element.Current.ControlType == ControlType.Hyperlink) &&
            (weight is not int points || points < 600) &&
            range.GetAttributeValue(TextPattern.IsItalicAttribute) is not true &&
            (underline is not TextDecorationLineStyle style || style == TextDecorationLineStyle.None);
    }

    public static async Task<bool> WaitForModifiers()
    {
        for (var attempt = 0; attempt < 40; attempt++)
        {
            if (GetAsyncKeyState(0x10) >= 0 && GetAsyncKeyState(0x11) >= 0 && GetAsyncKeyState(0x12) >= 0)
                return true;
            await Task.Delay(15);
        }
        return false;
    }

    public static bool Replace(AutomationElement element, string prefix, string original, string corrected,
        Func<bool> isCurrent, bool preserveFormatting = false)
    {
        if (original.Length == 0 || corrected.Any(char.IsControl) ||
            !TryFind(element, prefix, original, out var editor, out var match) ||
            (preserveFormatting && HasFormattingBoundary(element, match)) || !isCurrent())
            return false;

        var prior = editor.GetSelection();
        match.Select();
        var selection = editor.GetSelection();
        if (!isCurrent())
            return false;
        if (selection.Length != 1 ||
            !(selection[0].Compare(match) || IsExactSelection(editor, selection[0], prefix, original)))
        {
            if (prior.Length == 1)
                prior[0].Select();
            return false;
        }

        var sent = corrected.Length != 0 ? TypeUnicode(corrected) : DeleteSelection();
        if (!sent && prior.Length == 1 && isCurrent())
            prior[0].Select();
        return sent;
    }

    public static bool ReplaceAllViaClipboard(string replacement) =>
        PasteViaClipboard(replacement, selectAllFirst: true);

    public static bool InsertAtCaretViaClipboard(string text) =>
        PasteViaClipboard(text, selectAllFirst: false);

    private static bool PasteViaClipboard(string replacement, bool selectAllFirst)
    {
        string? previousClipboard = null;
        var hadText = false;
        try
        {
            if (System.Windows.Forms.Clipboard.ContainsText())
            {
                previousClipboard = System.Windows.Forms.Clipboard.GetText();
                hadText = true;
            }
            System.Windows.Forms.Clipboard.SetText(replacement);
        }
        catch
        {
            return false;
        }

        const ushort control = 0x11;
        const ushort a = 0x41;
        const ushort v = 0x56;
        var ok = true;
        if (selectAllFirst)
        {
            Input[] selectAll = [Input.VirtualKey(control, 0), Input.VirtualKey(a, 0),
                Input.VirtualKey(a, 2), Input.VirtualKey(control, 2)];
            ok = SendInput((uint)selectAll.Length, selectAll, Marshal.SizeOf<Input>()) != 0;
            if (ok)
                System.Threading.Thread.Sleep(25);
        }
        if (ok)
        {
            Input[] paste = [Input.VirtualKey(control, 0), Input.VirtualKey(v, 0),
                Input.VirtualKey(v, 2), Input.VirtualKey(control, 2)];
            ok = SendInput((uint)paste.Length, paste, Marshal.SizeOf<Input>()) != 0;
        }

        if (hadText && previousClipboard is not null)
        {
            var restore = previousClipboard;
            _ = Task.Run(async () =>
            {
                await Task.Delay(250);
                try
                {
                    var thread = new System.Threading.Thread(() =>
                    {
                        try { System.Windows.Forms.Clipboard.SetText(restore); } catch { }
                    });
                    thread.SetApartmentState(System.Threading.ApartmentState.STA);
                    thread.Start();
                    thread.Join(500);
                }
                catch { }
            });
        }
        return ok;
    }

    private static bool IsExactSelection(TextPattern editor, TextPatternRange range, string prefix, string original) =>
        Normalize(range.GetText(-1)) == Normalize(original) &&
        PrefixAt(editor, range) == Normalize(prefix);

    private static bool HasFormattingBoundary(AutomationElement field, TextPatternRange range)
    {
        var enclosing = range.GetEnclosingElement();
        while (enclosing is not null && !enclosing.Equals(field))
        {
            if (enclosing.Current.ControlType == ControlType.Hyperlink)
                return true;
            enclosing = TreeWalker.ControlViewWalker.GetParent(enclosing);
        }
        return range.GetChildren().Any(element => element.Current.ControlType == ControlType.Hyperlink) ||
            new[] { TextPattern.FontNameAttribute, TextPattern.FontSizeAttribute, TextPattern.FontWeightAttribute,
                TextPattern.IsItalicAttribute, TextPattern.UnderlineStyleAttribute }.Any(attribute =>
                    range.GetAttributeValue(attribute) == TextPattern.MixedAttributeValue);
    }

    public static void MoveCaretToEnd(AutomationElement element, string prefix, string corrected, Func<bool> isCurrent)
    {
        if (!TryFind(element, prefix, corrected, out _, out var match) || !isCurrent())
            return;

        match.MoveEndpointByRange(TextPatternRangeEndpoint.Start, match, TextPatternRangeEndpoint.End);
        match.Select();
    }

    private static bool TryFind(AutomationElement element, string prefix, string text,
        out TextPattern editor, out TextPatternRange match)
    {
        editor = null!;
        match = null!;
        if (!element.TryGetCurrentPattern(TextPattern.Pattern, out var pattern) ||
            pattern is not TextPattern available || available.SupportedTextSelection == SupportedTextSelection.None)
            return false;

        editor = available;
        var search = editor.DocumentRange;
        var expectedPrefix = Normalize(prefix);
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var found = search.FindText(text, backward: true, ignoreCase: false);
            if (found is null)
                return false;

            var actualPrefix = PrefixAt(editor, found);
            if (actualPrefix == expectedPrefix)
            {
                match = found;
                return true;
            }
            if (actualPrefix.Length <= expectedPrefix.Length)
                return false;
            search.MoveEndpointByRange(TextPatternRangeEndpoint.End, found, TextPatternRangeEndpoint.Start);
        }
        return false;
    }

    private static string Normalize(string value) => value.ReplaceLineEndings("\n");

    private static string PrefixAt(TextPattern editor, TextPatternRange range)
    {
        var before = editor.DocumentRange;
        before.MoveEndpointByRange(TextPatternRangeEndpoint.End, range, TextPatternRangeEndpoint.Start);
        return Normalize(before.GetText(-1));
    }

    private static bool TypeUnicode(string text)
    {
        var inputs = new Input[text.Length * 2];
        for (var index = 0; index < text.Length; index++)
        {
            inputs[index * 2] = Input.Key(text[index], 0x0004);
            inputs[index * 2 + 1] = Input.Key(text[index], 0x0004 | 0x0002);
        }
        // A partial insertion still needs verification and must not be retried.
        return SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>()) != 0;
    }

    public static void ReplayUndo()
    {
        const ushort control = 0x11;
        const ushort z = 0x5a;
        Input[] keys = [Input.VirtualKey(control, 0), Input.VirtualKey(z, 0),
            Input.VirtualKey(z, 2), Input.VirtualKey(control, 2)];
        SendInput((uint)keys.Length, keys, Marshal.SizeOf<Input>());
    }

    private static bool DeleteSelection()
    {
        const ushort delete = 0x2e;
        Input[] keys = [Input.VirtualKey(delete, 0), Input.VirtualKey(delete, 2)];
        return SendInput((uint)keys.Length, keys, Marshal.SizeOf<Input>()) != 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public InputPayload Payload;

        public static Input Key(char character, uint flags) => new()
        {
            Type = 1,
            Payload = new InputPayload { Keyboard = new KeyboardInput { Scan = character, Flags = flags } },
        };

        public static Input VirtualKey(ushort key, uint flags) => new()
        {
            Type = 1,
            Payload = new InputPayload { Keyboard = new KeyboardInput { VirtualKey = key, Flags = flags } },
        };
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputPayload
    {
        [FieldOffset(0)] public KeyboardInput Keyboard;
        // The native INPUT union is sized and aligned by its largest member.
        [FieldOffset(0)] public MouseInput Mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort VirtualKey;
        public ushort Scan;
        public uint Flags;
        public uint Time;
        public UIntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int X;
        public int Y;
        public uint Data;
        public uint Flags;
        public uint Time;
        public UIntPtr ExtraInfo;
    }

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    [DllImport("user32.dll")]
    private static extern uint SendInput(uint count, [In] Input[] inputs, int size);
}
