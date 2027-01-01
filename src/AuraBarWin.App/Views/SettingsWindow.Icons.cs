using System.Windows;
using System.Windows.Controls;
using AuraBarWin.Core.Settings;

namespace AuraBarWin.App.Views;

public partial class SettingsWindow
{
    private UIElement BuildTaskbarIconsPage()
    {
        var page = CreatePage();
        page.Children.Add(CreateCard(
            CreateNote("直接控制 Win10 原生图标列表，保留右键菜单、窗口预览和拖动排序。当前支持主显示器的横向任务栏。"),
            CreateToggleRow("icons.center", "任务栏图标动态居中", "固定、取消固定、打开或关闭窗口导致图标区域变化时，自动在剩余可用空间内居中。", (_, _) => ApplyTaskbarIconSettings()),
            CreateNote("避让始终自动开启：频谱和监控条位于左侧、右侧或中间时都会占用对应区域；空间不足时回退原生布局。")));

        page.Children.Add(CreateCard(
            CreateNote("动画与位置"),
            CreateToggleRow("icons.animation", "启用平滑动画", "图标数量或可用空间变化时使用缓动过渡，关闭后立即移动。", (_, _) => ApplyTaskbarIconSettings()),
            CreateSliderRow("icons.duration", "动画时长", "支持 80–400 毫秒，默认 180 毫秒。", 80, 400, 10, (_, _) => ApplyTaskbarIconSettings()),
            CreateSliderRow("icons.offset", "水平位置微调", "在自动居中结果上额外偏移，正值向右、负值向左。", -200, 200, 1, (_, _) => ApplyTaskbarIconSettings()),
            CreateNote("使用前请先关闭动态居中，在任务栏“工具栏”菜单中取消用于撑开图标的空白文件夹，再重新开启动态居中。")));
        return page;
    }

    private void SyncTaskbarIconControls()
    {
        var settings = _store.Portable.TaskbarIcons;
        SetToggle("icons.center", settings.DynamicCentering);
        SetToggle("icons.animation", settings.SmoothAnimation);
        SetSlider("icons.offset", settings.HorizontalOffset, $"{settings.HorizontalOffset:0}px");
        SetSlider("icons.duration", settings.AnimationDurationMs, $"{settings.AnimationDurationMs:0}ms");
    }

    private void ApplyTaskbarIconSettings()
    {
        if (_isInitializing)
        {
            return;
        }

        var current = _store.Portable.TaskbarIcons;
        Control<TextBlock>("icons.offset.text").Text = $"{GetSlider("icons.offset"):0}px";
        Control<TextBlock>("icons.duration.text").Text = $"{GetSlider("icons.duration"):0}ms";
        _store.UpdatePortable(snapshot => snapshot with
        {
            TaskbarIcons = current with
            {
                DynamicCentering = GetToggle("icons.center"),
                SmoothAnimation = GetToggle("icons.animation"),
                HorizontalOffset = GetSlider("icons.offset"),
                AnimationDurationMs = GetSlider("icons.duration"),
            },
        });
    }
}
