using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using AuraBarWin.Core.Brightness;
using AuraBarWin.Core.Clipboard;
using AuraBarWin.Core.Translation;

namespace AuraBarWin.Native.Services;

public enum ProductivityAction
{
    ClipboardTogglePanel = 1,
    ClipboardToggleStack = 2,
    ClipboardStackSinglePaste = 3,
    ClipboardToggleQuickReply = 4,
    TranslateSelection = 5,
    TranslateSnip = 6,
    TranslateInput = 7,
    OcrSnip = 8,
    OcrSilent = 9,
}

public sealed class ProductivityHotkeyService : IDisposable
{
    private const int WmHotKey = 0x0312;
    private const int WhKeyboardLl = 13;
    private const int WmKeyDown = 0x0100;
    private const int WmKeyUp = 0x0101;
    private const int WmSysKeyDown = 0x0104;
    private const int WmSysKeyUp = 0x0105;
    private const int ErrorHotkeyAlreadyRegistered = 1409;

    private sealed class HotkeyMessageWindow(ProductivityHotkeyService owner) : NativeWindow
    {
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmHotKey)
            {
                owner.HandleHotKeyMessage(m.WParam.ToInt32());
            }

            base.WndProc(ref m);
        }
    }

    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct KbdLlHookStruct
    {
        public uint VkCode;
        public uint ScanCode;
        public uint Flags;
        public uint Time;
        public UIntPtr DwExtraInfo;
    }

    private readonly HotkeyMessageWindow _window;
    private readonly Dictionary<int, ProductivityAction> _registeredHotkeys = [];
    private readonly HashSet<string> _registeredCombos = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _registrationConflicts = new(StringComparer.OrdinalIgnoreCase);
    private readonly LowLevelKeyboardProc _keyboardProc;
    private IntPtr _keyboardHook = IntPtr.Zero;
    private int _nextHotkeyId = 4000;
    private bool _disposed;

    private ClipboardDoubleTapModifier _doubleTapModifier = ClipboardDoubleTapModifier.None;
    private List<string> _hotkeyBlacklist = [];
    private bool _otherKeyPressedDuringModifier;
    private bool _modifierCurrentlyDown;
    private DateTimeOffset _lastModifierReleaseUtc = DateTimeOffset.MinValue;

    public event Action<ProductivityAction>? ActionTriggered;
    public IReadOnlyDictionary<string, string> RegistrationConflicts => _registrationConflicts;

    public bool OwnsCombo(string? normalizedHotkey) =>
        !string.IsNullOrWhiteSpace(normalizedHotkey) &&
        _registeredCombos.Contains(normalizedHotkey);

    public ProductivityHotkeyService()
    {
        _keyboardProc = KeyboardHookCallback;
        _window = new HotkeyMessageWindow(this);
        _window.CreateHandle(new CreateParams
        {
            Caption = "AuraBarWin_ProductivityHotkeyHost",
            Parent = new IntPtr(-3),
        });
    }

    public void ApplySettings(ClipboardSettings clipboard, TranslationSettings translation)
    {
        if (_disposed)
        {
            return;
        }

        UnregisterAll();
        _registrationConflicts.Clear();
        _hotkeyBlacklist = clipboard.HotkeyBlacklistProcesses?.ToList() ?? [];
        _doubleTapModifier = clipboard.Enabled ? clipboard.DoubleTapModifier : ClipboardDoubleTapModifier.None;
        UpdateDoubleTapHook(_doubleTapModifier != ClipboardDoubleTapModifier.None);

        if (clipboard.Enabled)
        {
            TryRegister(clipboard.TogglePanelHotkey, ProductivityAction.ClipboardTogglePanel);
            TryRegister(clipboard.ToggleStackHotkey, ProductivityAction.ClipboardToggleStack);
            TryRegister(clipboard.StackSinglePasteHotkey, ProductivityAction.ClipboardStackSinglePaste);
            TryRegister(clipboard.ToggleQuickReplyHotkey, ProductivityAction.ClipboardToggleQuickReply);
        }

        if (translation.Enabled)
        {
            TryRegister(translation.SelectionTranslateHotkey, ProductivityAction.TranslateSelection);
            TryRegister(translation.SnipTranslateHotkey, ProductivityAction.TranslateSnip);
            TryRegister(translation.InputTranslateHotkey, ProductivityAction.TranslateInput);
            TryRegister(translation.SnipOcrHotkey, ProductivityAction.OcrSnip);
            TryRegister(translation.SilentOcrHotkey, ProductivityAction.OcrSilent);
        }
    }

    private void TryRegister(string? hotkey, ProductivityAction action)
    {
        if (string.IsNullOrWhiteSpace(hotkey) || _window.Handle == IntPtr.Zero)
        {
            return;
        }

        var normalized = HotkeyStringParser.Normalize(hotkey);
        if (!HotkeyStringParser.TryParseCombo(normalized, out var mods, out var vk))
        {
            return;
        }

        var id = _nextHotkeyId++;
        if (RegisterHotKey(_window.Handle, id, mods | HotkeyStringParser.ModNoRepeat, vk))
        {
            _registeredHotkeys[id] = action;
            _registeredCombos.Add(normalized);
        }
        else
        {
            var errorCode = Marshal.GetLastWin32Error();
            _registrationConflicts[normalized] = errorCode == ErrorHotkeyAlreadyRegistered
                ? "全局冲突：该快捷键已被 Windows 或其他正在运行的程序占用。"
                : $"全局热键注册失败（Win32 错误码 {errorCode}），可能已被系统或其他程序占用。";
        }
    }

    private void UnregisterAll()
    {
        if (_window.Handle != IntPtr.Zero)
        {
            foreach (var id in _registeredHotkeys.Keys)
            {
                UnregisterHotKey(_window.Handle, id);
            }
        }

        _registeredHotkeys.Clear();
        _registeredCombos.Clear();
    }

    private void HandleHotKeyMessage(int id)
    {
        if (!_registeredHotkeys.TryGetValue(id, out var action))
        {
            return;
        }

        if (IsForegroundProcessBlacklisted())
        {
            return;
        }

        ActionTriggered?.Invoke(action);
    }

    private void UpdateDoubleTapHook(bool enabled)
    {
        if (enabled && _keyboardHook == IntPtr.Zero)
        {
            using var curProcess = Process.GetCurrentProcess();
            using var curModule = curProcess.MainModule;
            var hModule = curModule is not null ? GetModuleHandle(curModule.ModuleName) : IntPtr.Zero;
            _keyboardHook = SetWindowsHookEx(WhKeyboardLl, _keyboardProc, hModule, 0);
        }
        else if (!enabled && _keyboardHook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_keyboardHook);
            _keyboardHook = IntPtr.Zero;
        }
    }

    private IntPtr KeyboardHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && _doubleTapModifier != ClipboardDoubleTapModifier.None)
        {
            var msg = wParam.ToInt32();
            var info = Marshal.PtrToStructure<KbdLlHookStruct>(lParam);
            var isTarget = IsMatchingModifierKey(info.VkCode, _doubleTapModifier);

            if (msg is WmKeyDown or WmSysKeyDown)
            {
                if (isTarget)
                {
                    if (!_modifierCurrentlyDown)
                    {
                        _modifierCurrentlyDown = true;
                        _otherKeyPressedDuringModifier = false;
                    }
                }
                else
                {
                    _otherKeyPressedDuringModifier = true;
                    _lastModifierReleaseUtc = DateTimeOffset.MinValue;
                }
            }
            else if (msg is WmKeyUp or WmSysKeyUp)
            {
                if (isTarget)
                {
                    _modifierCurrentlyDown = false;
                    if (!_otherKeyPressedDuringModifier)
                    {
                        var now = DateTimeOffset.UtcNow;
                        if ((now - _lastModifierReleaseUtc).TotalMilliseconds <= 320)
                        {
                            _lastModifierReleaseUtc = DateTimeOffset.MinValue;
                            if (!IsForegroundProcessBlacklisted())
                            {
                                ActionTriggered?.Invoke(ProductivityAction.ClipboardTogglePanel);
                            }
                        }
                        else
                        {
                            _lastModifierReleaseUtc = now;
                        }
                    }
                }
            }
        }

        return CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
    }

    private static bool IsMatchingModifierKey(uint vkCode, ClipboardDoubleTapModifier target) => target switch
    {
        ClipboardDoubleTapModifier.Ctrl => vkCode is 0xA2 or 0xA3 or 0x11,
        ClipboardDoubleTapModifier.Alt => vkCode is 0xA4 or 0xA5 or 0x12,
        ClipboardDoubleTapModifier.Shift => vkCode is 0xA0 or 0xA1 or 0x10,
        _ => false,
    };

    private bool IsForegroundProcessBlacklisted()
    {
        if (_hotkeyBlacklist.Count == 0)
        {
            return false;
        }

        var processName = ClipboardNativeService.GetForegroundProcessName();
        return ClipboardHistoryPolicy.IsProcessBlacklisted(processName, _hotkeyBlacklist);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        UnregisterAll();
        UpdateDoubleTapHook(false);
        if (_window.Handle != IntPtr.Zero)
        {
            _window.DestroyHandle();
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);
}
