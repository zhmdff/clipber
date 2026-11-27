using Clipber.Models;
using Clipber.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using System.Collections.ObjectModel;

namespace Clipber.ViewModels;

public partial class ClipRowViewModel : ObservableObject
{
    private const int PreviewLength = 500;
    private const int LateMatch = 200;
    private const int LeadIn = 60;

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
        ApplyHighlights(entry.TextContent, Array.Empty<TextMatchSpan>());
    }

    partial void OnIsPinnedChanged(bool value) => Entry.IsPinned = value;

    /// <summary>Builds a short preview around the first match, with matches marked.</summary>
    public void ApplyHighlights(string? text, IReadOnlyList<TextMatchSpan> spans)
    {
        PreviewSegments.Clear();
        HasHighlight = false;
        if (string.IsNullOrEmpty(text))
            return;

        var ordered = spans
            .Where(s => s.Start >= 0 && s.Length > 0 && s.Start < text.Length)
            .OrderBy(s => s.Start)
            .ToList();

        var from = ordered.Count > 0 && ordered[0].Start > LateMatch ? ordered[0].Start - LeadIn : 0;
        var to = Math.Min(text.Length, from + PreviewLength);
        // Never cut a surrogate pair in half.
        if (from > 0 && char.IsLowSurrogate(text[from])) from--;
        if (to < text.Length && char.IsHighSurrogate(text[to - 1])) to--;

        if (from > 0)
            PreviewSegments.Add(new TextSegment("…", false));

        var cursor = from;
        foreach (var span in ordered)
        {
            var start = span.Start;
            var end = Math.Min(start + span.Length, to);
            if (start < cursor || start >= to)
                continue;

            if (start > cursor)
                PreviewSegments.Add(new TextSegment(text[cursor..start], false));

            PreviewSegments.Add(new TextSegment(text[start..end], true));
            HasHighlight = true;
            cursor = end;
        }

        if (cursor < to)
            PreviewSegments.Add(new TextSegment(text[cursor..to], false));

        if (to < text.Length)
            PreviewSegments.Add(new TextSegment("…", false));
    }
}
