using System.Collections.ObjectModel;
using System.ComponentModel;
using Clipber.Models;
using Clipber.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Serilog;

namespace Clipber.ViewModels;

public enum VaultEmptyState { None, NothingYet, NoMatches }

public enum FilterKind { Mode, CaseSensitive, Pinned, Source, SourceText, Tag, From, To }

public record FilterChip(string Label, FilterKind Kind, string? Value = null);

public partial class VaultViewModel : ObservableObject
{
    public const string AllTagsLabel = "All tags";

    private readonly IStorageService _storage;
    private readonly IClipSearchService _search;
    private readonly ExportService _export;
    private CancellationTokenSource _searchCts = new();
    private CancellationTokenSource _loadCts = new();
    private int _loadGeneration;
    private const int PageSize = 50;

    public ObservableCollection<ClipRowViewModel> Rows { get; } = new();
    public ObservableCollection<SourceChipItem> SourceChips { get; } = new();
    public ObservableCollection<SourceChipItem> FilteredSourceChips { get; } = new();
    public ObservableCollection<SourceChipItem> SelectedSourceChips { get; } = new();
    public Array SearchModes { get; } = Enum.GetValues(typeof(SearchMode));

    [ObservableProperty] private string _searchText = "";
    [ObservableProperty] private SearchMode _searchMode = SearchMode.Contains;
    [ObservableProperty] private bool _caseSensitive;
    [ObservableProperty] private string _sourceFilterText = "";
    [ObservableProperty] private string _sourceSearchText = "";
    [ObservableProperty] private bool _isSourceDropdownOpen;
    [ObservableProperty] private string _sourceDropdownLabel = "All sources";
    [ObservableProperty] private bool _hasSelectedSources;
    [ObservableProperty] private ClipType? _activeTypeFilter;
    [ObservableProperty] private bool _pinnedOnly;
    [ObservableProperty] private string? _selectedTag;
    [ObservableProperty] private DateTime? _fromDate;
    [ObservableProperty] private DateTime? _toDate;
    [ObservableProperty] private int _totalCount;
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private int _currentPage = 1;
    [ObservableProperty] private int _totalPages;
    [ObservableProperty] private bool _canGoPrevious;
    [ObservableProperty] private bool _canGoNext;
    [ObservableProperty] private bool _showPager;
    [ObservableProperty] private string _statusText = "Showing 0 of 0";
    [ObservableProperty] private ObservableCollection<PageItem> _pageItems = new();
    [ObservableProperty] private ClipRowViewModel? _selectedRow;
    [ObservableProperty] private ObservableCollection<string> _availableTags = new();
    [ObservableProperty] private bool _showSettings;
    [ObservableProperty] private bool _allSourcesSelected = true;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasChecked))] private int _selectedCount;
    [ObservableProperty] private int _activeFilterCount;
    [ObservableProperty] private bool _isFilterPanelOpen;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowList), nameof(ShowPreview))] private bool _isNarrow;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowList), nameof(ShowPreview))] private bool _isPreviewOpen;
    [ObservableProperty] private VaultEmptyState _emptyState;

    public ObservableCollection<FilterChip> ActiveFilterChips { get; } = new();
    public bool HasChecked => SelectedCount > 0;
    public bool ShowList => !IsNarrow || !IsPreviewOpen;
    public bool ShowPreview => !IsNarrow || IsPreviewOpen;
    public bool CanHandleListKeys => !ShowSettings;

    public Func<string, string, Task<bool>>? Confirm { get; set; }
    public Action? RequestCopyAndPaste { get; set; }

    partial void OnIsNarrowChanged(bool value)
    {
        if (!value) IsPreviewOpen = false;
    }

    [RelayCommand]
    private void OpenPreview() => IsPreviewOpen = true;

    [RelayCommand]
    private void ClosePreview() => IsPreviewOpen = false;

    [RelayCommand]
    private void OpenSettings() => ShowSettings = true;

    [RelayCommand]
    private void BackToVault() => ShowSettings = false;

    public VaultViewModel(IStorageService storage, IClipSearchService search, ExportService export)
    {
        _storage = storage;
        _search = search;
        _export = export;
        Rows.CollectionChanged += (_, _) => UpdateSelectedCount();
    }

    private void UpdateSelectedCount() => SelectedCount = Rows.Count(r => r.IsSelected);

    private void OnRowPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ClipRowViewModel.IsSelected))
            UpdateSelectedCount();
    }

    private SearchQuery BuildQuery(int page)
    {
        var selectedSources = SourceChips.Where(c => c.IsSelected).Select(c => c.Name).ToList();
        return new SearchQuery
        {
            Text = string.IsNullOrWhiteSpace(SearchText) ? null : SearchText.Trim(),
            Mode = SearchMode,
            CaseSensitive = CaseSensitive,
            FilterType = ActiveTypeFilter,
            PinnedOnly = PinnedOnly,
            TagName = string.IsNullOrWhiteSpace(SelectedTag) || SelectedTag == AllTagsLabel ? null : SelectedTag,
            From = FromDate?.ToUniversalTime(),
            To = ToDate.HasValue
                ? DateTime.SpecifyKind(
                    ToDate.Value.Date.AddDays(1).AddMilliseconds(-1),
                    DateTimeKind.Local).ToUniversalTime()
                : null,
            SourceApps = selectedSources.Count > 0 ? selectedSources : null,
            SourceText = string.IsNullOrWhiteSpace(SourceFilterText) ? null : SourceFilterText.Trim(),
            Page = page,
            PageSize = PageSize
        };
    }

    partial void OnSearchTextChanged(string value) => ScheduleSearch();
    partial void OnSearchModeChanged(SearchMode value) => ScheduleSearch();
    partial void OnCaseSensitiveChanged(bool value) => ScheduleSearch();
    partial void OnSourceFilterTextChanged(string value) => ScheduleSearch();
    partial void OnSourceSearchTextChanged(string value) => RebuildFilteredSources();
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

    partial void OnSelectedRowChanged(ClipRowViewModel? value)
    {
        if (value?.Entry is { Type: ClipType.Image, ImageData: null } entry)
            _ = LoadImageAsync(entry);
    }

    private async Task LoadImageAsync(ClipEntry entry)
    {
        try
        {
            // Off the UI thread; the entry raises PropertyChanged so the preview updates.
            var bytes = await Task.Run(() => _storage.GetImageDataAsync(entry.Id));
            if (bytes != null)
                entry.ImageData = bytes;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Image preview load failed");
        }
    }

    private void CancelLoadOperations()
    {
        _loadCts.Cancel();
        _loadCts = new CancellationTokenSource();
        _loadGeneration++;
    }

    private void ScheduleSearch()
    {
        RebuildFilterChips();
        _searchCts.Cancel();
        _searchCts = new CancellationTokenSource();
        CancelLoadOperations();
        _ = DebounceAsync(_searchCts.Token);
    }

    private async Task DebounceAsync(CancellationToken token)
    {
        try { await Task.Delay(200, token); }
        catch (OperationCanceledException) { return; }
        await ReloadAsync();
    }

    private void RebuildFilterChips()
    {
        ActiveFilterChips.Clear();
        if (SearchMode != SearchMode.Contains)
            ActiveFilterChips.Add(new($"Mode: {SearchMode}", FilterKind.Mode));
        if (CaseSensitive)
            ActiveFilterChips.Add(new("Case sensitive", FilterKind.CaseSensitive));
        if (PinnedOnly)
            ActiveFilterChips.Add(new("Pinned only", FilterKind.Pinned));
        foreach (var source in SourceChips.Where(c => c.IsSelected))
            ActiveFilterChips.Add(new($"Source: {source.Name}", FilterKind.Source, source.Name));
        if (!string.IsNullOrWhiteSpace(SourceFilterText))
            ActiveFilterChips.Add(new($"Source contains: {SourceFilterText.Trim()}", FilterKind.SourceText));
        if (!string.IsNullOrWhiteSpace(SelectedTag) && SelectedTag != AllTagsLabel)
            ActiveFilterChips.Add(new($"Tag: {SelectedTag}", FilterKind.Tag));
        if (FromDate is { } from)
            ActiveFilterChips.Add(new($"From: {from:d}", FilterKind.From));
        if (ToDate is { } to)
            ActiveFilterChips.Add(new($"To: {to:d}", FilterKind.To));

        ActiveFilterCount = ActiveFilterChips.Select(c => c.Kind).Distinct().Count();
    }

    [RelayCommand]
    private void RemoveFilter(FilterChip? chip)
    {
        switch (chip?.Kind)
        {
            case FilterKind.Mode: SearchMode = SearchMode.Contains; break;
            case FilterKind.CaseSensitive: CaseSensitive = false; break;
            case FilterKind.Pinned: PinnedOnly = false; break;
            case FilterKind.Source: ToggleSourceFilter(chip.Value); break;
            case FilterKind.SourceText: SourceFilterText = ""; break;
            case FilterKind.Tag: SelectedTag = null; break;
            case FilterKind.From: FromDate = null; break;
            case FilterKind.To: ToDate = null; break;
        }
    }

    [RelayCommand]
    private void ClearAllFilters()
    {
        SearchMode = SearchMode.Contains;
        CaseSensitive = false;
        PinnedOnly = false;
        SourceFilterText = "";
        SelectedTag = null;
        FromDate = null;
        ToDate = null;
        ClearSourceFilters();
    }

    public async Task ReloadAsync()
    {
        CancelLoadOperations();
        var generation = _loadGeneration;
        var token = _loadCts.Token;

        IsLoading = true;
        try
        {
            var query = BuildQuery(1);
            if (!_search.IsValidQuery(query, out var error))
            {
                if (generation != _loadGeneration) return;
                TotalCount = 0;
                CurrentPage = 1;
                Rows.Clear();
                StatusText = error ?? "Invalid search";
                UpdatePagerState(keepStatus: true);
                SelectedRow = null;
                return;
            }

            using (Perf.Measure("search.total"))
            {
                var (results, count) = await _search.SearchPageAsync(query);
                token.ThrowIfCancellationRequested();
                if (generation != _loadGeneration) return;

                TotalCount = count;
                CurrentPage = 1;
                Rows.Clear();
                foreach (var entry in results)
                    Rows.Add(CreateRow(entry, query));

                UpdatePagerState();
                SelectedRow = Rows.FirstOrDefault();
            }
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

    private async Task LoadPageAsync(int page)
    {
        if (page < 1 || IsLoading) return;

        var generation = _loadGeneration;
        var token = _loadCts.Token;

        IsLoading = true;
        try
        {
            var query = BuildQuery(page);
            if (!_search.IsValidQuery(query, out var error))
            {
                if (generation != _loadGeneration) return;
                Rows.Clear();
                StatusText = error ?? "Invalid search";
                UpdatePagerState(keepStatus: true);
                return;
            }

            using (Perf.Measure("search.total"))
            {
                var results = await _search.SearchAsync(query);
                token.ThrowIfCancellationRequested();
                if (generation != _loadGeneration) return;

                CurrentPage = page;
                Rows.Clear();
                foreach (var entry in results)
                    Rows.Add(CreateRow(entry, query));

                UpdatePagerState();
                SelectedRow = Rows.FirstOrDefault();
            }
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

    private ClipRowViewModel CreateRow(ClipEntry entry, SearchQuery query)
    {
        var row = new ClipRowViewModel(entry);
        row.PropertyChanged += OnRowPropertyChanged;
        row.ApplyHighlights(entry.TextContent, _search.FindMatches(entry.TextContent, query));
        return row;
    }

    [RelayCommand]
    private async Task GoToPage(object? parameter)
    {
        var page = parameter switch
        {
            int i => i,
            long l => (int)l,
            string s when int.TryParse(s, out var parsed) => parsed,
            _ => 0
        };
        if (page < 1 || page > TotalPages || page == CurrentPage || IsLoading) return;
        await LoadPageAsync(page);
    }

    [RelayCommand(CanExecute = nameof(CanGoPrevious))]
    private async Task PreviousPage() => await GoToPage(CurrentPage - 1);

    [RelayCommand(CanExecute = nameof(CanGoNext))]
    private async Task NextPage() => await GoToPage(CurrentPage + 1);

    partial void OnCanGoPreviousChanged(bool value) => PreviousPageCommand.NotifyCanExecuteChanged();
    partial void OnCanGoNextChanged(bool value) => NextPageCommand.NotifyCanExecuteChanged();

    private void UpdatePagerState(bool keepStatus = false)
    {
        TotalPages = TotalCount <= 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
        if (TotalPages > 0 && CurrentPage > TotalPages)
            CurrentPage = TotalPages;
        if (CurrentPage < 1)
            CurrentPage = 1;

        CanGoPrevious = CurrentPage > 1;
        CanGoNext = CurrentPage < TotalPages;
        ShowPager = TotalPages > 1;

        EmptyState = Rows.Count > 0 ? VaultEmptyState.None
            : keepStatus || ActiveFilterCount > 0 || ActiveTypeFilter is not null || !string.IsNullOrWhiteSpace(SearchText)
                ? VaultEmptyState.NoMatches
                : VaultEmptyState.NothingYet;
        if (Rows.Count == 0)
            IsPreviewOpen = false;

        if (!keepStatus)
        {
            if (TotalCount == 0)
                StatusText = "Showing 0 of 0";
            else if (Rows.Count == 0)
                StatusText = $"Showing 0 of {TotalCount}";
            else
            {
                var from = (CurrentPage - 1) * PageSize + 1;
                var to = from + Rows.Count - 1;
                StatusText = $"Showing {from}–{to} of {TotalCount}";
            }
        }

        PageItems = new ObservableCollection<PageItem>(BuildPageItems(CurrentPage, TotalPages));
    }

    internal static IReadOnlyList<PageItem> BuildPageItems(int current, int total)
    {
        if (total <= 0)
            return Array.Empty<PageItem>();

        if (total <= 7)
        {
            return Enumerable.Range(1, total)
                .Select(i => new PageItem { PageNumber = i, IsCurrent = i == current })
                .ToList();
        }

        var items = new List<PageItem>
        {
            new() { PageNumber = 1, IsCurrent = current == 1 }
        };

        int start;
        int end;
        if (current <= 3)
        {
            start = 2;
            end = 4;
        }
        else if (current >= total - 2)
        {
            start = total - 3;
            end = total - 1;
        }
        else
        {
            start = current - 1;
            end = current + 1;
        }

        if (start > 2)
            items.Add(new PageItem());

        for (var i = start; i <= end; i++)
            items.Add(new PageItem { PageNumber = i, IsCurrent = i == current });

        if (end < total - 1)
            items.Add(new PageItem());

        items.Add(new PageItem { PageNumber = total, IsCurrent = current == total });
        return items;
    }

    private ClipEntry? GetCopyTarget()
        => Rows.FirstOrDefault(r => r.IsSelected)?.Entry ?? SelectedRow?.Entry;

    [RelayCommand]
    private Task CopyAsync() => CopyEntryAsync(GetCopyTarget());

    [RelayCommand]
    private Task CopyRowAsync(ClipRowViewModel? row) => CopyEntryAsync(row?.Entry);

    [RelayCommand]
    private Task CopyAndPasteAsync() => CopyEntryAndPasteAsync(GetCopyTarget());

    [RelayCommand]
    private Task CopyAndPasteRowAsync(ClipRowViewModel? row) => CopyEntryAndPasteAsync(row?.Entry);

    private async Task<bool> CopyEntryAsync(ClipEntry? entry)
    {
        if (entry is null) return false;

        if (entry.Type == ClipType.Image && entry.ImageData == null)
            entry.ImageData = await _storage.GetImageDataAsync(entry.Id);

        ClipboardWriteHelper.Copy(entry);
        return true;
    }

    private async Task CopyEntryAndPasteAsync(ClipEntry? entry)
    {
        if (await CopyEntryAsync(entry))
            RequestCopyAndPaste?.Invoke();
    }

    [RelayCommand]
    private async Task TogglePinRowAsync(ClipRowViewModel? row)
    {
        if (row is null) return;
        var pinned = !row.IsPinned;
        await _storage.PinAsync(row.Entry.Id, pinned);
        row.IsPinned = pinned;
    }

    [RelayCommand]
    private async Task DeleteRowAsync(ClipRowViewModel? row)
    {
        if (row is not null)
            await DeleteRowsAsync(new[] { row });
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
    private Task DeleteSelected() => DeleteRowsAsync(Rows.Where(r => r.IsSelected).ToList());

    private async Task DeleteRowsAsync(IReadOnlyList<ClipRowViewModel> targets)
    {
        if (targets.Count == 0) return;

        var message = targets.Count == 1
            ? "Delete this clip? This cannot be undone."
            : $"Delete {targets.Count} clips? This cannot be undone.";

        // Capture ids first: the list can reload while the dialog is open.
        var ids = targets.Select(r => r.Entry.Id).ToHashSet();
        if (Confirm is null || !await Confirm("Clipber", message))
            return;

        await _storage.DeleteManyAsync(ids);

        var previousIndex = SelectedRow is null ? -1 : Rows.IndexOf(SelectedRow);
        var selectedRemoved = SelectedRow is not null && ids.Contains(SelectedRow.Entry.Id);
        foreach (var row in Rows.Where(r => ids.Contains(r.Entry.Id)).ToList())
            Rows.Remove(row);
        if (selectedRemoved)
            SelectedRow = Rows.Count == 0 ? null : Rows[Math.Clamp(previousIndex, 0, Rows.Count - 1)];

        TotalCount = Math.Max(0, TotalCount - ids.Count);
        UpdatePagerState();

        if (Rows.Count == 0 && TotalCount > 0)
            await LoadPageAsync(CurrentPage);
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
                var batch = await _search.SearchAsync(BuildQuery(page));
                if (batch.Count == 0) break;
                entries.AddRange(batch);
                if (batch.Count < PageSize) break;
                page++;
            }
        }

        foreach (var e in entries)
        {
            if (e.Type == ClipType.Image && e.ImageData == null)
                e.ImageData = await _storage.GetImageDataAsync(e.Id);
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

    public async Task RefreshSourcesAsync()
    {
        var selected = SourceChips.Where(c => c.IsSelected).Select(c => c.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var sources = await _storage.GetDistinctSourceAppsAsync();

        SourceChips.Clear();
        foreach (var source in sources)
            SourceChips.Add(new SourceChipItem(source, selected.Contains(source)));

        RebuildFilteredSources();
        SyncSourceSelectionState();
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

    [RelayCommand]
    private void ToggleSourceDropdown()
    {
        IsSourceDropdownOpen = !IsSourceDropdownOpen;
        if (IsSourceDropdownOpen)
            SourceSearchText = "";
    }

    [RelayCommand]
    private void CloseSourceDropdown() => IsSourceDropdownOpen = false;

    [RelayCommand]
    private void ClearSourceFilters()
    {
        foreach (var chip in SourceChips)
            chip.IsSelected = false;
        SyncSourceSelectionState();
        ScheduleSearch();
    }

    [RelayCommand]
    private void ToggleSourceFilter(string? source)
    {
        if (string.IsNullOrWhiteSpace(source))
        {
            ClearSourceFilters();
            return;
        }

        var chip = SourceChips.FirstOrDefault(c => c.Name == source);
        if (chip is null) return;

        chip.IsSelected = !chip.IsSelected;
        SyncSourceSelectionState();
        ScheduleSearch();
    }

    private void RebuildFilteredSources()
    {
        FilteredSourceChips.Clear();
        IEnumerable<SourceChipItem> query = SourceChips;
        if (!string.IsNullOrWhiteSpace(SourceSearchText))
        {
            var term = SourceSearchText.Trim();
            query = query.Where(c => c.Name.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        foreach (var chip in query)
            FilteredSourceChips.Add(chip);
    }

    private void SyncSourceSelectionState()
    {
        SelectedSourceChips.Clear();
        foreach (var chip in SourceChips.Where(c => c.IsSelected))
            SelectedSourceChips.Add(chip);

        RebuildFilterChips();
        HasSelectedSources = SelectedSourceChips.Count > 0;
        AllSourcesSelected = !HasSelectedSources;
        SourceDropdownLabel = SelectedSourceChips.Count switch
        {
            0 => "All sources",
            1 => SelectedSourceChips[0].Name,
            _ => $"{SelectedSourceChips.Count} sources"
        };
    }
}
