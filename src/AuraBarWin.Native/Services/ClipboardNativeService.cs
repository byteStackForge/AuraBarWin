using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using AuraBarWin.Core.Clipboard;

namespace AuraBarWin.Native.Services;

public sealed class ClipboardNativeService : IDisposable
{
    private const int WmClipboardUpdate = 0x031D;
    private const ushort VkControl = 0x11;
    private const ushort VkShift = 0x10;
    private const ushort VkMenu = 0x12;
    private const ushort VkLWin = 0x5B;
    private const ushort VkRWin = 0x5C;
    private const ushort VkC = 0x43;
    private const ushort VkV = 0x56;
    private const uint KeyEventFKeyUp = 0x0002;

    private sealed class ClipboardListenerWindow(ClipboardNativeService owner) : NativeWindow
    {
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WmClipboardUpdate)
            {
                owner.OnClipboardUpdated();
            }

            base.WndProc(ref m);
        }
    }

    private sealed class SuppressionScope(ClipboardNativeService owner) : IDisposable
    {
        private int _disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                owner.EndSilentSuppression();
            }
        }
    }

    private readonly ClipboardListenerWindow _window;
    private readonly string _imagesDirectory;
    private int _suppressionDepth;
    private DateTimeOffset _suppressUntilUtc = DateTimeOffset.MinValue;
    private bool _enabled;
    private bool _listenerRegistered;
    private bool _disposed;
    private List<string> _captureBlacklist = [];

    public event Action<ClipboardItem>? ClipboardCaptured;

    public ClipboardNativeService(string clipboardDataDirectory)
    {
        _imagesDirectory = Path.Combine(clipboardDataDirectory, "images");
        Directory.CreateDirectory(_imagesDirectory);

        _window = new ClipboardListenerWindow(this);
        _window.CreateHandle(new CreateParams
        {
            Caption = "AuraBarWin_ClipboardMonitorHost",
            Parent = new IntPtr(-3),
        });
    }

    public string ImagesDirectory => _imagesDirectory;

    public void Configure(ClipboardSettings settings)
    {
        if (_disposed)
        {
            return;
        }

        _captureBlacklist = settings.CaptureBlacklistProcesses?.ToList() ?? [];
        _enabled = settings.Enabled;

        if (_enabled && !_listenerRegistered && _window.Handle != IntPtr.Zero)
        {
            _listenerRegistered = AddClipboardFormatListener(_window.Handle);
        }
        else if (!_enabled && _listenerRegistered && _window.Handle != IntPtr.Zero)
        {
            RemoveClipboardFormatListener(_window.Handle);
            _listenerRegistered = false;
        }
    }

    public IDisposable BeginSilentSuppression(int trailingGraceMs = 260)
    {
        Interlocked.Increment(ref _suppressionDepth);
        _suppressUntilUtc = DateTimeOffset.UtcNow.AddMilliseconds(trailingGraceMs);
        return new SuppressionScope(this);
    }

    private void EndSilentSuppression()
    {
        _suppressUntilUtc = DateTimeOffset.UtcNow.AddMilliseconds(260);
        Interlocked.Decrement(ref _suppressionDepth);
    }

    private bool IsSuppressed =>
        Volatile.Read(ref _suppressionDepth) > 0 || DateTimeOffset.UtcNow < _suppressUntilUtc;

    private void OnClipboardUpdated()
    {
        if (!_enabled || _disposed || IsSuppressed)
        {
            return;
        }

        var (processName, appName, exePath) = GetSourceApplicationInfo();
        if (ClipboardHistoryPolicy.IsProcessBlacklisted(processName, _captureBlacklist))
        {
            return;
        }

        var captured = TryCaptureCurrentClipboard(processName, appName, exePath);
        if (captured is not null)
        {
            ClipboardCaptured?.Invoke(captured);
        }
    }

    private ClipboardItem? TryCaptureCurrentClipboard(string processName, string appName, string? exePath)
    {
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                if (Clipboard.ContainsFileDropList())
                {
                    var dropList = Clipboard.GetFileDropList();
                    var files = new List<string>(dropList.Count);
                    foreach (string? file in dropList)
                    {
                        if (!string.IsNullOrWhiteSpace(file))
                        {
                            files.Add(file);
                        }
                    }

                    if (files.Count > 0)
                    {
                        var hash = ClipboardHistoryPolicy.ComputeHash(ClipboardItemKind.Files, string.Empty, files);
                        var summary = string.Join(Environment.NewLine, files);
                        return new ClipboardItem
                        {
                            Kind = ClipboardItemKind.Files,
                            TextContent = summary,
                            FilePaths = files,
                            ContentHash = hash,
                            SourceAppName = appName,
                            SourceProcessName = processName,
                            SourceExecutablePath = exePath,
                            SizeBytes = Encoding.UTF8.GetByteCount(summary),
                        };
                    }
                }

                if (Clipboard.ContainsImage())
                {
                    using var image = Clipboard.GetImage();
                    if (image is not null)
                    {
                        using var ms = new MemoryStream();
                        image.Save(ms, ImageFormat.Png);
                        var bytes = ms.ToArray();
                        var hash = ClipboardHistoryPolicy.ComputeHash(ClipboardItemKind.Image, string.Empty, null, bytes);
                        var fileName = $"{hash[..16]}.png";
                        var fullPath = Path.Combine(_imagesDirectory, fileName);
                        if (!File.Exists(fullPath))
                        {
                            File.WriteAllBytes(fullPath, bytes);
                        }

                        return new ClipboardItem
                        {
                            Kind = ClipboardItemKind.Image,
                            TextContent = $"图片 {image.Width}×{image.Height}",
                            ImageRelativePath = fileName,
                            ImageWidth = image.Width,
                            ImageHeight = image.Height,
                            ContentHash = hash,
                            SourceAppName = appName,
                            SourceProcessName = processName,
                            SourceExecutablePath = exePath,
                            SizeBytes = bytes.Length,
                        };
                    }
                }

                if (Clipboard.ContainsText(TextDataFormat.UnicodeText))
                {
                    var text = Clipboard.GetText(TextDataFormat.UnicodeText);
                    if (string.IsNullOrEmpty(text))
                    {
                        return null;
                    }

                    var rtf = Clipboard.ContainsText(TextDataFormat.Rtf) ? Clipboard.GetText(TextDataFormat.Rtf) : null;
                    var html = Clipboard.ContainsText(TextDataFormat.Html) ? Clipboard.GetText(TextDataFormat.Html) : null;
                    var kind = ClipboardHistoryPolicy.ClassifyTextKind(text, !string.IsNullOrWhiteSpace(rtf) || !string.IsNullOrWhiteSpace(html));
                    var hash = ClipboardHistoryPolicy.ComputeHash(kind, text);
                    long size = Encoding.UTF8.GetByteCount(text)
                                + (rtf is not null ? Encoding.UTF8.GetByteCount(rtf) : 0)
                                + (html is not null ? Encoding.UTF8.GetByteCount(html) : 0);

                    return new ClipboardItem
                    {
                        Kind = kind,
                        TextContent = text,
                        RtfContent = rtf,
                        HtmlContent = html,
                        ContentHash = hash,
                        SourceAppName = appName,
                        SourceProcessName = processName,
                        SourceExecutablePath = exePath,
                        SizeBytes = size,
                    };
                }

                return null;
            }
            catch (ExternalException)
            {
                Thread.Sleep(25);
            }
            catch
            {
                return null;
            }
        }

        return null;
    }

    public bool WriteItemToClipboard(ClipboardItem item, bool plainTextOnly, string? overrideText = null)
    {
        using var _ = BeginSilentSuppression(350);
        for (var attempt = 0; attempt < 4; attempt++)
        {
            try
            {
                if (overrideText is not null)
                {
                    Clipboard.SetText(overrideText, TextDataFormat.UnicodeText);
                    return true;
                }

                if (item.Kind == ClipboardItemKind.Image && !string.IsNullOrWhiteSpace(item.ImageRelativePath))
                {
                    var fullPath = Path.Combine(_imagesDirectory, item.ImageRelativePath);
                    if (File.Exists(fullPath))
                    {
                        using var bmp = new Bitmap(fullPath);
                        Clipboard.SetImage(bmp);
                        return true;
                    }
                }

                if (item.Kind == ClipboardItemKind.Files && item.FilePaths.Count > 0)
                {
                    if (plainTextOnly)
                    {
                        Clipboard.SetText(string.Join(Environment.NewLine, item.FilePaths), TextDataFormat.UnicodeText);
                        return true;
                    }

                    var existing = item.FilePaths.Where(path => File.Exists(path) || Directory.Exists(path)).ToList();
                    if (existing.Count > 0)
                    {
                        var collection = new System.Collections.Specialized.StringCollection();
                        collection.AddRange(existing.ToArray());
                        Clipboard.SetFileDropList(collection);
                        return true;
                    }
                }

                if (!plainTextOnly && (!string.IsNullOrWhiteSpace(item.RtfContent) || !string.IsNullOrWhiteSpace(item.HtmlContent)))
                {
                    var dataObj = new DataObject();
                    dataObj.SetData(DataFormats.UnicodeText, true, item.TextContent);
                    if (!string.IsNullOrWhiteSpace(item.RtfContent))
                    {
                        dataObj.SetData(DataFormats.Rtf, true, item.RtfContent);
                    }

                    if (!string.IsNullOrWhiteSpace(item.HtmlContent))
                    {
                        dataObj.SetData(DataFormats.Html, true, item.HtmlContent);
                    }

                    Clipboard.SetDataObject(dataObj, true);
                    return true;
                }

                Clipboard.SetText(item.TextContent ?? string.Empty, TextDataFormat.UnicodeText);
                return true;
            }
            catch (ExternalException)
            {
                Thread.Sleep(25);
            }
            catch
            {
                return false;
            }
        }

        return false;
    }

    public bool WritePlainTextSilent(string text)
    {
        using var _ = BeginSilentSuppression(350);
        for (var attempt = 0; attempt < 4; attempt++)
        {
            try
            {
                Clipboard.SetText(text ?? string.Empty, TextDataFormat.UnicodeText);
                return true;
            }
            catch (ExternalException)
            {
                Thread.Sleep(25);
            }
            catch
            {
                return false;
            }
        }

        return false;
    }

    public static IntPtr CaptureForegroundWindow() => GetForegroundWindow();

    public static async Task RestoreFocusAndPasteAsync(IntPtr targetHwnd, int delayMs = 60)
    {
        if (targetHwnd != IntPtr.Zero && IsWindow(targetHwnd))
        {
            ForceForegroundWindow(targetHwnd);
        }

        await Task.Delay(Math.Clamp(delayMs, 20, 400));
        SendKeyCombo(VkControl, VkV);
    }

    public async Task<string?> CaptureSelectedTextViaClipboardAsync(int maxWaitMs = 240)
    {
        string? savedText = null;
        var hadText = false;
        try
        {
            if (Clipboard.ContainsText(TextDataFormat.UnicodeText))
            {
                savedText = Clipboard.GetText(TextDataFormat.UnicodeText);
                hadText = true;
            }
        }
        catch
        {
        }

        using var _ = BeginSilentSuppression(550);
        var beforeSeq = GetClipboardSequenceNumber();
        SendKeyCombo(VkControl, VkC);

        var waited = 0;
        const int step = 20;
        while (waited < maxWaitMs)
        {
            await Task.Delay(step);
            waited += step;
            if (GetClipboardSequenceNumber() != beforeSeq)
            {
                break;
            }
        }

        string? captured = null;
        try
        {
            if (GetClipboardSequenceNumber() != beforeSeq && Clipboard.ContainsText(TextDataFormat.UnicodeText))
            {
                captured = Clipboard.GetText(TextDataFormat.UnicodeText);
            }
        }
        catch
        {
        }

        if (hadText && savedText is not null)
        {
            try
            {
                Clipboard.SetText(savedText, TextDataFormat.UnicodeText);
            }
            catch
            {
            }
        }

        return string.IsNullOrWhiteSpace(captured) ? null : captured;
    }

    public static bool TryGetInputCaretScreenPoint(out Point point)
    {
        point = Point.Empty;
        var foreground = GetForegroundWindow();
        if (foreground == IntPtr.Zero)
        {
            return false;
        }

        var threadId = GetWindowThreadProcessId(foreground, out _);
        var info = new GuiThreadInfo { CbSize = (uint)Marshal.SizeOf<GuiThreadInfo>() };
        if (!GetGUIThreadInfo(threadId, ref info) || info.HwndCaret == IntPtr.Zero)
        {
            return false;
        }

        var pt = new NativePoint { X = info.RcCaret.Left, Y = info.RcCaret.Bottom };
        if (!ClientToScreen(info.HwndCaret, ref pt))
        {
            return false;
        }

        point = new Point(pt.X, pt.Y);
        return true;
    }

    public static string GetForegroundProcessName()
    {
        var (processName, _, _) = GetSourceApplicationInfo();
        return processName;
    }

    public static IReadOnlyList<string> GetRunningWindowProcessNames()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                if (proc.MainWindowHandle != IntPtr.Zero && !string.IsNullOrWhiteSpace(proc.ProcessName))
                {
                    names.Add(proc.ProcessName);
                }
            }
            catch
            {
            }
            finally
            {
                proc.Dispose();
            }
        }

        return names.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static void PlayCopyFeedbackSound()
    {
        try
        {
            SystemSounds.Asterisk.Play();
        }
        catch
        {
        }
    }

    private static (string ProcessName, string AppName, string? ExePath) GetSourceApplicationInfo()
    {
        try
        {
            var hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero)
            {
                hwnd = GetClipboardOwner();
            }

            if (hwnd == IntPtr.Zero)
            {
                return ("Unknown", "未知应用", null);
            }

            _ = GetWindowThreadProcessId(hwnd, out var pid);
            if (pid == 0)
            {
                return ("Unknown", "未知应用", null);
            }

            using var proc = Process.GetProcessById((int)pid);
            var processName = proc.ProcessName ?? "Unknown";
            string? exePath = null;
            var friendlyName = processName;
            try
            {
                exePath = proc.MainModule?.FileName;
                var desc = proc.MainModule?.FileVersionInfo.FileDescription;
                if (!string.IsNullOrWhiteSpace(desc))
                {
                    friendlyName = desc.Trim();
                }
            }
            catch
            {
            }

            return (processName, friendlyName, exePath);
        }
        catch
        {
            return ("Unknown", "未知应用", null);
        }
    }

    private static void ForceForegroundWindow(IntPtr hwnd)
    {
        var currentForeground = GetForegroundWindow();
        var currentThread = GetCurrentThreadId();
        var fgThread = currentForeground != IntPtr.Zero ? GetWindowThreadProcessId(currentForeground, out _) : 0;
        var targetThread = GetWindowThreadProcessId(hwnd, out _);

        if (fgThread != 0 && fgThread != currentThread)
        {
            AttachThreadInput(currentThread, fgThread, true);
        }

        if (targetThread != 0 && targetThread != currentThread)
        {
            AttachThreadInput(currentThread, targetThread, true);
        }

        SetForegroundWindow(hwnd);
        BringWindowToTop(hwnd);

        if (targetThread != 0 && targetThread != currentThread)
        {
            AttachThreadInput(currentThread, targetThread, false);
        }

        if (fgThread != 0 && fgThread != currentThread)
        {
            AttachThreadInput(currentThread, fgThread, false);
        }
    }

    private static void SendKeyCombo(ushort modifierVk, ushort keyVk)
    {
        var inputs = new[]
        {
            MakeKeyInput(VkMenu, KeyEventFKeyUp),
            MakeKeyInput(VkShift, KeyEventFKeyUp),
            MakeKeyInput(VkLWin, KeyEventFKeyUp),
            MakeKeyInput(VkRWin, KeyEventFKeyUp),
            MakeKeyInput(modifierVk, 0),
            MakeKeyInput(keyVk, 0),
            MakeKeyInput(keyVk, KeyEventFKeyUp),
            MakeKeyInput(modifierVk, KeyEventFKeyUp),
        };
        _ = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>());
    }

    private static Input MakeKeyInput(ushort vk, uint flags) => new()
    {
        Type = 1,
        Union = new InputUnion
        {
            Ki = new KeyboardInput
            {
                Vk = vk,
                Scan = 0,
                Flags = flags,
                Time = 0,
                ExtraInfo = IntPtr.Zero,
            },
        },
    };

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_listenerRegistered && _window.Handle != IntPtr.Zero)
        {
            RemoveClipboardFormatListener(_window.Handle);
            _listenerRegistered = false;
        }

        if (_window.Handle != IntPtr.Zero)
        {
            _window.DestroyHandle();
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X; public int Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left; public int Top; public int Right; public int Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct GuiThreadInfo
    {
        public uint CbSize;
        public uint Flags;
        public IntPtr HwndActive;
        public IntPtr HwndFocus;
        public IntPtr HwndCapture;
        public IntPtr HwndMenuOwner;
        public IntPtr HwndMoveSize;
        public IntPtr HwndCaret;
        public NativeRect RcCaret;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input { public uint Type; public InputUnion Union; }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MouseInput Mi;
        [FieldOffset(0)] public KeyboardInput Ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int Dx;
        public int Dy;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort Vk;
        public ushort Scan;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AddClipboardFormatListener(IntPtr hwnd);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern IntPtr GetClipboardOwner();

    [DllImport("user32.dll")]
    private static extern uint GetClipboardSequenceNumber();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, [MarshalAs(UnmanagedType.Bool)] bool fAttach);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BringWindowToTop(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetGUIThreadInfo(uint idThread, ref GuiThreadInfo lpgui);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ClientToScreen(IntPtr hWnd, ref NativePoint lpPoint);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, Input[] pInputs, int cbSize);
}
