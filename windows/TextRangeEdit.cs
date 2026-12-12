using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Automation.Text;

namespace Safetyper.Windows;

internal static class TextRangeEdit
{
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
        Func<bool> isCurrent)
    {
        if (corrected.Any(char.IsControl) || !TryFind(element, prefix, original, out var editor, out var match) ||
            !isCurrent())
            return false;

        match.Select();
        var selection = editor.GetSelection();
        if (!isCurrent() || selection.Length != 1 || !selection[0].Compare(match))
            return false;
        return TypeUnicode(corrected);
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

            var before = editor.DocumentRange;
            before.MoveEndpointByRange(TextPatternRangeEndpoint.End, found, TextPatternRangeEndpoint.Start);
            var actualPrefix = Normalize(before.GetText(-1));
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
