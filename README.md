<div align="center">

# 📋 Clipber

**A lightning-fast, privacy-first clipboard manager and history vault for Windows.**

[![GitHub Release](https://img.shields.io/github/v/release/zhmdff/Clipber?style=flat-square&color=blue)](https://github.com/zhmdff/Clipber/releases/latest)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D6?style=flat-square&logo=windows)](https://github.com/zhmdff/Clipber)
[![Target Framework](https://img.shields.io/badge/.NET-8.0-512BD4?style=flat-square&logo=dotnet)](https://dotnet.microsoft.com/download/dotnet/8.0)
[![License](https://img.shields.io/badge/license-MIT-green?style=flat-square)](LICENSE)

<br />

[📥 **Download Latest Installer (.exe)**](https://github.com/zhmdff/Clipber/releases/latest/download/Clipber-Setup-1.0.0.exe) &nbsp;•&nbsp; [📦 **Download Portable (.zip)**](https://github.com/zhmdff/Clipber/releases/latest/download/Clipber-v1.0.0-win-x64.zip) &nbsp;•&nbsp; [🚀 **All Releases**](https://github.com/zhmdff/Clipber/releases)

</div>

---

## ✨ Features

- ⚡ **Instant Quick Popup (`Win + Shift + V`)**: A Fluent popup appears right at your mouse cursor. Search your recent clipboard history with real-time debounce, preview contents, and copy or paste with one key.
- 🗄️ **Comprehensive History Vault (`Win + Shift + H`)**: A dedicated management window for browsing all-time history with pagination, detailed preview, and advanced multi-mode search.
- 🔍 **Multi-Mode Search**:
  - **Exact**: Match literal text or substrings.
  - **Fuzzy**: Forgiving search for typos and partial phrases.
  - **Regex**: Full regular expression pattern matching.
- 🏷️ **Smart Content Classification**: Automatically detects and tags clip types:
  - 🔗 URLs
  - ✉️ Emails
  - 💻 Code snippets
  - 📁 File paths
  - 🖼️ Images
  - 📝 Plain text
- 📌 **Pinning & Organization**: Pin frequent or critical clips so they are never purged. Group and organize clips with customizable tags.
- 🖥️ **Source App Tracking & Exclusions**: See which application generated each clip. Easily filter by app, or exclude sensitive apps (like password managers) from clipboard recording.
- 🔒 **100% Offline & Privacy-First**: All data is stored locally in SQLite (`%AppData%\ClipboardVault\vault.db`), images stored on disk at `%AppData%\ClipboardVault\images\`, and local performance metrics at `%AppData%\ClipboardVault\logs\`. Zero telemetry, zero analytics, zero external network calls.
- 🧹 **Automated Retention**: Set retention limits and automatic cleanup rules to keep database size minimal and performance snappy.
- 🪟 **System Tray Resident**: Runs quietly in the background with minimal memory consumption and optional Windows startup integration.

---

## ⌨️ Shortcuts

| Shortcut | Action | Description |
| :--- | :--- | :--- |
| <kbd>Win</kbd> + <kbd>Shift</kbd> + <kbd>V</kbd> | **Quick Popup** | Opens clipboard history near cursor with live search |
| <kbd>Win</kbd> + <kbd>Shift</kbd> + <kbd>H</kbd> | **History Vault** | Opens full vault manager with filters and regex search |
| <kbd>Enter</kbd> | **Paste / Select** | Copies selected clip and pastes directly into active window |
| <kbd>Esc</kbd> | **Dismiss** | Closes popup overlay immediately |
| <kbd>P</kbd> | **Pin / Unpin** | Toggles pin state on the highlighted clip |
| <kbd>Delete</kbd> | **Delete** | Removes the highlighted clip from your history |

---

## 🚀 Installation

### Option 1: Setup Installer (Recommended)

1. Download **[Clipber-Setup-1.0.0.exe](https://github.com/zhmdff/Clipber/releases/latest/download/Clipber-Setup-1.0.0.exe)**.
2. Run the installer (no administrator privileges required for current user install).
3. Check **Launch at Windows startup** if you want Clipber to start automatically.
4. Finished! Clipber will appear in your system tray.

### Option 2: Portable ZIP

1. Download **[Clipber-v1.0.0-win-x64.zip](https://github.com/zhmdff/Clipber/releases/latest/download/Clipber-v1.0.0-win-x64.zip)**.
2. Extract the archive into any folder of your choice.
3. Run `Clipber.exe`.

---

## 🛠️ Building from Source

### Prerequisites

- [Windows 10 / 11 (64-bit)](https://www.microsoft.com/windows)
- [.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- (Optional) [Inno Setup 6](https://jrsoftware.org/isinfo.php) to build the installer

### 1. Clone the repository

```bash
git clone https://github.com/zhmdff/Clipber.git
cd Clipber
```

### 2. Run in Development Mode

```powershell
dotnet run -c Debug
```

### 3. Run Tests

```powershell
dotnet test
```

### 4. Build Standalone Installer

```powershell
powershell -ExecutionPolicy Bypass -File installer/build-installer.ps1
```

The compiled installer will be output to `dist/Clipber-Setup-<version>.exe`.

---

## 🏗️ Architecture

```
Clipber
├── Models/             # ClipEntry, ClipType, Tag, AppSetting
├── Data/               # EF Core SQLite AppDbContext
├── Services/           # Win32 ClipboardMonitor, HotkeyService, TypeDetector, StorageService
├── ViewModels/         # MVVM CommunityToolkit ViewModels (Popup, Vault, Settings)
├── Views/              # WPF XAML Glassmorphic overlays & windows
└── installer/          # Inno Setup script & automated build pipeline
```

- **Storage**: Entity Framework Core with SQLite database located at `%AppData%\ClipboardVault\vault.db`. Full-resolution images are stored as files under `%AppData%\ClipboardVault\images\<prefix>\<hash>.png`, with compact thumbnails in the database. Operational latency metrics and performance logs are kept locally at `%AppData%\ClipboardVault\logs\perf-<date>.json`.
- **Hooks**: Native Win32 API hooks (`AddClipboardFormatListener`, `RegisterHotKey`) running asynchronously to ensure zero UI stutter.
- **UI**: WPF with the [WPF-UI](https://github.com/lepoco/wpfui) Fluent library, light and dark themes, and per-monitor DPI-aware positioning.

---

## 📄 License

Distributed under the **MIT License**. See `LICENSE` for more information.
