using System.Windows;
using Clipber.Services;
using Clipber.ViewModels;
using Clipber.Views;
using Xunit;
using Button = Wpf.Ui.Controls.Button;
using NumberBox = Wpf.Ui.Controls.NumberBox;

namespace Clipber.Tests;

[Collection("Wpf")]
public class SettingsRenderTests(WpfFixture wpf)
{
    [Theory]
    [InlineData("Light", 960, 640)]
    [InlineData("Dark", 560, 440)]
    public void Settings_keeps_save_visible_and_binds_numbers(string theme, int width, int height) => wpf.Invoke(() =>
    {
        Clipber.App.ApplyTheme(theme);
        var vm = new SettingsViewModel(new FakeStorage()) { RetentionMode = "Days" };
        vm.ExcludedApps.Add("sample.exe");
        var view = new SettingsView { DataContext = vm };
        var window = new Window { Content = view };

        var root = WpfFixture.Layout(window, width, height);

        var save = WpfFixture.Descendants<Button>(root).Single(b => Equals(b.Content, "Save settings"));
        var bounds = save.TransformToAncestor(root).TransformBounds(new Rect(0, 0, save.ActualWidth, save.ActualHeight));
        Assert.True(bounds.Bottom <= height + 1 && bounds.Right <= width + 1, bounds.ToString());

        var days = WpfFixture.Descendants<NumberBox>(root).First(n => n.IsVisibleInTree());
        Assert.Equal(30d, days.Value);
        days.Value = 12;
        Assert.Equal(12, vm.RetentionDays);
        days.Value = null;
        Assert.Null(vm.RetentionDays);
        Assert.False(vm.SaveCommand.CanExecute(null));
        WpfFixture.Snapshot(root, $"settings-{theme}-{width}");
    });

    [Fact]
    public void Confirm_dialog_offers_cancel_as_the_safe_button() => wpf.Invoke(() =>
    {
        Clipber.App.ApplyTheme("Light");
        var box = Dialogs.CreateConfirm("Clipber", "Delete this clip? This cannot be undone.", "Delete");

        box.ApplyTemplate();
        var root = (FrameworkElement)System.Windows.Media.VisualTreeHelper.GetChild(box, 0);
        root.Measure(new System.Windows.Size(420, 220));
        root.Arrange(new Rect(0, 0, 420, 220));
        root.UpdateLayout();

        Assert.Equal("Cancel", box.CloseButtonText);
        Assert.NotNull(Dialogs.FindCancelButton(box));
        WpfFixture.Snapshot(root, "dialog-confirm");
    });

    [Fact]
    public void Input_dialog_lays_out() => wpf.Invoke(() =>
    {
        Clipber.App.ApplyTheme("Dark");
        var dialog = new InputDialog("Add excluded app", "Process name to exclude (e.g. 1Password):");

        var root = WpfFixture.Layout(dialog, 400, 200);

        Assert.Contains(WpfFixture.Descendants<Button>(root), b => b.IsDefault);
        Assert.Contains(WpfFixture.Descendants<Button>(root), b => b.IsCancel);
        WpfFixture.Snapshot(root, "dialog-input");
    });
}
