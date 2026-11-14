using System.Collections.ObjectModel;
using System.Windows;
using Clipber.Models;
using Clipber.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Clipber.ViewModels;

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

    private CancellationTokenSource _searchCts = new();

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
        var token = _searchCts.Token;

        _ = Task.Delay(200, token).ContinueWith(async t =>
        {
            if (t.IsCanceled) return;
            await Application.Current.Dispatcher.InvokeAsync(() => _ = LoadEntriesAsync());
        }, TaskScheduler.Default);
    }

    public async Task LoadEntriesAsync()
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

                Entries = new ObservableCollection<ClipEntry>(results);
                SelectedEntry = Entries.FirstOrDefault();
            }
            finally
            {
                IsLoading = false;
            }
        }
    }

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
        await _storage.PinAsync(entry.Id, !entry.IsPinned);
        entry.IsPinned = !entry.IsPinned;
        OnPropertyChanged(nameof(Entries));
    }

    [RelayCommand]
    private async Task DeleteAsync(ClipEntry? entry)
    {
        entry ??= SelectedEntry;
        if (entry is null) return;
        await _storage.DeleteAsync(entry.Id);
        Entries.Remove(entry);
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
    private void SetTypeFilter(ClipType? type)
    {
        ActiveTypeFilter = type;
    }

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
