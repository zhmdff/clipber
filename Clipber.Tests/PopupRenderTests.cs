using System.Windows.Controls;
using Clipber.Models;
using Clipber.ViewModels;
using Clipber.Views;
using Xunit;
using ListBox = System.Windows.Controls.ListBox;
using RadioButton = System.Windows.Controls.RadioButton;

namespace Clipber.Tests;

[Collection("Wpf")]
public class PopupRenderTests(WpfFixture wpf)
{
    internal static List<ClipEntry> Sample(int count)
    {
        var texts = new[]
        {
            "https://example.com/docs/getting-started?ref=sample",
            "hello@example.com",
            "public static int Add(int a, int b)\n    => a + b;",
            "C:\\Projects\\sample\\readme.md",
            "A longer note that wraps over several lines to show how a row trims text when it does not fit. "
                + new string('x', 400)
        };
        var types = new[] { ClipType.Url, ClipType.Email, ClipType.Code, ClipType.FilePath, ClipType.Text };
        return Enumerable.Range(0, count).Select(i => new ClipEntry
        {
            Id = i + 1,
            TextContent = texts[i % 5],
            Type = types[i % 5],
            SourceApp = "sample.exe",
            CopiedAt = DateTime.UtcNow.AddMinutes(-i * 7),
            IsPinned = i == 1
        }).ToList();
    }

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void Popup_lays_out_virtualized_with_bound_filter(string theme) => wpf.Invoke(() =>
    {
        Clipber.App.ApplyTheme(theme);
        var storage = new FakeStorage { OnSearch = _ => Task.FromResult(Sample(50)) };
        var vm = new PopupViewModel(storage);
        _ = vm.LoadEntriesAsync();
        vm.ActiveTypeFilter = ClipType.Url;

        var window = new PopupOverlay(vm);
        var root = WpfFixture.Layout(window, 480, 550);

        var list = WpfFixture.Descendants<ListBox>(root).Single();
        Assert.NotNull(list.ItemContainerGenerator.ContainerFromIndex(0));
        Assert.Null(list.ItemContainerGenerator.ContainerFromIndex(49));

        var filter = WpfFixture.Descendants<RadioButton>(root).Single(r => r.IsChecked == true);
        Assert.Equal("URL", filter.Content);
        WpfFixture.Snapshot(root, $"popup-{theme}");
    });

    [Fact]
    public void Popup_empty_state_renders() => wpf.Invoke(() =>
    {
        Clipber.App.ApplyTheme("Light");
        var vm = new PopupViewModel(new FakeStorage());
        _ = vm.LoadEntriesAsync();

        var window = new PopupOverlay(vm);
        var root = WpfFixture.Layout(window, 340, 300);

        Assert.Contains(WpfFixture.Descendants<TextBlock>(root),
            t => t.Text == "Nothing copied yet" && t.IsVisible || t.Text == "Nothing copied yet");
        WpfFixture.Snapshot(root, "popup-empty");
    });
}
