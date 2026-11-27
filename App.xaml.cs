using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Clipber.Data;
using Clipber.Services;
using Clipber.ViewModels;
using Clipber.Views;
using Hardcodet.Wpf.TaskbarNotification;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Serilog.Formatting.Compact;
using Wpf.Ui.Appearance;
using SymbolRegular = Wpf.Ui.Controls.SymbolRegular;

namespace Clipber;

public partial class App : Application
{
    public static IServiceProvider Services { get; private set; } = null!;

    private TaskbarIcon? _trayIcon;
    private ClipboardMonitor? _clipMonitor;
    private HotkeyService? _hotkeyService;
    private PopupOverlay? _popup;
    private VaultWindow? _vault;
    private DispatcherTimer? _retentionTimer;
    private SingleInstance? _instance;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Before logging starts: a second copy must not create its own log file.
        _instance = new SingleInstance(@"Local\Clipber.SingleInstance");
        if (!_instance.IsFirst)
        {
            _instance.SignalFirst();
            Shutdown();
            return;
        }

        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var dir = Path.Combine(appData, "ClipboardVault");
        Directory.CreateDirectory(dir);

        var logDir = Path.Combine(dir, "logs");
        Directory.CreateDirectory(logDir);
        var logPath = Path.Combine(logDir, "perf-.json");

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Debug()
            .Enrich.WithProperty("Pid", Environment.ProcessId) // a second copy writes its own file
            .WriteTo.File(new CompactJsonFormatter(), logPath, rollingInterval: RollingInterval.Day, retainedFileCountLimit: 7)
            .CreateLogger();

        Perf.Init();
        var startupTimer = Perf.Measure("startup");

        DispatcherUnhandledException += (_, args) =>
        {
            Log.Error(args.Exception, "Unhandled dispatcher exception");
        };

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex)
                Log.Error(ex, "Unhandled domain exception");
        };

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log.Error(args.Exception, "Unobserved task exception");
        };

        Log.Information("Clipber {Version} starting from {Path} on {Os}, {OtherInstances} other instance(s) running",
            typeof(App).Assembly.GetName().Version, Environment.ProcessPath, Environment.OSVersion.VersionString,
            System.Diagnostics.Process.GetProcessesByName("Clipber").Length - 1);

        var dbPath = Path.Combine(dir, "vault.db");

        var sc = new ServiceCollection();
        sc.AddDbContextFactory<AppDbContext>();
        sc.AddSingleton(sp => new ImageStore(sp.GetRequiredService<IDbContextFactory<AppDbContext>>()));
        sc.AddSingleton<IStorageService>(sp => new StorageService(
            sp.GetRequiredService<IDbContextFactory<AppDbContext>>(),
            sp.GetRequiredService<ImageStore>()));
        sc.AddSingleton<IClipSearchService, ClipSearchService>();
        sc.AddSingleton<ExportService>();
        sc.AddSingleton<PopupViewModel>();
        sc.AddSingleton<SettingsViewModel>();
        sc.AddSingleton<VaultViewModel>();
        Services = sc.BuildServiceProvider();

        var imageStore = Services.GetRequiredService<ImageStore>();
        var migration = new DatabaseMigrationService(dbPath, imageStore);
        await migration.MigrateAsync();

        var factory = Services.GetRequiredService<IDbContextFactory<AppDbContext>>();
        await using (var db = await factory.CreateDbContextAsync())
        {
            await db.Database.EnsureCreatedAsync();
        }

        _ = Task.Run(async () =>
        {
            using (Perf.Measure("images.orphan_cleanup"))
            {
                var storage = Services.GetRequiredService<IStorageService>();
                await imageStore.CleanupOrphansAsync(() => storage.GetAllReferencedImageHashesAsync());
            }
        });

        var storage = Services.GetRequiredService<IStorageService>();
        var theme = await storage.GetSettingAsync("Theme") ?? "Light";
        ApplyTheme(theme);

        BuildTrayIcon();
        UpdateTrayToolTip(await storage.GetSettingAsync("HotkeyDisplay") ?? "Win+Shift+V");

        _instance.OnSecondLaunch(() => Dispatcher.InvokeAsync(() => RunLogged("second-launch", () =>
        {
            Log.Information("Launched again: opening vault");
            ShowVault();
            return Task.CompletedTask;
        })));

        _clipMonitor = new ClipboardMonitor(Services.GetRequiredService<IStorageService>());
        await _clipMonitor.StartAsync();

        _hotkeyService = new HotkeyService();
        _hotkeyService.HotkeyPressed += OnHotkeyPressed;
        var modifiers = uint.TryParse(await storage.GetSettingAsync("HotkeyModifiers"), out var m) ? m : (0x0008 | 0x0004);
        var vk = uint.TryParse(await storage.GetSettingAsync("HotkeyKey"), out var k) ? k : 0x56;
        var vaultMods = uint.TryParse(await storage.GetSettingAsync("VaultHotkeyModifiers"), out var vm) ? vm : (0x0008u | 0x0004u);
        var vaultVk = uint.TryParse(await storage.GetSettingAsync("VaultHotkeyKey"), out var vkH) ? vkH : 0x48u;
        _hotkeyService.Start(modifiers, vk, vaultMods, vaultVk);
        _hotkeyService.VaultHotkeyPressed += (_, _) => Dispatcher.InvokeAsync(OnVaultHotkeyPressed);

        _retentionTimer = new DispatcherTimer { Interval = TimeSpan.FromHours(1) };
        _retentionTimer.Tick += async (_, _) =>
            await Services.GetRequiredService<IStorageService>().ApplyRetentionPolicyAsync();
        _retentionTimer.Start();

        await Services.GetRequiredService<IStorageService>().ApplyRetentionPolicyAsync();
        startupTimer.Dispose();
        Log.Information("Startup complete");
    }

    private void BuildTrayIcon()
    {
        _trayIcon = new TaskbarIcon
        {
            IconSource = new System.Windows.Media.Imaging.BitmapImage(
                new Uri("pack://application:,,,/Assets/tray-icon.ico"))
        };

        var menu = new ContextMenu();

        static MenuItem Item(string header, SymbolRegular symbol)
            => new() { Header = header, Icon = new Wpf.Ui.Controls.SymbolIcon { Symbol = symbol } };

        var openItem = Item("Open Clipber", SymbolRegular.Clipboard24);
        openItem.Click += (_, _) => ShowPopupAtCenter();

        var vaultItem = Item("Open Vault", SymbolRegular.Archive24);
        vaultItem.Click += (_, _) => ShowVault();

        var settingsItem = Item("Settings", SymbolRegular.Settings24);
        settingsItem.Click += (_, _) => ShowVault(openSettings: true);

        var clearItem = Item("Clear History", SymbolRegular.Delete24);
        clearItem.Click += async (_, _) =>
        {
            if (await Dialogs.ConfirmAsync("Clipber", "Clear all non-pinned history? This cannot be undone.", "Clear"))
                await Services.GetRequiredService<IStorageService>().ClearAllAsync();
        };

        var exitItem = Item("Exit", SymbolRegular.SignOut24);
        exitItem.Click += (_, _) => ExitApp();

        menu.Items.Add(openItem);
        menu.Items.Insert(1, vaultItem);
        menu.Items.Add(settingsItem);
        menu.Items.Add(clearItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(exitItem);

        foreach (var item in menu.Items.OfType<MenuItem>())
            item.Click += (_, _) => Log.Information("Tray menu: {Item}", item.Header);

        _trayIcon.ContextMenu = menu;
        _trayIcon.TrayLeftMouseUp += (_, _) =>
        {
            Log.Information("Tray icon clicked");
            OnHotkeyPressed(this, EventArgs.Empty);
        };
        Log.Information("Tray icon created");
    }

    public void UpdateTrayToolTip(string hotkey)
    {
        if (_trayIcon is not null)
            _trayIcon.ToolTipText = $"Clipber — press {hotkey} to open";
    }

    private void ShowVault(bool openSettings = false)
    {
        Log.Information("Showing vault (settings: {Settings})", openSettings);
        var vm = Services.GetRequiredService<VaultViewModel>();
        vm.ShowSettings = openSettings;

        if (_vault is { IsLoaded: true })
        {
            if (_vault.WindowState == WindowState.Minimized)
                _vault.WindowState = WindowState.Normal;
            _vault.Activate();
            return;
        }

        _vault = new VaultWindow(vm);
        _vault.Closed += (_, _) =>
        {
            _vault = null;
            Log.Information("Vault closed");
        };
        _vault.Show();
        Log.Information("Vault shown");
    }

    private void ConfigurePopupViewModel(PopupViewModel popupVm)
    {
        popupVm.RequestOpenVault = () =>
        {
            _popup?.Hide();
            ShowVault();
        };
        popupVm.RequestOpenSettings = () =>
        {
            _popup?.Hide();
            ShowVault(openSettings: true);
        };
    }

    private static bool IsHotkeyRecordingInSettings()
    {
        foreach (Window window in Application.Current.Windows)
        {
            if (window is VaultWindow vault && vault.IsHotkeyTextBoxFocused)
                return true;
        }

        return false;
    }

    private void OnVaultHotkeyPressed()
    {
        Log.Information("Vault hotkey pressed");
        if (IsHotkeyRecordingInSettings()) return;
        _ = RunLogged("vault.open", () =>
        {
            ShowVault();
            return Task.CompletedTask;
        });
    }

    private void OnHotkeyPressed(object? sender, EventArgs e)
    {
        Log.Information("Popup requested");
        if (IsHotkeyRecordingInSettings()) return;

        Dispatcher.InvokeAsync(() => RunLogged("popup.toggle", async () =>
        {
            if (_popup is null || !_popup.IsVisible)
            {
                using (Perf.Measure("popup.open"))
                {
                    var visible = Perf.Measure("popup.visible");
                    var popupVm = Services.GetRequiredService<PopupViewModel>();
                    ConfigurePopupViewModel(popupVm);
                    _popup ??= new PopupOverlay(popupVm);
                    await _popup.ShowAtCursorAsync(visible);
                }
            }
            else
            {
                _popup.HidePopup("toggled");
            }
        }));
    }

    private void ShowPopupAtCenter()
    {
        Dispatcher.InvokeAsync(() => RunLogged("popup.open-center", async () =>
        {
            using (Perf.Measure("popup.open"))
            {
                var visible = Perf.Measure("popup.visible");
                var popupVm = Services.GetRequiredService<PopupViewModel>();
                ConfigurePopupViewModel(popupVm);
                _popup ??= new PopupOverlay(popupVm);
                await _popup.ShowAtCenterAsync(visible);
            }
        }));
    }

    /// <summary>Runs work whose task nobody awaits; without this its exceptions vanish.</summary>
    public static async Task RunLogged(string action, Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "{Action} failed", action);
        }
    }

    public void ReRegisterHotkey(uint modifiers, uint vk)
    {
        _hotkeyService?.ReRegister(modifiers, vk);
    }

    private void ExitApp()
    {
        Log.Information("Exit chosen");
        _trayIcon?.Dispose();
        _clipMonitor?.Dispose();
        _hotkeyService?.Dispose();
        _retentionTimer?.Stop();
        Log.CloseAndFlush();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Log.Information("Exiting with code {Code}", e.ApplicationExitCode);
        _trayIcon?.Dispose();
        _clipMonitor?.Dispose();
        _hotkeyService?.Dispose();
        _instance?.Dispose();
        Log.CloseAndFlush();
        base.OnExit(e);
    }

    public static ApplicationTheme ParseTheme(string? value)
        => value == "Dark" ? ApplicationTheme.Dark : ApplicationTheme.Light;

    public static void ApplyTheme(string theme)
    {
        var applicationTheme = ParseTheme(theme);
        var isDark = applicationTheme == ApplicationTheme.Dark;
        Log.Information("Applying theme {Theme}", applicationTheme);

        // Accent first: open windows build brushes as the theme swaps, and would keep the old accent.
        // All shades given explicitly; the one-color overload shifts the brand teal.
        static System.Windows.Media.Color Hex(string hex)
            => (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
        var teal = Hex(isDark ? "#2DD4BF" : "#0F766E");
        ApplicationAccentColorManager.Apply(teal, teal, teal, Hex(isDark ? "#5EEAD4" : "#0D9488"));
        ApplicationThemeManager.Apply(applicationTheme, Wpf.Ui.Controls.WindowBackdropType.None, updateAccent: false);

        Application.Current.Resources["PinBrush"] =
            new System.Windows.Media.SolidColorBrush(Hex(isDark ? "#EAB308" : "#CA8A04"));
    }
}
