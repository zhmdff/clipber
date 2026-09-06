using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Clipber.Services;
using Clipber.ViewModels;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace Clipber.Views;

public partial class VaultWindow : Window
{
    private readonly VaultViewModel _vm;

    public VaultWindow(VaultViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = _vm;
        _vm.Confirm = (title, msg) =>
            MessageBox.Show(msg, title, MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
        _vm.RequestCopyAndPaste = PerformCopyAndPaste;
        Loaded += async (_, _) =>
        {
            await _vm.RefreshTagsAsync();
            await _vm.RefreshSourcesAsync();
            await _vm.ReloadAsync();
        };
    }

    public bool IsHotkeyTextBoxFocused => SettingsPane.IsHotkeyTextBoxFocused;

    private void PerformCopyAndPaste()
    {
        // Minimize so the previously focused app receives Ctrl+V
        WindowState = WindowState.Minimized;
        _ = Task.Run(async () =>
        {
            await Task.Delay(150);
            await Dispatcher.InvokeAsync(PasteSimulator.Paste);
        });
    }

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "ZIP archive (*.zip)|*.zip",
            FileName = $"clipber-export-{DateTime.Now:yyyyMMdd-HHmm}.zip"
        };
        if (dlg.ShowDialog() != true) return;
        try
        {
            await _vm.ExportAsync(dlg.FileName);
            MessageBox.Show("Export complete.", "Clipber", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Export failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        await _vm.RefreshTagsAsync();
        await _vm.RefreshSourcesAsync();
        await _vm.ReloadAsync();
    }

    private void ClipList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_vm.CopyCommand.CanExecute(null))
            _vm.CopyCommand.Execute(null);
    }

    private void CheckBox_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (sender is System.Windows.Controls.CheckBox cb)
            cb.IsChecked = !cb.IsChecked;
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (IsInEditableControl(e))
            return;

        if (e.Key == Key.Delete)
        {
            if (!_vm.Rows.Any(r => r.IsSelected) && _vm.SelectedRow is not null)
                _vm.SelectedRow.IsSelected = true;

            if (_vm.DeleteSelectedCommand.CanExecute(null))
            {
                _vm.DeleteSelectedCommand.Execute(null);
                e.Handled = true;
            }
        }
        else if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            if (_vm.CopyAndPasteCommand.CanExecute(null))
            {
                _vm.CopyAndPasteCommand.Execute(null);
                e.Handled = true;
            }
        }
        else if (e.Key == Key.Enter && _vm.CopyCommand.CanExecute(null))
        {
            _vm.CopyCommand.Execute(null);
            e.Handled = true;
        }
    }

    private static bool IsInEditableControl(KeyEventArgs e)
    {
        var dep = e.OriginalSource as DependencyObject ?? Keyboard.FocusedElement as DependencyObject;
        while (dep is not null)
        {
            switch (dep)
            {
                case System.Windows.Controls.TextBox { IsReadOnly: false }:
                case System.Windows.Controls.ComboBox:
                case System.Windows.Controls.DatePicker:
                case System.Windows.Controls.PasswordBox:
                    return true;
            }
            dep = VisualTreeHelper.GetParent(dep);
        }
        return false;
    }
}
