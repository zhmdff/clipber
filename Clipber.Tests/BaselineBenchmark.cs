using System.Diagnostics;
using System.IO;
using Clipber.Data;
using Clipber.Models;
using Clipber.Services;
using Microsoft.EntityFrameworkCore;
using Xunit.Abstractions;

namespace Clipber.Tests;

public class BaselineBenchmark
{
    private readonly ITestOutputHelper _output;

    public BaselineBenchmark(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public async Task MeasureBaseline()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var dir = Path.Combine(appData, "ClipboardVault");
        var dbPath = Path.Combine(dir, "vault.db");
        if (!File.Exists(dbPath))
        {
            _output.WriteLine("vault.db does not exist, skipping baseline");
            return;
        }

        var imageStore = new ImageStore(Path.Combine(dir, "images"));
        Perf.Init();
        var migration = new DatabaseMigrationService(dbPath, imageStore);
        await migration.MigrateAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={dbPath}")
            .Options;

        var db = new AppDbContext(options);
        var storage = new StorageService(db, imageStore);
        var searchService = new ClipSearchService(storage);

        var initialWorkingSet = Process.GetCurrentProcess().WorkingSet64 / (1024 * 1024);
        var initialHeap = GC.GetTotalMemory(false) / (1024 * 1024);
        _output.WriteLine($"Post-Migration WorkingSet: {initialWorkingSet} MB, GC Heap: {initialHeap} MB");

        var sw = Stopwatch.StartNew();
        var (searchItems, count) = await searchService.SearchPageAsync(new SearchQuery { Page = 1, PageSize = 25 });
        sw.Stop();
        _output.WriteLine($"Post-Migration 1st search: {sw.ElapsedMilliseconds} ms, count: {count}, items: {searchItems.Count}");

        var latencies = new List<long>();
        var queries = new[] { "test", "http", "a", "error", "" };
        foreach (var q in queries)
        {
            sw.Restart();
            var (items, c) = await searchService.SearchPageAsync(new SearchQuery { Text = q, Page = 1, PageSize = 25 });
            sw.Stop();
            latencies.Add(sw.ElapsedMilliseconds);
            _output.WriteLine($"Search '{q}': {sw.ElapsedMilliseconds} ms (Count={c}, Items={items.Count})");
        }

        var popupVm = new ViewModels.PopupViewModel(storage);
        sw.Restart();
        await popupVm.LoadEntriesAsync();
        sw.Stop();
        _output.WriteLine($"Popup LoadEntries: {sw.ElapsedMilliseconds} ms (Items={popupVm.Entries.Count})");

        var endWorkingSet = Process.GetCurrentProcess().WorkingSet64 / (1024 * 1024);
        var endHeap = GC.GetTotalMemory(false) / (1024 * 1024);
        _output.WriteLine($"End WorkingSet: {endWorkingSet} MB, GC Heap: {endHeap} MB");
        _output.WriteLine($"Search latencies: [{string.Join(", ", latencies)}] ms");
        Serilog.Log.CloseAndFlush();
    }
}
