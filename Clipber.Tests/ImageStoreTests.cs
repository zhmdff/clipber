using System.IO;
using Clipber.Services;
using Xunit;

namespace Clipber.Tests;

public class ImageStoreTests : IDisposable
{
    private readonly string _testDir;
    private readonly ImageStore _store;

    public ImageStoreTests()
    {
        _testDir = Path.Combine(Path.GetTempPath(), "Clipber_ImageStoreTests_" + Guid.NewGuid().ToString("N"));
        _store = new ImageStore(_testDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_testDir))
        {
            try { Directory.Delete(_testDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task SaveAsync_saves_image_and_returns_hash()
    {
        var bytes = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10, 1, 2, 3, 4 };
        var hash = await _store.SaveAsync(bytes);

        Assert.NotNull(hash);
        Assert.True(hash.Length >= 64);

        var path = _store.GetPath(hash);
        Assert.True(File.Exists(path));

        var readBytes = await _store.ReadAsync(hash);
        Assert.Equal(bytes, readBytes);
    }

    [Fact]
    public async Task SaveAsync_dedupes_same_image()
    {
        var bytes = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10, 5, 6, 7, 8 };
        var hash1 = await _store.SaveAsync(bytes);
        var hash2 = await _store.SaveAsync(bytes);

        Assert.Equal(hash1, hash2);

        var prefix = hash1[..2];
        var dir = Path.Combine(_testDir, prefix);
        var files = Directory.GetFiles(dir, "*.png");
        Assert.Single(files);
    }

    [Fact]
    public async Task DeleteIfUnreferencedAsync_deletes_when_not_referenced()
    {
        var bytes = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10, 9, 10, 11 };
        var hash = await _store.SaveAsync(bytes);

        var deleted = await _store.DeleteIfUnreferencedAsync(hash, _ => Task.FromResult(false));
        Assert.True(deleted);
        Assert.False(File.Exists(_store.GetPath(hash)));
    }

    [Fact]
    public async Task DeleteIfUnreferencedAsync_preserves_when_referenced()
    {
        var bytes = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10, 12, 13, 14 };
        var hash = await _store.SaveAsync(bytes);

        var deleted = await _store.DeleteIfUnreferencedAsync(hash, _ => Task.FromResult(true));
        Assert.False(deleted);
        Assert.True(File.Exists(_store.GetPath(hash)));
    }
}
