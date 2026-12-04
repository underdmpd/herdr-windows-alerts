<#
.SYNOPSIS
  Compile HerdrNotifier.exe locally using Windows' built-in .NET Framework csc.exe and register HKCU protocol/AUMID.
#>
param(
  [string]$AppHome = (Join-Path $env:USERPROFILE ".config\herdr-app")
)

$ErrorActionPreference = "Stop"
$ModDir = Join-Path $AppHome "mods\win-alerts"
$SrcFile = Join-Path $ModDir "src\HerdrNotifier.cs"
$BinDir = Join-Path $ModDir "bin"
$OutExe = Join-Path $BinDir "HerdrNotifier.exe"
$Csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$NetDir = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$WinMd = "C:\Windows\System32\WinMetadata"

if (-not (Test-Path $Csc)) { throw "Built-in .NET csc.exe not found at $Csc" }
if (-not (Test-Path $SrcFile)) { throw "Source file not found: $SrcFile" }
New-Item -ItemType Directory -Force -Path $BinDir | Out-Null

# Stop any floating popup instance before replacing exe
Get-Process HerdrNotifier -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue

& $Csc `
  /nologo /optimize+ /utf8output /codepage:65001 /target:winexe `
  "/r:$NetDir\System.Runtime.dll" `
  "/r:$NetDir\System.Runtime.WindowsRuntime.dll" `
  "/r:$NetDir\System.Web.Extensions.dll" `
  "/r:$NetDir\System.Windows.Forms.dll" `
  "/r:$NetDir\System.Drawing.dll" `
  "/r:$WinMd\Windows.UI.winmd" `
  "/r:$WinMd\Windows.Data.winmd" `
  "/r:$WinMd\Windows.Foundation.winmd" `
  "/out:$OutExe" `
  "$SrcFile"

if ($LASTEXITCODE -ne 0) { throw "csc.exe compilation failed with exit code $LASTEXITCODE" }

& $OutExe register
if ($LASTEXITCODE -ne 0) { throw "HerdrNotifier.exe register failed with exit code $LASTEXITCODE" }

Write-Host "  [ok] Built $OutExe and registered herdr-alert:// + Herdr.Desktop.Alerts" -ForegroundColor Green
