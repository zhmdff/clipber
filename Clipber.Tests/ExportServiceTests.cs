using System.IO;
using System.IO.Compression;
using System.Text.Json;
using Clipber.Models;
using Clipber.Services;

namespace Clipber.Tests;

public class ExportServiceTests
{
    [Fact]
    public async Task ExportZipAsync_writes_json_and_image()
    {
        var png = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");
        var entries = new List<ClipEntry>
        {
            new() { Id = 1, Type = ClipType.Text, TextContent = "hi", CopiedAt = DateTime.UtcNow, IsPinned = false },
            new() { Id = 2, Type = ClipType.Image, ImageData = png, CopiedAt = DateTime.UtcNow, IsPinned = true }
        };
        var path = Path.Combine(Path.GetTempPath(), $"clipber-export-{Guid.NewGuid():N}.zip");
        try
        {
            var svc = new ExportService();
            await svc.ExportZipAsync(entries, path);
            Assert.True(File.Exists(path));
            using var zip = ZipFile.OpenRead(path);
            Assert.NotNull(zip.GetEntry("clips.json"));
            Assert.NotNull(zip.GetEntry("images/2.png"));
            using var jsonStream = zip.GetEntry("clips.json")!.Open();
            using var doc = await JsonDocument.ParseAsync(jsonStream);
            Assert.Equal(2, doc.RootElement.GetProperty("clips").GetArrayLength());
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public async Task ExportZipAsync_empty_throws()
    {
        var svc = new ExportService();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            svc.ExportZipAsync(Array.Empty<ClipEntry>(), Path.GetTempFileName()));
    }
}
