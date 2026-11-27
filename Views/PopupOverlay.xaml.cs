using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Clipber.Models;
using Clipber.Services;
using Clipber.ViewModels;
using Serilog;
using Wpf.Ui.Controls;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MouseButtonEventArgs = System.Windows.Input.MouseButtonEventArgs;
using Point = System.Drawing.Point;
using Rectangle = System.Drawing.Rectangle;
using Screen = System.Windows.Forms.Screen;

namespace Clipber.Views;

public partial class PopupOverlay : FluentWindow
{
    private readonly PopupViewModel _vm;
    private bool _pasting;

    public PopupOverlay(PopupViewModel viewModel)
    {
        InitializeComponent();
        _vm = viewModel;
        DataContext = _vm;
    }

    /// <param name="visibleTimer">Disposed as soon as the window is on screen.</param>
    public Task ShowAtCursorAsync(IDisposable? visibleTimer = null)
    {
        var cursor = System.Windows.Forms.Cursor.Position;
        return ShowAsync(cursor, Screen.FromPoint(cursor).WorkingArea, visibleTimer);
    }

    public Task ShowAtCenterAsync(IDisposable? visibleTimer = null)
    {
        var area = Screen.PrimaryScreen!.WorkingArea;
        var scale = PopupPlacement.ScaleAt(new Point(area.Left, area.Top));
        var anchor = new Point(
            area.Left + (area.Width - (int)(Width * scale)) / 2,
            area.Top + (int)(area.Height * 0.3));
        return ShowAsync(anchor, area, visibleTimer);
    }

    private async Task ShowAsync(Point anchor, Rectangle workArea, IDisposable? visibleTimer)
    {
        var handle = new WindowInteropHelper(this).EnsureHandle();
        var position = PopupPlacement.Place(anchor, workArea, PopupPlacement.ScaleAt(anchor), Width, Height);

        // Show first with the previous results; moving again covers a DPI change between monitors.
        PopupPlacement.Move(handle, position);
        Show();
        PopupPlacement.Move(handle, position);
        Activate();
        SearchBox.Focus();
        SearchBox.SelectAll();
        visibleTimer?.Dispose();
        Log.Information("Popup shown at {X},{Y} in work area {WorkArea}, visible {Visible}, active {Active}",
            position.X, position.Y, workArea.ToString(), IsVisible, IsActive);

        await _vm.LoadEntriesAsync();
        if (_vm.SelectedEntry is not null)
            ClipList.ScrollIntoView(_vm.SelectedEntry);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // Alt+F4 only hides: App keeps and reuses this window. Shutdown ignores the cancel.
        e.Cancel = true;
        Dispatcher.BeginInvoke(new Action(() => HidePopup("closing")));
        base.OnClosing(e);
    }

    public void HidePopup(string reason)
    {
        if (!IsVisible) return;
        Log.Information("Popup hidden: {Reason}", reason);
        Hide();
    }

    private void Window_Deactivated(object sender, EventArgs e) => HidePopup("lost focus");

    private void CloseBtn_Click(object sender, RoutedEventArgs e) => HidePopup("close button");

    private async void ClipList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (_vm.SelectedEntry is not null)
            await PasteAsync(_vm.SelectedEntry);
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
            e.Handled = true;
            _vm.SelectedEntry = entry;
            await PasteAsync(entry);
        }
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        HidePopup("escape");
    }

    private async void SearchBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down:
                e.Handled = true;
                _vm.SelectNext();
                ClipList.ScrollIntoView(_vm.SelectedEntry);
                break;

            case Key.Up:
                e.Handled = true;
                _vm.SelectPrev();
                ClipList.ScrollIntoView(_vm.SelectedEntry);
                break;

            case Key.Enter:
                e.Handled = true;
                await _vm.FlushPendingSearchAsync();
                if (IsVisible && _vm.SelectedEntry is not null)
                    await PasteAsync(_vm.SelectedEntry);
                break;

            // With text after the caret, Delete edits the search box instead.
            case Key.Delete when PopupViewModel.DeleteTargetsClip(
                    SearchBox.CaretIndex, SearchBox.Text.Length, SearchBox.SelectionLength):
                e.Handled = true;
                await _vm.FlushPendingSearchAsync();
                if (IsVisible && _vm.SelectedEntry is not null)
                    await _vm.DeleteCommand.ExecuteAsync(_vm.SelectedEntry);
                break;
        }
    }

    private async Task PasteAsync(ClipEntry entry)
    {
        if (_pasting) return;
        _pasting = true;
        try
        {
            await _vm.CopyCommand.ExecuteAsync(entry);
            HidePopup("paste");
            await Task.Run(async () =>
            {
                using (Perf.Measure("paste.total"))
                {
                    await Task.Delay(100);
                    await Application.Current.Dispatcher.InvokeAsync(PasteSimulator.Paste);
                }
            });
        }
        finally
        {
            _pasting = false;
        }
    }
}
