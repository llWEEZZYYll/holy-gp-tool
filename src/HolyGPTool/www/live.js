"use strict";
/* Live preview: the timecycle open in the editor, at the time picked there, shown in the
 * running game. The app runs a small FiveM server on this PC (Server\PreviewServer.cs) with
 * one resource that puts the settings on top of the game as a timecycle modifier and holds
 * the clock and the weather. Join it once from FiveM; after that every send is on screen in
 * about a second, no restart. */

const live = {
  s: null,                                   // the server's snapshot (pushed as "live")
  auto: store.get("live.auto", true),        // send again by itself after each edit
  open: store.get("live.open", false),       // the panel's log shown
  timer: 0,
  sent: false,                               // something has been sent this session
};

Host.on("live", (s) => { live.s = s; liveRender(); });

async function liveLoad() {
  const s = await Host.raw({ op: "live.state" });
  if (s && s.ok) live.s = s;
  liveRender();
}

async function liveSend(quiet) {
  if (!tc.info || !tc.cycle) { if (!quiet) toast("Open a timecycle first.", true); return; }
  if (!live.s || live.s.state !== "running") { if (!quiet) toast("Start the live preview and join it in FiveM first.", true); return; }
  const res = quiet ? await Host.raw({ op: "live.send", cycle: tc.cycle, region: tc.region, time: tc.time })
    : await request({ op: "live.send", cycle: tc.cycle, region: tc.region, time: tc.time });
  if (res && res.ok) { live.sent = true; if (!quiet) toast(`Sent ${res.settings} settings at ${tcLabels()[tc.time]} to the game.`); }
}

/** After an edit or a new time: sent again shortly, if Live updates is on and the game is there. */
function liveTouch() {
  if (!live.auto || !live.sent || !live.s || live.s.state !== "running" || !live.s.player) return;
  clearTimeout(live.timer);
  live.timer = setTimeout(() => liveSend(true), 450);
}

// Ctrl+Enter anywhere in the editor sends.
document.addEventListener("keydown", (ev) => {
  if (ev.key === "Enter" && (ev.ctrlKey || ev.metaKey) && current === "timecycle") { ev.preventDefault(); liveSend(false); }
});

function liveRender() {
  const box = $("tcLive");
  if (!box) return;
  const s = live.s;
  const kids = [h("div.sidehead", { text: "Live preview" })];
  if (!s) { box.replaceChildren(...kids, h("div.genhint", { text: "Checking…" })); return; }
  const btn = (text, onclick, opts = {}) => h("button.btn" + (opts.pink ? ".pink" : "") + (opts.wide ? ".wide" : ""), { text, onclick, disabled: !!opts.off, title: opts.title || "" });

  if (!s.serverExe || !s.hasKey) {
    // Setting up: the server program, then the key. Holy BFX Tool's are used when it has them.
    kids.push(h("div.genhint", { text: "See your edits in the game as you make them. This runs a small FiveM server on this PC only (nobody else can join), the same kind as Holy BFX Tool's test range — if that's set up, its server files and key are used and there's nothing to do here." }));
    if (!s.serverExe) {
      kids.push(s.download === "downloading" || s.download === "unpacking"
        ? h("div.genhint", { text: `${s.downloadMessage}… ${Math.round((s.downloadProgress || 0) * 100)}%` })
        : h("div", {}, h("div.genhint", { text: s.download === "failed" ? s.downloadMessage : "1. FiveM's server files (about 100 MB, from FiveM's own site)." }),
          btn("Get FiveM's server files", () => Host.raw({ op: "live.download" }), { wide: true })));
    }
    if (!s.hasKey) {
      const input = h("input.field", { placeholder: "cfxk_…", spellcheck: "false", autocomplete: "off", style: { width: "100%", marginBottom: "6px" } });
      kids.push(h("div.genhint", { text: "2. A free FiveM server key: sign in at portal.cfx.re, make a server key (any name, IP 127.0.0.1) and paste it here. It's kept encrypted on this PC." }),
        input, btn("Save the key", async () => { const r = await request({ op: "live.setKey", key: input.value }); if (r) { live.s = r; liveRender(); toast("Key saved."); } }, { wide: true }));
    }
    box.replaceChildren(...kids);
    return;
  }

  const up = s.state === "running" || s.state === "starting";
  const status = s.state === "failed" ? s.message
    : s.state === "stopped" ? "Off."
    : s.player ? `${s.player} is in the game. Pick a time and press Send (or Ctrl+Enter).`
    : s.state === "starting" ? "Starting…" : "Up. Press Join to open it in FiveM.";
  kids.push(h("div.genhint", { text: status }));
  kids.push(h("div.btnrow", { style: { display: "flex", gap: "6px", flexWrap: "wrap" } },
    up ? btn("Stop", () => request({ op: "live.stop" })) : btn("Start", () => request({ op: "live.start" }), { pink: true }),
    up ? btn("Join in FiveM", () => request({ op: "live.join" }), { title: `Opens FiveM on 127.0.0.1:${s.port}. If it doesn't, press F8 in FiveM and type: connect ${s.address}` }) : null,
    btn("Send to game", () => liveSend(false), { pink: up, off: !up || !tc.info, title: "The open weather at the picked time, in the game now (Ctrl+Enter)" }),
    up && live.sent ? btn("Show my pack", () => { live.sent = false; request({ op: "live.clear" }); liveRender(); }, { title: "Takes the preview off: the pack you have installed shows again" }) : null));
  kids.push(h("label.check", { title: "Every change you make, and every time you pick, goes to the game by itself a moment later." },
    h("input", { type: "checkbox", checked: live.auto, onchange: (ev) => { live.auto = ev.target.checked; store.set("live.auto", live.auto); } }), "Live updates"));
  if (s.lastResult) kids.push(h("div.genhint", { text: "Game: " + s.lastResult }));
  kids.push(h("div.genhint", { text: "In game: the clock and weather follow the tool. F2 flies (WASD, Space/Ctrl, Shift faster). It's a layer over the pack you have installed, so what you see is your edit on the real game." }));
  kids.push(h("button.linkbtn", { text: live.open ? "Hide the server log" : "Show the server log", onclick: () => { live.open = !live.open; store.set("live.open", live.open); liveRender(); } }));
  if (live.open) kids.push(h("pre.livelog", { style: { maxHeight: "180px", overflow: "auto", fontSize: "11px", whiteSpace: "pre-wrap", opacity: "0.8" }, text: (s.lines || []).slice(-60).join("\n") }));
  box.replaceChildren(...kids);
}
