namespace Clipber.ViewModels;

public sealed class PageItem
{
    public int? PageNumber { get; init; }
    public bool IsEllipsis => PageNumber is null;
    public bool IsCurrent { get; init; }
    public string Display => IsEllipsis ? "…" : PageNumber!.Value.ToString();
}
