// win-alerts: native Windows 11 desktop notifications + unified mode & audio synchronization.
//
// Modes (persisted via shared("win-alerts.mode") + localStorage, synced with toast-alerts & settings.json):
//   - "windows" (default): ONLY Windows desktop popup + synchronized Windows native notification sound
//                          (Herdr's built-in settings.json sounds.enabled is automatically turned off)
//   - "smart":             Herdr in-app toast + Herdr built-in sound when Herdr is in the foreground;
//                          Windows desktop popup + Windows native sound when Herdr is away/minimized
//                          (settings.json sounds.enabled follows window().active live!)
//   - "inapp":             ONLY Herdr in-app toast + Herdr built-in sound (Windows popup stays off)
//
// Master sound toggle (`win-alerts.mute` / shared("win-alerts.sound")):
//   - When sound is muted, BOTH Herdr built-in sound and Windows popup sound stay silent.
//
// Draws nothing (mounted as an invisible root floating block in workspace.json).
// Never uses setTimeout / setInterval (uses cx.timer.every / cx.timer.after).

import { View, div } from "gpui-kit";
import {
  agents,
  appHome,
  checking,
  exec,
  focused,
  hc,
  nextCommand,
  notify,
  panes,
  readTextFile,
  setShared,
  shared,
  spaces,
  terminals,
  window,
  writeTextFile,
} from "herdr";
import { alertPayload, toastTag } from "./words.js";

const MODES = ["windows", "smart", "inapp"];
const MODE_LABELS = {
  windows: "仅 Windows 桌面弹窗",
  smart: "智能切换（前台软件内 / 后台桌面）",
  inapp: "仅软件内弹窗",
};

const DEFAULT_SETTINGS = {
  mode: "windows",
  alerts: { blocked: true, done: true },
  sound: true,
  popup: "auto", // "auto" (shows floating banner when Windows DND/Focus Assist hides Toast) | "always" | "off"
  durationMs: 9000,
};

const BUSY = new Set(["working", "blocked"]);
const CHECK_MS = 500;
const SCREEN_LINES = 80;

function validMode(m) {
  return MODES.includes(m) ? m : null;
}

// You are actively looking at an agent only when the Herdr window is focused AND its tab is active.
function isLookingAt(agent) {
  if (!window()?.active) return false;
  return focused()?.tab === agent?.tab;
}

async function loadSettings() {
  const out = {
    mode: DEFAULT_SETTINGS.mode,
    alerts: { ...DEFAULT_SETTINGS.alerts },
    sound: DEFAULT_SETTINGS.sound,
    popup: DEFAULT_SETTINGS.popup,
    durationMs: DEFAULT_SETTINGS.durationMs,
  };
  try {
    const raw = await readTextFile(`${appHome()}/mods/win-alerts/mod.json`);
    const cfg = JSON.parse(raw ?? "{}")?.settings;
    if (cfg && typeof cfg === "object") {
      if (validMode(cfg.mode)) out.mode = cfg.mode;
      if (typeof cfg.sound === "boolean") out.sound = cfg.sound;
      if (typeof cfg.popup === "string") out.popup = cfg.popup;
      if (typeof cfg.durationMs === "number" && cfg.durationMs >= 2000) out.durationMs = cfg.durationMs;
      if (cfg.alerts && typeof cfg.alerts === "object") {
        if (typeof cfg.alerts.blocked === "boolean") out.alerts.blocked = cfg.alerts.blocked;
        if (typeof cfg.alerts.done === "boolean") out.alerts.done = cfg.alerts.done;
      }
    }
  } catch {}
  return out;
}

class WinAlerts extends View {
  init(_props, cx) {
    if (checking()) return;
    this.settings = {
      mode: DEFAULT_SETTINGS.mode,
      alerts: { ...DEFAULT_SETTINGS.alerts },
      sound: DEFAULT_SETTINGS.sound,
      popup: DEFAULT_SETTINGS.popup,
      durationMs: DEFAULT_SETTINGS.durationMs,
    };
    this.warned = false;
    this.platform = window()?.platform;
    this.lastAppliedHerdrSound = null;
    this.syncingSound = false;
    this.pendingHerdrSound = null;

    // Resolve persisted mode & sound state immediately
    const initialMode =
      validMode(shared("win-alerts.mode")) ||
      validMode(this.readSaved("win-alerts.mode")) ||
      DEFAULT_SETTINGS.mode;
    const savedSound = this.readSavedBool("win-alerts.sound");
    const initialSound =
      typeof shared("win-alerts.sound") === "boolean"
        ? shared("win-alerts.sound")
        : savedSound !== null
        ? savedSound
        : DEFAULT_SETTINGS.sound;

    setShared("win-alerts.sound", initialSound);
    this.applyMode(initialMode, false, cx);

    if (this.platform !== "windows") return;

    this.helper = `${appHome()}\\mods\\win-alerts\\bin\\HerdrNotifier.exe`;
    const current = agents() ?? [];
    // Treat pre-existing agents at startup as already seen so we never spam on reload.
    this.seen = new Map(current.map((a) => [a.address, a.status]));
    this.lastSentAt = new Map();

    cx.spawn(async () => {
      this.settings = await loadSettings();
      if (!validMode(this.readSaved("win-alerts.mode")) && !validMode(shared("win-alerts.mode"))) {
        this.applyMode(this.settings.mode, false, cx);
      }
      if (this.readSavedBool("win-alerts.sound") === null && typeof shared("win-alerts.sound") !== "boolean") {
        this.applySound(this.settings.sound, false, cx);
      }
      await this.syncHerdrSound();
      try {
        await exec(this.helper, ["register"], { timeout: 5000 });
      } catch {}
    });

    // Listen for `herdr-app do win-alerts.<cmd>` and Command Palette / status bar commands.
    cx.spawn(async () => {
      for (;;) {
        const cmd = await nextCommand();
        if (cmd === "test") {
          await this.sendTest();
        } else if (cmd === "cycle") {
          const cur = this.currentMode();
          const next = MODES[(MODES.indexOf(cur) + 1) % MODES.length];
          this.applyMode(next, true, cx);
        } else if (validMode(cmd)) {
          this.applyMode(cmd, true, cx);
        } else if (cmd === "mute") {
          this.applySound(!this.soundEnabled(), true, cx);
        } else if (cmd === "sound_on") {
          this.applySound(true, true, cx);
        } else if (cmd === "sound_off") {
          this.applySound(false, true, cx);
        } else if (cmd === "register") {
          try {
            await exec(this.helper, ["register"], { timeout: 5000 });
          } catch {}
        }
      }
    });

    // Keep polling even when Herdr is minimized or behind other apps!
    cx.timer.every(CHECK_MS, () => this.check(cx));
  }

  readSaved(key) {
    try {
      return localStorage.getItem(key);
    } catch {
      return null;
    }
  }

  readSavedBool(key) {
    const v = this.readSaved(key);
    if (v === "true") return true;
    if (v === "false") return false;
    return null;
  }

  currentMode() {
    return validMode(shared("win-alerts.mode")) || this.settings.mode || "windows";
  }

  soundEnabled() {
    const s = shared("win-alerts.sound");
    return typeof s === "boolean" ? s : this.settings.sound;
  }

  // Decide whether Herdr's built-in settings.json sound should currently be enabled:
  //   - Master sound OFF -> false
  //   - "windows" mode   -> false (Windows popup plays native Windows sound in exact sync)
  //   - "inapp" mode     -> true  (Herdr in-app toast + Herdr built-in MP3 sound)
  //   - "smart" mode     -> true when Herdr is foreground/active, false when away/minimized
  desiredHerdrSound() {
    if (!this.soundEnabled()) return false;
    const mode = this.currentMode();
    if (mode === "windows") return false;
    if (mode === "inapp") return true;
    return Boolean(window()?.active);
  }

  // Keep C:\Users\...\settings.json `sounds.enabled` synchronized cleanly without thrashing disk.
  async syncHerdrSound() {
    if (this.platform !== "windows") return;
    const want = this.desiredHerdrSound();
    if (this.lastAppliedHerdrSound === want) return;
    if (this.syncingSound) {
      this.pendingHerdrSound = want;
      return;
    }
    this.syncingSound = true;
    try {
      let target = want;
      for (;;) {
        this.pendingHerdrSound = null;
        const settingsPath = `${appHome()}\\settings.json`;
        const raw = await readTextFile(settingsPath);
        const obj = JSON.parse(raw || "{}");
        const cur = Boolean(obj?.sounds?.enabled);
        if (cur !== target) {
          if (!obj.sounds || typeof obj.sounds !== "object") obj.sounds = {};
          obj.sounds.enabled = target;
          // Pass `raw` as expected previous content for Herdr's optimistic CAS check!
          await writeTextFile(settingsPath, `${JSON.stringify(obj, null, 2)}\n`, raw);
        }
        this.lastAppliedHerdrSound = target;
        if (this.pendingHerdrSound === null || this.pendingHerdrSound === target) break;
        target = this.pendingHerdrSound;
      }
    } catch (e) {
      console.warn(`win-alerts: could not sync settings.json sounds.enabled: ${e}`);
    } finally {
      this.syncingSound = false;
    }
  }

  applyMode(mode, announce, cx) {
    const m = validMode(mode) || "windows";
    setShared("win-alerts.mode", m);
    try {
      localStorage.setItem("win-alerts.mode", m);
    } catch {}
    if (cx) {
      cx.spawn(async () => {
        await this.syncHerdrSound();
      });
    }
    if (announce) {
      const soundNote = this.soundEnabled()
        ? m === "windows"
          ? "（配 Windows 同步提示音）"
          : m === "inapp"
          ? "（配 Herdr 原生提示音）"
          : "（前台 Herdr 音效 / 后台 Windows 音效）"
        : "（当前已静音）";
      try {
        notify({
          title: `任务通知：${MODE_LABELS[m]}`,
          body: `${soundNote}`,
          level: "info",
          timeout: 3200,
        });
      } catch {}
    }
  }

  applySound(enabled, announce, cx) {
    const on = Boolean(enabled);
    setShared("win-alerts.sound", on);
    try {
      localStorage.setItem("win-alerts.sound", on ? "true" : "false");
    } catch {}
    if (cx) {
      cx.spawn(async () => {
        await this.syncHerdrSound();
      });
    }
    if (announce) {
      try {
        notify({
          title: on ? "通知音效已开启" : "通知音效已静音",
          body: on
            ? "Windows 弹窗配 Windows 提示音，软件内弹窗配 Herdr 提示音"
            : "Windows 与软件内任务通知均保持静音",
          level: "info",
          timeout: 2800,
        });
      } catch {}
    }
  }

  shouldSendWindowsAlert(agent) {
    const mode = this.currentMode();
    if (mode === "inapp") return false;
    if (mode === "smart" && window()?.active) return false;
    // Never notify when user is actively staring at this agent's tab.
    if (isLookingAt(agent)) return false;
    return true;
  }

  check(cx) {
    // In "smart" mode, keep Herdr's built-in sound synced with foreground/background transitions
    // so there is never a double sound or delayed sound.
    if (this.lastAppliedHerdrSound !== this.desiredHerdrSound()) {
      cx.spawn(async () => {
        await this.syncHerdrSound();
      });
    }

    const current = agents() ?? [];
    const subAgents = new Set(
      (terminals() ?? []).filter((t) => t?.parent).map((t) => t.address),
    );
    const live = new Set();

    for (const a of current) {
      if (!a?.address) continue;
      live.add(a.address);
      const before = this.seen.get(a.address);
      this.seen.set(a.address, a.status);

      if (before === a.status || subAgents.has(a.address)) continue;
      if (!this.settings.alerts[a.status]) continue;

      if (a.status === "blocked") {
        if (!this.shouldSendWindowsAlert(a)) continue;
        this.postAgent(a);
      } else if (a.status === "done") {
        if (!BUSY.has(before) || !this.shouldSendWindowsAlert(a)) continue;
        this.postAgent(a);
      }
    }

    for (const addr of this.seen.keys()) {
      if (!live.has(addr)) {
        this.seen.delete(addr);
        this.lastSentAt.delete(addr);
      }
    }
  }

  async readScreen(address) {
    try {
      const res = await hc(["read", address, "--lines", String(SCREEN_LINES)]);
      return res?.code === 0 ? res.stdout : "";
    } catch {
      return "";
    }
  }

  async postPayload(payload) {
    const reqId = `${Date.now()}-${Math.floor(Math.random() * 1e9)}`;
    // Write temp JSON directly in appHome() (ignored by Herdr's mods/ watcher).
    const tmpFile = `${appHome()}\\.win-alert-${reqId}.json`;
    const body = JSON.stringify({
      ...payload,
      silent: payload.silent ?? !this.soundEnabled(),
      popup: payload.popup ?? this.settings.popup,
      durationMs: payload.durationMs ?? this.settings.durationMs,
    });
    try {
      await writeTextFile(tmpFile, body, null);
      const r = await exec(this.helper, ["post", tmpFile], { timeout: 8000 });
      if (r && r.code !== 0) {
        throw new Error(r.stderr?.trim() || `HerdrNotifier exited with code ${r.code}`);
      }
    } catch (error) {
      if (!this.warned) {
        this.warned = true;
        console.warn(`win-alerts: failed to post Windows toast: ${error}`);
      }
      throw error;
    }
  }

  async postAgent(agent) {
    // Prevent rapid double-toasts on flapping statuses within 1.5s.
    const now = Date.now();
    const prevAt = this.lastSentAt.get(agent.address) ?? 0;
    if (now - prevAt < 1500) return;
    this.lastSentAt.set(agent.address, now);

    const screen = await this.readScreen(agent.address);
    const payload = alertPayload(agent, screen);
    try {
      await this.postPayload(payload);
    } catch {}
  }

  // Send a real Windows 11 test toast pointing to a different existing tab (so clicking visibly jumps!).
  async sendTest() {
    const foc = focused();
    const allAgents = agents() ?? [];
    const allPanes = panes() ?? [];
    const allSpaces = spaces() ?? [];

    let target =
      allAgents.find((a) => a.tab && a.tab !== foc?.tab) ||
      allAgents[0] ||
      null;

    let payload;
    if (target) {
      const tabName = target.tab_name || target.title || target.address;
      const spaceName = target.space_name || "";
      payload = {
        title: "Herdr 任务通知测试 — 已完成",
        tab: spaceName ? `点击跳转到 Tab: ${tabName} (${spaceName})` : `点击跳转到 Tab: ${tabName}`,
        message: "弹窗与 Windows 提示音已同步，点我即可弹回 Herdr 并切到对应 Tab",
        kind: "done",
        terminal: target.address || "",
        pane: target.pane || "",
        tabId: target.tab || "",
        tag: toastTag("win-alerts-test"),
        group: "herdr-test",
        silent: !this.soundEnabled(),
      };
    } else {
      const pane = allPanes.find((p) => p.tab && p.tab !== foc?.tab) || allPanes[0];
      const sp = allSpaces.find((s) => (s.tabs ?? []).some((t) => t.id === pane?.tab));
      const tb = (sp?.tabs ?? []).find((t) => t.id === pane?.tab);
      payload = {
        title: "Herdr 任务通知测试 — 已完成",
        tab: tb?.name ? `点击跳转到 Tab: ${tb.name}` : "点击弹回 Herdr",
        message: "弹窗与 Windows 提示音已同步，点我即可弹回 Herdr 并切到对应 Tab",
        kind: "done",
        terminal: pane?.terminal || "",
        pane: pane?.pane || "",
        tabId: pane?.tab || "",
        tag: toastTag("win-alerts-test"),
        group: "herdr-test",
        silent: !this.soundEnabled(),
      };
    }

    try {
      await this.postPayload(payload);
    } catch (e) {
      try {
        notify({
          title: "Windows 通知发送失败",
          body: String(e?.message || e),
          level: "error",
          timeout: 5000,
        });
      } catch {}
    }
  }

  render() {
    return div();
  }
}

export default WinAlerts;
