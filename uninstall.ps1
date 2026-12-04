<#
.SYNOPSIS
  Uninstall herdr-windows-alerts, remove HKCU protocol/AUMID keys, and restore native Herdr toast & sound.
#>
param(
  [string]$AppHome = (Join-Path $env:USERPROFILE ".config\herdr-app"),
  [string]$LayoutName = "workspace"
)

$ErrorActionPreference = "Stop"
$LayoutFile = Join-Path $AppHome "layouts\$LayoutName.json"

Get-Process HerdrNotifier -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue

if (Test-Path $LayoutFile) {
  $raw = [System.IO.File]::ReadAllText($LayoutFile, [System.Text.Encoding]::UTF8)
  $obj = $raw | ConvertFrom-Json
  function Restore-Tree($node) {
    if ($null -eq $node) { return }
    if ($node.PSObject.Properties['content'] -and $null -ne $node.content -and $node.content.PSObject.Properties['mod']) {
      if ($node.content.mod -eq "sheet-tabs-alerts") { $node.content.mod = "sheet-tabs" }
      if ($node.content.mod -eq "workspace-status-pm") { $node.content.mod = "workspace-status" }
    }
    if ($node.PSObject.Properties['children'] -and $null -ne $node.children) {
      foreach ($ch in $node.children) { Restore-Tree $ch }
    }
  }
  Restore-Tree $obj
  if ($obj.PSObject.Properties['toast'] -and $obj.toast -eq "toast-alerts") {
    $obj.PSObject.Properties.Remove('toast')
  }
  if ($obj.PSObject.Properties['floating']) {
    $obj.floating = @($obj.floating | Where-Object { $_.id -ne "win-alerts" })
  }
  [System.IO.File]::WriteAllText($LayoutFile, ($obj | ConvertTo-Json -Depth 40) + "`n", (New-Object System.Text.UTF8Encoding($false)))
  Write-Host "  [ok] Reverted layout references in $LayoutFile" -ForegroundColor Green
}

# Re-enable Herdr built-in sound if settings.json exists
$settingsFile = Join-Path $AppHome "settings.json"
if (Test-Path $settingsFile) {
  try {
    $sObj = ([System.IO.File]::ReadAllText($settingsFile, [System.Text.Encoding]::UTF8)) | ConvertFrom-Json
    if ($sObj.PSObject.Properties['sounds'] -and $null -ne $sObj.sounds) {
      $sObj.sounds.enabled = $true
      [System.IO.File]::WriteAllText($settingsFile, ($sObj | ConvertTo-Json -Depth 20) + "`n", (New-Object System.Text.UTF8Encoding($false)))
      Write-Host "  [ok] Restored Herdr built-in sound in settings.json" -ForegroundColor Green
    }
  } catch {}
}

foreach ($regKey in @("HKCU:\Software\Classes\herdr-alert", "HKCU:\Software\Classes\AppUserModelId\Herdr.Desktop.Alerts")) {
  if (Test-Path $regKey) {
    Remove-Item $regKey -Recurse -Force
    Write-Host "  [ok] Removed registry key: $regKey" -ForegroundColor Green
  }
}

foreach ($m in @("win-alerts", "toast-alerts", "sheet-tabs-alerts", "workspace-status-pm")) {
  $dir = Join-Path $AppHome "mods\$m"
  if (Test-Path $dir) {
    Remove-Item $dir -Recurse -Force
    Write-Host "  [ok] Removed mod: $m" -ForegroundColor Green
  }
}

Write-Host "`nUninstalled herdr-windows-alerts cleanly." -ForegroundColor Cyan
