using System.IO.Compression;
using System.Text.Json;
using Clipber.Models;

namespace Clipber.Services;

public class ExportService
{
    public async Task ExportZipAsync(
        IReadOnlyList<ClipEntry> entries,
        string zipPath,
        CancellationToken ct = default)
    {
        if (entries.Count == 0)
            throw new InvalidOperationException("Nothing to export.");

        if (File.Exists(zipPath)) File.Delete(zipPath);

        var clips = new List<object>();
        using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);

        foreach (var e in entries)
        {
            ct.ThrowIfCancellationRequested();
            string? imageFile = null;
            if (e.Type == ClipType.Image && e.ImageData is { Length: > 0 })
            {
                imageFile = $"images/{e.Id}.png";
                var entry = zip.CreateEntry(imageFile, CompressionLevel.Optimal);
                await using var s = entry.Open();
                await s.WriteAsync(e.ImageData, ct);
            }

            clips.Add(new
            {
                id = e.Id,
                type = e.Type.ToString(),
                textContent = e.TextContent,
                filePaths = e.FilePaths,
                copiedAt = e.CopiedAt,
                isPinned = e.IsPinned,
                sourceApp = e.SourceApp,
                contentHash = e.ContentHash,
                tags = e.Tags.Select(t => t.Name).ToArray(),
                imageFile
            });
        }

        var payload = new { exportedAt = DateTime.UtcNow, version = 1, clips };
        var jsonEntry = zip.CreateEntry("clips.json", CompressionLevel.Optimal);
        await using (var js = jsonEntry.Open())
        await JsonSerializer.SerializeAsync(js, payload, new JsonSerializerOptions { WriteIndented = true }, ct);
    }
}
