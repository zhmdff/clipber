using System.Windows;
using System.Windows.Input;
using Clipber.Models;
using Clipber.Services;
using Clipber.ViewModels;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseButtonEventArgs = System.Windows.Input.MouseButtonEventArgs;

namespace Clipber.Views;

public partial class PopupOverlay : Window
{
    private readonly PopupViewModel _vm;

    public PopupOverlay(PopupViewModel viewModel)
    {
        InitializeComponent();
        _vm = viewModel;
        DataContext = _vm;
    }

    public async Task ShowAtCursorAsync()
    {
        PositionNearCursor();

        Opacity = 0;
        Show();
        Activate();
        SearchBox.Focus();
        SearchBox.SelectAll();

        await _vm.LoadEntriesAsync();

        var anim = new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120));
        var slideAnim = new System.Windows.Media.Animation.ThicknessAnimation(
            new Thickness(0, 8, 0, -8), new Thickness(0),
            TimeSpan.FromMilliseconds(120));
        BeginAnimation(OpacityProperty, anim);
        ((System.Windows.Controls.Grid)((System.Windows.Controls.Border)Content).Child).BeginAnimation(
            MarginProperty, slideAnim);
    }

    private void PositionNearCursor()
    {
        var pos = System.Windows.Forms.Cursor.Position;
        var screen = System.Windows.Forms.Screen.FromPoint(pos);
        var workArea = screen.WorkingArea;

        var source = PresentationSource.FromVisual(this);
        double dpiX = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
        double dpiY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;

        double x = pos.X / dpiX;
        double y = pos.Y / dpiY;

        x = Math.Min(x, (workArea.Right / dpiX) - Width - 16);
        y = Math.Min(y, (workArea.Bottom / dpiY) - Height - 16);
        x = Math.Max(x, workArea.Left / dpiX + 8);
        y = Math.Max(y, workArea.Top / dpiY + 8);

        Left = x;
        Top = y;
    }

    private void Window_Deactivated(object sender, EventArgs e)
    {
        HidePopup();
    }

    private void CloseBtn_Click(object sender, RoutedEventArgs e)
    {
        HidePopup();
    }

    private void HidePopup()
    {
        var anim = new System.Windows.Media.Animation.DoubleAnimation(0, TimeSpan.FromMilliseconds(80));
        anim.Completed += (_, _) => Hide();
        BeginAnimation(OpacityProperty, anim);
    }

    private async void ClipList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_vm.SelectedEntry is not null)
        {
            await _vm.CopyCommand.ExecuteAsync(_vm.SelectedEntry);
            HidePopupAndPaste();
        }
    }

    private async void ListBoxItem_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        var dep = e.OriginalSource as DependencyObject;
        while (dep != null && dep != sender as DependencyObject)
        {
            if (dep is System.Windows.Controls.Primitives.ButtonBase)
                return;

            dep = System.Windows.Media.VisualTreeHelper.GetParent(dep);
        }

        if (sender is System.Windows.Controls.ListBoxItem item && item.DataContext is ClipEntry entry)
        {
            _vm.SelectedEntry = entry;
            await _vm.CopyCommand.ExecuteAsync(entry);
            HidePopupAndPaste();
            e.Handled = true;
        }
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void HidePopupAndPaste()
    {
        HidePopup();
        Task.Run(async () =>
        {
            using (Perf.Measure("paste.total"))
            {
                await Task.Delay(100);
                await Application.Current.Dispatcher.InvokeAsync(PasteSimulator.Paste);
            }
        });
    }

    private async void SearchBox_KeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                HidePopup();
                e.Handled = true;
                break;

            case Key.Down:
                _vm.SelectNext();
                ClipList.ScrollIntoView(_vm.SelectedEntry);
                e.Handled = true;
                break;

            case Key.Up:
                _vm.SelectPrev();
                ClipList.ScrollIntoView(_vm.SelectedEntry);
                e.Handled = true;
                break;

            case Key.Enter:
                if (_vm.SelectedEntry is not null)
                {
                    await _vm.CopyCommand.ExecuteAsync(_vm.SelectedEntry);
                    HidePopupAndPaste();
                }
                e.Handled = true;
                break;

            case Key.Delete:
                if (_vm.SelectedEntry is not null)
                    _ = _vm.DeleteCommand.ExecuteAsync(_vm.SelectedEntry);
                e.Handled = true;
                break;
        }
    }

    private void SetFilter(ClipType? type, System.Windows.Controls.Button active)
    {
        foreach (var btn in new[] { BtnAll, BtnUrl, BtnEmail, BtnCode, BtnImage, BtnFile, BtnText })
            btn.Style = (Style)Resources["FilterBtn"];

        active.Style = (Style)Resources["FilterBtnActive"];
        _vm.SetTypeFilterCommand.Execute(type);
    }

    private void FilterAll_Click(object s, RoutedEventArgs e)   => SetFilter(null, BtnAll);
    private void FilterUrl_Click(object s, RoutedEventArgs e)   => SetFilter(ClipType.Url, BtnUrl);
    private void FilterEmail_Click(object s, RoutedEventArgs e) => SetFilter(ClipType.Email, BtnEmail);
    private void FilterCode_Click(object s, RoutedEventArgs e)  => SetFilter(ClipType.Code, BtnCode);
    private void FilterImage_Click(object s, RoutedEventArgs e) => SetFilter(ClipType.Image, BtnImage);
    private void FilterFile_Click(object s, RoutedEventArgs e)  => SetFilter(ClipType.FilePath, BtnFile);
    private void FilterText_Click(object s, RoutedEventArgs e)  => SetFilter(ClipType.Text, BtnText);
}
