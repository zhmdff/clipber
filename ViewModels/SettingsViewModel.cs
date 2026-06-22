using Clipber.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Collections.ObjectModel;
using System.Windows;

namespace Clipber.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    private readonly IStorageService _storage;

    // ── General ───────────────────────────────────────────────────────────────

    [ObservableProperty] private string _theme = "Dark";
    [ObservableProperty] private string _hotkeyDisplay = "Win+Shift+V";
    [ObservableProperty] private string _retentionMode = "Forever";
    [ObservableProperty] private int _retentionDays = 30;
    [ObservableProperty] private int _retentionCount = 500;
    [ObservableProperty] private ObservableCollection<string> _excludedApps = new();
    [ObservableProperty] private bool _launchOnStartup;

    public uint HotkeyModifiers { get; set; } = 0x0008 | 0x0004; // Win + Shift
    public uint HotkeyKey { get; set; } = 0x56; // V

    private const string StartupRegKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppName = "ClipboardVault";

    public SettingsViewModel(IStorageService storage)
    {
        _storage = storage;
        _ = LoadAsync();
    }

    public async Task LoadAsync()
    {
        Theme = await _storage.GetSettingAsync("Theme") ?? "Dark";
        HotkeyDisplay = await _storage.GetSettingAsync("HotkeyDisplay") ?? "Win+Shift+V";
        HotkeyModifiers = uint.TryParse(await _storage.GetSettingAsync("HotkeyModifiers"), out var m) ? m : (0x0008 | 0x0004);
        HotkeyKey = uint.TryParse(await _storage.GetSettingAsync("HotkeyKey"), out var k) ? k : 0x56;

        RetentionMode = await _storage.GetSettingAsync("RetentionMode") ?? "Forever";
        RetentionDays = int.TryParse(await _storage.GetSettingAsync("RetentionDays"), out var d) ? d : 30;
        RetentionCount = int.TryParse(await _storage.GetSettingAsync("RetentionCount"), out var c) ? c : 500;

        var excluded = await _storage.GetSettingAsync("ExcludedApps") ?? "[]";
        try
        {
            var list = System.Text.Json.JsonSerializer.Deserialize<List<string>>(excluded) ?? new();
            ExcludedApps = new ObservableCollection<string>(list);
        }
        catch { ExcludedApps = new(); }

        // Check startup registry
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(StartupRegKey, false);
        LaunchOnStartup = key?.GetValue(AppName) != null;
    }

    // ── Save ─────────────────────────────────────────────────────────────────

    [RelayCommand]
    private async Task Save()
    {
        await _storage.SetSettingAsync("Theme", Theme);
        await _storage.SetSettingAsync("HotkeyDisplay", HotkeyDisplay);
        await _storage.SetSettingAsync("HotkeyModifiers", HotkeyModifiers.ToString());
        await _storage.SetSettingAsync("HotkeyKey", HotkeyKey.ToString());

        await _storage.SetSettingAsync("RetentionMode", RetentionMode);
        await _storage.SetSettingAsync("RetentionDays", RetentionDays.ToString());
        await _storage.SetSettingAsync("RetentionCount", RetentionCount.ToString());
        await _storage.SetSettingAsync("ExcludedApps",
            System.Text.Json.JsonSerializer.Serialize(ExcludedApps.ToList()));

        SetStartup(LaunchOnStartup);

        // Apply theme immediately
        App.ApplyTheme(Theme);

        // Re-register hotkey immediately
        if (Application.Current is App app)
        {
            app.ReRegisterHotkey(HotkeyModifiers, HotkeyKey);
        }

        MessageBox.Show("Settings saved.", "ClipboardVault", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    // ── Clear history ─────────────────────────────────────────────────────────

    [RelayCommand]
    private async Task ClearHistory()
    {
        var result = MessageBox.Show(
            "Clear all non-pinned history? This cannot be undone.",
            "ClipboardVault",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (result == MessageBoxResult.Yes)
            await _storage.ClearAllAsync();
    }

    // ── Excluded apps ─────────────────────────────────────────────────────────

    [RelayCommand]
    private void AddExcludedApp()
    {
        // Simple WPF input dialog
        var dialog = new Views.InputDialog("Add Excluded App",
            "Enter process name to exclude (e.g. 1Password):");

        if (dialog.ShowDialog() == true && !string.IsNullOrWhiteSpace(dialog.Input))
        {
            if (!ExcludedApps.Contains(dialog.Input))
                ExcludedApps.Add(dialog.Input.Trim());
        }
    }

    [RelayCommand]
    private void RemoveExcludedApp(string? app)
    {
        if (app is not null) ExcludedApps.Remove(app);
    }

    // ── Startup registry ──────────────────────────────────────────────────────

    private static void SetStartup(bool enable)
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(StartupRegKey, true);
        if (key is null) return;
        if (enable)
        {
            var exePath = Environment.ProcessPath;
            if (exePath is not null)
            {
                key.SetValue(AppName, exePath);
            }
        }
        else
        {
            key.DeleteValue(AppName, throwOnMissingValue: false);
        }
    }
}
