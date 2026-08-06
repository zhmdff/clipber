using Clipber.Data;
using Clipber.Models;
using Clipber.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Clipber.Tests;

public class StorageServiceTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly AppDbContext _db;
    private readonly StorageService _storage;

    public StorageServiceTests()
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_conn)
            .Options;
        _db = new AppDbContext(options);
        _db.Database.EnsureCreated();
        _storage = new StorageService(_db);
    }

    public void Dispose()
    {
        _db.Dispose();
        _conn.Dispose();
    }

    private async Task SeedAsync()
    {
        _db.ClipEntries.AddRange(
            new ClipEntry { TextContent = "hello world", Type = ClipType.Text, CopiedAt = DateTime.UtcNow.AddDays(-2), IsPinned = false },
            new ClipEntry { TextContent = "pinned note", Type = ClipType.Text, CopiedAt = DateTime.UtcNow.AddDays(-1), IsPinned = true },
            new ClipEntry { TextContent = "https://example.com", Type = ClipType.Url, CopiedAt = DateTime.UtcNow, IsPinned = false }
        );
        await _db.SaveChangesAsync();
    }

    [Fact]
    public async Task CountAsync_filters_by_type()
    {
        await SeedAsync();
        var n = await _storage.CountAsync(new SearchQuery { FilterType = ClipType.Url });
        Assert.Equal(1, n);
    }

    [Fact]
    public async Task CountAsync_filters_by_pinned()
    {
        await SeedAsync();
        var n = await _storage.CountAsync(new SearchQuery { PinnedOnly = true });
        Assert.Equal(1, n);
    }

    [Fact]
    public async Task CountAsync_filters_by_text()
    {
        await SeedAsync();
        var n = await _storage.CountAsync(new SearchQuery { Text = "hello" });
        Assert.Equal(1, n);
    }

    [Fact]
    public async Task DeleteManyAsync_removes_only_given_ids()
    {
        await SeedAsync();
        var ids = await _db.ClipEntries.Select(e => e.Id).Take(2).ToListAsync();
        await _storage.DeleteManyAsync(ids);
        Assert.Equal(1, await _db.ClipEntries.CountAsync());
    }

    [Fact]
    public async Task PinManyAsync_sets_pin_flag()
    {
        await SeedAsync();
        var id = await _db.ClipEntries.Where(e => !e.IsPinned).Select(e => e.Id).FirstAsync();
        await _storage.PinManyAsync(new[] { id }, true);
        Assert.True((await _db.ClipEntries.FindAsync(id))!.IsPinned);
    }

    [Fact]
    public async Task GetByIdsAsync_returns_requested_entries()
    {
        await SeedAsync();
        var id = await _db.ClipEntries.Select(e => e.Id).FirstAsync();
        var list = await _storage.GetByIdsAsync(new[] { id });
        Assert.Single(list);
        Assert.Equal(id, list[0].Id);
    }

    [Fact]
    public async Task GetAllTagsAsync_returns_tags()
    {
        _db.Tags.Add(new Tag { Name = "work", Color = "#f00" });
        await _db.SaveChangesAsync();
        var tags = await _storage.GetAllTagsAsync();
        Assert.Contains(tags, t => t.Name == "work");
    }
}
