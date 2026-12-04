// Thin toast adapter cloned from Herdr 0.1.20 `toast`.
// Cooperates with `win-alerts` via `shared("win-alerts.mode")` and `shared("win-alerts.toastEvent")`:
//   - "windows" (default): suppresses duplicate in-app agent task toasts (`action.name === "agent.focus"`)
//     and emits a direct push event to `win-alerts` so ONLY the Windows desktop popup shows.
//     Non-agent system toasts (errors, saves, login notices) still show normally!
//   - "smart": shows in-app toast when Herdr is in the foreground, and suppresses in-app toast when
//     Herdr is in the background/minimized (where Windows desktop popup takes over).
//   - "inapp": always shows Herdr's native in-app toast (while win-alerts stays quiet).

import { View, div, image } from "gpui-kit";
import { v_flex, h_flex } from "gpui-base";
import { props, closeOverlay, run, theme, shared, setShared, window } from "herdr";

const DOT = { error: "blocked", warning: "working", success: "done", info: "accent" };

function shouldSuppressAgentToast(p) {
  if (p?.action?.name !== "agent.focus") return false;
  const mode = shared("win-alerts.mode") || "windows";
  if (mode === "windows") return true;
  if (mode === "smart") return !(window()?.active && window()?.visible !== false);
  return false;
}

export default class ToastAlerts extends View {
  init() {
    this.forwarded = false;
  }

  forwardToWinAlerts(p) {
    if (this.forwarded) return;
    this.forwarded = true;
    const terminal = p?.action?.args?.terminal;
    if (!terminal) return;
    const prevSeq = Number(shared("win-alerts.toastEvent")?.seq ?? 0);
    const kind =
      p?.level === "error" || p?.level === "warning" || /need|block|wait|input|confirm|确认/i.test(String(p?.title ?? ""))
        ? "blocked"
        : "done";
    setShared("win-alerts.toastEvent", {
      seq: prevSeq + 1,
      terminal,
      title: String(p?.title ?? ""),
      body: String(p?.body ?? ""),
      kind,
      at: Date.now(),
    });
  }

  render() {
    const p = props() ?? {};
    if (shouldSuppressAgentToast(p)) {
      this.forwardToWinAlerts(p);
      closeOverlay(p.overlay);
      return div();
    }

    const t = theme();
    const login = /^([a-z0-9][a-z0-9_.-]{0,31}) needs login; run hc machine login \1$/.exec(p.body ?? "");
    const command = login ? `hc machine login ${login[1]}` : null;
    const text = (value) =>
      p.fitHeight
        ? div().child(value)
        : div().truncate().child(typeof value === "string" ? value.split("\n", 1)[0] : value);

    return h_flex()
      .id("toast")
      .when(p.fitHeight, (el) => el.w_full().min_h(70).flex_none().py(12))
      .when(!p.fitHeight, (el) => el.size_full())
      .px(18)
      .gap(12)
      .items_center()
      .bg(t.popover)
      .cursor_pointer()
      .hover((s) => s.bg(t.hover))
      .on_click(() => {
        if (p.action?.name) run(p.action.name, p.action.args ?? {});
        closeOverlay(p.overlay);
      })
      .child(
        p.icon
          ? image(p.icon).w(18).h(18).flex_none()
          : div().size(8).rounded(4).flex_none().bg(t[DOT[p.level] ?? "accent"]),
      )
      .child(
        v_flex()
          .flex_1()
          .overflow_hidden()
          .child(
            text(login ? `${login[1]} needs a login: run` : p.title ?? "")
              .font_semibold()
              .text_size(13)
              .text_color(t.foreground),
          )
          .when(!login && Boolean(p.body), (el) =>
            el.child(text(p.body).text_size(12).text_color(t.muted)),
          )
          .when(Boolean(login), (el) =>
            el.child(
              h_flex()
                .gap(8)
                .items_center()
                .child(
                  div()
                    .flex_1()
                    .min_w(0)
                    .truncate()
                    .tooltip(command)
                    .text_size(12)
                    .text_color(t.muted)
                    .child(command),
                )
                .child(
                  div()
                    .id("toast-login-copy")
                    .flex_none()
                    .px(6)
                    .py(3)
                    .rounded(4)
                    .bg(t.raised)
                    .text_size(12)
                    .text_color(t.foreground)
                    .cursor_pointer()
                    .hover((s) => s.bg(t.hover))
                    .on_click((_e, cx) => {
                      cx.stop_propagation();
                      cx.write_to_clipboard(command);
                      this.copied = true;
                      cx.notify();
                    })
                    .child(this.copied ? "Copied" : "Copy"),
                ),
            ),
          ),
      );
  }
}
