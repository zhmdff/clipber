using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Clipber.ViewModels;

namespace Clipber.Views;

/// <summary>Renders search segments as runs of one TextBlock, so text wraps as normal text.</summary>
public static class HighlightText
{
    public static readonly DependencyProperty SegmentsProperty = DependencyProperty.RegisterAttached(
        "Segments", typeof(IEnumerable<TextSegment>), typeof(HighlightText),
        new PropertyMetadata(null, OnSegmentsChanged));

    public static IEnumerable<TextSegment>? GetSegments(TextBlock target)
        => (IEnumerable<TextSegment>?)target.GetValue(SegmentsProperty);

    public static void SetSegments(TextBlock target, IEnumerable<TextSegment>? value)
        => target.SetValue(SegmentsProperty, value);

    private static void OnSegmentsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock block) return;

        block.Inlines.Clear();
        if (e.NewValue is not IEnumerable<TextSegment> segments) return;

        foreach (var segment in segments)
        {
            var run = new Run(segment.Text);
            if (segment.IsMatch)
            {
                run.FontWeight = FontWeights.SemiBold;
                run.SetResourceReference(TextElement.BackgroundProperty, "SystemFillColorCautionBackgroundBrush");
            }

            block.Inlines.Add(run);
        }
    }
}
