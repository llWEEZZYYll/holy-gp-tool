"use strict";
/* Holy GP Tool - the page. Talks to the app through `request({op, ...})`;
 * every tool registers a view with `defineView(name, {...})`. */

// ---- talking to the app -------------------------------------------------------

const Host = (() => {
  const waiting = new Map();
  const handlers = {};
  let next = 1;
  const wv = window.chrome && window.chrome.webview;

  if (wv) {
    wv.addEventListener("message", (ev) => {
      let msg;
      try { msg = typeof ev.data === "string" ? JSON.parse(ev.data) : ev.data; } catch { return; }
      if (msg.event) { (handlers[msg.event] || (() => {}))(msg.data); return; }
      const done = waiting.get(msg.id);
      if (done) { waiting.delete(msg.id); done(msg.res); }
    });
  }

  return {
    /** Sends a request; resolves with the app's reply (never rejects). */
    raw(req) {
      if (!wv) return Promise.resolve({ ok: false, error: "Not running inside Holy GP Tool" });
      return new Promise((resolve) => {
        const id = next++;
        waiting.set(id, resolve);
        wv.postMessage(JSON.stringify({ id, req }));
      });
    },
    on(event, fn) { handlers[event] = fn; },
  };
})();

/** Sends a request and shows the error itself; null when it failed. */
async function request(req) {
  const res = await Host.raw(req);
  if (!res || res.ok !== true) {
    toast((res && res.error) || "Something went wrong", true);
    return null;
  }
  return res;
}

function log(text) { Host.raw({ op: "app.log", text: String(text).slice(0, 2000) }); }
window.addEventListener("error", (ev) => log(`error: ${ev.message} @ ${ev.filename}:${ev.lineno}`));
window.addEventListener("unhandledrejection", (ev) => log(`promise: ${ev.reason && (ev.reason.stack || ev.reason)}`));

// ---- small helpers ------------------------------------------------------------

const $ = (id) => document.getElementById(id);

/** h("div.card#id", {onclick}, child, "text", ...) */
function h(spec, props, ...kids) {
  let id = null;
  const hash = spec.indexOf("#");
  if (hash >= 0) { id = spec.slice(hash + 1); spec = spec.slice(0, hash); }
  const [tag, ...classes] = spec.split(".");
  const node = document.createElement(tag || "div");
  if (id) node.id = id;
  if (classes.length) node.className = classes.join(" ");
  if (props && (typeof props !== "object" || props instanceof Node || Array.isArray(props))) { kids.unshift(props); props = null; }
  for (const [k, v] of Object.entries(props || {})) {
    if (v === null || v === undefined || v === false) continue;
    if (k.startsWith("on")) node.addEventListener(k.slice(2), v);
    else if (k === "text") node.textContent = v;
    else if (k === "class") node.className += " " + v;
    else if (k === "style" && typeof v === "object") Object.assign(node.style, v);
    else if (k in node && typeof v !== "string") node[k] = v;
    else node.setAttribute(k, v === true ? "" : v);
  }
  for (const kid of kids.flat()) if (kid !== null && kid !== undefined && kid !== false) node.append(kid);
  return node;
}

const icon = (glyph) => h("span.i", { text: glyph });
const fileName = (path) => (path || "").split(/[\\/]/).pop();

let toastTimer = 0;
function toast(text, bad) {
  status(text, bad);
  const t = $("toast");
  t.textContent = text;
  t.className = "show" + (bad ? " bad" : "");
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => (t.className = ""), bad ? 6000 : 2600);
}

function status(text, bad) {
  $("statusText").textContent = text;
  $("status").classList.toggle("bad", !!bad);
}

const store = {
  get(key, fallback) { try { const v = localStorage.getItem("holy." + key); return v === null ? fallback : JSON.parse(v); } catch { return fallback; } },
  set(key, value) { try { localStorage.setItem("holy." + key, JSON.stringify(value)); } catch {} },
};

// ---- recent files --------------------------------------------------------------

const Recent = {
  list() { return store.get("recent", []).filter((r) => r && typeof r.path === "string"); },
  add(path, view) {
    const rest = Recent.list().filter((r) => r.path.toLowerCase() !== path.toLowerCase());
    store.set("recent", [{ path, view, t: Date.now() }, ...rest].slice(0, 12));
  },
  remove(path) { store.set("recent", Recent.list().filter((r) => r.path !== path)); },
  /** A file renamed by the tool: its entry follows it. */
  rename(from, to) { store.set("recent", Recent.list().map((r) => (r.path.toLowerCase() === from.toLowerCase() ? { ...r, path: to } : r))); },
};

function ago(t) {
  const s = (Date.now() - t) / 1000;
  if (s < 60) return "just now";
  if (s < 3600) return Math.floor(s / 60) + " min ago";
  if (s < 86400) return Math.floor(s / 3600) + " h ago";
  return Math.floor(s / 86400) + " d ago";
}

// ---- views ---------------------------------------------------------------------
//
// A view is { title, glyph, enter(), leave(), toolbar() -> [nodes], open(path) }.
// Only the current view's toolbar is in the top bar.

const views = {};
let current = null;

function defineView(name, def) { views[name] = def; }

function show(name) {
  if (!views[name]) return;
  if (current && current !== name && views[current].leave) views[current].leave();
  current = name;
  for (const sec of document.querySelectorAll(".view")) sec.hidden = sec.id !== "view-" + name;
  for (const b of document.querySelectorAll("#tabs button")) b.classList.toggle("on", b.dataset.view === name);
  document.body.className = "v-" + name;
  $("homeBtn").hidden = name === "home";
  refreshToolbar();
  views[name].enter && views[name].enter($("view-" + name));
}

function refreshToolbar() {
  const bar = $("toolbar");
  bar.replaceChildren();
  const def = current && views[current];
  if (def && def.toolbar) bar.append(...def.toolbar());
}

/** A top-bar button. */
function tb(glyph, label, onclick, opts = {}) {
  return h("button.tb", { onclick, disabled: !!opts.disabled, title: opts.title || label }, icon(glyph), label);
}
const tbsep = () => h("span.tbsep");

$("logoBtn").onclick = () => show("home");
$("homeBtn").onclick = () => show("home");
for (const b of document.querySelectorAll("#tabs button")) b.onclick = () => show(b.dataset.view);

// ---- licence -------------------------------------------------------------------

const Licence = { state: null, info: null };

const DISCORD_MARK = '<svg viewBox="0 0 24 24" fill="currentColor" aria-hidden="true"><path d="M20.32 4.37a19.8 19.8 0 0 0-4.89-1.52.07.07 0 0 0-.08.04c-.21.38-.44.86-.61 1.25a18.3 18.3 0 0 0-5.49 0 12.6 12.6 0 0 0-.62-1.25.08.08 0 0 0-.08-.04 19.7 19.7 0 0 0-4.88 1.52.07.07 0 0 0-.03.03C.53 9.05-.32 13.58.1 18.06a.08.08 0 0 0 .03.06 19.9 19.9 0 0 0 5.99 3.03.08.08 0 0 0 .08-.03c.46-.63.87-1.3 1.23-1.99a.08.08 0 0 0-.04-.11 13.1 13.1 0 0 1-1.87-.89.08.08 0 0 1-.01-.13l.37-.29a.07.07 0 0 1 .08-.01c3.93 1.79 8.18 1.79 12.06 0a.07.07 0 0 1 .08.01l.37.29a.08.08 0 0 1-.01.13c-.6.35-1.22.64-1.87.89a.08.08 0 0 0-.04.11c.36.7.77 1.36 1.22 1.99a.08.08 0 0 0 .09.03 19.8 19.8 0 0 0 6-3.03.08.08 0 0 0 .03-.06c.5-5.18-.84-9.67-3.55-13.66a.06.06 0 0 0-.03-.03zM8.02 15.33c-1.18 0-2.16-1.09-2.16-2.42 0-1.33.96-2.42 2.16-2.42 1.21 0 2.18 1.1 2.16 2.42 0 1.33-.96 2.42-2.16 2.42zm7.97 0c-1.18 0-2.15-1.09-2.15-2.42 0-1.33.95-2.42 2.15-2.42 1.21 0 2.18 1.1 2.16 2.42 0 1.33-.95 2.42-2.16 2.42z"/></svg>';

function discordButton(label, onclick, disabled) {
  const b = h("button.btn.big.discord", { onclick, disabled });
  b.innerHTML = DISCORD_MARK;
  b.append(label);
  return b;
}

// ---- keys and tiers ----------------------------------------------------------------
// A key gives a Discord account a tier for a time (Keys.cs). The tier sets how
// many D10 packs and picture packs can be made a day.

/** "2 days left", "5 hours left", "for good" - for a tier's end date. */
function tierEnds(t) {
  if (!t || !t.expires) return "for good";
  const ms = new Date(t.expires).getTime() - Date.now();
  if (ms <= 0) return "ran out";
  const hours = ms / 3600000;
  return hours < 1 ? "under an hour left" : hours < 48 ? Math.round(hours) + " hours left" : Math.round(hours / 24) + " days left";
}

/** How many of a limited feature ("d10" or "image") are left today; null = no limit. */
function quotaLeft(feature) {
  const t = Licence.state && Licence.state.tier;
  if (!t || t.daily < 0) return null;
  return Math.max(0, t.daily - ((t.used && t.used[feature]) || 0));
}

/** "2 of 3 left today" for a screen's foot line; "" when there's no limit. */
function quotaText(feature) {
  const left = quotaLeft(feature), t = Licence.state && Licence.state.tier;
  return left == null ? "" : `${left} of ${t.daily} left today (${t.name})`;
}

/** The box a key is pasted into. onDone runs once a key has been accepted. */
function keyEntry(onDone) {
  const input = h("input.field.keyin", { placeholder: "XXXX-XXXX-XXXX-XXXX-XXXX", spellcheck: "false", autocomplete: "off" });
  const note = h("div.keynote");
  const go = h("button.btn.pink", { text: "Use this key" });
  const send = async () => {
    const key = input.value.trim();
    if (!key) { note.textContent = "Paste your key first."; note.className = "keynote bad"; return; }
    go.disabled = true; note.textContent = "Checking the key…"; note.className = "keynote";
    const res = await Host.raw({ op: "license.key", key });
    go.disabled = false;
    if (res && res.ok) { note.textContent = ""; if (onDone) onDone(res.license); }
    else { note.textContent = (res && res.error) || "That key couldn't be used."; note.className = "keynote bad"; }
  };
  go.onclick = send;
  input.onkeydown = (ev) => { if (ev.key === "Enter") send(); };
  return h("div.keybox", {}, h("div.keyrow", {}, input, go), note);
}

/** Your Discord ID with a Copy button: a key is made for one account, so the seller needs this. */
function discordIdRow(user) {
  if (!user || !user.id) return null;
  const copy = h("button.linkbtn", { text: "Copy", onclick: async () => { try { await navigator.clipboard.writeText(user.id); copy.textContent = "Copied"; } catch { copy.textContent = user.id; } } });
  return h("div.who.idrow", {}, "Your Discord ID: ", h("b", { text: user.id }), " ", copy);
}

/** Entering a new key while logged in: to renew, or to move up a tier. */
function keyDialog() {
  const t = Licence.state && Licence.state.tier;
  const overlay = h("div.modalwrap", { onclick: (ev) => { if (ev.target === overlay) overlay.remove(); } });
  overlay.append(h("div.modal.keymodal", {},
    h("div.mhead", {}, icon("\uE8D7"), h("div", {}, h("h2", { text: "Enter a key" }),
      h("small", { text: t ? `You're on ${t.name} — ${tierEnds(t)}.` : "" }))),
    keyEntry(() => { overlay.remove(); toast("Key accepted — " + (Licence.state && Licence.state.tier ? Licence.state.tier.name : "thank you") + "."); show(current || "home"); }),
    discordIdRow(Licence.state && Licence.state.user),
    h("div.mnote", {}, h("span", { text: "A key is made for one Discord account and replaces the key you have now." })),
    h("div.mfoot", {}, h("button.btn", { text: "Close", onclick: () => overlay.remove() }))));
  document.body.append(overlay);
}

function renderLicence() {
  const s = Licence.state;
  renderAccount();
  const gate = $("gate");
  if (s && s.state === "licensed") { gate.hidden = true; return; }
  gate.hidden = false;
  const body = $("gateBody");
  body.replaceChildren();
  // Optional pieces (the shop button, the account line) are null when absent.
  const put = (...nodes) => body.append(...nodes.filter(Boolean));
  if (!s) { put(h("div.spinner")); return; }

  const who = s.user ? h("div.who", { text: "Logged in as " + s.user.username }) : null;
  const logout = h("button.btn.ghost", { text: "Use another account", onclick: () => Host.raw({ op: "license.logout" }) });
  const retry = h("button.btn", { onclick: () => Host.raw({ op: "license.refresh" }) }, icon(""), "Check again");
  const buy = s.canBuy ? h("button.btn.pink", { text: "Get a licence", onclick: () => Host.raw({ op: "license.buy" }) }) : null;

  switch (s.state) {
    case "waiting":
      put(h("div.spinner"), h("h2", { text: "Waiting for Discord" }),
        h("p", { text: "Finish logging in in the browser window that just opened, then come back here." }),
        h("button.btn", { text: "Cancel", onclick: () => Host.raw({ op: "license.cancel" }) }));
      break;
    case "checking":
      put(h("div.spinner"), h("h2", { text: "Checking your licence" }), h("p", { text: "One moment…" }));
      break;
    case "notInServer":
    case "noRole":
      if (s.keys)
        put(h("h2", { text: "Enter your key" }),
          h("p", { text: s.message || "This account doesn't have access yet." }),
          keyEntry(),
          discordIdRow(s.user),
          buy, h("div.row", {}, retry, logout), who);
      else
        put(h("h2", { text: "No licence on this account" }),
          h("p", { text: s.message || "This account doesn't have access yet." }),
          buy, h("div.row", {}, retry, logout), who);
      break;
    case "expired":
    case "error":
      put(h("h2", { text: s.state === "expired" ? "Can't check your licence" : "Something went wrong" }),
        h("p", { text: s.message || "Try again." }), h("div.row", {}, retry, logout), who);
      break;
    default:
      put(h("h2", { text: "Welcome to Holy GP Tool" }),
        h("p", { text: s.message || "Log in with the Discord account that has your licence." }),
        discordButton("Log in with Discord", () => Host.raw({ op: "license.login" })),
        buy ? h("div.row", {}, buy) : null);
  }
}

function renderAccount() {
  const box = $("account");
  box.replaceChildren();
  const s = Licence.state;
  if (!s || s.state !== "licensed" || !s.user) return;
  const u = s.user;
  const pic = u.avatar ? h("img.av", { src: u.avatar, alt: "" }) : h("span.av.ph", { text: u.username.slice(0, 1).toUpperCase() });
  box.append(h("div.acct", {},
    pic,
    h("div", {}, h("div.n", { text: u.username }),
      h("div.s" + (s.offline ? ".off" : ""), { title: s.tier ? `${s.tier.name} — ${tierEnds(s.tier)}. Click to enter a key.` : "", onclick: s.keys ? keyDialog : null, style: { cursor: s.keys ? "pointer" : "default" },
        text: s.offline ? "Offline" : s.tier ? s.tier.name + (s.tier.expires ? " · " + tierEnds(s.tier) : "") : "Licensed" })),
    h("button.out", { title: "Log out", text: "", onclick: () => Host.raw({ op: "license.logout" }) })));
}

Host.on("license", (data) => {
  Licence.state = data;
  renderLicence();
  // The counts on the screens that have a daily limit follow along.
  if (current === "d10" && typeof d10Render === "function") d10Render();
  if (current === "cloudbuild" && typeof cbRender === "function" && !cb.busy) cbRender();
  if (current === "home") show("home");
  openPendingStartup();
});

/** The file the exe was started with, waiting for the licence to be confirmed. */
let pendingStartup = null;

async function openPendingStartup() {
  const path = pendingStartup;
  if (!path || !Licence.state || Licence.state.state !== "licensed") return;
  pendingStartup = null;
  const view = /(^|[\\/])cloud[^\\/]*\.xml$/i.test(path) ? "clouds"
    : /\.xml$/i.test(path) ? "timecycle"
    : /\.(ytd|ydr|ydd|yft|rpf)$/i.test(path) ? "textures" : null;
  if (view) await openRecent({ path, view });
}

// ---- updates ---------------------------------------------------------------------
// The app checks the published update.json itself; this only shows what it found.

let updateState = null;
let updateDismissed = "";

function renderUpdate() {
  const u = updateState;
  const box = $("update");
  const show = u && (u.state === "available" || u.state === "downloading" || u.state === "ready" || (u.state === "error" && u.version))
    && (u.required || updateDismissed !== u.version || u.state !== "available");
  box.hidden = !show;
  if (!show) return;
  box.className = u.required ? "required" : "";
  const mb = u.size ? ` · ${(u.size / 1048576).toFixed(0)} MB` : "";
  let action;
  if (u.state === "downloading") {
    action = h("div.upbar", {}, h("div", { style: { width: Math.round(u.progress * 100) + "%" } }), h("span", { text: `Downloading… ${Math.round(u.progress * 100)}%` }));
  } else if (u.state === "ready") {
    action = h("div.upmsg", { text: "Installed — restarting…" });
  } else {
    action = h("div.uprow", {},
      h("button.btn.pink", { onclick: () => Host.raw({ op: "app.update.install" }) }, icon(""), "Update now"),
      u.required ? null : h("button.btn.ghost", { text: "Later", onclick: () => { updateDismissed = u.version; renderUpdate(); } }));
  }
  box.replaceChildren(h("div.upcard", {},
    h("div.uphead", {}, icon(""),
      h("div", {}, h("b", { text: (u.required ? "Required update " : "Update ") + u.version }),
        h("small", { text: `You have ${u.current}${mb}` }))),
    u.notes ? h("div.upnotes", { text: u.notes }) : null,
    u.required && u.state === "available" ? h("div.upmsg", { text: "This update is needed to keep using Holy GP Tool." }) : null,
    u.state === "error" ? h("div.upmsg.bad", { text: u.message }) : null,
    action));
}

Host.on("update", (u) => { updateState = u; renderUpdate(); });

async function checkForUpdates() {
  const u = await Host.raw({ op: "app.update.check" });
  if (!u || !u.ok) return;
  updateState = u; updateDismissed = ""; renderUpdate();
  if (u.state === "off") toast("Updates aren't set up in this build.");
  else if (u.state !== "available") toast(u.message || "You're on the latest version.");
}

// ---- home ----------------------------------------------------------------------

const TOOLS = [
  { view: "timecycle", glyph: "", title: "Timecycle Editor",
    text: "Edit weather presets, sky colours, lighting and post effects across the whole day.",
    points: ["Every time of day side by side", "Global & Urban regions", "Live sky preview"] },
  { view: "clouds", glyph: "", title: "Cloud XMLs",
    text: "Tune clouds.xml and cloudkeyframes.xml without digging through the XML.",
    points: ["Cloud hats and their settings", "Cloud keyframes across the day", "Save straight back to your pack"] },
  { view: "textures", glyph: "", title: "Textures",
    text: "Open a .ytd or a whole .rpf, see every texture and swap any of them for your own PNG or DDS.",
    points: ["Opens .rpf archives, nested ones too", "Replace with PNG, JPG or DDS", "Saves straight back into the archive"] },
  { view: "newpack", glyph: "\uE710", title: "New pack", go: "Start a pack →",
    text: "Make a whole new graphics pack from the game's own default look — no existing pack needed.",
    points: ["A timecycle for every weather", "Day & night, all day or all night", "Opens ready to colour"] },
  { view: "d10", glyph: "\uE734", title: "D10 packs", go: "Make a pack →",
    text: "One click makes a full day-and-night pack with a brand new sky — realistic or playful.",
    points: ["Water, grass and bushes all left in", "A new sky every click", "Sun and moon stay the game's"] },
  { view: "cloudrpf", glyph: "\uE753", title: "Clouds from an archive", go: "Pick clouds →",
    text: "Open any clouds.rpf, pick its cloud hats and sky, and add them to the pack you're making.",
    points: ["Reads .rpf archives, no OpenIV", "Pick exactly which clouds", "Makes the pack's clouds.rpf for you"] },
  { view: "cloudbuild", glyph: "\uE91B", title: "Cloud builder", go: "Build a cloud →",
    text: "Turn any picture — a logo, text, a photo — into your own cloud, in the right size and format.",
    points: ["Drop a picture, shape it with sliders", "Makes the textures a cloud needs", "Saved to your clouds, ready for a pack"] },
  { view: "meteors", glyph: "\uE734", title: "Shooting stars", go: "Add shooting stars →",
    text: "Shooting stars across the night sky, on a Northern Lights sky pack you have.",
    points: ["Your colour, trail and speed", "Watch it play before you install", "Your other packs stay as they are"] },
  { view: "ufos", glyph: "\uE734", title: "UFOs & twinkling stars", go: "Add UFOs →",
    text: "Saucers in the night sky with chasing lights, a tractor beam and lasers, plus twinkling stars, on a Northern Lights sky pack you have.",
    points: ["Hovering saucer and a fly-by firing lasers", "Sharp twinkling stars, or stars on their own", "Watch it play before you install"] },
  { view: "dragon", glyph: "\uE734", title: "Dragon & crystal pillars", go: "Add the dragon →",
    text: "A dragon flying round a floating island of glowing crystal pillars high over Los Santos, day and night, on a Northern Lights sky pack you have.",
    points: ["Real 3D dragon, wings beating as it flies", "Your colours, size and flight loop", "Spin round it in the preview before you install"] },
  { view: "genjutsu", glyph: "\uE734", title: "Red moon genjutsu", go: "Make the red world →",
    text: "A giant cracked blood-red moon with dark cloud swirling round it, wooden crosses with torn banners round the city and crows frozen in the sky, on a Northern Lights sky pack you have.",
    points: ["3D moon, crosses, banners and crows", "One click blood-red sky", "Look round it in the preview before you install"] },
  { view: "fireworks", glyph: "", title: "Fireworks", go: "Add fireworks →",
    text: "A firework going up and bursting far off in the night sky, on a Northern Lights sky pack you have.",
    points: ["Your colours, size and crackle", "One or two far off, not everywhere", "Watch it play before you install"] },
  { view: "blockclouds", glyph: "\uE753", title: "Colour-changing clouds", go: "Make the clouds →",
    text: "Big 3D block clouds across the night sky, with your colours sweeping through them.",
    points: ["Any colours, in any order", "Block size, cloud size and spacing", "Watch them play before you install"] },
  { view: "aurora", glyph: "\uE706", title: "Northern lights", go: "Colour the lights →",
    text: "Northern lights in your own colours, on a Northern Lights sky pack you have.",
    points: ["One colour, or two bottom to top", "Watch them move before you install", "Shape and movement stay the same"] },
  { view: "optimise", glyph: "\uE945", title: "Optimiser", go: "Boost FPS →",
    text: "More frames out of any pack: take out the water, grass, ambient occlusion and more.",
    points: ["Shows what the pack has now", "Pick exactly what to remove", "Restore puts it all back"] },
  { view: "pack", glyph: "\uE8B7", title: "Export pack",
    text: "Turn your pack folder into a small .zip to share — only the graphics files, nothing else.",
    points: ["Leaves out FiveM's own program files", "No backups, caches or leftovers", "Add your .rpf files from mods"] },
];

let restoreDismissed = false;

defineView("home", {
  enter(root) {
    const recent = Recent.list();
    const page = h("div.home");

    if (recent.length && !restoreDismissed) {
      const last = recent[0];
      page.append(h("div.banner", {},
        h("span", {}, "Reopen ", h("b", { text: fileName(last.path) }), " from your last session?"),
        h("button.btn.pink", { text: "Reopen", onclick: () => openRecent(last) }),
        h("button.btn", { text: "Start fresh", onclick: () => { restoreDismissed = true; show("home"); } })));
    }

    page.append(h("div.hero", {},
      h("img", { src: "logo.png", alt: "Holy", draggable: "false" }),
      h("h1", { text: "GP Tool" }),
      h("p", { text: "Everything you need to make a graphics pack for FiveM." })));

    page.append(h("div.cards", {}, TOOLS.map((t) =>
      h("div.card", { onclick: () => show(t.view) },
        h("div.ci", {}, icon(t.glyph)),
        h("h3", { text: t.title }),
        h("p", { text: t.text }),
        h("ul", {}, t.points.map((p) => h("li", { text: p }))),
        h("div.go", { text: t.go || "Open editor →" })))));

    if (recent.length) {
      page.append(h("div.homesec", {}, h("h4", { text: "Recent files" }),
        h("div.recent", {}, recent.slice(0, 6).map((r) => {
          const tool = TOOLS.find((t) => t.view === r.view);
          return h("div.ritem", { title: r.path, onclick: () => openRecent(r) },
            icon(tool ? tool.glyph : ""),
            h("span.rn", { text: fileName(r.path) }),
            h("span.rk", { text: tool ? tool.title : "" }),
            h("span.rw", { text: ago(r.t) }),
            h("button.rx", { title: "Remove from this list", text: "",
              onclick: (ev) => { ev.stopPropagation(); Recent.remove(r.path); show("home"); } }));
        }))));
    }

    const tier = Licence.state && Licence.state.tier;
    if (tier) page.append(h("div.hometier", {},
      h("b", { text: tier.name }), " · " + tierEnds(tier) +
        (tier.daily < 0 ? " · no daily limits" : ` · today: ${quotaLeft("d10")} of ${tier.daily} D10 packs and ${quotaLeft("image")} of ${tier.daily} picture packs left`) + " · ",
      h("button.linkbtn", { text: "Enter a key", onclick: keyDialog })));
    page.append(h("div.homefoot", {},
      Licence.info ? `${Licence.info.product} · v${Licence.info.version} · ` : "",
      h("button.linkbtn", { text: "Check for updates", onclick: checkForUpdates })));
    root.replaceChildren(page);
  },
});

async function openRecent(r) {
  show(r.view);
  const def = views[r.view];
  if (def && def.open) await def.open(r.path);
}

// ---- tools not built yet ---------------------------------------------------------

function comingSoon(name, glyph, title, text) {
  defineView(name, {
    enter(root) {
      if (root.childElementCount) return;
      root.append(h("div.empty", {}, h("div", {},
        h("div.ei", { text: glyph }), h("h2", { text: title }), h("p", { text: text }))));
    },
  });
}


// ---- start -----------------------------------------------------------------------

document.addEventListener("keydown", (ev) => {
  if (ev.ctrlKey && ev.key.toLowerCase() === "h") { ev.preventDefault(); show("home"); }
});

// Files dropped on the window must not navigate the webview away. An .rpf or .ytd
// dropped anywhere is opened straight away - read where it lies, nothing saved or
// copied first (pictures are left to the drop areas that take them).
document.addEventListener("dragover", (ev) => ev.preventDefault());
document.addEventListener("drop", (ev) => {
  ev.preventDefault();
  const files = [...((ev.dataTransfer && ev.dataTransfer.files) || [])].filter((f) => /\.(rpf|ytd|ydr|ydd|yft)$/i.test(f.name));
  const wv = window.chrome && window.chrome.webview;
  if (!files.length) return;
  if (wv && wv.postMessageWithAdditionalObjects) wv.postMessageWithAdditionalObjects("holy-drop", files);
  else { log("drop: this app window can't take dropped files"); toast("Dropping files isn't supported here — use Open instead.", true); }
});

/** A dropped archive or texture dictionary. On New pack an .rpf becomes the new pack's
 *  clouds; anywhere else it opens in Clouds from an archive (or, with no clouds in it,
 *  in the Textures editor), and a .ytd opens in the Textures editor. */
Host.on("drop", async (data) => {
  const path = data && data.paths && data.paths.find((p) => /\.(rpf|ytd|ydr|ydd|yft)$/i.test(p));
  if (!path) { toast("That file couldn't be opened — use Open instead.", true); return; }
  toast("Opening " + fileName(path) + "…");
  if (/\.(ytd|ydr|ydd|yft)$/i.test(path)) { show("textures"); await txOpen(path); return; }
  if (current === "newpack" && typeof npSetClouds === "function") { npSetClouds(path); return; }
  show("cloudrpf");
  await crOpen(path);
  if (!crClouds().length) { show("textures"); await txOpen(path); }
});

(async () => {
  renderLicence();
  const up = await Host.raw({ op: "app.update.state" });
  if (up && up.ok) { updateState = up; renderUpdate(); }
  const info = await Host.raw({ op: "app.info" });
  if (info && info.ok) { Licence.info = info; $("statusRight").textContent = "v" + info.version; }
  const lic = await Host.raw({ op: "license.state" });
  if (lic && lic.ok) { Licence.state = lic.license; renderLicence(); }
  show("home");

  // A file dropped on the exe (or "Open with") goes straight to its tool -
  // once the licence check has passed, which can finish after start-up.
  const start = await Host.raw({ op: "host.startupPath" });
  if (start && start.ok && start.path) {
    pendingStartup = start.path;
    openPendingStartup();
  }
})();
