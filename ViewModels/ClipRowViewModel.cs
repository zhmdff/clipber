using Clipber.Models;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Clipber.ViewModels;

public partial class ClipRowViewModel : ObservableObject
{
    public ClipEntry Entry { get; }

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private bool _isPinned;

    public ClipRowViewModel(ClipEntry entry)
    {
        Entry = entry;
        _isPinned = entry.IsPinned;
    }

    partial void OnIsPinnedChanged(bool value) => Entry.IsPinned = value;
}
