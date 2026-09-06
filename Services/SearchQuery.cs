using Clipber.Models;

namespace Clipber.Services;

public class SearchQuery
{
    public string? Text { get; set; }
    public bool UseRegex { get; set; }
    public SearchMode Mode { get; set; } = SearchMode.Contains;
    public bool CaseSensitive { get; set; }
    public ClipType? FilterType { get; set; }
    public bool PinnedOnly { get; set; }
    public string? TagName { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    public IReadOnlyList<string>? SourceApps { get; set; }
    public string? SourceText { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 50;
}
