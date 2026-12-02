<div align="center">

# Herdr Windows Alerts — Native Windows 11 Task Popups with Click-to-Focus

**Get instant Windows 11 desktop notifications the moment a coding agent finishes (`done`) or needs approval (`blocked`) in [Herdr Desktop](https://herdr.dev) — even when Herdr is minimized, behind another window, or Windows Do Not Disturb is active. Click the notification to pop Herdr to the front and jump directly to that agent's exact Tab.**

**为 Windows 11 Herdr Desktop 打造的原生桌面任务完成/确认提醒插件：即使 Herdr 最小化或在后台运行，Agent 一完成或等待确认立刻在右下角弹窗，点击通知一键恢复 Herdr 并直达对应 Tab；支持勿扰模式自动浮窗兜底与 3 态弹窗/音效同步切换。**

[![Herdr Desktop](https://img.shields.io/badge/Herdr_Desktop-0.1.18+-5b8def?style=flat-square)](https://herdr.dev)
[![Platform](https://img.shields.io/badge/Platform-Windows_10_%2F_11-0078d4?style=flat-square)](#install--一键安装)
[![Zero Dependencies](https://img.shields.io/badge/Build-Zero_SDK_Needed_(Built--in_csc.exe)-3fae6a?style=flat-square)](#how-it-works--原理解析)
[![No Admin](https://img.shields.io/badge/Privileges-No_Admin_Required_(HKCU)-8b7cf6?style=flat-square)](#install--一键安装)
[![License: MIT](https://img.shields.io/badge/License-MIT-e3814f?style=flat-square)](./LICENSE)

<br/>

![Herdr Windows Alerts Preview](./preview.png)

</div>

---

## Why Install This? / 解决什么痛点？

By default, Herdr Desktop only shows notifications **inside the Herdr window**. If you minimize Herdr or switch to Chrome / VS Code / Slack while Claude Code, Codex, or Antigravity works in the background, you won't see when a task finishes or blocks waiting for confirmation — and clicking a generic notification won't take you to the right Tab.

**`herdr-windows-alerts`** turns Herdr into a first-class Windows 11 desktop citizen:

| Pain Point | How `herdr-windows-alerts` Solves It |
|---|---|
| Miss agent completions when Herdr is minimized or covered | Polls agent states every 500ms even while minimized; pops a desktop alert with the agent's **last question or reply snippet** (`hc read --lines 80`, English & CJK) |
| Clicking notification doesn't open the right Tab | Registers `herdr-alert://` (user-level `HKCU`, no admin): clicking **restores Herdr from minimized, brings it to the foreground, and jumps directly to that agent's Space, Tab & Pane** |
| Windows 11 **Do Not Disturb / Focus Assist** silently hides Toast banners | Detects live Windows Quiet Hours (`WNF_SHEL_QUIETHOURS_ACTIVE_PROFILE_CHANGED`) and automatically displays a **DPI-scaled, non-focus-stealing (`WS_EX_NOACTIVATE`) bottom-right card** while still recording the toast in Notification Center |
| Duplicate popups & out-of-sync double chimes (in-app + Windows) | Includes **`toast-alerts`** + bottom status bar **3-Mode Switch (`Windows桌面` / `智能` / `软件内`)** and **`音效: 开 / 静`** — automatically syncs `settings.json` so Windows popups play native Windows sounds at 0ms sync and never double-chime |

---

## Install / 一键安装 (Windows 11)

### Option 1: Windows PowerShell (30 Seconds, Zero External Dependencies)

```powershell
git clone https://github.com/underdmpd/herdr-windows-alerts.git
cd herdr-windows-alerts
.\install.ps1
```

What `install.ps1` does automatically (no UAC / no admin rights / no Visual Studio or .NET SDK needed):
1. Installs `win-alerts`, `toast-alerts`, and `workspace-status-pm` into `%USERPROFILE%\.config\herdr-app\mods\`.
2. Compiles `mods/win-alerts/src/HerdrNotifier.cs` locally (~25 KB WinExe, zero console flash) using Windows' built-in `.NET Framework 4 csc.exe`.
3. Registers `HKCU\Software\Classes\herdr-alert` (click-to-focus URI handler) and `HKCU\Software\Classes\AppUserModelId\Herdr.Desktop.Alerts` (clean Notification Center app identity with Herdr's icon).
4. Incrementally merges into your personal layout (`layouts/workspace.json`) without overwriting other mods.
5. Sends a **live test notification** targeting another Tab so you can test click-to-focus immediately!

### Option 2: Let Your AI Agent Install It

> Install https://github.com/underdmpd/herdr-windows-alerts on my Windows Herdr Desktop setup following its `RECIPE.md` (compile `HerdrNotifier.exe` with `build.ps1`, merge non-destructively into `workspace.json`, verify `herdr-app status` has zero errors, and run `herdr-app do win-alerts.test`).

---

## Notification Modes & Audio Sync / 3 态弹窗与音效同步

Click the status-bar pills at the bottom-right of Herdr (or press `Ctrl+P` → `Alerts:`) to switch anytime — persisted automatically across restarts:

| Mode Pill | Popup Location | Sound Source (0ms Sync, Zero Double-Chime) | `settings.json` Built-in Sound |
|---|---|---|---|
| **`弹窗: Windows桌面`** *(default)* | Windows desktop popup only (suppresses duplicate in-app agent toasts; keeps error/save/login toasts) | **Native Windows 11 sound** (`Windows Notify System Generic.wav` for done, `Windows Notify Messaging.wav` for blocked) | Auto-set to `false` |
| **`弹窗: 智能`** | In-app when Herdr is focused; Windows desktop when Herdr is away/minimized | Foreground → **Herdr MP3**; Background → **Windows native sound** | Tracks window focus live |
| **`弹窗: 软件内`** | Stock Herdr in-app toast only (Windows desktop popup paused) | **Herdr built-in MP3** (`done.mp3` / `request.mp3`) | Auto-set to `true` |
| **`音效: 开 / 静`** | Master sound switch for both Windows & Herdr task alerts | Mutes or restores both cleanly | Synced automatically |

---

## How It Works / 原理解析

```text
Agent status changes (working → done / blocked) while you're not looking at that Tab
   │
   ▼
win-alerts (invisible 0×0 floating mod, 500ms poll even while minimized)
   ├─ Extracts last question (? / ？) or reply snippet via `hc read <addr> --lines 80`
   ├─ Writes UTF-8 JSON payload to appHome (never inside mods/)
   └─ Calls HerdrNotifier.exe post <payload.json>
         │
         ├─► Posts to Windows 11 Notification Center (WinRT ToastNotificationManager)
         │   with launch="herdr-alert://focus?terminal=...&pane=...&tab=..."
         │
         └─► If Windows Do Not Disturb is active (popup="auto"):
             spawns DPI-aware WS_EX_NOACTIVATE bottom-right dark card + plays Windows WAV in OnShown()
                                      │
                             [ User clicks card or Toast ]
                                      │
                                      ▼
                     HerdrNotifier.exe open "herdr-alert://focus?..."
                       1. Runs `herdr-app.exe do agent.focus --terminal <addr>`
                          (with `pane.focus` & `tab.select` fallbacks)
                       2. Restores Herdr window if minimized & brings it to foreground
```

---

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

| Key | Values | Description |
|---|---|---|
| `mode` | `"windows"` \| `"smart"` \| `"inapp"` | Initial alert mode (status bar clicks override & persist) |
| `alerts.blocked` / `done` | `true` \| `false` | Enable/disable notifications per status |
| `sound` | `true` \| `false` | Master sound switch (status bar `音效` pill overrides & persists) |
| `popup` | `"auto"` \| `"always"` \| `"off"` | `"auto"` shows desktop floating card when Windows DND hides Toast banners; `"always"` always uses desktop card; `"off"` uses Windows Notification Center only |
| `durationMs` | number (ms, default `9000`) | Auto-dismiss timer for the desktop popup card (pauses while hovered) |

---

## Self-Test & Uninstall

- **Send a test popup anytime:** Press `Ctrl+P` → **`Windows Alerts: Send test notification`**, or run:
  ```powershell
  herdr-app do win-alerts.test
  ```
- **Clean uninstall (removes mods, reverts layout, cleans HKCU registry keys, restores Herdr sound):**
  ```powershell
  .\uninstall.ps1
  ```

---

## Included Mods

| Mod | Version | Role |
|---|---|---|
| `mods/win-alerts` | `1.3.0` | Invisible root `floating` agent watcher, CJK/English snippet extractor (`words.js`), mode & audio sync, and native C# `src/HerdrNotifier.cs` |
| `mods/toast-alerts` | `1.0.0` (`cloned_from: toast 0.1.18`) | Suppresses duplicate in-app `agent.focus` toasts based on active mode while keeping error/save/login notices visible |
| `mods/workspace-status-pm` | `1.0.0` (`cloned_from: workspace-status 0.1.18`) | Bottom status bar pills for one-click mode (`Windows桌面 / 智能 / 软件内`) and sound (`开 / 静`) switching |

---

## FAQ / 常见问题

<details>
<summary><strong>Does it steal focus while I'm typing in Chrome or VS Code?</strong></summary>

No. The desktop floating card uses Win32 `WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TOPMOST` with `ShowWithoutActivation = true`, so it slides in cleanly at the bottom-right without ever interrupting your cursor or keyboard input.
</details>

<details>
<summary><strong>Why compile <code>HerdrNotifier.exe</code> locally instead of shipping a prebuilt <code>.exe</code>?</strong></summary>

100% transparency and zero SmartScreen / antivirus headaches: you can audit the single-file [HerdrNotifier.cs](./mods/win-alerts/src/HerdrNotifier.cs) and compile it locally in ~1 second with Windows' own built-in `csc.exe`.
</details>

<details>
<summary><strong>Will I get alerted for the agent I'm already looking at, or for sub-agents?</strong></summary>

No. Notifications are suppressed whenever Herdr is focused and you are on that agent's tab, sub-agents (`parent` set) stay quiet, and pre-existing agents at Herdr startup never trigger false alerts.
</details>

---

## Related Herdr Mods / 同系列插件

All three repositories share the same non-destructive `workspace.json` merge convention — install individually or combine all three:

| Repository | What It Adds |
|---|---|
| **[herdr-markdown-editor](https://github.com/underdmpd/herdr-markdown-editor)** | Split-pane file editor, rendered Markdown preview & `Ctrl+Click` terminal file paths (local + SSH) |
| **[herdr-pane-manager](https://github.com/underdmpd/herdr-pane-manager)** | 100% lossless cross-tab & cross-space pane drag-and-drop, split-to-tab, swap & `Ctrl+Shift+M` workbench |
| **[herdr-windows-alerts](https://github.com/underdmpd/herdr-windows-alerts)** *(this repo)* | Native Windows 11 desktop task alerts with click-to-focus exact Tab, DND popup fallback & audio sync |

## License

[MIT](./LICENSE)
