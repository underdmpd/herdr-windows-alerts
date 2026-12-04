<#
.SYNOPSIS
  Install herdr-windows-alerts (win-alerts, toast-alerts, sheet-tabs-alerts, workspace-status-pm) and build HerdrNotifier.exe on Windows 11.
  Supports both Herdr 0.1.20+ Sheet UI (`sheet-tabs`) and legacy 0.1.18 (`workspace-status`) layouts without overwriting other installed mods.
#>
param(
  [string]$AppHome = (Join-Path $env:USERPROFILE ".config\herdr-app"),
  [string]$LayoutName = "workspace",
  [switch]$NoTest
)

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$ModsDst = Join-Path $AppHome "mods"
$LayoutsDir = Join-Path $AppHome "layouts"
$LayoutFile = Join-Path $LayoutsDir "$LayoutName.json"
$HerdrExe = Join-Path $env:LOCALAPPDATA "Programs\herdr-app\herdr-app.exe"

if (-not (Test-Path $AppHome)) {
  throw "Herdr config directory not found: $AppHome. Launch Herdr Desktop once first."
}

function Copy-ModSafely([string]$Name) {
  $src = Join-Path $RepoRoot "mods\$Name"
  $dst = Join-Path $ModsDst $Name
  New-Item -ItemType Directory -Force -Path $dst | Out-Null
  Copy-Item (Join-Path $src "mod.json") (Join-Path $dst "mod.json") -Force
  Get-ChildItem $src -Recurse | Where-Object { $_.FullName -ne (Join-Path $src "mod.json") } | ForEach-Object {
    $rel = $_.FullName.Substring($src.Length + 1)
    $target = Join-Path $dst $rel
    if ($_.PSIsContainer) {
      New-Item -ItemType Directory -Force -Path $target | Out-Null
    } else {
      New-Item -ItemType Directory -Force -Path (Split-Path -Parent $target) | Out-Null
      Copy-Item $_.FullName $target -Force
    }
  }
  Write-Host "  [ok] Installed mod: $Name" -ForegroundColor Green
}

Write-Host "Installing herdr-windows-alerts into $AppHome ..." -ForegroundColor Cyan
foreach ($m in @("win-alerts", "toast-alerts", "sheet-tabs-alerts", "workspace-status-pm")) {
  Copy-ModSafely $m
}

# Compile HerdrNotifier.exe locally and register HKCU protocol/AUMID
& (Join-Path $RepoRoot "build.ps1") -AppHome $AppHome

if (-not (Test-Path $LayoutFile)) {
  $mainLayout = Join-Path $LayoutsDir "main.json"
  if (-not (Test-Path $mainLayout)) { throw "Shipped layout not found: $mainLayout" }
  $rawMain = [System.IO.File]::ReadAllText($mainLayout, [System.Text.Encoding]::UTF8)
  $objMain = $rawMain | ConvertFrom-Json
  if ($objMain.PSObject.Properties['title']) { $objMain.title = "Workspace" } else { $objMain | Add-Member -NotePropertyName 'title' -NotePropertyValue "Workspace" }
  [System.IO.File]::WriteAllText($LayoutFile, ($objMain | ConvertTo-Json -Depth 40) + "`n", (New-Object System.Text.UTF8Encoding($false)))
  Write-Host "  [ok] Created personal layout: $LayoutFile" -ForegroundColor Green
}

$rawLayout = [System.IO.File]::ReadAllText($LayoutFile, [System.Text.Encoding]::UTF8)
$layoutObj = $rawLayout | ConvertFrom-Json

function Patch-Tree($node) {
  if ($null -eq $node) { return }
  if ($node.PSObject.Properties['content'] -and $null -ne $node.content -and $node.content.PSObject.Properties['mod']) {
    if ($node.content.mod -eq "sheet-tabs") {
      $node.content.mod = "sheet-tabs-alerts"
    } elseif ($node.content.mod -eq "workspace-status") {
      $node.content.mod = "workspace-status-pm"
    }
  }
  if ($node.PSObject.Properties['children'] -and $null -ne $node.children) {
    foreach ($ch in $node.children) { Patch-Tree $ch }
  }
}
Patch-Tree $layoutObj

if ($layoutObj.PSObject.Properties['toast']) {
  $layoutObj.toast = "toast-alerts"
} else {
  $layoutObj | Add-Member -NotePropertyName 'toast' -NotePropertyValue "toast-alerts"
}

if (-not $layoutObj.PSObject.Properties['floating']) {
  $layoutObj | Add-Member -NotePropertyName 'floating' -NotePropertyValue @()
}
$floats = @($layoutObj.floating | Where-Object { $_.id -ne "win-alerts" })
$floats += [PSCustomObject]@{
  id      = "win-alerts"
  content = [PSCustomObject]@{ mod = "win-alerts" }
  edge    = "bottom"
  align   = "end"
}
$layoutObj.floating = $floats

[System.IO.File]::WriteAllText($LayoutFile, ($layoutObj | ConvertTo-Json -Depth 40) + "`n", (New-Object System.Text.UTF8Encoding($false)))
Write-Host "  [ok] Updated layout: $LayoutFile" -ForegroundColor Green

if (Test-Path $HerdrExe) {
  & $HerdrExe do layout.switch --name $LayoutName | Out-Null
  Write-Host "  [ok] Switched Herdr to layout '$LayoutName'" -ForegroundColor Green
  if (-not $NoTest) {
    Start-Sleep -Milliseconds 600
    & $HerdrExe do win-alerts.test | Out-Null
    Write-Host "  [ok] Sent a live Windows 11 test notification!" -ForegroundColor Green
  }
}

Write-Host "`nDone! Use the top-right tab bar pills (0.1.20+ Sheet UI) or bottom status bar pills (0.1.18) to toggle alert mode & sound anytime." -ForegroundColor Cyan
