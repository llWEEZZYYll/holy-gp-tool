"use strict";
/* Cloud XMLs: clouds.xml (cloud hats) and cloudkeyframes.xml (cloud lighting
 * across the day), each its own document with its own undo and save. Every
 * value in the model carries an id; changing it sends {id, value} back. */

const cx = {
  tab: store.get("cx.tab", "hats"),
  hats: null,          // model from cx.get / cx.open for clouds.xml
  keys: null,          // ... for cloudkeyframes.xml
  hat: 0,              // selected hat index, -1 = global settings
  setting: 0,          // selected cloud setting in keyframes
  time: 0,
  root: null,
  bright: 100,         // quick adjust: brightness, % of what the file has now
  thick: 0,            // quick adjust: thickness, -100..100
  quickAll: store.get("cx.quickAll", true),   // quick adjust changes every cloud setting, not only the open one
};

const cxDoc = () => cx[cx.tab];

async function cxOpen(path) {
  if (!path) {
    const pick = await request({ op: "host.openDialog", filter: "xml", title: "Open clouds.xml or cloudkeyframes.xml" });
    if (!pick || pick.cancelled) return;
    path = pick.path;
  }
  const res = await request({ op: "cx.open", path });
  if (!res) return;
  cx[res.kind] = res;
  cx.tab = res.kind; store.set("cx.tab", cx.tab);
  if (res.kind === "hats") cx.hat = 0; else { cx.setting = 0; cx.time = 0; }
  Recent.add(path, "clouds");
  Host.raw({ op: "host.setTitle", title: fileName(path) + " — Holy GP Tool" });
  cxRender();
  refreshToolbar();
  toast("Opened " + fileName(path));
}

/** The cloud textures (cloudhat_*.ytd, skydome.ytd) are inside an .rpf FiveM loads
 *  from its mods folder. Opens it in the Textures editor: the one whose name
 *  says clouds or sky if there is exactly one, otherwise asks. */
async function cxTextures() {
  const res = await Host.raw({ op: "host.fivemMods" });
  const files = (res && res.files) || [];
  const named = files.filter((f) => /cloud|sky/i.test(fileName(f)));
  const one = named.length === 1 ? named[0] : files.length === 1 ? files[0] : null;
  show("textures");
  if (one) {
    await txOpen(one);
    toast(`Opened ${fileName(one)} from FiveM's mods folder — the cloud hats are the cloudhat_….ytd files, the moon and stars are in skydome.ytd.`);
  } else {
    if (!files.length) toast("No .rpf found in FiveM's mods folder — pick the pack's cloud archive (usually clouds.rpf).");
    await txOpen();
  }
}

async function cxSet(changes) {
  const res = await request({ op: "cx.set", kind: cx.tab, changes });
  if (res) { cx[cx.tab] = res; cxRender(); refreshToolbar(); }
}

async function cxStep(op) {
  const res = await request({ op, kind: cx.tab });
  if (res) { cx[cx.tab] = res; cxRender(); refreshToolbar(); }
}

async function cxSave(asCopy) {
  const d = cxDoc();
  if (!d) return;
  let path = d.path;
  if (asCopy) {
    const pick = await request({ op: "host.saveDialog", filter: "xml", path });
    if (!pick || pick.cancelled) return;
    path = pick.path;
  }
  const res = await request({ op: "cx.save", kind: cx.tab, path });
  if (res) { cx[cx.tab] = res; cxRender(); refreshToolbar(); Recent.add(path, "clouds"); toast("Saved " + fileName(path)); }
}

// ---- fields ------------------------------------------------------------------------

function cxField(f) {
  if (!f) return null;
  if (f.type === "vec") {
    return h("div.cxf.vec", { title: f.hint || "" },
      h("label", { text: f.label }),
      h("div.parts", {}, f.parts.map((p) => h("div.part", {}, h("span", { text: p.label }), cxInput(p)))));
  }
  const cls = "div.cxf" + (f.changed ? ".changed" : "");
  if (f.type === "bool") {
    return h(cls, { title: f.hint || "" },
      h("label.toggle", {},
        h("input", { type: "checkbox", checked: f.value, onchange: (ev) => cxSet([{ id: f.id, value: ev.target.checked ? "true" : "false" }]) }),
        h("span.knob"), h("span", { text: f.label })),
      f.warning ? h("div.cxwarn", {}, icon(""), f.warning) : null);
  }
  return h(cls, { title: f.hint || "" }, h("label", { text: f.label }), cxInput(f), f.hint ? h("small", { text: f.hint }) : null);
}

function cxInput(f) {
  const text = f.type === "text";
  const input = h("input.field" + (text ? "" : ".num") + (f.changed ? ".changed" : ""), {
    type: text ? "text" : "number", step: f.type === "int" ? "1" : "any", spellcheck: "false",
    value: text ? f.value : String(Math.round(f.value * 1e6) / 1e6),
  });
  const orig = input.value;
  input.onfocus = () => input.select();
  input.onkeydown = (ev) => { if (ev.key === "Enter") input.blur(); else if (ev.key === "Escape") { input.value = orig; input.blur(); } };
  input.onchange = () => {
    if (!text && !isFinite(parseFloat(input.value))) { input.value = orig; return; }
    cxSet([{ id: f.id, value: text ? input.value : input.value }]);
  };
  return input;
}

// ---- rendering -------------------------------------------------------------------

function cxRender() {
  const root = cx.root;
  if (!root) return;
  const keepScroll = root.querySelector(".cxmain") ? root.querySelector(".cxmain").scrollTop : 0;
  const tabs = h("div.cxtabs", {},
    [["hats", "", "Cloud hats", "clouds.xml"], ["keys", "", "Cloud keyframes", "cloudkeyframes.xml"]].map(([k, g, t, f]) =>
      h("button" + (cx.tab === k ? ".on" : ""), { onclick: () => { cx.tab = k; store.set("cx.tab", k); cxRender(); refreshToolbar(); } },
        icon(g), h("span", {}, h("b", { text: t }), h("small", { text: cx[k] ? fileName(cx[k].path) + (cx[k].dirty ? " •" : "") : f })))),
    // The pictures the clouds are made of live in an .rpf (clouds.rpf), not in these XMLs.
    h("button", { title: "Open the pack's cloud archive (clouds.rpf) to see, export or replace the cloud and sky textures — no OpenIV needed", onclick: cxTextures },
      icon(""), h("span", {}, h("b", { text: "Cloud textures" }), h("small", { text: "clouds.rpf" }))), h("button", { title: "Take cloud hats and sky from any .rpf and add them to a pack", onclick: () => show("cloudrpf") }, icon(""), h("span", {}, h("b", { text: "Clouds from an archive" }), h("small", { text: "add to a pack" }))));

  const d = cxDoc();
  let body;
  if (!d) {
    const name = cx.tab === "hats" ? "clouds.xml" : "cloudkeyframes.xml";
    body = h("div.empty", {}, h("div", {},
      h("div.ei", { text: cx.tab === "hats" ? "" : "" }),
      h("h2", { text: "Open " + name }),
      h("p", { text: cx.tab === "hats"
        ? "The cloud hats: the big cloud domes in the sky, their textures, size, spin and how they fade between weathers."
        : "How clouds are lit through the day: their colours, the sun shining through them and how thick they look." }),
      h("button.btn.pink.big", { onclick: () => cxOpen() }, icon(""), "Open " + name + "…")));
  } else {
    body = cx.tab === "hats" ? cxHats(d) : cxKeys(d);
  }
  root.replaceChildren(h("div.cx", {}, tabs, body));
  const main = root.querySelector(".cxmain");
  if (main) main.scrollTop = keepScroll;
}

// ---- clouds.xml ------------------------------------------------------------------------

function cxHats(d) {
  if (cx.hat >= d.hats.length) cx.hat = 0;
  const list = h("aside.cxlist", {},
    h("div.sidehead", {}, "Cloud hats", h("span.count", { text: String(d.hats.length) })),
    d.hats.map((hat, i) => h("button.cxitem" + (i === cx.hat ? ".on" : ""), { onclick: () => { cx.hat = i; cxRender(); } },
      h("span.dot" + (hat.enabled && hat.enabled.value ? ".live" : "")),
      h("span.nm", { text: hat.name ? hat.name.value : "Hat " + (i + 1) }),
      h("span.count", { text: hat.layers.length ? hat.layers.length + " layer" + (hat.layers.length === 1 ? "" : "s") : "" }))),
    h("div.sidehead", { text: "File" }),
    h("button.cxitem" + (cx.hat === -1 ? ".on" : ""), { onclick: () => { cx.hat = -1; cxRender(); } },
      icon(""), h("span.nm", { text: "Global settings" })));

  let main;
  if (cx.hat === -1) {
    main = h("section.cxmain", {},
      h("div.cxhead", {}, h("h2", { text: "Global settings" })),
      h("div.cxcard", {}, h("div.cardhead", {}, icon(""), "Every cloud hat"), h("div.grid2", {}, d.globals.map(cxField))));
  } else {
    const hat = d.hats[cx.hat];
    main = h("section.cxmain", {},
      h("div.cxhead", {},
        hat.name ? h("div.namebox", {}, cxInput(hat.name)) : null,
        h("span.grow"),
        hat.enabled ? cxField(hat.enabled) : null),
      hat.sections.filter((s) => s.fields.length).map((s) =>
        h("div.cxcard", {}, h("div.cardhead", {}, icon(s.glyph), s.title), h("div.grid2", {}, s.fields.map(cxField)))),
      hat.animRows && hat.animRows.length ? h("div.cxcard", {},
        h("div.cardhead", {}, icon(""), "Animation layers"),
        h("table.animtable", {},
          h("thead", {}, h("tr", {}, ["", "Scroll U", "Scroll V", "Mode", "Shown"].map((t) => h("th", { text: t })))),
          h("tbody", {}, hat.animRows.map((r) => h("tr", {},
            h("td.lbl", { text: r.label }),
            h("td", {}, r.u ? cxInput(r.u) : null),
            h("td", {}, r.v ? cxInput(r.v) : null),
            h("td", {}, r.mode ? cxInput(r.mode) : null),
            h("td", {}, r.show ? cxField(r.show) : null)))))) : null,
      h("div.cxcard", {},
        h("div.cardhead", {}, icon(""), "Texture layers", h("span.count", { text: String(hat.layers.length) })),
        hat.layers.length === 0
          ? h("p.muted", { text: "No texture layers — this hat doesn't draw anything until it has at least one." })
          : hat.layers.map((l, i) => h("div.layer", {},
            h("div.layerhead", {}, h("span.n", { text: String(i + 1) }), l.file ? cxInput(l.file) : null),
            h("div.grid3", {}, l.fields.map(cxField))))));
  }
  return h("div.cxbody", {}, list, main);
}

// ---- cloudkeyframes.xml ------------------------------------------------------------------

function cxTimeLabel(t) {
  const hh = Math.floor(t), mm = Math.round((t - hh) * 60);
  return String(hh).padStart(2, "0") + ":" + String(mm).padStart(2, "0");
}

function cxKeys(d) {
  if (cx.setting >= d.settings.length) cx.setting = 0;
  const s = d.settings[cx.setting];
  const list = h("aside.cxlist", {},
    h("div.sidehead", {}, "Cloud settings", h("span.count", { text: String(d.settings.length) })),
    d.settings.map((x, i) => h("button.cxitem" + (i === cx.setting ? ".on" : ""), { onclick: () => { cx.setting = i; cxRender(); } },
      icon(""), h("span.nm", { text: x.name ? x.name.value : "Setting " + (i + 1) }))),
    s ? h("div.sidehead", { text: "Tracks" }) : null,
    s ? s.tracks.map((t) => h("a.cxtrack", { href: "#trk-" + t.name, onclick: (ev) => { ev.preventDefault(); const el = document.getElementById("trk-" + t.name); if (el) el.scrollIntoView({ behavior: "smooth", block: "start" }); } },
      h("span.bullet" + (t.colour ? ".col" : "")), t.label)) : null);

  if (!s) return h("div.cxbody", {}, list, h("section.cxmain", {}, h("div.none", { text: "This file has no cloud settings." })));

  const times = s.tracks[0] ? s.tracks[0].rows.map((r) => r.time) : d.times;
  const table = h("table.grid.cxgrid");
  table.append(h("thead", {}, h("tr", {},
    h("th.name"),
    times.map((t, i) => h("th" + (i === cx.time ? ".now" : ""), {}, h("button", { text: cxTimeLabel(t), onclick: () => { cx.time = i; cxRender(); } }))))));
  const body = h("tbody");
  for (const t of s.tracks) {
    body.append(h("tr.grouprow", { id: "trk-" + t.name }, h("td", { colspan: times.length + 1 },
      h("span", {}, icon(t.colour ? "" : ""), t.label, t.warning ? h("span.tag", { text: t.warning }) : null))));
    if (t.colour) {
      // One swatch row for R,G,B, then the fourth value as numbers.
      body.append(h("tr.row", {},
        h("td.name", {}, h("b", { text: "Colour" }), h("small", { text: t.name })),
        t.rows.map((r, i) => {
          const rgb = r.values.slice(0, 3).map((v) => v.value);
          const changed = r.values.slice(0, 3).some((v) => v.changed);
          const sw = h("button.swatch" + (changed ? ".changed" : ""), { title: `${cxTimeLabel(r.time)}\n${rgb.map((v) => v.toFixed(3)).join(", ")}`, style: { background: rgbToHex(rgb) } });
          const peak = Math.max(...rgb);
          if (Math.round(peak * 10) / 10 > 1) sw.dataset.glow = "×" + (Math.round(peak * 10) / 10);
          sw.onclick = (ev) => {
            ev.stopPropagation();
            openPicker(sw, rgb, (next) => cxSet(next.map((v, k) => ({ id: r.values[k].id, value: String(v) }))));
          };
          return h("td.cell" + (i === cx.time ? ".now" : ""), {}, sw);
        })));
      body.append(cxNumRow(t, 3, times));
    } else {
      for (let k = 0; k < 4; k++) body.append(cxNumRow(t, k, times));
    }
  }
  table.append(body);

  const probs = s.probability || [];
  const main = h("section.cxmain.gridmain", {},
    h("div.cxhead", {}, s.name ? h("div.namebox", {}, cxInput(s.name)) : null, h("span.grow"),
      h("span.muted", { text: `${s.tracks.length} tracks · ${times.length} times of day` })),
    cxQuick(d),
    h("div.cxgridwrap", {}, table),
    probs.length ? h("div.cxcard", {},
      h("div.cardhead", {}, icon(""), "Cloud probability", h("span.count", { text: probs.length + " values" })),
      h("div.probs", {}, probs.map((p) => h("div.prob", {}, h("span", { text: p.label.replace("Cloud ", "") }), cxInput(p))))) : null);
  return h("div.cxbody", {}, list, main);
}

// ---- quick adjust: brightness and thickness -----------------------------------------------

/** The colours that light the clouds; brightness scales their R, G and B. */
const CX_LIGHT_TRACKS = ["CloudColor", "CloudLightColor", "CloudAmbientColor", "CloudSkyColor", "CloudBounceColor", "CloudEastColor", "CloudWestColor"];
const CX_DENSITY = "CloudDensityShift_Scale_ScatteringConst_Scale";

/** Writes the two sliders into the file's values as one undo step: brightness
 *  multiplies the cloud colours at every time; thickness moves the density shift
 *  (how much of the cloud picture counts as cloud) and scales the density. */
async function cxQuickApply() {
  const d = cx.keys;
  if (!d) return;
  const b = cx.bright / 100, t = cx.thick / 100;
  if (b === 1 && t === 0) { toast("Move a slider first.", true); return; }
  const settings = cx.quickAll ? d.settings : [d.settings[cx.setting]];
  const fmt = (v) => String(Math.round(v * 1e6) / 1e6);
  const changes = [];
  for (const s of settings) for (const trk of s.tracks) {
    if (b !== 1 && CX_LIGHT_TRACKS.includes(trk.name))
      for (const r of trk.rows) for (let k = 0; k < 3; k++) changes.push({ id: r.values[k].id, value: fmt(Math.max(0, r.values[k].value * b)) });
    if (t !== 0 && trk.name === CX_DENSITY)
      for (const r of trk.rows) {
        changes.push({ id: r.values[0].id, value: fmt(r.values[0].value + t * 0.5) });
        changes.push({ id: r.values[1].id, value: fmt(Math.max(0.05, r.values[1].value * (1 + t * 0.5))) });
      }
  }
  if (!changes.length) { toast("This file has none of the cloud colour or density tracks.", true); return; }
  const what = [b !== 1 ? `brightness ${cx.bright}%` : "", t !== 0 ? `thickness ${cx.thick > 0 ? "+" : ""}${cx.thick}` : ""].filter(Boolean).join(", ");
  cx.bright = 100; cx.thick = 0;
  await cxSet(changes);
  toast(`Clouds changed: ${what} — ${settings.length === 1 ? "this cloud setting" : settings.length + " cloud settings"}, every time of day. Save to keep it (Ctrl+Z to undo).`);
}

function cxQuick(d) {
  const slider = (label, hint, key, min, max, step, show) => {
    const out = h("b", { text: show(cx[key]) });
    return h("label.cxq", { title: hint },
      h("span", {}, label, out),
      h("input", { type: "range", min: String(min), max: String(max), step: String(step), value: cx[key],
        oninput: (ev) => { cx[key] = +ev.target.value; out.textContent = show(cx[key]); } }));
  };
  return h("div.cxcard", {},
    h("div.cardhead", {}, icon("\uE706"), "Quick adjust", h("span.count", { text: "all times of day" })),
    h("div.cxquick", {},
      slider("Brightness", "How bright the clouds are: scales the cloud, sun, ambient, sky, bounce, east and west colours", "bright", 25, 400, 5, (v) => v + "%"),
      slider("Thickness", "How thick and solid the clouds are: right = fuller, heavier cloud; left = thinner, wispier", "thick", -100, 100, 5, (v) => (v > 0 ? "+" : "") + v),
      h("label.check", { title: "Weathers use different cloud settings (LIGHTclouds, MEDIUMclouds…). On: all of them change, so every weather matches." },
        h("input", { type: "checkbox", checked: cx.quickAll, onchange: (ev) => { cx.quickAll = ev.target.checked; store.set("cx.quickAll", cx.quickAll); } }),
        `Every cloud setting (${d.settings.length})`),
      h("button.btn.pink", { onclick: cxQuickApply }, icon("\uE73E"), "Apply")),
    h("small.cxqnote", { text: "Each Apply builds on what the file has now — 150% twice is 225%. Then save, and restart FiveM to see it." }));
}

function cxNumRow(t, k, times) {
  return h("tr.row", {},
    h("td.name", {}, h("b", { text: t.columns[k] })),
    t.rows.map((r, i) => {
      const f = r.values[k];
      const input = cxInput(f);
      input.className = "num" + (f.changed ? " changed" : "");
      return h("td.cell" + (i === cx.time ? ".now" : ""), {}, input);
    }));
}

defineView("clouds", {
  enter(root) {
    cx.root = root;
    cxRender();
  },
  leave() { closePicker(); },
  open: (path) => cxOpen(path),
  toolbar() {
    const d = cxDoc();
    return [
      tb("", "Open", () => cxOpen(), { title: "Open clouds.xml or cloudkeyframes.xml (Ctrl+O)" }),
      tbsep(),
      tb("", "Save", () => cxSave(false), { disabled: !d || !d.dirty, title: "Save (Ctrl+S)" }),
      tb("", "Save As", () => cxSave(true), { disabled: !d, title: "Save a copy (Ctrl+Shift+S)" }),
      tbsep(),
      tb("", "Undo", () => cxStep("cx.undo"), { disabled: !d || !d.canUndo, title: "Undo (Ctrl+Z)" }),
      tb("", "Redo", () => cxStep("cx.redo"), { disabled: !d || !d.canRedo, title: "Redo (Ctrl+Y)" }),
    ];
  },
});

document.addEventListener("keydown", (ev) => {
  if (current !== "clouds" || !ev.ctrlKey) return;
  const k = ev.key.toLowerCase();
  const inField = ev.target instanceof HTMLInputElement && ev.target.type !== "checkbox";
  if (k === "o") { ev.preventDefault(); cxOpen(); }
  else if (k === "s") { ev.preventDefault(); cxSave(ev.shiftKey); }
  else if (k === "z" && !inField) { ev.preventDefault(); cxStep("cx.undo"); }
  else if (k === "y" && !inField) { ev.preventDefault(); cxStep("cx.redo"); }
});
