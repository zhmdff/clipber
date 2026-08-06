# Windows Installer (Inno Setup) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Produce an unsigned self-contained `Clipber-Setup-<version>.exe` via Inno Setup so users can install Clipber with install-mode choice, shortcuts, startup option, and uninstall.

**Architecture:** Add `<Version>` to `Clipber.csproj`, publish self-contained win-x64 to `publish/win-x64`, wrap with `installer/Clipber.iss`, drive both from `installer/build-installer.ps1`. Ignore `publish/` and `dist/` in git.

**Tech Stack:** .NET 8 (`dotnet publish`), Inno Setup 6 (`ISCC.exe`), PowerShell

**Spec:** `docs/superpowers/specs/2026-08-06-windows-installer-design.md`

## Global Constraints

- Classic Setup.exe only — no MSIX, portable zip, or signing in this plan
- Self-contained `win-x64` folder publish (`PublishSingleFile=false`)
- Default install: current user → `{localappdata}\Programs\Clipber`; optional all-users → `{autopf}\Clipber`
- Startup Run value name must be exactly `ClipboardVault` (matches `SettingsViewModel`)
- HKCU Run for per-user install; HKLM Run for all-users install
- Do not delete user vault data on uninstall
- Inno `AppId`: `{A7C3E9F1-4B2D-4E8A-9C1F-6D5E8A2B3C4D}`
- Output: `dist/Clipber-Setup-<version>.exe`
- Project root: `c:\Projects\Windows\Clipber` (or worktree equivalent)

---

## File map

| File | Responsibility |
|------|----------------|
| `Clipber.csproj` | Add `<Version>1.0.0</Version>` (and matching file/assembly versions) |
| `.gitignore` | Ignore `dist/` (keep `publish/`; already ignored) |
| `installer/Clipber.iss` | Inno wizard, files, shortcuts, registry, uninstall |
| `installer/build-installer.ps1` | Publish + ISCC compile |
| `installer/README.md` | How to build and smoke-test the installer |

---

### Task 1: Version + gitignore + build script scaffold

**Files:**
- Modify: `Clipber.csproj`
- Modify: `.gitignore`
- Create: `installer/build-installer.ps1` (publish + ISCC stub that fails if `.iss` missing — Task 2 adds `.iss`)
- Create: `installer/README.md`

**Interfaces:**
- Consumes: none
- Produces: csproj `Version=1.0.0`; script that reads Version, publishes to `publish/win-x64`, invokes ISCC with `/DMyAppVersion=...`

- [ ] **Step 1: Add Version to Clipber.csproj**

Inside the main `<PropertyGroup>`, add:

```xml
<Version>1.0.0</Version>
<AssemblyVersion>1.0.0.0</AssemblyVersion>
<FileVersion>1.0.0.0</FileVersion>
```

- [ ] **Step 2: Update .gitignore**

Ensure these lines exist (keep existing `bin/`, `obj/`, `publish/`):

```
dist/
```

- [ ] **Step 3: Create installer/build-installer.ps1**

```powershell
#Requires -Version 5.1
$ErrorActionPreference = 'Stop'

$RepoRoot = Resolve-Path (Join-Path $PSScriptRoot '..')
$Csproj = Join-Path $RepoRoot 'Clipber.csproj'
$Iss = Join-Path $PSScriptRoot 'Clipber.iss'
$PublishDir = Join-Path $RepoRoot 'publish\win-x64'
$DistDir = Join-Path $RepoRoot 'dist'

if (-not (Test-Path $Csproj)) { throw "Clipber.csproj not found at $Csproj" }
if (-not (Test-Path $Iss)) { throw "Clipber.iss not found at $Iss — create it before building." }

[xml]$proj = Get-Content $Csproj
$versionNode = Select-Xml -Xml $proj -XPath "//Version" | Select-Object -First 1
if (-not $versionNode) { throw "No <Version> element in Clipber.csproj" }
$Version = $versionNode.Node.InnerText.Trim()
if ([string]::IsNullOrWhiteSpace($Version)) { throw "Empty <Version> in Clipber.csproj" }

Write-Host "Building Clipber $Version (self-contained win-x64)..."
dotnet publish $Csproj `
  -c Release `
  -r win-x64 `
  --self-contained true `
  -o $PublishDir `
  /p:PublishSingleFile=false `
  /p:IncludeNativeLibrariesForSelfExtract=true
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

$exe = Join-Path $PublishDir 'Clipber.exe'
if (-not (Test-Path $exe)) { throw "Publish succeeded but Clipber.exe missing at $exe" }

function Find-ISCC {
  $candidates = @(
    (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
    (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe'),
    'ISCC.exe'
  )
  foreach ($c in $candidates) {
    if ($c -eq 'ISCC.exe') {
      $cmd = Get-Command ISCC.exe -ErrorAction SilentlyContinue
      if ($cmd) { return $cmd.Source }
    } elseif (Test-Path $c) {
      return $c
    }
  }
  return $null
}

$iscc = Find-ISCC
if (-not $iscc) {
  throw @"
Inno Setup 6 compiler (ISCC.exe) not found.
Install from https://jrsoftware.org/isinfo.php then re-run this script.
"@
}

New-Item -ItemType Directory -Force -Path $DistDir | Out-Null
$setupName = "Clipber-Setup-$Version.exe"
$setupPath = Join-Path $DistDir $setupName

Write-Host "Compiling installer with $iscc ..."
& $iscc `
  "/DMyAppVersion=$Version" `
  "/O$DistDir" `
  "/F$([System.IO.Path]::GetFileNameWithoutExtension($setupName))" `
  $Iss
if ($LASTEXITCODE -ne 0) { throw "ISCC failed with exit code $LASTEXITCODE" }
if (-not (Test-Path $setupPath)) { throw "ISCC finished but setup not found at $setupPath" }

Write-Host "Installer ready: $setupPath"
```

- [ ] **Step 4: Create installer/README.md**

```markdown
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
```

- [ ] **Step 5: Verify script fails cleanly without Clipber.iss**

```powershell
pwsh -File installer/build-installer.ps1
```

Expected: non-zero exit, message that `Clipber.iss` is missing.

- [ ] **Step 6: Commit**

```bash
git add Clipber.csproj .gitignore installer/build-installer.ps1 installer/README.md docs/superpowers/specs/2026-08-06-windows-installer-design.md docs/superpowers/plans/2026-08-06-windows-installer.md
git commit -m "$(cat <<'EOF'
chore: add installer build scaffold and version

EOF
)"
```

(On Windows PowerShell without bash HEREDOC, use: `git commit -m "chore: add installer build scaffold and version"`.)

---

### Task 2: Inno Setup script (Clipber.iss)

**Files:**
- Create: `installer/Clipber.iss`

**Interfaces:**
- Consumes: `MyAppVersion` define from ISCC `/D`; publish tree at `..\publish\win-x64\*`
- Produces: compilable script matching Global Constraints

- [ ] **Step 1: Create installer/Clipber.iss**

```iss
; Clipber — Inno Setup 6 script
#ifndef MyAppVersion
  #define MyAppVersion "0.0.0"
#endif

#define MyAppName "Clipber"
#define MyAppExeName "Clipber.exe"
#define MyAppPublisher "Clipber"
#define MyAppURL "https://github.com/local/Clipber"
#define MyAppId "{{A7C3E9F1-4B2D-4E8A-9C1F-6D5E8A2B3C4D}"
#define MyStartupValueName "ClipboardVault"

[Setup]
AppId={#MyAppId}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
DefaultDirName={localappdata}\Programs\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputDir=..\dist
OutputBaseFilename=Clipber-Setup-{#MyAppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\{#MyAppExeName}
CloseApplications=yes
RestartApplications=no
SetupLogging=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a &Desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked
Name: "startup"; Description: "Launch {#MyAppName} at Windows &startup"; GroupDescription: "Startup:"; Flags: checkedonce
Name: "launchafter"; Description: "Launch {#MyAppName} after installation"; GroupDescription: "After install:"; Flags: checkedonce

[Files]
Source: "..\publish\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\Uninstall {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Registry]
; Per-user install → HKCU
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; \
    ValueType: string; ValueName: "{#MyStartupValueName}"; ValueData: """{app}\{#MyAppExeName}"""; \
    Flags: uninsdeletevalue; Tasks: startup; Check: not IsAdminInstallMode
; All-users install → HKLM
Root: HKLM; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; \
    ValueType: string; ValueName: "{#MyStartupValueName}"; ValueData: """{app}\{#MyAppExeName}"""; \
    Flags: uninsdeletevalue; Tasks: startup; Check: IsAdminInstallMode

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Launch {#MyAppName}"; \
    Flags: nowait postinstall skipifsilent; Tasks: launchafter

[Code]
function InitializeWizard: Boolean;
begin
  Result := True;
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  { Keep default dir in sync when user picks install mode on Privileges page }
  if CurPageID = wpSelectDir then
  begin
    if IsAdminInstallMode then
      WizardForm.DirEdit.Text := ExpandConstant('{autopf}\{#MyAppName}')
    else
      WizardForm.DirEdit.Text := ExpandConstant('{localappdata}\Programs\{#MyAppName}');
  end;
end;
```

Notes for implementer:
- `PrivilegesRequired=lowest` + `PrivilegesRequiredOverridesAllowed=dialog` enables the install-mode choice (current user vs all users).
- Do **not** add `[Dirs]` that wipe AppData vault paths.
- Icon source is the published `Clipber.exe` (has embedded `Assets\tray-icon.ico`).

- [ ] **Step 2: Sanity-check ISS defines**

Confirm `MyStartupValueName` is `ClipboardVault` and `AppId` matches the Global Constraints GUID.

- [ ] **Step 3: Commit**

```bash
git add installer/Clipber.iss
git commit -m "feat: add Inno Setup script for Clipber"
```

---

### Task 3: End-to-end installer build verification

**Files:**
- Verify only (no required source changes unless build fails)
- Optional fix: adjust paths in `.iss` / script if ISCC output name mismatches

**Interfaces:**
- Consumes: Task 1 script + Task 2 `.iss` + publish output
- Produces: `dist/Clipber-Setup-1.0.0.exe`

- [ ] **Step 1: Run the build**

```powershell
cd <repo-root>
pwsh -File installer/build-installer.ps1
```

Expected:
- `dotnet publish` succeeds
- `publish\win-x64\Clipber.exe` exists
- ISCC succeeds
- `dist\Clipber-Setup-1.0.0.exe` exists and size is > 20 MB (self-contained)

- [ ] **Step 2: Verify publish is not single-file**

```powershell
(Get-ChildItem publish\win-x64 -File | Measure-Object).Count
```

Expected: multiple files (not only one huge exe).

- [ ] **Step 3: Record manual smoke results in commit message body or installer/README** (run install smoke if environment allows; if UI install cannot run in agent, document that automated verification stopped at Setup.exe production and list the README checklist as remaining human smoke).

Minimum automated gate for DONE: Setup.exe produced successfully.

- [ ] **Step 4: Commit any path/script fixes required to make the build pass**

If no code changes were needed:

```bash
git status
```

Do not create an empty commit. If fixes were made, commit them:

```bash
git add installer/
git commit -m "fix: correct installer build paths for ISCC output"
```

---

## Plan self-review

| Spec requirement | Task |
|------------------|------|
| Setup.exe via Inno | 2, 3 |
| Self-contained win-x64 folder publish | 1, 3 |
| Current user default + all-users option | 2 (`PrivilegesRequiredOverridesAllowed=dialog`) |
| Custom path | 2 (default SelectDir page) |
| Start Menu + Desktop optional + startup + launch after | 2 `[Tasks]`/`[Icons]`/`[Registry]`/`[Run]` |
| Run value `ClipboardVault` | 2 |
| HKCU vs HKLM by mode | 2 |
| Uninstall keeps vault data | 2 (no AppData delete) |
| Version from csproj | 1 |
| `build-installer.ps1` | 1 |
| gitignore `dist/` | 1 |
| No signing / MSIX / portable | honored (omitted) |
