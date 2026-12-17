"use strict";
/* Timecycle editor.
 *
 *   left    search, weather presets (cycles), parameter groups
 *   middle  preset header (region, edit-all-times), every setting x every time
 *   right   sky preview, time picker, copy-a-time tools
 */

const ALL = "*";                 // every region (and "every time" for the time picker)
const TIMES_13 = ["00:00", "05:00", "06:00", "07:00", "09:00", "12:00", "16:00", "17:00", "18:00", "19:00", "20:00", "21:00", "22:00"];

const tc = {
  info: null,          // tc.info reply: path, dirty, cycles, keyframes...
  cycle: "",
  region: "",
  groups: [],          // tc.params reply
  group: null,         // selected group name, null = all
  search: "",
  time: 5,             // picked time of day
  allTimes: false,     // edits write the whole day
  tech: store.get("tc.tech", false),
  tab: store.get("tc.tab", "sky"),   // which part of the look is showing (TC_TABS)
  lockSun: store.get("tc.lockSun", true),   // locking a time holds the sun in place too
  lockClouds: store.get("tc.lockClouds", true),   // ...and holds the clouds still (no turning, drifting or swapping)
  type: null,          // pack.type reply for the open file's pack: {type, saved, files, allDay}
  dnFrom: store.get("tc.dnFrom", "day"),       // building a day and night: the pack's look is its "day" or its "night"
  dnStrength: store.get("tc.dnStrength", 100), // ...and how much of the game's change through the day it gets, %
  open: new Set(),     // rows with their tools showing
  collapsed: new Set(store.get("tc.collapsed", [])),
  root: null,
};

const tcLabels = () => {
  const n = tc.info ? tc.info.keyframes : 13;
  if (n === 13) return TIMES_13;
  return Array.from({ length: n }, (_, i) => String(Math.round((i * 24) / n)).padStart(2, "0") + ":00");
};

// ---- talking to the app ----------------------------------------------------------

async function tcOpen(path) {
  if (!path) {
    const pick = await request({ op: "host.openDialog", filter: "timecycle", title: "Open a timecycle" });
    if (!pick || pick.cancelled) return;
    path = pick.path;
  }
  if (tc.info && tc.info.dirty && !(await confirmHost("Discard the unsaved changes to " + fileName(tc.info.path) + "?"))) return;
  const info = await request({ op: "tc.open", path });
  if (!info) return;
  tc.info = info;
  tc.cycle = info.cycles[0] ? info.cycles[0].name : "";
  tc.region = tcDefaultRegion();
  tc.time = Math.min(tc.time, info.keyframes - 1);
  tc.open.clear();
  Recent.add(path, "timecycle");
  Host.raw({ op: "host.setTitle", title: fileName(path) + " — Holy GP Tool" });
  await tcReload();
  tcLoadType();
  toast(`Opened ${info.cycles.length} weather preset${info.cycles.length === 1 ? "" : "s"}` +
    (info.warnings.length ? ` — ${info.warnings.length} warning(s)` : ""), info.warnings.length > 0);
}

// ---- pack type: day and night / all day / all night ------------------------------------

const TC_TYPES = [["cycle", "Day & night"], ["day", "All day"], ["night", "All night"]];

async function tcLoadType() {
  tc.type = null;
  if (tc.info && tc.info.path) {
    const res = await Host.raw({ op: "pack.type", path: tc.info.path });
    if (res && res.ok) tc.type = res;
  }
  tcRenderType();
}

/** The whole pack to another type (PackMode.cs): All day and All night are the
 *  pack's own midday / midnight look at every time; Day & night brings the full
 *  day back from the copy kept when it was switched away. */
async function tcSetType(type) {
  if (!tc.info || !tc.info.path || !tc.type || tc.type.type === type) return;
  const name = TC_TYPES.find((t) => t[0] === type)[1];
  const what = type === "cycle"
    ? "The pack goes back to changing through the day, from the day-and-night version that was kept when it was switched."
    : `Every weather of the pack gets its ${type === "day" ? "12:00 (midday)" : "00:00 (midnight)"} look at every time, and its clouds too` +
      (tc.lockSun ? ", with the sun held in place" : "") + (tc.lockClouds ? ", and the clouds held still" : "") + ". The day-and-night version is kept, so you can switch back or to the other one later.";
  if (!(await confirmHost(`Make this pack ${name}?\n\n${what}\n\n` +
    (tc.info.dirty ? "Your unsaved changes are saved first. " : "") + `All ${tc.type.files} weather file${tc.type.files === 1 ? "" : "s"} are changed and saved straight away.`))) return;
  if (tc.info.dirty && !(await request({ op: "tc.save", path: tc.info.path }))) return;
  const res = await request({ op: "pack.setType", path: tc.info.path, type, sun: !!tc.lockSun, clouds: type === "cycle" ? undefined : !!tc.lockClouds, gta: store.get("newpack.gta", "") || undefined });
  if (!res) { await tcLoadType(); return; }
  // The files changed on disk: read the open one again.
  const info = await request({ op: "tc.open", path: tc.info.path });
  if (info) { tc.info = info; await tcReload(); refreshToolbar(); }
  await tcLoadType();
  toast(res.note || `The pack is now ${name} — ${res.files} weather file${res.files === 1 ? "" : "s"} saved. Restart FiveM to see it.`);
}

/** A day and night for a pack made all day (or all night) somewhere else (DayNight.cs): its own
 *  look at midday (or midnight), the rest of the day following the game's own day and night. */
async function tcMakeDayNight() {
  if (!tc.info || !tc.info.path || !tc.type) return;
  const night = tc.dnFrom === "night", pct = tc.dnStrength;
  if (!(await confirmHost(`Give this pack a day and night?\n\nIts look is kept as its ${night ? "midnight" : "midday"}, and every setting it holds the same all day ` +
    `follows the game's own day and night (${pct}% of it) - darker at night, warmer at dawn and dusk. Settings the pack already changes through the day are left as they are. ` +
    `A time.xml with only one time of day in it is swapped for the game's.\n\n` + (tc.info.dirty ? "Your unsaved changes are saved first. " : "") +
    `All ${tc.type.files} weather file${tc.type.files === 1 ? "" : "s"} are changed and saved; a backup of each is kept.`))) return;
  if (tc.info.dirty && !(await request({ op: "tc.save", path: tc.info.path }))) return;
  const res = await request({ op: "pack.makeDayNight", path: tc.info.path, strength: pct / 100, night, gta: store.get("newpack.gta", "") || undefined });
  if (!res) { await tcLoadType(); return; }
  const info = await request({ op: "tc.open", path: tc.info.path });
  if (info) { tc.info = info; await tcReload(); refreshToolbar(); }
  await tcLoadType();
  toast(`Day and night made — ${res.settings} setting${res.settings === 1 ? "" : "s"} in ${res.files} file${res.files === 1 ? "" : "s"}` + (res.timeXml ? `; ${res.timeXml}` : "") + ". Restart FiveM to see it.");
}

function tcRenderType() {
  if (typeof liveRender === "function") liveRender();   // the panel above it is rebuilt with the page
  const box = $("tcType");
  if (!box) return;
  if (!tc.info || !tc.type) { box.replaceChildren(); return; }
  const t = tc.type;
  // A pack made all day elsewhere: nothing kept to switch back to, so offer to build its night.
  const canBuild = t.allDay && !t.saved;
  const hint = t.type === "locked"
    ? "This pack is locked to one look, with no day-and-night version saved, so its type can't be switched here."
    : t.type === "cycle" ? "Pick All day or All night to keep just that look at every time. The full day is kept so you can come back."
    : `Showing its ${t.type === "day" ? "midday" : "midnight"} look at every time. The day-and-night version is kept.`;
  const strengthOut = h("b", { text: tc.dnStrength + "%" });
  box.replaceChildren(
    h("div.sidehead", { text: "Pack type" }),
    h("div.tctype", {},
      h("div.seg2", {}, TC_TYPES.map(([id, text]) => h("button" + (t.type === id && !canBuild ? ".on" : ""), { text, disabled: t.type === "locked", onclick: () => tcSetType(id) }))),
      h("div.genhint", { text: canBuild
        ? "This pack looks the same all day (made that way, not by this tool), so there's no day-and-night version to switch to. Build one: its look stays, and the rest of the day follows the game's own day and night."
        : hint }),
      canBuild ? h("div.tcdn", {},
        h("div.seg2", {}, [["day", "Its look is daytime"], ["night", "Its look is night"]].map(([id, text]) =>
          h("button" + (tc.dnFrom === id ? ".on" : ""), { text, title: id === "day" ? "An all-day pack: its look is kept as midday, and evening and night are made darker from it." : "An all-night pack: its look is kept as midnight, and the day is made brighter from it.",
            onclick: () => { tc.dnFrom = id; store.set("tc.dnFrom", id); tcRenderType(); } }))),
        h("label.cxq", { title: "How much of the game's change through the day the pack gets. 100% = as dark at night (and as warm at dawn and dusk) as the game; less keeps the night closer to the pack's own look." },
          h("span", {}, "Night strength ", strengthOut),
          h("input", { type: "range", min: "20", max: "100", step: "5", value: tc.dnStrength,
            oninput: (ev) => { tc.dnStrength = +ev.target.value; store.set("tc.dnStrength", tc.dnStrength); strengthOut.textContent = tc.dnStrength + "%"; } })),
        h("button.btn.pink", { onclick: tcMakeDayNight }, "Give it a day and night")) : null));
}

async function confirmHost(message) {
  const r = await Host.raw({ op: "host.confirm", message });
  return !!(r && r.yes);
}

/** Every region at once when the weather has more than one: the game uses GLOBAL
 *  out in the country and URBAN in the city, so an edit to only one of them
 *  doesn't show in the other half of the map. */
function tcDefaultRegion() {
  const c = tc.info && tc.info.cycles.find((x) => x.name === tc.cycle);
  if (!c || !c.regions.length) return "";
  return c.regions.length > 1 ? ALL : c.regions[0];
}

async function tcReload() {
  const res = await request({ op: "tc.params", cycle: tc.cycle, region: tc.region });
  if (!res) return;
  tc.groups = res.groups;
  if (tc.group && !tc.groups.some((g) => g.name === tc.group)) tc.group = null;
  tcRender();
}

function tcTookInfo(info) {
  if (!info) return;
  tc.info = info;
  refreshToolbar();
  tcRenderHead();
  if (typeof liveTouch === "function") liveTouch();   // an edit: to the game too, if live preview is on
}

/** Writes new whole-day values for some variables as one undo step. */
async function tcWrite(changes) {
  const info = await request({ op: "tc.set", cycle: tc.cycle, region: tc.region, changes });
  if (!info) return false;
  // Keep the local copy in step so the grid doesn't need a reload.
  for (const g of tc.groups) for (const e of g.entries) e.members.forEach((m, i) => { if (changes[m]) e.values[i] = changes[m].slice(); });
  for (const g of tc.groups) for (const e of g.entries) e.flat = e.values.every((v) => v.every((x) => Math.abs(x - v[0]) < 1e-9));
  tcTookInfo(info);
  tcDrawSky();
  return true;
}

/** New values for one entry at one time (or the whole day with Edit all times). */
function tcValuesAt(entry, memberIndex, time, value) {
  const next = entry.values[memberIndex].slice();
  if (tc.allTimes) next.fill(value); else next[time] = value;
  return next;
}

async function tcSave(asCopy) {
  if (!tc.info) return;
  let path = tc.info.path;
  if (asCopy || !path) {
    const pick = await request({ op: "host.saveDialog", filter: "timecycle", path: tc.info.path });
    if (!pick || pick.cancelled) return;
    path = pick.path;
  }
  const info = await request({ op: "tc.save", path });
  if (!info) return;
  tcTookInfo(info);
  Recent.add(path, "timecycle");
  toast("Saved " + fileName(path));
}

async function tcUndo(redo) {
  const info = await request({ op: redo ? "tc.redo" : "tc.undo" });
  if (!info) return;
  if (info.changed) { tc.info = info; await tcReload(); refreshToolbar(); toast(redo ? "Redone" : "Undone"); }
}

async function tcBulk(entry, op, amount) {
  const info = await request({ op: "tc.bulk", cycle: tc.cycle, region: tc.region, members: entry.members, op, amount, index: tc.time });
  if (!info) return;
  tc.info = info;
  await tcReload();
  refreshToolbar();
}

async function tcCopyTime(from, to, what) {
  const labels = tcLabels();
  const where = tc.region === ALL ? "every region" : tc.region;
  const msg = to.length > 1
    ? `Copy every setting at ${labels[from]} onto all ${to.length} other times in ${where}?\n\nThe whole day will look like ${labels[from]}. You can undo this.`
    : `Copy every setting at ${labels[from]} onto ${labels[to[0]]} in ${where}?\n\nYou can undo this.`;
  if (!(await confirmHost(msg))) return;
  const info = await request({ op: "tc.copyTime", cycle: tc.cycle, region: tc.region, from, to });
  if (!info) return;
  tc.info = info;
  await tcReload();
  refreshToolbar();
  toast(what || `${labels[to[0]]} now matches ${labels[from]}`);
  return true;
}

/** "Use this time's look at every time": the timecycle, and the pack's clouds too -
 *  their light has its own values per hour, so a locked timecycle alone still
 *  goes bright white by day. */
async function tcLockLook() {
  if (!tc.info || !tc.info.path) return;
  const labels = tcLabels(), at = labels[tc.time];
  const m = /^(\d+):(\d+)/.exec(at || "");
  const hour = m ? +m[1] + +m[2] / 60 : 12;
  // The whole pack, not only what's open: the game shows whichever weather the
  // server has, in the city and out of it, so one weather or one region left
  // as it was is a pack that still changes through the day.
  if (!(await confirmHost(`Lock the whole pack to ${at}?\n\nEvery setting gets its ${at} value at every time — in this weather and every other weather of the pack, in every region — and the pack's clouds are locked to ${at} too.\n\n${tc.lockSun ? `The sun is held where it is at ${at} as well, so the light and shadows stop moving.` : "The sun is left to rise and set."}${tc.lockClouds ? "\n\nThe clouds are held still too: they stop turning round the sky, drifting and swapping to other clouds." : ""}\n\nThe files are saved straight away. Their originals are kept in the backups folder.`))) return;
  const info = await request({ op: "tc.lockTime", hour, allFiles: true, sun: !!tc.lockSun, clouds: !!tc.lockClouds });
  if (!info) return;
  const others = info.results || [];
  const failed = others.filter((r) => r.error);
  const saved = await request({ op: "tc.save", path: tc.info.path });
  tc.info = saved || info;
  await tcReload();
  refreshToolbar();
  const clouds = await Host.raw({ op: "cx.lockTime", path: tc.info.path, hour });
  const cloudNote = clouds && clouds.ok && clouds.done ? "clouds locked too" : "clouds not locked" + (clouds && clouds.why ? ": " + clouds.why : "");
  toast(`Locked to ${at} and saved — this file${others.length ? ` and ${others.length - failed.length} other weather file${others.length - failed.length === 1 ? "" : "s"}` : ""}, every region; ${cloudNote}.` +
    (failed.length ? ` ${failed.length} file${failed.length === 1 ? "" : "s"} couldn't be changed: ${failed.map((r) => r.target).join(", ")}.` : "") +
    (tc.lockSun ? " The sun is held in place too." : " The sun still rises and sets.") +
    (tc.lockClouds ? (info.cloudsHeld ? " The clouds stand still." : " The clouds couldn't be held still" + (info.cloudsWhy ? ": " + info.cloudsWhy : "") + ".") : " The clouds still move."), failed.length > 0 || !saved);
}

// ---- colour ----------------------------------------------------------------------
// Timecycle colours are HDR (components above 1 glow). The swatch shows the hue
// scaled into range; the picker keeps the brightness as a separate "intensity".

const clamp01 = (v) => Math.max(0, Math.min(1, v));
function rgbToHex(rgb) {
  const peak = Math.max(1, ...rgb);
  return "#" + rgb.map((v) => Math.round(clamp01(v / peak) * 255).toString(16).padStart(2, "0")).join("");
}
function hexToRgb(hex) {
  const m = /^#?([0-9a-f]{6})$/i.exec(hex.trim());
  if (!m) return null;
  const n = parseInt(m[1], 16);
  return [(n >> 16) & 255, (n >> 8) & 255, n & 255].map((v) => v / 255);
}

let pickerEl = null;
function closePicker() { if (pickerEl) { pickerEl.remove(); pickerEl = null; } }

function openPicker(anchor, rgb, onApply) {
  closePicker();
  const peak = Math.max(1, ...rgb);
  const hexIn = h("input.field.mono", { value: rgbToHex(rgb), maxlength: "7", spellcheck: "false" });
  const colorIn = h("input", { type: "color", value: rgbToHex(rgb) });
  const intIn = h("input.field", { type: "number", step: "0.1", min: "0", value: String(Math.round(peak * 100) / 100) });
  const preview = h("div.pkprev", { style: { background: rgbToHex(rgb) } });
  const exact = rgb.map((v) => h("input.field", { type: "number", step: "0.01", value: String(Math.round(v * 10000) / 10000) }));

  const fromHex = () => {
    const base = hexToRgb(hexIn.value);
    if (!base) return null;
    const k = Math.max(0, parseFloat(intIn.value) || 1);
    return base.map((v) => Math.round(v * k * 1e6) / 1e6);
  };
  colorIn.oninput = () => { hexIn.value = colorIn.value; preview.style.background = colorIn.value; syncExact(); };
  hexIn.oninput = () => { if (hexToRgb(hexIn.value)) { colorIn.value = hexIn.value.startsWith("#") ? hexIn.value : "#" + hexIn.value; preview.style.background = colorIn.value; syncExact(); } };
  intIn.oninput = syncExact;
  function syncExact() { const v = fromHex(); if (v) v.forEach((x, i) => (exact[i].value = String(Math.round(x * 10000) / 10000))); }

  pickerEl = h("div.picker", { onclick: (ev) => ev.stopPropagation() },
    h("div.pkrow", {}, preview, colorIn, hexIn),
    h("label.pkrow", {}, h("span", { text: "Intensity" }), intIn, h("small", { text: "above 1 glows" })),
    h("div.pkrow.rgb", {}, ...exact.map((e, i) => h("label", {}, h("span", { text: "RGB"[i] }), e))),
    h("div.pkrow.end", {},
      h("button.btn.ghost", { text: "Cancel", onclick: closePicker }),
      h("button.btn", { text: "Use exact RGB", onclick: () => { onApply(exact.map((e) => parseFloat(e.value) || 0)); closePicker(); } }),
      h("button.btn.pink", { text: "Apply", onclick: () => { const v = fromHex(); if (v) onApply(v); closePicker(); } })));
  document.body.append(pickerEl);
  const r = anchor.getBoundingClientRect();
  const w = pickerEl.offsetWidth, ht = pickerEl.offsetHeight;
  pickerEl.style.left = Math.max(8, Math.min(innerWidth - w - 8, r.left + r.width / 2 - w / 2)) + "px";
  pickerEl.style.top = (r.bottom + ht + 8 < innerHeight ? r.bottom + 6 : Math.max(8, r.top - ht - 6)) + "px";
  hexIn.focus();
  hexIn.select();
}
document.addEventListener("click", closePicker);
document.addEventListener("keydown", (ev) => { if (ev.key === "Escape") closePicker(); });

// ---- rendering: layout -------------------------------------------------------------

function tcLayout(root) {
  root.replaceChildren(
    h("div.tc", {},
      h("aside.tcside", {},
        h("div.searchbox", {}, icon(""),
          h("input.field#tcSearch", { placeholder: "Search settings… (Ctrl F)", spellcheck: "false", oninput: (ev) => { tc.search = ev.target.value; tcRenderGrid(); } })),
        h("div.sidehead", { text: "Weather presets" }),
        h("div.cycles#tcCycles"),
        h("div.sidehead", {}, "Parameters", h("span.count#tcTotal")),
        h("div.groups#tcGroups")),
      h("section.tcmain", {},
        h("div.tchead#tcHead"),
        h("div.tcnotes#tcNotes"),
        h("div.tcgridwrap#tcGrid")),
      h("aside.tcright", {},
        h("div.sidehead", {}, "Live preview", h("span.grow"),
          h("button.play#tcPlay", { title: "Play through the day", text: "", onclick: tcTogglePlay }),
          h("span.pvtime#tcPvTime")),
        h("canvas#tcSky", { width: 560, height: 336 }),
        h("div.pvnote", { text: "A sketch of the sky colours at the picked time." }),
        h("div.sidehead", { text: "Time of day" }),
        h("div.times#tcTimes"),
        h("button.btn.wide#tcLockAll", { onclick: tcLockLook, title: "Locks the whole pack to this time: every weather, every region and the clouds, saved straight away" },
          icon(""), "Use this look at every time"), h("label.check.locksun", { title: "On: locking a time also pins the sun where it is at that time, so the light and shadows don't turn with the clock. Off: a pack locked this way before gets its moving sun back the next time you lock it." }, h("input", { type: "checkbox", checked: tc.lockSun, onchange: (ev) => { tc.lockSun = ev.target.checked; store.set("tc.lockSun", tc.lockSun); } }), "Hold the sun in place too"), h("label.check.locksun", { title: "On: locking a time also stops the clouds moving - no slow turning round the sky, no drifting, no swapping to other clouds - so the sky looks exactly the same the whole time. Off: the clouds' own movement is put back (if the tool stopped it before)." }, h("input", { type: "checkbox", checked: tc.lockClouds, onchange: (ev) => { tc.lockClouds = ev.target.checked; store.set("tc.lockClouds", tc.lockClouds); } }), "Hold the clouds still too"),
        h("div#tcLive"),
        h("div#tcType"),
        h("div#tcPhoto"),
        h("div#tcSnow"),
        h("div#tcRain"),
        h("div#tcLightning"),
        h("div#tcGen"),
        h("div.sidehead", { text: "Copy one time onto another" }),
        h("div.copyrow", {},
          h("select.field#tcFrom"), h("span.i.arrow", { text: "" }), h("select.field#tcTo"),
          h("button.btn", { text: "Copy", onclick: () => tcCopyTime(+$("tcFrom").value, [+$("tcTo").value]) })),
        h("div.tips", {},
          h("div", {}, h("kbd", { text: "Ctrl O" }), " open  ", h("kbd", { text: "Ctrl S" }), " save"),
          h("div", {}, h("kbd", { text: "Ctrl Z" }), " undo  ", h("kbd", { text: "Ctrl Y" }), " redo"),
          h("div", { text: "Click a time in the grid header to pick it." })))));
}

function tcRender() {
  if (!tc.root) return;
  if (!tc.info) { tcRenderEmpty(); return; }
  if (!$("tcGrid")) tcLayout(tc.root);
  tcRenderSide();
  tcRenderHead();
  tcRenderGrid();
  tcRenderRight();
}

function tcRenderEmpty() {
  tc.root.replaceChildren(h("div.empty", {}, h("div", {},
    h("div.ei", { text: "" }),
    h("h2", { text: "Open a timecycle" }),
    h("p", { text: "Pick a w_*.xml from your pack. Every weather preset in it shows up on the left, and every setting across the whole day in the middle." }),
    h("button.btn.pink.big", { onclick: () => tcOpen() }, icon(""), "Open timecycle…"))));
}

// ---- left column ------------------------------------------------------------------

function tcRenderSide() {
  const cycles = $("tcCycles");
  cycles.replaceChildren(...tc.info.cycles.map((c) =>
    h("button.cycle" + (c.name === tc.cycle ? ".on" : ""), {
      text: c.name, title: "Regions: " + c.regions.join(", "),
      onclick: async () => {
        if (c.name === tc.cycle) return;
        tc.cycle = c.name;
        if (!c.regions.includes(tc.region) && tc.region !== ALL) tc.region = tcDefaultRegion();
        await tcReload();
      },
    })));

  const total = tc.groups.reduce((n, g) => n + g.entries.length, 0);
  $("tcTotal").textContent = String(total);
  const box = $("tcGroups");
  const pick = (name) => { tc.tab = "all"; store.set("tc.tab", "all"); tc.group = name; tc.search = ""; $("tcSearch").value = ""; tcRenderSide(); tcRenderGrid(); $("tcGrid").scrollTop = 0; };
  box.replaceChildren(h("button.group" + (tc.tab === "all" && tc.group === null ? ".on" : ""), { onclick: () => pick(null) },
    icon(""), h("span", { text: "All settings" }), h("span.count", { text: String(total) })));

  const sections = [...new Set(tc.groups.map((g) => g.section))];
  for (const s of sections) {
    const closed = tc.collapsed.has(s);
    const inSection = tc.groups.filter((g) => g.section === s);
    box.append(h("button.section" + (closed ? ".closed" : ""), {
      onclick: () => {
        if (closed) tc.collapsed.delete(s); else tc.collapsed.add(s);
        store.set("tc.collapsed", [...tc.collapsed]);
        tcRenderSide();
      },
    }, icon(inSection[0].glyph), h("span", { text: s }), h("span.chev", { text: "" })));
    if (closed) continue;
    for (const g of inSection) {
      box.append(h("button.group.sub" + (tc.tab === "all" && tc.group === g.name ? ".on" : ""), { onclick: () => pick(g.name) },
        h("span.bullet"), h("span", { text: g.name }), h("span.count", { text: String(g.entries.length) })));
    }
  }
}

// ---- middle column -------------------------------------------------------------------

function tcRenderHead() {
  const head = $("tcHead");
  if (!head || !tc.info) return;
  const c = tc.info.cycles.find((x) => x.name === tc.cycle);
  const regions = c ? c.regions.slice() : [];
  if (regions.length > 1) regions.push(ALL);
  const total = tc.groups.reduce((n, g) => n + g.entries.length, 0);

  head.replaceChildren(
    h("div.title", {},
      h("h2", { text: tc.cycle }),
      h("div.meta", {},
        fileName(tc.info.path) + ` · ${total} settings`,
        tc.info.dirty ? h("span.dirty", { text: "Unsaved changes" }) : null)),
    h("span.grow"),
    h("div.radios", {}, regions.map((r) =>
      h("button.radio" + (r === tc.region ? ".on" : ""), {
        title: r === ALL ? "Edit every region at once — shows the first region's values" : "Edit the " + r + " region",
        onclick: async () => { if (r !== tc.region) { tc.region = r; await tcReload(); } },
      }, h("span.dot"), r === ALL ? (regions.length === 3 ? "Both" : "All") : r))),
    h("button.btn.matchbtn", { title: "Copy this weather's look onto other weathers", onclick: () => tcMatchDialog() },
      icon(""), "Make other weathers match"),
    h("div.checks", {},
      h("label.check", { title: "Every change is written to every time of day" },
        h("input", { type: "checkbox", checked: tc.allTimes, onchange: (ev) => { tc.allTimes = ev.target.checked; tcRenderGrid(); tcRenderRight(); } }),
        "Edit all times"),
      h("label.check", { title: "Show the raw names from the XML" },
        h("input", { type: "checkbox", checked: tc.tech, onchange: (ev) => { tc.tech = ev.target.checked; store.set("tc.tech", tc.tech); tcRenderGrid(); } }),
        "Technical names")));

  const notes = $("tcNotes");
  notes.replaceChildren(
    ...(tc.region === ALL ? [h("div.note", { text: "Editing every region at once. The values shown are the first region's; every change is written to all of them." })]
      : regions.length > 1 ? [h("div.note.bad", { text: `Editing only ${tc.region}. The game uses GLOBAL out in the country and URBAN in the city, so changes made here — the sky generator, a photo match and night brightness too — won't show in the other one. Pick BOTH to change the whole pack.` })] : []),
    ...tc.info.warnings.map((w) => h("div.note.bad", { text: w })));
}

function tcVisibleGroups() {
  const q = tc.search.trim().toLowerCase();
  return tc.groups
    .filter((g) => q || tc.group === null || g.name === tc.group)
    .map((g) => ({
      ...g,
      entries: q ? g.entries.filter((e) => e.label.toLowerCase().includes(q) || e.name.toLowerCase().includes(q) || e.members.some((m) => m.toLowerCase().includes(q))) : g.entries,
    }))
    .filter((g) => g.entries.length);
}

// ---- middle column: the editing view ------------------------------------------------
// One tab per part of the look (Sky, Sun, Moon & stars, Clouds, Fog, Lighting) with
// big colour tiles and plain sliders for the settings that matter, at the picked
// time of day (or the whole day with "Edit all times"). "All values" lists every
// setting in the file the same way.

/** [stem, label, hint] for colours; [stem, label, min, max, step, hint] for sliders. */
const TC_TABS = [
  { id: "sky", name: "Sky",
    colours: [["sky_zenith_col", "Top colour"], ["sky_zenith_transition_col", "Middle colour"], ["sky_azimuth_east_col", "East horizon"],
      ["sky_azimuth_transition_col", "Centre horizon"], ["sky_azimuth_west_col", "West horizon"], ["sky_plane", "Below the horizon"]],
    sliders: [["sky_hdr", "Sky brightness", 0, 60, 0.1, "How bright the whole sky is. Every sky colour is multiplied by this."],
      ["sky_zenith_transition_position", "Gradient height", 0, 1, 0.01, "How far down the top colour reaches before the middle colour takes over"],
      ["sky_azimuth_transition_position", "Horizon blend", 0, 1, 0.01, "Where the east and west horizon colours meet"],
      ["sky_zenith_col_inten", "Top colour strength", 0, 5, 0.01, "Brightness of the top colour alone"],
      ["sky_zenith_transition_col_inten", "Middle colour strength", 0, 5, 0.01, "Brightness of the middle colour alone"]] },
  { id: "sun", name: "Sun",
    colours: [["sky_sun_col", "Sun glow"], ["sky_sun_disc_col", "Sun disc"]],
    sliders: [["sky_sun_disc_size", "Sun size", 0, 10, 0.05, "Size of the sun's disc. 0 hides it."],
      ["sky_sun_hdr", "Sun brightness", 0, 255, 1, "How bright the sun's disc is"],
      ["sky_sun_influence_radius", "Glow size", 0, 1000, 1, "How far the sun's glow spreads across the sky"],
      ["sky_sun_scatter_inten", "Glow strength", 0, 3000, 1, "How strong the glow around the sun is"],
      ["Lensflare_visibility", "Lens flare", 0, 1, 0.05, "The camera glare from the sun. 0 switches it off."]] },
  { id: "moon", name: "Moon & stars",
    colours: [["sky_moon_col", "Moon colour"]],
    sliders: [["sky_moon_disc_size", "Moon size", 0, 12, 0.05, "Size of the moon"],
      ["sky_moon_iten", "Moon brightness", 0, 200, 0.5, "How bright the moon is"],
      ["sky_moon_influence_radius", "Moon glow size", 0, 1000, 1, "How far the moon's glow spreads"],
      ["sky_moon_scatter_inten", "Moon glow strength", 0, 10, 0.05, "How strong the glow around the moon is"],
      ["sky_stars_iten", "Stars", 0, 20, 0.05, "How bright the stars are. 0 hides them."]] },
  { id: "clouds", name: "Clouds",
    colours: [["sky_cloud_mid_col", "Cloud body"], ["sky_cloud_base_col", "Cloud base"], ["sky_cloud_shadow_col", "Cloud shadow"], ["sky_small_cloud_col", "Small clouds"]],
    sliders: [["sky_cloud_density_mult", "Cloud amount", 0, 5, 0.01, "How much of the sky the clouds cover"],
      ["sky_cloud_density_bias", "Cloud thickness", 0, 5, 0.01, "How thick and solid the clouds are"],
      ["sky_cloud_hdr", "Cloud brightness", 0, 10, 0.05, "How bright the clouds are"],
      ["sky_small_cloud_density_mult", "Small clouds", 0, 5, 0.01, "How many small clouds there are"],
      ["cloud_shadow_opacity", "Cloud shadows on the ground", 0, 1, 0.01, "How dark the moving cloud shadows are"]],
    note: "These are the sky's own clouds. A pack's big cloud pictures come from its clouds.rpf, and their colours from the Cloud XMLs screen." },
  { id: "fog", name: "Fog",
    colours: [["fog_col", "Fog colour"], ["fog_near_col", "Near fog"], ["fog_haze_col", "Haze colour"], ["fog_east_col", "East fog"], ["fog_moon_col", "Moonlit fog"]],
    sliders: [["fog_density", "Fog amount", 0, 30, 0.05, "How thick the fog is. Thick fog tints the ground and skin with its colour."],
      ["fog_start", "Start distance", 0, 1000, 1, "How far away the fog begins. Close to 0 it reaches right up to you."],
      ["fog_hdr", "Fog brightness", 0, 30, 0.05, "How bright the fog is"],
      ["fog_haze_density", "Haze amount", 0, 20, 0.05, "How thick the haze towards the horizon is"],
      ["fog_base_height", "Fog height", -200, 2000, 1, "How high up the fog reaches"],
      ["fog_horizon_tint_scale", "Horizon tint", 0, 5, 0.01, "How much the horizon colour tints the fog"]] },
  { id: "light", name: "Lighting",
    colours: [["light_dir_col", "Sun / moon light"], ["light_natural_amb_down_col", "Light from above"], ["light_natural_amb_up_col", "Light from below"],
      ["light_directional_amb_col", "Bounce light"], ["ped_light_col", "Character light"]],
    sliders: [["light_dir_mult", "Sun / moon light strength", 0, 64, 0.05, "How strongly the sun or moon lights the world"],
      ["light_natural_amb_down_intensity", "Light from above", 0, 10, 0.01, "Ambient light coming down from the sky"],
      ["light_natural_amb_up_intensity", "Light from below", 0, 10, 0.01, "Ambient light coming up from the ground"],
      ["postfx_exposure", "Exposure", -3, 3, 0.01, "Overall brightness of the picture. Each +1 doubles it."],
      ["postfx_desaturation", "Colour strength", 0, 2, 0.01, "1 is normal. Lower is greyer, higher is more colourful."],
      ["postfx_intensity_bloom", "Bloom", 0, 2, 0.01, "The soft glow around bright things"]] },
  { id: "all", name: "All values" },
];

/** The entry for a setting stem (sky_zenith_col -> its r/g/b row; sky_hdr -> its number). */
function tcStemEntry(stem) {
  for (const g of tc.groups) for (const e of g.entries) {
    const m0 = e.members[0];
    if (m0 === stem || m0 === stem + "_r") return e;
  }
  return null;
}

const tcVaries = (e) => !e.flat && !tc.allTimes;

/** A big colour tile: click to pick the colour at the picked time. */
function tcTile(e, label, small) {
  const t = tc.time;
  const rgb = e.members.map((_, i) => e.values[i][t]);
  const peak = Math.max(...rgb);
  const when = tc.allTimes ? "every time of day" : tcLabels()[t];
  const tile = h("button.sptile" + (small ? ".small" : ""), { style: { background: rgbToHex(rgb) },
    title: `${label} at ${when}\n${rgb.map((v) => v.toFixed(3)).join(", ")}\n${e.members.join(", ")}` });
  if (Math.round(peak * 10) / 10 > 1) tile.dataset.glow = "×" + Math.round(peak * 10) / 10;
  tile.onclick = (ev) => {
    ev.stopPropagation();
    openPicker(tile, rgb, async (next) => {
      const changes = {};
      e.members.forEach((m, i) => (changes[m] = tcValuesAt(e, i, t, next[i])));
      if (await tcWrite(changes)) tcRenderGrid();
    });
  };
  if (small) return tile;
  return h("div.spcol", {}, tile, h("b", { text: label }),
    h("small", {}, rgbToHex(rgb), tcVaries(e) ? h("span.tag.varies", { text: "varies", title: "This colour is different at other times of day" }) : null),
    tc.tech ? h("small.sptech", { text: e.name }) : null);
}

/** A slider with a number box beside it; the value is written when you let go. */
function tcSlider(e, label, min0, max0, step, hint) {
  const t = tc.time, v = e.values[0][t];
  const min = Math.min(min0, Math.floor(v)), max = Math.max(max0, Math.ceil(v * 1.25));
  const range = h("input", { type: "range", min, max, step, value: v });
  const num = h("input.num.spnum", { type: "number", step: "any", value: fmtNum(v) });
  const commit = async (val) => {
    if (!isFinite(val)) { num.value = fmtNum(v); return; }
    if (val === v) return;
    if (await tcWrite({ [e.members[0]]: tcValuesAt(e, 0, t, val) })) tcRenderGrid();
  };
  range.oninput = () => { num.value = fmtNum(+range.value); };
  range.onchange = () => commit(+range.value);
  num.onkeydown = (ev) => { if (ev.key === "Enter") num.blur(); else if (ev.key === "Escape") { num.value = fmtNum(v); num.blur(); } };
  num.onchange = () => commit(parseFloat(num.value));
  return h("div.sprow", { title: (hint ? hint + "\n" : "") + e.members[0] },
    h("div.splabel", {}, h("b", { text: label }),
      tcVaries(e) ? h("span.tag.varies", { text: "varies", title: "This is different at other times of day" }) : null,
      tc.tech ? h("small.sptech", { text: e.members[0] }) : null),
    range, num);
}

/** The time of day being edited, as a strip of buttons above the controls. */
function tcTimeStrip() {
  return h("div.sptimes" + (tc.allTimes ? ".alltimes" : ""), {},
    h("span.splead", { text: tc.allTimes ? "Editing every time" : "Editing" }),
    tcLabels().map((l, i) => h("button.time" + (i === tc.time ? ".on" : ""), { text: l, title: "Show and edit " + l, onclick: () => tcPickTime(i) })));
}

function tcRenderGrid() {
  const wrap = $("tcGrid");
  if (!wrap) return;
  const keepY = wrap.scrollTop;
  const tabId = tc.search.trim() ? "all" : tc.tab;
  const tab = TC_TABS.find((x) => x.id === tabId) || TC_TABS[0];
  const pickTab = (id) => { tc.tab = id; store.set("tc.tab", id); tc.search = ""; if ($("tcSearch")) $("tcSearch").value = ""; if (id !== "all") tc.group = null; tcRenderSide(); tcRenderGrid(); $("tcGrid").scrollTop = 0; };

  const body = h("div.spbody");
  if (tab.id === "all") tcRenderAll(body);
  else {
    const tiles = (tab.colours || []).map(([stem, label]) => { const e = tcStemEntry(stem); return e && e.kind === "color" ? tcTile(e, label) : null; }).filter(Boolean);
    const rows = (tab.sliders || []).map(([stem, label, min, max, step, hint]) => { const e = tcStemEntry(stem); return e && e.kind !== "color" ? tcSlider(e, label, min, max, step, hint) : null; }).filter(Boolean);
    if (tiles.length) body.append(h("div.sptiles", {}, tiles));
    if (rows.length) body.append(h("div.sprows", {}, rows));
    if (!tiles.length && !rows.length) body.append(h("div.none", { text: "This file has none of the " + tab.name.toLowerCase() + " settings." }));
    if (tab.note) body.append(h("div.spnote", { text: tab.note }));
  }

  wrap.replaceChildren(
    h("div.sptabs", {}, TC_TABS.map((x) => h("button.sptab" + (x.id === tab.id ? ".on" : ""), { text: x.name, onclick: () => pickTab(x.id) }))),
    tcTimeStrip(),
    body);
  wrap.scrollTop = keepY;
}

/** "All values": every setting in the file, by group, one row each. */
function tcRenderAll(body) {
  const groups = tcVisibleGroups();
  if (tc.search.trim()) body.append(h("div.spnote", { text: `Results for “${tc.search}”` }));
  if (!groups.length) { body.append(h("div.none", { text: "Nothing matches that search." })); return; }
  const t = tc.time;
  for (const g of groups) {
    const rows = g.entries.map((e) => {
      const open = tc.open.has(e.name);
      let control;
      if (e.kind === "color") {
        const rgb = e.members.map((_, i) => e.values[i][t]);
        control = h("div.spctl", {}, tcTile(e, e.label, true), h("small.mono", { text: rgbToHex(rgb) }));
      } else {
        const v = e.values[0][t];
        const num = h("input.num.spnum", { type: "number", step: "any", value: fmtNum(v), title: `${e.label} at ${tc.allTimes ? "every time of day" : tcLabels()[t]}` });
        num.onkeydown = (ev) => { if (ev.key === "Enter") num.blur(); else if (ev.key === "Escape") { num.value = fmtNum(v); num.blur(); } };
        num.onchange = async () => {
          const val = parseFloat(num.value);
          if (!isFinite(val)) { num.value = fmtNum(v); return; }
          if (await tcWrite({ [e.members[0]]: tcValuesAt(e, 0, t, val) })) tcRenderGrid();
        };
        control = h("div.spctl", {}, num);
      }
      const row = h("div.sparow" + (open ? ".open" : ""), { title: e.members.join(", ") },
        h("div.splabel", {}, h("b", { text: e.label }),
          e.changed ? h("span.tag.edited", { text: "edited" }) : null,
          tcVaries(e) ? h("span.tag.varies", { text: "varies" }) : null,
          e.fileCount ? h("span.tag.odd", { text: `file has ${e.fileCount}`, title: `This setting has ${e.fileCount} values in the file instead of one per time of day. The last one is shown for the missing times; editing it writes a full set.` }) : null,
          tc.tech ? h("small.sptech", { text: e.kind === "color" ? e.name : e.members.join(", ") }) : null),
        control,
        h("button.morebtn", { text: open ? "" : "", title: "Whole-day tools",
          onclick: () => { if (open) tc.open.delete(e.name); else tc.open.add(e.name); tcRenderGrid(); } }));
      return open ? [row, h("div.sptools", {}, tcRowTools(e))] : [row];
    });
    body.append(h("div.spgroup", {}, h("div.spghead", {}, icon(g.glyph), g.name, h("span.count", { text: String(g.entries.length) })), rows.flat()));
  }
}

function fmtNum(v) {
  if (!isFinite(v)) return "0";
  return String(Math.round(v * 1e4) / 1e4);
}

function tcRowTools(e) {
  const amount = h("input.field.num", { type: "number", step: "0.05", value: "1" });
  const labels = tcLabels();
  return h("div.rowtools", {},
    h("span.lbl", { text: "Whole day:" }), amount,
    h("button.btn", { text: "× Multiply", onclick: () => tcBulk(e, "scale", parseFloat(amount.value) || 1) }),
    h("button.btn", { text: "+ Add", onclick: () => tcBulk(e, "offset", parseFloat(amount.value) || 0) }),
    h("button.btn", { text: "= Set", onclick: () => tcBulk(e, "set", parseFloat(amount.value) || 0) }),
    h("span.sep"),
    h("button.btn", { text: `Hold ${labels[tc.time]} all day`, onclick: () => tcBulk(e, "hold", 0) }),
    h("button.btn", { onclick: () => tcBulk(e, "revert", 0) }, icon(""), "Revert to file"));
}

// ---- right column ------------------------------------------------------------------

function tcPickTime(i) {
  if (i === tc.time) return;
  tc.time = i;
  tcRenderGrid();
  tcRenderRight();
  if (typeof liveTouch === "function") liveTouch();
}

function tcRenderRight() {
  const labels = tcLabels();
  const times = $("tcTimes");
  if (!times) return;
  times.replaceChildren(...labels.map((l, i) =>
    h("button.time" + (i === tc.time ? ".on" : ""), { text: l, onclick: () => tcPickTime(i) })));
  times.classList.toggle("alltimes", tc.allTimes);
  for (const id of ["tcFrom", "tcTo"]) {
    const sel = $(id);
    const keep = sel.value;
    sel.replaceChildren(...labels.map((l, i) => h("option", { value: i, text: l })));
    sel.value = keep !== "" && +keep < labels.length ? keep : String(id === "tcFrom" ? tc.time : (tc.time + 1) % labels.length);
  }
  $("tcLockAll").lastChild.textContent = `Use ${labels[tc.time]}'s look at every time`;
  tcRenderType();
  tcDrawSky();
  if (typeof renderSkyPhoto === "function") renderSkyPhoto();
  if (typeof renderSnow === "function") { renderSnow(); snowLoad(); }
  if (typeof renderRain === "function") { renderRain(); rainLoad(); }
  if (typeof renderLightning === "function") { renderLightning(); lightningLoad(); }
  if (typeof renderSkyGen === "function") renderSkyGen();
}

// ---- sky preview ---------------------------------------------------------------------
// A rough sketch from the sky colours: zenith at the top, azimuth east/west
// across the horizon, the plane colour below, the sun where it would be.

function tcFind(test, kind) {
  for (const g of tc.groups) for (const e of g.entries) {
    if (kind && e.kind !== kind) continue;
    if (test((e.name + " " + e.label).toLowerCase())) return e;
  }
  return null;
}
const tcRgb = (e, t) => (e ? e.members.map((_, i) => e.values[i][t]) : null);
function css(rgb, a) {
  const p = Math.max(1, ...rgb);
  const c = rgb.map((v) => Math.round(clamp01(v / p) * 255));
  return a === undefined ? `rgb(${c})` : `rgba(${c},${a})`;
}

function tcDrawSky() {
  const cv = $("tcSky");
  if (!cv || !tc.info) return;
  const ctx = cv.getContext("2d");
  const W = cv.width, H = cv.height, t = tc.time;
  const labels = tcLabels();
  $("tcPvTime").textContent = labels[t];
  const has = (s, ...w) => w.every((x) => s.includes(x));
  const zen = tcRgb(tcFind((s) => has(s, "zenith") && !s.includes("transition"), "color"), t) || [0.2, 0.3, 0.5];
  const zenT = tcRgb(tcFind((s) => has(s, "zenith", "transition"), "color"), t) || zen;
  const east = tcRgb(tcFind((s) => has(s, "azimuth", "east"), "color"), t) || zenT;
  const west = tcRgb(tcFind((s) => has(s, "azimuth", "west"), "color"), t) || zenT;
  const azT = tcRgb(tcFind((s) => has(s, "azimuth", "transition"), "color"), t) || zenT;
  const plane = tcRgb(tcFind((s) => s.includes("plane"), "color"), t) || [0.08, 0.08, 0.09];
  const sun = tcRgb(tcFind((s) => s.includes("sun") && !s.includes("light") && !s.includes("disc"), "color"), t) || [1, 0.9, 0.7];
  const pe = tcFind((s) => has(s, "zenith", "transition", "position"), "number");
  const pos = pe ? pe.values[0][t] : 0.35;

  const hz = Math.round(H * 0.72);
  let g = ctx.createLinearGradient(0, 0, W, 0);
  g.addColorStop(0, css(east)); g.addColorStop(0.5, css(azT)); g.addColorStop(1, css(west));
  ctx.fillStyle = g; ctx.fillRect(0, 0, W, hz);
  const p = Math.max(0.05, Math.min(0.9, pos));
  g = ctx.createLinearGradient(0, 0, 0, hz);
  g.addColorStop(0, css(zen)); g.addColorStop(p * 0.8, css(zenT)); g.addColorStop(Math.min(0.98, p * 0.8 + 0.35), css(zenT, 0));
  ctx.fillStyle = g; ctx.fillRect(0, 0, W, hz);

  const m = /^(\d+):(\d+)/.exec(labels[t]);
  const hour = m ? +m[1] + +m[2] / 60 : 12;
  const d = (hour - 6) / 14;
  if (d > -0.04 && d < 1.04) {
    const sx = W * (0.08 + 0.84 * d);
    const sy = hz - Math.sin(clamp01(d) * Math.PI) * hz * 0.82 + 6;
    g = ctx.createRadialGradient(sx, sy, 0, sx, sy, H * 0.6);
    g.addColorStop(0, css(sun, 0.8)); g.addColorStop(0.12, css(sun, 0.35)); g.addColorStop(1, css(sun, 0));
    ctx.fillStyle = g; ctx.fillRect(0, 0, W, hz);
    ctx.fillStyle = "#fff7e8"; ctx.beginPath(); ctx.arc(sx, sy, H * 0.03, 0, 7); ctx.fill();
  } else {
    const lum = (zen[0] + zen[1] + zen[2]) / 3;
    ctx.fillStyle = `rgba(255,255,255,${Math.max(0, 0.85 - lum * 3)})`;
    let seed = 11;
    const rnd = () => (seed = (seed * 16807) % 2147483647) / 2147483647;
    for (let i = 0; i < 80; i++) { const s = rnd() < 0.1 ? 1.6 : 0.9; ctx.fillRect(rnd() * W, rnd() * hz * 0.85, s, s); }
  }
  g = ctx.createLinearGradient(0, hz, 0, H);
  g.addColorStop(0, css(plane)); g.addColorStop(1, css(plane.map((v) => v * 0.3)));
  ctx.fillStyle = g; ctx.fillRect(0, hz, W, H - hz);
  ctx.fillStyle = "rgba(255,255,255,.2)"; ctx.fillRect(0, hz, W, 1);
  if (typeof ph !== "undefined" && ph.img && ph.compare) {
    const iw = W * 0.3, ih = Math.min(hz * 0.6, iw * (ph.img.naturalHeight / ph.img.naturalWidth));
    ctx.fillStyle = "rgba(0,0,0,.5)"; ctx.fillRect(W - iw - 10, 6, iw + 4, ih + 4);
    ctx.drawImage(ph.img, W - iw - 8, 8, iw, ih);
    ctx.fillStyle = "rgba(255,255,255,.85)"; ctx.font = "10px Segoe UI, sans-serif";
    ctx.fillText("photo", W - iw - 4, ih + 20);
  }
}

let tcPlayTimer = 0;
function tcTogglePlay() {
  const b = $("tcPlay");
  if (tcPlayTimer) { clearInterval(tcPlayTimer); tcPlayTimer = 0; b.textContent = ""; return; }
  b.textContent = "";
  tcPlayTimer = setInterval(() => {
    if (current !== "timecycle" || !tc.info) { tcTogglePlay(); return; }
    tcPickTime((tc.time + 1) % tc.info.keyframes);
  }, 700);
}

// ---- the view --------------------------------------------------------------------------

defineView("timecycle", {
  enter(root) { tc.root = root; tcRender(); if (typeof liveLoad === "function") liveLoad(); },
  leave() { closePicker(); if (tcPlayTimer) tcTogglePlay(); },
  open: (path) => tcOpen(path),
  toolbar() {
    const i = tc.info;
    return [
      tb("", "Open", () => tcOpen(), { title: "Open a timecycle (Ctrl+O)" }),
      tbsep(),
      tb("", "Save", () => tcSave(false), { disabled: !i || !i.dirty, title: "Save (Ctrl+S)" }),
      tb("", "Save As", () => tcSave(true), { disabled: !i, title: "Save a copy (Ctrl+Shift+S)" }),
      tbsep(),
      tb("", "Undo", () => tcUndo(false), { disabled: !i || !i.canUndo, title: "Undo (Ctrl+Z)" }),
      tb("", "Redo", () => tcUndo(true), { disabled: !i || !i.canRedo, title: "Redo (Ctrl+Y)" }),
    ];
  },
});

document.addEventListener("keydown", (ev) => {
  if (current !== "timecycle" || !ev.ctrlKey) return;
  const k = ev.key.toLowerCase();
  const inField = ev.target instanceof HTMLInputElement && ev.target.type !== "checkbox";
  if (k === "o") { ev.preventDefault(); tcOpen(); }
  else if (k === "s") { ev.preventDefault(); if (tc.info) tcSave(ev.shiftKey); }
  else if (k === "z" && !inField) { ev.preventDefault(); tcUndo(false); }
  else if (k === "y" && !inField) { ev.preventDefault(); tcUndo(true); }
  else if (k === "f") { ev.preventDefault(); const s = $("tcSearch"); if (s) { s.focus(); s.select(); } }
});
