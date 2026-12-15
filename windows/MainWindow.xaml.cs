using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Safetyper.Windows;

public partial class MainWindow : Window
{
    private readonly CorrectionContext engine;
    private CancellationTokenSource? scratchpadCts;
    private CancellationTokenSource? testCts;
    private bool refreshingUi;

    private static readonly SolidColorBrush BrandBrush = Freeze(0xFF, 0xFF, 0xFF);
    private static readonly SolidColorBrush BrandTintBrush = Freeze(0x16, 0x18, 0x1C);
    private static readonly SolidColorBrush BrandBorderBrush = Freeze(0x32, 0x35, 0x3E);
    private static readonly SolidColorBrush WarnBrush = Freeze(0x71, 0x71, 0x7A);
    private static readonly SolidColorBrush WarnTintBrush = Freeze(0x0D, 0x0E, 0x10);
    private static readonly SolidColorBrush WarnBorderBrush = Freeze(0x20, 0x22, 0x27);
    private static readonly SolidColorBrush DangerBrush = Freeze(0xD4, 0xD4, 0xD8);
    private static readonly SolidColorBrush CardBrush = Freeze(0x11, 0x12, 0x15);
    private static readonly SolidColorBrush InputBrush = Freeze(0x09, 0x0A, 0x0C);
    private static readonly SolidColorBrush BorderBrushThin = Freeze(0x20, 0x22, 0x27);
    private static readonly SolidColorBrush TextPrimaryBrush = Freeze(0xF7, 0xF8, 0xF8);
    private static readonly SolidColorBrush TextSecondaryBrush = Freeze(0x8A, 0x8F, 0x98);
    private static readonly SolidColorBrush TextMutedBrush = Freeze(0x62, 0x66, 0x6D);

    internal MainWindow(CorrectionContext engine)
    {
        this.engine = engine;
        InitializeComponent();

        SourceInitialized += (_, _) => ApplyDarkTitleBar();
        Closed += (_, _) =>
        {
            scratchpadCts?.Cancel();
            testCts?.Cancel();
            engine.StateChanged -= OnEngineStateChanged;
            engine.NoticePosted -= OnNoticePosted;
        };

        engine.StateChanged += OnEngineStateChanged;
        engine.NoticePosted += OnNoticePosted;

        SelectPage(PageHome, NavHome);
        RefreshAll();
    }

    public void BringToFront()
    {
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Show();
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    private void OnEngineStateChanged() => Dispatcher.BeginInvoke(RefreshAll);

    private void OnNoticePosted(string message) => Dispatcher.BeginInvoke(() =>
    {
        NoticeText.Text = message;
        NoticeBanner.Visibility = Visibility.Visible;
    });

    private void DismissNotice_Click(object sender, RoutedEventArgs e) =>
        NoticeBanner.Visibility = Visibility.Collapsed;

    private void ToggleListening_Click(object sender, RoutedEventArgs e) =>
        engine.Toggle();

    // ==================== NAVIGATION ====================

    private void NavHome_Click(object sender, RoutedEventArgs e) => SelectPage(PageHome, NavHome, "Workbench");
    private void NavHistory_Click(object sender, RoutedEventArgs e) => SelectPage(PageHistory, NavHistory, "History");
    private void NavModes_Click(object sender, RoutedEventArgs e) => SelectPage(PageModes, NavModes, "Writing Modes");
    private void NavDictionary_Click(object sender, RoutedEventArgs e) => SelectPage(PageDictionary, NavDictionary, "Dictionary");
    private void NavSettings_Click(object sender, RoutedEventArgs e)
    {
        SelectPage(PageSettings, NavSettings, "Settings");
        _ = RefreshVoiceModelsAsync();
    }

    private void SelectPage(UIElement activePage, System.Windows.Controls.Button activeButton, string title = "Workbench")
    {
        TopBarTitle.Text = title;
        PageHome.Visibility = ReferenceEquals(activePage, PageHome) ? Visibility.Visible : Visibility.Collapsed;
        PageHistory.Visibility = ReferenceEquals(activePage, PageHistory) ? Visibility.Visible : Visibility.Collapsed;
        PageModes.Visibility = ReferenceEquals(activePage, PageModes) ? Visibility.Visible : Visibility.Collapsed;
        PageDictionary.Visibility = ReferenceEquals(activePage, PageDictionary) ? Visibility.Visible : Visibility.Collapsed;
        PageSettings.Visibility = ReferenceEquals(activePage, PageSettings) ? Visibility.Visible : Visibility.Collapsed;

        foreach (var button in new[] { NavHome, NavHistory, NavModes, NavDictionary, NavSettings })
        {
            var selected = ReferenceEquals(button, activeButton);
            button.Background = selected ? BrandTintBrush : System.Windows.Media.Brushes.Transparent;
            button.BorderBrush = selected ? BrandBorderBrush : System.Windows.Media.Brushes.Transparent;
            button.Foreground = selected ? BrandBrush : TextSecondaryBrush;
        }
    }

    // ==================== REFRESH UI ====================

    private void RefreshAll()
    {
        refreshingUi = true;
        try
        {
            var listening = engine.IsEnabled;
            var activeProvider = engine.ActiveProvider;

            // Sidebar & Top bar listening state
            SidebarStatusPill.Background = listening ? CardBrush : WarnTintBrush;
            SidebarStatusPill.BorderBrush = listening ? BorderBrushThin : WarnBorderBrush;
            SidebarStatusDot.Fill = listening ? BrandBrush : WarnBrush;
            SidebarStatusLabel.Text = listening ? "Listening" : "Paused";
            SidebarStatusLabel.Foreground = listening ? BrandBrush : TextSecondaryBrush;
            SidebarStatusAction.Text = listening ? "Pause" : "Resume";
            SidebarProviderText.Text = activeProvider.ToString();
            SidebarProviderSubtext.Text = engine.ProviderStatus;

            HeroDot.Fill = listening ? BrandBrush : WarnBrush;
            HeroToggleButton.Content = listening ? "Pause" : "Resume";
            HeroToggleButton.Style = (Style)FindResource(listening ? "SecondaryButton" : "PrimaryButton");

            // Metric cards
            CardProviderTitle.Text = activeProvider.ToString();
            CardProviderDetail.Text = activeProvider == RewriteProvider.Local
                ? $"{engine.ProviderSettings.LocalModel} · {engine.ProviderStatus}"
                : engine.ProviderStatus;

            if (engine.LastTarget is { } target)
            {
                CardTargetTitle.Text = target.Site is { } site ? $"{target.App} · {site}" : target.App;
                var effective = engine.Modes.Effective(target);
                CardTargetDetail.Text = $"Effective mode: {FormatMode(effective)}" +
                    (engine.Modes.RequiresLocal(target) ? " (Local only)" : string.Empty);

                QuickAddTargetRow.Visibility = Visibility.Visible;
                QuickAddTargetText.Text = target.Site is { } s
                    ? $"Last detected: {target.App} ({s})"
                    : $"Last detected: {target.App}";
                BtnUseLastSite.Visibility = target.Site is not null ? Visibility.Visible : Visibility.Collapsed;
            }
            else
            {
                CardTargetTitle.Text = "Waiting for focus...";
                CardTargetDetail.Text = "Switch to any editor to detect";
                QuickAddTargetRow.Visibility = Visibility.Collapsed;
            }

            CardShortcutDetail.Text = engine.CommandHotkeyRegistered
                ? "Command menu"
                : "Shortcut unavailable";

            // Settings controls
            ProviderCombo.SelectedIndex = (int)engine.Modes.Provider;
            TimingCombo.SelectedIndex = (int)engine.Modes.Timing;
            NearbyContextCheck.IsChecked = engine.Modes.UseNearbyContext;
            NearbyContextCheck.IsEnabled = !engine.Modes.Unavailable;
            EmailActionsCheck.IsChecked = engine.Modes.EmailActionsEnabled;
            EmailActionsCheck.IsEnabled = !engine.Modes.Unavailable;
            StartupCheck.IsChecked = StartupRegistration.IsEnabled();

            if (!LocalUrlInput.IsFocused)
                LocalUrlInput.Text = engine.ProviderSettings.LocalUrl;
            if (!LocalModelInput.IsFocused)
                LocalModelInput.Text = engine.ProviderSettings.LocalModel;
            if (!SttUrlInput.IsFocused)
                SttUrlInput.Text = engine.ProviderSettings.SttUrl;
            if (!SttModelInput.IsFocused)
                SttModelInput.Text = engine.ProviderSettings.SttModel;

            var ptt = engine.ProviderSettings.PushToTalkKey;
            PttKeyCombo.SelectedIndex = ptt switch
            {
                "RightCtrl" => 1,
                "F10" => 2,
                "Disabled" => 3,
                _ => 0,
            };
            CardPttKeycap.Text = ptt switch
            {
                "RightCtrl" => "Hold Right Ctrl",
                "F10" => "Hold F10",
                "Disabled" => "Voice Off",
                _ => "Hold Right Alt",
            };

            var voice = engine.VoiceProfile.Current;
            if (!VoiceNameInput.IsFocused)
                VoiceNameInput.Text = voice.Name;
            if (!VoiceRoleInput.IsFocused)
                VoiceRoleInput.Text = voice.Role;
            if (!VoiceSignOffInput.IsFocused)
                VoiceSignOffInput.Text = voice.SignOff;
            if (!VoiceRulesInput.IsFocused)
                VoiceRulesInput.Text = voice.StyleRules;

            GeminiKeyStatus.Text = engine.ProviderSettings.GeminiKeySource;
            GeminiKeyStatus.Foreground = engine.Client.CanUse(RewriteProvider.Gemini) ? BrandBrush : TextMutedBrush;
            GroqKeyStatus.Text = engine.ProviderSettings.GroqKeySource;
            GroqKeyStatus.Foreground = engine.Client.CanUse(RewriteProvider.Groq) ? BrandBrush : TextMutedBrush;

            RebuildHistoryList();
            RebuildRulesList();
            RebuildDictionaryChips();
        }
        finally
        {
            refreshingUi = false;
        }
    }

    // ==================== SCRATCHPAD ====================

    private void ScratchRewrite_Click(object sender, RoutedEventArgs e) =>
        RunScratchpadAsync("Suggested rewrite", (text, ct) => engine.RunScratchpadRewriteAsync(text, ct));

    private void ScratchPolish_Click(object sender, RoutedEventArgs e) =>
        RunScratchpadAsync("Polished message", (text, ct) => engine.RunScratchpadCommandAsync(WritingCommand.Polish, text, ct));

    private void ScratchConcise_Click(object sender, RoutedEventArgs e) =>
        RunScratchpadAsync("Concise rewrite", (text, ct) => engine.RunScratchpadCommandAsync(WritingCommand.MakeConcise, text, ct));

    private void ScratchProfessional_Click(object sender, RoutedEventArgs e) =>
        RunScratchpadAsync("Professional rewrite", (text, ct) => engine.RunScratchpadCommandAsync(WritingCommand.MakeProfessional, text, ct));

    private void ScratchEmail_Click(object sender, RoutedEventArgs e) =>
        RunScratchpadAsync("Email draft", (text, ct) => engine.RunScratchpadCommandAsync(WritingCommand.DraftEmail, text, ct));

    private void ScratchPrompt_Click(object sender, RoutedEventArgs e) =>
        RunScratchpadAsync("Improved AI prompt", (text, ct) => engine.RunScratchpadCommandAsync(WritingCommand.ImprovePrompt, text, ct));

    private void ScratchNotes_Click(object sender, RoutedEventArgs e) =>
        RunScratchpadAsync("Organized notes", (text, ct) => engine.RunScratchpadCommandAsync(WritingCommand.OrganizeNotes, text, ct));

    private void ScratchDictation_Click(object sender, RoutedEventArgs e) =>
        RunScratchpadAsync("Cleaned dictation", (text, ct) => engine.RunScratchpadDictationCleanupAsync(text, ct));

    private void ScratchClear_Click(object sender, RoutedEventArgs e)
    {
        scratchpadCts?.Cancel();
        ScratchpadInput.Clear();
        ScratchpadOutput.Clear();
        ScratchpadResultCard.Visibility = Visibility.Collapsed;
        ScratchpadStatusText.Text = string.Empty;
    }

    private void ScratchCopy_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(ScratchpadOutput.Text))
        {
            System.Windows.Clipboard.SetText(ScratchpadOutput.Text);
            ScratchpadStatusText.Text = "Copied to clipboard";
        }
    }

    private void ScratchApplyToInput_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(ScratchpadOutput.Text))
        {
            ScratchpadInput.Text = ScratchpadOutput.Text;
            ScratchpadResultCard.Visibility = Visibility.Collapsed;
            ScratchpadStatusText.Text = "Applied to scratchpad";
        }
    }

    private async void RunScratchpadAsync(string title, Func<string, CancellationToken, Task<string?>> action)
    {
        var input = ScratchpadInput.Text.Trim();
        if (string.IsNullOrWhiteSpace(input))
        {
            ScratchpadStatusText.Text = "Enter some text first.";
            return;
        }

        scratchpadCts?.Cancel();
        scratchpadCts = new CancellationTokenSource();
        var token = scratchpadCts.Token;

        SetScratchpadBusy(true);
        ScratchpadStatusText.Text = $"Running via {engine.ActiveProvider}...";
        var sw = Stopwatch.StartNew();

        try
        {
            var result = await action(input, token);
            sw.Stop();
            if (token.IsCancellationRequested)
                return;

            if (string.IsNullOrWhiteSpace(result))
            {
                ScratchpadResultCard.Visibility = Visibility.Collapsed;
                ScratchpadStatusText.Text = $"Already reads naturally ({sw.ElapsedMilliseconds} ms)";
            }
            else
            {
                ScratchpadResultHeader.Text = $"{title} · {engine.ActiveProvider} · {sw.ElapsedMilliseconds} ms";
                ScratchpadOutput.Text = result;
                ScratchpadResultCard.Visibility = Visibility.Visible;
                ScratchpadStatusText.Text = "Done";
                engine.RecordHistory("Workbench", title, engine.ActiveProvider.ToString(), sw.ElapsedMilliseconds, input, result);
            }
        }
        catch (OperationCanceledException)
        {
            ScratchpadStatusText.Text = "Cancelled";
        }
        catch (Exception ex)
        {
            sw.Stop();
            ScratchpadResultCard.Visibility = Visibility.Collapsed;
            ScratchpadStatusText.Text = $"Failed: {ex.Message}";
        }
        finally
        {
            SetScratchpadBusy(false);
        }
    }

    private void SetScratchpadBusy(bool busy)
    {
        BtnScratchRewrite.IsEnabled = !busy;
        BtnScratchPolish.IsEnabled = !busy;
        BtnScratchConcise.IsEnabled = !busy;
        BtnScratchProfessional.IsEnabled = !busy;
        BtnScratchEmail.IsEnabled = !busy;
        BtnScratchPrompt.IsEnabled = !busy;
        BtnScratchNotes.IsEnabled = !busy;
        BtnScratchDictation.IsEnabled = !busy;
    }

    // ==================== HISTORY ====================

    private void ClearHistory_Click(object sender, RoutedEventArgs e) =>
        engine.ClearHistory();

    private void RebuildHistoryList()
    {
        HistoryListPanel.Children.Clear();
        var items = engine.History.Entries;
        if (items.Count == 0)
        {
            HistoryListPanel.Children.Add(new Border
            {
                Style = (Style)FindResource("Card"),
                Child = new TextBlock
                {
                    Text = "No rewrites recorded yet. Accept a live suggestion or run a command in Workbench to see it here.",
                    FontSize = 13,
                    Foreground = TextMutedBrush,
                    TextWrapping = TextWrapping.Wrap,
                },
            });
            return;
        }

        foreach (var item in items)
        {
            var card = new Border
            {
                Style = (Style)FindResource("Card"),
                Padding = new Thickness(16),
                Margin = new Thickness(0, 0, 0, 10),
            };

            var stack = new StackPanel();
            var header = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var meta = item.ElapsedMs > 0
                ? $"{item.Action} · {item.Source} · {item.Provider} · {item.ElapsedMs} ms · {item.Timestamp.LocalDateTime:HH:mm}"
                : $"{item.Action} · {item.Source} · {item.Provider} · {item.Timestamp.LocalDateTime:HH:mm}";
            var metaBlock = new TextBlock
            {
                Text = meta,
                FontSize = 11,
                FontFamily = new System.Windows.Media.FontFamily("Cascadia Mono, Consolas"),
                Foreground = TextMutedBrush,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            Grid.SetColumn(metaBlock, 0);
            header.Children.Add(metaBlock);

            var actions = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            var captured = item;
            var copyBtn = new System.Windows.Controls.Button
            {
                Content = "Copy",
                Style = (Style)FindResource("SecondaryButton"),
                Padding = new Thickness(9, 4, 9, 4),
                FontSize = 11.5,
                Margin = new Thickness(0, 0, 6, 0),
            };
            copyBtn.Click += (_, _) => System.Windows.Clipboard.SetText(captured.Rewritten);

            var loadBtn = new System.Windows.Controls.Button
            {
                Content = "Load",
                Style = (Style)FindResource("SecondaryButton"),
                Padding = new Thickness(9, 4, 9, 4),
                FontSize = 11.5,
            };
            loadBtn.Click += (_, _) =>
            {
                ScratchpadInput.Text = captured.Rewritten;
                ScratchpadResultCard.Visibility = Visibility.Collapsed;
                SelectPage(PageHome, NavHome, "Workbench");
            };
            actions.Children.Add(copyBtn);
            actions.Children.Add(loadBtn);
            Grid.SetColumn(actions, 1);
            header.Children.Add(actions);
            stack.Children.Add(header);

            stack.Children.Add(new TextBlock
            {
                Text = item.Original,
                FontSize = 12,
                Foreground = TextSecondaryBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8),
            });

            stack.Children.Add(new Border
            {
                Background = InputBrush,
                BorderBrush = BorderBrushThin,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(11, 8, 11, 8),
                Child = new TextBlock
                {
                    Text = item.Rewritten,
                    FontSize = 13,
                    Foreground = TextPrimaryBrush,
                    TextWrapping = TextWrapping.Wrap,
                },
            });

            card.Child = stack;
            HistoryListPanel.Children.Add(card);
        }
    }

    // ==================== WRITING MODES ====================

    private void FillLastApp_Click(object sender, RoutedEventArgs e)
    {
        if (engine.LastTarget is { } target)
        {
            RuleTypeCombo.SelectedIndex = 0;
            RuleKeyInput.Text = target.App;
        }
    }

    private void FillLastSite_Click(object sender, RoutedEventArgs e)
    {
        if (engine.LastTarget is { Site: { } site })
        {
            RuleTypeCombo.SelectedIndex = 1;
            RuleKeyInput.Text = site;
        }
    }

    private void AddRule_Click(object sender, RoutedEventArgs e)
    {
        var isSite = RuleTypeCombo.SelectedIndex == 1;
        var raw = RuleKeyInput.Text.Trim();
        if (string.IsNullOrWhiteSpace(raw))
            return;

        var key = isSite ? WritingModes.ParseSite(raw) : raw.ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(key))
        {
            OnNoticePosted("Enter a valid domain name (e.g. mail.google.com).");
            return;
        }

        var mode = (WritingMode)Math.Clamp(RuleModeCombo.SelectedIndex, 0, 2);
        engine.UpdateSettings(() => engine.Modes.SetRule(isSite, key, mode));
        RuleKeyInput.Clear();
    }

    private void RebuildRulesList()
    {
        RulesListPanel.Children.Clear();

        var entries = new List<(bool IsSite, string Key, WritingMode Mode, bool LocalOnly)>();
        foreach (var pair in engine.Modes.AppRules.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
            entries.Add((false, pair.Key, pair.Value, false));

        var allSites = engine.Modes.SiteRules.Keys
            .Union(engine.Modes.LocalOnlySites, StringComparer.OrdinalIgnoreCase)
            .OrderBy(s => s, StringComparer.OrdinalIgnoreCase);

        foreach (var site in allSites)
            entries.Add((true, site, engine.Modes.GetRule(true, site), engine.Modes.IsLocalOnly(site)));

        if (entries.Count == 0)
        {
            RulesListPanel.Children.Add(new TextBlock
            {
                Text = "No custom rules yet. Safetyper is running in Live mode across all supported apps and sites.",
                FontSize = 13,
                Foreground = TextMutedBrush,
                Margin = new Thickness(0, 4, 0, 4),
            });
            return;
        }

        foreach (var entry in entries)
        {
            var rowBorder = new Border
            {
                Background = InputBrush,
                BorderBrush = BorderBrushThin,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 9, 12, 9),
                Margin = new Thickness(0, 0, 0, 8),
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var badge = new Border
            {
                Background = entry.IsSite ? BrandTintBrush : CardBrush,
                BorderBrush = entry.IsSite ? BrandBorderBrush : BorderBrushThin,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = entry.IsSite ? "SITE" : "APP",
                    FontSize = 10,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = entry.IsSite ? BrandBrush : TextSecondaryBrush,
                },
            };
            Grid.SetColumn(badge, 0);
            grid.Children.Add(badge);

            var label = new TextBlock
            {
                Text = entry.Key,
                FontSize = 13,
                FontWeight = FontWeights.Medium,
                Foreground = TextPrimaryBrush,
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(label, 1);
            grid.Children.Add(label);

            if (entry.IsSite)
            {
                var localBtn = new System.Windows.Controls.Button
                {
                    Content = entry.LocalOnly ? "Local only: ON" : "Local only: OFF",
                    Style = (Style)FindResource("SecondaryButton"),
                    Padding = new Thickness(10, 5, 10, 5),
                    FontSize = 11.5,
                    Margin = new Thickness(0, 0, 8, 0),
                    Foreground = entry.LocalOnly ? BrandBrush : TextSecondaryBrush,
                    BorderBrush = entry.LocalOnly ? BrandBorderBrush : BorderBrushThin,
                };
                var siteKey = entry.Key;
                var nextLocal = !entry.LocalOnly;
                localBtn.Click += (_, _) => engine.UpdateSettings(() => engine.Modes.SetLocalOnly(siteKey, nextLocal));
                Grid.SetColumn(localBtn, 2);
                grid.Children.Add(localBtn);
            }

            var modeBox = new System.Windows.Controls.ComboBox
            {
                Style = (Style)FindResource("DarkComboBox"),
                Width = 130,
                Margin = new Thickness(0, 0, 8, 0),
            };
            modeBox.Items.Add("Live");
            modeBox.Items.Add("Shortcut only");
            modeBox.Items.Add("Off");
            modeBox.SelectedIndex = (int)entry.Mode;
            var isSite = entry.IsSite;
            var key = entry.Key;
            modeBox.SelectionChanged += (_, _) =>
            {
                if (!refreshingUi && modeBox.SelectedIndex >= 0)
                    engine.UpdateSettings(() => engine.Modes.SetRule(isSite, key, (WritingMode)modeBox.SelectedIndex));
            };
            Grid.SetColumn(modeBox, 3);
            grid.Children.Add(modeBox);

            var toneBox = new System.Windows.Controls.ComboBox
            {
                Style = (Style)FindResource("DarkComboBox"),
                Width = 118,
                Margin = new Thickness(0, 0, 8, 0),
                ToolTip = "App-Adaptive Tone override",
            };
            toneBox.Items.Add("Auto tone");
            toneBox.Items.Add("Casual");
            toneBox.Items.Add("Balanced");
            toneBox.Items.Add("Professional");
            toneBox.Items.Add("Prompt");
            toneBox.SelectedIndex = (int)engine.Modes.GetTone(isSite, key);
            toneBox.SelectionChanged += (_, _) =>
            {
                if (!refreshingUi && toneBox.SelectedIndex >= 0)
                    engine.UpdateSettings(() => engine.Modes.SetTone(isSite, key, (TonePreference)toneBox.SelectedIndex));
            };
            Grid.SetColumn(toneBox, 4);
            grid.Children.Add(toneBox);

            var removeBtn = new System.Windows.Controls.Button
            {
                Content = "Remove",
                Style = (Style)FindResource("SecondaryButton"),
                Padding = new Thickness(10, 5, 10, 5),
                FontSize = 11.5,
            };
            removeBtn.Click += (_, _) => engine.UpdateSettings(() =>
            {
                engine.Modes.SetRule(isSite, key, WritingMode.Live);
                engine.Modes.SetTone(isSite, key, TonePreference.Auto);
                if (isSite && engine.Modes.IsLocalOnly(key))
                    engine.Modes.SetLocalOnly(key, false);
            });
            Grid.SetColumn(removeBtn, 5);
            grid.Children.Add(removeBtn);

            rowBorder.Child = grid;
            RulesListPanel.Children.Add(rowBorder);
        }
    }

    // ==================== DICTIONARY ====================

    private void DictionaryInput_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            AddDictionaryTerm_Click(sender, e);
            e.Handled = true;
        }
    }

    private void AddDictionaryTerm_Click(object sender, RoutedEventArgs e)
    {
        var term = DictionaryInput.Text.Trim();
        if (string.IsNullOrWhiteSpace(term))
            return;
        if (term.Length > ProtectedTerms.MaxLength || term.Any(char.IsControl))
        {
            OnNoticePosted($"Terms must be under {ProtectedTerms.MaxLength} characters with no control characters.");
            return;
        }

        var list = engine.Modes.Dictionary.ToList();
        if (list.Contains(term, StringComparer.OrdinalIgnoreCase))
        {
            DictionaryInput.Clear();
            return;
        }
        if (list.Count >= ProtectedTerms.MaxEntries)
        {
            OnNoticePosted($"Personal dictionary limit ({ProtectedTerms.MaxEntries} terms) reached.");
            return;
        }

        list.Add(term);
        engine.UpdateSettings(() => engine.Modes.SetDictionary(list.ToArray()));
        DictionaryInput.Clear();
    }

    private void RebuildDictionaryChips()
    {
        DictionaryChipsPanel.Children.Clear();
        var terms = engine.Modes.Dictionary;
        DictionaryCountText.Text = $"{terms.Count} / {ProtectedTerms.MaxEntries} terms";

        if (terms.Count == 0)
        {
            DictionaryChipsPanel.Children.Add(new TextBlock
            {
                Text = "No protected terms yet. Add product names, people's names, or acronyms you never want Safetyper to alter.",
                FontSize = 13,
                Foreground = TextMutedBrush,
                TextWrapping = TextWrapping.Wrap,
            });
            return;
        }

        foreach (var term in terms)
        {
            var chip = new Border
            {
                Background = InputBrush,
                BorderBrush = BorderBrushThin,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(10, 6, 8, 6),
                Margin = new Thickness(0, 0, 8, 8),
            };

            var stack = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            stack.Children.Add(new TextBlock
            {
                Text = term,
                FontSize = 13,
                Foreground = TextPrimaryBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0),
            });

            var remove = new System.Windows.Controls.Button
            {
                Content = "×",
                Background = System.Windows.Media.Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = TextMutedBrush,
                FontSize = 14,
                FontWeight = FontWeights.Bold,
                Padding = new Thickness(2, 0, 2, 0),
                Cursor = System.Windows.Input.Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var captured = term;
            remove.Click += (_, _) =>
            {
                var updated = engine.Modes.Dictionary.Where(t => !string.Equals(t, captured, StringComparison.Ordinal)).ToArray();
                engine.UpdateSettings(() => engine.Modes.SetDictionary(updated));
            };
            stack.Children.Add(remove);
            chip.Child = stack;
            DictionaryChipsPanel.Children.Add(chip);
        }
    }

    // ==================== PROVIDERS & SETTINGS ====================

    private void ProviderCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (refreshingUi || ProviderCombo.SelectedIndex < 0)
            return;
        var selected = (RewriteProvider)ProviderCombo.SelectedIndex;
        if (!engine.Client.CanUse(selected))
        {
            OnNoticePosted($"Configure the {selected} API key below before selecting {selected}.");
            RefreshAll();
            return;
        }
        engine.UpdateSettings(() => engine.Modes.SetProvider(selected));
    }

    private async void TestProvider_Click(object sender, RoutedEventArgs e)
    {
        testCts?.Cancel();
        testCts = new CancellationTokenSource();
        var token = testCts.Token;

        BtnTestProvider.IsEnabled = false;
        TestProviderStatus.Visibility = Visibility.Visible;
        TestProviderStatus.Foreground = TextSecondaryBrush;
        TestProviderStatus.Text = $"Testing {engine.ActiveProvider}...";

        try
        {
            var (success, detail, ms) = await engine.TestProviderAsync(engine.Modes.Provider, token);
            TestProviderStatus.Foreground = success ? BrandBrush : DangerBrush;
            TestProviderStatus.Text = success ? $"{detail} ({ms} ms)" : detail;
        }
        finally
        {
            BtnTestProvider.IsEnabled = true;
        }
    }

    private async void DiscoverLocalModels_Click(object sender, RoutedEventArgs e)
    {
        BtnDiscoverLocal.IsEnabled = false;
        DiscoverStatusText.Visibility = Visibility.Visible;
        DiscoverStatusText.Text = "Scanning local ports (8081, 3002, 11434, 1234)...";
        DiscoveredModelsPanel.Children.Clear();
        DiscoveredModelsPanel.Visibility = Visibility.Collapsed;

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(4));
            var found = await engine.DiscoverLocalModelsAsync(cts.Token);
            if (found.Count == 0)
            {
                DiscoverStatusText.Text = "No running local OpenAI-compatible servers found on ports 8081, 3002, 11434, or 1234.";
                return;
            }

            DiscoverStatusText.Text = $"Found {found.Count} local model(s) — click one to configure and switch to Local:";
            DiscoveredModelsPanel.Visibility = Visibility.Visible;
            foreach (var model in found)
            {
                var captured = model;
                var btn = new System.Windows.Controls.Button
                {
                    Content = captured.ToString(),
                    Style = (Style)FindResource("SecondaryButton"),
                    Padding = new Thickness(10, 6, 10, 6),
                    FontSize = 12,
                    Margin = new Thickness(0, 0, 6, 6),
                };
                btn.Click += (_, _) =>
                {
                    LocalUrlInput.Text = captured.EndpointUrl;
                    LocalModelInput.Text = captured.ModelId;
                    engine.ProviderSettings.SaveLocal(captured.EndpointUrl, captured.ModelId);
                    engine.ApplyProviderSettings();
                    engine.UpdateSettings(() => engine.Modes.SetProvider(RewriteProvider.Local));
                    DiscoverStatusText.Text = $"Switched to {captured.Label} ({captured.ModelId}).";
                };
                DiscoveredModelsPanel.Children.Add(btn);
            }
        }
        finally
        {
            BtnDiscoverLocal.IsEnabled = true;
        }
    }

    private async void DiscoverStt_Click(object sender, RoutedEventArgs e)
    {
        BtnDiscoverStt.IsEnabled = false;
        SttStatusText.Visibility = Visibility.Visible;
        SttStatusText.Text = "Connecting to local Rust voice engine & scanning STT ports...";
        DiscoveredSttPanel.Children.Clear();
        DiscoveredSttPanel.Visibility = Visibility.Collapsed;

        try
        {
            await RefreshVoiceModelsAsync();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(4));
            var found = await engine.DiscoverSttServersAsync(cts.Token);
            if (found.Count == 0)
            {
                SttStatusText.Text = "No local STT server detected. Ensure safetyper-voice.exe is present or start whisper.cpp on :8082.";
                return;
            }

            SttStatusText.Text = $"Local STT active ({found.Count} endpoint(s) detected).";
            DiscoveredSttPanel.Visibility = Visibility.Visible;
            foreach (var server in found)
            {
                var captured = server;
                var btn = new System.Windows.Controls.Button
                {
                    Content = captured.ToString(),
                    Style = (Style)FindResource("SecondaryButton"),
                    Padding = new Thickness(10, 6, 10, 6),
                    FontSize = 12,
                    Margin = new Thickness(0, 0, 6, 6),
                };
                btn.Click += (_, _) =>
                {
                    SttUrlInput.Text = captured.EndpointUrl;
                    SttModelInput.Text = captured.Model;
                    SaveSttSettings_Click(btn, new RoutedEventArgs());
                };
                DiscoveredSttPanel.Children.Add(btn);
            }
        }
        finally
        {
            BtnDiscoverStt.IsEnabled = true;
        }
    }

    private bool pollingVoiceDownloads;

    private async Task RefreshVoiceModelsAsync()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(4));
        var catalog = await engine.GetVoiceEngineModelsAsync(cts.Token);
        VoiceModelsPanel.Children.Clear();

        if (catalog is null || catalog.Models.Count == 0)
        {
            VoiceModelsPanel.Children.Add(new TextBlock
            {
                Text = "Rust voice engine (safetyper-voice.exe) is starting or unavailable on :8082. Click Refresh Engine to retry.",
                FontSize = 12,
                Foreground = TextMutedBrush,
                TextWrapping = TextWrapping.Wrap,
            });
            return;
        }

        var anyDownloading = false;
        foreach (var model in catalog.Models)
        {
            var captured = model;
            var isBusy = captured.Download is { Status: "downloading" or "extracting" };
            if (isBusy)
                anyDownloading = true;

            var row = new Border
            {
                Background = InputBrush,
                BorderBrush = captured.Active ? BrandBorderBrush : BorderBrushThin,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 8),
            };

            var stack = new StackPanel();
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var info = new StackPanel();
            info.Children.Add(new TextBlock
            {
                Text = $"{captured.Name}  ·  {captured.SizeMb} MB",
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextPrimaryBrush,
            });
            info.Children.Add(new TextBlock
            {
                Text = captured.Description,
                FontSize = 11.5,
                Foreground = TextSecondaryBrush,
                Margin = new Thickness(0, 2, 12, 0),
                TextWrapping = TextWrapping.Wrap,
            });
            Grid.SetColumn(info, 0);
            grid.Children.Add(info);

            var actionBtn = new System.Windows.Controls.Button
            {
                Padding = new Thickness(12, 6, 12, 6),
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center,
            };

            if (captured.Active)
            {
                actionBtn.Content = "Active ✓";
                actionBtn.Style = (Style)FindResource("SecondaryButton");
                actionBtn.IsEnabled = false;
            }
            else if (isBusy)
            {
                actionBtn.Content = captured.Download!.Status == "extracting"
                    ? "Extracting..."
                    : $"{captured.Download.Percent}%";
                actionBtn.Style = (Style)FindResource("SecondaryButton");
                actionBtn.IsEnabled = false;
            }
            else if (captured.Installed)
            {
                actionBtn.Content = "Use Model";
                actionBtn.Style = (Style)FindResource("PrimaryButton");
                actionBtn.Click += async (_, _) =>
                {
                    actionBtn.IsEnabled = false;
                    actionBtn.Content = "Loading...";
                    using var selCts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                    var (ok, detail) = await engine.SelectVoiceModelAsync(captured.Id, selCts.Token);
                    SttStatusText.Visibility = Visibility.Visible;
                    SttStatusText.Text = ok ? $"Switched Rust voice engine to {captured.Name}." : $"Failed to load model: {detail}";
                    await RefreshVoiceModelsAsync();
                };
            }
            else
            {
                actionBtn.Content = "Download";
                actionBtn.Style = (Style)FindResource("SecondaryButton");
                actionBtn.Click += async (_, _) =>
                {
                    actionBtn.IsEnabled = false;
                    actionBtn.Content = "Starting...";
                    using var dlCts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                    var started = await engine.StartVoiceModelDownloadAsync(captured.Id, dlCts.Token);
                    if (started)
                    {
                        SttStatusText.Visibility = Visibility.Visible;
                        SttStatusText.Text = $"Downloading {captured.Name} ({captured.SizeMb} MB)...";
                        await RefreshVoiceModelsAsync();
                    }
                };
            }

            Grid.SetColumn(actionBtn, 1);
            grid.Children.Add(actionBtn);
            stack.Children.Add(grid);

            if (isBusy && captured.Download is { } dl)
            {
                var barTrack = new Border
                {
                    Height = 4,
                    CornerRadius = new CornerRadius(2),
                    Background = new SolidColorBrush(System.Windows.Media.Color.FromRgb(0x20, 0x22, 0x29)),
                    Margin = new Thickness(0, 8, 0, 0),
                };
                var pct = Math.Clamp(dl.Percent, 2, 100) / 100.0;
                barTrack.Child = new Border
                {
                    HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                    Width = 420 * pct,
                    CornerRadius = new CornerRadius(2),
                    Background = BrandBrush,
                };
                stack.Children.Add(barTrack);
            }
            else if (captured.Download is { Status: "error", Error: { Length: > 0 } err })
            {
                stack.Children.Add(new TextBlock
                {
                    Text = $"Download error: {err}",
                    FontSize = 11,
                    Foreground = DangerBrush,
                    Margin = new Thickness(0, 6, 0, 0),
                    TextWrapping = TextWrapping.Wrap,
                });
            }

            row.Child = stack;
            VoiceModelsPanel.Children.Add(row);
        }

        if (anyDownloading && !pollingVoiceDownloads)
        {
            pollingVoiceDownloads = true;
            _ = Task.Run(async () =>
            {
                await Task.Delay(1200);
                pollingVoiceDownloads = false;
                await Dispatcher.InvokeAsync(async () =>
                {
                    if (PageSettings.Visibility == Visibility.Visible)
                        await RefreshVoiceModelsAsync();
                });
            });
        }
    }

    private void SaveSttSettings_Click(object sender, RoutedEventArgs e)
    {
        var tag = (PttKeyCombo.SelectedItem as ComboBoxItem)?.Tag as string ?? "RightAlt";
        engine.ProviderSettings.SaveStt(SttUrlInput.Text, SttModelInput.Text, tag);
        engine.ApplySttSettings();
        SttStatusText.Visibility = Visibility.Visible;
        SttStatusText.Text = $"Saved ✓ Hold {CardPttKeycap.Text.Replace("Hold ", "")} to dictate.";
    }

    private void SaveVoiceProfile_Click(object sender, RoutedEventArgs e)
    {
        engine.SaveVoiceProfile(new VoiceProfileData
        {
            Name = VoiceNameInput.Text.Trim(),
            Role = VoiceRoleInput.Text.Trim(),
            SignOff = VoiceSignOffInput.Text.Trim(),
            StyleRules = VoiceRulesInput.Text.Trim(),
        });
        VoiceStatusText.Text = "Saved ✓";
    }

    private void SaveLocalSettings_Click(object sender, RoutedEventArgs e)
    {
        engine.ProviderSettings.SaveLocal(LocalUrlInput.Text, LocalModelInput.Text);
        engine.ApplyProviderSettings();
        TestProviderStatus.Visibility = Visibility.Visible;
        TestProviderStatus.Foreground = BrandBrush;
        TestProviderStatus.Text = "Saved local model endpoint and model ID.";
    }

    private void ResetLocalDefaults_Click(object sender, RoutedEventArgs e)
    {
        LocalUrlInput.Text = ProviderSettings.DefaultLocalUrl;
        LocalModelInput.Text = ProviderSettings.DefaultLocalModel;
        SaveLocalSettings_Click(sender, e);
    }

    private void SaveGeminiKey_Click(object sender, RoutedEventArgs e)
    {
        var key = GeminiKeyInput.Password.Trim();
        if (string.IsNullOrWhiteSpace(key))
            return;
        engine.ProviderSettings.SaveGeminiKey(key);
        GeminiKeyInput.Clear();
        engine.ApplyProviderSettings();
    }

    private void ClearGeminiKey_Click(object sender, RoutedEventArgs e)
    {
        engine.ProviderSettings.SaveGeminiKey(null);
        GeminiKeyInput.Clear();
        engine.ApplyProviderSettings();
    }

    private void SaveGroqKey_Click(object sender, RoutedEventArgs e)
    {
        var key = GroqKeyInput.Password.Trim();
        if (string.IsNullOrWhiteSpace(key))
            return;
        engine.ProviderSettings.SaveGroqKey(key);
        GroqKeyInput.Clear();
        engine.ApplyProviderSettings();
    }

    private void ClearGroqKey_Click(object sender, RoutedEventArgs e)
    {
        engine.ProviderSettings.SaveGroqKey(null);
        GroqKeyInput.Clear();
        engine.ApplyProviderSettings();
    }

    private void TimingCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (refreshingUi || TimingCombo.SelectedIndex < 0)
            return;
        engine.UpdateSettings(() => engine.Modes.SetTiming((SuggestionTiming)TimingCombo.SelectedIndex));
    }

    private void NearbyContextCheck_Click(object sender, RoutedEventArgs e) =>
        engine.UpdateSettings(() => engine.Modes.SetNearbyContext(NearbyContextCheck.IsChecked == true));

    private void EmailActionsCheck_Click(object sender, RoutedEventArgs e) =>
        engine.UpdateSettings(() => engine.Modes.SetEmailActions(EmailActionsCheck.IsChecked == true));

    private void StartupCheck_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            StartupRegistration.SetEnabled(StartupCheck.IsChecked == true);
        }
        catch (Exception ex)
        {
            OnNoticePosted($"Could not update Windows startup setting: {ex.Message}");
            RefreshAll();
        }
    }

    private static string FormatMode(WritingMode mode) => mode switch
    {
        WritingMode.Live => "Live",
        WritingMode.ShortcutOnly => "Shortcut only",
        WritingMode.Off => "Off",
        _ => mode.ToString(),
    };

    private static SolidColorBrush Freeze(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(System.Windows.Media.Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    // ==================== NATIVE DARK TITLE BAR ====================

    private void ApplyDarkTitleBar()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
            return;

        int useDarkMode = 1;
        DwmSetWindowAttribute(hwnd, 20, ref useDarkMode, sizeof(int)); // DWMWA_USE_IMMERSIVE_DARK_MODE

        int captionColor = 0x000F0D0C; // COLORREF 0x00BBGGRR for #0C0D0F
        DwmSetWindowAttribute(hwnd, 35, ref captionColor, sizeof(int)); // DWMWA_CAPTION_COLOR

        int borderColor = 0x00272220; // COLORREF 0x00BBGGRR for #202227
        DwmSetWindowAttribute(hwnd, 34, ref borderColor, sizeof(int)); // DWMWA_BORDER_COLOR
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
}
