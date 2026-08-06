# Clipber installer

Builds a self-contained Windows Setup.exe with [Inno Setup 6](https://jrsoftware.org/isinfo.php).

## Prerequisites

- .NET 8 SDK
- Inno Setup 6 (`ISCC.exe`)

## Build

```powershell
pwsh -File installer/build-installer.ps1
```

Output: `dist/Clipber-Setup-<version>.exe` (version from `Clipber.csproj`).

## Smoke test checklist

1. Run Setup as current user (default) — no UAC
2. Confirm Start Menu → Clipber launches the tray app
3. With “Launch at Windows startup” checked: `HKCU\...\Run\ClipboardVault` points at installed `Clipber.exe`
4. Settings → Launch at Windows startup appears checked (per-user install)
5. Uninstall via Apps & Features — app gone; vault DB under AppData remains
6. Optional: all-users install elevates; startup value under `HKLM\...\Run\ClipboardVault`

## Known limitation (v1)

Settings → **Launch at Windows startup** only reads/writes `HKCU\...\Run`. After an all-users install that registered machine startup under `HKLM`, the Settings checkbox may not reflect that machine startup entry. Acceptable for v1; per-user installs are unaffected.
