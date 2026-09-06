using Clipber.Models;
using Clipber.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using System.Collections.ObjectModel;

namespace Clipber.ViewModels;

public partial class ClipRowViewModel : ObservableObject
{
    public ClipEntry Entry { get; }

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private bool _isPinned;

    [ObservableProperty]
    private bool _hasHighlight;

    public ObservableCollection<TextSegment> PreviewSegments { get; } = new();

    public ClipRowViewModel(ClipEntry entry)
    {
        Entry = entry;
        _isPinned = entry.IsPinned;
        ApplyPlainPreview(entry.TextContent);
    }

    partial void OnIsPinnedChanged(bool value) => Entry.IsPinned = value;

    public void ApplyHighlights(string? text, IReadOnlyList<TextMatchSpan> spans)
    {
        PreviewSegments.Clear();
        if (string.IsNullOrEmpty(text))
        {
            HasHighlight = false;
            return;
        }

        if (spans.Count == 0)
        {
            ApplyPlainPreview(text);
            return;
        }

        HasHighlight = true;
        var ordered = spans
            .Where(s => s.Start >= 0 && s.Length > 0 && s.Start < text.Length)
            .OrderBy(s => s.Start)
            .ToList();

        var cursor = 0;
        foreach (var span in ordered)
        {
            var start = Math.Min(span.Start, text.Length);
            var end = Math.Min(start + span.Length, text.Length);
            if (start < cursor)
                continue;

            if (start > cursor)
                PreviewSegments.Add(new TextSegment(text[cursor..start], false));

            if (end > start)
                PreviewSegments.Add(new TextSegment(text[start..end], true));

            cursor = end;
        }

        if (cursor < text.Length)
            PreviewSegments.Add(new TextSegment(text[cursor..], false));
    }

    private void ApplyPlainPreview(string? text)
    {
        PreviewSegments.Clear();
        HasHighlight = false;
        if (!string.IsNullOrEmpty(text))
            PreviewSegments.Add(new TextSegment(text, false));
    }
}
