# Vault Management Window — Design Spec

**Date:** 2026-08-06  
**Status:** Approved for planning  
**Approach:** Native WPF (not WebView2)

## Problem

Clipber’s quick popup (`Win+Shift+V`) only loads **100** clips (`PopupViewModel` `PageSize = 100`). There is no full-history window for browsing beyond that limit, multi-select bulk actions, date-range filtering, or export. Storage already supports pagination and richer `SearchQuery` fields; the gap is UI and a few storage/export APIs.

## Goals

- Full clipboard history management beside the existing popup
- Search, type/tag/pin filters, date range, multi-select bulk pin/delete
- Export as **JSON + ZIP** (metadata JSON + image files)
- Open via **tray menu**, **popup button**, and a **dedicated hotkey**

## Non-goals (v1)

- Replacing the popup with WebView2 or rewriting the app to web UI
- In-place editing of clip text
- Cloud sync
- Raising or removing the popup’s 100-item cap (popup stays a fast picker)
- Configurable vault hotkey UI in Settings (defaults only in v1; settings keys reserved for later)
- Import from ZIP

## Architecture

Keep the popup as the quick picker. Add a separate, taskbar-visible **Vault** window for management.

```
App (tray + hotkeys)
├── PopupOverlay              — Win+Shift+V quick picker (unchanged role)
├── VaultWindow (new)         — full history management
│   └── VaultViewModel (new)
├── SettingsWindow
├── StorageService            — extend: count, bulk delete, list tags, load-by-ids
├── ExportService (new)       — JSON + ZIP with images
└── HotkeyService             — extend: second hotkey for Vault
```

**Principles**

- Reuse `IStorageService` / `SearchQuery`; no second data path
- Match existing theme resources (`DynamicResource` brushes) and MVVM patterns (`CommunityToolkit.Mvvm`)
- One Vault window instance: activate if already open; do not spawn duplicates
- Virtualized list + paging so large histories stay responsive

## Entry points

| Source | Behavior |
|--------|----------|
| Tray menu “Open Vault” | Show/activate `VaultWindow` |
| Popup “Open Vault” button | Show/activate `VaultWindow` (popup may close or stay; prefer close for focus clarity) |
| Hotkey default `Win+Shift+H` | Show/activate `VaultWindow` |
| Existing `Win+Shift+V` | Unchanged — opens popup only |

Settings keys (persist defaults; Settings UI for vault hotkey can wait):

- `VaultHotkeyModifiers` — default `0x0008 | 0x0004` (Win+Shift)
- `VaultHotkeyKey` — default `0x48` (`H`)

## UI

**Window:** `VaultWindow` — ~900×650, resizable, `ShowInTaskbar=True`, normal chrome, uses app theme.

**Top bar (filters)**

- Search text + regex toggle
- Type filter chips (All / Text / Url / Email / Code / Image / FilePath)
- Pinned-only toggle
- Tag dropdown (populated from DB tag list)
- Date From / Date To (UTC stored; UI shows local; convert on query)

**Toolbar**

- Select all visible / Clear selection
- Bulk Pin / Bulk Unpin
- Bulk Delete (confirmation dialog)
- Export (SaveFileDialog → `.zip`)
- Refresh
- Result count label (`Showing N of M` or `N matches`)

**Main list**

- `ListBox`/`ListView` with `VirtualizingStackPanel` enabled
- Columns/fields: checkbox, type icon, text preview or image thumbnail, source app, relative time, pin indicator, tags
- Multi-select via checkboxes (primary) and/or Ctrl/Shift selection
- Double-click or Enter: copy selected item to clipboard (same logic as popup)
- Delete key: delete selection (with confirm if >1)

**Preview pane (right)**

- Single-selection detail: full text (selectable) or image preview
- Empty state when nothing selected

**Paging**

- Initial `PageSize = 50`
- Explicit **Load more** button at the bottom (simpler than scroll-infinite for v1)
- Append pages; do not replace prior pages on load-more
- Changing any filter resets to page 1 and replaces the list
- Hide or disable Load more when `loadedCount >= totalCount`

## Data & APIs

### Existing (reuse)

`SearchQuery`: `Text`, `UseRegex`, `FilterType`, `PinnedOnly`, `TagName`, `From`, `To`, `Page`, `PageSize`

`IStorageService.SearchAsync` — already paginates; date/tag/pin/type/text filters exist.

### New on `IStorageService`

```csharp
Task<int> CountAsync(SearchQuery query);           // same filters as Search; ignore Page/PageSize
Task DeleteManyAsync(IEnumerable<int> ids);
Task PinManyAsync(IEnumerable<int> ids, bool pinned);
Task<List<Tag>> GetAllTagsAsync();
Task<List<ClipEntry>> GetByIdsAsync(IEnumerable<int> ids); // for export of selection
```

`CountAsync` must apply the same filter logic as `SearchAsync` (including client-side regex after fetch when `UseRegex` is true). For regex counts, fetch matching candidates then count client-side (acceptable for v1; document as known limitation).

### New `ExportService`

```csharp
Task ExportZipAsync(IReadOnlyList<ClipEntry> entries, string zipPath, CancellationToken ct = default);
```

**ZIP layout**

```
clipber-export.zip
├── clips.json
└── images/
    ├── {id}.png   (or .jpg if detectable; default .png for raw clipboard bitmaps)
```

**`clips.json` shape**

```json
{
  "exportedAt": "2026-08-06T12:00:00Z",
  "version": 1,
  "clips": [
    {
      "id": 1,
      "type": "Text",
      "textContent": "...",
      "filePaths": null,
      "copiedAt": "2026-08-01T10:00:00Z",
      "isPinned": false,
      "sourceApp": "chrome.exe",
      "contentHash": "...",
      "tags": ["work"],
      "imageFile": null
    },
    {
      "id": 2,
      "type": "Image",
      "textContent": null,
      "imageFile": "images/2.png",
      ...
    }
  ]
}
```

**Export scope**

- If any rows are selected → export those IDs (reload full entities via `GetByIdsAsync`)
- If none selected → export **all clips matching current filters** (iterate pages via `SearchAsync` until exhausted; do not rely on UI-loaded subset alone)

## ViewModel behavior (`VaultViewModel`)

- Owns filter state, `ObservableCollection` of row VMs (or `ClipEntry` + `IsSelected` wrapper)
- Debounced search 200ms (same pattern as `PopupViewModel`)
- Commands: Load / LoadMore / Copy / PinSelected / DeleteSelected / Export / OpenSettings (optional) / ToggleSelectAll
- Copy: reuse clipboard write logic (extract shared helper from popup if duplication exceeds ~15 lines)
- Does not change popup ViewModel’s `PageSize = 100`

## Hotkey service changes

Extend `HotkeyService` to support **two** configured chords:

- Popup hotkey → existing `HotkeyPressed` (or rename to `PopupHotkeyPressed`)
- Vault hotkey → `VaultHotkeyPressed`

Exact matching logic stays the same (LL keyboard hook + modifier checks). Avoid firing both when chords collide (they must differ by key or modifiers).

## Error handling

| Case | Behavior |
|------|----------|
| Invalid regex | Treat as no text filter match for that cycle; do not crash (align with current SearchAsync catch) |
| Delete confirm cancelled | No-op |
| Export path locked / IO error | MessageBox with error; leave DB unchanged |
| Empty export set | MessageBox “Nothing to export”; no file written |
| Vault already open | Activate + focus existing window |
| Missing image bytes on Image type | Omit `images/{id}` file; set `imageFile` null; still include JSON row |

## Testing

No test project exists yet. Add `Clipber.Tests` (xUnit) covering:

- `CountAsync` respects type / pin / date / text filters
- `DeleteManyAsync` / `PinManyAsync` affect only given IDs
- `ExportService` produces ZIP with `clips.json` and image members for image clips
- `SearchQuery` paging: page 2 does not overlap page 1 for a fixed seed

UI automation is out of scope for v1; manual checklist in the implementation plan.

## File map

| Path | Action |
|------|--------|
| `Views/VaultWindow.xaml` (+ `.cs`) | Create |
| `ViewModels/VaultViewModel.cs` | Create |
| `ViewModels/ClipRowViewModel.cs` (optional thin wrapper) | Create if needed for `IsSelected` |
| `Services/ExportService.cs` | Create |
| `Services/IStorageService.cs` / `StorageService.cs` | Extend |
| `Services/HotkeyService.cs` | Extend dual hotkey |
| `Services/ClipboardWriteHelper.cs` (optional) | Extract shared copy logic |
| `App.xaml.cs` | Tray item, vault hotkey, DI registration, show Vault |
| `ViewModels/PopupViewModel.cs` / `Views/PopupOverlay.xaml` | Open Vault command/button |
| `Clipber.Tests/*` | Create test project |

## Success criteria

- User can open Vault from tray, popup, and `Win+Shift+H`
- Vault lists more than 100 historical items via paging/load-more
- Filters (text, regex, type, pin, tag, date range) update the list and count
- Multi-select bulk pin and bulk delete work with confirmation on delete
- Export writes a ZIP containing `clips.json` and image files for image clips
- Popup behavior and 100-item cap remain unchanged
