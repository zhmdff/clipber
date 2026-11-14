using Clipber.Data;
using Clipber.Models;
using Clipber.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Clipber.Tests;

public class SearchPageAsyncTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly AppDbContext _db;
    private readonly StorageService _storage;
    private readonly ClipSearchService _search;

    public SearchPageAsyncTests()
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_conn)
            .Options;
        _db = new AppDbContext(options);
        _db.Database.EnsureCreated();
        _storage = new StorageService(_db);
        _search = new ClipSearchService(_storage);
    }

    public void Dispose()
    {
        _db.Dispose();
        _conn.Dispose();
    }

    private async Task SeedDataAsync(int count)
    {
        var baseTime = DateTime.UtcNow;
        for (var i = 1; i <= count; i++)
        {
            _db.ClipEntries.Add(new ClipEntry
            {
                TextContent = $"Item {i:D3} content",
                Type = ClipType.Text,
                CopiedAt = baseTime.AddMinutes(-i),
                IsPinned = i % 5 == 0,
                SourceApp = "test.exe"
            });
        }
        await _db.SaveChangesAsync();
    }

    [Fact]
    public async Task SearchPageAsync_returns_correct_total_and_page_items()
    {
        await SeedDataAsync(55);

        var (items, total) = await _search.SearchPageAsync(new SearchQuery
        {
            Page = 1,
            PageSize = 20
        });

        Assert.Equal(55, total);
        Assert.Equal(20, items.Count);
    }

    [Fact]
    public async Task SearchPageAsync_pages_do_not_overlap()
    {
        await SeedDataAsync(30);

        var (page1, total1) = await _search.SearchPageAsync(new SearchQuery
        {
            Page = 1,
            PageSize = 10
        });
        var (page2, total2) = await _search.SearchPageAsync(new SearchQuery
        {
            Page = 2,
            PageSize = 10
        });

        Assert.Equal(30, total1);
        Assert.Equal(30, total2);
        Assert.Equal(10, page1.Count);
        Assert.Equal(10, page2.Count);

        var ids1 = page1.Select(x => x.Id).ToHashSet();
        var ids2 = page2.Select(x => x.Id).ToHashSet();
        Assert.Empty(ids1.Intersect(ids2));
    }

    [Fact]
    public async Task SearchPageAsync_filters_by_text_and_counts()
    {
        await SeedDataAsync(20);
        _db.ClipEntries.Add(new ClipEntry
        {
            TextContent = "special unique keyword here",
            Type = ClipType.Text,
            CopiedAt = DateTime.UtcNow
        });
        await _db.SaveChangesAsync();

        var (items, total) = await _search.SearchPageAsync(new SearchQuery
        {
            Text = "special unique",
            Page = 1,
            PageSize = 10
        });

        Assert.Equal(1, total);
        Assert.Single(items);
        Assert.Equal("special unique keyword here", items[0].TextContent);
    }
}
