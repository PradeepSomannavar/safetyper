using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Automation;

namespace Safetyper.Windows;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        using var instance = new Mutex(true, "Local\\Safetyper.Windows", out var firstInstance);
        if (!firstInstance)
            return;

        ApplicationConfiguration.Initialize();
        var groqKey = Environment.GetEnvironmentVariable("SAFETYPER_GROQ_API_KEY");
        using var app = new CorrectionContext(args.Contains("--enable"), groqKey);
        Application.Run(app);
    }
}

internal sealed class CorrectionContext : ApplicationContext
{
    private sealed record Field(AutomationElement Element, ValuePattern? Value, IntPtr Window, string Text);
    private sealed record Suggestion(Field Field, int Offset, string Original, string Corrected)
    {
        public string Replacement => Field.Text.Remove(Offset, Original.Length).Insert(Offset, Corrected);
    }

    private readonly RewriteClient client;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 120 };
    private readonly NotifyIcon tray;
    private readonly ToolStripMenuItem toggle;
    private readonly Hotkey hotkey;
    private readonly SuggestionCard card;
    private readonly SuggestionKeys keys;
    private Field? previous;
    private Suggestion? suggestion;
    private CancellationTokenSource? request;
    private long lastEdit;
    private EditedLine? pending;
    private bool applying;
    private Suggestion? recentlyApplied;
    private Suggestion? fallbackUndo;

    public CorrectionContext(bool enable, string? groqKey)
    {
        client = new RewriteClient(groqKey);
        hotkey = new Hotkey(Apply);
        card = new SuggestionCard(Apply);
        keys = new SuggestionKeys(card, Apply, InvalidateSuggestion, UndoFallback);
        toggle = new ToolStripMenuItem("Enable live correction", null, (_, _) => Toggle());
        var menu = new ContextMenuStrip();
        menu.Items.Add(toggle);
        menu.Items.Add("Exit", null, (_, _) => ExitThread());
        tray = new NotifyIcon
        {
            Icon = System.Drawing.SystemIcons.Information,
            Text = "Safetyper · Paused",
            ContextMenuStrip = menu,
            Visible = true,
        };
        timer.Tick += Tick;
        timer.Start();
        if (enable)
            Toggle();
    }

    private void Toggle()
    {
        if (!hotkey.Registered && !keys.Registered)
        {
            Show("Keyboard shortcuts are unavailable. Click a suggestion to apply it.");
        }

        toggle.Checked = !toggle.Checked;
        toggle.Text = toggle.Checked ? "Pause live correction" : "Enable live correction";
        tray.Text = toggle.Checked ? "Safetyper · Listening" : "Safetyper · Paused";
        previous = null;
        recentlyApplied = null;
        ClearFallbackUndo();
        InvalidateSuggestion();
    }

    private async void Tick(object? sender, EventArgs args)
    {
        if (!toggle.Checked || applying)
            return;

        var field = ReadField();
        if (!SameField(previous, field))
        {
            previous = field;
            recentlyApplied = null;
            ClearFallbackUndo();
            InvalidateSuggestion();
            return;
        }
        if (field is null || previous is null)
            return;

        if (field.Text != previous.Text)
        {
            var edited = EditedLine.Find(previous.Text, field.Text);
            var reverted = recentlyApplied is { } applied && SameSnapshot(applied.Field, field);
            recentlyApplied = null;
            ClearFallbackUndo();
            previous = field;
            InvalidateSuggestion();
            lastEdit = Environment.TickCount64;
            pending = reverted ? null : edited;
            return;
        }
        if (pending is not { } line || Environment.TickCount64 - lastEdit < 280)
            return;

        pending = null;
        using var operation = new CancellationTokenSource();
        request = operation;
        try
        {
            var corrected = await client.Rewrite(line.Text, operation.Token);
            if (operation.IsCancellationRequested || !SameSnapshot(field, ReadField()))
                return;

            tray.Text = "Safetyper · Listening";
            if (corrected is not null)
            {
                var anchor = CaretAnchor.Get(field.Element, field.Window);
                if (!anchor.IsEmpty && SameSnapshot(field, ReadField()))
                {
                    suggestion = new Suggestion(field, line.Offset, line.Text, corrected);
                    card.Render(anchor, corrected);
                    keys.Arm(field.Window);
                }
            }
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
            // The field changed or live correction was paused.
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException
            or InvalidDataException)
        {
            if (!operation.IsCancellationRequested)
            {
                tray.Text = "Safetyper · Rewrite provider unavailable";
                System.Diagnostics.Debug.WriteLine(ex);
            }
        }
        finally
        {
            if (ReferenceEquals(request, operation))
                request = null;
        }
    }

    private async void Apply()
    {
        var candidate = suggestion;
        if (applying || candidate is null || !SameSnapshot(candidate.Field, ReadField()))
            return;

        InvalidateSuggestion();
        ClearFallbackUndo();
        applying = true;
        try
        {
            if (await ApplyCorrection(candidate))
                recentlyApplied = candidate;
        }
        finally
        {
            previous = ReadField();
            applying = false;
        }
    }

    private async Task<bool> ApplyCorrection(Suggestion candidate)
    {
        var field = candidate.Field;
        var expected = candidate.Replacement;
        try
        {
            if (!await TextRangeEdit.WaitForModifiers() || !IsCurrent())
                return false;

            if (TextRangeEdit.Replace(field.Element, field.Text[..candidate.Offset], candidate.Original,
                candidate.Corrected, IsCurrent))
            {
                for (var attempt = 0; attempt < 8; attempt++)
                {
                    await Task.Delay(20);
                    var after = ReadField();
                    if (!SameField(field, after))
                        return false;
                    if (after!.Text == expected)
                        return true;
                }
                Show("Safetyper couldn't confirm the correction in this app.");
                return false;
            }
        }
        catch (Exception ex) when (IsAutomationError(ex))
        {
            System.Diagnostics.Debug.WriteLine(ex);
        }

        if (!IsCurrent())
            return false;
        if (field.Value is not null)
        {
            try
            {
                field.Value.SetValue(expected);
            }
            catch (Exception ex) when (IsAutomationError(ex))
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
            var after = ReadField();
            if (SameField(field, after) && after!.Text == expected)
            {
                MoveCaret(after, candidate.Offset, candidate.Corrected);
                fallbackUndo = new Suggestion(after, candidate.Offset, candidate.Corrected, candidate.Original);
                keys.ArmUndo(field.Window);
                return true;
            }
            if (!SameSnapshot(field, after))
            {
                Show("The app changed the field while applying the correction.");
                return false;
            }
        }

        Show("Safetyper couldn't confirm the correction in this app.");
        return false;

        bool IsCurrent() => toggle.Checked && SameSnapshot(field, ReadField());
    }

    private async void UndoFallback()
    {
        var candidate = fallbackUndo;
        ClearFallbackUndo();
        if (candidate is null || applying)
            return;

        if (!SameSnapshot(candidate.Field, ReadField()))
        {
            if (await TextRangeEdit.WaitForModifiers() && GetForegroundWindow() == candidate.Field.Window)
                TextRangeEdit.ReplayUndo();
            return;
        }
        InvalidateSuggestion();
        recentlyApplied = null;
        try
        {
            candidate.Field.Value!.SetValue(candidate.Replacement);
            var after = ReadField();
            if (SameField(candidate.Field, after) && after!.Text == candidate.Replacement)
            {
                previous = after;
                MoveCaret(after, candidate.Offset, candidate.Corrected);
                return;
            }
        }
        catch (Exception ex) when (IsAutomationError(ex))
        {
            System.Diagnostics.Debug.WriteLine(ex);
        }
        Show("Safetyper couldn't undo the rewrite in this app.");
    }

    private void ClearFallbackUndo()
    {
        fallbackUndo = null;
        keys.DisarmUndo();
    }

    private static void MoveCaret(Field field, int offset, string line)
    {
        try
        {
            TextRangeEdit.MoveCaretToEnd(field.Element, field.Text[..offset], line,
                () => SameSnapshot(field, ReadField()));
        }
        catch (Exception ex) when (IsAutomationError(ex))
        {
            System.Diagnostics.Debug.WriteLine(ex);
        }
    }

    private static Field? ReadField()
    {
        try
        {
            var window = GetForegroundWindow();
            if (window == IntPtr.Zero || GetWindowThreadProcessId(window, out var processId) == 0 ||
                processId == Environment.ProcessId)
                return null;

            var element = AutomationElement.FocusedElement;
            if (element is null || element.Current.ProcessId == Environment.ProcessId ||
                element.Current.IsPassword || !element.Current.IsEnabled ||
                (element.Current.ControlType != ControlType.Edit && element.Current.ControlType != ControlType.Document))
                return null;

            ValuePattern? value = null;
            string? text = null;
            if (element.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern) &&
                pattern is ValuePattern writable && !writable.Current.IsReadOnly)
            {
                value = writable;
                text = writable.Current.Value;
            }
            else if (element.TryGetCurrentPattern(TextPattern.Pattern, out var textPattern) &&
                textPattern is TextPattern editor &&
                editor.DocumentRange.GetAttributeValue(TextPattern.IsReadOnlyAttribute) is false)
            {
                text = editor.DocumentRange.GetText(12_001);
            }

            return text is not null && text.Length <= 12_000 && window == GetForegroundWindow()
                ? new Field(element, value, window, text)
                : null;
        }
        catch (Exception ex) when (IsAutomationError(ex))
        {
            return null;
        }
    }

    internal static bool IsAutomationError(Exception ex) =>
        ex is ElementNotAvailableException or InvalidOperationException or COMException
            or UnauthorizedAccessException or ArgumentException or NotSupportedException;

    private static bool SameField(Field? first, Field? second) =>
        first is not null && second is not null && first.Window == second.Window && first.Element.Equals(second.Element);

    private static bool SameSnapshot(Field first, Field? second) =>
        second is not null && first.Text == second.Text && SameField(first, second);

    private void InvalidateSuggestion()
    {
        suggestion = null;
        keys.Disarm();
        card.Hide();
        pending = null;
        request?.Cancel();
    }

    private void Show(string message) => tray.ShowBalloonTip(6000, "Safetyper", message, ToolTipIcon.Info);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            timer.Dispose();
            keys.Dispose();
            card.Dispose();
            request?.Cancel();
            client.Dispose();
            tray.Visible = false;
            tray.ContextMenuStrip?.Dispose();
            tray.Dispose();
            hotkey.Dispose();
        }
        base.Dispose(disposing);
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
}

internal sealed class Hotkey : NativeWindow, IDisposable
{
    private const int HotkeyId = 1;
    private const int HotkeyMessage = 0x0312;
    private const uint Modifiers = 0x4000 | 0x0001 | 0x0002 | 0x0004;
    private readonly Action apply;

    public Hotkey(Action apply)
    {
        this.apply = apply;
        CreateHandle(new CreateParams { Parent = new IntPtr(-3) });
        Registered = RegisterHotKey(Handle, HotkeyId, Modifiers, (uint)Keys.G);
    }

    public bool Registered { get; }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == HotkeyMessage && message.WParam.ToInt32() == HotkeyId)
            apply();
        base.WndProc(ref message);
    }

    public void Dispose()
    {
        if (Registered)
            UnregisterHotKey(Handle, HotkeyId);
        DestroyHandle();
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr window, int id);
}
