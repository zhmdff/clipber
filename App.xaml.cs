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

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var dir = Path.Combine(appData, "ClipboardVault");
        Directory.CreateDirectory(dir);

        var logDir = Path.Combine(dir, "logs");
        Directory.CreateDirectory(logDir);
        var logPath = Path.Combine(logDir, "perf-.json");

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Debug()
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

        _trayIcon.ContextMenu = menu;
        _trayIcon.TrayLeftMouseUp += (_, _) => OnHotkeyPressed(this, EventArgs.Empty);
    }

    public void UpdateTrayToolTip(string hotkey)
    {
        if (_trayIcon is not null)
            _trayIcon.ToolTipText = $"Clipber — press {hotkey} to open";
    }

    private void ShowVault(bool openSettings = false)
    {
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
        _vault.Closed += (_, _) => _vault = null;
        _vault.Show();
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
        if (IsHotkeyRecordingInSettings()) return;
        ShowVault();
    }

    private void OnHotkeyPressed(object? sender, EventArgs e)
    {
        if (IsHotkeyRecordingInSettings()) return;

        Dispatcher.InvokeAsync(async () =>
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
                _popup.Hide();
            }
        });
    }

    private void ShowPopupAtCenter()
    {
        Dispatcher.InvokeAsync(async () =>
        {
            using (Perf.Measure("popup.open"))
            {
                var visible = Perf.Measure("popup.visible");
                var popupVm = Services.GetRequiredService<PopupViewModel>();
                ConfigurePopupViewModel(popupVm);
                _popup ??= new PopupOverlay(popupVm);
                await _popup.ShowAtCenterAsync(visible);
            }
        });
    }

    public void ReRegisterHotkey(uint modifiers, uint vk)
    {
        _hotkeyService?.ReRegister(modifiers, vk);
    }

    private void ExitApp()
    {
        _trayIcon?.Dispose();
        _clipMonitor?.Dispose();
        _hotkeyService?.Dispose();
        _retentionTimer?.Stop();
        Log.CloseAndFlush();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _trayIcon?.Dispose();
        _clipMonitor?.Dispose();
        _hotkeyService?.Dispose();
        Log.CloseAndFlush();
        base.OnExit(e);
    }

    public static ApplicationTheme ParseTheme(string? value)
        => value == "Dark" ? ApplicationTheme.Dark : ApplicationTheme.Light;

    public static void ApplyTheme(string theme)
    {
        var applicationTheme = ParseTheme(theme);
        var isDark = applicationTheme == ApplicationTheme.Dark;

        // Accent first: open windows build brushes as the theme swaps, and would keep the old accent.
        // All shades given explicitly; the one-color overload shifts the brand teal.
        static System.Windows.Media.Color Hex(string hex)
            => (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
        var teal = Hex(isDark ? "#2DD4BF" : "#0F766E");
        ApplicationAccentColorManager.Apply(teal, teal, teal, Hex(isDark ? "#5EEAD4" : "#0D9488"));
        ApplicationThemeManager.Apply(applicationTheme, Wpf.Ui.Controls.WindowBackdropType.None, updateAccent: false);
        
        var bg = isDark ? "#18181B" : "#F5F5F4";
        var surface = isDark ? "#27272A" : "#FFFFFF";
        var border = isDark ? "#3F3F46" : "#E4E4E7";
        var textPrimary = isDark ? "#FAFAFA" : "#18181B";
        var textSecondary = isDark ? "#A1A1AA" : "#71717A";
        var filterActiveBg = isDark ? "#134E4A" : "#CCFBF1";
        var filterActiveFg = isDark ? "#5EEAD4" : "#0F766E";
        var itemHover = isDark ? "#3F3F46" : "#F4F4F5";
        var itemSelected = isDark ? "#3F3F46" : "#E2E8F0";
        var headerBg = isDark ? "#09090B" : "#FAFAF9";
        var accent = isDark ? "#2DD4BF" : "#0F766E";
        var accentHover = isDark ? "#5EEAD4" : "#0D9488";
        var danger = isDark ? "#F87171" : "#DC2626";
        var mutedSurface = isDark ? "#1C1C1F" : "#FAFAF9";

        var primBtnBg = isDark ? "#3F3F46" : "#F4F4F5";
        var primBtnFg = isDark ? "#FAFAFA" : "#18181B";
        var primBtnHover = isDark ? "#52525B" : "#E4E4E7";
        var dangerBtnBg = isDark ? "#450A0A" : "#FEF2F2";
        var dangerBtnFg = isDark ? "#F87171" : "#DC2626";
        var dangerBtnHover = isDark ? "#7F1D1D" : "#FECACA";

        SetResourceColor("BgBrush", bg);
        SetResourceColor("SurfaceBrush", surface);
        SetResourceColor("BorderBrush", border);
        SetResourceColor("TextPrimary", textPrimary);
        SetResourceColor("TextSecondary", textSecondary);
        SetResourceColor("FilterActiveBgBrush", filterActiveBg);
        SetResourceColor("FilterActiveFgBrush", filterActiveFg);
        SetResourceColor("ItemHoverBrush", itemHover);
        SetResourceColor("ItemSelectedBrush", itemSelected);
        SetResourceColor("HeaderBgBrush", headerBg);
        SetResourceColor("AccentBrush", accent);
        SetResourceColor("AccentHoverBrush", accentHover);
        SetResourceColor("DangerBrush", danger);
        SetResourceColor("PinBrush", isDark ? "#EAB308" : "#CA8A04");
        SetResourceColor("MutedSurfaceBrush", mutedSurface);

        SetResourceColor("PrimaryButtonBgBrush", primBtnBg);
        SetResourceColor("PrimaryButtonFgBrush", primBtnFg);
        SetResourceColor("PrimaryButtonHoverBgBrush", primBtnHover);
        SetResourceColor("DangerButtonBgBrush", dangerBtnBg);
        SetResourceColor("DangerButtonFgBrush", dangerBtnFg);
        SetResourceColor("DangerButtonHoverBgBrush", dangerBtnHover);
    }

    private static void SetResourceColor(string key, string hexColor)
    {
        var color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hexColor);
        if (Application.Current.Resources.Contains(key))
        {
            if (Application.Current.Resources[key] is System.Windows.Media.SolidColorBrush brush)
            {
                if (brush.Color != color)
                {
                    Application.Current.Resources[key] = new System.Windows.Media.SolidColorBrush(color);
                }
            }
            else
            {
                Application.Current.Resources[key] = new System.Windows.Media.SolidColorBrush(color);
            }
        }
        else
        {
            Application.Current.Resources.Add(key, new System.Windows.Media.SolidColorBrush(color));
        }
    }
}
