"use strict";
/* Northern lights in your own colours. A Northern Lights sky pack plays a flipbook of 64
 * pictures (8 × 8) on big curtains high in the sky; each picture's glow and shape are kept and
 * only its colour is painted again (Clouds\Aurora.cs does the full-size pictures; auRecolour
 * here does the same sums on small copies for the preview). The pack is the person's own copy;
 * nothing of it comes with the tool. */

const au = {
  src: store.get("aurora.src", ""),
  check: null,
  pics: null,                 // [{ name, width, height, img }] small copies of the pack's pictures
  name: store.get("aurora.name", "holy_aurora"),
  o: Object.assign({ mode: "height", a: "#2bff8a", b: "#a04dff", bright: 1 }, store.get("aurora.o", {})),
  busy: "",
  root: null,
  raf: 0, frame: 0, last: 0,
  sheet: null,                // the recoloured main picture (canvas), for the preview
};

const AU_GRID = 8;
const AU_MODES = [["one", "One colour"], ["height", "Two, bottom to top"], ["across", "Two, across the sky"]];
const AU_LOOKS = [
  ["Classic", "height", "#2bff8a", "#a04dff"], ["Arctic", "height", "#3dfff0", "#2f6bff"], ["Rose", "height", "#ff5fa8", "#8a3dff"],
  ["Fire", "height", "#ffb02e", "#ff2e3a"], ["Toxic", "height", "#b6ff2e", "#21ff9b"], ["Ice", "one", "#a8e6ff", "#a8e6ff"],
  ["Holy pink", "one", "#ff4fa3", "#ff4fa3"], ["Sunset", "across", "#ff8a3d", "#ff3d9a"],
];

const auHex = (s) => [1, 3, 5].map((i) => parseInt(s.slice(i, i + 2), 16) / 255);
const auPart = (name) => /l_end|left/i.test(name) ? "left" : /r_end|right/i.test(name) ? "right" : "main";

/** One picture recoloured, the same way the app does it (Aurora.Recolour). */
function auRecolour(img, part, o) {
  const w = img.naturalWidth || img.width, h = img.naturalHeight || img.height;
  const cv = document.createElement("canvas"); cv.width = w; cv.height = h;
  const x = cv.getContext("2d", { willReadFrequently: true });
  x.drawImage(img, 0, 0);
  const data = x.getImageData(0, 0, w, h), d = data.data;
  const A = auHex(o.a), B = auHex(o.mode === "one" ? o.a : o.b);
  const cw = w / AU_GRID, ch = h / AU_GRID;
  const smooth = (t) => { t = Math.max(0, Math.min(1, t)); return t * t * (3 - 2 * t); };
  for (let y = 0; y < h; y++)
    for (let xx = 0; xx < w; xx++) {
      const i = (y * w + xx) * 4;
      const glow = Math.max(d[i], d[i + 1], d[i + 2]) / 255;
      if (glow <= 0 && d[i + 3] === 0) continue;
      let t = o.mode === "across" ? (part === "left" ? 0 : part === "right" ? 1 : (xx % cw) / cw)
        : o.mode === "height" ? 1 - (y % ch) / ch : 0;
      t = smooth(o.mode === "height" ? (t - 0.15) / 0.7 : t);
      for (let c = 0; c < 3; c++) d[i + c] = Math.max(0, Math.min(255, Math.round(255 * (A[c] * (1 - t) + B[c] * t) * glow * o.bright)));
    }
  x.putImageData(data, 0, 0);
  return cv;
}

function auRedo() {
  store.set("aurora.o", au.o);
  const main = au.pics && (au.pics.find((p) => auPart(p.name) === "main") || au.pics[0]);
  au.sheet = main ? auRecolour(main.img, "main", au.o) : null;
  auSheetView();
}

/** The preview: the flipbook playing over a night sky, with the lights added on (they glow). */
function auDraw(now) {
  const cv = $("auPlay");
  if (!cv || !cv.isConnected || current !== "aurora") { au.raf = 0; return; }
  const x = cv.getContext("2d"), w = cv.width, h = cv.height;
  const g = x.createLinearGradient(0, 0, 0, h);
  g.addColorStop(0, "#02030a"); g.addColorStop(0.7, "#081028"); g.addColorStop(1, "#141c3c");
  x.fillStyle = g; x.fillRect(0, 0, w, h);
  for (let i = 0; i < 110; i++) {
    x.globalAlpha = 0.25 + 0.5 * (Math.sin(i * 12.9 + now / 700) * 0.5 + 0.5);
    x.fillStyle = "#cfe0ff";
    x.fillRect((Math.sin(i * 91.7) * 0.5 + 0.5) * w, (Math.sin(i * 47.3 + 2) * 0.5 + 0.5) * h * 0.85, i % 9 ? 1 : 2, i % 9 ? 1 : 2);
  }
  x.globalAlpha = 1;
  if (now - au.last > 1000 / 12) { au.frame = (au.frame + 1) % (AU_GRID * AU_GRID); au.last = now; }
  if (au.sheet) {
    const cw = au.sheet.width / AU_GRID, ch = au.sheet.height / AU_GRID, f = au.frame;
    x.globalCompositeOperation = "lighter";
    x.drawImage(au.sheet, (f % AU_GRID) * cw, Math.floor(f / AU_GRID) * ch, cw, ch, 0, h * 0.05, w, h * 0.8);
    x.globalCompositeOperation = "source-over";
  }
  x.fillStyle = "#05060a"; x.fillRect(0, h * 0.93, w, h * 0.07);
  au.raf = requestAnimationFrame(auDraw);
}

function auSheetView() {
  const cv = $("auSheetView");
  if (!cv) return;
  const x = cv.getContext("2d");
  x.fillStyle = "#05070f"; x.fillRect(0, 0, cv.width, cv.height);
  if (au.sheet) { x.globalCompositeOperation = "lighter"; x.drawImage(au.sheet, 0, 0, cv.width, cv.height); x.globalCompositeOperation = "source-over"; }
}

async function auUse(path) {
  au.src = path; store.set("aurora.src", path);
  au.check = await request({ op: "meteors.check", path });
  au.pics = null; au.sheet = null;
  if (au.check && !au.check.fits) { toast("That RPF has no aurora.ytd, so it isn't a Northern Lights sky pack.", true); auRender(); return; }
  auRender();
  const res = await request({ op: "aurora.pictures", path });
  if (res && res.pictures) {
    au.pics = await Promise.all(res.pictures.map((p) => new Promise((ok) => { const img = new Image(); img.onload = () => ok({ ...p, img }); img.onerror = () => ok({ ...p, img }); img.src = p.picture; })));
    auRedo();
  }
  auRender();
}

async function auPick() {
  const pick = await request({ op: "host.openDialog", filter: "rpf", title: "Pick your Northern Lights RPF" });
  if (pick && !pick.cancelled) await auUse(pick.path);
}

const auLook = () => ({ mode: au.o.mode, a: auHex(au.o.a), b: auHex(au.o.mode === "one" ? au.o.a : au.o.b), bright: au.o.bright });

async function auInstall() {
  if (!au.src || !au.check || !au.check.fits) { toast("Pick your Northern Lights RPF first.", true); return; }
  if (!(await confirmHost(`Close FiveM first.\n\nThis puts ${au.name}.rpf in FiveM's mods folder: your Northern Lights pack in the new colours. ` +
    `If the original Northern Lights RPF is in mods too, take it out so the two don't sit on top of each other.`))) return;
  au.busy = "Colouring the lights…"; auRender();
  const res = await request({ op: "aurora.install", src: au.src, name: au.name, look: auLook() });
  au.busy = ""; auRender();
  if (res) toast(`Installed ${fileName(res.rpf)} (${res.textures} picture${res.textures === 1 ? "" : "s"} recoloured). Start FiveM and look up at night.`);
}

async function auSave() {
  if (!au.src || !au.check || !au.check.fits) { toast("Pick your Northern Lights RPF first.", true); return; }
  const pick = await request({ op: "host.saveDialog", filter: "rpf", path: au.name + ".rpf" });
  if (!pick || pick.cancelled) return;
  au.busy = "Colouring the lights…"; auRender();
  const res = await request({ op: "aurora.make", src: au.src, dest: pick.path, look: auLook() });
  au.busy = ""; auRender();
  if (res) { toast(`Saved ${fileName(res.rpf)}.`); Host.raw({ op: "host.showFile", path: res.rpf }); }
}

function auRender() {
  const root = au.root;
  if (!root) return;
  const c = au.check, two = au.o.mode !== "one";
  const colour = (key, label) => h("label.cxq", {}, h("span", {}, label),
    h("input", { type: "color", value: au.o[key], oninput: (ev) => { au.o[key] = ev.target.value; auRedo(); } }));
  const out = h("b", { text: Math.round(au.o.bright * 100) + "%" });
  root.replaceChildren(h("div.pk", {},
    h("div.pkhead", {},
      h("h2", { text: "Northern lights" }),
      h("p", { text: "Northern lights in your own colours. A Northern Lights sky pack plays a flipbook of 64 pictures on big curtains high in the sky; this paints its pictures again in the colours you pick — the shape, glow and movement stay exactly as they are." })),
    h("div.pkcard", {},
      h("div.pkrow", {},
        h("div.pklabel", {}, h("b", { text: "1. Your Northern Lights RPF" }),
          h("small.wrap", { text: au.src ? au.src + (c ? (c.fits ? ` — ${c.textures.length} picture${c.textures.length === 1 ? "" : "s"} (${c.textures[0].width} × ${c.textures[0].height})` : " — no aurora.ytd: not a Northern Lights pack") : "")
            : "The tool doesn't come with one — pick the Northern Lights RPF you have." })),
        h("div.pkbtns", {},
          h("button.btn", { text: "Use the one in FiveM", title: "Looks in FiveM's mods folder for a Northern Lights RPF", onclick: async () => {
            const r = await request({ op: "meteors.installed" });
            if (r && r.path) await auUse(r.path); else toast("There's no Northern Lights RPF in FiveM's mods folder.", true);
          } }),
          h("button.btn", { text: "Pick an RPF…", onclick: auPick })))),
    h("div.pkcard", {},
      h("div", { style: { display: "grid", gridTemplateColumns: "minmax(0,1fr) minmax(0,1fr)", gap: "14px" } },
        h("div", {}, h("small.optnote", { text: au.pics ? "Playing, as one curtain shows it" : c && c.fits ? "Loading the pack's pictures…" : "Pick a pack to see it" }),
          h("canvas#auPlay", { width: 512, height: 256, style: { width: "100%", borderRadius: "8px", display: "block" } })),
        h("div", {}, h("small.optnote", { text: "The whole flipbook: 64 pictures" }),
          h("canvas#auSheetView", { width: 512, height: 256, style: { width: "100%", borderRadius: "8px", display: "block", background: "#05070f" } }))),
      h("div.genseg", { style: { marginTop: "10px" } }, h("small", { text: "Looks" }),
        h("div.crlib", {}, AU_LOOKS.map(([name, mode, a, b]) => h("button.nptype" + (au.o.mode === mode && au.o.a === a && (mode === "one" || au.o.b === b) ? ".on" : ""),
          { onclick: () => { Object.assign(au.o, { mode, a, b }); auRedo(); auRender(); } },
          h("b", { text: name }), h("span", { style: { display: "block", height: "8px", borderRadius: "4px", marginTop: "4px", background: mode === "one" ? a : `linear-gradient(90deg, ${a}, ${b})` } }))))),
      h("div.cbctl", { style: { marginTop: "10px" } },
        h("div.genseg", {}, h("small", { text: "Colours" }),
          h("div.seg2", {}, AU_MODES.map(([id, text]) => h("button" + (au.o.mode === id ? ".on" : ""), { text, onclick: () => { au.o.mode = id; auRedo(); auRender(); } })))),
        colour("a", au.o.mode === "height" ? "Bottom" : au.o.mode === "across" ? "One side" : "Colour"),
        two ? colour("b", au.o.mode === "height" ? "Top" : "Other side") : null,
        h("label.cxq", { title: "How bright the lights glow" }, h("span", {}, "Brightness", out),
          h("input", { type: "range", min: "0.3", max: "2", step: "0.05", value: au.o.bright,
            oninput: (ev) => { au.o.bright = +ev.target.value; out.textContent = Math.round(au.o.bright * 100) + "%"; auRedo(); } })))),
    h("div.pkcard", {},
      h("label.npfield", {}, h("span", { text: "Name of the RPF" }),
        h("input.field", { value: au.name, maxlength: "40", spellcheck: "false", oninput: (ev) => { au.name = ev.target.value.replace(/[^A-Za-z0-9_-]+/g, "_"); store.set("aurora.name", au.name); } })),
      h("small.optnote", { text: "Install puts it in FiveM's mods folder; if the original Northern Lights RPF is in there too, take that one out so the two don't overlap. The lights show at night, where the pack puts them." })),
    h("div.pkfoot", {},
      h("small", { text: au.busy || "One RPF, your pack's own models and movement — only the colours change." }),
      h("div.pkbtns", {},
        h("button.btn", { text: "Save as…", disabled: !!au.busy || !c || !c.fits, onclick: auSave }),
        h("button.btn.pink.big", { text: au.busy ? "Working…" : "Install into FiveM", disabled: !!au.busy || !c || !c.fits, onclick: auInstall })))));
  auSheetView();
  cancelAnimationFrame(au.raf);
  au.raf = requestAnimationFrame(auDraw);
}

defineView("aurora", {
  enter(root) { au.root = root; auRender(); if (au.src && !au.check) auUse(au.src); },
  leave() { cancelAnimationFrame(au.raf); au.raf = 0; },
  toolbar() { return []; },
});
