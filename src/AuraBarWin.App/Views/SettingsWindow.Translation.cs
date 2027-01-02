using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AuraBarWin.Core.Brightness;
using AuraBarWin.Core.Translation;
using AuraBarWin.Native.Services;

namespace AuraBarWin.App.Views;

public partial class SettingsWindow
{
    private string _translationSubTab = "services";
    private string? _selectedTranslationServiceId;
    private string? _selectedOcrServiceId;

    public void NavigateToTranslationSubTab(string subTab)
    {
        _translationSubTab = subTab;
        NavigateToExternal("Translation");
        RenderTranslationSubTabs();
        RenderTranslationSubPage();
        SyncTranslationControls();
    }

    private UIElement BuildTranslationPage()
    {
        var page = CreatePage();

        var toolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        var openTransBtn = CreateButton("打开翻译弹窗", (_, _) => _openInputTranslate(), primary: true);
        openTransBtn.Margin = new Thickness(0, 0, 8, 4);
        var snipTransBtn = CreateButton("截图翻译", (_, _) => _triggerSnipTranslate());
        snipTransBtn.Margin = new Thickness(0, 0, 8, 4);
        var snipOcrBtn = CreateButton("截图 OCR", (_, _) => _triggerSnipOcr());
        snipOcrBtn.Margin = new Thickness(0, 0, 0, 4);
        toolbar.Children.Add(openTransBtn);
        toolbar.Children.Add(snipTransBtn);
        toolbar.Children.Add(snipOcrBtn);

        page.Children.Add(CreateCard(
            CreateToggleRow("trans.enabled", "启用翻译与 OCR（Bob 风格）", "支持划词翻译（同进程防污染剪贴板）、截图翻译、输入翻译、多引擎并发词典卡片与 Windows 离线 OCR；服务配置与收藏均支持 JSON 导入导出。", (_, _) => ApplyTranslationSettings()),
            CreateDivider(),
            toolbar,
            Register("trans.subtabs.host", new WrapPanel())));

        page.Children.Add(Register("trans.subpage.host", new StackPanel()));
        RenderTranslationSubTabs();
        RenderTranslationSubPage();
        return page;
    }

    private void RenderTranslationSubTabs()
    {
        if (!_controls.TryGetValue("trans.subtabs.host", out var hostEl) || hostEl is not WrapPanel host)
        {
            return;
        }

        host.Children.Clear();
        var tabs = new (string Id, string Label)[]
        {
            ("services", "🌐 翻译服务"),
            ("general", "⚙ 翻译通用与弹窗"),
            ("ocr", "📷 OCR 文本识别"),
            ("history", "★ 收藏与历史"),
        };

        foreach (var (id, label) in tabs)
        {
            var active = string.Equals(_translationSubTab, id, StringComparison.Ordinal);
            var btn = CreateButton(label, (_, _) =>
            {
                _translationSubTab = id;
                RenderTranslationSubTabs();
                RenderTranslationSubPage();
                SyncTranslationControls();
            }, primary: active);
            btn.Margin = new Thickness(0, 0, 8, 4);
            host.Children.Add(btn);
        }
    }

    private void RenderTranslationSubPage()
    {
        if (!_controls.TryGetValue("trans.subpage.host", out var hostEl) || hostEl is not StackPanel host)
        {
            return;
        }

        host.Children.Clear();
        switch (_translationSubTab)
        {
            case "general":
                BuildTranslationGeneralTab(host);
                break;
            case "ocr":
                BuildTranslationOcrTab(host);
                break;
            case "history":
                BuildTranslationHistoryTab(host);
                break;
            default:
                BuildTranslationServicesTab(host);
                break;
        }
    }

    private void BuildTranslationServicesTab(StackPanel host)
    {
        var cfg = _store.Portable.Translation;
        if (string.IsNullOrEmpty(_selectedTranslationServiceId) || cfg.Services.All(s => s.Id != _selectedTranslationServiceId))
        {
            _selectedTranslationServiceId = cfg.Services.FirstOrDefault()?.Id;
        }

        var split = new Grid();
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(240) });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var listPanel = new StackPanel();
        listPanel.Children.Add(new TextBlock { Text = "已配置翻译源（勾选并发）", FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });

        for (var idx = 0; idx < cfg.Services.Count; idx++)
        {
            var svc = cfg.Services[idx];
            var currentIdx = idx;
            var isSelected = svc.Id == _selectedTranslationServiceId;
            var row = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 7, 6, 7),
                Margin = new Thickness(0, 0, 0, 5),
                BorderThickness = new Thickness(1),
                Background = isSelected ? (Brush)FindResource("AccentBlueSoftBrush") : (Brush)FindResource("InputBackgroundBrush"),
                BorderBrush = isSelected ? (Brush)FindResource("AccentBlueBrush") : (Brush)FindResource("CardBorderBrush"),
                Cursor = Cursors.Hand,
            };

            var dp = new DockPanel();
            var movePanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(movePanel, Dock.Right);
            if (currentIdx > 0)
            {
                var upBtn = new Button { Content = "↑", Width = 20, Height = 20, Padding = new Thickness(0), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Cursor = Cursors.Hand };
                upBtn.Click += (_, e) => { e.Handled = true; MoveTranslationService(currentIdx, currentIdx - 1); };
                movePanel.Children.Add(upBtn);
            }

            if (currentIdx < cfg.Services.Count - 1)
            {
                var downBtn = new Button { Content = "↓", Width = 20, Height = 20, Padding = new Thickness(0), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Cursor = Cursors.Hand };
                downBtn.Click += (_, e) => { e.Handled = true; MoveTranslationService(currentIdx, currentIdx + 1); };
                movePanel.Children.Add(downBtn);
            }

            dp.Children.Add(movePanel);

            var check = new CheckBox { IsChecked = svc.Enabled, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            check.Click += (_, e) =>
            {
                e.Handled = true;
                UpdateTranslationService(svc.Id, item => item with { Enabled = check.IsChecked == true });
            };
            DockPanel.SetDock(check, Dock.Left);
            dp.Children.Add(check);

            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(new TextBlock { Text = svc.Name, FontSize = 12, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            info.Children.Add(new TextBlock { Text = FormatProviderLabel(svc.Kind), FontSize = 10, Foreground = (Brush)FindResource("MutedTextBrush") });
            dp.Children.Add(info);

            row.Child = dp;
            row.MouseLeftButtonUp += (_, _) =>
            {
                _selectedTranslationServiceId = svc.Id;
                RenderTranslationSubPage();
            };
            listPanel.Children.Add(row);
        }

        listPanel.Children.Add(CreateDivider());
        var addProviderCombo = new ComboBox { Height = 28, Margin = new Thickness(0, 4, 0, 6) };
        foreach (TranslationProviderKind kind in Enum.GetValues<TranslationProviderKind>())
        {
            addProviderCombo.Items.Add(new ComboBoxItem { Tag = kind.ToString(), Content = FormatProviderLabel(kind) });
        }

        addProviderCombo.SelectedIndex = 0;
        var addSvcBtn = CreateButton("+ 添加翻译服务", (_, _) =>
        {
            if (SelectedTag(addProviderCombo) is { } tag && Enum.TryParse<TranslationProviderKind>(tag, out var kind))
            {
                var created = CreateTemplateService(kind);
                _store.UpdatePortable(c =>
                {
                    var list = c.Translation.Services.ToList();
                    list.Add(created);
                    return c with { Translation = c.Translation with { Services = list } };
                });
                _selectedTranslationServiceId = created.Id;
                RenderTranslationSubPage();
            }
        }, primary: true);
        listPanel.Children.Add(addProviderCombo);
        listPanel.Children.Add(addSvcBtn);

        var leftCard = CreateCard(listPanel);
        Grid.SetColumn(leftCard, 0);
        split.Children.Add(leftCard);

        var selected = cfg.Services.FirstOrDefault(s => s.Id == _selectedTranslationServiceId);
        var detailStack = new StackPanel();
        if (selected is null)
        {
            detailStack.Children.Add(CreateNote("请在左侧选择或添加一个翻译服务。"));
        }
        else
        {
            detailStack.Children.Add(CreateSectionMiniHeader("🌐", "#007AFF", $"{selected.Name} · {FormatProviderLabel(selected.Kind)}"));
            var nameBox = new TextBox { Text = selected.Name };
            var apiKeyBox = new TextBox { Text = selected.ApiKey };
            var apiSecretBox = new TextBox { Text = selected.ApiSecret };
            var endpointBox = new TextBox { Text = selected.EndpointUrl };
            var modelBox = new TextBox { Text = selected.ModelName };
            var promptBox = new TextBox { Text = selected.CustomSystemPrompt, AcceptsReturn = true, Height = 64, TextWrapping = TextWrapping.Wrap, VerticalContentAlignment = VerticalAlignment.Top };
            var timeoutBox = new TextBox { Text = selected.TimeoutSeconds.ToString(), Width = 80, HorizontalAlignment = HorizontalAlignment.Left };
            var collapseCheck = new CheckBox { Content = "翻译结果默认折叠此卡片", IsChecked = selected.CollapsedByDefault, Margin = new Thickness(0, 6, 0, 8) };
            var testResultText = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Foreground = (Brush)FindResource("SecondaryTextBrush") };

            void AddLabeledField(string label, FrameworkElement field)
            {
                detailStack.Children.Add(new TextBlock { Text = label, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("SecondaryTextBrush"), Margin = new Thickness(0, 6, 0, 3) });
                detailStack.Children.Add(field);
            }

            AddLabeledField("显示名称", nameBox);

            if (selected.Kind is TranslationProviderKind.YoudaoApi or TranslationProviderKind.BaiduApi or TranslationProviderKind.TencentApi)
            {
                AddLabeledField(selected.Kind == TranslationProviderKind.TencentApi ? "SecretId" : "App ID / AppKey", apiKeyBox);
                AddLabeledField(selected.Kind == TranslationProviderKind.TencentApi ? "SecretKey" : "应用密钥 (Secret)", apiSecretBox);
            }
            else if (selected.Kind is TranslationProviderKind.DeepLApi or TranslationProviderKind.OpenAiCompatible or TranslationProviderKind.CustomHttp)
            {
                AddLabeledField("API Key / Token", apiKeyBox);
                AddLabeledField("接口地址 (Endpoint URL)", endpointBox);
            }
            else if (selected.Kind == TranslationProviderKind.GoogleFree)
            {
                AddLabeledField("接口域名（可替换为自定义镜像地址）", endpointBox);
            }

            if (selected.Kind == TranslationProviderKind.OpenAiCompatible)
            {
                AddLabeledField("模型名称（如 deepseek-chat / gpt-4o-mini / qwen2.5）", modelBox);
                AddLabeledField("自定义 System Prompt", promptBox);
            }

            AddLabeledField("超时时间（秒）", timeoutBox);
            detailStack.Children.Add(collapseCheck);

            TranslationServiceConfig CaptureEdited() => selected with
            {
                Name = string.IsNullOrWhiteSpace(nameBox.Text) ? selected.Name : nameBox.Text.Trim(),
                ApiKey = apiKeyBox.Text.Trim(),
                ApiSecret = apiSecretBox.Text.Trim(),
                EndpointUrl = endpointBox.Text.Trim(),
                ModelName = modelBox.Text.Trim(),
                CustomSystemPrompt = promptBox.Text.Trim(),
                TimeoutSeconds = int.TryParse(timeoutBox.Text, out var sec) ? Math.Clamp(sec, 3, 60) : selected.TimeoutSeconds,
                CollapsedByDefault = collapseCheck.IsChecked == true,
            };

            var btnRow = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            var saveBtn = CreateButton("保存服务配置", (_, _) =>
            {
                var edited = CaptureEdited();
                UpdateTranslationService(selected.Id, _ => edited);
                testResultText.Text = "✓ 已保存配置（随 JSON 配置文件同步导出）。";
                testResultText.Foreground = (Brush)FindResource("AccentGreenBrush");
                RenderTranslationSubPage();
            }, primary: true);
            saveBtn.Margin = new Thickness(0, 0, 8, 4);

            var testBtn = CreateButton("测试连通性", async (_, _) =>
            {
                var edited = CaptureEdited();
                UpdateTranslationService(selected.Id, _ => edited);
                testResultText.Text = "正在测试翻译 “hello world” ...";
                testResultText.Foreground = (Brush)FindResource("SecondaryTextBrush");
                var res = await _translationEngineHub.TestServiceAsync(edited);
                if (res.Success)
                {
                    testResultText.Text = $"✓ 测试成功 ({res.ElapsedMs}ms)：{res.JoinedText}";
                    testResultText.Foreground = (Brush)FindResource("AccentGreenBrush");
                }
                else
                {
                    testResultText.Text = $"✕ 测试失败 ({res.ElapsedMs}ms)：{res.ErrorMessage}";
                    testResultText.Foreground = new SolidColorBrush(Color.FromRgb(239, 68, 68));
                }
            });
            testBtn.Margin = new Thickness(0, 0, 8, 4);

            var deleteBtn = CreateButton("删除此服务", (_, _) =>
            {
                _store.UpdatePortable(c => c with
                {
                    Translation = c.Translation with { Services = c.Translation.Services.Where(s => s.Id != selected.Id).ToList() },
                });
                _selectedTranslationServiceId = null;
                RenderTranslationSubPage();
            });
            btnRow.Children.Add(saveBtn);
            btnRow.Children.Add(testBtn);
            btnRow.Children.Add(deleteBtn);
            detailStack.Children.Add(btnRow);
            detailStack.Children.Add(testResultText);
        }

        var rightCard = CreateCard(detailStack);
        Grid.SetColumn(rightCard, 2);
        split.Children.Add(rightCard);
        host.Children.Add(split);
    }

    private void BuildTranslationGeneralTab(StackPanel host)
    {
        var cfg = _store.Portable.Translation;
        var langOptions = TranslationLanguages.All.Select(l => (l.Code, l.DisplayName)).ToList();
        var locationOptions = new (string Tag, string Text)[]
        {
            ("LastClosed", "上次关闭的位置"),
            ("NearMouseCursor", "跟随鼠标光标附近"),
            ("ScreenCenter", "当前屏幕居中"),
            ("ScreenTopRight", "屏幕右上角"),
            ("ScreenBottomRight", "屏幕右下角"),
            ("CustomCoordinates", "自定义固定坐标 (X, Y)"),
        };

        host.Children.Add(CreateCard(
            CreateSectionMiniHeader("⌨", "#007AFF", "全局快捷键"),
            CreateHotkeyTextRow("trans.hk.selection", "划词翻译快捷键", "选中任意软件中的文字后按下，无痕取词并翻译，默认 Alt+D。", cfg.SelectionTranslateHotkey, () => ApplyTranslationSettings()),
            CreateHotkeyTextRow("trans.hk.snip", "截图翻译快捷键", "框选屏幕区域进行 OCR 识别并立即翻译，默认 Alt+S。", cfg.SnipTranslateHotkey, () => ApplyTranslationSettings()),
            CreateHotkeyTextRow("trans.hk.input", "输入翻译快捷键", "唤出翻译窗并聚焦输入框，默认 Alt+A。", cfg.InputTranslateHotkey, () => ApplyTranslationSettings()),
            CreateHotkeyTextRow("trans.hk.ocr", "截图 OCR 快捷键", "框选屏幕区域打开双栏 OCR 识别窗口，默认 Alt+Shift+S。", cfg.SnipOcrHotkey, () => ApplyTranslationSettings()),
            CreateHotkeyTextRow("trans.hk.silentocr", "静默截图 OCR 快捷键", "框选后直接静默识别并写入剪贴板，不弹出窗口，默认 Alt+Shift+C。", cfg.SilentOcrHotkey, () => ApplyTranslationSettings()),
            CreateButton("检测全局快捷键冲突", (_, _) => RunGlobalHotkeyConflictCheckDialog())));

        var customCoordRow = new WrapPanel { Margin = new Thickness(9, 4, 9, 6) };
        customCoordRow.Children.Add(new TextBlock { Text = "自定义固定弹窗坐标：", FontSize = 11.5, Foreground = (Brush)FindResource("SecondaryTextBrush"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 4) });
        customCoordRow.Children.Add(new TextBlock { Text = "X", FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 3, 4) });
        customCoordRow.Children.Add(Register("trans.customx", new TextBox { Width = 64, Text = ((int)cfg.CustomWindowX).ToString(), Margin = new Thickness(0, 0, 8, 4) }));
        customCoordRow.Children.Add(new TextBlock { Text = "Y", FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 3, 4) });
        customCoordRow.Children.Add(Register("trans.customy", new TextBox { Width = 64, Text = ((int)cfg.CustomWindowY).ToString(), Margin = new Thickness(0, 0, 8, 4) }));
        var applyCoordBtn = CreateButton("应用坐标", (_, _) => ApplyTranslationSettings());
        applyCoordBtn.Padding = new Thickness(8, 2, 8, 2);
        applyCoordBtn.FontSize = 11;
        customCoordRow.Children.Add(applyCoordBtn);

        host.Children.Add(CreateCard(
            CreateSectionMiniHeader("🪟", "#8B5CF6", "弹窗位置、尺寸与显示效果（Bob 风格 + 自定义扩展）"),
            CreateComboRow("trans.loc.input", "输入翻译弹窗位置", "按输入翻译快捷键时窗口出现的位置。", locationOptions, (_, _) => ApplyTranslationSettings(), 180),
            CreateComboRow("trans.loc.selection", "划词 / 截图翻译弹窗位置", "划词或截图翻译触发时窗口出现的位置。", locationOptions, (_, _) => ApplyTranslationSettings(), 180),
            customCoordRow,
            CreateSliderRow("trans.width", "翻译窗口默认宽度 (px)", "Bob 默认 400px，支持自由定制 320–760px。", 320, 760, 10, (_, _) => ApplyTranslationSettings()),
            CreateSliderRow("trans.maxheightpct", "最大高度占屏幕比例 (%)", "Bob 默认 80%，超出部分在结果区内滚动。", 40, 95, 5, (_, _) => ApplyTranslationSettings()),
            CreateSliderRow("trans.inputmaxh", "输入框最大高度 (px)", "Bob 默认 200px。", 80, 400, 10, (_, _) => ApplyTranslationSettings()),
            CreateSliderRow("trans.fontsize", "译文字体大小 (pt)", "调整翻译窗口正文与词典释义字号。", 11, 20, 0.5, (_, _) => ApplyTranslationSettings()),
            CreateSliderRow("trans.opacity", "窗口不透明度 (%)", "调整翻译悬浮窗透明度。", 50, 100, 1, (_, _) => ApplyTranslationSettings()),
            CreateComboRow("trans.inputbehavior", "输入框显示策略", "控制划词/截图翻译时是否自动折叠原文输入框。", [
                ("AlwaysShow", "始终展开输入框"),
                ("CollapseOnSelectionOrSnip", "划词/截图时自动折叠"),
                ("AlwaysCollapse", "默认折叠（仅输入翻译展开）"),
            ], (_, _) => ApplyTranslationSettings(), 190),
            CreateToggleRow("trans.clampmonitor", "限制弹窗在当前屏幕工作区内", "避免多屏或边缘划词时翻译窗超出屏幕。", (_, _) => ApplyTranslationSettings()),
            CreateToggleRow("trans.defaultpin", "默认置顶固定窗口", "开启后点击外部不会自动隐藏翻译弹窗。", (_, _) => ApplyTranslationSettings()),
            CreateToggleRow("trans.closedeactivate", "未置顶时失焦自动隐藏", "点击翻译窗外区域立即收起。", (_, _) => ApplyTranslationSettings()),
            CreateToggleRow("trans.keepstate", "保留上次打开时的界面内容", "再次打开输入翻译时保留上一次查词结果。", (_, _) => ApplyTranslationSettings()),
            CreateToggleRow("trans.hidelangbar", "隐藏语言切换栏", "界面更紧凑，始终按自动识别规则互译。", (_, _) => ApplyTranslationSettings())));

        host.Children.Add(CreateCard(
            CreateSectionMiniHeader("⚡", "#10B981", "语言与交互习惯"),
            CreateComboRow("trans.primarylang", "主语言（非主语言自动译为此语种）", "默认简体中文。", langOptions.Where(x => x.Code != "auto"), (_, _) => ApplyTranslationSettings(), 150),
            CreateComboRow("trans.secondarylang", "副语言（主语言自动译为此语种）", "默认英语。", langOptions.Where(x => x.Code != "auto"), (_, _) => ApplyTranslationSettings(), 150),
            CreateToggleRow("trans.replacenewline", "划词/截图自动将换行替换为空格", "阅读 PDF 英文论文时非常实用，避免断句割裂翻译。", (_, _) => ApplyTranslationSettings()),
            CreateToggleRow("trans.stripcomments", "自动去除代码注释符号（//、#、*）", "直接划选 IDE 里的多行代码注释翻译。", (_, _) => ApplyTranslationSettings()),
            CreateToggleRow("trans.autocopy", "翻译完成后自动复制首个成功结果", "无需点击复制，译文直接就绪。", (_, _) => ApplyTranslationSettings()),
            CreateToggleRow("trans.camel", "译文为英文时显示「小驼峰 (camelCase)」按钮", "程序员变量命名一键复制。", (_, _) => ApplyTranslationSettings()),
            CreateToggleRow("trans.snake", "译文为英文时显示「蛇形 (snake_case)」按钮", "数据库/Python 命名一键复制。", (_, _) => ApplyTranslationSettings()),
            CreateToggleRow("trans.pascal", "译文为英文时显示「大驼峰 (PascalCase)」按钮", "类名/类型命名一键复制。", (_, _) => ApplyTranslationSettings()),
            CreateToggleRow("trans.enablehistory", "保存翻译历史记录", "记录近期查询以便随时回看。", (_, _) => ApplyTranslationSettings()),
            CreateSliderRow("trans.historylimit", "历史记录上限条数", "Bob 默认 100 条。", 20, 500, 10, (_, _) => ApplyTranslationSettings())));
    }

    private void BuildTranslationOcrTab(StackPanel host)
    {
        var cfg = _store.Portable.Translation;
        if (string.IsNullOrEmpty(_selectedOcrServiceId) || cfg.OcrServices.All(s => s.Id != _selectedOcrServiceId))
        {
            _selectedOcrServiceId = cfg.OcrServices.FirstOrDefault()?.Id;
        }

        var nativeLangs = WindowsOcrService.GetAvailableNativeLanguages();
        var nativeLangSummary = nativeLangs.Count > 0 ? string.Join(", ", nativeLangs) : "将在 Windows 运行时自动检测";

        var split = new Grid();
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var listPanel = new StackPanel();
        listPanel.Children.Add(new TextBlock { Text = "OCR 识别引擎（单选启用的首个）", FontSize = 12.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
        foreach (var svc in cfg.OcrServices)
        {
            var isSel = svc.Id == _selectedOcrServiceId;
            var row = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 7, 8, 7),
                Margin = new Thickness(0, 0, 0, 5),
                BorderThickness = new Thickness(1),
                Background = isSel ? (Brush)FindResource("AccentBlueSoftBrush") : (Brush)FindResource("InputBackgroundBrush"),
                BorderBrush = isSel ? (Brush)FindResource("AccentBlueBrush") : (Brush)FindResource("CardBorderBrush"),
                Cursor = Cursors.Hand,
            };
            var dp = new DockPanel();
            var rb = new RadioButton { GroupName = "ActiveOcrEngine", IsChecked = svc.Enabled, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            rb.Click += (_, e) =>
            {
                e.Handled = true;
                _store.UpdatePortable(c => c with
                {
                    Translation = c.Translation with
                    {
                        OcrServices = c.Translation.OcrServices.Select(o => o with { Enabled = o.Id == svc.Id }).ToList(),
                    },
                });
                RenderTranslationSubPage();
            };
            DockPanel.SetDock(rb, Dock.Left);
            dp.Children.Add(rb);
            dp.Children.Add(new TextBlock { Text = svc.Name, FontSize = 12, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            row.Child = dp;
            row.MouseLeftButtonUp += (_, _) =>
            {
                _selectedOcrServiceId = svc.Id;
                RenderTranslationSubPage();
            };
            listPanel.Children.Add(row);
        }

        var leftCard = CreateCard(listPanel);
        Grid.SetColumn(leftCard, 0);
        split.Children.Add(leftCard);

        var selectedOcr = cfg.OcrServices.FirstOrDefault(s => s.Id == _selectedOcrServiceId);
        var rightStack = new StackPanel();
        if (selectedOcr is not null)
        {
            rightStack.Children.Add(CreateSectionMiniHeader("📷", "#0EA5E9", selectedOcr.Name));
            if (selectedOcr.Kind == OcrProviderKind.WindowsOfflineOcr)
            {
                rightStack.Children.Add(CreateNote($"调用 Windows 10/11 原生 Windows.Media.Ocr 引擎，完全离线、零流量、毫秒级识别。已检测语言包：{nativeLangSummary}"));
            }
            else
            {
                var keyBox = new TextBox { Text = selectedOcr.ApiKey, Margin = new Thickness(0, 0, 0, 6) };
                var secretBox = new TextBox { Text = selectedOcr.ApiSecret, Margin = new Thickness(0, 0, 0, 6) };
                var epBox = new TextBox { Text = selectedOcr.EndpointUrl, Margin = new Thickness(0, 0, 0, 6) };
                var modelBox = new TextBox { Text = selectedOcr.ModelName, Margin = new Thickness(0, 0, 0, 8) };
                rightStack.Children.Add(new TextBlock { Text = "API Key", FontSize = 11.5 });
                rightStack.Children.Add(keyBox);
                if (selectedOcr.Kind == OcrProviderKind.BaiduOcrApi)
                {
                    rightStack.Children.Add(new TextBlock { Text = "Secret Key", FontSize = 11.5 });
                    rightStack.Children.Add(secretBox);
                }
                else
                {
                    rightStack.Children.Add(new TextBlock { Text = "Endpoint URL", FontSize = 11.5 });
                    rightStack.Children.Add(epBox);
                    rightStack.Children.Add(new TextBlock { Text = "视觉模型名称（如 gpt-4o-mini / qwen-vl-plus）", FontSize = 11.5 });
                    rightStack.Children.Add(modelBox);
                }

                rightStack.Children.Add(CreateButton("保存 OCR 服务配置", (_, _) =>
                {
                    _store.UpdatePortable(c => c with
                    {
                        Translation = c.Translation with
                        {
                            OcrServices = c.Translation.OcrServices.Select(o => o.Id == selectedOcr.Id
                                ? o with { ApiKey = keyBox.Text.Trim(), ApiSecret = secretBox.Text.Trim(), EndpointUrl = epBox.Text.Trim(), ModelName = modelBox.Text.Trim() }
                                : o).ToList(),
                        },
                    });
                    MessageBox.Show(this, "OCR 服务配置已保存。", "OCR 设置", MessageBoxButton.OK, MessageBoxImage.Information);
                }, primary: true));
            }
        }

        var rightCard = CreateCard(rightStack);
        Grid.SetColumn(rightCard, 2);
        split.Children.Add(rightCard);
        host.Children.Add(split);

        host.Children.Add(CreateCard(
            CreateSectionMiniHeader("📐", "#F59E0B", "OCR 窗口与排版设置"),
            CreateComboRow("trans.ocr.loc", "OCR 结果窗出现位置", "截图识别完成后结果弹窗的位置。", [
                ("LastClosed", "上次关闭的位置"),
                ("NearMouseCursor", "跟随鼠标光标"),
                ("ScreenCenter", "屏幕居中"),
                ("ScreenTopRight", "屏幕右上角"),
                ("CustomCoordinates", "自定义坐标"),
            ], (_, _) => ApplyTranslationSettings(), 160),
            CreateComboRow("trans.ocr.typesetting", "默认排版模式", "智能分段会自动合并折行、保留句末段落。", [
                ("SmartParagraph", "智能分段（推荐）"),
                ("PreserveLineBreaks", "保留原换行"),
                ("SingleLine", "合并为单行"),
            ], (_, _) => ApplyTranslationSettings(), 160),
            CreateToggleRow("trans.ocr.showimg", "默认左侧显示截图原图", "可随时点击弹窗顶部图片按钮隐藏或显示。", (_, _) => ApplyTranslationSettings()),
            CreateToggleRow("trans.ocr.autocopy", "识别完成后自动复制文本", "截图后无需点击即可直接粘贴。", (_, _) => ApplyTranslationSettings()),
            CreateToggleRow("trans.ocr.pin", "OCR 窗口默认置顶固定", "便于对照原文核对识别内容。", (_, _) => ApplyTranslationSettings())));
    }

    private void BuildTranslationHistoryTab(StackPanel host)
    {
        var favs = _store.Portable.Translation.Favorites;
        var favStack = new StackPanel();
        favStack.Children.Add(CreateSectionMiniHeader("★", "#F59E0B", $"收藏夹（{favs.Count} 条，随 JSON 配置文件导出）"));
        if (favs.Count == 0)
        {
            favStack.Children.Add(CreateNote("暂无收藏词条，点击翻译弹窗右上角 ☆ 即可收藏。"));
        }
        else
        {
            foreach (var fav in favs.Take(50))
            {
                var row = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(10, 7, 10, 7),
                    Margin = new Thickness(0, 0, 0, 6),
                    BorderThickness = new Thickness(1),
                    BorderBrush = (Brush)FindResource("CardBorderBrush"),
                    Background = (Brush)FindResource("InputBackgroundBrush"),
                };
                var dp = new DockPanel();
                var btns = new StackPanel { Orientation = Orientation.Horizontal };
                DockPanel.SetDock(btns, Dock.Right);
                var viewBtn = CreateButton("重译", (_, _) => _openTranslateWithText(fav.QueryText));
                viewBtn.Margin = new Thickness(0, 0, 6, 0);
                var delBtn = CreateButton("取消收藏", (_, _) =>
                {
                    _store.UpdatePortable(c => c with
                    {
                        Translation = c.Translation with { Favorites = c.Translation.Favorites.Where(f => f.Id != fav.Id).ToList() },
                    });
                    RenderTranslationSubPage();
                });
                btns.Children.Add(viewBtn);
                btns.Children.Add(delBtn);
                dp.Children.Add(btns);

                var info = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
                info.Children.Add(new TextBlock { Text = fav.QueryText, FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                info.Children.Add(new TextBlock { Text = fav.PrimaryResultText, FontSize = 11.5, Foreground = (Brush)FindResource("SecondaryTextBrush"), TextTrimming = TextTrimming.CharacterEllipsis });
                dp.Children.Add(info);
                row.Child = dp;
                favStack.Children.Add(row);
            }
        }

        host.Children.Add(CreateCard(favStack));

        var history = _translationHistoryStore.GetSnapshot();
        var histStack = new StackPanel();
        var histHeader = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var clearHistBtn = CreateButton("清空历史", (_, _) =>
        {
            _translationHistoryStore.Clear();
            RenderTranslationSubPage();
        });
        DockPanel.SetDock(clearHistBtn, Dock.Right);
        histHeader.Children.Add(clearHistBtn);
        histHeader.Children.Add(CreateSectionMiniHeader("🕒", "#007AFF", $"最近翻译历史（{history.Count} 条）"));
        histStack.Children.Add(histHeader);

        if (history.Count == 0)
        {
            histStack.Children.Add(CreateNote("暂无翻译历史记录。"));
        }
        else
        {
            foreach (var rec in history.Take(40))
            {
                var primary = rec.Results.FirstOrDefault(r => r.Success)?.JoinedText ?? string.Empty;
                var row = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(10, 7, 10, 7),
                    Margin = new Thickness(0, 0, 0, 6),
                    BorderThickness = new Thickness(1),
                    BorderBrush = (Brush)FindResource("CardBorderBrush"),
                    Background = (Brush)FindResource("InputBackgroundBrush"),
                    Cursor = Cursors.Hand,
                };
                var dp = new DockPanel();
                var openBtn = CreateButton("查看", (_, _) => _openTranslateWithText(rec.QueryText));
                DockPanel.SetDock(openBtn, Dock.Right);
                dp.Children.Add(openBtn);
                var info = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
                info.Children.Add(new TextBlock { Text = $"{rec.QueryText}  ({rec.CreatedAtUtc.ToLocalTime():MM-dd HH:mm})", FontSize = 12, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                info.Children.Add(new TextBlock { Text = primary, FontSize = 11.5, Foreground = (Brush)FindResource("SecondaryTextBrush"), TextTrimming = TextTrimming.CharacterEllipsis });
                dp.Children.Add(info);
                row.Child = dp;
                histStack.Children.Add(row);
            }
        }

        host.Children.Add(CreateCard(histStack));
    }

    private void MoveTranslationService(int fromIdx, int toIdx)
    {
        _store.UpdatePortable(c =>
        {
            var list = c.Translation.Services.ToList();
            if (fromIdx < 0 || toIdx < 0 || fromIdx >= list.Count || toIdx >= list.Count) return c;
            (list[fromIdx], list[toIdx]) = (list[toIdx], list[fromIdx]);
            return c with { Translation = c.Translation with { Services = list } };
        });
        RenderTranslationSubPage();
    }

    private void UpdateTranslationService(string id, Func<TranslationServiceConfig, TranslationServiceConfig> mutator)
    {
        _store.UpdatePortable(c => c with
        {
            Translation = c.Translation with
            {
                Services = c.Translation.Services.Select(s => s.Id == id ? mutator(s) : s).ToList(),
            },
        });
    }

    private static TranslationServiceConfig CreateTemplateService(TranslationProviderKind kind) => kind switch
    {
        TranslationProviderKind.YoudaoWebDict => new() { Name = "有道词典翻译", Kind = kind, Enabled = true },
        TranslationProviderKind.YoudaoApi => new() { Name = "有道智云 API", Kind = kind, Enabled = true },
        TranslationProviderKind.BaiduApi => new() { Name = "百度翻译 API", Kind = kind, Enabled = true },
        TranslationProviderKind.IcibaDict => new() { Name = "金山词霸", Kind = kind, Enabled = true },
        TranslationProviderKind.GoogleFree => new() { Name = "Google 翻译", Kind = kind, Enabled = true, EndpointUrl = "https://translate.googleapis.com" },
        TranslationProviderKind.DeepLApi => new() { Name = "DeepL 翻译", Kind = kind, Enabled = true },
        TranslationProviderKind.OpenAiCompatible => new()
        {
            Name = "AI 大模型翻译",
            Kind = kind,
            Enabled = true,
            EndpointUrl = "https://api.deepseek.com/v1/chat/completions",
            ModelName = "deepseek-chat",
            CustomSystemPrompt = "你是一个专业翻译助手。请将用户输入准确、自然地翻译为目标语言，只输出译文，不要附加解释。",
        },
        TranslationProviderKind.TencentApi => new() { Name = "腾讯翻译君", Kind = kind, Enabled = true },
        _ => new() { Name = "自定义 HTTP 翻译", Kind = kind, Enabled = true },
    };

    private static string FormatProviderLabel(TranslationProviderKind kind) => kind switch
    {
        TranslationProviderKind.YoudaoWebDict => "有道词典（免密钥·含音标）",
        TranslationProviderKind.YoudaoApi => "有道智云官方 API",
        TranslationProviderKind.BaiduApi => "百度翻译官方 API",
        TranslationProviderKind.IcibaDict => "金山词霸词典（免密钥）",
        TranslationProviderKind.GoogleFree => "Google 翻译",
        TranslationProviderKind.DeepLApi => "DeepL API",
        TranslationProviderKind.OpenAiCompatible => "OpenAI / DeepSeek / 本地大模型",
        TranslationProviderKind.TencentApi => "腾讯云翻译君 API",
        TranslationProviderKind.CustomHttp => "自定义 HTTP JSON 接口",
        _ => kind.ToString(),
    };

    private void SyncTranslationControls()
    {
        var cfg = _store.Portable.Translation;
        TrySetCheck("trans.enabled", cfg.Enabled);

        if (_translationSubTab == "general")
        {
            TrySetText("trans.hk.selection", cfg.SelectionTranslateHotkey);
            TrySetText("trans.hk.snip", cfg.SnipTranslateHotkey);
            TrySetText("trans.hk.input", cfg.InputTranslateHotkey);
            TrySetText("trans.hk.ocr", cfg.SnipOcrHotkey);
            TrySetText("trans.hk.silentocr", cfg.SilentOcrHotkey);
            RefreshAllHotkeyRowConflictBadges();
            TrySelectCombo("trans.loc.input", cfg.InputWindowLocation.ToString());
            TrySelectCombo("trans.loc.selection", cfg.SelectionAndSnipWindowLocation.ToString());
            TrySetText("trans.customx", ((int)cfg.CustomWindowX).ToString());
            TrySetText("trans.customy", ((int)cfg.CustomWindowY).ToString());
            TrySetSlider("trans.width", cfg.WindowWidthPx);
            TrySetSlider("trans.maxheightpct", cfg.MaxScreenHeightPercent);
            TrySetSlider("trans.inputmaxh", cfg.InputBoxMaxHeightPx);
            TrySetSlider("trans.fontsize", cfg.FontSize);
            TrySetSlider("trans.opacity", cfg.WindowOpacityPercent);
            TrySelectCombo("trans.inputbehavior", cfg.InputBoxBehavior.ToString());
            TrySetCheck("trans.clampmonitor", cfg.ClampToCurrentMonitor);
            TrySetCheck("trans.defaultpin", cfg.PinWindowByDefault);
            TrySetCheck("trans.closedeactivate", cfg.CloseOnDeactivateWhenUnpinned);
            TrySetCheck("trans.keepstate", cfg.KeepTranslateViewState);
            TrySetCheck("trans.hidelangbar", cfg.HideLanguageSwitchBar);
            TrySelectCombo("trans.primarylang", cfg.PrimaryLanguage);
            TrySelectCombo("trans.secondarylang", cfg.SecondaryLanguage);
            TrySetCheck("trans.replacenewline", cfg.ReplaceSelectionNewlineWithSpace);
            TrySetCheck("trans.stripcomments", cfg.StripCodeComments);
            TrySetCheck("trans.autocopy", cfg.AutoCopyFirstTranslateResult);
            TrySetCheck("trans.camel", cfg.ShowCamelCaseButtonForEnglish);
            TrySetCheck("trans.snake", cfg.ShowSnakeCaseButtonForEnglish);
            TrySetCheck("trans.pascal", cfg.ShowPascalCaseButtonForEnglish);
            TrySetCheck("trans.enablehistory", cfg.EnableHistory);
            TrySetSlider("trans.historylimit", cfg.HistoryLimit);
        }
        else if (_translationSubTab == "ocr")
        {
            TrySelectCombo("trans.ocr.loc", cfg.OcrWindowLocation.ToString());
            TrySelectCombo("trans.ocr.typesetting", cfg.OcrTypesetting.ToString());
            TrySetCheck("trans.ocr.showimg", cfg.OcrShowImageByDefault);
            TrySetCheck("trans.ocr.autocopy", cfg.OcrAutoCopyResult);
            TrySetCheck("trans.ocr.pin", cfg.OcrPinWindowByDefault);
        }
    }

    private void ApplyTranslationSettings()
    {
        if (_isInitializing) return;

        _store.UpdatePortable(current =>
        {
            var prev = current.Translation;
            var next = prev with { Enabled = TryGetCheck("trans.enabled", prev.Enabled) };

            if (_translationSubTab == "general")
            {
                next = next with
                {
                    SelectionTranslateHotkey = HotkeyStringParser.Normalize(TryGetText("trans.hk.selection", prev.SelectionTranslateHotkey)),
                    SnipTranslateHotkey = HotkeyStringParser.Normalize(TryGetText("trans.hk.snip", prev.SnipTranslateHotkey)),
                    InputTranslateHotkey = HotkeyStringParser.Normalize(TryGetText("trans.hk.input", prev.InputTranslateHotkey)),
                    SnipOcrHotkey = HotkeyStringParser.Normalize(TryGetText("trans.hk.ocr", prev.SnipOcrHotkey)),
                    SilentOcrHotkey = HotkeyStringParser.Normalize(TryGetText("trans.hk.silentocr", prev.SilentOcrHotkey)),
                    InputWindowLocation = TryGetEnum("trans.loc.input", prev.InputWindowLocation),
                    SelectionAndSnipWindowLocation = TryGetEnum("trans.loc.selection", prev.SelectionAndSnipWindowLocation),
                    CustomWindowX = TryGetDoubleText("trans.customx", prev.CustomWindowX),
                    CustomWindowY = TryGetDoubleText("trans.customy", prev.CustomWindowY),
                    WindowWidthPx = (int)Math.Round(TryGetSlider("trans.width", prev.WindowWidthPx)),
                    MaxScreenHeightPercent = (int)Math.Round(TryGetSlider("trans.maxheightpct", prev.MaxScreenHeightPercent)),
                    InputBoxMaxHeightPx = (int)Math.Round(TryGetSlider("trans.inputmaxh", prev.InputBoxMaxHeightPx)),
                    FontSize = TryGetSlider("trans.fontsize", prev.FontSize),
                    WindowOpacityPercent = TryGetSlider("trans.opacity", prev.WindowOpacityPercent),
                    InputBoxBehavior = TryGetEnum("trans.inputbehavior", prev.InputBoxBehavior),
                    ClampToCurrentMonitor = TryGetCheck("trans.clampmonitor", prev.ClampToCurrentMonitor),
                    PinWindowByDefault = TryGetCheck("trans.defaultpin", prev.PinWindowByDefault),
                    CloseOnDeactivateWhenUnpinned = TryGetCheck("trans.closedeactivate", prev.CloseOnDeactivateWhenUnpinned),
                    KeepTranslateViewState = TryGetCheck("trans.keepstate", prev.KeepTranslateViewState),
                    HideLanguageSwitchBar = TryGetCheck("trans.hidelangbar", prev.HideLanguageSwitchBar),
                    PrimaryLanguage = TryGetComboTag("trans.primarylang") ?? prev.PrimaryLanguage,
                    SecondaryLanguage = TryGetComboTag("trans.secondarylang") ?? prev.SecondaryLanguage,
                    ReplaceSelectionNewlineWithSpace = TryGetCheck("trans.replacenewline", prev.ReplaceSelectionNewlineWithSpace),
                    StripCodeComments = TryGetCheck("trans.stripcomments", prev.StripCodeComments),
                    AutoCopyFirstTranslateResult = TryGetCheck("trans.autocopy", prev.AutoCopyFirstTranslateResult),
                    ShowCamelCaseButtonForEnglish = TryGetCheck("trans.camel", prev.ShowCamelCaseButtonForEnglish),
                    ShowSnakeCaseButtonForEnglish = TryGetCheck("trans.snake", prev.ShowSnakeCaseButtonForEnglish),
                    ShowPascalCaseButtonForEnglish = TryGetCheck("trans.pascal", prev.ShowPascalCaseButtonForEnglish),
                    EnableHistory = TryGetCheck("trans.enablehistory", prev.EnableHistory),
                    HistoryLimit = (int)Math.Round(TryGetSlider("trans.historylimit", prev.HistoryLimit)),
                };
            }
            else if (_translationSubTab == "ocr")
            {
                next = next with
                {
                    OcrWindowLocation = TryGetEnum("trans.ocr.loc", prev.OcrWindowLocation),
                    OcrTypesetting = TryGetEnum("trans.ocr.typesetting", prev.OcrTypesetting),
                    OcrShowImageByDefault = TryGetCheck("trans.ocr.showimg", prev.OcrShowImageByDefault),
                    OcrAutoCopyResult = TryGetCheck("trans.ocr.autocopy", prev.OcrAutoCopyResult),
                    OcrPinWindowByDefault = TryGetCheck("trans.ocr.pin", prev.OcrPinWindowByDefault),
                };
            }

            return current with { Translation = next };
        });
    }
}
