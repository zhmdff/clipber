using Clipber.Models;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Interop;

namespace Clipber.Services;

/// <summary>
/// Listens for clipboard changes via Win32 AddClipboardFormatListener.
/// Fires <see cref="ClipCaptured"/> when new, unique content is detected.
/// </summary>
public class ClipboardMonitor : IDisposable
{
    // ── Win32 ────────────────────────────────────────────────────────────────
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool AddClipboardFormatListener(IntPtr hwnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    private const int WM_CLIPBOARDUPDATE = 0x031D;

    // ── Fields ───────────────────────────────────────────────────────────────
    private HwndSource? _hwndSource;
    private readonly IStorageService _storage;
    private string? _lastHash;
    private List<string> _excludedApps = new();

    public event EventHandler<ClipEntry>? ClipCaptured;

    // ── Init ─────────────────────────────────────────────────────────────────
    public ClipboardMonitor(IStorageService storage)
    {
        _storage = storage;
    }

    public async Task StartAsync()
    {
        // Load excluded apps from settings
        var excluded = await _storage.GetSettingAsync("ExcludedApps") ?? "[]";
        try { _excludedApps = System.Text.Json.JsonSerializer.Deserialize<List<string>>(excluded) ?? new(); }
        catch { _excludedApps = new(); }

        // Create hidden Win32 window for message pump
        var parameters = new HwndSourceParameters("ClipboardVaultMonitor")
        {
            WindowStyle = 0,
            Width = 0,
            Height = 0,
            PositionX = -32000,
            PositionY = -32000
        };

        _hwndSource = new HwndSource(parameters);
        _hwndSource.AddHook(WndProc);
        AddClipboardFormatListener(_hwndSource.Handle);
    }

    // ── Message pump ─────────────────────────────────────────────────────────
    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_CLIPBOARDUPDATE)
        {
            handled = true;
            _ = OnClipboardChangedAsync();
        }
        return IntPtr.Zero;
    }

    private async Task OnClipboardChangedAsync()
    {
        try
        {
            // Detect source app
            var fgHwnd = GetForegroundWindow();
            GetWindowThreadProcessId(fgHwnd, out uint pid);
            string? sourceApp = null;
            try
            {
                var proc = Process.GetProcessById((int)pid);
                sourceApp = proc.ProcessName;
            }
            catch { /* process may have exited */ }

            // Skip excluded apps
            if (sourceApp != null && _excludedApps.Any(a =>
                    string.Equals(a, sourceApp, StringComparison.OrdinalIgnoreCase)))
                return;

            // Skip our own app writing back to clipboard
            if (string.Equals(sourceApp, "Clipber", StringComparison.OrdinalIgnoreCase))
                return;

            ClipEntry? entry = null;

            // Must access clipboard on STA thread
            await Application.Current.Dispatcher.InvokeAsync(() =>
            {
                entry = ReadClipboard(sourceApp);
            });

            if (entry is null) return;

            // Duplicate check
            var hash = ComputeHash(entry);
            if (hash == _lastHash) return;
            _lastHash = hash;
            entry.ContentHash = hash;

            await _storage.SaveAsync(entry);
            ClipCaptured?.Invoke(this, entry);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[ClipboardMonitor] Error: {ex.Message}");
        }
    }

    private static ClipEntry? ReadClipboard(string? sourceApp)
    {
        try
        {
            if (Clipboard.ContainsText())
            {
                var text = Clipboard.GetText();
                if (string.IsNullOrWhiteSpace(text)) return null;
                return new ClipEntry
                {
                    TextContent = text,
                    Type = TypeDetector.Detect(text),
                    SourceApp = sourceApp
                };
            }

            if (Clipboard.ContainsImage())
            {
                var img = Clipboard.GetImage();
                var bytes = BitmapSourceToBytes(img);
                return new ClipEntry
                {
                    ImageData = bytes,
                    Type = ClipType.Image,
                    SourceApp = sourceApp
                };
            }

            if (Clipboard.ContainsFileDropList())
            {
                var files = Clipboard.GetFileDropList().Cast<string>().ToArray();
                return new ClipEntry
                {
                    FilePaths = files,
                    TextContent = string.Join(Environment.NewLine, files),
                    Type = ClipType.FilePath,
                    SourceApp = sourceApp
                };
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[ClipboardMonitor] ReadClipboard error: {ex.Message}");
        }
        return null;
    }

    private static string ComputeHash(ClipEntry entry)
    {
        var input = entry.TextContent
            ?? (entry.ImageData != null ? Convert.ToBase64String(entry.ImageData.Take(64).ToArray()) : "")
            ?? string.Join("|", entry.FilePaths ?? Array.Empty<string>());
        var bytes = MD5.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes);
    }

    private static byte[] BitmapSourceToBytes(System.Windows.Media.Imaging.BitmapSource bitmapSource)
    {
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmapSource));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        return ms.ToArray();
    }

    // ── Dispose ──────────────────────────────────────────────────────────────
    public void Dispose()
    {
        if (_hwndSource is not null)
        {
            RemoveClipboardFormatListener(_hwndSource.Handle);
            _hwndSource.Dispose();
            _hwndSource = null;
        }
        GC.SuppressFinalize(this);
    }
}
