using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Clipber.ViewModels;
using Clipber.Views;
using Xunit;

namespace Clipber.Tests;

[Collection("Wpf")]
public class HighlightTextTests(WpfFixture wpf)
{
    [Fact]
    public void Segments_become_runs() => wpf.Invoke(() =>
    {
        var block = new TextBlock();
        HighlightText.SetSegments(block, new[]
        {
            new TextSegment("a ", false), new TextSegment("hit", true), new TextSegment(" b", false)
        });

        var runs = block.Inlines.Cast<Run>().ToList();
        Assert.Equal(new[] { "a ", "hit", " b" }, runs.Select(r => r.Text));
        Assert.Equal(FontWeights.SemiBold, runs[1].FontWeight);
        Assert.NotNull(runs[1].Background);
        Assert.Null(runs[0].Background);

        HighlightText.SetSegments(block, null);
        Assert.Empty(block.Inlines);
    });
}
