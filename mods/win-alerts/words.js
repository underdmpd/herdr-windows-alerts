// Message formatting for Windows 11 native task notifications.
// Pure JS (no Herdr imports) so Node unit tests can run it directly.

export const STATUS_LABELS = {
  blocked: "需要你确认",
  done: "已完成",
};

// About two lines of body text inside a Windows 11 Toast banner.
export const MESSAGE_MAX = 140;

const ANSI = /\x1b\[[0-9;?]*[A-Za-z]|\x1b\][^\x07\x1b]*(?:\x07|\x1b\\)/g;
// Box borders, bullets, prompt chevrons, and status icons.
const EDGES = /^[\s│┃║|╭╰┌└├┤┬┴┼>❯›●○◆⏺•*\-]+|[\s│┃║|╮╯┐┘]+$/g;
// TUI chrome below the agent's last reply: prompts, status bars, timing lines, shortcuts, rules.
const CHROME =
  /^\s*(?:[❯›>$]|[⏵✻※⎿]|\[hc\]|[─━═╌┄\-_\s]*$)|shift\+tab|esc to |turn off (?:with|recaps)|\? for shortcuts|ctrl\+[a-z] to|alt\+[a-z] to|enter to send|tab to /i;
// User prompt lines — an agent reply cannot start above the user's own prompt.
const PROMPT = /^\s*[❯›]\s/;
// Reply lead marker (e.g. Claude Code / Codex / Antigravity bullets), excluding tool calls like "⏺ Bash(...)".
const REPLY = /^\s*[⏺•●◆✦]\s+(?![\w.-]+\()/;

export function agentName(agent) {
  return agent?.program?.name || agent?.app || agent?.title || agent?.address || "Agent";
}

export function tabLabel(agent) {
  const name = String(agent?.tab_name ?? "").trim();
  const space = String(agent?.space_name ?? "").trim();
  if (!name || name === space) return "";
  return name;
}

export function title(agent) {
  const who = agentName(agent);
  const label = STATUS_LABELS[agent?.status] || "状态更新";
  return `${who} — ${label}`;
}

export function locationLine(agent) {
  const space = String(agent?.space_name ?? "").trim();
  const tab = tabLabel(agent);
  if (tab && space) return `Tab: ${tab} (${space})`;
  if (tab) return `Tab: ${tab}`;
  if (space) return `Space: ${space}`;
  return "";
}

function lines(screen) {
  return String(screen ?? "").replace(ANSI, "").replace(/\r/g, "").split("\n");
}

function clean(line) {
  return String(line ?? "").replace(EDGES, "").replace(/\s+/g, " ").trim();
}

export function cut(text, max = MESSAGE_MAX) {
  const s = String(text ?? "").trim();
  if (s.length <= max) return s;
  const room = s.slice(0, max - 1);
  // Prefer breaking at whitespace for Latin text, otherwise clean character boundary for CJK.
  const word = room.lastIndexOf(" ");
  const clipped = word > max * 0.65 ? room.slice(0, word) : room;
  return `${clipped.replace(/[\s,;:.，；：。]+$/, "")}…`;
}

// What an agent waiting for input asks: the lowest line ending in "?" or full-width "？".
export function question(screen) {
  const all = lines(screen);
  for (let i = all.length - 1; i >= 0; i--) {
    const line = clean(all[i]);
    if (line.length > 2 && (line.endsWith("?") || line.endsWith("？"))) {
      return cut(line);
    }
  }
  return null;
}

// How a finished agent's last reply began (ignoring bottom TUI chrome and blank dividers).
export function result(screen) {
  const all = lines(screen);
  let end = all.length - 1;
  while (end >= 0 && (CHROME.test(all[end]) || !/[\p{L}\p{N}]/u.test(clean(all[end])))) {
    end--;
  }
  if (end < 0) return null;

  let start = end;
  while (start > 0 && clean(all[start - 1]) && !PROMPT.test(all[start - 1]) && !CHROME.test(all[start - 1])) {
    start--;
  }
  for (let i = end; i >= 0 && !PROMPT.test(all[i]); i--) {
    if (REPLY.test(all[i])) {
      start = i;
      break;
    }
  }
  const text = all
    .slice(start, end + 1)
    .filter((l) => !CHROME.test(l))
    .map(clean)
    .filter(Boolean)
    .join(" ");
  return text ? cut(text) : null;
}

export function message(agent, screen) {
  if (agent?.status === "blocked") {
    return question(screen) || result(screen) || "等待你的确认或输入，点击切回对应 Tab";
  }
  return result(screen) || "任务已完成，点击切回对应 Tab 查看结果";
}

// Stable short WinRT Toast Tag (<=16 ASCII chars) per agent so repeated notifications
// for the same agent update cleanly instead of spamming Action Center.
export function toastTag(address) {
  const raw = String(address ?? "agent");
  const cleanId = raw.replace(/[^a-zA-Z0-9_-]/g, "");
  if (cleanId.length > 0 && cleanId.length <= 16) return cleanId;
  // Simple deterministic hash suffix + tail (contains terminal id like t16)
  let h = 2166136261;
  for (let i = 0; i < raw.length; i++) {
    h ^= raw.charCodeAt(i);
    h = Math.imul(h, 16777619) >>> 0;
  }
  const tail = raw.split("/").pop().replace(/[^a-zA-Z0-9_-]/g, "").slice(-6);
  const hash = h.toString(36).slice(0, 8);
  return `${tail || "a"}-${hash}`.slice(0, 16);
}

export function alertPayload(agent, screen) {
  return {
    title: title(agent),
    tab: locationLine(agent),
    message: message(agent, screen),
    kind: agent?.status === "blocked" ? "blocked" : "done",
    terminal: agent?.address || "",
    pane: agent?.pane || "",
    tabId: agent?.tab || "",
    tag: toastTag(agent?.address || agent?.pane || "herdr"),
    group: "herdr-agents",
  };
}
