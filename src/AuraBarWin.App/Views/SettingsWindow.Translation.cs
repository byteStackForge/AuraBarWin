using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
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
            CreateNote("快捷操作：点击后立即打开翻译窗口或执行截图识别，不会改变下方设置页面。"),
            toolbar));

        page.Children.Add(CreateCard(
            CreateNote("设置分类：切换下方显示的配置内容，不会执行翻译或 OCR 操作。"),
            Register("trans.subtabs.host", new UniformGrid { Columns = 4 })));

        page.Children.Add(Register("trans.subpage.host", new StackPanel()));
        RenderTranslationSubTabs();
        RenderTranslationSubPage();
        return page;
    }

    private void RenderTranslationSubTabs()
    {
        if (!_controls.TryGetValue("trans.subtabs.host", out var hostEl) || hostEl is not UniformGrid host)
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

        for (var index = 0; index < tabs.Length; index++)
        {
            var (id, label) = tabs[index];
            var active = string.Equals(_translationSubTab, id, StringComparison.Ordinal);
            var btn = CreateSettingsTabButton(label, active, (_, _) =>
            {
                _translationSubTab = id;
                RenderTranslationSubTabs();
                RenderTranslationSubPage();
                SyncTranslationControls();
            });
            btn.Margin = new Thickness(0, 0, index < tabs.Length - 1 ? 4 : 0, 0);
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
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(270) });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var listPanel = new StackPanel();
        listPanel.Children.Add(new TextBlock { Text = "已配置翻译源（开启即并发）", FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });

        for (var idx = 0; idx < cfg.Services.Count; idx++)
        {
            var svc = cfg.Services[idx];
            var currentIdx = idx;
            var isSelected = svc.Id == _selectedTranslationServiceId;
            var requiresKey = IsKeyRequiredProvider(svc.Kind);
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
            var rightPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(rightPanel, Dock.Right);

            rightPanel.Children.Add(CreateServiceKindBadge(requiresKey));

            var toggle = new CheckBox
            {
                Style = (Style)FindResource("AppleToggleSwitchStyle"),
                IsChecked = svc.Enabled,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(5, 0, 2, 0),
            };
            toggle.Click += (_, e) =>
            {
                e.Handled = true;
                UpdateTranslationService(svc.Id, item => item with { Enabled = toggle.IsChecked == true });
            };
            rightPanel.Children.Add(toggle);
            dp.Children.Add(rightPanel);

            var moveCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 0) };
            if (currentIdx > 0)
            {
                var upBtn = new Button { Content = "▲", FontSize = 8, Width = 14, Height = 12, Padding = new Thickness(0), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = (Brush)FindResource("MutedTextBrush"), Cursor = Cursors.Hand };
                upBtn.Click += (_, e) => { e.Handled = true; MoveTranslationService(currentIdx, currentIdx - 1); };
                moveCol.Children.Add(upBtn);
            }

            if (currentIdx < cfg.Services.Count - 1)
            {
                var downBtn = new Button { Content = "▼", FontSize = 8, Width = 14, Height = 12, Padding = new Thickness(0), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = (Brush)FindResource("MutedTextBrush"), Cursor = Cursors.Hand };
                downBtn.Click += (_, e) => { e.Handled = true; MoveTranslationService(currentIdx, currentIdx + 1); };
                moveCol.Children.Add(downBtn);
            }

            DockPanel.SetDock(moveCol, Dock.Left);
            dp.Children.Add(moveCol);

            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(new TextBlock { Text = svc.Name, FontSize = 12, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            info.Children.Add(new TextBlock { Text = FormatProviderLabel(svc.Kind), FontSize = 10, Foreground = (Brush)FindResource("MutedTextBrush"), TextTrimming = TextTrimming.CharacterEllipsis });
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
            var (apiKeyControl, getApiKey) = CreateSecretInputBox(selected.ApiKey);
            var (apiSecretControl, getApiSecret) = CreateSecretInputBox(selected.ApiSecret);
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
                AddLabeledField(selected.Kind == TranslationProviderKind.TencentApi ? "SecretId" : "APP Key（需用户自行申请填写）", apiKeyControl);
                AddLabeledField(selected.Kind == TranslationProviderKind.TencentApi ? "SecretKey" : "APP Secret（需用户自行申请填写）", apiSecretControl);
            }
            else if (selected.Kind is TranslationProviderKind.DeepLApi or TranslationProviderKind.OpenAiCompatible or TranslationProviderKind.CustomHttp)
            {
                AddLabeledField("API Key / Token", apiKeyControl);
                AddLabeledField("接口地址 (Endpoint URL)", endpointBox);
            }
            else if (selected.Kind == TranslationProviderKind.GoogleFree)
            {
                AddLabeledField("接口域名（可替换为自定义镜像地址）", endpointBox);
            }
            else
            {
                detailStack.Children.Add(CreateNote("内置免秘钥体验源，无需填写秘钥即可使用；如需使用个人有道/百度/大模型官方额度，请在左侧开启或添加带「秘钥」标签的官方 API 服务并自行填写 APP Key / Secret。"));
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
                ApiKey = getApiKey().Trim(),
                ApiSecret = getApiSecret().Trim(),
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

            var testBtn = CreateButton("验证", async (_, _) =>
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
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(270) });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var listPanel = new StackPanel();
        listPanel.Children.Add(new TextBlock { Text = "已配置 OCR 引擎（启用 1 个生效）", FontSize = 12.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8) });
        for (var idx = 0; idx < cfg.OcrServices.Count; idx++)
        {
            var svc = cfg.OcrServices[idx];
            var currentIdx = idx;
            var isSel = svc.Id == _selectedOcrServiceId;
            var requiresKey = svc.Kind != OcrProviderKind.WindowsOfflineOcr;
            var row = new Border
            {
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 7, 6, 7),
                Margin = new Thickness(0, 0, 0, 5),
                BorderThickness = new Thickness(1),
                Background = isSel ? (Brush)FindResource("AccentBlueSoftBrush") : (Brush)FindResource("InputBackgroundBrush"),
                BorderBrush = isSel ? (Brush)FindResource("AccentBlueBrush") : (Brush)FindResource("CardBorderBrush"),
                Cursor = Cursors.Hand,
            };
            var dp = new DockPanel();

            var rightPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(rightPanel, Dock.Right);
            rightPanel.Children.Add(CreateServiceKindBadge(requiresKey));

            var toggle = new CheckBox
            {
                Style = (Style)FindResource("AppleToggleSwitchStyle"),
                IsChecked = svc.Enabled,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(5, 0, 2, 0),
            };
            toggle.Click += (_, e) =>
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
            rightPanel.Children.Add(toggle);
            dp.Children.Add(rightPanel);

            var moveCol = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 0) };
            if (currentIdx > 0)
            {
                var upBtn = new Button { Content = "▲", FontSize = 8, Width = 14, Height = 12, Padding = new Thickness(0), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = (Brush)FindResource("MutedTextBrush"), Cursor = Cursors.Hand };
                upBtn.Click += (_, e) => { e.Handled = true; MoveOcrService(currentIdx, currentIdx - 1); };
                moveCol.Children.Add(upBtn);
            }

            if (currentIdx < cfg.OcrServices.Count - 1)
            {
                var downBtn = new Button { Content = "▼", FontSize = 8, Width = 14, Height = 12, Padding = new Thickness(0), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = (Brush)FindResource("MutedTextBrush"), Cursor = Cursors.Hand };
                downBtn.Click += (_, e) => { e.Handled = true; MoveOcrService(currentIdx, currentIdx + 1); };
                moveCol.Children.Add(downBtn);
            }

            DockPanel.SetDock(moveCol, Dock.Left);
            dp.Children.Add(moveCol);

            var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            info.Children.Add(new TextBlock { Text = svc.Name, FontSize = 12, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            info.Children.Add(new TextBlock { Text = FormatOcrProviderLabel(svc.Kind), FontSize = 10, Foreground = (Brush)FindResource("MutedTextBrush"), TextTrimming = TextTrimming.CharacterEllipsis });
            dp.Children.Add(info);
            row.Child = dp;
            row.MouseLeftButtonUp += (_, _) =>
            {
                _selectedOcrServiceId = svc.Id;
                RenderTranslationSubPage();
            };
            listPanel.Children.Add(row);
        }

        listPanel.Children.Add(CreateDivider());
        var addOcrCombo = new ComboBox { Height = 28, Margin = new Thickness(0, 4, 0, 6) };
        foreach (OcrProviderKind kind in Enum.GetValues<OcrProviderKind>())
        {
            addOcrCombo.Items.Add(new ComboBoxItem { Tag = kind.ToString(), Content = FormatOcrProviderLabel(kind) });
        }

        addOcrCombo.SelectedIndex = 0;
        var addOcrBtn = CreateButton("+ 添加 OCR 服务", (_, _) =>
        {
            if (SelectedTag(addOcrCombo) is { } tag && Enum.TryParse<OcrProviderKind>(tag, out var kind))
            {
                var created = CreateTemplateOcrService(kind);
                _store.UpdatePortable(c =>
                {
                    var list = c.Translation.OcrServices.ToList();
                    list.Add(created);
                    return c with { Translation = c.Translation with { OcrServices = list } };
                });
                _selectedOcrServiceId = created.Id;
                RenderTranslationSubPage();
            }
        }, primary: true);
        listPanel.Children.Add(addOcrCombo);
        listPanel.Children.Add(addOcrBtn);

        var leftCard = CreateCard(listPanel);
        Grid.SetColumn(leftCard, 0);
        split.Children.Add(leftCard);

        var selectedOcr = cfg.OcrServices.FirstOrDefault(s => s.Id == _selectedOcrServiceId);
        var rightStack = new StackPanel();
        if (selectedOcr is not null)
        {
            rightStack.Children.Add(CreateSectionMiniHeader("📷", "#0EA5E9", $"{selectedOcr.Name} · {FormatOcrProviderLabel(selectedOcr.Kind)}"));
            var nameBox = new TextBox { Text = selectedOcr.Name };
            var (keyControl, getKey) = CreateSecretInputBox(selectedOcr.ApiKey);
            var (secretControl, getSecret) = CreateSecretInputBox(selectedOcr.ApiSecret);
            var epBox = new TextBox { Text = selectedOcr.EndpointUrl };
            var modelBox = new TextBox { Text = selectedOcr.ModelName };
            var promptBox = new TextBox { Text = selectedOcr.CustomSystemPrompt, AcceptsReturn = true, Height = 58, TextWrapping = TextWrapping.Wrap, VerticalContentAlignment = VerticalAlignment.Top };
            var langBox = new TextBox { Text = string.IsNullOrWhiteSpace(selectedOcr.LanguageTag) ? "auto" : selectedOcr.LanguageTag, Width = 140, HorizontalAlignment = HorizontalAlignment.Left };
            var timeoutBox = new TextBox { Text = selectedOcr.TimeoutSeconds.ToString(), Width = 80, HorizontalAlignment = HorizontalAlignment.Left };
            var highAccCheck = new CheckBox { Content = "使用高精度接口（准确率更高，适合小字/中英混排）", IsChecked = selectedOcr.UseHighAccuracy, Margin = new Thickness(0, 6, 0, 6) };
            var upscaleCheck = new CheckBox { Content = "小尺寸截图自动 2x 高清放大与白边留白（显著提升离线准确度）", IsChecked = selectedOcr.UpscaleSmallImages, Margin = new Thickness(0, 6, 0, 6) };
            var testResultText = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0), Foreground = (Brush)FindResource("SecondaryTextBrush") };

            void AddOcrField(string label, FrameworkElement field)
            {
                rightStack.Children.Add(new TextBlock { Text = label, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("SecondaryTextBrush"), Margin = new Thickness(0, 6, 0, 3) });
                rightStack.Children.Add(field);
            }

            AddOcrField("显示名称", nameBox);

            if (selectedOcr.Kind == OcrProviderKind.WindowsOfflineOcr)
            {
                rightStack.Children.Add(CreateNote($"调用 Windows 10/11 原生离线 OCR 引擎（零流量）。已安装语言包：{nativeLangSummary}；如需更高准确率，可启用左侧有道/百度/腾讯高精度或视觉大模型 OCR，或点击「+ 添加 OCR 服务」自由配置。"));
                AddOcrField("首选语言标签（auto / zh-Hans-CN / en-US）", langBox);
                rightStack.Children.Add(upscaleCheck);
            }
            else if (selectedOcr.Kind is OcrProviderKind.YoudaoOcrApi or OcrProviderKind.BaiduOcrApi or OcrProviderKind.TencentOcrApi)
            {
                AddOcrField(selectedOcr.Kind == OcrProviderKind.TencentOcrApi ? "SecretId" : (selectedOcr.Kind == OcrProviderKind.YoudaoOcrApi ? "APP Key" : "API Key"), keyControl);
                AddOcrField(selectedOcr.Kind == OcrProviderKind.TencentOcrApi ? "SecretKey" : (selectedOcr.Kind == OcrProviderKind.YoudaoOcrApi ? "APP Secret" : "Secret Key"), secretControl);
                if (selectedOcr.Kind is OcrProviderKind.BaiduOcrApi or OcrProviderKind.TencentOcrApi)
                {
                    rightStack.Children.Add(highAccCheck);
                }
            }
            else if (selectedOcr.Kind == OcrProviderKind.OpenAiVisionOcr)
            {
                AddOcrField("API Key / Token", keyControl);
                AddOcrField("Endpoint URL（支持 OpenAI / 通义千问 DashScope / 豆包 / Ollama）", epBox);
                AddOcrField("视觉模型名称（如 gpt-4o-mini / qwen-vl-plus / glm-4v-flash）", modelBox);
                AddOcrField("识别提示词 (Prompt)", promptBox);
            }
            else if (selectedOcr.Kind == OcrProviderKind.CustomHttpOcr)
            {
                rightStack.Children.Add(CreateNote("以 POST JSON 发送 { \"image_base64\": \"...\" }，自动解析返回 JSON 中的 text / lines / result / data 字段（可直接对接本地 PaddleOCR / RapidOCR）。"));
                AddOcrField("自定义 OCR 接口 URL", epBox);
                AddOcrField("Bearer Token（可选）", keyControl);
            }

            AddOcrField("超时时间（秒）", timeoutBox);

            OcrServiceConfig CaptureOcrEdited() => selectedOcr with
            {
                Name = string.IsNullOrWhiteSpace(nameBox.Text) ? selectedOcr.Name : nameBox.Text.Trim(),
                ApiKey = getKey().Trim(),
                ApiSecret = getSecret().Trim(),
                EndpointUrl = epBox.Text.Trim(),
                ModelName = modelBox.Text.Trim(),
                CustomSystemPrompt = promptBox.Text.Trim(),
                LanguageTag = string.IsNullOrWhiteSpace(langBox.Text) ? "auto" : langBox.Text.Trim(),
                UseHighAccuracy = highAccCheck.IsChecked == true,
                UpscaleSmallImages = upscaleCheck.IsChecked == true,
                TimeoutSeconds = int.TryParse(timeoutBox.Text, out var sec) ? Math.Clamp(sec, 5, 60) : selectedOcr.TimeoutSeconds,
            };

            var btnRow = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            var saveBtn = CreateButton("保存 OCR 配置", (_, _) =>
            {
                var edited = CaptureOcrEdited();
                UpdateOcrService(selectedOcr.Id, _ => edited);
                testResultText.Text = "✓ 已保存配置（随 JSON 配置文件同步导出）。";
                testResultText.Foreground = (Brush)FindResource("AccentGreenBrush");
                RenderTranslationSubPage();
            }, primary: true);
            saveBtn.Margin = new Thickness(0, 0, 8, 4);

            var testBtn = CreateButton("验证", async (_, _) =>
            {
                var edited = CaptureOcrEdited();
                UpdateOcrService(selectedOcr.Id, _ => edited);
                testResultText.Text = "正在生成中英文样例图并验证识别...";
                testResultText.Foreground = (Brush)FindResource("SecondaryTextBrush");
                var res = await _ocrService.TestServiceAsync(edited);
                if (res.Success && !string.IsNullOrWhiteSpace(res.FormattedText))
                {
                    testResultText.Text = $"✓ 验证成功 ({res.ElapsedMs}ms)：{res.FormattedText.Replace(Environment.NewLine, " / ")}";
                    testResultText.Foreground = (Brush)FindResource("AccentGreenBrush");
                }
                else
                {
                    testResultText.Text = $"✕ 验证失败 ({res.ElapsedMs}ms)：{res.ErrorMessage ?? "未识别出文字"}";
                    testResultText.Foreground = new SolidColorBrush(Color.FromRgb(239, 68, 68));
                }
            });
            testBtn.Margin = new Thickness(0, 0, 8, 4);

            btnRow.Children.Add(saveBtn);
            btnRow.Children.Add(testBtn);

            if (cfg.OcrServices.Count > 1)
            {
                var delBtn = CreateButton("删除此服务", (_, _) =>
                {
                    _store.UpdatePortable(c =>
                    {
                        var remaining = c.Translation.OcrServices.Where(o => o.Id != selectedOcr.Id).ToList();
                        if (remaining.Count > 0 && remaining.All(o => !o.Enabled))
                        {
                            remaining[0] = remaining[0] with { Enabled = true };
                        }

                        return c with { Translation = c.Translation with { OcrServices = remaining } };
                    });
                    _selectedOcrServiceId = null;
                    RenderTranslationSubPage();
                });
                btnRow.Children.Add(delBtn);
            }

            rightStack.Children.Add(btnRow);
            rightStack.Children.Add(testResultText);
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

    private void MoveOcrService(int fromIdx, int toIdx)
    {
        _store.UpdatePortable(c =>
        {
            var list = c.Translation.OcrServices.ToList();
            if (fromIdx < 0 || toIdx < 0 || fromIdx >= list.Count || toIdx >= list.Count) return c;
            (list[fromIdx], list[toIdx]) = (list[toIdx], list[fromIdx]);
            return c with { Translation = c.Translation with { OcrServices = list } };
        });
        RenderTranslationSubPage();
    }

    private void UpdateOcrService(string id, Func<OcrServiceConfig, OcrServiceConfig> mutator)
    {
        _store.UpdatePortable(c => c with
        {
            Translation = c.Translation with
            {
                OcrServices = c.Translation.OcrServices.Select(s => s.Id == id ? mutator(s) : s).ToList(),
            },
        });
    }

    private static bool IsKeyRequiredProvider(TranslationProviderKind kind) => kind switch
    {
        TranslationProviderKind.YoudaoWebDict => false,
        TranslationProviderKind.IcibaDict => false,
        TranslationProviderKind.GoogleFree => false,
        _ => true,
    };

    private static Border CreateServiceKindBadge(bool requiresKey)
    {
        var bg = requiresKey ? Color.FromRgb(56, 189, 248) : Color.FromRgb(52, 211, 153);
        return new Border
        {
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(6, 1.5, 6, 1.5),
            Background = new SolidColorBrush(bg),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = requiresKey ? "秘钥" : "内置",
                FontSize = 9.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White,
            },
        };
    }

    private (FrameworkElement Control, Func<string> GetValue) CreateSecretInputBox(string initialValue)
    {
        var panel = new DockPanel();
        var isRevealed = false;
        var passwordBox = new PasswordBox
        {
            Password = initialValue ?? string.Empty,
            Height = 30,
            Padding = new Thickness(8, 4, 8, 4),
            FontSize = 12.5,
            VerticalContentAlignment = VerticalAlignment.Center,
            Background = (Brush)FindResource("InputBackgroundBrush"),
            BorderBrush = (Brush)FindResource("InputBorderBrush"),
            Foreground = (Brush)FindResource("PrimaryTextBrush"),
        };
        var plainBox = new TextBox
        {
            Text = initialValue ?? string.Empty,
            Height = 30,
            Visibility = Visibility.Collapsed,
        };
        var eyeBtn = new Button
        {
            Content = "👁",
            Width = 34,
            Height = 30,
            Padding = new Thickness(0),
            Margin = new Thickness(6, 0, 0, 0),
            ToolTip = "显示 / 隐藏秘钥",
            Style = (Style)FindResource("SecondaryPillButtonStyle"),
        };
        eyeBtn.Click += (_, _) =>
        {
            if (!isRevealed)
            {
                plainBox.Text = passwordBox.Password;
                passwordBox.Visibility = Visibility.Collapsed;
                plainBox.Visibility = Visibility.Visible;
                isRevealed = true;
            }
            else
            {
                passwordBox.Password = plainBox.Text;
                plainBox.Visibility = Visibility.Collapsed;
                passwordBox.Visibility = Visibility.Visible;
                isRevealed = false;
            }
        };
        DockPanel.SetDock(eyeBtn, Dock.Right);
        panel.Children.Add(eyeBtn);
        var host = new Grid();
        host.Children.Add(passwordBox);
        host.Children.Add(plainBox);
        panel.Children.Add(host);
        return (panel, () => isRevealed ? plainBox.Text : passwordBox.Password);
    }

    private static OcrServiceConfig CreateTemplateOcrService(OcrProviderKind kind) => kind switch
    {
        OcrProviderKind.WindowsOfflineOcr => new() { Name = "Windows 离线文本识别", Kind = kind, Enabled = false, UpscaleSmallImages = true },
        OcrProviderKind.YoudaoOcrApi => new() { Name = "有道智云 OCR", Kind = kind, Enabled = false },
        OcrProviderKind.BaiduOcrApi => new() { Name = "百度智能云高精度 OCR", Kind = kind, Enabled = false, UseHighAccuracy = true },
        OcrProviderKind.TencentOcrApi => new() { Name = "腾讯云高精度 OCR", Kind = kind, Enabled = false, UseHighAccuracy = true },
        OcrProviderKind.OpenAiVisionOcr => new()
        {
            Name = "多模态大模型 OCR",
            Kind = kind,
            Enabled = false,
            EndpointUrl = "https://api.openai.com/v1/chat/completions",
            ModelName = "gpt-4o-mini",
            CustomSystemPrompt = "请准确识别图片中的全部文字，按原文顺序输出，不要附加解释。",
        },
        _ => new() { Name = "自定义 HTTP OCR", Kind = kind, Enabled = false },
    };

    private static string FormatOcrProviderLabel(OcrProviderKind kind) => kind switch
    {
        OcrProviderKind.WindowsOfflineOcr => "Windows 原生离线识别",
        OcrProviderKind.YoudaoOcrApi => "有道智云 OCR API",
        OcrProviderKind.BaiduOcrApi => "百度智能云 OCR API",
        OcrProviderKind.TencentOcrApi => "腾讯云 OCR API",
        OcrProviderKind.OpenAiVisionOcr => "多模态大模型视觉 OCR",
        OcrProviderKind.CustomHttpOcr => "自定义 HTTP OCR 接口",
        _ => kind.ToString(),
    };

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
        TranslationProviderKind.YoudaoWebDict => "有道词典（免秘钥体验版）",
        TranslationProviderKind.YoudaoApi => "有道翻译官方 API（APP Key + 秘钥）",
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
