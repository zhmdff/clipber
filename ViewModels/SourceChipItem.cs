using Clipber.Services;

namespace Clipber.ViewModels;

public partial class SourceChipItem : CommunityToolkit.Mvvm.ComponentModel.ObservableObject
{
    public string Name { get; }

    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
    private bool _isSelected;

    public SourceChipItem(string name, bool isSelected = false)
    {
        Name = name;
        _isSelected = isSelected;
    }
}

public sealed class TextSegment
{
    public string Text { get; }
    public bool IsMatch { get; }

    public TextSegment(string text, bool isMatch)
    {
        Text = text;
        IsMatch = isMatch;
    }
}
