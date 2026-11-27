using System.Windows.Controls;
using System.Windows.Media;
using Clipber.ViewModels;
using Clipber.Views;
using Xunit;
using Application = System.Windows.Application;
using Color = System.Windows.Media.Color;
using RadioButton = System.Windows.Controls.RadioButton;

namespace Clipber.Tests;

[Collection("Wpf")]
public class ThemeSwitchTests(WpfFixture wpf)
{
    private static Color Brush(string key)
        => ((SolidColorBrush)Application.Current.FindResource(key)).Color;

    [Theory]
    [InlineData("Light", "#FF0F766E")]
    [InlineData("Dark", "#FF2DD4BF")]
    public void Accent_is_exactly_the_brand_teal(string theme, string expected) => wpf.Invoke(() =>
    {
        Clipber.App.ApplyTheme(theme);
        Assert.Equal(expected, Application.Current.FindResource("SystemAccentColorPrimary").ToString());
    });

    [Theory]
    [InlineData("Light", "Dark")]
    [InlineData("Dark", "Light")]
    public void Open_window_follows_theme_switch(string theme, string other) => wpf.Invoke(() =>
    {
        Clipber.App.ApplyTheme(other);
        var window = new PopupOverlay(new PopupViewModel(new FakeStorage()));
        var root = WpfFixture.Layout(window, 480, 550);

        Clipber.App.ApplyTheme(theme);
        WpfFixture.Layout(window, 480, 550);

        var pill = WpfFixture.Descendants<RadioButton>(root).Single(r => r.IsChecked == true);
        var drawn = WpfFixture.Descendants<Border>(pill).First().Background;
        var accent = (Color)Application.Current.FindResource("SystemAccentColorPrimary");
        Assert.Equal(accent, ((SolidColorBrush)drawn).Color);
    });
}
