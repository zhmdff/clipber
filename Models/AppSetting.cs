namespace Clipber.Models;

/// <summary>Key-value settings persisted in SQLite.</summary>
public class AppSetting
{
    public int Id { get; set; }
    public string Key { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
}
