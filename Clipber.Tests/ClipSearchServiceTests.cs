using Clipber.Data;
using Clipber.Models;
using Clipber.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Clipber.Tests;

public class ClipSearchServiceTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly AppDbContext _db;
    private readonly StorageService _storage;
    private readonly ClipSearchService _search;

    public ClipSearchServiceTests()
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

    private async Task SeedAsync()
    {
        var chrome = new ClipEntry
        {
            TextContent = "hello from chrome",
            Type = ClipType.Text,
            SourceApp = "chrome.exe",
            CopiedAt = DateTime.UtcNow.AddMinutes(-3)
        };
        var code = new ClipEntry
        {
            TextContent = "func main()",
            Type = ClipType.Code,
            SourceApp = "Code.exe",
            CopiedAt = DateTime.UtcNow.AddMinutes(-2)
        };
        var tagged = new ClipEntry
        {
            TextContent = "meeting notes",
            Type = ClipType.Text,
            SourceApp = "Outlook.exe",
            CopiedAt = DateTime.UtcNow.AddMinutes(-1)
        };

        _db.ClipEntries.AddRange(chrome, code, tagged);
        await _db.SaveChangesAsync();

        var tag = new Tag { Name = "work", Color = "#00f" };
        _db.Tags.Add(tag);
        await _db.SaveChangesAsync();
        _db.ClipEntryTags.Add(new ClipEntryTag { ClipEntryId = tagged.Id, TagId = tag.Id });
        await _db.SaveChangesAsync();
    }

    [Fact]
    public async Task Search_matches_source_app_text()
    {
        await SeedAsync();
        var results = await _search.SearchAsync(new SearchQuery { Text = "chrome.exe", Mode = SearchMode.Contains });
        Assert.Single(results);
        Assert.Equal("chrome.exe", results[0].SourceApp);
    }

    [Fact]
    public async Task Search_matches_tag_name()
    {
        await SeedAsync();
        var results = await _search.SearchAsync(new SearchQuery { Text = "work", Mode = SearchMode.Contains });
        Assert.Single(results);
        Assert.Equal("meeting notes", results[0].TextContent);
    }

    [Fact]
    public async Task WholeWord_does_not_match_partial()
    {
        await SeedAsync();
        var results = await _search.SearchAsync(new SearchQuery { Text = "main", Mode = SearchMode.WholeWord });
        Assert.Single(results);

        var partial = await _search.SearchAsync(new SearchQuery { Text = "mai", Mode = SearchMode.WholeWord });
        Assert.Empty(partial);
    }

    [Fact]
    public async Task Regex_mode_filters()
    {
        await SeedAsync();
        var results = await _search.SearchAsync(new SearchQuery
        {
            Text = @"hello\s+from",
            Mode = SearchMode.Regex
        });
        Assert.Single(results);
    }

    [Fact]
    public async Task Invalid_regex_returns_empty()
    {
        await SeedAsync();
        var q = new SearchQuery { Text = "(", Mode = SearchMode.Regex };
        Assert.False(_search.IsValidQuery(q, out var error));
        Assert.NotNull(error);
        Assert.Empty(await _search.SearchAsync(q));
        Assert.Equal(0, await _search.CountAsync(q));
    }

    [Fact]
    public async Task CaseSensitive_toggle_works()
    {
        await SeedAsync();
        var insensitive = await _search.SearchAsync(new SearchQuery
        {
            Text = "HELLO",
            Mode = SearchMode.Contains,
            CaseSensitive = false
        });
        Assert.Single(insensitive);

        var sensitive = await _search.SearchAsync(new SearchQuery
        {
            Text = "HELLO",
            Mode = SearchMode.Contains,
            CaseSensitive = true
        });
        Assert.Empty(sensitive);
    }

    [Fact]
    public async Task SourceApps_filter_and_source_text()
    {
        await SeedAsync();
        var byChip = await _search.SearchAsync(new SearchQuery
        {
            SourceApps = new[] { "Code.exe" }
        });
        Assert.Single(byChip);
        Assert.Equal("Code.exe", byChip[0].SourceApp);

        var byText = await _search.SearchAsync(new SearchQuery
        {
            SourceText = "out"
        });
        Assert.Single(byText);
        Assert.Equal("Outlook.exe", byText[0].SourceApp);
    }

    [Fact]
    public void FindMatches_returns_spans()
    {
        var spans = _search.FindMatches("hello hello", new SearchQuery
        {
            Text = "hello",
            Mode = SearchMode.Contains
        });
        Assert.Equal(2, spans.Count);
        Assert.Equal(0, spans[0].Start);
        Assert.Equal(6, spans[1].Start);
    }
}
