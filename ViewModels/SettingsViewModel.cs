using Clipber.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Collections.ObjectModel;

namespace Clipber.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    private readonly IStorageService _storage;

    // ── General ───────────────────────────────────────────────────────────────

    [ObservableProperty] private string _theme = "Light";
    [ObservableProperty] private string _hotkeyDisplay = "Win+Shift+V";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ValidationMessage))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private string _retentionMode = "Forever";

    // Nullable: an emptied number box must be visible as invalid, not silently keep the old value.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ValidationMessage))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private int? _retentionDays = 30;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ValidationMessage))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private int? _retentionCount = 500;

    [ObservableProperty] private ObservableCollection<string> _excludedApps = new();
    [ObservableProperty] private bool _launchOnStartup;

    public uint HotkeyModifiers { get; set; } = 0x0008 | 0x0004; // Win + Shift
    public uint HotkeyKey { get; set; } = 0x56; // V

    public string? ValidationMessage => RetentionMode switch
    {
        "Days" when RetentionDays is not >= 1 => "Enter a number of days, 1 or more.",
        "Count" when RetentionCount is not >= 1 => "Enter an item count, 1 or more.",
        _ => null
    };

    public string Version { get; } = $"Version {typeof(SettingsViewModel).Assembly.GetName().Version!.ToString(3)}";

    public Func<string, string, Task<bool>>? Confirm { get; set; }
    public event EventHandler? Saved;

    private bool CanSave => ValidationMessage is null;

    private const string StartupRegKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppName = "ClipboardVault";

    public SettingsViewModel(IStorageService storage)
    {
        _storage = storage;
        _ = LoadAsync();
    }

    public async Task LoadAsync()
    {
        Theme = await _storage.GetSettingAsync("Theme") ?? "Light";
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

    public async Task SaveRetentionAsync()
    {
        await _storage.SetSettingAsync("RetentionMode", RetentionMode);
        // An invalid number never overwrites the stored one.
        if (RetentionDays is >= 1 and var days)
            await _storage.SetSettingAsync("RetentionDays", days.ToString()!);
        if (RetentionCount is >= 1 and var count)
            await _storage.SetSettingAsync("RetentionCount", count.ToString()!);
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task Save()
    {
        await _storage.SetSettingAsync("Theme", Theme);
        await _storage.SetSettingAsync("HotkeyDisplay", HotkeyDisplay);
        await _storage.SetSettingAsync("HotkeyModifiers", HotkeyModifiers.ToString());
        await _storage.SetSettingAsync("HotkeyKey", HotkeyKey.ToString());

        await SaveRetentionAsync();
        await _storage.SetSettingAsync("ExcludedApps",
            System.Text.Json.JsonSerializer.Serialize(ExcludedApps.ToList()));

        SetStartup(LaunchOnStartup);

        // Apply theme immediately
        App.ApplyTheme(Theme);

        // Re-register hotkey immediately
        if (Application.Current is App app)
        {
            app.ReRegisterHotkey(HotkeyModifiers, HotkeyKey);
            app.UpdateTrayToolTip(HotkeyDisplay);
        }

        Serilog.Log.Information("Settings saved: theme {Theme}, hotkey {Hotkey}, retention {Retention}",
            Theme, HotkeyDisplay, RetentionMode);
        Saved?.Invoke(this, EventArgs.Empty);
    }

    // ── Clear history ─────────────────────────────────────────────────────────

    [RelayCommand]
    private async Task ClearHistory()
    {
        if (Confirm is not null
            && await Confirm("Clipber", "Clear all non-pinned history? This cannot be undone."))
            await _storage.ClearAllAsync();
    }

    // ── Excluded apps ─────────────────────────────────────────────────────────

    [RelayCommand]
    private void AddExcludedApp()
    {
        var dialog = new Views.InputDialog("Add excluded app",
            "Process name to exclude (e.g. 1Password):");

        var name = dialog.ShowDialog() == true ? dialog.Input.Trim() : "";
        if (name.Length > 0 && !ExcludedApps.Contains(name))
            ExcludedApps.Add(name);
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
