using System.Windows;
using System.Windows.Input;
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
        Loaded += async (_, _) =>
        {
            await _vm.RefreshTagsAsync();
            await _vm.ReloadAsync();
        };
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
        if (e.Key == Key.Delete && _vm.DeleteSelectedCommand.CanExecute(null))
        {
            _vm.DeleteSelectedCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && _vm.CopyCommand.CanExecute(null))
        {
            _vm.CopyCommand.Execute(null);
            e.Handled = true;
        }
    }
}
