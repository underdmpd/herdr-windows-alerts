# Recipe: Herdr Windows Alerts

Machine- and human-readable specification for installing `herdr-windows-alerts` into Herdr Desktop (`0.1.20+` Sheet UI, also supports `0.1.18`) on Windows 11.

## Requirements

- Windows 10/11 with built-in `.NET Framework 4` (`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`) and WinRT metadata (`C:\Windows\System32\WinMetadata\Windows.{UI,Data,Foundation}.winmd`).
- No admin rights needed (registers protocol and AUMID under `HKCU\Software\Classes`).

## Installation Steps

1. **Copy mods** into `%USERPROFILE%\.config\herdr-app\mods\` (`mod.json` first for each mod):
   - `mods/win-alerts/` (`v1.4.0`, event-driven watcher + `src/HerdrNotifier.cs`)
   - `mods/toast-alerts/` (`cloned_from: toast 0.1.20`)
   - `mods/sheet-tabs-alerts/` (`cloned_from: sheet-tabs 0.1.20`, for `0.1.20+` Sheet UI)
   - `mods/workspace-status-pm/` (optional, for legacy `0.1.18` layouts)
2. **Compile `HerdrNotifier.exe`** locally:
   ```powershell
   .\build.ps1
   ```
   (Compiles `mods/win-alerts/src/HerdrNotifier.cs` with `/utf8output /codepage:65001` into `mods/win-alerts/bin/HerdrNotifier.exe` and runs `HerdrNotifier.exe register`.)
3. **Merge into personal layout** (`layouts/workspace.json`, cloned from `main`):
   - Add `{ "id": "win-alerts", "content": { "mod": "win-alerts" }, "edge": "bottom", "align": "end" }` to root `"floating"` array.
   - Set root `"toast": "toast-alerts"`.
   - On `0.1.20+` Sheet UI: replace `"content": { "mod": "sheet-tabs" }` → `"sheet-tabs-alerts"`.
   - On `0.1.18` legacy layouts: replace `"content": { "mod": "workspace-status" }` → `"workspace-status-pm"`.
4. **Verify**:
   - `herdr-app status` returns `"errors": []` and lists `"win-alerts"` in `"floats"`.
   - `herdr-app do win-alerts.test` displays a clickable notification that focuses Herdr and jumps to the target tab.
