using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Clipber.Models;

public class ClipEntry : ObservableObject
{
    private const int PreviewLength = 500;
    private byte[]? _imageData;
    private bool _isPinned;

    public int Id { get; set; }
    public string? TextContent { get; set; }

    [NotMapped]
    public byte[]? ImageData
    {
        get => _imageData;
        set => SetProperty(ref _imageData, value);
    }

    /// <summary>Start of <see cref="TextContent"/>, so list rows never lay out huge clips.</summary>
    [NotMapped]
    public string? PreviewText
    {
        get
        {
            if (TextContent is null || TextContent.Length <= PreviewLength) return TextContent;
            var cut = char.IsHighSurrogate(TextContent[PreviewLength - 1]) ? PreviewLength - 1 : PreviewLength;
            return TextContent[..cut] + "…";
        }
    }

    public string? FilePathsJson { get; set; }

    [NotMapped]
    public string[]? FilePaths
    {
        get => FilePathsJson is null ? null : JsonSerializer.Deserialize<string[]>(FilePathsJson);
        set => FilePathsJson = value is null ? null : JsonSerializer.Serialize(value);
    }

    public ClipType Type { get; set; }
    public DateTime CopiedAt { get; set; }
    public bool IsPinned
    {
        get => _isPinned;
        set => SetProperty(ref _isPinned, value);
    }

    public string? SourceApp { get; set; }

    public string? ContentHash { get; set; }

    public string? ImageHash { get; set; }
    public int? ImageWidth { get; set; }
    public int? ImageHeight { get; set; }
    public long? ImageSizeBytes { get; set; }
    public byte[]? Thumbnail { get; set; }

    public List<ClipEntryTag> ClipEntryTags { get; set; } = new();

    [NotMapped]
    public IEnumerable<Tag> Tags => ClipEntryTags.Select(t => t.Tag);
}
