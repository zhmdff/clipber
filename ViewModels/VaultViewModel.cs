using Clipber.Models;
using Clipber.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Collections.ObjectModel;
using System.Windows;

namespace Clipber.ViewModels;

public partial class VaultViewModel : ObservableObject
{
    public const string AllTagsLabel = "All tags";

    private readonly IStorageService _storage;
    private readonly ExportService _export;
    private CancellationTokenSource _searchCts = new();
    private CancellationTokenSource _loadCts = new();
    private int _loadGeneration;
    private int _page = 1;
    private const int PageSize = 50;

    public ObservableCollection<ClipRowViewModel> Rows { get; } = new();

    [ObservableProperty] private string _searchText = "";
    [ObservableProperty] private bool _regexMode;
    [ObservableProperty] private ClipType? _activeTypeFilter;
    [ObservableProperty] private bool _pinnedOnly;
    [ObservableProperty] private string? _selectedTag;
    [ObservableProperty] private DateTime? _fromDate;
    [ObservableProperty] private DateTime? _toDate;
    [ObservableProperty] private int _totalCount;
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private bool _canLoadMore;
    [ObservableProperty] private ClipRowViewModel? _selectedRow;
    [ObservableProperty] private ObservableCollection<string> _availableTags = new();

    public Func<string, string, bool>? Confirm { get; set; }

    public VaultViewModel(IStorageService storage, ExportService export)
    {
        _storage = storage;
        _export = export;
    }

    private SearchQuery BuildQuery(int page) => new()
    {
        Text = string.IsNullOrWhiteSpace(SearchText) ? null : SearchText,
        UseRegex = RegexMode,
        FilterType = ActiveTypeFilter,
        PinnedOnly = PinnedOnly,
        TagName = string.IsNullOrWhiteSpace(SelectedTag) || SelectedTag == AllTagsLabel ? null : SelectedTag,
        From = FromDate?.ToUniversalTime(),
        To = ToDate.HasValue
            ? DateTime.SpecifyKind(
                ToDate.Value.Date.AddDays(1).AddMilliseconds(-1),
                DateTimeKind.Local).ToUniversalTime()
            : null,
        Page = page,
        PageSize = PageSize
    };

    partial void OnSearchTextChanged(string value) => ScheduleSearch();
    partial void OnRegexModeChanged(bool value) => ScheduleSearch();
    partial void OnActiveTypeFilterChanged(ClipType? value) => ScheduleSearch();
    partial void OnPinnedOnlyChanged(bool value) => ScheduleSearch();
    partial void OnSelectedTagChanged(string? value)
    {
        if (value == AllTagsLabel)
        {
            if (SelectedTag is not null)
                SelectedTag = null;
            else
                ScheduleSearch();
            return;
        }

        ScheduleSearch();
    }
    partial void OnFromDateChanged(DateTime? value) => ScheduleSearch();
    partial void OnToDateChanged(DateTime? value) => ScheduleSearch();

    private void CancelLoadOperations()
    {
        _loadCts.Cancel();
        _loadCts = new CancellationTokenSource();
        _loadGeneration++;
    }

    private void ScheduleSearch()
    {
        _searchCts.Cancel();
        _searchCts = new CancellationTokenSource();
        CancelLoadOperations();
        var token = _searchCts.Token;

        _ = Task.Delay(200, token).ContinueWith(async t =>
        {
            if (t.IsCanceled) return;
            await Application.Current.Dispatcher.InvokeAsync(() => _ = ReloadAsync());
        }, TaskScheduler.Default);
    }

    public async Task ReloadAsync()
    {
        CancelLoadOperations();
        var generation = _loadGeneration;
        var token = _loadCts.Token;

        IsLoading = true;
        try
        {
            _page = 1;
            var query = BuildQuery(1);
            var count = await _storage.CountAsync(query);
            token.ThrowIfCancellationRequested();

            var results = await _storage.SearchAsync(query);
            token.ThrowIfCancellationRequested();
            if (generation != _loadGeneration) return;

            TotalCount = count;
            Rows.Clear();
            foreach (var entry in results)
                Rows.Add(new ClipRowViewModel(entry));

            CanLoadMore = Rows.Count < TotalCount;
            SelectedRow = Rows.FirstOrDefault();
        }
        catch (OperationCanceledException)
        {
            return;
        }
        finally
        {
            if (generation == _loadGeneration)
                IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task LoadMoreAsync()
    {
        if (!CanLoadMore || IsLoading) return;

        var generation = _loadGeneration;
        var token = _loadCts.Token;

        IsLoading = true;
        try
        {
            var nextPage = _page + 1;
            var results = await _storage.SearchAsync(BuildQuery(nextPage));
            token.ThrowIfCancellationRequested();
            if (generation != _loadGeneration) return;

            _page = nextPage;
            foreach (var entry in results)
                Rows.Add(new ClipRowViewModel(entry));

            CanLoadMore = Rows.Count < TotalCount;
        }
        catch (OperationCanceledException)
        {
            return;
        }
        finally
        {
            if (generation == _loadGeneration)
                IsLoading = false;
        }
    }

    [RelayCommand]
    private void Copy()
    {
        var entry = Rows.FirstOrDefault(r => r.IsSelected)?.Entry ?? SelectedRow?.Entry;
        if (entry is null) return;
        ClipboardWriteHelper.Copy(entry);
    }

    [RelayCommand]
    private async Task PinSelected() => await PinSelectedAsync(true);

    [RelayCommand]
    private async Task UnpinSelected() => await PinSelectedAsync(false);

    private async Task PinSelectedAsync(bool pinned)
    {
        var selected = Rows.Where(r => r.IsSelected).ToList();
        if (selected.Count == 0) return;

        var ids = selected.Select(r => r.Entry.Id).ToList();
        await _storage.PinManyAsync(ids, pinned);
        foreach (var row in selected)
            row.IsPinned = pinned;
    }

    [RelayCommand]
    private async Task DeleteSelected()
    {
        var selected = Rows.Where(r => r.IsSelected).ToList();
        if (selected.Count == 0) return;

        var message = selected.Count == 1
            ? "Delete this clip? This cannot be undone."
            : $"Delete {selected.Count} clips? This cannot be undone.";

        if (Confirm?.Invoke("ClipboardVault", message) != true)
            return;

        var ids = selected.Select(r => r.Entry.Id).ToList();
        await _storage.DeleteManyAsync(ids);

        foreach (var row in selected)
            Rows.Remove(row);

        TotalCount -= selected.Count;
        CanLoadMore = Rows.Count < TotalCount;
    }

    public async Task ExportAsync(string zipPath)
    {
        List<ClipEntry> entries;
        var selectedIds = Rows.Where(r => r.IsSelected).Select(r => r.Entry.Id).ToList();

        if (selectedIds.Count > 0)
        {
            entries = await _storage.GetByIdsAsync(selectedIds);
        }
        else
        {
            entries = new List<ClipEntry>();
            var page = 1;
            while (true)
            {
                var batch = await _storage.SearchAsync(BuildQuery(page));
                if (batch.Count == 0) break;
                entries.AddRange(batch);
                if (batch.Count < PageSize) break;
                page++;
            }
        }

        await _export.ExportZipAsync(entries, zipPath);
    }

    public async Task RefreshTagsAsync()
    {
        var tags = await _storage.GetAllTagsAsync();
        AvailableTags = new ObservableCollection<string>(
            new[] { AllTagsLabel }.Concat(
                tags.Select(t => t.Name).OrderBy(n => n, StringComparer.OrdinalIgnoreCase)));
    }

    [RelayCommand]
    private void ToggleSelectAll()
    {
        if (Rows.Count == 0) return;
        var selectAll = !Rows.All(r => r.IsSelected);
        foreach (var row in Rows)
            row.IsSelected = selectAll;
    }

    [RelayCommand]
    private void SetTypeFilter(ClipType? type)
    {
        ActiveTypeFilter = type;
    }
}
