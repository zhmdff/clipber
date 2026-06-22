using Clipber.ViewModels;
using System.Windows;
using System.Windows.Input;

namespace Clipber.Views;

public partial class SettingsWindow : Window
{
    public SettingsWindow()
    {
        InitializeComponent();
        // ViewModel injected via App.xaml.cs service locator
        DataContext = App.Services.GetService(typeof(SettingsViewModel));
    }

    private void HotkeyTextBox_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        e.Handled = true;

        var modifiers = Keyboard.Modifiers;
        bool winPressed = Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin);

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.LeftCtrl || key == Key.RightCtrl ||
            key == Key.LeftShift || key == Key.RightShift ||
            key == Key.LeftAlt || key == Key.RightAlt ||
            key == Key.LWin || key == Key.RWin)
        {
            return; // Ignore modifier keys alone
        }

        // Translate key to virtual key for Win32
        uint virtualKey = (uint)KeyInterop.VirtualKeyFromKey(key);

        uint hotkeyMods = 0;
        var parts = new System.Collections.Generic.List<string>();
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
