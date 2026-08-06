# Windows Installer (Inno Setup) — Design Spec

**Date:** 2026-08-06  
**Status:** Approved for planning  
**Approach:** Inno Setup 6 + self-contained `dotnet publish` (classic Setup.exe only)

## Problem

Clipber is a .NET 8 WPF tray app with no packaging. Users must build from source or copy `bin` output. There is no Start Menu entry, uninstall path, or install-time “start with Windows” option. Settings already supports `LaunchOnStartup` via `HKCU\...\Run` with value name `ClipboardVault`.

## Goals

- Ship one unsigned `Clipber-Setup-<version>.exe` users can download and run
- Self-contained win-x64 install (no separate .NET Desktop Runtime required)
- Wizard: install mode (current user default / all users), custom path, Start Menu shortcut, optional Desktop shortcut, optional “Launch at Windows startup” (default checked), “Launch Clipber after install”
- Add/Remove Programs uninstall entry
- One-command local build script (`installer/build-installer.ps1`)

## Non-goals (v1)

- MSIX / Store packaging
- Portable zip distribution
- Code signing / SmartScreen mitigation
- Auto-update / Velopack / Squirrel
- ARM64 or x86 builds
- Single-file publish (use folder publish for reliable uninstall/upgrade)
- Changing in-app Settings startup UX (keep existing checkbox; share the same Run value name)

## Decisions (locked)

| Topic | Choice |
|-------|--------|
| Installer UI | Classic wizard Setup.exe |
| Tooling | Inno Setup 6 |
| Runtime | Self-contained win-x64 |
| Install scope | User picks; default current user |
| Signing | None for v1 |
| Startup registry value name | `ClipboardVault` (must match `SettingsViewModel`) |
| Publish shape | Folder (not single-file) |

## Architecture

```
Clipber.csproj (Version=x.y.z)
        │
        ▼
dotnet publish -c Release -r win-x64 --self-contained
        → publish/win-x64/   (Clipber.exe + deps)
        │
        ▼
ISCC installer/Clipber.iss
        → dist/Clipber-Setup-x.y.z.exe
```

**Repo layout**

| Path | Role |
|------|------|
| `installer/Clipber.iss` | Inno script (wizard, files, shortcuts, registry, uninstall) |
| `installer/build-installer.ps1` | Publish + compile; fails clearly if ISCC missing |
| `publish/` | Intermediate publish output (gitignored) |
| `dist/` | Final Setup.exe (gitignored) |

**AppVersion source:** `Clipber.csproj` `<Version>` (also set `AssemblyVersion` / `FileVersion` to the same). The build script reads Version and passes it to ISCC as `/DMyAppVersion=...`.

## Install behavior

### Modes

| Mode | Default dir | Privileges |
|------|-------------|------------|
| Current user (default) | `{localappdata}\Programs\Clipber` | No admin |
| All users | `{autopf}\Clipber` | Admin / UAC |

Custom directory page always shown; defaults follow the selected mode.

### Wizard tasks / options

| Option | Default | Behavior |
|--------|---------|----------|
| Start Menu shortcut | On (always create under `{autoprograms}\Clipber`) | Points to `Clipber.exe` |
| Desktop shortcut | Off | Task checkbox |
| Launch at Windows startup | On | Writes Run key (see below) |
| Launch after install | On | `postinstall` run of `Clipber.exe` |

### Startup registry

- **Current-user install:** `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` → `ClipboardVault` = `"{app}\Clipber.exe"`
- **All-users install:** `HKLM\Software\Microsoft\Windows\CurrentVersion\Run` → `ClipboardVault` = `"{app}\Clipber.exe"`

Uninstall removes the Run value written for that install mode.

**Settings sync note:** In-app Settings only reads/writes **HKCU**. After an all-users install with machine startup (HKLM), the Settings checkbox may not reflect machine startup. Acceptable for v1; document in installer About/README snippet. Prefer documenting; do not rewrite Settings in this feature unless needed for a clear bug.

### Uninstall

- Removes app files, Start Menu folder, optional Desktop shortcut, Run key entry for the install mode
- Does **not** delete `%AppData%\ClipboardVault` (or similar) vault DB / user data
- AppId (Inno): stable GUID so upgrades replace the same uninstall entry — use `{A7C3E9F1-4B2D-4E8A-9C1F-6D5E8A2B3C4D}`

### Upgrade

- Same `AppId`; Inno replaces previous version in the chosen directory
- Close running Clipber before overwrite (`CloseApplications=yes` / `RestartApplications=no`)

## Build script requirements

`installer/build-installer.ps1` must:

1. Resolve repo root from script location
2. Read `<Version>` from `Clipber.csproj` (fail if missing)
3. `dotnet publish Clipber.csproj -c Release -r win-x64 --self-contained true -o publish/win-x64 /p:PublishSingleFile=false /p:IncludeNativeLibrariesForSelfExtract=true`
4. Locate `ISCC.exe` from common install paths or `PATH`; fail with install hint if missing
5. Compile `installer/Clipber.iss` with `/DMyAppVersion=<version>` and output to `dist/`
6. Print full path to the produced Setup.exe

## Error handling

- Missing Inno Setup → script exits non-zero with message pointing to https://jrsoftware.org/isinfo.php
- Publish failure → do not invoke ISCC
- Unsigned binary → expected SmartScreen warning on download; no mitigation in v1

## Testing / verification

Automated tests for an Inno script are limited. Verification:

1. Script dry-run: `build-installer.ps1` succeeds and produces `dist/Clipber-Setup-<version>.exe`
2. Manual smoke (document in plan): per-user install, Start Menu launch, startup Run key present, Settings LaunchOnStartup checked (HKCU case), uninstall leaves vault data, all-users install requires elevation

## Future (out of scope)

- Portable zip (reuse `publish/win-x64`)
- MSIX
- Authenticode signing hooks in the build script
- Align Settings Run key name from `ClipboardVault` → `Clipber`
