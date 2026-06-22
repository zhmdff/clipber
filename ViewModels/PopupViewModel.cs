using Clipber.Models;
using Clipber.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Collections.ObjectModel;
using System.Windows;

namespace Clipber.ViewModels;

public partial class PopupViewModel : ObservableObject
{
    private readonly IStorageService _storage;

    // ── State ────────────────────────────────────────────────────────────────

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

    // ── Debounce ─────────────────────────────────────────────────────────────
    private CancellationTokenSource _searchCts = new();

    // ── Constructor ───────────────────────────────────────────────────────────
    public PopupViewModel(IStorageService storage)
    {
        _storage = storage;
    }

    // ── Property change hooks ─────────────────────────────────────────────────
    partial void OnSearchTextChanged(string value) => ScheduleSearch();
    partial void OnActiveTypeFilterChanged(ClipType? value) => ScheduleSearch();
    partial void OnRegexModeChanged(bool value) => ScheduleSearch();

    // ── Search ────────────────────────────────────────────────────────────────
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
        IsLoading = true;
        try
        {
            var results = await _storage.SearchAsync(new SearchQuery
            {
                Text = string.IsNullOrWhiteSpace(SearchText) ? null : SearchText,
                UseRegex = RegexMode,
                FilterType = ActiveTypeFilter,
                PageSize = 100
            });

            Entries = new ObservableCollection<ClipEntry>(results);
            SelectedEntry = Entries.FirstOrDefault();
        }
        finally
        {
            IsLoading = false;
        }
    }

    // ── Commands ──────────────────────────────────────────────────────────────

    [RelayCommand]
    private void Copy(ClipEntry? entry)
    {
        entry ??= SelectedEntry;
        if (entry is null) return;

        if (entry.Type == ClipType.Image && entry.ImageData is not null)
        {
            using var ms = new System.IO.MemoryStream(entry.ImageData);
            var img = System.Windows.Media.Imaging.BitmapFrame.Create(
                ms, System.Windows.Media.Imaging.BitmapCreateOptions.None,
                System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
            Clipboard.SetImage(img);
        }
        else if (entry.TextContent is not null)
        {
            Clipboard.SetText(entry.TextContent);
        }
    }

    [RelayCommand]
    private async Task Pin(ClipEntry? entry)
    {
        entry ??= SelectedEntry;
        if (entry is null) return;
        await _storage.PinAsync(entry.Id, !entry.IsPinned);
        entry.IsPinned = !entry.IsPinned;
        OnPropertyChanged(nameof(Entries));
    }

    [RelayCommand]
    private async Task Delete(ClipEntry? entry)
    {
        entry ??= SelectedEntry;
        if (entry is null) return;
        await _storage.DeleteAsync(entry.Id);
        Entries.Remove(entry);
    }

    [RelayCommand]
    private async Task AddTag(ClipEntry? entry)
    {
        entry ??= SelectedEntry;
        if (entry is null) return;
        // Tag dialog shown in code-behind; ViewModel exposes the async method
        // for the View to call after getting tag name from user
    }

    public async Task AddTagToEntryAsync(ClipEntry entry, string tagName)
    {
        if (string.IsNullOrWhiteSpace(tagName)) return;
        await _storage.AddTagAsync(entry.Id, tagName);
        await LoadEntriesAsync();
    }

    [RelayCommand]
    private void OpenSettings()
    {
        var win = new Views.SettingsWindow();
        win.Show();
    }

    [RelayCommand]
    private void SetTypeFilter(ClipType? type)
    {
        ActiveTypeFilter = type;
    }

    // ── Keyboard navigation ───────────────────────────────────────────────────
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
