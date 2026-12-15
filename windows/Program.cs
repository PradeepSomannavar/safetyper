using System.IO;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Windows.Automation;

namespace Safetyper.Windows;

internal static class Program
{
    private const string InstanceMutexName = "Local\\Safetyper.Windows";
    private const string ActivateEventName = "Local\\Safetyper.Windows.Activate";

    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Contains("--version"))
        {
            Console.WriteLine(typeof(Program).Assembly.GetName().Version?.ToString(3));
            return;
        }

        using var instance = new Mutex(true, InstanceMutexName, out var firstInstance);
        using var activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
        if (!firstInstance)
        {
            activateEvent.Set();
            return;
        }

        ApplicationConfiguration.Initialize();
        var startEnabled = !args.Contains("--paused");
        using var engine = new CorrectionContext(startEnabled);

        var wpfApp = new System.Windows.Application
        {
            ShutdownMode = System.Windows.ShutdownMode.OnMainWindowClose,
        };
        var mainWindow = new MainWindow(engine);

        using var shutdownSignal = new ManualResetEventSlim(false);
        var activationThread = new Thread(() =>
        {
            var handles = new WaitHandle[] { activateEvent, shutdownSignal.WaitHandle };
            while (WaitHandle.WaitAny(handles) == 0)
            {
                try
                {
                    mainWindow.Dispatcher.BeginInvoke(() => mainWindow.BringToFront());
                }
                catch
                {
                    break;
                }
            }
        })
        {
            IsBackground = true,
            Name = "Safetyper.SingleInstance",
        };
        activationThread.Start();

        try
        {
            wpfApp.Run(mainWindow);
        }
        finally
        {
            shutdownSignal.Set();
        }
    }
}

internal sealed class CorrectionContext : IDisposable
{
    private sealed record Field(AutomationElement Element, ValuePattern? Value, WritingTarget Target, string Text)
    {
        public IntPtr Window => Target.Window;
    }

    private sealed record Suggestion(Field Field, int Offset, string Original, string Corrected,
        bool IsSelection = false, bool IsCommand = false)
    {
        public string Replacement => Field.Text.Remove(Offset, Original.Length).Insert(Offset, Corrected);
    }
    private sealed record EmailOffer(Field Field, EmailAction Action, string EditedLine);
    private sealed record CommandTarget(Field Field, SelectedText? Selection)
    {
        public string Text => Selection?.Text ?? Field.Text;
        public int Offset => Selection?.Offset ?? 0;
    }

    private readonly RewriteClient client;
    private readonly SttClient sttClient;
    private readonly VoiceSidecarManager voiceSidecar = new();
    private readonly VoiceRecorder recorder = new();
    private readonly VoiceStatusPill voicePill = new();
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 120 };
    private readonly Hotkey hotkey;
    private readonly Hotkey selectionHotkey;
    private readonly Hotkey commandHotkey;
    private readonly Hotkey quickDraftHotkey;
    private readonly CommandPalette palette;
    private readonly QuickDraftBar quickDraftBar;
    private readonly SuggestionCard card;
    private readonly SuggestionKeys keys;
    private readonly WritingModes modes;
    private readonly ProviderSettings providerSettings;
    private readonly VoiceProfileStore voiceProfile;
    private readonly RewriteHistory history;
    private readonly WritingTargetReader targetReader = new();
    private WritingTarget? lastTarget;
    private Field? previous;
    private Field? quickDraftField;
    private WritingTarget? dictationTarget;
    private bool dictating;
    private long dictationStartedAt;
    private Suggestion? suggestion;
    private EmailOffer? emailOffer;
    private CommandTarget? commandTarget;
    private Suggestion? dismissed;
    private CancellationTokenSource? request;
    private long lastEdit;
    private EditedLine? pending;
    private bool applying;
    private bool enabled;
    private string providerStatus = "Ready";
    private long suppressUndoUntil;
    private Suggestion? recentlyApplied;
    private Suggestion? fallbackUndo;

    public event Action? StateChanged;
    public event Action<string>? NoticePosted;

    public bool IsEnabled => enabled;
    public string StatusText => enabled ? "Listening" : "Paused";
    public string ProviderStatus => providerStatus;
    public WritingTarget? LastTarget => lastTarget;
    public WritingModes Modes => modes;
    public ProviderSettings ProviderSettings => providerSettings;
    public VoiceProfileStore VoiceProfile => voiceProfile;
    public RewriteHistory History => history;
    public RewriteClient Client => client;
    public bool SelectionHotkeyRegistered => selectionHotkey.Registered;
    public bool CommandHotkeyRegistered => commandHotkey.Registered;
    public bool QuickDraftHotkeyRegistered => quickDraftHotkey.Registered;
    public bool ApplyHotkeyRegistered => hotkey.Registered;
    public RewriteProvider ActiveProvider => lastTarget is { } target ? ProviderFor(target) : client.ResolveProvider(modes.Provider);

    public CorrectionContext(bool startEnabled)
    {
        var appDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Safetyper");
        var settingsPath = Environment.GetEnvironmentVariable("SAFETYPER_WRITING_MODES_PATH") ??
            Path.Combine(appDir, "writing-modes.json");
        var providerPath = Path.Combine(appDir, "provider-settings.json");
        var voicePath = Path.Combine(appDir, "voice-profile.json");
        var historyPath = Path.Combine(appDir, "history.json");

        modes = new WritingModes(settingsPath);
        providerSettings = new ProviderSettings(providerPath);
        voiceProfile = new VoiceProfileStore(voicePath);
        history = new RewriteHistory(historyPath);
        client = new RewriteClient(
            providerSettings.EffectiveGroqKey,
            providerSettings.EffectiveGeminiKey,
            localUrl: providerSettings.LocalUrl,
            localModel: providerSettings.LocalModel);
        sttClient = new SttClient(providerSettings.SttUrl, providerSettings.SttModel);

        hotkey = new Hotkey(Keys.G, Apply);
        selectionHotkey = new Hotkey(Keys.F8, RewriteSelection, withAlt: false);
        commandHotkey = new Hotkey(Keys.F9, OpenCommandMenu, withAlt: false);
        quickDraftHotkey = new Hotkey(Keys.Space, OpenQuickDraftBar, withAlt: false);
        card = new SuggestionCard(ClickSuggestion);
        _ = card.Handle;
        palette = new CommandPalette(ChooseCommand);
        quickDraftBar = new QuickDraftBar(SubmitQuickDraft, () => quickDraftField = null);
        keys = new SuggestionKeys(card, Apply, DismissSuggestion, UndoFallback, ObserveUndo,
            StartDictation, StopAndProcessDictation, CancelDictation);
        keys.SetPushToTalkKey(providerSettings.PushToTalkKey);
        voicePill.PillClicked += () =>
        {
            if (dictating)
                StopAndProcessDictation();
        };
        recorder.LevelChanged += level =>
        {
            if (card.IsHandleCreated)
                card.BeginInvoke(() => voicePill.UpdateLevel(level));
        };

        timer.Tick += Tick;
        timer.Start();
        _ = voiceSidecar.EnsureStartedAsync(providerSettings.SttModel);
        if (startEnabled)
            SetEnabled(true);
    }

    public void Toggle() => SetEnabled(!enabled);

    public void SetEnabled(bool value)
    {
        if (enabled == value)
            return;

        if (value && !hotkey.Registered && !keys.Registered)
            Show("Keyboard shortcuts are unavailable. Click a suggestion to apply it.");

        enabled = value;
        previous = null;
        recentlyApplied = null;
        ClearFallbackUndo();
        keys.TrackEditor(IntPtr.Zero);
        InvalidateSuggestion();
        StateChanged?.Invoke();
    }

    public void ApplyProviderSettings()
    {
        client.Configure(
            providerSettings.EffectiveGroqKey,
            providerSettings.EffectiveGeminiKey,
            providerSettings.LocalUrl,
            providerSettings.LocalModel);
        providerStatus = "Ready";
        StateChanged?.Invoke();
    }

    public Task<string?> RunScratchpadRewriteAsync(string text, CancellationToken token) =>
        client.Rewrite(text, token, selection: true, dictionary: modes.Dictionary, provider: modes.Provider,
            tone: TonePreference.Balanced, voice: voiceProfile.Current);

    public Task<string?> RunScratchpadCommandAsync(WritingCommand command, string text, CancellationToken token) =>
        client.RunCommand(command, text, modes.Provider, modes.Dictionary, token,
            tone: TonePreference.Balanced, voice: voiceProfile.Current);

    public Task<string?> RunScratchpadDictationCleanupAsync(string rawTranscript, CancellationToken token) =>
        client.CleanDictationAsync(rawTranscript, TonePreference.Balanced, voiceProfile.Current,
            modes.Provider, modes.Dictionary, token);

    public void ApplySttSettings()
    {
        sttClient.Configure(providerSettings.SttUrl, providerSettings.SttModel);
        keys.SetPushToTalkKey(providerSettings.PushToTalkKey);
        StateChanged?.Invoke();
    }

    public Task<IReadOnlyList<DiscoveredSttServer>> DiscoverSttServersAsync(CancellationToken token) =>
        sttClient.DiscoverAsync(token);

    public async Task<VoiceEngineModelsResponse?> GetVoiceEngineModelsAsync(CancellationToken token)
    {
        await voiceSidecar.EnsureStartedAsync(providerSettings.SttModel);
        return await sttClient.GetVoiceEngineModelsAsync(token);
    }

    public Task<bool> StartVoiceModelDownloadAsync(string modelId, CancellationToken token) =>
        sttClient.StartModelDownloadAsync(modelId, token);

    public async Task<(bool Ok, string Detail)> SelectVoiceModelAsync(string modelId, CancellationToken token)
    {
        var result = await sttClient.SelectModelAsync(modelId, token);
        if (result.Ok)
        {
            providerSettings.SaveStt(providerSettings.SttUrl, modelId, providerSettings.PushToTalkKey);
            ApplySttSettings();
        }
        return result;
    }

    private void StartDictation()
    {
        if (!enabled || dictating || applying)
            return;

        InvalidateSuggestion();
        dictationTarget = ReadTarget();
        if (!recorder.Start(out var error))
        {
            keys.ResetPushToTalk();
            Show(error ?? "Could not start microphone recording.");
            return;
        }
        dictating = true;
        dictationStartedAt = Environment.TickCount64;
        VoiceSound.PlayStart();
        voicePill.ShowStatus("Listening…", 0.3f);
    }

    private void CancelDictation()
    {
        keys.ResetPushToTalk();
        if (!dictating)
            return;
        dictating = false;
        VoiceSound.PlayStop();
        _ = recorder.StopAndGetWav();
        voicePill.Hide();
    }

    private async void StopAndProcessDictation()
    {
        keys.ResetPushToTalk();
        if (!dictating)
            return;
        dictating = false;
        VoiceSound.PlayStop();

        var wav = recorder.StopAndGetWav();
        if (wav.Length == 0)
        {
            voicePill.Hide();
            return;
        }

        var target = dictationTarget;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        voicePill.ShowStatus("Transcribing…", 0.15f);

        using var operation = new CancellationTokenSource();
        request = operation;
        try
        {
            var raw = await sttClient.TranscribeAsync(wav, operation.Token);
            if (operation.IsCancellationRequested)
                return;
            if (string.IsNullOrWhiteSpace(raw))
            {
                voicePill.Hide();
                return;
            }

            voicePill.ShowStatus("Cleaning up…", 0.2f);
            var provider = target is { } t ? ProviderFor(t) : client.ResolveProvider(modes.Provider);
            var tone = modes.EffectiveTone(target);
            string finalText;
            try
            {
                finalText = await client.CleanDictationAsync(raw, tone, voiceProfile.Current,
                    provider, modes.Dictionary, operation.Token) ?? raw;
            }
            catch
            {
                finalText = raw;
            }

            voicePill.Hide();
            sw.Stop();
            if (string.IsNullOrWhiteSpace(finalText))
                return;

            applying = true;
            try
            {
                if (target is { } dest && GetForegroundWindow() != dest.Window)
                {
                    SetForegroundWindow(dest.Window);
                    await Task.Delay(60);
                }
                TextRangeEdit.InsertAtCaretViaClipboard(finalText);
                var source = target is { } src ? (src.Site is { } s ? $"{src.App} · {s}" : src.App) : "Voice Dictation";
                RecordHistory(source, "Voice dictation", provider.ToString(), sw.ElapsedMilliseconds, raw, finalText);
            }
            finally
            {
                previous = ReadField();
                applying = false;
            }
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested)
        {
            voicePill.Hide();
        }
        catch (Exception ex)
        {
            voicePill.Hide();
            System.Diagnostics.Debug.WriteLine(ex);
            Show($"Voice dictation failed: {ex.Message} (Check local STT server in Settings)");
        }
        finally
        {
            if (ReferenceEquals(request, operation))
                request = null;
        }
    }

    public void SaveVoiceProfile(VoiceProfileData data)
    {
        voiceProfile.Save(data);
        StateChanged?.Invoke();
    }

    public Task<(bool Success, string Detail, long ElapsedMs)> TestProviderAsync(
        RewriteProvider provider, CancellationToken token) =>
        client.TestConnectionAsync(provider, token);

    public Task<IReadOnlyList<DiscoveredLocalModel>> DiscoverLocalModelsAsync(CancellationToken token) =>
        client.DiscoverLocalModelsAsync(token);

    public void RecordHistory(string source, string action, string provider, long elapsedMs, string original, string rewritten)
    {
        if (string.IsNullOrWhiteSpace(rewritten))
            return;
        history.Add(new RewriteHistoryEntry(DateTimeOffset.Now, source, action, provider, elapsedMs, original, rewritten));
        StateChanged?.Invoke();
    }

    public void ClearHistory()
    {
        history.Clear();
        StateChanged?.Invoke();
    }

    private RewriteProvider ProviderFor(WritingTarget target) =>
        client.ResolveProvider(modes.RequiresLocal(target) ? RewriteProvider.Local : modes.Provider);

    public void UpdateSettings(Action save)
    {
        try
        {
            save();
            previous = null;
            recentlyApplied = null;
            ClearFallbackUndo();
            InvalidateSuggestion();
            StateChanged?.Invoke();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            Show("Safetyper couldn't save the setting.");
        }
    }

    private async void Tick(object? sender, EventArgs args)
    {
        var target = ReadTarget();
        if (target is not null && target.Value.App is not "explorer" and not "shellexperiencehost")
        {
            var changed = lastTarget != target;
            lastTarget = target;
            if (changed)
                StateChanged?.Invoke();
        }
        if (!enabled || applying)
            return;
        if (dictating)
        {
            if (Environment.TickCount64 - dictationStartedAt > 60_000)
                StopAndProcessDictation();
            return;
        }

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

        if (commandTarget is { } open && !IsCurrentCommand(open, field))
            InvalidateSuggestion();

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
            if (edited is { } line && dismissed is { } ignored && SameField(ignored.Field, field))
            {
                if (SuggestionPacing.SameAfterDismissal(ignored.Original, line.Text))
                    return;
                dismissed = null;
            }
            pending = reverted || lastEdit < suppressUndoUntil || modes.Effective(field.Target) != WritingMode.Live ||
                edited is not { } candidate || !SuggestionPacing.CanSuggest(candidate.Text, modes.Timing) ? null : edited;
            return;
        }
        if (pending is not { } pendingLine || Environment.TickCount64 - lastEdit < SuggestionPacing.Delay(modes.Timing))
            return;

        await RequestRewrite(field, pendingLine.Offset, pendingLine.Text, isSelection: false);
    }

    private async void RewriteSelection()
    {
        if (!enabled || applying)
            return;
        if (ReadField() is not { } field)
        {
            Show("Click inside a text box first, then press Ctrl+Shift+F8.");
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

    private void OpenCommandMenu()
    {
        if (palette.Visible)
        {
            InvalidateSuggestion();
            return;
        }
        if (!enabled || applying)
            return;
        if (ReadField() is not { } field)
        {
            Show("Click inside a text box first, then press Ctrl+Shift+F9.");
            return;
        }
        if (!SelectedText.TryReadForCommand(field.Element, field.Text, out var selected) ||
            (selected?.Text ?? field.Text) is not { Length: > 0 and <= SelectedText.Limit } draft ||
            string.IsNullOrWhiteSpace(draft))
        {
            Show("Use a supported field and select or type up to 1,200 characters.");
            return;
        }
        var anchor = CaretAnchor.Get(field.Element, field.Window);
        var target = new CommandTarget(field, selected);
        if (anchor.IsEmpty || !IsCurrentCommand(target, ReadField()))
            return;

        InvalidateSuggestion();
        previous = field;
        commandTarget = target;
        palette.OpenAt(anchor);
        keys.Arm(field.Window, acceptWithTab: false);
    }

    private async void ChooseCommand(WritingCommand command)
    {
        var target = commandTarget;
        InvalidateSuggestion();
        if (target is null || !IsCurrentCommand(target, ReadField()))
            return;

        using var operation = new CancellationTokenSource();
        request = operation;
        try
        {
            var provider = ProviderFor(target.Field.Target);
            var tone = modes.EffectiveTone(target.Field.Target);
            var result = await client.RunCommand(command, target.Text, provider, modes.Dictionary, operation.Token,
                tone: tone, voice: voiceProfile.Current);
            if (operation.IsCancellationRequested || !IsCurrentCommand(target, ReadField()))
                return;
            if (result is null)
            {
                Show("No usable rewrite was suggested for this command.");
                return;
            }
            var anchor = CaretAnchor.Get(target.Field.Element, target.Field.Window);
            if (!anchor.IsEmpty && IsCurrentCommand(target, ReadField()))
            {
                if (!card.Render(anchor, result, requireFullText: true))
                {
                    Show("The result is too long to preview here. Select a shorter passage.");
                    return;
                }
                suggestion = new Suggestion(target.Field, target.Offset, target.Text, result,
                    IsSelection: target.Selection is not null, IsCommand: true);
                keys.Arm(target.Field.Window);
            }
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or InvalidDataException)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            var reason = ex is OperationCanceledException ? "request timed out"
                : ex is HttpRequestException http ? http.Message
                : "invalid response";
            Show($"Safetyper couldn't complete the writing command ({reason}).");
        }
        finally
        {
            if (ReferenceEquals(request, operation))
                request = null;
        }
    }

    private void OpenQuickDraftBar()
    {
        if (quickDraftBar.Visible)
        {
            quickDraftBar.Hide();
            quickDraftField = null;
            return;
        }
        if (!enabled || applying)
            return;
        if (ReadField() is not { } field)
        {
            Show("Click inside a text box first, then press Ctrl+Shift+Space.");
            return;
        }
        var anchor = CaretAnchor.Get(field.Element, field.Window);
        if (anchor.IsEmpty)
            return;

        InvalidateSuggestion();
        quickDraftField = field;
        var tone = modes.EffectiveTone(field.Target);
        var label = field.Target.Site is { } s ? $"{field.Target.App} ({s}) · {tone} tone" : $"{field.Target.App} · {tone} tone";
        quickDraftBar.OpenAt(anchor, label);
    }

    private async void SubmitQuickDraft(string instruction)
    {
        var field = quickDraftField;
        quickDraftField = null;
        if (field is null)
            return;

        SetForegroundWindow(field.Window);
        await Task.Delay(80);

        using var operation = new CancellationTokenSource();
        request = operation;
        try
        {
            var provider = ProviderFor(field.Target);
            var tone = modes.EffectiveTone(field.Target);
            var result = await client.QuickDraftAsync(instruction, field.Text, tone, voiceProfile.Current,
                provider, modes.Dictionary, operation.Token);
            if (operation.IsCancellationRequested)
                return;
            if (string.IsNullOrWhiteSpace(result))
            {
                Show("Safetyper couldn't generate a draft for that instruction.");
                return;
            }

            var current = ReadField() ?? field;
            var anchor = CaretAnchor.Get(current.Element, current.Window);
            if (!anchor.IsEmpty)
            {
                if (!card.Render(anchor, result, requireFullText: true))
                {
                    System.Windows.Forms.Clipboard.SetText(result);
                    Show("Draft was too long for the preview card—copied it to your clipboard.");
                    return;
                }
                previous = current;
                suggestion = new Suggestion(current, 0, current.Text, result, IsSelection: false, IsCommand: true);
                keys.Arm(current.Window);
            }
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or InvalidDataException)
        {
            System.Diagnostics.Debug.WriteLine(ex);
            Show("Safetyper couldn't generate the quick draft.");
        }
        finally
        {
            if (ReferenceEquals(request, operation))
                request = null;
        }
    }

    private bool IsCurrentCommand(CommandTarget target, Field? field) =>
        enabled && field is not null && SameSnapshot(target.Field, field) &&
        SelectedText.TryReadForCommand(field.Element, field.Text, out var selection) && target.Selection == selection;

    private async Task RequestRewrite(Field field, int offset, string original, bool isSelection)
    {
        var mode = modes.Effective(field.Target);
        if (mode == WritingMode.Off || (!isSelection && mode != WritingMode.Live))
            return;
        InvalidateSuggestion();
        var provider = ProviderFor(field.Target);
        if (client.IsRateLimited(provider))
        {
            providerStatus = $"{provider} rate limited";
            StateChanged?.Invoke();
            if (isSelection)
                Show($"{provider} is rate limited. Try again in a moment.");
            return;
        }
        using var operation = new CancellationTokenSource();
        request = operation;
        try
        {
            var context = !isSelection && modes.UseNearbyContext
                ? RewriteContext.Capture(field.Text, offset, original.Length) : default;
            string? corrected;
            if (!isSelection && CanOfferEmailAction(field))
            {
                var advice = await client.AssessEmail(field.Text, original, provider, modes.Dictionary, operation.Token);
                if (advice.Action is { } action && !operation.IsCancellationRequested &&
                    SameSnapshot(field, ReadField()))
                {
                    var offerAnchor = CaretAnchor.Get(field.Element, field.Window);
                    if (!offerAnchor.IsEmpty && SameSnapshot(field, ReadField()))
                    {
                        emailOffer = new EmailOffer(field, action, original);
                        card.Render(offerAnchor, action == EmailAction.Draft ? "Draft this email" : "Finish this email",
                            clickOnly: true);
                        keys.Arm(field.Window, acceptWithTab: false);
                    }
                    return;
                }
                corrected = advice.Rewrite;
            }
            else
            {
                var tone = modes.EffectiveTone(field.Target);
                corrected = await client.Rewrite(original, operation.Token, isSelection, context, modes.Dictionary, provider,
                    tone: tone, voice: voiceProfile.Current);
            }
            if (operation.IsCancellationRequested)
                return;
            providerStatus = $"{provider} · Active";
            StateChanged?.Invoke();
            if (corrected is null)
            {
                if (isSelection && SameSnapshot(field, ReadField()))
                    Show("No rewrite suggested for this selection.");
                return;
            }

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
                var status = ex is HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests }
                    ? "rate limited" : ex is OperationCanceledException ? "timed out" : "unavailable";
                providerStatus = $"{provider} {status}";
                StateChanged?.Invoke();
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

    private bool CanOfferEmailAction(Field field)
    {
        if (!modes.EmailActionsEnabled || !string.Equals(field.Target.Site, "mail.google.com", StringComparison.OrdinalIgnoreCase))
            return false;
        try
        {
            return EmailActions.CanAssess(field.Target.Site, field.Element.Current.Name, field.Text);
        }
        catch (Exception ex) when (IsAutomationError(ex))
        {
            System.Diagnostics.Debug.WriteLine(ex);
            return false;
        }
    }

    private async void ClickSuggestion()
    {
        if (emailOffer is not { } offer)
        {
            Apply();
            return;
        }
        if (!SameSnapshot(offer.Field, ReadField()) || !CanOfferEmailAction(offer.Field))
        {
            InvalidateSuggestion();
            return;
        }

        InvalidateSuggestion();
        using var operation = new CancellationTokenSource();
        request = operation;
        try
        {
            var provider = ProviderFor(offer.Field.Target);
            var generated = await client.GenerateEmail(offer.Field.Text, offer.Action, provider, modes.Dictionary,
                operation.Token, voiceProfile.Current);
            if (operation.IsCancellationRequested || !SameSnapshot(offer.Field, ReadField()))
                return;
            if (generated is null || !CanOfferEmailAction(offer.Field))
            {
                Show("Safetyper couldn't write a draft that preserved your details.");
                return;
            }
            var appliedDraft = false;
            if (offer.Field.Value is not null)
            {
                try { offer.Field.Value.SetValue(generated); }
                catch (Exception ex) when (IsAutomationError(ex)) { System.Diagnostics.Debug.WriteLine(ex); }
                await Task.Delay(30);
                var afterSet = ReadField();
                if (afterSet is not null && SameField(offer.Field, afterSet) &&
                    afterSet.Text.ReplaceLineEndings("\n").TrimEnd('\n') == generated.ReplaceLineEndings("\n").TrimEnd('\n'))
                {
                    appliedDraft = true;
                    previous = afterSet;
                    fallbackUndo = new Suggestion(afterSet, 0, afterSet.Text, offer.Field.Text);
                    keys.ArmUndo(afterSet.Window);
                    MoveCaret(afterSet, 0, afterSet.Text);
                }
            }
            if (!appliedDraft && TextRangeEdit.ReplaceAllViaClipboard(generated))
            {
                for (var attempt = 0; attempt < 12; attempt++)
                {
                    await Task.Delay(25);
                    var afterPaste = ReadField();
                    if (afterPaste is not null && SameField(offer.Field, afterPaste) &&
                        afterPaste.Text.ReplaceLineEndings("\n").TrimEnd('\n') == generated.ReplaceLineEndings("\n").TrimEnd('\n'))
                    {
                        appliedDraft = true;
                        previous = afterPaste;
                        break;
                    }
                }
            }
            if (appliedDraft)
            {
                RecordHistory("mail.google.com", offer.Action == EmailAction.Draft ? "Draft email" : "Finish email",
                    provider.ToString(), 0, offer.Field.Text, generated);
                return;
            }
            Show("Safetyper couldn't confirm the email draft in Gmail.");
        }
        catch (OperationCanceledException) when (operation.IsCancellationRequested) { }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException or
            InvalidDataException || IsAutomationError(ex))
        {
            System.Diagnostics.Debug.WriteLine(ex);
            Show("Safetyper couldn't complete the email draft.");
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
            {
                recentlyApplied = candidate;
                var label = candidate.IsCommand ? "Command" : candidate.IsSelection ? "Selection rewrite" : "Live rewrite";
                var source = candidate.Field.Target.Site is { } s ? $"{candidate.Field.Target.App} · {s}" : candidate.Field.Target.App;
                RecordHistory(source, label, ProviderFor(candidate.Field.Target).ToString(), 0, candidate.Original, candidate.Corrected);
            }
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
        var rich = field.Target.UsesRichComposer;
        var edit = rich ? RewriteEdit.Find(candidate.Original, candidate.Corrected) :
            new RewriteEdit(0, candidate.Original, candidate.Corrected);
        try
        {
            if (!await TextRangeEdit.WaitForModifiers() || !IsCurrentSuggestion(candidate, ReadField()))
                return false;

            if ((!candidate.IsSelection || rich) && TextRangeEdit.Replace(field.Element,
                field.Text[..(candidate.Offset + edit.Offset)], edit.Original, edit.Replacement, IsCurrent,
                preserveFormatting: rich))
            {
                for (var attempt = 0; attempt < 12; attempt++)
                {
                    await Task.Delay(25);
                    var after = ReadField();
                    if (!SameField(field, after))
                        return false;
                    if (TextMatches(after!.Text, expected))
                        return true;
                }
            }
        }
        catch (Exception ex) when (IsAutomationError(ex))
        {
            System.Diagnostics.Debug.WriteLine(ex);
        }

        if (!IsCurrent())
            return false;
        if (field.Value is not null && (!rich || CanReplacePlainField(field)))
        {
            try
            {
                field.Value.SetValue(expected);
            }
            catch (Exception ex) when (IsAutomationError(ex))
            {
                System.Diagnostics.Debug.WriteLine(ex);
            }
            await Task.Delay(30);
            var after = ReadField();
            if (after is not null && SameField(field, after) && TextMatches(after.Text, expected))
            {
                MoveCaret(after, candidate.Offset, candidate.Corrected);
                fallbackUndo = new Suggestion(after, 0, after.Text, field.Text);
                keys.ArmUndo(field.Window);
                return true;
            }
            if (!SameSnapshot(field, after))
            {
                Show("The app changed the field while applying the correction.");
                return false;
            }
        }

        if (IsCurrent() && TextRangeEdit.ReplaceAllViaClipboard(expected))
        {
            for (var attempt = 0; attempt < 12; attempt++)
            {
                await Task.Delay(25);
                var after = ReadField();
                if (!SameField(field, after))
                    return false;
                if (TextMatches(after!.Text, expected))
                    return true;
            }
        }

        Show("Safetyper couldn't confirm the correction in this app.");
        return false;

        bool IsCurrent() => enabled && SameSnapshot(field, ReadField());
        static bool TextMatches(string actual, string target) =>
            actual.ReplaceLineEndings("\n").TrimEnd('\n') == target.ReplaceLineEndings("\n").TrimEnd('\n');
    }

    private static bool CanReplacePlainField(Field field)
    {
        try
        {
            return field.Value is not null && TextRangeEdit.IsPlainEmail(field.Element);
        }
        catch (Exception ex) when (IsAutomationError(ex))
        {
            System.Diagnostics.Debug.WriteLine(ex);
            return false;
        }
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
            if (after is not null && SameField(candidate.Field, after) &&
                after.Text.ReplaceLineEndings("\n") == candidate.Replacement.ReplaceLineEndings("\n"))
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

            var focused = AutomationElement.FocusedElement;
            if (focused is null || focused.Current.ProcessId == Environment.ProcessId)
                return null;

            // Chromium / Electron rich editors (WhatsApp Web, Antigravity IDE, Gmail, Slack) often place
            // UIA focus on an inner Text/Group child inside the editable Edit/Document/ComboBox container.
            var element = FindEditableContainer(focused, scope);
            if (element is null || element.Current.IsPassword || !element.Current.IsEnabled)
                return null;

            ValuePattern? value = null;
            string? text = null;
            if (element.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern) &&
                pattern is ValuePattern writable && !writable.Current.IsReadOnly)
            {
                value = writable;
                text = writable.Current.Value;
            }

            if (element.TryGetCurrentPattern(TextPattern.Pattern, out var textPattern) &&
                textPattern is TextPattern editor &&
                editor.DocumentRange.GetAttributeValue(TextPattern.IsReadOnlyAttribute) is not true)
            {
                var docText = editor.DocumentRange.GetText(12_001);
                if (string.IsNullOrEmpty(text) && !string.IsNullOrEmpty(docText))
                {
                    text = docText;
                    value = null; // ValuePattern does not reflect this rich editor's content.
                }
                else if (text is null)
                {
                    text = docText;
                }
            }
            else if (element.Current.ControlType == ControlType.ComboBox && value is null)
            {
                return null;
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

    private static AutomationElement? FindEditableContainer(AutomationElement start, WritingTarget scope)
    {
        var current = start;
        for (var depth = 0; depth < 5 && current is not null; depth++)
        {
            if (scope.IsBrowser && current.Current.AutomationId is "view_1012" or "addressEditBox")
                return null;

            var type = current.Current.ControlType;
            if (type == ControlType.Edit || type == ControlType.Document)
                return current;

            if (type == ControlType.ComboBox &&
                ((current.TryGetCurrentPattern(ValuePattern.Pattern, out var vp) && vp is ValuePattern w && !w.Current.IsReadOnly) ||
                 (current.TryGetCurrentPattern(TextPattern.Pattern, out var tp) && tp is TextPattern t &&
                  t.DocumentRange.GetAttributeValue(TextPattern.IsReadOnlyAttribute) is not true)))
                return current;

            // Stop walking if we leave the text area into a window/pane chrome
            if (type == ControlType.Window)
                return null;

            current = TreeWalker.ControlViewWalker.GetParent(current);
        }
        return null;
    }

    internal static bool IsAutomationError(Exception ex) =>
        ex is ElementNotAvailableException or InvalidOperationException or COMException
            or UnauthorizedAccessException or ArgumentException or NotSupportedException;

    private static bool SameField(Field? first, Field? second) =>
        first is not null && second is not null && first.Target == second.Target && first.Element.Equals(second.Element);

    private static bool SameSnapshot(Field first, Field? second) =>
        second is not null && first.Text == second.Text && SameField(first, second);

    private bool IsCurrentSuggestion(Suggestion candidate, Field? field) =>
        enabled && field is not null && SameSnapshot(candidate.Field, field) &&
        (candidate.IsCommand
            ? IsCurrentCommand(new CommandTarget(candidate.Field, candidate.IsSelection
                ? new SelectedText(candidate.Offset, candidate.Original) : null), field)
            : candidate.IsSelection ? MatchesSelection(candidate, field) : modes.Effective(field.Target) == WritingMode.Live);

    private static bool MatchesSelection(Suggestion candidate, Field field) =>
        SelectedText.Read(field.Element, field.Text) == new SelectedText(candidate.Offset, candidate.Original);

    private void InvalidateSuggestion()
    {
        suggestion = null;
        emailOffer = null;
        commandTarget = null;
        keys.Disarm();
        card.Hide();
        palette.Hide();
        pending = null;
        request?.Cancel();
    }

    private void DismissSuggestion()
    {
        if (suggestion is { IsSelection: false, IsCommand: false } current)
            dismissed = current;
        else if (emailOffer is { } offer)
            dismissed = new Suggestion(offer.Field, 0, offer.EditedLine, offer.EditedLine);
        InvalidateSuggestion();
    }

    private void Show(string message) => NoticePosted?.Invoke(message);

    public void Dispose()
    {
        timer.Stop();
        timer.Dispose();
        recorder.Dispose();
        voiceSidecar.Dispose();
        voicePill.Dispose();
        sttClient.Dispose();
        keys.Dispose();
        card.Dispose();
        palette.Dispose();
        quickDraftBar.Dispose();
        request?.Cancel();
        client.Dispose();
        hotkey.Dispose();
        selectionHotkey.Dispose();
        commandHotkey.Dispose();
        quickDraftHotkey.Dispose();
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr window);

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
