namespace Clipber.Models;

/// <summary>Explicit join entity for ClipEntry ↔ Tag many-to-many.</summary>
public class ClipEntryTag
{
    public int ClipEntryId { get; set; }
    public ClipEntry ClipEntry { get; set; } = null!;

    public int TagId { get; set; }
    public Tag Tag { get; set; } = null!;
}
