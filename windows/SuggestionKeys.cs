using System.Runtime.InteropServices;

namespace Safetyper.Windows;

internal sealed class SuggestionKeys : IDisposable
{
    private const int KeyDown = 0x0100;
    private const int KeyUp = 0x0101;
    private readonly HookProc callback;
    private readonly IntPtr hook;
    private readonly Control dispatcher;
    private readonly Action accept;
    private readonly Action dismiss;
    private readonly Action undo;
    private IntPtr window;
    private IntPtr undoWindow;
    private int swallowedKey;

    public SuggestionKeys(Control dispatcher, Action accept, Action dismiss, Action undo)
    {
        this.dispatcher = dispatcher;
        this.accept = accept;
        this.dismiss = dismiss;
        this.undo = undo;
        callback = OnKey;
        hook = SetWindowsHookEx(13, callback, GetModuleHandle(null), 0); // WH_KEYBOARD_LL
    }

    public bool Registered => hook != IntPtr.Zero;
    public void Arm(IntPtr editorWindow) => window = editorWindow;
    public void Disarm() => window = IntPtr.Zero;
    public void ArmUndo(IntPtr editorWindow) => undoWindow = editorWindow;
    public void DisarmUndo() => undoWindow = IntPtr.Zero;

    private IntPtr OnKey(int code, IntPtr message, IntPtr data)
    {
        if (code < 0 || (window == IntPtr.Zero && undoWindow == IntPtr.Zero && swallowedKey == 0))
            return CallNextHookEx(hook, code, message, data);

        var kind = message.ToInt32();
        var key = Marshal.ReadInt32(data);
        if (swallowedKey != 0 && key == swallowedKey && (kind is KeyDown or KeyUp))
        {
            if (kind == KeyUp)
                swallowedKey = 0;
            return new IntPtr(1);
        }
        if (kind != KeyDown)
            return CallNextHookEx(hook, code, message, data);

        var foreground = GetForegroundWindow();
        if (undoWindow != IntPtr.Zero && foreground == undoWindow && key == (int)Keys.Z &&
            GetAsyncKeyState((int)Keys.ControlKey) < 0 && !HasOtherModifiers())
        {
            swallowedKey = key;
            DisarmUndo();
            dispatcher.BeginInvoke(undo);
            return new IntPtr(1);
        }
        if (window != IntPtr.Zero && foreground == window &&
            (key is (int)Keys.Tab or (int)Keys.Escape) && GetAsyncKeyState((int)Keys.ControlKey) >= 0 &&
            !HasOtherModifiers())
        {
            swallowedKey = key;
            Disarm();
            dispatcher.BeginInvoke(key == (int)Keys.Tab ? accept : dismiss);
            return new IntPtr(1);
        }
        return CallNextHookEx(hook, code, message, data);
    }

    private static bool HasOtherModifiers() => GetAsyncKeyState((int)Keys.ShiftKey) < 0 ||
        GetAsyncKeyState((int)Keys.Menu) < 0 ||
        GetAsyncKeyState((int)Keys.LWin) < 0 || GetAsyncKeyState((int)Keys.RWin) < 0;

    public void Dispose()
    {
        if (hook != IntPtr.Zero)
            UnhookWindowsHookEx(hook);
    }

    private delegate IntPtr HookProc(int code, IntPtr message, IntPtr data);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWindowsHookEx(int id, HookProc callback, IntPtr module, uint threadId);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? module);
}
