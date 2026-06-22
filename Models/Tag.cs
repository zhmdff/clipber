namespace Clipber.Models;

public class Tag
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Color { get; set; } = "#888888";

    // EF Core navigation — use ClipEntryTagsNav for model builder
    public List<ClipEntryTag> ClipEntryTagsNav { get; set; } = new();
}
