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

if (Test-Path $PublishDir) {
  Write-Host "Removing existing publish output: $PublishDir"
  Remove-Item -Recurse -Force $PublishDir
}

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
