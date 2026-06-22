# ClipboardVault — Phase 1 Walkthrough

## What was built

A fully functional **Windows background clipboard manager** built with .NET 8 + WPF. The app lives in the system tray and is triggered by `Win+Shift+V`.

## Build Status

```
Build succeeded.
    0 Warning(s)
    0 Error(s)
```

---

## Architecture

```
App.xaml.cs  (DI container + startup orchestration)
    │
    ├── ClipboardMonitor    ─── Win32 WM_CLIPBOARDUPDATE hook
    ├── HotkeyService       ─── Win32 RegisterHotKey (Win+Shift+V)
    ├── StorageService      ─── EF Core → SQLite (%AppData%\ClipboardVault\vault.db)
    │       └── AppDbContext
    │
    ├── PopupOverlay        ─── Main popup UI (WindowStyle=None, Topmost)
    │       └── PopupViewModel  (debounced search, commands)
    │
    └── SettingsWindow      ─── Settings tabs
            └── SettingsViewModel
```

---

## Files Created

### Project Root
| File | Purpose |
|---|---|
| [Clipber.csproj](file:///c:/Projects/Windows/Clipber/Clipber.csproj) | NuGet packages: EF Core SQLite, CommunityToolkit.Mvvm, Hardcodet.NotifyIcon.Wpf, MS.Extensions.DI |
| [GlobalUsings.cs](file:///c:/Projects/Windows/Clipber/GlobalUsings.cs) | Resolves WPF/WinForms namespace collisions via global aliases |
| [App.xaml](file:///c:/Projects/Windows/Clipber/App.xaml) | `ShutdownMode=OnExplicitShutdown` — app lives without any window |
| [App.xaml.cs](file:///c:/Projects/Windows/Clipber/App.xaml.cs) | DI container, tray icon, hotkey wiring, retention timer |

### Models
| File | Purpose |
|---|---|
| [ClipEntry.cs](file:///c:/Projects/Windows/Clipber/Models/ClipEntry.cs) | Main entity: text/image/file paths, type, pin, source app, content hash |
| [ClipType.cs](file:///c:/Projects/Windows/Clipber/Models/ClipType.cs) | Enum: Text, Url, Email, Code, Image, FilePath, Unknown |
| [Tag.cs](file:///c:/Projects/Windows/Clipber/Models/Tag.cs) | Tag entity with navigation to join table |
| [ClipEntryTag.cs](file:///c:/Projects/Windows/Clipber/Models/ClipEntryTag.cs) | Explicit M2M join entity |
| [AppSetting.cs](file:///c:/Projects/Windows/Clipber/Models/AppSetting.cs) | Key-value settings persisted in DB |

### Data
| File | Purpose |
|---|---|
| [AppDbContext.cs](file:///c:/Projects/Windows/Clipber/Data/AppDbContext.cs) | EF Core context, indexes, seeded defaults |

### Services
| File | Purpose |
|---|---|
| [TypeDetector.cs](file:///c:/Projects/Windows/Clipber/Services/TypeDetector.cs) | Classifies text: URL regex, email regex, file path regex, code heuristics |
| [IStorageService.cs](file:///c:/Projects/Windows/Clipber/Services/IStorageService.cs) | Interface for testability |
| [StorageService.cs](file:///c:/Projects/Windows/Clipber/Services/StorageService.cs) | CRUD, paginated search (EF LIKE + client-side regex), retention policy |
| [ClipboardMonitor.cs](file:///c:/Projects/Windows/Clipber/Services/ClipboardMonitor.cs) | Win32 `AddClipboardFormatListener`, source app detection, MD5 dedup |
| [HotkeyService.cs](file:///c:/Projects/Windows/Clipber/Services/HotkeyService.cs) | Win32 `RegisterHotKey` Win+Shift+V, fallback to Ctrl+Shift+V |
| [SearchQuery.cs](file:///c:/Projects/Windows/Clipber/Services/SearchQuery.cs) | Search DTO (text, regex, type, pin, tag, date, page) |

### ViewModels
| File | Purpose |
|---|---|
| [PopupViewModel.cs](file:///c:/Projects/Windows/Clipber/ViewModels/PopupViewModel.cs) | 200ms debounced live search, type filters, Copy/Pin/Delete/Tag commands, keyboard nav |
| [SettingsViewModel.cs](file:///c:/Projects/Windows/Clipber/ViewModels/SettingsViewModel.cs) | Load/save settings, excluded apps, Windows startup registry |

### Converters
| File | Purpose |
|---|---|
| [ClipTypeToIconConverter.cs](file:///c:/Projects/Windows/Clipber/Converters/ClipTypeToIconConverter.cs) | ClipType → emoji icon (🔗 ✉️ 💻 🖼️ 📁 📝) |
| [BoolToVisibilityConverter.cs](file:///c:/Projects/Windows/Clipber/Converters/BoolToVisibilityConverter.cs) | Bool → Visible/Collapsed with optional Invert |
| [TimeAgoConverter.cs](file:///c:/Projects/Windows/Clipber/Converters/TimeAgoConverter.cs) | DateTime → "just now / 3m ago / 2h ago / Apr 12" |
| [BytesToImageConverter.cs](file:///c:/Projects/Windows/Clipber/Converters/BytesToImageConverter.cs) | PNG byte[] → BitmapImage for inline thumbnails |

### Views
| File | Purpose |
|---|---|
| [PopupOverlay.xaml](file:///c:/Projects/Windows/Clipber/Views/PopupOverlay.xaml) | Dark glass popup — search, filter pills, entry list with actions |
| [PopupOverlay.xaml.cs](file:///c:/Projects/Windows/Clipber/Views/PopupOverlay.xaml.cs) | DPI-aware cursor positioning, fade-in/out animations, keyboard handling |
| [SettingsWindow.xaml](file:///c:/Projects/Windows/Clipber/Views/SettingsWindow.xaml) | Tabbed settings: General, Retention, Excluded Apps, Tags, About |
| [InputDialog.xaml](file:///c:/Projects/Windows/Clipber/Views/InputDialog.xaml) | Minimal dark-themed text input dialog |

### Assets
| File | Purpose |
|---|---|
| [Assets/tray-icon.ico](file:///c:/Projects/Windows/Clipber/Assets/tray-icon.ico) | AI-generated clipboard icon, multi-size ICO (16/32/48/256px) |

---

## Key Design Decisions

1. **No XAML TaskbarIcon** — built programmatically in `App.xaml.cs` to avoid XAML namespace issues with `Hardcodet.NotifyIcon.Wpf`
2. **Global using aliases** in `GlobalUsings.cs` resolve all WPF/WinForms conflicts (`Clipboard`, `Application`, `MessageBox`) without touching individual files
3. **UseWindowsForms=true** is needed only for `System.Windows.Forms.Cursor.Position` (mouse coordinates for popup placement)  
4. **MD5 content hash** in `ClipboardMonitor` for O(1) duplicate detection
5. **EF Core code-first** with `EnsureCreated()` — no migration runner needed for Phase 1
6. **Regex search** is applied client-side after EF fetches text candidates (SQLite has no regex functions)

---

## How to Run

```powershell
cd c:\Projects\Windows\Clipber
dotnet run
```

The app will:
1. Start silently (no window)
2. Appear in the system tray with the clipboard icon
3. Begin capturing clipboard changes immediately
4. Press **Win+Shift+V** (or click the tray icon) to open the popup

---

## Phase 2 Checklist (next)

- [ ] Regex search mode toggle in UI
- [ ] Tags — create, assign, filter
- [ ] Image thumbnail display
- [ ] Source app display + excluded apps from process picker
- [ ] Retention enforcement UI testing
- [ ] Settings window — hotkey reconfiguration
- [ ] Animations polish
- [ ] xUnit test project
