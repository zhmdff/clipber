using System.Collections.ObjectModel;
using Clipber.Models;
using Clipber.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Serilog;

namespace Clipber.ViewModels;

public enum PopupEmptyState { None, NothingYet, NoMatches }

public partial class PopupViewModel : ObservableObject
{
    private readonly IStorageService _storage;

    [ObservableProperty]
    private ObservableCollection<ClipEntry> _entries = new();

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private ClipType? _activeTypeFilter;

    [ObservableProperty]
    private bool _regexMode;

    [ObservableProperty]
    private ClipEntry? _selectedEntry;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private PopupEmptyState _emptyState;

    private CancellationTokenSource _searchCts = new();
    private bool _searchPending;
    private Task _latestLoad = Task.CompletedTask;
    private int _loadGeneration;

    public Action? RequestOpenVault { get; set; }
    public Action? RequestOpenSettings { get; set; }

    public PopupViewModel(IStorageService storage)
    {
        _storage = storage;
    }

    partial void OnSearchTextChanged(string value) => ScheduleSearch();
    partial void OnActiveTypeFilterChanged(ClipType? value) => ScheduleSearch();
    partial void OnRegexModeChanged(bool value) => ScheduleSearch();

    private void ScheduleSearch()
    {
        _searchCts.Cancel();
        _searchCts = new CancellationTokenSource();
        _searchPending = true;
        _ = DebounceAsync(_searchCts.Token);
    }

    private async Task DebounceAsync(CancellationToken token)
    {
        try { await Task.Delay(200, token); }
        catch (OperationCanceledException) { return; }
        await LoadEntriesAsync();
    }

    public Task LoadEntriesAsync()
    {
        _searchCts.Cancel();
        _searchPending = false;
        return _latestLoad = LoadAsync(++_loadGeneration);
    }

    /// <summary>Completes once the list reflects the current query, so keys never act on stale rows.</summary>
    public async Task FlushPendingSearchAsync()
    {
        while (true)
        {
            if (_searchPending) _ = LoadEntriesAsync();
            var load = _latestLoad;
            await load;
            if (!_searchPending && load == _latestLoad) return;
        }
    }

    private async Task LoadAsync(int generation)
    {
        using (Perf.Measure("search.total"))
        {
            IsLoading = true;
            try
            {
                var results = await _storage.SearchAsync(new SearchQuery
                {
                    Text = string.IsNullOrWhiteSpace(SearchText) ? null : SearchText,
                    UseRegex = RegexMode,
                    FilterType = ActiveTypeFilter,
                    Page = 1,
                    PageSize = 50
                });
                if (generation != _loadGeneration) return;

                Entries = new ObservableCollection<ClipEntry>(results);
                SelectedEntry = Entries.FirstOrDefault();
                UpdateEmptyState();
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Popup search failed");
                // The rows belong to an older query, so Enter must not paste one of them.
                if (generation == _loadGeneration)
                    SelectedEntry = null;
            }
            finally
            {
                if (generation == _loadGeneration)
                    IsLoading = false;
            }
        }
    }

    private void UpdateEmptyState()
        => EmptyState = Entries.Count > 0 ? PopupEmptyState.None
            : string.IsNullOrWhiteSpace(SearchText) && ActiveTypeFilter is null ? PopupEmptyState.NothingYet
            : PopupEmptyState.NoMatches;

    public static bool DeleteTargetsClip(int caretIndex, int textLength, int selectionLength)
        => selectionLength == 0 && caretIndex >= textLength;

    [RelayCommand]
    private async Task CopyAsync(ClipEntry? entry)
    {
        entry ??= SelectedEntry;
        if (entry is null) return;

        if (entry.Type == ClipType.Image && entry.ImageData == null)
            entry.ImageData = await _storage.GetImageDataAsync(entry.Id);

        ClipboardWriteHelper.Copy(entry);
    }

    [RelayCommand]
    private async Task PinAsync(ClipEntry? entry)
    {
        entry ??= SelectedEntry;
        if (entry is null) return;
        var pinned = !entry.IsPinned;
        await _storage.PinAsync(entry.Id, pinned);
        entry.IsPinned = pinned;
    }

    [RelayCommand]
    private async Task DeleteAsync(ClipEntry? entry)
    {
        entry ??= SelectedEntry;
        if (entry is null) return;
        await _storage.DeleteAsync(entry.Id);
        var index = Entries.IndexOf(entry);
        if (index < 0) return;

        var wasSelected = SelectedEntry == entry;
        Entries.RemoveAt(index);
        if (wasSelected)
            SelectedEntry = Entries.Count == 0 ? null : Entries[Math.Min(index, Entries.Count - 1)];
        UpdateEmptyState();
    }

    [RelayCommand]
    private Task AddTagAsync(ClipEntry? entry)
    {
        return Task.CompletedTask;
    }

    public async Task AddTagToEntryAsync(ClipEntry entry, string tagName)
    {
        if (string.IsNullOrWhiteSpace(tagName)) return;
        await _storage.AddTagAsync(entry.Id, tagName);
        await LoadEntriesAsync();
    }

    [RelayCommand]
    private void OpenSettings() => RequestOpenSettings?.Invoke();

    [RelayCommand]
    private void OpenVault() => RequestOpenVault?.Invoke();

    public void SelectNext()
    {
        if (Entries.Count == 0) return;
        var idx = SelectedEntry is null ? 0 : Entries.IndexOf(SelectedEntry) + 1;
        SelectedEntry = Entries[Math.Min(idx, Entries.Count - 1)];
    }

    public void SelectPrev()
    {
        if (Entries.Count == 0) return;
        var idx = SelectedEntry is null ? 0 : Entries.IndexOf(SelectedEntry) - 1;
        SelectedEntry = Entries[Math.Max(idx, 0)];
    }
}
