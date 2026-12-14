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
        var geminiKey = Environment.GetEnvironmentVariable("SAFETYPER_GEMINI_API_KEY");
        using var app = new CorrectionContext(args.Contains("--enable"), groqKey, geminiKey);
        Application.Run(app);
    }
}

internal sealed class CorrectionContext : ApplicationContext
{
    private sealed record Field(AutomationElement Element, ValuePattern? Value, WritingTarget Target, string Text)
    {
        public IntPtr Window => Target.Window;
    }

    private sealed record Suggestion(Field Field, int Offset, string Original, string Corrected, bool IsSelection = false)
    {
        public string Replacement => Field.Text.Remove(Offset, Original.Length).Insert(Offset, Corrected);
    }

    private readonly RewriteClient client;
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 120 };
    private readonly NotifyIcon tray;
    private readonly ToolStripMenuItem toggle;
    private readonly Hotkey hotkey;
    private readonly Hotkey selectionHotkey;
    private readonly SuggestionCard card;
    private readonly SuggestionKeys keys;
    private readonly WritingModes modes;
    private readonly WritingTargetReader targetReader = new();
    private WritingTarget? lastTarget;
    private Field? previous;
    private Suggestion? suggestion;
    private CancellationTokenSource? request;
    private long lastEdit;
    private EditedLine? pending;
    private bool applying;
    private long suppressUndoUntil;
    private Suggestion? recentlyApplied;
    private Suggestion? fallbackUndo;

    public CorrectionContext(bool enable, string? groqKey, string? geminiKey)
    {
        client = new RewriteClient(groqKey, geminiKey);
        hotkey = new Hotkey(Keys.G, Apply);
        selectionHotkey = new Hotkey(Keys.F8, RewriteSelection, withAlt: false);
        var settingsPath = Environment.GetEnvironmentVariable("SAFETYPER_WRITING_MODES_PATH") ??
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Safetyper", "writing-modes.json");
        modes = new WritingModes(settingsPath);
        card = new SuggestionCard(Apply);
        keys = new SuggestionKeys(card, Apply, InvalidateSuggestion, UndoFallback, ObserveUndo);
        toggle = new ToolStripMenuItem("Enable Safetyper", null, (_, _) => Toggle());
        var menu = new ContextMenuStrip();
        var writingMode = new ToolStripMenuItem("Writing modes");
        menu.Opening += (_, _) => RefreshModeMenu(writingMode);
        menu.Items.Add(toggle);
        menu.Items.Add(new ToolStripMenuItem("Rewrite selected text") { Enabled = false,
            ShortcutKeyDisplayString = selectionHotkey.Registered ? "Ctrl+Shift+F8" : "Shortcut unavailable" });
        menu.Items.Add(writingMode);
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
        toggle.Text = toggle.Checked ? "Pause Safetyper" : "Enable Safetyper";
        tray.Text = toggle.Checked ? "Safetyper · Listening" : "Safetyper · Paused";
        previous = null;
        recentlyApplied = null;
        ClearFallbackUndo();
        keys.TrackEditor(IntPtr.Zero);
        InvalidateSuggestion();
    }

    private void RefreshModeMenu(ToolStripMenuItem menu)
    {
        while (menu.DropDownItems.Count != 0)
        {
            var item = menu.DropDownItems[0];
            menu.DropDownItems.RemoveAt(0);
            item.Dispose();
        }
        if (modes.Unavailable)
        {
            menu.DropDownItems.Add(new ToolStripMenuItem("Settings unavailable · writing paused") { Enabled = false });
            return;
        }
        if (lastTarget is not { } target)
        {
            menu.DropDownItems.Add(new ToolStripMenuItem("Focus an app to set its mode") { Enabled = false });
            return;
        }

        menu.DropDownItems.Add(ModeChoices("App · " + target.App, false, target.App));
        if (target.Site is { } site)
            menu.DropDownItems.Add(ModeChoices("Site · " + site, true, site));
        else if (target.IsBrowser)
            menu.DropDownItems.Add(new ToolStripMenuItem("Site address unavailable") { Enabled = false });
    }

    private ToolStripMenuItem ModeChoices(string label, bool site, string key)
    {
        var menu = new ToolStripMenuItem(label);
        var current = modes.GetRule(site, key);
        foreach (var (name, mode) in new[]
        {
            ("Live", WritingMode.Live), ("Shortcut only", WritingMode.ShortcutOnly), ("Off", WritingMode.Off),
        })
        {
            menu.DropDownItems.Add(new ToolStripMenuItem(name, null, (_, _) =>
            {
                try
                {
                    modes.SetRule(site, key, mode);
                    previous = null;
                    recentlyApplied = null;
                    ClearFallbackUndo();
                    InvalidateSuggestion();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    System.Diagnostics.Debug.WriteLine(ex);
                    Show("Safetyper couldn't save the writing mode.");
                }
            }) { Checked = current == mode });
        }
        return menu;
    }

    private async void Tick(object? sender, EventArgs args)
    {
        if (tray.ContextMenuStrip?.Visible == true)
            return;
        var target = ReadTarget();
        if (target is not null && target.Value.App is not "explorer" and not "shellexperiencehost")
            lastTarget = target;
        if (!toggle.Checked || applying)
            return;

        var field = ReadField(target);
        keys.TrackEditor(field?.Window ?? IntPtr.Zero);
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

        if (suggestion is { IsSelection: true } selection && !MatchesSelection(selection, field))
            InvalidateSuggestion();

        if (field.Text != previous.Text)
        {
            var edited = EditedLine.Find(previous.Text, field.Text);
            var reverted = recentlyApplied is { } applied && SameSnapshot(applied.Field, field);
            recentlyApplied = null;
            ClearFallbackUndo();
            previous = field;
            InvalidateSuggestion();
            lastEdit = Environment.TickCount64;
            pending = reverted || lastEdit < suppressUndoUntil || modes.Effective(field.Target) != WritingMode.Live
                ? null : edited;
            return;
        }
        if (pending is not { } line || Environment.TickCount64 - lastEdit < 280)
            return;

        await RequestRewrite(field, line.Offset, line.Text, isSelection: false);
    }

    private async void RewriteSelection()
    {
        if (!toggle.Checked || applying || ReadField() is not { } field)
            return;
        if (field.Value is null)
        {
            Show("This editor doesn't expose a writable value for selection rewrites.");
            return;
        }
        if (SelectedText.Read(field.Element, field.Text) is not { } selected)
        {
            Show("Select up to 1,200 characters in a supported editor, then press Ctrl+Shift+F8.");
            return;
        }

        previous = field;
        await RequestRewrite(field, selected.Offset, selected.Text, isSelection: true);
    }

    private async Task RequestRewrite(Field field, int offset, string original, bool isSelection)
    {
        var mode = modes.Effective(field.Target);
        if (mode == WritingMode.Off || (!isSelection && mode != WritingMode.Live))
            return;
        InvalidateSuggestion();
        using var operation = new CancellationTokenSource();
        request = operation;
        try
        {
            var corrected = await client.Rewrite(original, operation.Token, isSelection);
            if (operation.IsCancellationRequested)
                return;
            if (corrected is null)
            {
                if (isSelection && SameSnapshot(field, ReadField()))
                    Show("No rewrite suggested for this selection.");
                return;
            }

            tray.Text = "Safetyper · Listening";
            var proposed = new Suggestion(field, offset, original, corrected, isSelection);
            if (!IsCurrentSuggestion(proposed, ReadField()))
                return;
            var anchor = CaretAnchor.Get(field.Element, field.Window);
            if (!anchor.IsEmpty && IsCurrentSuggestion(proposed, ReadField()))
            {
                suggestion = proposed;
                card.Render(anchor, corrected);
                keys.Arm(field.Window);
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
                if (isSelection)
                    Show("The rewrite provider couldn't complete this request.");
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
        if (applying || candidate is null || !IsCurrentSuggestion(candidate, ReadField()))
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
            if (!await TextRangeEdit.WaitForModifiers() || !IsCurrentSuggestion(candidate, ReadField()))
                return false;

            if (!candidate.IsSelection && TextRangeEdit.Replace(field.Element, field.Text[..candidate.Offset], candidate.Original,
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
        ObserveUndo();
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

    private void ObserveUndo()
    {
        // Browser editors can publish the restored value in several accessibility updates.
        suppressUndoUntil = Environment.TickCount64 + timer.Interval * 3;
        InvalidateSuggestion();
    }

    private void ClearFallbackUndo()
    {
        fallbackUndo = null;
        keys.DisarmUndo();
    }

    private void MoveCaret(Field field, int offset, string line)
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

    private WritingTarget? ReadTarget()
    {
        var window = GetForegroundWindow();
        return window != IntPtr.Zero && GetWindowThreadProcessId(window, out var processId) != 0 &&
            processId != Environment.ProcessId ? targetReader.Read(window, processId) : null;
    }

    private Field? ReadField() => ReadField(ReadTarget());

    private Field? ReadField(WritingTarget? target)
    {
        try
        {
            if (target is not { } scope || modes.Effective(scope) == WritingMode.Off)
                return null;

            var element = AutomationElement.FocusedElement;
            if (element is null || element.Current.ProcessId == Environment.ProcessId ||
                element.Current.IsPassword || !element.Current.IsEnabled ||
                (scope.IsBrowser && element.Current.AutomationId is "view_1012" or "addressEditBox") ||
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

            return text is not null && text.Length <= 12_000 && scope.Window == GetForegroundWindow()
                ? new Field(element, value, scope, text)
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
        first is not null && second is not null && first.Target == second.Target && first.Element.Equals(second.Element);

    private static bool SameSnapshot(Field first, Field? second) =>
        second is not null && first.Text == second.Text && SameField(first, second);

    private bool IsCurrentSuggestion(Suggestion candidate, Field? field) =>
        toggle.Checked && field is not null && SameSnapshot(candidate.Field, field) &&
        (candidate.IsSelection ? MatchesSelection(candidate, field) : modes.Effective(field.Target) == WritingMode.Live);

    private static bool MatchesSelection(Suggestion candidate, Field field) =>
        SelectedText.Read(field.Element, field.Text) == new SelectedText(candidate.Offset, candidate.Original);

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
            selectionHotkey.Dispose();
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
    private const uint Modifiers = 0x4000 | 0x0002 | 0x0004; // MOD_NOREPEAT | MOD_CONTROL | MOD_SHIFT
    private readonly Action apply;

    public Hotkey(Keys key, Action apply, bool withAlt = true)
    {
        this.apply = apply;
        CreateHandle(new CreateParams { Parent = new IntPtr(-3) });
        Registered = RegisterHotKey(Handle, HotkeyId, Modifiers | (withAlt ? 0x0001u : 0), (uint)key);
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
