using Clipber.Models;
using Clipber.ViewModels;
using Xunit;

namespace Clipber.Tests;

public class PopupViewModelTests
{
    private readonly FakeStorage _storage = new();

    private PopupViewModel Create() => new(_storage);

    private static ClipEntry Entry(int id) => new() { Id = id, TextContent = $"clip {id}" };

    private void Returns(params ClipEntry[] entries)
        => _storage.OnSearch = _ => Task.FromResult(entries.ToList());

    [Fact]
    public async Task Older_load_cannot_overwrite_newer()
    {
        var pending = new List<TaskCompletionSource<List<ClipEntry>>>();
        _storage.OnSearch = _ =>
        {
            pending.Add(new TaskCompletionSource<List<ClipEntry>>());
            return pending[^1].Task;
        };
        var vm = Create();

        var first = vm.LoadEntriesAsync();
        var second = vm.LoadEntriesAsync();
        pending[1].SetResult(new() { Entry(2) });
        await second;
        pending[0].SetResult(new() { Entry(1) });
        await first;

        Assert.Equal(2, Assert.Single(vm.Entries).Id);
        Assert.False(vm.IsLoading);
    }

    [Fact]
    public async Task Load_selects_first_entry()
    {
        Returns(Entry(1), Entry(2));
        var vm = Create();

        await vm.LoadEntriesAsync();

        Assert.Equal(1, vm.SelectedEntry!.Id);
    }

    [Fact]
    public async Task Flush_runs_pending_search_immediately()
    {
        _storage.OnSearch = q => Task.FromResult(new List<ClipEntry> { Entry(q.Text == "b" ? 7 : 1) });
        var vm = Create();

        vm.SearchText = "b";
        await vm.FlushPendingSearchAsync();

        Assert.Equal("b", _storage.Queries[^1].Text);
        Assert.Equal(7, vm.SelectedEntry!.Id);
    }

    [Fact]
    public async Task Flush_waits_for_load_in_flight()
    {
        var pending = new TaskCompletionSource<List<ClipEntry>>();
        _storage.OnSearch = _ => pending.Task;
        var vm = Create();

        _ = vm.LoadEntriesAsync();
        var flush = vm.FlushPendingSearchAsync();
        Assert.False(flush.IsCompleted);
        pending.SetResult(new() { Entry(3) });
        await flush;

        Assert.Equal(3, vm.SelectedEntry!.Id);
    }

    [Fact]
    public async Task Pin_raises_change_on_entry()
    {
        var entry = Entry(1);
        var changed = new List<string?>();
        ((System.ComponentModel.INotifyPropertyChanged)(object)entry).PropertyChanged +=
            (_, e) => changed.Add(e.PropertyName);
        var vm = Create();

        await vm.PinCommand.ExecuteAsync(entry);

        Assert.True(entry.IsPinned);
        Assert.Contains(nameof(ClipEntry.IsPinned), changed);
    }

    [Theory]
    [InlineData(1, 2)] // delete middle: next one
    [InlineData(2, 1)] // delete last: previous one
    public async Task Delete_selects_neighbor(int deleteIndex, int remainingIndex)
    {
        var entries = new[] { Entry(1), Entry(2), Entry(3) };
        Returns(entries);
        var vm = Create();
        await vm.LoadEntriesAsync();
        vm.SelectedEntry = entries[deleteIndex];

        await vm.DeleteCommand.ExecuteAsync(entries[deleteIndex]);


        Assert.Same(entries[remainingIndex], vm.SelectedEntry);
    }

    [Fact]
    public async Task EmptyState_distinguishes_no_data_from_no_matches()
    {
        var vm = Create();
        await vm.LoadEntriesAsync();
        Assert.Equal(PopupEmptyState.NothingYet, vm.EmptyState);

        vm.SearchText = "zzz";
        await vm.FlushPendingSearchAsync();
        Assert.Equal(PopupEmptyState.NoMatches, vm.EmptyState);

        vm.SearchText = "";
        Returns(Entry(1));
        await vm.FlushPendingSearchAsync();
        Assert.Equal(PopupEmptyState.None, vm.EmptyState);

        await vm.DeleteCommand.ExecuteAsync(vm.Entries[0]);
        Assert.Equal(PopupEmptyState.NothingYet, vm.EmptyState);
    }

    [Fact]
    public async Task Storage_failure_does_not_throw()
    {
        Returns(Entry(1));
        var vm = Create();
        await vm.LoadEntriesAsync();
        _storage.OnSearch = _ => Task.FromException<List<ClipEntry>>(new InvalidOperationException("db"));

        await vm.LoadEntriesAsync();

        Assert.Single(vm.Entries);
        Assert.False(vm.IsLoading);
    }

    [Fact]
    public async Task Failed_search_leaves_nothing_for_enter_to_paste()
    {
        Returns(Entry(1));
        var vm = Create();
        await vm.LoadEntriesAsync();
        _storage.OnSearch = _ => Task.FromException<List<ClipEntry>>(new InvalidOperationException("db"));

        vm.SearchText = "other";
        await vm.FlushPendingSearchAsync();

        Assert.Null(vm.SelectedEntry);
    }

    [Fact]
    public void PreviewText_truncates_without_splitting_emoji()
    {
        var full = new string('a', 499) + "😀" + new string('b', 10000);
        var entry = new ClipEntry { TextContent = full };

        Assert.Equal(new string('a', 499) + "…", entry.PreviewText);
        Assert.Equal(full, entry.TextContent);
    }

    [Theory]
    [InlineData(5, 5, 0, true)]
    [InlineData(0, 5, 0, false)]
    [InlineData(5, 5, 2, false)]
    [InlineData(0, 0, 0, true)]
    public void Delete_key_target(int caret, int length, int selection, bool expected)
        => Assert.Equal(expected, PopupViewModel.DeleteTargetsClip(caret, length, selection));
}
