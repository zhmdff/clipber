using Wpf.Ui.Appearance;
using Xunit;

namespace Clipber.Tests;

public class ThemeTests
{
    [Theory]
    [InlineData("Dark", ApplicationTheme.Dark)]
    [InlineData("Light", ApplicationTheme.Light)]
    [InlineData(null, ApplicationTheme.Light)]
    [InlineData("garbage", ApplicationTheme.Light)]
    public void ParseTheme_maps_setting(string? value, ApplicationTheme expected)
        => Assert.Equal(expected, Clipber.App.ParseTheme(value));
}
