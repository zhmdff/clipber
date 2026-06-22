using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;

namespace Clipber.Models;

public class ClipEntry
{
    public int Id { get; set; }
    public string? TextContent { get; set; }
    public byte[]? ImageData { get; set; }

    // Stored as JSON in SQLite
    public string? FilePathsJson { get; set; }

    [NotMapped]
    public string[]? FilePaths
    {
        get => FilePathsJson is null ? null : JsonSerializer.Deserialize<string[]>(FilePathsJson);
        set => FilePathsJson = value is null ? null : JsonSerializer.Serialize(value);
    }

    public ClipType Type { get; set; }
    public DateTime CopiedAt { get; set; }
    public bool IsPinned { get; set; }
    public string? SourceApp { get; set; }

    /// <summary>MD5 hash of content used to detect duplicates.</summary>
    public string? ContentHash { get; set; }

    public List<ClipEntryTag> ClipEntryTags { get; set; } = new();

    [NotMapped]
    public IEnumerable<Tag> Tags => ClipEntryTags.Select(t => t.Tag);
}
