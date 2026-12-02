# Herdr Windows Alerts — Native Windows 11 Task Notifications with Click-to-Focus

> Native Windows 11 desktop notifications for **[Herdr Desktop](https://herdr.dev)** (`0.1.18+`) when a coding agent finishes a task (`done`) or needs your confirmation (`blocked`) — even while Herdr is minimized or behind other windows. **Click the notification to restore Herdr to the foreground and jump straight to that agent's exact Space, Tab, and Pane.**
>
> 为 **Herdr Desktop（Windows 11）** 打造的原生桌面任务完成/确认弹窗提醒：即使 Herdr 最小化或在后台运行，Agent 一完成任务或需要确认立即在桌面右下角弹出通知，**点击弹窗直接把 Herdr 弹回最前并精准切到对应 Tab**，支持勿扰模式自动浮窗兜底与 3 态弹窗/音效一键切换。

## Features / 核心特性

- **Click-to-Focus Exact Tab & Agent (Immediate or Later in Notification Center)**
  - Registers a user-level (`HKCU`, no admin privileges required) `herdr-alert://` URI protocol handler and clean `Herdr.Desktop.Alerts` AppUserModelID.
  - Clicking a popup card or a Windows 11 Notification Center item calls `herdr-app.exe do agent.focus` (with `pane.focus` / `tab.select` fallback), un-minimizes Herdr, and brings it to the foreground.
- **Works Even When Windows 11 Do Not Disturb / Focus Assist Is ON**
  - Detects live Windows 11 Quiet Hours / Do Not Disturb state (`WNF_SHEL_QUIETHOURS_ACTIVE_PROFILE_CHANGED`).
  - Always logs notifications to Windows 11 Notification Center, and automatically displays a **DPI-scaled, non-focus-stealing (`WS_EX_NOACTIVATE`) bottom-right dark desktop card** whenever Windows DND would silently hide system toast banners.
- **Rich Message Extraction (English & Chinese / CJK)**
  - Reads the agent's recent terminal output (`hc read <addr> --lines 80`) to show the agent name, Space/Tab location, and the agent's last question (`?` / `？`) or reply snippet.
  - Stays quiet while you are actively looking at that tab, ignores sub-agents (`parent` set), and never spams pre-existing tasks on startup.
- **3-Mode Switch & Synchronized Audio (Zero Double Chimes, Zero Delay)**
  - One-click pills on the bottom status bar (`workspace-status-pm`) + Command Palette (`Ctrl+P` → `Alerts:`):
    1. **`弹窗: Windows桌面` (`windows`, default)**: Windows desktop popup + synchronized native Windows notification sound (`Windows Notify System Generic.wav` / `Windows Notify Messaging.wav`); suppresses duplicate in-app agent toasts (`toast-alerts`) and auto-turns off Herdr's built-in sound.
    2. **`弹窗: 智能` (`smart`)**: Herdr in-app toast + Herdr built-in sound when Herdr is in the foreground; Windows desktop popup + Windows native sound when Herdr is minimized or behind other apps.
    3. **`弹窗: 软件内` (`inapp`)**: Herdr's native in-app toast + built-in sound only.
  - Dedicated **`音效: 开 / 静`** master mute toggle on the status bar.
- **Zero External Build Dependencies**
  - `HerdrNotifier.exe` (~25 KB WinExe, zero console flash) compiles locally during `install.ps1` using Windows' built-in `.NET Framework 4 csc.exe` — no SDK or Visual Studio required!

## Quick Install (Windows 11 PowerShell)

```powershell
git clone https://github.com/underdmpd/herdr-windows-alerts.git
cd herdr-windows-alerts
.\install.ps1
```

What `install.ps1` does automatically:
1. Copies `win-alerts`, `toast-alerts`, and `workspace-status-pm` into `%USERPROFILE%\.config\herdr-app\mods\`.
2. Compiles `mods/win-alerts/src/HerdrNotifier.cs` locally into `bin/HerdrNotifier.exe` using Windows' built-in `csc.exe`.
3. Registers `HKCU\Software\Classes\herdr-alert` and `HKCU\Software\Classes\AppUserModelId\Herdr.Desktop.Alerts` (user-level, no UAC prompt).
4. Incrementally merges `win-alerts` (root `floating`), `"toast": "toast-alerts"`, and `workspace-status-pm` into your personal layout (`layouts/workspace.json`) without overwriting other mods.
5. Sends a live test notification so you can click it right away!

To test anytime inside Herdr: press `Ctrl+P` → **`Windows Alerts: Send test notification`**, or run:

```powershell
herdr-app do win-alerts.test
```

To uninstall cleanly (including removing the `HKCU` URI protocol & AUMID registry keys and restoring Herdr's built-in sound):

```powershell
.\uninstall.ps1
```

## Configuration (`mods/win-alerts/mod.json` → `settings`)

```json
{
  "mode": "windows",
  "alerts": { "blocked": true, "done": true },
  "sound": true,
  "popup": "auto",
  "durationMs": 9000
}
```

- `mode`: `"windows"` | `"smart"` | `"inapp"` (overridden & persisted whenever you click the status bar pill)
- `popup`: `"auto"` (show desktop card when Windows DND is active) | `"always"` (always show desktop card) | `"off"` (Windows Notification Center only)
- `durationMs`: Auto-dismiss duration in ms for the desktop card (pauses while hovered)

## Included Mods

| Mod | Role |
|---|---|
| `mods/win-alerts` | Invisible root `floating` watcher + 3-mode & audio synchronizer + native C# `src/HerdrNotifier.cs` |
| `mods/toast-alerts` | Thin adapter (`cloned_from: toast 0.1.18`) suppressing duplicate in-app `agent.focus` toasts per active mode while keeping errors/saves/login notices visible |
| `mods/workspace-status-pm` | Thin adapter (`cloned_from: workspace-status 0.1.18`) adding bottom status bar mode & sound toggle pills |

## Manual / AI Agent Install

See **[RECIPE.md](./RECIPE.md)** for the complete machine-readable build & layout merge recipe.

## Companion Herdr Mods

All three repositories share the same non-destructive `workspace.json` merge protocol and work great independently or together:

- **[herdr-markdown-editor](https://github.com/underdmpd/herdr-markdown-editor)** — Built-in file editor, Markdown preview & `Ctrl+Click` terminal file paths
- **[herdr-pane-manager](https://github.com/underdmpd/herdr-pane-manager)** — 100% lossless cross-tab & cross-space pane drag-and-drop workbench (`Ctrl+Shift+M`)
- **[herdr-windows-alerts](https://github.com/underdmpd/herdr-windows-alerts)** — Native Windows 11 task completion/approval desktop popups with click-to-focus & audio sync *(this repo)*

## License

MIT
