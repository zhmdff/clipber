# Vault Management Window Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Add a native WPF Vault window for full clipboard history management (search, filters, bulk pin/delete, date range, JSON+ZIP export) beside the existing 100-item popup.

**Architecture:** Extend `IStorageService` with count/bulk/tag/id APIs; add `ExportService` for ZIP export; extend `HotkeyService` for a second chord; add `VaultViewModel` + `VaultWindow`; wire tray, popup button, and `Win+Shift+H`. Popup stays a fast picker with `PageSize = 100`.

**Tech Stack:** .NET 8 WPF, CommunityToolkit.Mvvm, EF Core SQLite, xUnit, System.IO.Compression

**Spec:** `docs/superpowers/specs/2026-08-06-vault-management-window-design.md`

## Global Constraints

- Native WPF only — no WebView2
- Reuse `SearchQuery` / `IStorageService`; do not add a second data path
- Popup `PageSize` remains 100; Vault uses 50 + Load more
- Export format: ZIP with `clips.json` + `images/{id}.png`
- Default vault hotkey: Win+Shift+H (`modifiers = 0x000C`, `vk = 0x48`)
- Match existing `DynamicResource` theme brushes
- One Vault window instance (activate if already open)
- Project root is `c:\Projects\Windows\Clipber` (csproj at root; no `.sln` yet)

---

## File map

| File | Responsibility |
|------|----------------|
| `Clipber.sln` | Solution wrapping app + tests |
| `Clipber.Tests/Clipber.Tests.csproj` | xUnit test project |
| `Services/IStorageService.cs` | New API signatures |
| `Services/StorageService.cs` | Count, bulk, tags, ids; fix regex paging |
| `Services/ExportService.cs` | ZIP + JSON export |
| `Services/HotkeyService.cs` | Dual hotkey events |
| `Services/ClipboardWriteHelper.cs` | Shared copy-to-clipboard |
| `ViewModels/ClipRowViewModel.cs` | Row + `IsSelected` |
| `ViewModels/VaultViewModel.cs` | Filters, paging, bulk, export |
| `Views/VaultWindow.xaml` (+ `.cs`) | Management UI |
| `App.xaml.cs` | DI, tray, vault hotkey, ShowVault |
| `ViewModels/PopupViewModel.cs` | OpenVault command |
| `Views/PopupOverlay.xaml` | Open Vault button |

---

### Task 1: Solution + test project + CountAsync

**Files:**
- Create: `Clipber.sln`
- Create: `Clipber.Tests/Clipber.Tests.csproj`
- Create: `Clipber.Tests/StorageServiceTests.cs`
- Modify: `Services/IStorageService.cs`
- Modify: `Services/StorageService.cs`

**Interfaces:**
- Consumes: existing `SearchQuery`, `AppDbContext`, `ClipEntry`
- Produces: `Task<int> CountAsync(SearchQuery query)` on `IStorageService`

- [ ] **Step 1: Create solution and test project**

```powershell
cd c:\Projects\Windows\Clipber
dotnet new sln -n Clipber
dotnet sln add Clipber.csproj
dotnet new xunit -n Clipber.Tests -o Clipber.Tests --framework net8.0
dotnet sln add Clipber.Tests/Clipber.Tests.csproj
dotnet add Clipber.Tests/Clipber.Tests.csproj reference Clipber.csproj
dotnet add Clipber.Tests/Clipber.Tests.csproj package Microsoft.EntityFrameworkCore.Sqlite --version 8.*
```

In `Clipber.Tests.csproj`, ensure:

```xml
<PropertyGroup>
  <TargetFramework>net8.0-windows</TargetFramework>
  <UseWPF>true</UseWPF>
  <Nullable>enable</Nullable>
  <ImplicitUsings>enable</ImplicitUsings>
</PropertyGroup>
```

(`net8.0-windows` + `UseWPF` needed because the app project is WPF.)

- [ ] **Step 2: Write failing CountAsync tests**

Create `Clipber.Tests/StorageServiceTests.cs`:

```csharp
using Clipber.Data;
using Clipber.Models;
using Clipber.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Clipber.Tests;

public class StorageServiceTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly AppDbContext _db;
    private readonly StorageService _storage;

    public StorageServiceTests()
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_conn)
            .Options;
        _db = new AppDbContext(options);
        _db.Database.EnsureCreated();
        _storage = new StorageService(_db);
    }

    public void Dispose()
    {
        _db.Dispose();
        _conn.Dispose();
    }

    private async Task SeedAsync()
    {
        _db.ClipEntries.AddRange(
            new ClipEntry { TextContent = "hello world", Type = ClipType.Text, CopiedAt = DateTime.UtcNow.AddDays(-2), IsPinned = false },
            new ClipEntry { TextContent = "pinned note", Type = ClipType.Text, CopiedAt = DateTime.UtcNow.AddDays(-1), IsPinned = true },
            new ClipEntry { TextContent = "https://example.com", Type = ClipType.Url, CopiedAt = DateTime.UtcNow, IsPinned = false }
        );
        await _db.SaveChangesAsync();
    }

    [Fact]
    public async Task CountAsync_filters_by_type()
    {
        await SeedAsync();
        var n = await _storage.CountAsync(new SearchQuery { FilterType = ClipType.Url });
        Assert.Equal(1, n);
    }

    [Fact]
    public async Task CountAsync_filters_by_pinned()
    {
        await SeedAsync();
        var n = await _storage.CountAsync(new SearchQuery { PinnedOnly = true });
        Assert.Equal(1, n);
    }

    [Fact]
    public async Task CountAsync_filters_by_text()
    {
        await SeedAsync();
        var n = await _storage.CountAsync(new SearchQuery { Text = "hello" });
        Assert.Equal(1, n);
    }
}
```

**Note:** If `AppDbContext` has no `DbContextOptions` constructor, add one:

```csharp
public AppDbContext() { }
public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }
```

Keep the existing parameterless path used by DI (`OnConfiguring` for the real SQLite file). Read `Data/AppDbContext.cs` and adapt the test factory to match whatever constructor pattern already exists — prefer adding an options constructor over rewriting production wiring.

- [ ] **Step 3: Run tests — expect fail**

```powershell
dotnet test Clipber.Tests/Clipber.Tests.csproj --filter CountAsync
```

Expected: compile error or fail — `CountAsync` missing.

- [ ] **Step 4: Implement CountAsync**

Add to `IStorageService`:

```csharp
Task<int> CountAsync(SearchQuery query);
```

In `StorageService`, extract a private `IQueryable<ClipEntry> BuildFilteredQuery(SearchQuery q)` that applies type/pin/from/to/tag/plain-text LIKE (same as current `SearchAsync`). Then:

```csharp
public async Task<int> CountAsync(SearchQuery q)
{
    var query = BuildFilteredQuery(q);

    if (!string.IsNullOrEmpty(q.Text) && q.UseRegex)
    {
        var results = await query.ToListAsync();
        try
        {
            var rx = new Regex(q.Text, RegexOptions.IgnoreCase);
            return results.Count(e => e.TextContent != null && rx.IsMatch(e.TextContent));
        }
        catch (RegexParseException)
        {
            return results.Count;
        }
    }

    return await query.CountAsync();
}
```

Refactor `SearchAsync` to use `BuildFilteredQuery`, then `Skip`/`Take`. For `UseRegex`, load filtered list, apply regex, then page in memory (fixes incorrect post-page regex filtering).

- [ ] **Step 5: Run tests — expect pass**

```powershell
dotnet test Clipber.Tests/Clipber.Tests.csproj --filter CountAsync
```

Expected: all CountAsync tests PASS.

- [ ] **Step 6: Commit**

```powershell
git add Clipber.sln Clipber.Tests Services/IStorageService.cs Services/StorageService.cs Data/AppDbContext.cs
git commit -m "feat: add CountAsync and test project for vault queries"
```

---

### Task 2: Bulk pin/delete, GetAllTagsAsync, GetByIdsAsync

**Files:**
- Modify: `Services/IStorageService.cs`
- Modify: `Services/StorageService.cs`
- Modify: `Clipber.Tests/StorageServiceTests.cs`

**Interfaces:**
- Consumes: `BuildFilteredQuery` from Task 1
- Produces:
  - `Task DeleteManyAsync(IEnumerable<int> ids)`
  - `Task PinManyAsync(IEnumerable<int> ids, bool pinned)`
  - `Task<List<Tag>> GetAllTagsAsync()`
  - `Task<List<ClipEntry>> GetByIdsAsync(IEnumerable<int> ids)`

- [ ] **Step 1: Write failing tests**

Append to `StorageServiceTests.cs`:

```csharp
[Fact]
public async Task DeleteManyAsync_removes_only_given_ids()
{
    await SeedAsync();
    var ids = await _db.ClipEntries.Select(e => e.Id).Take(2).ToListAsync();
    await _storage.DeleteManyAsync(ids);
    Assert.Equal(1, await _db.ClipEntries.CountAsync());
}

[Fact]
public async Task PinManyAsync_sets_pin_flag()
{
    await SeedAsync();
    var id = await _db.ClipEntries.Where(e => !e.IsPinned).Select(e => e.Id).FirstAsync();
    await _storage.PinManyAsync(new[] { id }, true);
    Assert.True((await _db.ClipEntries.FindAsync(id))!.IsPinned);
}

[Fact]
public async Task GetByIdsAsync_returns_requested_entries()
{
    await SeedAsync();
    var id = await _db.ClipEntries.Select(e => e.Id).FirstAsync();
    var list = await _storage.GetByIdsAsync(new[] { id });
    Assert.Single(list);
    Assert.Equal(id, list[0].Id);
}

[Fact]
public async Task GetAllTagsAsync_returns_tags()
{
    _db.Tags.Add(new Tag { Name = "work", Color = "#f00" });
    await _db.SaveChangesAsync();
    var tags = await _storage.GetAllTagsAsync();
    Assert.Contains(tags, t => t.Name == "work");
}
```

- [ ] **Step 2: Run tests — expect fail**

```powershell
dotnet test Clipber.Tests/Clipber.Tests.csproj --filter "DeleteMany|PinMany|GetByIds|GetAllTags"
```

Expected: FAIL — methods missing.

- [ ] **Step 3: Implement methods**

```csharp
public async Task DeleteManyAsync(IEnumerable<int> ids)
{
    var idList = ids.Distinct().ToList();
    if (idList.Count == 0) return;
    var entries = await _db.ClipEntries.Where(e => idList.Contains(e.Id)).ToListAsync();
    _db.ClipEntries.RemoveRange(entries);
    await _db.SaveChangesAsync();
}

public async Task PinManyAsync(IEnumerable<int> ids, bool pinned)
{
    var idList = ids.Distinct().ToList();
    if (idList.Count == 0) return;
    var entries = await _db.ClipEntries.Where(e => idList.Contains(e.Id)).ToListAsync();
    foreach (var e in entries) e.IsPinned = pinned;
    await _db.SaveChangesAsync();
}

public async Task<List<Tag>> GetAllTagsAsync()
    => await _db.Tags.OrderBy(t => t.Name).ToListAsync();

public async Task<List<ClipEntry>> GetByIdsAsync(IEnumerable<int> ids)
{
    var idList = ids.Distinct().ToList();
    if (idList.Count == 0) return new();
    return await _db.ClipEntries
        .Include(e => e.ClipEntryTags).ThenInclude(ct => ct.Tag)
        .Where(e => idList.Contains(e.Id))
        .ToListAsync();
}
```

Add matching signatures to `IStorageService`.

- [ ] **Step 4: Run tests — expect pass**

```powershell
dotnet test Clipber.Tests/Clipber.Tests.csproj
```

Expected: PASS.

- [ ] **Step 5: Commit**

```powershell
git add Services/IStorageService.cs Services/StorageService.cs Clipber.Tests/StorageServiceTests.cs
git commit -m "feat: add bulk pin/delete, tags list, and get-by-ids"
```

---

### Task 3: ExportService (JSON + ZIP)

**Files:**
- Create: `Services/ExportService.cs`
- Create: `Clipber.Tests/ExportServiceTests.cs`

**Interfaces:**
- Consumes: `ClipEntry` list with `ImageData` / tags loaded
- Produces: `Task ExportZipAsync(IReadOnlyList<ClipEntry> entries, string zipPath, CancellationToken ct = default)`

- [ ] **Step 1: Write failing export test**

```csharp
using System.IO.Compression;
using System.Text.Json;
using Clipber.Models;
using Clipber.Services;

namespace Clipber.Tests;

public class ExportServiceTests
{
    [Fact]
    public async Task ExportZipAsync_writes_json_and_image()
    {
        var png = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");
        var entries = new List<ClipEntry>
        {
            new() { Id = 1, Type = ClipType.Text, TextContent = "hi", CopiedAt = DateTime.UtcNow, IsPinned = false },
            new() { Id = 2, Type = ClipType.Image, ImageData = png, CopiedAt = DateTime.UtcNow, IsPinned = true }
        };
        var path = Path.Combine(Path.GetTempPath(), $"clipber-export-{Guid.NewGuid():N}.zip");
        try
        {
            var svc = new ExportService();
            await svc.ExportZipAsync(entries, path);
            Assert.True(File.Exists(path));
            using var zip = ZipFile.OpenRead(path);
            Assert.NotNull(zip.GetEntry("clips.json"));
            Assert.NotNull(zip.GetEntry("images/2.png"));
            using var jsonStream = zip.GetEntry("clips.json")!.Open();
            using var doc = await JsonDocument.ParseAsync(jsonStream);
            Assert.Equal(2, doc.RootElement.GetProperty("clips").GetArrayLength());
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public async Task ExportZipAsync_empty_throws()
    {
        var svc = new ExportService();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            svc.ExportZipAsync(Array.Empty<ClipEntry>(), Path.GetTempFileName()));
    }
}
```

- [ ] **Step 2: Run test — expect fail**

```powershell
dotnet test Clipber.Tests/Clipber.Tests.csproj --filter ExportZip
```

Expected: FAIL — `ExportService` missing.

- [ ] **Step 3: Implement ExportService**

```csharp
using System.IO.Compression;
using System.Text.Json;
using Clipber.Models;

namespace Clipber.Services;

public class ExportService
{
    public async Task ExportZipAsync(
        IReadOnlyList<ClipEntry> entries,
        string zipPath,
        CancellationToken ct = default)
    {
        if (entries.Count == 0)
            throw new InvalidOperationException("Nothing to export.");

        if (File.Exists(zipPath)) File.Delete(zipPath);

        var clips = new List<object>();
        using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);

        foreach (var e in entries)
        {
            ct.ThrowIfCancellationRequested();
            string? imageFile = null;
            if (e.Type == ClipType.Image && e.ImageData is { Length: > 0 })
            {
                imageFile = $"images/{e.Id}.png";
                var entry = zip.CreateEntry(imageFile, CompressionLevel.Optimal);
                await using var s = entry.Open();
                await s.WriteAsync(e.ImageData, ct);
            }

            clips.Add(new
            {
                id = e.Id,
                type = e.Type.ToString(),
                textContent = e.TextContent,
                filePaths = e.FilePaths,
                copiedAt = e.CopiedAt,
                isPinned = e.IsPinned,
                sourceApp = e.SourceApp,
                contentHash = e.ContentHash,
                tags = e.Tags.Select(t => t.Name).ToArray(),
                imageFile
            });
        }

        var payload = new { exportedAt = DateTime.UtcNow, version = 1, clips };
        var jsonEntry = zip.CreateEntry("clips.json", CompressionLevel.Optimal);
        await using (var js = jsonEntry.Open())
        await JsonSerializer.SerializeAsync(js, payload, new JsonSerializerOptions { WriteIndented = true }, ct);
    }
}
```

- [ ] **Step 4: Run tests — expect pass**

```powershell
dotnet test Clipber.Tests/Clipber.Tests.csproj --filter Export
```

Expected: PASS.

- [ ] **Step 5: Commit**

```powershell
git add Services/ExportService.cs Clipber.Tests/ExportServiceTests.cs
git commit -m "feat: add ZIP export with clips.json and images"
```

---

### Task 4: Dual hotkey support

**Files:**
- Modify: `Services/HotkeyService.cs`
- Modify: `App.xaml.cs` (minimal wire-up can wait until Task 7; this task only extends the service)
- Create: `Clipber.Tests/HotkeyServiceTests.cs` (optional lightweight — prefer manual; if hard to unit-test LL hooks, skip automated tests and verify in Task 8)

**Interfaces:**
- Consumes: existing modifier/key matching
- Produces: `event EventHandler? VaultHotkeyPressed` plus `Start(popupMods, popupVk, vaultMods, vaultVk)` or `SetVaultHotkey(uint modifiers, uint vk)`

- [ ] **Step 1: Extend HotkeyService**

Keep popup fields; add vault fields and event:

```csharp
private uint _vaultModifiers;
private uint _vaultKey;
public event EventHandler? VaultHotkeyPressed;

public void Start(
    uint modifiers = 0x0008 | 0x0004, uint vk = 0x56,
    uint vaultModifiers = 0x0008 | 0x0004, uint vaultVk = 0x48)
{
    _configuredModifiers = modifiers;
    _configuredKey = vk;
    _vaultModifiers = vaultModifiers;
    _vaultKey = vaultVk;
    // existing hook install...
}

public void ReRegisterVault(uint modifiers, uint vk)
{
    _vaultModifiers = modifiers;
    _vaultKey = vk;
}
```

In `HookCallback`, after reading `vkCode`:

1. If matches popup chord → raise `HotkeyPressed`, return 1 (swallow) as today
2. Else if matches vault chord → raise `VaultHotkeyPressed`, return 1
3. Else pass through

Extract a helper:

```csharp
private static bool ChordMatches(int vkCode, uint key, uint modifiers) { /* same checks as today */ }
```

- [ ] **Step 2: Build**

```powershell
dotnet build Clipber.csproj
```

Expected: 0 errors.

- [ ] **Step 3: Commit**

```powershell
git add Services/HotkeyService.cs
git commit -m "feat: support second hotkey chord for vault window"
```

---

### Task 5: ClipboardWriteHelper + ClipRowViewModel + VaultViewModel

**Files:**
- Create: `Services/ClipboardWriteHelper.cs`
- Create: `ViewModels/ClipRowViewModel.cs`
- Create: `ViewModels/VaultViewModel.cs`
- Modify: `ViewModels/PopupViewModel.cs` (use helper + OpenVault command)

**Interfaces:**
- Consumes: `IStorageService` (Task 1–2), `ExportService` (Task 3)
- Produces: `VaultViewModel` with commands listed below

- [ ] **Step 1: ClipboardWriteHelper**

```csharp
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using Clipber.Models;

namespace Clipber.Services;

public static class ClipboardWriteHelper
{
    public static void Copy(ClipEntry entry)
    {
        if (entry.Type == ClipType.Image && entry.ImageData is not null)
        {
            using var ms = new MemoryStream(entry.ImageData);
            var img = BitmapFrame.Create(ms, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            Clipboard.SetImage(img);
        }
        else if (entry.TextContent is not null)
        {
            Clipboard.SetText(entry.TextContent);
        }
    }
}
```

Update `PopupViewModel.Copy` to call `ClipboardWriteHelper.Copy(entry)`.

- [ ] **Step 2: ClipRowViewModel**

```csharp
using Clipber.Models;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Clipber.ViewModels;

public partial class ClipRowViewModel : ObservableObject
{
    public ClipEntry Entry { get; }

    [ObservableProperty]
    private bool _isSelected;

    public ClipRowViewModel(ClipEntry entry) => Entry = entry;
}
```

- [ ] **Step 3: VaultViewModel (core)**

```csharp
public partial class VaultViewModel : ObservableObject
{
    private readonly IStorageService _storage;
    private readonly ExportService _export;
    private CancellationTokenSource _searchCts = new();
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
        TagName = string.IsNullOrWhiteSpace(SelectedTag) ? null : SelectedTag,
        From = FromDate?.ToUniversalTime(),
        To = ToDate?.ToUniversalTime(),
        Page = page,
        PageSize = PageSize
    };

    // On*Changed for filters → ScheduleSearch (200ms debounce) → ReloadAsync
    // ReloadAsync: page=1, clear Rows, CountAsync + SearchAsync page 1, set CanLoadMore
    // LoadMoreAsync: page++, append SearchAsync results
    // CopySelected / PinSelected / UnpinSelected / DeleteSelected / ExportAsync / ToggleSelectAll / RefreshTagsAsync
}
```

Implement commands fully:

- `ReloadAsync` — reset page, replace `Rows`, update `TotalCount` via `CountAsync`
- `LoadMoreAsync` — append next page; set `CanLoadMore = Rows.Count < TotalCount`
- `CopyCommand` — `ClipboardWriteHelper.Copy(SelectedRow.Entry)` or first selected
- `PinSelectedAsync(bool pinned)` — `PinManyAsync` on selected IDs, update local flags
- `DeleteSelectedAsync` — confirm via injected `Func<string,bool>?` or raise event; View shows MessageBox; on yes call `DeleteManyAsync` and remove rows
- `ExportAsync(string zipPath)` — if any `IsSelected`, `GetByIdsAsync`; else page through all filter matches until done; then `_export.ExportZipAsync`
- `RefreshTagsAsync` — `GetAllTagsAsync` → `AvailableTags`

For delete confirmation from VM without hard-coding MessageBox in VM, use:

```csharp
public Func<string, string, bool>? Confirm { get; set; }
```

VaultWindow code-behind sets it to `MessageBox.Show(...) == Yes`.

- [ ] **Step 4: Popup OpenVault**

In `PopupViewModel`:

```csharp
public Action? RequestOpenVault { get; set; }

[RelayCommand]
private void OpenVault() => RequestOpenVault?.Invoke();
```

- [ ] **Step 5: Build**

```powershell
dotnet build Clipber.csproj
```

Expected: 0 errors.

- [ ] **Step 6: Commit**

```powershell
git add Services/ClipboardWriteHelper.cs ViewModels/ClipRowViewModel.cs ViewModels/VaultViewModel.cs ViewModels/PopupViewModel.cs
git commit -m "feat: add VaultViewModel, row VM, and shared clipboard helper"
```

---

### Task 6: VaultWindow UI

**Files:**
- Create: `Views/VaultWindow.xaml`
- Create: `Views/VaultWindow.xaml.cs`

**Interfaces:**
- Consumes: `VaultViewModel`
- Produces: usable WPF window matching theme

- [ ] **Step 1: Create VaultWindow.xaml.cs**

```csharp
using System.Windows;
using Clipber.ViewModels;
using Microsoft.Win32;

namespace Clipber.Views;

public partial class VaultWindow : Window
{
    private readonly VaultViewModel _vm;

    public VaultWindow(VaultViewModel vm)
    {
        InitializeComponent();
        _vm = vm;
        DataContext = _vm;
        _vm.Confirm = (title, msg) =>
            MessageBox.Show(msg, title, MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
        Loaded += async (_, _) =>
        {
            await _vm.RefreshTagsAsync();
            await _vm.ReloadAsync();
        };
    }

    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Filter = "ZIP archive (*.zip)|*.zip",
            FileName = $"clipber-export-{DateTime.Now:yyyyMMdd-HHmm}.zip"
        };
        if (dlg.ShowDialog() != true) return;
        try
        {
            await _vm.ExportAsync(dlg.FileName);
            MessageBox.Show("Export complete.", "Clipber", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Export failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
```

- [ ] **Step 2: Create VaultWindow.xaml**

Structure (use existing converters from `Converters/` and theme brushes):

```xml
<Window x:Class="Clipber.Views.VaultWindow"
        xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        xmlns:conv="clr-namespace:Clipber.Converters"
        Title="Clipber — Vault"
        Width="960" Height="640"
        MinWidth="720" MinHeight="480"
        WindowStartupLocation="CenterScreen"
        Background="{DynamicResource BgBrush}"
        Foreground="{DynamicResource TextPrimary}"
        FontFamily="Segoe UI">
  <!-- Resources: TypeIcon, TimeAgo, BytesToImg, BoolVis -->
  <DockPanel>
    <!-- Top: search, regex, type chips, pinned, tag ComboBox, From/To DatePickers -->
    <!-- Toolbar: Select all, Pin, Unpin, Delete, Export (Click=Export_Click), Refresh, count TextBlock -->
    <!-- Body Grid 2 cols: -->
    <!--   ListBox VirtualizingStackPanel.IsVirtualizing=True ItemsSource=Rows
             ItemTemplate: CheckBox IsChecked=IsSelected, icon, preview, source, time, pin -->
    <!--   Preview pane bound to SelectedRow.Entry -->
    <!-- Bottom: Load more Button Command=LoadMoreCommand IsEnabled=CanLoadMore -->
  </DockPanel>
</Window>
```

Wire type filter buttons with `Command="{Binding SetTypeFilterCommand}" CommandParameter="{x:Static models:ClipType.Url}"` (same pattern as popup).

ListBox `SelectedItem="{Binding SelectedRow}"`; double-click → `CopyCommand`.

- [ ] **Step 3: Build and smoke-run**

```powershell
dotnet build Clipber.csproj
```

Expected: 0 errors. (Full run wiring in Task 7.)

- [ ] **Step 4: Commit**

```powershell
git add Views/VaultWindow.xaml Views/VaultWindow.xaml.cs
git commit -m "feat: add VaultWindow management UI"
```

---

### Task 7: App wiring — DI, tray, hotkey, popup button

**Files:**
- Modify: `App.xaml.cs`
- Modify: `Views/PopupOverlay.xaml`
- Modify: `ViewModels/PopupViewModel.cs` (if OpenVault not done in Task 5)

**Interfaces:**
- Consumes: `VaultViewModel`, `VaultWindow`, `HotkeyService` vault event, `ExportService`
- Produces: ShowVault from tray / hotkey / popup

- [ ] **Step 1: DI registration in OnStartup**

```csharp
sc.AddSingleton<ExportService>();
sc.AddSingleton<VaultViewModel>();
```

- [ ] **Step 2: ShowVault helper**

```csharp
private VaultWindow? _vault;

private void ShowVault()
{
    if (_vault is { IsLoaded: true })
    {
        if (_vault.WindowState == WindowState.Minimized)
            _vault.WindowState = WindowState.Normal;
        _vault.Activate();
        return;
    }

    var vm = Services.GetRequiredService<VaultViewModel>();
    _vault = new VaultWindow(vm);
    _vault.Closed += (_, _) => _vault = null;
    _vault.Show();
}
```

- [ ] **Step 3: Tray menu**

After “Open ClipboardVault” item, add:

```csharp
var vaultItem = new MenuItem { Header = "🗂  Open Vault" };
vaultItem.Click += (_, _) => ShowVault();
menu.Items.Insert(1, vaultItem);
```

- [ ] **Step 4: Vault hotkey**

After starting popup hotkey:

```csharp
var vaultMods = uint.TryParse(await storage.GetSettingAsync("VaultHotkeyModifiers"), out var vm)
    ? vm : (0x0008u | 0x0004u);
var vaultVk = uint.TryParse(await storage.GetSettingAsync("VaultHotkeyKey"), out var vkH)
    ? vkH : 0x48u;
_hotkeyService.Start(modifiers, vk, vaultMods, vaultVk);
_hotkeyService.VaultHotkeyPressed += (_, _) =>
    Dispatcher.Invoke(ShowVault);
```

Update `Start` call site — replace old single-arg `Start` with the four-arg overload from Task 4.

- [ ] **Step 5: Popup button + RequestOpenVault**

When creating/showing popup, set:

```csharp
popupVm.RequestOpenVault = () =>
{
    _popup?.Hide();
    ShowVault();
};
```

In `PopupOverlay.xaml` header near Settings, add:

```xml
<Button Content="🗂" ToolTip="Open Vault" Style="{StaticResource IconBtn}"
        Command="{Binding OpenVaultCommand}"/>
```

- [ ] **Step 6: Build**

```powershell
dotnet build Clipber.sln
dotnet test Clipber.Tests/Clipber.Tests.csproj
```

Expected: build OK, all tests PASS.

- [ ] **Step 7: Commit**

```powershell
git add App.xaml.cs Views/PopupOverlay.xaml ViewModels/PopupViewModel.cs Services/HotkeyService.cs
git commit -m "feat: wire vault window to tray, popup, and Win+Shift+H"
```

---

### Task 8: Manual verification

**Files:** none (checklist only)

- [ ] **Step 1: Run the app**

```powershell
dotnet run --project Clipber.csproj
```

- [ ] **Step 2: Checklist**

- [ ] `Win+Shift+V` still opens popup; list still capped near 100
- [ ] Tray → Open Vault opens Vault window
- [ ] Popup 🗂 opens Vault and closes/hides popup
- [ ] `Win+Shift+H` opens Vault; second press activates existing window
- [ ] With >50 clips in DB, Load more appends; count label updates
- [ ] Text search / type chip / pinned / tag / date range filter the list
- [ ] Multi-select + bulk pin / bulk delete (confirm) works
- [ ] Double-click copies text or image
- [ ] Export with selection writes ZIP; open and confirm `clips.json` + `images/*.png`
- [ ] Export with no selection exports full filter match set
- [ ] Empty export shows error, no corrupt zip left behind
- [ ] Theme (light/dark if available) still applies to Vault

- [ ] **Step 3: Final commit if any polish fixes**

```powershell
git add -A
git status
git commit -m "fix: polish vault window after manual verification"
```

(Only if there were fixes; skip empty commit.)

---

## Spec coverage check

| Spec requirement | Task |
|------------------|------|
| Vault WPF window | 6 |
| Search / regex / type / pin / tag / date | 5–6 |
| Load more paging (50) | 5 |
| Bulk pin/delete | 2, 5 |
| JSON+ZIP export | 3, 5–6 |
| Tray + popup + Win+Shift+H | 4, 7 |
| Count / GetByIds / tags APIs | 1–2 |
| Single window instance | 7 |
| Popup 100-cap unchanged | 5, 8 |
| Unit tests | 1–3 |

## Placeholder / consistency review

- No TBD left; Load more chosen (not infinite scroll)
- Hotkey defaults: Win+Shift+H (`0x48`)
- `ExportService` empty set throws; UI catches and MessageBoxes
- `VaultViewModel.ExportAsync` must page filter results when selection empty — implement that loop explicitly in Task 5
