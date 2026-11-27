using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Button = System.Windows.Controls.Button;
using ControlAppearance = Wpf.Ui.Controls.ControlAppearance;
using FluentMessageBox = Wpf.Ui.Controls.MessageBox;
using FluentMessageBoxResult = Wpf.Ui.Controls.MessageBoxResult;

namespace Clipber.Services;

/// <summary>Themed message boxes.</summary>
public static class Dialogs
{
    private const string CancelText = "Cancel";

    public static async Task<bool> ConfirmAsync(string title, string message, string confirmText)
        => await CreateConfirm(title, message, confirmText).ShowDialogAsync() == FluentMessageBoxResult.Primary;

    public static Task ShowInfoAsync(string title, string message) => Create(title, message, "OK").ShowDialogAsync();

    public static Task ShowErrorAsync(string title, string message) => Create(title, message, "OK").ShowDialogAsync();

    public static FluentMessageBox CreateConfirm(string title, string message, string confirmText)
    {
        var box = Create(title, message, CancelText);
        box.PrimaryButtonText = confirmText;
        box.PrimaryButtonAppearance = ControlAppearance.Danger;

        // Cancel holds focus, so a stray Enter never destroys anything.
        box.Loaded += (_, _) => box.Dispatcher.BeginInvoke(
            () => FindCancelButton(box)?.Focus(), DispatcherPriority.Input);
        return box;
    }

    public static Button? FindCancelButton(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is Button { Content: CancelText } button) return button;
            if (FindCancelButton(child) is { } nested) return nested;
        }

        return null;
    }

    private static FluentMessageBox Create(string title, string message, string closeText)
    {
        var owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive);
        var box = new FluentMessageBox
        {
            Title = title,
            Content = new System.Windows.Controls.TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
            CloseButtonText = closeText,
            WindowStartupLocation = owner is null
                ? WindowStartupLocation.CenterScreen
                : WindowStartupLocation.CenterOwner
        };

        if (owner is null)
            box.Topmost = true; // opened from the tray: nothing else brings it forward
        else
            box.Owner = owner;

        return box;
    }
}
