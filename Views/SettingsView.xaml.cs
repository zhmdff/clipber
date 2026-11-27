using Clipber.Services;
using Clipber.ViewModels;
using System.Diagnostics;
using System.Windows.Input;
using System.Windows.Navigation;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using UserControl = System.Windows.Controls.UserControl;

namespace Clipber.Views;

public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
        DataContext = App.Services?.GetService(typeof(SettingsViewModel)); // null when laid out without app startup (tests)

        // The view model outlives this view, so unsubscribe on unload.
        Loaded += (_, _) =>
        {
            if (DataContext is not SettingsViewModel vm) return;
            vm.Confirm = (title, message) => Dialogs.ConfirmAsync(title, message, "Clear");
            vm.Saved -= OnSaved;
            vm.Saved += OnSaved;
        };
        Unloaded += (_, _) =>
        {
            if (DataContext is SettingsViewModel vm) vm.Saved -= OnSaved;
        };
    }

    private void OnSaved(object? sender, EventArgs e)
        => new Wpf.Ui.Controls.Snackbar(SnackbarHost)
        {
            Title = "Settings saved",
            Appearance = Wpf.Ui.Controls.ControlAppearance.Success,
            Timeout = TimeSpan.FromSeconds(2)
        }.Show();

    public bool IsHotkeyTextBoxFocused => HotkeyTextBox.IsFocused;

    private void GitHubLink_RequestNavigate(object sender, RequestNavigateEventArgs e)
    {
        Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
        e.Handled = true;
    }

    private void HotkeyTextBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;

        var modifiers = Keyboard.Modifiers;
        bool winPressed = Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin);

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or
            Key.LeftShift or Key.RightShift or
            Key.LeftAlt or Key.RightAlt or
            Key.LWin or Key.RWin)
        {
            return;
        }

        uint virtualKey = (uint)KeyInterop.VirtualKeyFromKey(key);

        uint hotkeyMods = 0;
        var parts = new List<string>();
        if (winPressed) { hotkeyMods |= 0x0008; parts.Add("Win"); }
        if ((modifiers & ModifierKeys.Control) != 0) { hotkeyMods |= 0x0002; parts.Add("Ctrl"); }
        if ((modifiers & ModifierKeys.Shift) != 0) { hotkeyMods |= 0x0004; parts.Add("Shift"); }
        if ((modifiers & ModifierKeys.Alt) != 0) { hotkeyMods |= 0x0001; parts.Add("Alt"); }

        parts.Add(key.ToString());
        string displayText = string.Join("+", parts);

        if (DataContext is SettingsViewModel vm)
        {
            vm.HotkeyDisplay = displayText;
            vm.HotkeyModifiers = hotkeyMods;
            vm.HotkeyKey = virtualKey;
        }
    }
}
