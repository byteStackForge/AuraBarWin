using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using AuraBarWin.App.Services;
using AuraBarWin.Core.Translation;
using AuraBarWin.Native.Services;

namespace AuraBarWin.App.Views.Translation;

public enum TranslateTriggerSource
{
    Input = 0,
    Selection = 1,
    Snip = 2,
    History = 3,
}

public partial class TranslatePopupWindow : Window
{
    private readonly AppSettingsStore _settingsStore;
    private readonly TranslationEngineHub _engineHub;
    private readonly TranslationHistoryStore _historyStore;
    private readonly ClipboardNativeService _clipboardNative;
    private readonly TtsAudioPlayer _ttsPlayer;
    private readonly Action<string?> _openSettingsAction;
    private readonly Action _triggerSnipAction;

    private readonly Dictionary<string, Border> _serviceCardHosts = [];
    private readonly Dictionary<string, bool> _cardCollapsedState = [];
    private readonly List<TranslationServiceResult> _latestResults = [];

    private CancellationTokenSource? _activeQueryCts;
    private bool _isPinned;
    private bool _inputCollapsed;
    private bool _isInitializingLanguages;
    private bool _isShowing;
    private DateTimeOffset _suppressDeactivateUntilUtc = DateTimeOffset.MinValue;
    private string _lastQueryText = string.Empty;

    public TranslatePopupWindow(
        AppSettingsStore settingsStore,
        TranslationEngineHub engineHub,
        TranslationHistoryStore historyStore,
        ClipboardNativeService clipboardNative,
        TtsAudioPlayer ttsPlayer,
        Action<string?> openSettingsAction,
        Action triggerSnipAction)
    {
        _settingsStore = settingsStore;
        _engineHub = engineHub;
        _historyStore = historyStore;
        _clipboardNative = clipboardNative;
        _ttsPlayer = ttsPlayer;
        _openSettingsAction = openSettingsAction;
        _triggerSnipAction = triggerSnipAction;

        InitializeComponent();
        UiThemeManager.ApplyWindowTheme(this, UiThemeManager.CurrentUseLightTheme);
        InitializeLanguageCombos();

        _isPinned = _settingsStore.Portable.Translation.PinWindowByDefault;
        Deactivated += OnWindowDeactivated;
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                HideAndPersistPosition();
                e.Handled = true;
            }
        };
    }

    private void InitializeLanguageCombos()
    {
        _isInitializingLanguages = true;
        try
        {
            SourceLangCombo.Items.Clear();
            TargetLangCombo.Items.Clear();
            foreach (var lang in TranslationLanguages.All)
            {
                SourceLangCombo.Items.Add(new ComboBoxItem { Tag = lang.Code, Content = lang.DisplayName });
                TargetLangCombo.Items.Add(new ComboBoxItem { Tag = lang.Code, Content = lang.DisplayName });
            }

            var cfg = _settingsStore.Portable.Translation;
            SelectComboByTag(SourceLangCombo, cfg.DefaultSourceLanguage);
            SelectComboByTag(TargetLangCombo, cfg.DefaultTargetLanguage);
        }
        finally
        {
            _isInitializingLanguages = false;
        }
    }

    public void OpenAndTranslate(string? rawText, TranslateTriggerSource trigger)
    {
        _isShowing = true;
        _suppressDeactivateUntilUtc = DateTimeOffset.UtcNow.AddMilliseconds(500);
        try
        {
            var cfg = _settingsStore.Portable.Translation;
            ApplySettingsToChrome(cfg, trigger);

            var processed = trigger is TranslateTriggerSource.Selection or TranslateTriggerSource.Snip
                ? TranslationTextProcessor.PreprocessInput(rawText, cfg.ReplaceSelectionNewlineWithSpace, cfg.StripCodeComments)
                : (rawText ?? string.Empty).Trim();

            if (!string.IsNullOrWhiteSpace(processed))
            {
                InputTextBox.Text = processed;
            }
            else if (!cfg.KeepTranslateViewState)
            {
                InputTextBox.Text = string.Empty;
                ResultsHost.Children.Clear();
                _latestResults.Clear();
            }

            var locationMode = trigger is TranslateTriggerSource.Selection or TranslateTriggerSource.Snip
                ? cfg.SelectionAndSnipWindowLocation
                : cfg.InputWindowLocation;

            if (!IsVisible)
            {
                Opacity = 0;
                Show();
            }

            UpdateLayout();
            var estHeight = ActualHeight > 120 ? ActualHeight : 340;
            WindowPositionHelper.PositionTranslationWindow(
                this,
                locationMode,
                cfg.LastTranslateWindowX,
                cfg.LastTranslateWindowY,
                cfg.CustomWindowX,
                cfg.CustomWindowY,
                cfg.ClampToCurrentMonitor,
                Width,
                estHeight);
            Opacity = Math.Clamp(cfg.WindowOpacityPercent / 100.0, 0.5, 1.0);

            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                SetForegroundWindow(hwnd);
            }

            Activate();
            if (trigger == TranslateTriggerSource.Input || string.IsNullOrWhiteSpace(processed))
            {
                _inputCollapsed = false;
                UpdateInputVisibility();
                InputTextBox.Focus();
                InputTextBox.SelectAll();
            }

            if (!string.IsNullOrWhiteSpace(processed))
            {
                _ = ExecuteTranslationAsync(processed);
            }
            else
            {
                RenderIdlePlaceholder();
            }
        }
        finally
        {
            _isShowing = false;
            _suppressDeactivateUntilUtc = DateTimeOffset.UtcNow.AddMilliseconds(450);
        }
    }

    public void OpenPendingStatus(string statusTitle, string detail)
    {
        _isShowing = true;
        _suppressDeactivateUntilUtc = DateTimeOffset.UtcNow.AddMilliseconds(600);
        try
        {
            var cfg = _settingsStore.Portable.Translation;
            ApplySettingsToChrome(cfg, TranslateTriggerSource.Snip);
            ResultsHost.Children.Clear();
            ResultsHost.Children.Add(new TextBlock
            {
                Text = statusTitle,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("PrimaryTextBrush"),
                Margin = new Thickness(6, 10, 6, 4),
            });
            ResultsHost.Children.Add(new TextBlock
            {
                Text = detail,
                FontSize = 12,
                Foreground = (Brush)FindResource("SecondaryTextBrush"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(6, 0, 6, 10),
            });

            if (!IsVisible)
            {
                Opacity = 0;
                Show();
            }

            UpdateLayout();
            WindowPositionHelper.PositionTranslationWindow(
                this,
                cfg.SelectionAndSnipWindowLocation,
                cfg.LastTranslateWindowX,
                cfg.LastTranslateWindowY,
                cfg.CustomWindowX,
                cfg.CustomWindowY,
                cfg.ClampToCurrentMonitor,
                Width,
                Math.Max(220, ActualHeight));
            Opacity = Math.Clamp(cfg.WindowOpacityPercent / 100.0, 0.5, 1.0);
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                SetForegroundWindow(hwnd);
            }

            Activate();
        }
        finally
        {
            _isShowing = false;
            _suppressDeactivateUntilUtc = DateTimeOffset.UtcNow.AddMilliseconds(500);
        }
    }

    public void ShowStatusError(string title, string detail, bool offerOcrSettings)
    {
        _suppressDeactivateUntilUtc = DateTimeOffset.UtcNow.AddMilliseconds(450);
        ResultsHost.Children.Clear();
        var panel = new StackPanel { Margin = new Thickness(6, 8, 6, 8) };
        panel.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(239, 68, 68)),
            Margin = new Thickness(0, 0, 0, 4),
        });
        panel.Children.Add(new TextBlock
        {
            Text = detail,
            FontSize = 12,
            Foreground = (Brush)FindResource("SecondaryTextBrush"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8),
        });

        var actions = new WrapPanel();
        var retryBtn = new Button
        {
            Content = "重新截图",
            FontSize = 11.5,
            Padding = new Thickness(9, 3, 9, 3),
            Margin = new Thickness(0, 0, 6, 0),
            Style = (Style)FindResource("PrimaryPillButtonStyle"),
        };
        retryBtn.Click += (_, _) =>
        {
            Hide();
            _triggerSnipAction();
        };
        actions.Children.Add(retryBtn);

        if (offerOcrSettings)
        {
            var ocrCfgBtn = new Button
            {
                Content = "配置 OCR 服务",
                FontSize = 11.5,
                Padding = new Thickness(9, 3, 9, 3),
                Style = (Style)FindResource("SecondaryPillButtonStyle"),
            };
            ocrCfgBtn.Click += (_, _) =>
            {
                if (!_isPinned) HideAndPersistPosition();
                _openSettingsAction("ocr");
            };
            actions.Children.Add(ocrCfgBtn);
        }

        panel.Children.Add(actions);
        ResultsHost.Children.Add(panel);
    }

    public void HideAndPersistPosition()
    {
        if (!IsVisible)
        {
            return;
        }

        _activeQueryCts?.Cancel();
        var savedLeft = Left;
        var savedTop = Top;
        var savedWidth = (int)Math.Round(ActualWidth);
        Hide();

        _settingsStore.UpdatePortable(current => current with
        {
            Translation = current.Translation with
            {
                LastTranslateWindowX = savedLeft,
                LastTranslateWindowY = savedTop,
                WindowWidthPx = Math.Clamp(savedWidth, 320, 760),
            },
        });
    }

    private void ApplySettingsToChrome(TranslationSettings cfg, TranslateTriggerSource trigger)
    {
        UiThemeManager.ApplyWindowTheme(this, UiThemeManager.CurrentUseLightTheme);
        Width = Math.Clamp(cfg.WindowWidthPx, 320, 760);
        InputTextBox.MaxHeight = Math.Clamp(cfg.InputBoxMaxHeightPx, 80, 420);
        InputTextBox.FontSize = Math.Clamp(cfg.FontSize, 11, 22);

        var screenHeight = WindowPositionHelper.GetCurrentScreenWorkHeightDip(this);
        var maxWindowHeight = Math.Max(300, screenHeight * Math.Clamp(cfg.MaxScreenHeightPercent, 40, 95) / 100.0);
        MaxHeight = maxWindowHeight;
        ResultsScrollViewer.MaxHeight = Math.Max(180, maxWindowHeight - 210);

        LanguageBar.Visibility = cfg.HideLanguageSwitchBar ? Visibility.Collapsed : Visibility.Visible;
        ToggleInputBtn.Visibility = cfg.ShowInputBoxCollapseButton ? Visibility.Visible : Visibility.Collapsed;

        _inputCollapsed = cfg.InputBoxBehavior switch
        {
            TranslationInputBoxBehavior.AlwaysCollapse => trigger != TranslateTriggerSource.Input,
            TranslationInputBoxBehavior.CollapseOnSelectionOrSnip => trigger is TranslateTriggerSource.Selection or TranslateTriggerSource.Snip,
            _ => false,
        };
        UpdateInputVisibility();
        UpdatePinAndFavoriteButtons();
    }

    private void UpdateInputVisibility()
    {
        InputContainer.Visibility = _inputCollapsed ? Visibility.Collapsed : Visibility.Visible;
        ToggleInputBtn.Content = _inputCollapsed ? "▼" : "▲";
    }

    private void UpdatePinAndFavoriteButtons()
    {
        PinBtn.Foreground = _isPinned
            ? (Brush)FindResource("AccentBlueBrush")
            : (Brush)FindResource("PrimaryTextBrush");

        var isFav = !string.IsNullOrWhiteSpace(_lastQueryText) &&
                    _settingsStore.Portable.Translation.Favorites.Any(f =>
                        string.Equals(f.QueryText, _lastQueryText, StringComparison.OrdinalIgnoreCase));
        FavoriteBtn.Content = isFav ? "★" : "☆";
        FavoriteBtn.Foreground = isFav
            ? new SolidColorBrush(Color.FromRgb(245, 158, 11))
            : (Brush)FindResource("PrimaryTextBrush");
    }

    private void RenderIdlePlaceholder()
    {
        if (ResultsHost.Children.Count > 0)
        {
            return;
        }

        ResultsHost.Children.Add(new TextBlock
        {
            Text = "输入要翻译的文字后按 Enter，或使用全局快捷键划词 / 截图翻译。",
            FontSize = 12,
            Foreground = (Brush)FindResource("MutedTextBrush"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(6, 12, 6, 12),
        });
    }

    private async Task ExecuteTranslationAsync(string queryText)
    {
        _activeQueryCts?.Cancel();
        _activeQueryCts?.Dispose();
        var cts = new CancellationTokenSource();
        _activeQueryCts = cts;

        _lastQueryText = queryText;
        _latestResults.Clear();
        _serviceCardHosts.Clear();
        ResultsHost.Children.Clear();
        UpdatePinAndFavoriteButtons();

        var cfg = _settingsStore.Portable.Translation;
        var fromCode = SelectedTag(SourceLangCombo) ?? cfg.DefaultSourceLanguage;
        var toCode = SelectedTag(TargetLangCombo) ?? cfg.DefaultTargetLanguage;
        var (resolvedSource, resolvedTarget) = TranslationTextProcessor.ResolveLanguagePair(
            queryText,
            fromCode,
            toCode,
            cfg.PrimaryLanguage,
            cfg.SecondaryLanguage);

        DetectedLangText.Text = $"{TranslationLanguages.Find(resolvedSource).DisplayName} → {TranslationLanguages.Find(resolvedTarget).DisplayName}";

        var enabledServices = cfg.Services.Where(svc => svc.Enabled).ToList();
        if (enabledServices.Count == 0)
        {
            ResultsHost.Children.Add(new TextBlock
            {
                Text = "尚未启用任何翻译服务，请点击右上角 ⚙ 添加并勾选翻译服务。",
                FontSize = 12.5,
                Foreground = (Brush)FindResource("EditionBadgeFgBrush"),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(6, 10, 6, 10),
            });
            return;
        }

        var tasks = new List<Task<TranslationServiceResult>>(enabledServices.Count);
        foreach (var svc in enabledServices)
        {
            var card = CreateLoadingCard(svc);
            _serviceCardHosts[svc.Id] = card;
            ResultsHost.Children.Add(card);
            tasks.Add(RunServiceAndUpdateCardAsync(svc, queryText, fromCode, toCode, cfg, cts.Token));
        }

        try
        {
            var completed = await Task.WhenAll(tasks);
            if (cts.IsCancellationRequested)
            {
                return;
            }

            _latestResults.AddRange(completed);
            var firstSuccess = completed.FirstOrDefault(r => r.Success && !string.IsNullOrWhiteSpace(r.JoinedText));
            if (cfg.AutoCopyFirstTranslateResult && firstSuccess is not null)
            {
                _clipboardNative.WritePlainTextSilent(firstSuccess.JoinedText);
            }

            if (cfg.EnableHistory && completed.Any(r => r.Success))
            {
                _historyStore.Record(new TranslationHistoryRecord
                {
                    QueryText = queryText,
                    SourceLanguage = resolvedSource,
                    TargetLanguage = resolvedTarget,
                    CreatedAtUtc = DateTimeOffset.UtcNow,
                    Results = completed.ToList(),
                }, cfg.HistoryLimit);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task<TranslationServiceResult> RunServiceAndUpdateCardAsync(
        TranslationServiceConfig svc,
        string queryText,
        string fromCode,
        string toCode,
        TranslationSettings cfg,
        CancellationToken ct)
    {
        var result = await _engineHub.TranslateSingleAsync(
            svc,
            queryText,
            fromCode,
            toCode,
            cfg.PrimaryLanguage,
            cfg.SecondaryLanguage,
            ct);

        if (!ct.IsCancellationRequested)
        {
            await Dispatcher.InvokeAsync(() =>
            {
                if (_serviceCardHosts.TryGetValue(svc.Id, out var card))
                {
                    PopulateServiceCard(card, svc, result, cfg);
                }
            });
        }

        return result;
    }

    private Border CreateLoadingCard(TranslationServiceConfig svc)
    {
        var card = new Border
        {
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Background = (Brush)FindResource("InputBackgroundBrush"),
            BorderBrush = (Brush)FindResource("CardBorderBrush"),
            Margin = new Thickness(0, 0, 0, 8),
            Padding = new Thickness(10, 8, 10, 8),
        };

        var stack = new StackPanel();
        stack.Children.Add(new TextBlock
        {
            Text = $"● {svc.Name}  ·  翻译中...",
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource("SecondaryTextBrush"),
        });
        card.Child = stack;
        return card;
    }

    private void PopulateServiceCard(Border card, TranslationServiceConfig svc, TranslationServiceResult result, TranslationSettings cfg)
    {
        var collapsed = _cardCollapsedState.TryGetValue(svc.Id, out var saved) ? saved : svc.CollapsedByDefault;
        var container = new StackPanel();

        // 卡片标题行
        var header = new DockPanel { Cursor = Cursors.Hand };
        var rightInfo = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(rightInfo, Dock.Right);
        rightInfo.Children.Add(new TextBlock
        {
            Text = $"{result.ElapsedMs}ms",
            FontSize = 10,
            Foreground = (Brush)FindResource("MutedTextBrush"),
            Margin = new Thickness(0, 0, 6, 0),
            VerticalAlignment = VerticalAlignment.Center,
        });
        var arrow = new TextBlock
        {
            Text = collapsed ? "▸" : "▾",
            FontSize = 11,
            Foreground = (Brush)FindResource("MutedTextBrush"),
            VerticalAlignment = VerticalAlignment.Center,
        };
        rightInfo.Children.Add(arrow);
        header.Children.Add(rightInfo);

        var leftTitle = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        leftTitle.Children.Add(new Border
        {
            Width = 7,
            Height = 7,
            CornerRadius = new CornerRadius(4),
            Background = result.Success
                ? (Brush)FindResource("AccentGreenBrush")
                : new SolidColorBrush(Color.FromRgb(239, 68, 68)),
            Margin = new Thickness(0, 0, 6, 0),
            VerticalAlignment = VerticalAlignment.Center,
        });
        leftTitle.Children.Add(new TextBlock
        {
            Text = svc.Name,
            FontSize = 12,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource("SecondaryTextBrush"),
        });
        header.Children.Add(leftTitle);
        container.Children.Add(header);

        var body = new StackPanel
        {
            Margin = new Thickness(0, 7, 0, 0),
            Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible,
        };

        header.MouseLeftButtonUp += (_, _) =>
        {
            var next = body.Visibility == Visibility.Visible;
            _cardCollapsedState[svc.Id] = next;
            body.Visibility = next ? Visibility.Collapsed : Visibility.Visible;
            arrow.Text = next ? "▸" : "▾";
        };

        if (!result.Success)
        {
            body.Children.Add(new TextBlock
            {
                Text = result.ErrorMessage ?? "翻译失败",
                FontSize = 12,
                Foreground = new SolidColorBrush(Color.FromRgb(239, 68, 68)),
                TextWrapping = TextWrapping.Wrap,
            });
        }
        else
        {
            var fontSize = Math.Clamp(cfg.FontSize, 11, 22);

            // 1. 词典级排版（音标 + 词性释义 + 词形变化）
            if (result.Dictionary is { } dict)
            {
                if (dict.Phonetics.Count > 0)
                {
                    var phonePanel = new WrapPanel { Margin = new Thickness(0, 0, 0, 6) };
                    foreach (var ph in dict.Phonetics)
                    {
                        var phoneBtn = new Button
                        {
                            Content = $"🔊 {ph.Label} {ph.Symbol}",
                            FontSize = 11.5,
                            Padding = new Thickness(7, 2, 7, 2),
                            Margin = new Thickness(0, 0, 6, 4),
                            Style = (Style)FindResource("SecondaryPillButtonStyle"),
                        };
                        phoneBtn.Click += (_, _) => _ttsPlayer.Speak(dict.Word, result.DetectedFromLanguage, ph.AudioUrl);
                        phonePanel.Children.Add(phoneBtn);
                    }

                    body.Children.Add(phonePanel);
                }

                foreach (var part in dict.Parts)
                {
                    var row = new DockPanel { Margin = new Thickness(0, 0, 0, 3) };
                    if (!string.IsNullOrWhiteSpace(part.PartOfSpeech))
                    {
                        var posTag = new TextBlock
                        {
                            Text = part.PartOfSpeech,
                            FontSize = fontSize - 1,
                            FontWeight = FontWeights.SemiBold,
                            Foreground = (Brush)FindResource("AccentBlueBrush"),
                            MinWidth = 34,
                            Margin = new Thickness(0, 0, 6, 0),
                        };
                        DockPanel.SetDock(posTag, Dock.Left);
                        row.Children.Add(posTag);
                    }

                    row.Children.Add(CreateSelectableText(string.Join("；", part.Meanings), fontSize));
                    body.Children.Add(row);
                }

                if (dict.Exchanges.Count > 0)
                {
                    var exchangeSummary = string.Join("  ·  ", dict.Exchanges.Select(ex => $"{ex.Label}: {string.Join("/", ex.Words)}"));
                    body.Children.Add(new TextBlock
                    {
                        Text = exchangeSummary,
                        FontSize = 11,
                        Foreground = (Brush)FindResource("SecondaryTextBrush"),
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 4, 0, 2),
                    });
                }

                if (dict.RelatedPhrases.Count > 0)
                {
                    body.Children.Add(new Border
                    {
                        Height = 1,
                        Background = (Brush)FindResource("DividerBrush"),
                        Margin = new Thickness(0, 5, 0, 5),
                    });
                    foreach (var phrase in dict.RelatedPhrases)
                    {
                        body.Children.Add(new TextBlock
                        {
                            Text = $"• {phrase}",
                            FontSize = 11.5,
                            Foreground = (Brush)FindResource("SecondaryTextBrush"),
                            TextWrapping = TextWrapping.Wrap,
                            Margin = new Thickness(0, 0, 0, 2),
                        });
                    }
                }
            }

            // 2. 段落译文（支持自由划选）
            if (!string.IsNullOrWhiteSpace(result.JoinedText) &&
                (result.Dictionary is null || result.Dictionary.Parts.Count == 0 || result.Paragraphs.Count > 1))
            {
                body.Children.Add(CreateSelectableText(result.JoinedText, fontSize));
            }

            // 3. 底部操作栏（复制 / 朗读 / 英文一键驼峰 & 蛇形）
            var primaryCopyText = !string.IsNullOrWhiteSpace(result.JoinedText)
                ? result.JoinedText
                : (result.Dictionary?.Parts.FirstOrDefault()?.Meanings.FirstOrDefault() ?? string.Empty);

            var actions = new WrapPanel { Margin = new Thickness(0, 7, 0, 0) };
            var copyBtn = MakeSmallActionButton("复制", () => _clipboardNative.WritePlainTextSilent(primaryCopyText));
            var speakBtn = MakeSmallActionButton("🔊 朗读", () => _ttsPlayer.Speak(primaryCopyText, result.TargetLanguage));
            actions.Children.Add(copyBtn);
            actions.Children.Add(speakBtn);

            if (TranslationTextProcessor.IsLikelyEnglish(primaryCopyText))
            {
                if (cfg.ShowCamelCaseButtonForEnglish)
                {
                    var camel = TranslationTextProcessor.ToCamelCase(primaryCopyText);
                    if (!string.IsNullOrWhiteSpace(camel))
                    {
                        actions.Children.Add(MakeSmallActionButton("小驼峰", () => _clipboardNative.WritePlainTextSilent(camel), $"复制 {camel}"));
                    }
                }

                if (cfg.ShowSnakeCaseButtonForEnglish)
                {
                    var snake = TranslationTextProcessor.ToSnakeCase(primaryCopyText);
                    if (!string.IsNullOrWhiteSpace(snake))
                    {
                        actions.Children.Add(MakeSmallActionButton("蛇形", () => _clipboardNative.WritePlainTextSilent(snake), $"复制 {snake}"));
                    }
                }

                if (cfg.ShowPascalCaseButtonForEnglish)
                {
                    var pascal = TranslationTextProcessor.ToPascalCase(primaryCopyText);
                    if (!string.IsNullOrWhiteSpace(pascal))
                    {
                        actions.Children.Add(MakeSmallActionButton("大驼峰", () => _clipboardNative.WritePlainTextSilent(pascal), $"复制 {pascal}"));
                    }
                }
            }

            body.Children.Add(actions);
        }

        container.Children.Add(body);
        card.Child = container;
    }

    private TextBox CreateSelectableText(string text, double fontSize)
    {
        return new TextBox
        {
            Text = text,
            IsReadOnly = true,
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            Padding = new Thickness(0),
            FontSize = fontSize,
            TextWrapping = TextWrapping.Wrap,
            Foreground = (Brush)FindResource("PrimaryTextBrush"),
        };
    }

    private Button MakeSmallActionButton(string label, Action action, string? tooltip = null)
    {
        var btn = new Button
        {
            Content = label,
            FontSize = 10.5,
            Padding = new Thickness(7, 2, 7, 2),
            Margin = new Thickness(0, 0, 5, 3),
            ToolTip = tooltip,
            Style = (Style)FindResource("SecondaryPillButtonStyle"),
        };
        btn.Click += (_, _) =>
        {
            action();
            var original = btn.Content;
            btn.Content = "✓";
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(850) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                btn.Content = original;
            };
            timer.Start();
        };
        return btn;
    }

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        if (DateTimeOffset.UtcNow < _suppressDeactivateUntilUtc)
        {
            return;
        }

        if (!_isShowing && !_isPinned && _settingsStore.Portable.Translation.CloseOnDeactivateWhenUnpinned && IsVisible)
        {
            HideAndPersistPosition();
        }
    }

    private void TopBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            try { DragMove(); } catch { }
        }
    }

    private void InputTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers != ModifierKeys.Shift)
        {
            var text = InputTextBox.Text.Trim();
            if (!string.IsNullOrWhiteSpace(text))
            {
                _ = ExecuteTranslationAsync(text);
            }

            e.Handled = true;
        }
    }

    private void TranslateNowBtn_Click(object sender, RoutedEventArgs e)
    {
        var text = InputTextBox.Text.Trim();
        if (!string.IsNullOrWhiteSpace(text))
        {
            _ = ExecuteTranslationAsync(text);
        }
    }

    private void CleanNewlinesBtn_Click(object sender, RoutedEventArgs e)
    {
        var cleaned = TranslationTextProcessor.PreprocessInput(InputTextBox.Text, replaceNewlinesWithSpace: true, stripCodeComments: false);
        InputTextBox.Text = cleaned;
        if (!string.IsNullOrWhiteSpace(cleaned))
        {
            _ = ExecuteTranslationAsync(cleaned);
        }
    }

    private void SpeakInputBtn_Click(object sender, RoutedEventArgs e)
    {
        var text = InputTextBox.Text.Trim();
        if (!string.IsNullOrWhiteSpace(text))
        {
            _ttsPlayer.Speak(text, TranslationTextProcessor.DetectLanguage(text));
        }
    }

    private void ClearInputBtn_Click(object sender, RoutedEventArgs e)
    {
        InputTextBox.Text = string.Empty;
        ResultsHost.Children.Clear();
        RenderIdlePlaceholder();
        InputTextBox.Focus();
    }

    private void LanguageCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isInitializingLanguages)
        {
            return;
        }

        var text = InputTextBox.Text.Trim();
        if (!string.IsNullOrWhiteSpace(text))
        {
            _ = ExecuteTranslationAsync(text);
        }
    }

    private void SwapLanguagesBtn_Click(object sender, RoutedEventArgs e)
    {
        _isInitializingLanguages = true;
        try
        {
            var from = SelectedTag(SourceLangCombo) ?? "auto";
            var to = SelectedTag(TargetLangCombo) ?? "auto";
            SelectComboByTag(SourceLangCombo, to);
            SelectComboByTag(TargetLangCombo, from);
        }
        finally
        {
            _isInitializingLanguages = false;
        }

        var text = InputTextBox.Text.Trim();
        if (!string.IsNullOrWhiteSpace(text))
        {
            _ = ExecuteTranslationAsync(text);
        }
    }

    private void PinBtn_Click(object sender, RoutedEventArgs e)
    {
        _isPinned = !_isPinned;
        UpdatePinAndFavoriteButtons();
    }

    private void ToggleInputBtn_Click(object sender, RoutedEventArgs e)
    {
        _inputCollapsed = !_inputCollapsed;
        UpdateInputVisibility();
    }

    private void FavoriteBtn_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_lastQueryText))
        {
            return;
        }

        _settingsStore.UpdatePortable(current =>
        {
            var favs = current.Translation.Favorites.ToList();
            var existing = favs.FindIndex(item => string.Equals(item.QueryText, _lastQueryText, StringComparison.OrdinalIgnoreCase));
            if (existing >= 0)
            {
                favs.RemoveAt(existing);
            }
            else
            {
                var first = _latestResults.FirstOrDefault(r => r.Success);
                favs.Insert(0, new TranslationFavoriteRecord
                {
                    QueryText = _lastQueryText,
                    PrimaryResultText = first?.JoinedText ?? string.Empty,
                    SourceLanguage = first?.DetectedFromLanguage ?? "auto",
                    TargetLanguage = first?.TargetLanguage ?? "zh-Hans",
                    FavoritedAtUtc = DateTimeOffset.UtcNow,
                });
            }

            return current with { Translation = current.Translation with { Favorites = favs } };
        });
        UpdatePinAndFavoriteButtons();
    }

    private void HistoryBtn_Click(object sender, RoutedEventArgs e)
    {
        if (!_isPinned) HideAndPersistPosition();
        _openSettingsAction("history");
    }

    private void SettingsBtn_Click(object sender, RoutedEventArgs e)
    {
        if (!_isPinned) HideAndPersistPosition();
        _openSettingsAction(null);
    }

    private void SnipBtn_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        _triggerSnipAction();
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e) => HideAndPersistPosition();

    private static void SelectComboByTag(ComboBox combo, string? tag)
    {
        foreach (var item in combo.Items)
        {
            if (item is ComboBoxItem ci && string.Equals(ci.Tag as string, tag, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedItem = ci;
                return;
            }
        }

        if (combo.Items.Count > 0)
        {
            combo.SelectedIndex = 0;
        }
    }

    private static string? SelectedTag(ComboBox combo) => (combo.SelectedItem as ComboBoxItem)?.Tag as string;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
}
