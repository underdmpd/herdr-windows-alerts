// Thin status-bar adapter cloned from Herdr 0.1.18 `workspace-status`.
// Adds a one-click notification mode pill on the bottom status bar so you can switch between:
//   - "弹窗: Windows桌面"  (only Windows desktop popup, in-app agent toast suppressed)
//   - "弹窗: 智能"         (in-app when Herdr is focused, Windows desktop popup when away)
//   - "弹窗: 软件内"       (only Herdr in-app toast, Windows desktop popup off)

import { View, div, svg } from "gpui-kit";
import { h_flex } from "gpui-base";
import { spaces, agents, theme, run, window, keys, shared } from "herdr";

const MODE_BADGE = {
  windows: { text: "弹窗: Windows桌面", tip: "当前：仅弹 Windows 桌面通知 + Windows 同步提示音 · 点击切换模式" },
  smart: { text: "弹窗: 智能", tip: "当前：前台软件内(Herdr音效) / 后台桌面(Windows音效) · 点击切换模式" },
  inapp: { text: "弹窗: 软件内", tip: "当前：仅弹 Herdr 软件内通知 + Herdr 原生提示音 · 点击切换模式" },
};

export default class WorkspaceStatusPm extends View {
  hint() {
    const mac = window()?.platform === "macos";
    const mod = {
      cmd: mac ? "⌘" : "Ctrl+",
      ctrl: mac ? "⌃" : "Ctrl+",
      shift: mac ? "⇧" : "Shift+",
      alt: mac ? "⌥" : "Alt+",
      option: mac ? "⌥" : "Alt+",
    };
    const b = keys().find((k) => k.section === "global" && k.action === "app.palette");
    const parts = b && b.keys.endsWith("--") ? [...b.keys.slice(0, -2).split("-"), "-"] : b?.keys.split("-");
    const key = parts && parts.map((p) => mod[p.toLowerCase()] ?? p.toUpperCase()).join("");
    return key ? `${key}  commands` : "commands";
  }

  render() {
    const t = theme();
    const space = spaces().find((s) => s.active);
    const list = agents();
    const needs = list.filter((a) => a.status === "blocked").length;
    const mode = shared("win-alerts.mode") || "windows";
    const soundOn = shared("win-alerts.sound") !== false;
    const badge = MODE_BADGE[mode] || MODE_BADGE.windows;
    const isWin = window()?.platform === "windows";
    const accent = t.accent || "#6ea8fe";

    const label = (icon, text) =>
      h_flex()
        .gap(6)
        .items_center()
        .child(svg(`mods/workspace-chrome/${icon}.svg`).size(13))
        .child(text);

    return h_flex()
      .size_full()
      .px(14)
      .gap(16)
      .items_center()
      .bg(t.chrome)
      .border_t(1)
      .border_color(t.border)
      .text_size(11.8)
      .text_color(t.muted)
      .child(label(space?.machine ? "server" : "monitor", space?.machine ?? "This computer"))
      .when(Boolean(space?.branch), (el) => el.child(label("branch", space.branch)))
      .child(
        h_flex()
          .gap(6)
          .items_center()
          .child(div().size(6).rounded(3).bg(t.dim))
          .child(`${list.length} ${list.length === 1 ? "agent" : "agents"}`)
          .when(needs > 0, (el) =>
            el.child(div().text_color(t.blocked).child(`· ${needs} ${needs === 1 ? "needs" : "need"} you`)),
          ),
      )
      .child(div().flex_1())
      .when(isWin, (el) =>
        el.child(
          h_flex()
            .gap(6)
            .items_center()
            .child(
              h_flex()
                .id("win-alerts-mode-toggle")
                .px(7)
                .py(2)
                .gap(5)
                .rounded(5)
                .items_center()
                .cursor_pointer()
                .bg(mode === "inapp" ? t.chrome : t.raised)
                .border(1)
                .border_color(mode === "windows" ? accent : t.border)
                .text_size(11)
                .text_color(mode === "inapp" ? t.muted : t.foreground)
                .hover((s) => s.bg(t.hover).text_color(t.foreground))
                .tooltip(badge.tip)
                .on_click(() => run("win-alerts.cycle"))
                .child(div().size(6).rounded(3).bg(mode === "windows" ? accent : mode === "smart" ? t.done || "#3fae6a" : t.dim))
                .child(badge.text),
            )
            .child(
              div()
                .id("win-alerts-sound-toggle")
                .px(6)
                .py(2)
                .rounded(5)
                .cursor_pointer()
                .bg(soundOn ? t.raised : t.chrome)
                .border(1)
                .border_color(t.border)
                .text_size(11)
                .text_color(soundOn ? t.foreground : t.dim)
                .hover((s) => s.bg(t.hover).text_color(t.foreground))
                .tooltip(soundOn ? "音效已开启（随弹窗模式自动匹配）· 点击静音" : "音效已静音 · 点击恢复提示音")
                .on_click(() => run("win-alerts.mute"))
                .child(soundOn ? "音效: 开" : "音效: 静"),
            ),
        ),
      )
      .child(
        div()
          .id("palette")
          .text_color(t.dim)
          .cursor_pointer()
          .hover((s) => s.text_color(t.foreground))
          .on_click(() => run("app.palette"))
          .child(this.hint()),
      );
  }
}
