using Clipber.Data;
using Clipber.Models;
using Clipber.Services;
using Clipber.ViewModels;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Clipber.Tests;

public class VaultViewModelTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly AppDbContext _db;
    private readonly VaultViewModel _vm;

    public VaultViewModelTests()
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options);
        _db.Database.EnsureCreated();
        var storage = new StorageService(_db);
        _vm = new VaultViewModel(storage, new ClipSearchService(storage), new ExportService());
    }

    public void Dispose()
    {
        _db.Dispose();
        _conn.Dispose();
    }

    private async Task LoadAsync(int count = 3)
    {
        var now = DateTime.UtcNow;
        for (var i = 1; i <= count; i++)
        {
            _db.ClipEntries.Add(new ClipEntry
            {
                TextContent = $"clip {i}",
                Type = ClipType.Text,
                CopiedAt = now.AddMinutes(-i),
                SourceApp = "test.exe"
            });
        }
        await _db.SaveChangesAsync();
        await _vm.ReloadAsync();
    }

    private Task<int> StoredCount() => _db.ClipEntries.AsNoTracking().CountAsync();

    private void Answer(bool yes) => _vm.Confirm = (_, _) => Task.FromResult(yes);

    [Fact]
    public async Task DeleteSelected_declined_keeps_rows()
    {
        await LoadAsync();
        Answer(false);
        _vm.Rows[0].IsSelected = true;

        await _vm.DeleteSelectedCommand.ExecuteAsync(null);

        Assert.Equal(3, _vm.Rows.Count);
        Assert.Equal(3, await StoredCount());
    }

    [Fact]
    public async Task DeleteSelected_accepted_removes_them()
    {
        await LoadAsync();
        Answer(true);
        _vm.Rows[0].IsSelected = true;
        _vm.Rows[1].IsSelected = true;

        await _vm.DeleteSelectedCommand.ExecuteAsync(null);

        Assert.Single(_vm.Rows);
        Assert.Equal(1, await StoredCount());
        Assert.Equal(0, _vm.SelectedCount);
        Assert.Same(_vm.Rows[0], _vm.SelectedRow);
    }

    [Fact]
    public async Task DeleteRow_removes_only_that_row_even_when_others_checked()
    {
        await LoadAsync();
        Answer(true);
        var (first, second, third) = (_vm.Rows[0], _vm.Rows[1], _vm.Rows[2]);
        first.IsSelected = true;
        _vm.SelectedRow = second;

        await _vm.DeleteRowCommand.ExecuteAsync(second);

        Assert.Equal(new[] { first, third }, _vm.Rows);
        Assert.Same(third, _vm.SelectedRow);
        Assert.Equal(2, await StoredCount());
    }

    [Fact]
    public async Task DeleteRow_declined_keeps_row_unchecked()
    {
        await LoadAsync();
        Answer(false);

        await _vm.DeleteRowCommand.ExecuteAsync(_vm.Rows[0]);

        Assert.Equal(3, _vm.Rows.Count);
        Assert.False(_vm.HasChecked);
    }

    [Fact]
    public async Task TogglePinRow_persists()
    {
        await LoadAsync();
        var row = _vm.Rows[0];

        await _vm.TogglePinRowCommand.ExecuteAsync(row);

        Assert.True(row.IsPinned);
        Assert.True(await _db.ClipEntries.AsNoTracking().Where(e => e.Id == row.Entry.Id).Select(e => e.IsPinned).SingleAsync());
    }

    [Fact]
    public async Task SelectedCount_follows_row_checkboxes()
    {
        await LoadAsync();

        _vm.Rows[0].IsSelected = true;
        _vm.Rows[2].IsSelected = true;
        Assert.Equal(2, _vm.SelectedCount);
        Assert.True(_vm.HasChecked);

        await _vm.ReloadAsync();
        Assert.Equal(0, _vm.SelectedCount);
        Assert.False(_vm.HasChecked);
    }

    [Fact]
    public void ActiveFilterCount_ignores_search_and_type()
    {
        _vm.SearchText = "x";
        _vm.ActiveTypeFilter = ClipType.Url;
        _vm.PinnedOnly = true;

        Assert.Equal(1, _vm.ActiveFilterCount);
        Assert.Equal("Pinned only", Assert.Single(_vm.ActiveFilterChips).Label);
    }

    [Fact]
    public void RemoveFilter_resets_only_that_filter()
    {
        _vm.PinnedOnly = true;
        _vm.SourceFilterText = "code";
        _vm.FromDate = new DateTime(2026, 1, 1);

        _vm.RemoveFilterCommand.Execute(_vm.ActiveFilterChips.Single(c => c.Kind == FilterKind.SourceText));

        Assert.Equal("", _vm.SourceFilterText);
        Assert.True(_vm.PinnedOnly);
        Assert.NotNull(_vm.FromDate);
        Assert.Equal(2, _vm.ActiveFilterCount);
    }

    [Fact]
    public void ClearAllFilters_keeps_search_and_type()
    {
        _vm.SearchText = "x";
        _vm.ActiveTypeFilter = ClipType.Url;
        _vm.SearchMode = SearchMode.Regex;
        _vm.CaseSensitive = true;
        _vm.SelectedTag = "work";
        _vm.ToDate = new DateTime(2026, 1, 1);
        _vm.SourceChips.Add(new SourceChipItem("a.exe"));
        _vm.ToggleSourceFilterCommand.Execute("a.exe");
        Assert.Equal(5, _vm.ActiveFilterCount);

        _vm.ClearAllFiltersCommand.Execute(null);

        Assert.Equal(0, _vm.ActiveFilterCount);
        Assert.Empty(_vm.ActiveFilterChips);
        Assert.Equal("x", _vm.SearchText);
        Assert.Equal(ClipType.Url, _vm.ActiveTypeFilter);
    }

    [Fact]
    public async Task Narrow_layout_swaps_list_and_preview()
    {
        await LoadAsync(1);
        Answer(true);
        Assert.True(_vm.ShowList && _vm.ShowPreview);

        _vm.IsNarrow = true;
        Assert.True(_vm.ShowList);
        Assert.False(_vm.ShowPreview);

        _vm.OpenPreviewCommand.Execute(null);
        Assert.False(_vm.ShowList);
        Assert.True(_vm.ShowPreview);

        _vm.IsNarrow = false;
        Assert.True(_vm.ShowList && _vm.ShowPreview);
        Assert.False(_vm.IsPreviewOpen);

        _vm.IsNarrow = true;
        _vm.OpenPreviewCommand.Execute(null);
        await _vm.DeleteRowCommand.ExecuteAsync(_vm.Rows[0]);
        Assert.False(_vm.IsPreviewOpen);
        Assert.True(_vm.ShowList);
    }

    [Fact]
    public async Task OpenPreview_with_row_shows_that_row()
    {
        await LoadAsync();
        _vm.IsNarrow = true;

        _vm.OpenPreviewCommand.Execute(_vm.Rows[2]);

        Assert.Same(_vm.Rows[2], _vm.SelectedRow);
        Assert.True(_vm.IsPreviewOpen);
    }

    [Fact]
    public void CanHandleListKeys_false_in_settings()
    {
        Assert.True(_vm.CanHandleListKeys);
        _vm.OpenSettingsCommand.Execute(null);
        Assert.False(_vm.CanHandleListKeys);
    }

    [Fact]
    public async Task EmptyState_distinguishes_no_data_from_no_matches()
    {
        await _vm.ReloadAsync();
        Assert.Equal(VaultEmptyState.NothingYet, _vm.EmptyState);

        _vm.PinnedOnly = true;
        await _vm.ReloadAsync();
        Assert.Equal(VaultEmptyState.NoMatches, _vm.EmptyState);

        _vm.PinnedOnly = false;
        await LoadAsync(1);
        Assert.Equal(VaultEmptyState.None, _vm.EmptyState);
    }

    [Fact]
    public void Highlight_preview_centers_on_late_match()
    {
        var text = new string('a', 5000) + "needle" + new string('b', 5000);
        var row = new ClipRowViewModel(new ClipEntry { TextContent = text });

        row.ApplyHighlights(text, new[] { new TextMatchSpan(5000, 6) });

        Assert.StartsWith("…", row.PreviewSegments[0].Text);
        Assert.Equal("needle", Assert.Single(row.PreviewSegments, s => s.IsMatch).Text);
        Assert.True(row.PreviewSegments.Sum(s => s.Text.Length) <= 502);
        Assert.EndsWith("…", row.PreviewSegments[^1].Text);
    }

    [Fact]
    public void Plain_preview_is_shortened()
    {
        var row = new ClipRowViewModel(new ClipEntry { TextContent = new string('a', 10000) });

        Assert.True(row.PreviewSegments.Sum(s => s.Text.Length) <= 501);
    }
}
