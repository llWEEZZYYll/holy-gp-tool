"use strict";
/* Colour-changing clouds. Like the shooting stars and fireworks, they ride on a Northern Lights sky
 * pack: that kind of pack plays a 64-picture flipbook on big sheets high in the sky. Here one of its
 * sheet models is swapped for a cloud of 3D blocks (Clouds\BlockClouds.cs), and this page draws the
 * 64 pictures: the same band of your colours, a step further on in each. Every block reads the
 * pictures at a spot set by where it is in the cloud, so as the animation plays the colours sweep
 * through the blocks while the blocks stay still. The Northern Lights pack is the person's own copy;
 * nothing of it comes with the tool. */

const bc = {
  src: store.get("blocks.src", "") || store.get("fireworks.src", "") || store.get("meteors.src", ""),
  check: null,
  name: store.get("blocks.name", "holy_blockclouds"),
  o: Object.assign({
    colours: ["#3ceb46", "#28d7af", "#285fff", "#962df5", "#ebebf0", "#ebd223", "#f56919"],
    bright: 0.75, seed: 11, block: 58, size: 1, thick: 1, spread: 0.35, spacing: 1050, low: 650, high: 900,
  }, store.get("blocks.o", {})),
  mesh: null, order: null,
  busy: "",
  root: null,
  raf: 0, frame: 0, last: 0,
};

const BC_W = 4096, BC_H = 2048, BC_GRID = 8, BC_CW = BC_W / BC_GRID, BC_CH = BC_H / BC_GRID;
// The shade columns inside each picture: tops, sides one way, sides the other way, bottoms.
const BC_SHADES = [[0, 0.03, 1.0], [0.03, 0.07, 0.80], [0.07, 0.10, 0.64], [0.10, 0.125, 0.48]];

const bcRgb = (hex) => [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16));

/** Your colours as one loop: h 0..1 round the loop, blended between neighbours. */
function bcBand(h) {
  const cols = bc.o.colours.map(bcRgb);
  if (cols.length === 1) return cols[0];
  const t = (((h % 1) + 1) % 1) * cols.length, i = Math.floor(t) % cols.length, k = t - Math.floor(t);
  const a = cols[i], b = cols[(i + 1) % cols.length];
  return a.map((v, c) => v + (b[c] - v) * k);
}

/** The 64 pictures: down each one the colour band, a step (1/64 of the loop) further on in each. */
function bcSheet() {
  const cv = document.createElement("canvas"); cv.width = BC_W; cv.height = BC_H;
  const x = cv.getContext("2d");
  for (let f = 0; f < 64; f++) {
    const ox = (f % BC_GRID) * BC_CW, oy = Math.floor(f / BC_GRID) * BC_CH;
    for (let y = 0; y < BC_CH; y++) {
      const c = bcBand(f / 64 - y / BC_CH);
      for (const [a, b, shade] of BC_SHADES) {
        const k = shade * bc.o.bright;
        x.fillStyle = `rgb(${Math.round(c[0] * k)},${Math.round(c[1] * k)},${Math.round(c[2] * k)})`;
        x.fillRect(ox + Math.round(a / 0.125 * BC_CW), oy + y, Math.round((b - a) / 0.125 * BC_CW) + 1, 1);
      }
    }
  }
  return cv;
}

/** The shape from the app (same maker the build uses), sorted back to front for the preview's view. */
async function bcShape() {
  const res = await Host.raw({ op: "blocks.preview", ...bc.o });
  if (!res || !res.ok) { bc.mesh = null; return; }
  bc.mesh = res;
  const P = res.pos, I = res.index, tris = [];
  const a = 0.52;
  for (let t = 0; t < I.length; t += 3) {
    let depth = 0;
    for (let j = 0; j < 3; j++) { const v = I[t + j] * 3; depth += P[v] * Math.sin(a) + P[v + 1] * Math.cos(a); }
    tris.push([t, depth]);
  }
  tris.sort((p, q) => q[1] - p[1]);
  bc.order = tris.map((p) => p[0]);
  bcInfo();
}

function bcInfo() {
  const el = $("bcInfo");
  if (el && bc.mesh) el.textContent = `${bc.mesh.blocks} blocks in each cloud · about ${bcCount()} clouds over the map`;
}

/** Roughly how many clouds the spacing gives (the app's grid, less its gaps). */
function bcCount() {
  const s = Math.max(500, Math.min(4000, bc.o.spacing));
  return Math.round(Math.ceil(8000 / s) * Math.ceil(11900 / s) * 0.82);
}

/** The preview: one cloud seen from below at an angle, its colours playing the way the sky plays them
 *  (64 pictures in about 5 seconds, the Northern Lights pack's own speed). */
function bcDraw(now) {
  const cv = $("bcPlay");
  if (!cv || !cv.isConnected || current !== "blockclouds") { bc.raf = 0; return; }
  const x = cv.getContext("2d"), w = cv.width, h = cv.height;
  const g = x.createLinearGradient(0, 0, 0, h);
  g.addColorStop(0, "#03061a"); g.addColorStop(1, "#0f2370");
  x.fillStyle = g; x.fillRect(0, 0, w, h);
  for (let i = 0; i < 70; i++) {
    x.globalAlpha = 0.3 + 0.4 * (Math.sin(i * 12.9 + now / 800) * 0.5 + 0.5);
    x.fillStyle = "#cfe0ff";
    x.fillRect((Math.sin(i * 91.7) * 0.5 + 0.5) * w, (Math.sin(i * 47.3 + 2) * 0.5 + 0.5) * h, 1, 1);
  }
  x.globalAlpha = 1;
  if (now - bc.last > 4970 / 64) { bc.frame = (bc.frame + 1) % 64; bc.last = now; }
  const m = bc.mesh;
  if (m && bc.order) {
    const P = m.pos, U = m.uv, I = m.index, a = 0.52;
    let ext = 1;
    for (let i = 0; i < P.length; i += 3) ext = Math.max(ext, Math.abs(P[i]), Math.abs(P[i + 1]));
    const sc = (w * 0.42) / ext;
    const proj = (v) => {
      const X = P[v] * Math.cos(a) - P[v + 1] * Math.sin(a), Y = P[v] * Math.sin(a) + P[v + 1] * Math.cos(a);
      return [w / 2 + X * sc, h * 0.62 - (P[v + 2] * 0.9 - Y * 0.42) * sc];
    };
    for (const t of bc.order) {
      const i0 = I[t], i1 = I[t + 1], i2 = I[t + 2];
      const u = (U[i0 * 2] + U[i1 * 2] + U[i2 * 2]) / 3, v = (U[i0 * 2 + 1] + U[i1 * 2 + 1] + U[i2 * 2 + 1]) / 3;
      const shade = (BC_SHADES.find(([s0, s1]) => u >= s0 && u < s1 + 1e-6) || BC_SHADES[0])[2] * bc.o.bright;
      const c = bcBand(bc.frame / 64 - (v + 0.5) / 0.125);
      const [ax, ay] = proj(i0 * 3), [bx, by] = proj(i1 * 3), [cx, cy] = proj(i2 * 3);
      x.fillStyle = `rgb(${c.map((q) => Math.round(q * shade)).join(",")})`;
      x.beginPath(); x.moveTo(ax, ay); x.lineTo(bx, by); x.lineTo(cx, cy); x.closePath(); x.fill();
    }
  }
  bc.raf = requestAnimationFrame(bcDraw);
}

async function bcUse(path) {
  bc.src = path; store.set("blocks.src", path);
  bc.check = await request({ op: "meteors.check", path });
  if (bc.check && !bc.check.fits) toast("That RPF has no aurora.ytd, so it isn't a Northern Lights sky pack.", true);
  bcRender();
}

async function bcPick() {
  const pick = await request({ op: "host.openDialog", filter: "rpf", title: "Pick your Northern Lights RPF" });
  if (pick && !pick.cancelled) await bcUse(pick.path);
}

function bcDone(res) {
  toast(`Saved ${fileName(res.rpf)} — ${res.clouds} clouds of ${res.blocks} blocks. Start FiveM and look up.`);
}

async function bcInstall() {
  if (!bc.src || !bc.check || !bc.check.fits) { toast("Pick your Northern Lights RPF first.", true); return; }
  if (!(await confirmHost(`Close FiveM first.\n\nThis puts ${bc.name}.rpf in FiveM's mods folder: your Northern Lights pack turned into colour-changing block clouds. ` +
    `Take the Northern Lights RPF (and any shooting-star or fireworks one) out of mods - they use the same sky sheets, so only one of them can show.`))) return;
  bc.busy = "Building the clouds…"; bcRender();
  const res = await request({ op: "blocks.install", src: bc.src, name: bc.name, image: bcSheet().toDataURL("image/png"), ...bc.o });
  bc.busy = ""; bcRender();
  if (res) bcDone(res);
}

async function bcSave() {
  if (!bc.src || !bc.check || !bc.check.fits) { toast("Pick your Northern Lights RPF first.", true); return; }
  const pick = await request({ op: "host.saveDialog", filter: "rpf", path: bc.name + ".rpf" });
  if (!pick || pick.cancelled) return;
  bc.busy = "Building the clouds…"; bcRender();
  const res = await request({ op: "blocks.make", src: bc.src, dest: pick.path, image: bcSheet().toDataURL("image/png"), ...bc.o });
  bc.busy = ""; bcRender();
  if (res) { bcDone(res); Host.raw({ op: "host.showFile", path: res.rpf }); }
}

const BC_PRESETS = [
  ["Rainbow", ["#3ceb46", "#28d7af", "#285fff", "#962df5", "#ebebf0", "#ebd223", "#f56919"]],
  ["Neon", ["#ff2bd6", "#7a2bff", "#2bd9ff", "#2bff88"]],
  ["Sunset", ["#ff5a1f", "#ff2d6f", "#b02bff", "#ffb31f"]],
  ["Ice", ["#e8f4ff", "#7fd0ff", "#2f6bff", "#b9a8ff"]],
  ["Christmas", ["#ff2030", "#ffffff", "#1fff5a", "#ffffff"]],
];

function bcRender() {
  const root = bc.root;
  if (!root) return;
  const save = () => store.set("blocks.o", bc.o);
  const reshape = async () => { save(); await bcShape(); };
  const slider = (label, key, min, max, step, show, hint, shape) => {
    const out = h("b", { text: show(bc.o[key]) });
    return h("label.cxq", { title: hint || "" }, h("span", {}, label, out),
      h("input", { type: "range", min: String(min), max: String(max), step: String(step), value: bc.o[key],
        oninput: (ev) => { bc.o[key] = +ev.target.value; out.textContent = show(bc.o[key]); if (!shape) save(); bcInfo(); },
        onchange: () => { if (shape) reshape(); } }));
  };
  const colourRow = h("div", { style: { display: "flex", gap: "8px", flexWrap: "wrap", alignItems: "center" } },
    ...bc.o.colours.map((c, i) => h("span", { style: { display: "inline-flex", alignItems: "center", gap: "2px" } },
      h("input", { type: "color", value: c, title: "Colour " + (i + 1), oninput: (ev) => { bc.o.colours[i] = ev.target.value; save(); } }),
      bc.o.colours.length > 2 ? h("button.btn", { text: "×", title: "Take this colour out", style: { padding: "2px 7px" }, onclick: () => { bc.o.colours.splice(i, 1); save(); bcRender(); } }) : null)),
    bc.o.colours.length < 8 ? h("button.btn", { text: "+ Colour", onclick: () => { bc.o.colours.push("#ffffff"); save(); bcRender(); } }) : null);
  const c = bc.check;
  root.replaceChildren(h("div.pk", {},
    h("div.pkhead", {},
      h("h2", { text: "Colour-changing clouds" }),
      h("p", { text: "Big 3D block clouds across the whole sky, with your colours sweeping through them while the blocks stay still. They ride on a Northern Lights sky pack: that kind of pack plays a 64-picture animation on sheets high in the sky. This turns those sheets into block clouds and the animation into your colours." })),
    h("div.pkcard", {},
      h("div.pkrow", {},
        h("div.pklabel", {}, h("b", { text: "1. Your Northern Lights RPF" }),
          h("small.wrap", { text: bc.src ? bc.src + (c ? (c.fits ? " — ready" : " — no aurora.ytd: not a Northern Lights pack") : "")
            : "The tool doesn't come with one — pick the Northern Lights RPF you have." })),
        h("div.pkbtns", {},
          h("button.btn", { text: "Use the one in FiveM", onclick: async () => {
            const r = await request({ op: "meteors.installed" });
            if (r && r.path) await bcUse(r.path); else toast("There's no Northern Lights RPF in FiveM's mods folder.", true);
          } }),
          h("button.btn", { text: "Pick an RPF…", onclick: bcPick })))),
    h("div.pkcard", {},
      h("small.optnote", { text: "One cloud, playing the way it does in the sky" }),
      h("canvas#bcPlay", { width: 760, height: 300, style: { width: "100%", borderRadius: "8px", display: "block" } }),
      h("small.optnote#bcInfo", { text: "" }),
      h("div", { style: { margin: "10px 0 4px" } }, h("b", { text: "Colours" }), h("small.optnote", { text: " — they sweep through the clouds in this order, round and round" })),
      colourRow,
      h("div.pr-row", { style: { marginTop: "8px", display: "flex", gap: "6px", flexWrap: "wrap" } },
        ...BC_PRESETS.map(([n, cols]) => h("button.btn", { text: n, onclick: () => { bc.o.colours = [...cols]; save(); bcRender(); } }))),
      h("div.cbctl", { style: { marginTop: "10px" } },
        slider("Brightness", "bright", 0.3, 1, 0.05, (v) => Math.round(v * 100) + "%", "Lower keeps the blocks from washing the world in their colour"),
        slider("Colour bands", "spread", 0.1, 1, 0.05, (v) => (v < 0.25 ? "wide" : v > 0.6 ? "many" : "medium"), "How much of your colour loop one cloud shows at once: wide bands, or lots of colours across it", true),
        slider("Block size", "block", 30, 100, 2, (v) => v + " m", "How big each block is", true),
        slider("Cloud size", "size", 0.6, 1.4, 0.05, (v) => Math.round(v * 100) + "%", "How wide each cloud is", true),
        slider("Thickness", "thick", 0.5, 1.6, 0.1, (v) => Math.round(v * 100) + "%", "How tall each cloud is", true),
        slider("Space between", "spacing", 700, 2500, 50, (v) => (v / 1000).toFixed(2) + " km", "Less space = more clouds over the map"),
        slider("Height", "low", 400, 1200, 25, (v) => v + "–" + (v + 250) + " m", "How high up the clouds sit"),
        h("button.btn", { text: "New shape", title: "Another cloud shape", onclick: () => { bc.o.seed = Math.floor(Math.random() * 100000); reshape(); } }))),
    h("div.pkcard", {},
      h("label.npfield", {}, h("span", { text: "Name of the RPF" }),
        h("input.field", { value: bc.name, maxlength: "40", spellcheck: "false", oninput: (ev) => { bc.name = ev.target.value.replace(/[^A-Za-z0-9_-]+/g, "_"); store.set("blocks.name", bc.name); } })),
      h("small.optnote", { text: "Best with a night or all-night pack. Only one of Northern Lights, shooting stars, fireworks or colour-changing clouds can be in mods at a time: they share the same sky sheets." })),
    h("div.pkfoot", {},
      h("small", { text: bc.busy || "One RPF. No script, no weather files, and your other packs stay as they are." }),
      h("div.pkbtns", {},
        h("button.btn", { text: "Save as…", disabled: !!bc.busy || !c || !c.fits, onclick: bcSave }),
        h("button.btn.pink.big", { text: bc.busy ? "Working…" : "Install into FiveM", disabled: !!bc.busy || !c || !c.fits, onclick: bcInstall })))));
  bc.o.high = bc.o.low + 250;
  if (!bc.mesh) bcShape(); else bcInfo();
  cancelAnimationFrame(bc.raf);
  bc.raf = requestAnimationFrame(bcDraw);
}

defineView("blockclouds", {
  enter(root) { bc.root = root; bcRender(); if (bc.src && !bc.check) bcUse(bc.src); },
  leave() { cancelAnimationFrame(bc.raf); bc.raf = 0; },
  toolbar() { return []; },
});
