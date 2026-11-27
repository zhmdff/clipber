using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Clipber.Services;
using Clipber.ViewModels;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace Clipber.Views;

public partial class VaultWindow : FluentWindow
{
    private const double NarrowBelow = 900;

    private readonly VaultViewModel _vm;
    private GridLength _previewWidth = new(320);
    private bool _sideBySide = true;

    public VaultWindow(VaultViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = _vm;
        _vm.Confirm = (title, msg) => Task.FromResult(
            MessageBox.Show(msg, title, MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes);
        _vm.RequestCopyAndPaste = PerformCopyAndPaste;
        Loaded += async (_, _) =>
        {
            await _vm.RefreshTagsAsync();
            await _vm.RefreshSourcesAsync();
            await _vm.ReloadAsync();
        };

        // The view model outlives this window, so both subscriptions are removed on close.
        _vm.PropertyChanged += OnViewModelPropertyChanged;
        ApplicationThemeManager.Changed += OnThemeChanged;
        Closed += (_, _) =>
        {
            _vm.PropertyChanged -= OnViewModelPropertyChanged;
            ApplicationThemeManager.Changed -= OnThemeChanged;
        };
        ApplyColumns();
    }

    private void Root_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        _vm.IsNarrow = e.NewSize.Width < NarrowBelow;
        // Keep room for the list when the filter panel is open in a short window.
        FilterScroll.MaxHeight = Math.Max(100, e.NewSize.Height * 0.28);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(VaultViewModel.ShowList) or nameof(VaultViewModel.ShowPreview))
            ApplyColumns();
    }

    private void ApplyColumns()
    {
        if (_sideBySide)
            _previewWidth = PreviewColumn.Width;
        _sideBySide = !_vm.IsNarrow;

        var star = new GridLength(1, GridUnitType.Star);
        var none = new GridLength(0);
        var previewOnly = _vm.IsNarrow && _vm.ShowPreview;

        ListColumn.MinWidth = _sideBySide ? 240 : 0;
        PreviewColumn.MinWidth = _sideBySide ? 240 : 0;
        PreviewColumn.MaxWidth = _sideBySide ? 560 : double.PositiveInfinity;
        ListColumn.Width = previewOnly ? none : star;
        SplitterColumn.Width = _sideBySide ? new GridLength(8) : none;
        PreviewColumn.Width = _sideBySide ? _previewWidth : previewOnly ? star : none;
    }

    // Theme changes reset the backdrop of the main window; put Mica back.
    private void OnThemeChanged(ApplicationTheme theme, System.Windows.Media.Color accent)
        => Dispatcher.BeginInvoke(() =>
            WindowBackgroundManager.UpdateBackground(this, theme, WindowBackdropType.Mica));

    private void More_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { ContextMenu: { } menu } button) return;
        menu.DataContext = DataContext;
        menu.PlacementTarget = button;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    public bool IsHotkeyTextBoxFocused => SettingsPane.IsHotkeyTextBoxFocused;

    private void PerformCopyAndPaste()
    {
        WindowState = WindowState.Minimized;
        _ = Task.Run(async () =>
        {
            using (Perf.Measure("paste.total"))
            {
                await Task.Delay(150);
                await Dispatcher.InvokeAsync(PasteSimulator.Paste);
            }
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
        if (!_vm.CanHandleListKeys || IsInEditableControl(e))
            return;

        if (e.Key == Key.Delete)
        {
            // Checked rows win; otherwise the highlighted row, without ticking it.
            if (_vm.HasChecked)
                _vm.DeleteSelectedCommand.Execute(null);
            else
                _vm.DeleteRowCommand.Execute(_vm.SelectedRow);
            e.Handled = true;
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
        if (e.OriginalSource is DependencyObject dep)
        {
            while (dep != null)
            {
                if (dep is System.Windows.Controls.TextBox or System.Windows.Controls.PasswordBox)
                    return true;
                dep = VisualTreeHelper.GetParent(dep);
            }
        }

        return false;
    }
}
