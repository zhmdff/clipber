using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Clipber.Models;
using Serilog;

namespace Clipber.Services;

public class ClipboardMonitor : IDisposable
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool AddClipboardFormatListener(IntPtr hwnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    private const int WM_CLIPBOARDUPDATE = 0x031D;

    private HwndSource? _hwndSource;
    private readonly IStorageService _storage;
    private string? _lastHash;
    private List<string> _excludedApps = new();

    public event EventHandler<ClipEntry>? ClipCaptured;

    public ClipboardMonitor(IStorageService storage)
    {
        _storage = storage;
    }

    public async Task StartAsync()
    {
        var excluded = await _storage.GetSettingAsync("ExcludedApps") ?? "[]";
        try
        {
            _excludedApps = System.Text.Json.JsonSerializer.Deserialize<List<string>>(excluded) ?? new();
        }
        catch
        {
            _excludedApps = new();
        }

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
        if (AddClipboardFormatListener(_hwndSource.Handle))
            Log.Information("Clipboard listener started");
        else
            Log.Error("Clipboard listener failed with Win32 error {Error}", Marshal.GetLastWin32Error());
    }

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
            var fgHwnd = GetForegroundWindow();
            GetWindowThreadProcessId(fgHwnd, out uint pid);
            string? sourceApp = null;
            try
            {
                var proc = Process.GetProcessById((int)pid);
                sourceApp = proc.ProcessName;
            }
            catch
            {
            }

            if (sourceApp != null && _excludedApps.Any(a => string.Equals(a, sourceApp, StringComparison.OrdinalIgnoreCase)))
                return;

            if (string.Equals(sourceApp, "Clipber", StringComparison.OrdinalIgnoreCase))
                return;

            ClipEntry? entry = null;

            await Application.Current.Dispatcher.InvokeAsync(() =>
            {
                entry = ReadClipboard(sourceApp);
            });

            if (entry is null) return;

            var hash = ComputeHash(entry);
            if (hash == _lastHash) return;
            _lastHash = hash;
            entry.ContentHash = hash;

            var opName = entry.Type == ClipType.Image ? "capture.image" : "capture.text";
            using (Perf.Measure(opName))
            {
                await _storage.SaveAsync(entry);
            }

            ClipCaptured?.Invoke(this, entry);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "ClipboardMonitor error: {Message}", ex.Message);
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
            Log.Warning(ex, "ClipboardMonitor ReadClipboard error: {Message}", ex.Message);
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

    private static byte[] BitmapSourceToBytes(BitmapSource? image)
    {
        if (image is null) return Array.Empty<byte>();

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = new System.IO.MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    public void ReloadExcludedApps(IEnumerable<string> apps)
    {
        _excludedApps = apps.ToList();
    }

    public void Dispose()
    {
        if (_hwndSource is not null)
        {
            RemoveClipboardFormatListener(_hwndSource.Handle);
            _hwndSource.RemoveHook(WndProc);
            _hwndSource.Dispose();
            _hwndSource = null;
        }
    }
}
