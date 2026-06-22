# ClipboardVault — Detailed Implementation Plan

## Overview

A Windows background clipboard manager built with C# WPF + .NET 8.
Triggered via `Win+Shift+V` or system tray. Stores everything locally in SQLite.
Designed to be extended with cloud sync (Supabase) in Phase 2.

---

## Tech Stack

| Layer | Library / Tool |
|---|---|
| Framework | .NET 8, C# 12 |
| UI | WPF |
| MVVM | CommunityToolkit.Mvvm |
| Database | SQLite via EF Core 8 |
| Tray icon | H.NotifyIcon.Wpf |
| Hotkey / Hook | Win32 P/Invoke |
| Image handling | System.Drawing, WPF BitmapSource |
| Testing | xUnit + Moq |
| Packaging | MSIX or single-file publish |

---

## Project Structure

```
ClipboardVault/
├── ClipboardVault.sln
├── ClipboardVault/                   # main WPF app
│   ├── App.xaml
│   ├── App.xaml.cs
│   ├── Models/
│   │   ├── ClipEntry.cs
│   │   ├── Tag.cs
│   │   └── ClipEntryTag.cs
│   ├── Data/
│   │   ├── AppDbContext.cs
│   │   └── Migrations/
│   ├── Services/
│   │   ├── ClipboardMonitor.cs
│   │   ├── HotkeyService.cs
│   │   ├── StorageService.cs
│   │   └── TypeDetector.cs
│   ├── ViewModels/
│   │   ├── PopupViewModel.cs
│   │   └── SettingsViewModel.cs
│   ├── Views/
│   │   ├── PopupOverlay.xaml
│   │   ├── PopupOverlay.xaml.cs
│   │   └── SettingsWindow.xaml
│   ├── Converters/
│   │   ├── ClipTypeToIconConverter.cs
│   │   └── BoolToVisibilityConverter.cs
│   └── Assets/
│       └── tray-icon.ico
└── ClipboardVault.Tests/
    ├── TypeDetectorTests.cs
    ├── StorageServiceTests.cs
    └── PopupViewModelTests.cs
```

---

## Data Models

### ClipEntry.cs

```csharp
public class ClipEntry
{
    public int Id { get; set; }
    public string? TextContent { get; set; }
    public byte[]? ImageData { get; set; }
    public string[]? FilePaths { get; set; }
    public ClipType Type { get; set; }
    public DateTime CopiedAt { get; set; }
    public bool IsPinned { get; set; }
    public string? SourceApp { get; set; }
    public List<Tag> Tags { get; set; } = new();
}

public enum ClipType
{
    Text,
    Url,
    Email,
    Code,
    Image,
    FilePath,
    Unknown
}
```

### Tag.cs

```csharp
public class Tag
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Color { get; set; } = "#888888";
    public List<ClipEntry> Entries { get; set; } = new();
}
```

---

## Database — AppDbContext

- SQLite file stored at `%AppData%\ClipboardVault\vault.db`
- EF Core code-first migrations
- Indexes on `CopiedAt`, `Type`, `IsPinned`
- `StorageService` wraps all queries — no raw EF calls in ViewModels

### Retention Logic

Configurable in Settings. Default: keep everything forever.
Options stored in a `Settings` table (key-value pairs):

| Key | Default |
|---|---|
| `RetentionMode` | `Forever` |
| `RetentionDays` | `30` |
| `RetentionCount` | `500` |
| `HotkeyModifiers` | `Win+Shift` |
| `HotkeyKey` | `V` |
| `ExcludedApps` | `[]` |

Retention is enforced on app startup and once per hour in background.

---

## Services

### 1. ClipboardMonitor.cs

Listens for clipboard changes using the Win32 `AddClipboardFormatListener` API.

**Flow:**
1. Create a hidden `HwndSource` window on startup
2. Register it via `AddClipboardFormatListener(hwnd)`
3. Hook `WndProc` — listen for `WM_CLIPBOARDUPDATE` (0x031D)
4. On message received:
   - Check `Clipboard.ContainsText()` / `ContainsImage()` / `ContainsFileDropList()`
   - Detect source app via `GetForegroundWindow` + `GetWindowThreadProcessId`
   - Skip if source app is in excluded list
   - Skip duplicate — compare to last stored entry hash
   - Pass data to `StorageService.SaveAsync()`

```csharp
// Win32 imports needed
[DllImport("user32.dll")] static extern bool AddClipboardFormatListener(IntPtr hwnd);
[DllImport("user32.dll")] static extern bool RemoveClipboardFormatListener(IntPtr hwnd);
[DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
```

### 2. HotkeyService.cs

Registers a system-wide hotkey using `RegisterHotKey` Win32 API.

**Flow:**
1. Register hotkey on startup with a unique ID
2. Hook `WndProc` for `WM_HOTKEY` (0x0312)
3. On trigger: call `PopupOverlay.ShowAtCursor()`
4. On app exit: call `UnregisterHotKey`
5. Hotkey combination is read from Settings — re-register if changed

```csharp
[DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
[DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);

// Modifier flags
const uint MOD_WIN   = 0x0008;
const uint MOD_SHIFT = 0x0004;
```

### 3. TypeDetector.cs

Stateless utility class. Takes a string and returns `ClipType`.

| Type | Detection Method |
|---|---|
| `Url` | Regex: starts with `http(s)://` or `www.` |
| `Email` | Regex: RFC-5322 email pattern |
| `Code` | Heuristics: braces, semicolons, indentation, keywords |
| `FilePath` | Regex: `[A-Z]:\` or `\\server\share` |
| `Image` | Detected at capture time from clipboard format |
| `Text` | Fallback |

### 4. StorageService.cs

All database operations. Injected into ViewModels via interface `IStorageService`.

**Methods:**

```csharp
Task SaveAsync(ClipEntry entry);
Task<List<ClipEntry>> SearchAsync(SearchQuery query);
Task PinAsync(int id, bool pinned);
Task DeleteAsync(int id);
Task ClearAllAsync();
Task AddTagAsync(int entryId, string tagName);
Task RemoveTagAsync(int entryId, int tagId);
Task ApplyRetentionPolicyAsync();
```

**SearchQuery model:**

```csharp
public class SearchQuery
{
    public string? Text { get; set; }
    public bool UseRegex { get; set; }
    public ClipType? FilterType { get; set; }
    public bool PinnedOnly { get; set; }
    public string? TagName { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 50;
}
```

Search is built as an `IQueryable` chain — regex is applied client-side after EF fetches text candidates.

---

## ViewModels

### PopupViewModel.cs

Bound to `PopupOverlay.xaml`. Uses `CommunityToolkit.Mvvm`.

**State:**
- `ObservableCollection<ClipEntry> Entries`
- `string SearchText` — triggers live search with 200ms debounce
- `ClipType? ActiveTypeFilter`
- `bool RegexMode`
- `ClipEntry? SelectedEntry`

**Commands:**
- `CopyCommand` — push selected entry back to clipboard
- `PinCommand` — toggle pin
- `DeleteCommand` — remove entry
- `AddTagCommand` — open tag input inline
- `OpenSettingsCommand`

**Live Search:**
Debounced using a `CancellationTokenSource` reset on each keystroke.
Calls `StorageService.SearchAsync()` and replaces `Entries` collection.

### SettingsViewModel.cs

- Hotkey configuration (modifier + key picker)
- Retention policy selector
- Excluded apps list (add by selecting a running process)
- Tag management (create, rename, delete, recolor)
- Clear history button with confirmation

---

## Views

### PopupOverlay.xaml

- `WindowStyle=None`, `AllowsTransparency=True`, `Topmost=True`
- Positioned at mouse cursor on open, clamped to screen bounds
- Auto-closes on focus loss (`Deactivated` event)
- Animates in with a 120ms fade + slight slide-up

**Layout:**
```
┌─────────────────────────────────┐
│  🔍 Search...           [⚙] [X] │
│  [All] [URL] [Email] [Img] [File]│
├─────────────────────────────────┤
│  📌 Pinned items (if any)        │
├─────────────────────────────────┤
│  ▸ item 1  (tag) (tag)   🗑 📌  │
│  ▸ item 2                🗑 📌  │
│  ▸ ...                          │
└─────────────────────────────────┘
```

- Each item shows: icon by type, preview (truncated), source app, time ago, tags
- Click item → copies to clipboard + closes popup
- Right-click item → context menu (copy, pin, add tag, delete)
- Image entries show a small thumbnail

### SettingsWindow.xaml

Standard window, opened from tray or popup gear icon.
Tabs: General | Appearance | Retention | Excluded Apps | Tags | About

---

## App Startup & Tray

### App.xaml.cs

- `ShutdownMode=OnExplicitShutdown` — app stays alive with no windows open
- Initialize services: `ClipboardMonitor`, `HotkeyService`, tray icon
- System tray via `H.NotifyIcon.Wpf`:
  - Left click → show popup
  - Right-click menu: Open, Settings, Clear History, Exit
- Register startup with Windows: `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`

---

## Build Phases

### Phase 1 — Core (Local) ✅ Build this first

- [ ] Project setup + NuGet packages
- [ ] EF Core models + migrations
- [ ] `ClipboardMonitor` service
- [ ] `StorageService` with basic CRUD
- [ ] `TypeDetector` + tests
- [ ] System tray + startup registration
- [ ] `HotkeyService`
- [ ] `PopupOverlay` UI — list + copy on click
- [ ] Live text search
- [ ] Type filter tabs
- [ ] Pin / favorite
- [ ] Delete single + clear all

### Phase 2 — Power Features

- [ ] Regex search mode toggle
- [ ] Tags — create, assign, filter
- [ ] Image thumbnail display
- [ ] File drop list display
- [ ] Source app display + excluded apps setting
- [ ] Retention policy enforcement
- [ ] Settings window (all tabs)
- [ ] Hotkey reconfiguration
- [ ] Animations + polish

### Phase 3 — Cloud Sync (Later)

- [ ] Supabase project setup (Postgres + Realtime)
- [ ] Auth (email/magic link or Google OAuth)
- [ ] Sync service — push new entries, pull on connect
- [ ] Conflict resolution: last-write-wins by `CopiedAt`
- [ ] End-to-end encryption before upload (AES-256)
- [ ] Mobile viewer (Flutter or simple PWA)
- [ ] Selective sync — exclude images/files from cloud

---

## NuGet Packages

```xml
<PackageReference Include="Microsoft.EntityFrameworkCore.Sqlite" Version="8.*" />
<PackageReference Include="Microsoft.EntityFrameworkCore.Tools" Version="8.*" />
<PackageReference Include="CommunityToolkit.Mvvm" Version="8.*" />
<PackageReference Include="H.NotifyIcon.Wpf" Version="2.*" />
```

---

## Security Considerations

- Sensitive clipboard data (passwords) — optionally detect and auto-exclude by heuristic
- SQLite DB file permissions: restrict to current user only
- Cloud phase: encrypt content client-side before upload, never send plaintext
- Excluded apps list: bypass clipboard capture entirely for password managers (KeePass, 1Password, etc.)

---

## Key Win32 Signatures Reference

```csharp
[DllImport("user32.dll", SetLastError = true)]
static extern bool AddClipboardFormatListener(IntPtr hwnd);

[DllImport("user32.dll", SetLastError = true)]
static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

[DllImport("user32.dll")]
static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

[DllImport("user32.dll")]
static extern bool UnregisterHotKey(IntPtr hWnd, int id);

[DllImport("user32.dll")]
static extern IntPtr GetForegroundWindow();

[DllImport("user32.dll")]
static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
```

---

## Testing Plan

| Area | What to test |
|---|---|
| `TypeDetector` | URL, email, code, filepath patterns + edge cases |
| `StorageService` | Save, search, pagination, regex, tag filter, retention |
| `PopupViewModel` | Search debounce, filter switching, pin/delete commands |
| `ClipboardMonitor` | Duplicate skip, excluded app skip (integration) |

---

*Start with Phase 1. Each service is independently testable. Add cloud sync only after local version is stable.*
