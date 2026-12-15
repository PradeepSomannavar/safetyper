using System.Runtime.InteropServices;

namespace Safetyper.Windows;

internal sealed class SuggestionKeys : IDisposable
{
    private const int KeyDown = 0x0100;
    private const int KeyUp = 0x0101;
    private const int SysKeyDown = 0x0104;
    private const int SysKeyUp = 0x0105;
    private readonly HookProc callback;
    private readonly IntPtr hook;
    private readonly Control dispatcher;
    private readonly Action accept;
    private readonly Action dismiss;
    private readonly Action undo;
    private readonly Action observeUndo;
    private readonly Action? pttDown;
    private readonly Action? pttUp;
    private readonly Action? pttCancel;
    private int pttVk = 0xA5; // VK_RMENU (Right Alt)
    private bool pttHeld;
    private bool pttLocked;
    private long lastPttDownAt;
    private long lastPttTapReleaseAt;
    private IntPtr window;
    private IntPtr undoWindow;
    private IntPtr editorWindow;
    private int swallowedKey;

    public SuggestionKeys(Control dispatcher, Action accept, Action dismiss, Action undo, Action observeUndo,
        Action? pttDown = null, Action? pttUp = null, Action? pttCancel = null)
    {
        this.dispatcher = dispatcher;
        this.accept = accept;
        this.dismiss = dismiss;
        this.undo = undo;
        this.observeUndo = observeUndo;
        this.pttDown = pttDown;
        this.pttUp = pttUp;
        this.pttCancel = pttCancel;
        callback = OnKey;
        hook = SetWindowsHookEx(13, callback, GetModuleHandle(null), 0); // WH_KEYBOARD_LL
    }

    public void ResetPushToTalk()
    {
        pttHeld = false;
        pttLocked = false;
    }

    public void SetPushToTalkKey(string keyName) => pttVk = keyName switch
    {
        "RightCtrl" => 0xA3, // VK_RCONTROL
        "F10" => 0x79,       // VK_F10
        "Disabled" => 0,
        _ => 0xA5,           // VK_RMENU (Right Alt)
    };

    public bool Registered => hook != IntPtr.Zero;
    private bool canAcceptWithTab;

    public void Arm(IntPtr editorWindow, bool acceptWithTab = true)
    {
        // A command menu can arm Escape before the first rewrite card is shown.
        _ = dispatcher.Handle;
        window = editorWindow;
        canAcceptWithTab = acceptWithTab;
    }
    public void Disarm() => window = IntPtr.Zero;
    public void ArmUndo(IntPtr editorWindow) => undoWindow = editorWindow;
    public void DisarmUndo() => undoWindow = IntPtr.Zero;
    public void TrackEditor(IntPtr editor) => editorWindow = editor;

    private IntPtr OnKey(int code, IntPtr message, IntPtr data)
    {
        if (code < 0)
            return CallNextHookEx(hook, code, message, data);

        var kind = message.ToInt32();
        var key = Marshal.ReadInt32(data);

        // Push-to-Talk hold key (press & hold to speak, release to stop; double-tap to lock hands-free; Esc cancels)
        if ((pttHeld || pttLocked) && key == (int)Keys.Escape && (kind is KeyDown or SysKeyDown) && pttCancel is not null)
        {
            pttHeld = false;
            pttLocked = false;
            if (dispatcher.IsHandleCreated)
                dispatcher.BeginInvoke(pttCancel);
            return new IntPtr(1);
        }

        if (pttVk != 0 && key == pttVk && pttDown is not null && pttUp is not null)
        {
            var now = Environment.TickCount64;
            if (kind is KeyDown or SysKeyDown)
            {
                if (pttLocked && !pttHeld)
                {
                    // Single tap while hands-free locked -> stop & transcribe
                    pttLocked = false;
                    if (dispatcher.IsHandleCreated)
                        dispatcher.BeginInvoke(pttUp);
                    return new IntPtr(1);
                }
                if (!pttHeld && dispatcher.IsHandleCreated)
                {
                    pttHeld = true;
                    // Double-tap within 340ms locks hands-free mode
                    if (now - lastPttTapReleaseAt <= 340)
                        pttLocked = true;
                    lastPttDownAt = now;
                    dispatcher.BeginInvoke(pttDown);
                }
                return new IntPtr(1);
            }
            if (kind is KeyUp or SysKeyUp)
            {
                if (pttHeld && dispatcher.IsHandleCreated)
                {
                    pttHeld = false;
                    if (pttLocked)
                        return new IntPtr(1); // stay listening hands-free until next tap or Esc

                    var heldMs = now - lastPttDownAt;
                    if (heldMs < 240)
                        lastPttTapReleaseAt = now; // quick tap candidate for double-tap lock
                    dispatcher.BeginInvoke(pttUp);
                }
                return new IntPtr(1);
            }
        }

        if (window == IntPtr.Zero && undoWindow == IntPtr.Zero &&
            editorWindow == IntPtr.Zero && swallowedKey == 0)
            return CallNextHookEx(hook, code, message, data);

        if (swallowedKey != 0 && key == swallowedKey && (kind is KeyDown or KeyUp))
        {
            if (kind == KeyUp)
                swallowedKey = 0;
            return new IntPtr(1);
        }
        if (kind != KeyDown)
            return CallNextHookEx(hook, code, message, data);

        var foreground = GetForegroundWindow();
        if (key == (int)Keys.Z && foreground != IntPtr.Zero &&
            (foreground == undoWindow || foreground == editorWindow) &&
            GetAsyncKeyState((int)Keys.ControlKey) < 0 && !HasOtherModifiers() && dispatcher.IsHandleCreated)
        {
            if (foreground == undoWindow)
            {
                swallowedKey = key;
                DisarmUndo();
                dispatcher.BeginInvoke(undo);
                return new IntPtr(1);
            }
            dispatcher.BeginInvoke(observeUndo);
        }
        if (window != IntPtr.Zero && foreground == window &&
            (key == (int)Keys.Escape || (canAcceptWithTab && key == (int)Keys.Tab)) &&
            GetAsyncKeyState((int)Keys.ControlKey) >= 0 &&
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
