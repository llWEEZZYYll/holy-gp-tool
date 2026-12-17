"use strict";
/* Dragon & crystal pillars. Like the 3D UFOs, this rides on a Northern Lights sky pack: Clouds\
 * DragonScene.cs swaps two of its sky models for a floating island of dark stone pillars, each
 * crowned with a glowing crystal, and a blocky dragon flying round it, and places them high over
 * Los Santos. This page paints the skin both models read, which the pack plays as a 64-picture
 * flipbook (8 × 8 pictures of 512 × 256 px, row by row):
 *  - left half: the stone of the pillars (one 128 × 256 face), a glow for the crystals, a block of
 *    small colour swatches (crystal core, crystal shell, frame bars, bedrock, cage bars, edge light)
 *    and the island's rock (top, side, underside);
 *  - right half: 64 small dragon skins (32 × 32 each, eight 8 × 16 swatches: body top, side,
 *    underside, spines, wing skin, wing glow, eyes, crystal beam). The dragon is built 64 times
 *    round its loop and copy k reads skin k, so picture f paints only skin f and leaves the rest
 *    empty: as the flipbook plays the dragon flies round.
 * The places here are the same numbers as in DragonScene.cs. The dragon and the island are our own
 * design; nothing is taken from any other game, pack or tool. */

const drg = {
  src: store.get("dragon.src", "") || store.get("ufos.src", "") || store.get("meteors.src", ""),
  check: null,
  name: store.get("dragon.name", "holy_dragon"),
  o: Object.assign({
    body: "#2b2733", wing: "#4a1a78", glow: "#c77dff", eyes: "#ff4dff", crystal: "#c45cff", stone: "#0c0915", rock: "#3a2350",
    island: false, x: -300, y: -700, height: 0, length: 340, flight: 900, tallest: 1100, pillars: 12, spread: 2200, floating: 10, seed: 3, loop: 10,
    beams: true, allHours: true, bright: 1, nightGlow: 1, dragon: false,
  }, store.get("dragon.o3", {})),
  busy: "",
  root: null,
  raf: 0, frame: 0, last: 0,
  sheet: null, pixels: null,
  mesh: null, meshKey: "", spin: 0.6, tilt: 0.28, zoom: 1, drag: null,
};

const DRG_W = 4096, DRG_H = 2048, DRG_GRID = 8, DRG_FRAMES = 64;
const DRG = {
  obsidian: [0, 0, 128, 256], halo: [128, 0, 64, 64],
  rockTop: [128, 64, 128, 64], rockSide: [128, 128, 128, 64], rockBottom: [128, 192, 128, 64],
  swatch: (s) => [192 + (s % 4) * 16, Math.floor(s / 4) * 16, 16, 16],
  dragon: (k, s) => [256 + (k % 8) * 32 + (s % 4) * 8, Math.floor(k / 8) * 32 + Math.floor(s / 4) * 16, 8, 16],
};
const S_CORE = 0, S_SHELL = 1, S_BAR = 2, S_BASE = 3, S_OBSTOP = 4, S_CAGE = 5, S_EDGE = 6;
const D_TOP = 0, D_SIDE = 1, D_BOTTOM = 2, D_SPINE = 3, D_WING = 4, D_BONE = 5, D_EYE = 6, D_BEAM = 7;

const drgRgb = (hex) => [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16));
const drgCol = (hex, k = 1, a = 1) => { const [r, g, b] = drgRgb(hex).map((v) => Math.max(0, Math.min(255, Math.round(v * k)))); return `rgba(${r},${g},${b},${Math.max(0, Math.min(1, a))})`; };
const drgHex = (hex, k) => "#" + drgRgb(hex).map((v) => Math.max(0, Math.min(255, Math.round(v * k))).toString(16).padStart(2, "0")).join("");
function drgRand(seed) { let s = seed >>> 0 || 1; return () => ((s = (s * 1664525 + 1013904223) >>> 0) / 4294967296); }

/** Speckled stone: a fill with a sprinkle of lighter and darker flecks, and a dark rim. */
function drgStone(x, ox, oy, [rx, ry, rw, rh], base, fleck, seed, f, rim) {
  x.fillStyle = drgCol(base); x.fillRect(ox + rx, oy + ry, rw, rh);
  const r = drgRand(seed), n = Math.round(rw * rh / 28);
  for (let i = 0; i < n; i++) {
    const px = rx + Math.floor(r() * rw), py = ry + Math.floor(r() * rh), kind = r(), tw = r();
    if (kind < 0.55) { x.fillStyle = drgCol(base, 0.6); x.fillRect(ox + px, oy + py, 2, 2); }
    else if (kind < 0.93) { x.fillStyle = drgCol(fleck, 0.55 + 0.25 * r()); x.fillRect(ox + px, oy + py, 2, 2); }
    else {
      // A few flecks glint, in turn.
      const on = tw;                                         // the same in every picture: no flicker
      x.fillStyle = drgCol(fleck, 1.1 + on * 0.6); x.fillRect(ox + px, oy + py, 2, 2);
    }
  }
  if (rim) { x.strokeStyle = drgCol(base, 0.4); x.lineWidth = 3; x.strokeRect(ox + rx + 1.5, oy + ry + 1.5, rw - 3, rh - 3); }
}

function drgFill(x, ox, oy, [rx, ry, rw, rh], colour) { x.clearRect(ox + rx, oy + ry, rw, rh); x.fillStyle = colour; x.fillRect(ox + rx, oy + ry, rw, rh); }

/** Pixel-style stone: a grid of near-black squares, some a little lighter or purple, a few glinting. */
function drgPixelStone(x, ox, oy, [rx, ry, rw, rh], base, tint, seed, f) {
  const r = drgRand(seed), px = 8;
  for (let yy = 0; yy < rh; yy += px) for (let xx = 0; xx < rw; xx += px) {
    const v = r(), t = r(), tw = r();
    let col;
    if (v < 0.5) col = drgCol(base, 0.75 + t * 0.35);
    else if (v < 0.82) col = drgCol(base, 1.25 + t * 0.5);
    else if (v < 0.97) col = drgCol(tint, 0.22 + t * 0.2);
    else col = drgCol(tint, 0.45 + 0.35 * tw);              // the same in every picture: no flicker
    x.fillStyle = col; x.fillRect(ox + rx + xx, oy + ry + yy, px, px);
  }
}

/** One picture of the flipbook. */
function drgFrame(x, ox, oy, f, o) {
  // Everything but the dragon is the same in every picture, so nothing flashes as the pack plays.
  const pulse = 1;
  const b = o.bright;
  drgPixelStone(x, ox, oy, DRG.obsidian, o.stone, o.crystal, 11, f);
  drgStone(x, ox, oy, DRG.rockTop, o.rock, "#8f6bb8", 21, f, false);
  drgStone(x, ox, oy, DRG.rockSide, drgHex(o.rock, 0.7), "#6d4a96", 22, f, false);
  drgStone(x, ox, oy, DRG.rockBottom, drgHex(o.rock, 0.45), "#4c2f70", 23, f, false);
  // The crystals' glow, breathing.
  const [hx, hy, hw, hh] = DRG.halo;
  x.clearRect(ox + hx, oy + hy, hw, hh);
  const g = x.createRadialGradient(ox + hx + hw / 2, oy + hy + hh / 2, 0, ox + hx + hw / 2, oy + hy + hh / 2, hw / 2 - 1);
  g.addColorStop(0, drgCol("#ffffff", 1, pulse * b));
  g.addColorStop(0.12, drgCol(o.crystal, 1, 0.95 * pulse * b));
  g.addColorStop(0.4, drgCol(o.crystal, 0.55, 0.45 * pulse * b));
  g.addColorStop(1, "rgba(0,0,0,0)");
  x.fillStyle = g; x.fillRect(ox + hx, oy + hy, hw, hh);
  drgFill(x, ox, oy, DRG.swatch(S_CORE), drgCol(o.crystal, (0.8 + 0.45 * pulse) * b));
  drgFill(x, ox, oy, DRG.swatch(S_SHELL), drgCol(o.crystal, 0.6, 0.22));
  drgFill(x, ox, oy, DRG.swatch(S_BAR), drgCol(o.crystal, (0.85 + 0.3 * pulse) * b));
  drgFill(x, ox, oy, DRG.swatch(S_BASE), drgCol("#1d1b22"));
  drgFill(x, ox, oy, DRG.swatch(S_OBSTOP), drgCol(o.stone, 1.4));
  drgFill(x, ox, oy, DRG.swatch(S_CAGE), drgCol("#a7a1b2"));
  drgFill(x, ox, oy, DRG.swatch(S_EDGE), drgCol(o.glow, 0.8 * pulse * b, 0.9));
  // The dragon skins: only skin f is painted in picture f.
  x.clearRect(ox + 256, oy, 256, 256);
  if (!o.dragon) return;
  const k = f;
  const flash = 1;
  drgFill(x, ox, oy, DRG.dragon(k, D_TOP), drgCol(o.body, 1.35));
  drgFill(x, ox, oy, DRG.dragon(k, D_SIDE), drgCol(o.body, 0.9));
  drgFill(x, ox, oy, DRG.dragon(k, D_BOTTOM), drgCol(o.body, 0.55));
  drgFill(x, ox, oy, DRG.dragon(k, D_SPINE), drgCol(o.body, 1.9));
  drgFill(x, ox, oy, DRG.dragon(k, D_WING), drgCol(o.wing, 1, 0.86));
  drgFill(x, ox, oy, DRG.dragon(k, D_BONE), drgCol(o.glow, flash * b));
  drgFill(x, ox, oy, DRG.dragon(k, D_EYE), drgCol(o.eyes, b));
  if (o.beams) drgFill(x, ox, oy, DRG.dragon(k, D_BEAM), drgCol(o.crystal, 0.95 * pulse * b, 0.9));
}

function drgSheet() {
  const cv = document.createElement("canvas");
  cv.width = DRG_W; cv.height = DRG_H;
  const x = cv.getContext("2d");
  for (let f = 0; f < DRG_FRAMES; f++) drgFrame(x, (f % DRG_GRID) * 512, Math.floor(f / DRG_GRID) * 256, f, drg.o);
  drg.sheet = cv;
  drg.pixels = x.getImageData(0, 0, DRG_W, DRG_H).data;
  return cv;
}

/** What DragonScene.cs needs besides the pictures. */
function drgArgs() {
  const o = drg.o;
  return { x: o.x, y: o.y, height: o.height, length: o.length, flight: o.flight, tallest: o.tallest, pillars: o.pillars, seed: o.seed,
    loop: o.loop, beams: o.beams && o.dragon, allHours: o.allHours, glow: o.nightGlow, island: o.island, spread: o.spread, floating: o.floating, dragon: o.dragon };
}

// ---------------------------------------------------------------- the 3D preview

async function drgLoadMesh() {
  const a = drgArgs();
  const key = JSON.stringify([a.length, a.flight, a.tallest, a.pillars, a.seed, a.beams, a.island, a.spread, a.floating, a.dragon]);
  if (key === drg.meshKey && drg.mesh) return;
  drg.meshKey = key;
  const m = await request({ op: "dragon.preview", ...a });
  if (m && key === drg.meshKey) drg.mesh = m;
}

/** The colour (and see-through-ness) a point of the skin has in picture f. */
function drgSample(u, v, f) {
  const px = Math.floor((u / 0.125) * 512) + (f % DRG_GRID) * 512;
  const py = Math.floor(((v + 1) / 0.125) * 256) + Math.floor(f / DRG_GRID) * 256;
  if (px < 0 || py < 0 || px >= DRG_W || py >= DRG_H) return null;
  const i = (py * DRG_W + px) * 4, d = drg.pixels;
  return [d[i], d[i + 1], d[i + 2], d[i + 3] / 255];
}

/** Draws the scene in picture f, seen from round the island: painter's order, flat colours. */
function drgRender3d(cv, f, cam) {
  const x = cv.getContext("2d"), W = cv.width, H = cv.height;
  const g = x.createLinearGradient(0, 0, 0, H);
  g.addColorStop(0, "#12062a"); g.addColorStop(0.6, "#2c0f5c"); g.addColorStop(1, "#4b1d8c");
  x.fillStyle = g; x.fillRect(0, 0, W, H);
  for (let i = 0; i < 220; i++) { x.fillStyle = `rgba(230,210,255,${0.25 + 0.5 * ((i * 37) % 10) / 10})`; x.fillRect((i * 7919) % W, (i * 104729) % H, 1.3, 1.3); }
  const m = drg.mesh;
  if (!m || !drg.pixels) return;
  const R = (cam.dist || Math.max(700, drg.o.flight * 2.4, drg.o.island ? 0 : drg.o.spread * 2.2)) / cam.zoom;
  const [tx, ty, tz] = cam.at || [0, 0, drg.o.tallest * 0.45];
  const ex = tx + Math.cos(cam.spin) * Math.cos(cam.tilt) * R, ey = ty + Math.sin(cam.spin) * Math.cos(cam.tilt) * R, ez = tz + Math.sin(cam.tilt) * R;
  let fx = tx - ex, fy = ty - ey, fz = tz - ez; const fl = Math.hypot(fx, fy, fz); fx /= fl; fy /= fl; fz /= fl;
  let rx = fy, ry = -fx; const rl = Math.hypot(rx, ry); rx /= rl; ry /= rl;
  const ux = ry * fz, uy = -rx * fz, uz = rx * fy - ry * fx;
  const focal = W / 2 / Math.tan(0.5 * 50 * Math.PI / 180);
  const tris = [];
  const halos = [];
  for (const [part, add] of [[m.solid, false], [m.glow, true]]) {
    const v = part.v, I = part.i, n = v.length / 6;
    const sx = new Float32Array(n), sy = new Float32Array(n), sz = new Float32Array(n);
    for (let p = 0; p < n; p++) {
      const dx = v[p * 6] - ex, dy = v[p * 6 + 1] - ey, dz = v[p * 6 + 2] - ez;
      const cz = dx * fx + dy * fy + dz * fz;
      sz[p] = cz; sx[p] = W / 2 + (dx * rx + dy * ry) / cz * focal; sy[p] = H / 2 - (dx * ux + dy * uy + dz * uz) / cz * focal;
    }
    for (let t = 0; t < I.length; t += 3) {
      const a = I[t], b = I[t + 1], c = I[t + 2];
      if (sz[a] < 5 || sz[b] < 5 || sz[c] < 5) continue;
      const cross = (sx[b] - sx[a]) * (sy[c] - sy[a]) - (sx[c] - sx[a]) * (sy[b] - sy[a]);
      if (cross >= 0) continue;                                   // facing away
      const u = (v[a * 6 + 3] + v[b * 6 + 3] + v[c * 6 + 3]) / 3, vv = (v[a * 6 + 4] + v[b * 6 + 4] + v[c * 6 + 4]) / 3;
      const hx = (u / 0.125) * 512, hy = ((vv + 1) / 0.125) * 256;
      if (add && hx >= DRG.halo[0] && hx < DRG.halo[0] + DRG.halo[2] && hy < DRG.halo[3]) {
        // The middle of the halo square: the middle of the triangle's longest side.
        const d2 = (p, q) => (v[p * 6] - v[q * 6]) ** 2 + (v[p * 6 + 1] - v[q * 6 + 1]) ** 2 + (v[p * 6 + 2] - v[q * 6 + 2]) ** 2;
        const [p, q] = [[a, b], [b, c], [a, c]].sort((m1, m2) => d2(m2[0], m2[1]) - d2(m1[0], m1[1]))[0];
        halos.push([(sx[p] + sx[q]) / 2, (sy[p] + sy[q]) / 2, Math.hypot(sx[p] - sx[q], sy[p] - sy[q]) / 2]);
        continue;
      }
      const col = drgSample(u, vv, f);
      if (!col || col[3] < 0.02) continue;
      const shade = add ? 1 : 0.8 + 0.25 * v[a * 6 + 5];
      tris.push([sz[a] + sz[b] + sz[c], sx[a], sy[a], sx[b], sy[b], sx[c], sy[c], col, shade, add]);
    }
  }
  tris.sort((p, q) => q[0] - p[0]);
  for (const [, ax, ay, bx, by, cx, cy, col, shade, add] of tris) {
    x.globalCompositeOperation = add ? "lighter" : "source-over";
    x.fillStyle = `rgba(${Math.min(255, col[0] * shade)},${Math.min(255, col[1] * shade)},${Math.min(255, col[2] * shade)},${col[3]})`;
    x.beginPath(); x.moveTo(ax, ay); x.lineTo(bx, by); x.lineTo(cx, cy); x.closePath(); x.fill();
    if (!add && col[3] > 0.95) { x.strokeStyle = x.fillStyle; x.lineWidth = 0.6; x.stroke(); }
  }
  // The crystals' glow: soft light round each crystal.
  x.globalCompositeOperation = "lighter";
  const pulse = 1;
  const seen = new Set();
  for (const [hx, hy, hr] of halos) {
    const key = Math.round(hx / 4) + "," + Math.round(hy / 4);
    if (seen.has(key)) continue; seen.add(key);
    const r = Math.max(4, hr * 0.6);
    const gg = x.createRadialGradient(hx, hy, 0, hx, hy, r);
    gg.addColorStop(0, drgCol("#ffffff", 1, 0.9 * pulse)); gg.addColorStop(0.2, drgCol(drg.o.crystal, 1, 0.6 * pulse)); gg.addColorStop(1, "rgba(0,0,0,0)");
    x.fillStyle = gg; x.fillRect(hx - r, hy - r, r * 2, r * 2);
  }
  x.globalCompositeOperation = "source-over";
}

function drgDraw(now) {
  const cv = $("drgPlay");
  if (!cv || !cv.isConnected || current !== "dragon") { drg.raf = 0; return; }
  const fps = 64 / Math.max(2, drg.o.loop);
  if (now - drg.last > 1000 / fps) { drg.frame = (drg.frame + 1) % DRG_FRAMES; drg.last = now; }
  if (!drg.drag) drg.spin += 0.0012;
  drgRender3d(cv, drg.frame, { spin: drg.spin, tilt: drg.tilt, zoom: drg.zoom });
  drg.raf = requestAnimationFrame(drgDraw);
}

// ---------------------------------------------------------------- the page

async function drgUse(path) {
  drg.src = path; store.set("dragon.src", path);
  drg.check = await request({ op: "meteors.check", path });
  if (drg.check && !drg.check.fits) toast("That RPF has no aurora.ytd, so it isn't a Northern Lights sky pack.", true);
  drgRender();
}

async function drgPick() {
  const pick = await request({ op: "host.openDialog", filter: "rpf", title: "Pick your Northern Lights RPF (or one made from it)" });
  if (pick && !pick.cancelled) await drgUse(pick.path);
}

function drgImage() { return (drg.sheet || drgSheet()).toDataURL("image/png"); }

function drgBlank() {
  const cv = document.createElement("canvas");
  cv.width = DRG_W; cv.height = DRG_H;
  return cv.toDataURL("image/png");
}

function drgDone(res, verb) {
  toast(`${verb} ${fileName(res.rpf)}: the dragon and ${res.pillars} crystal pillars over Los Santos${res.allHours ? ", day and night" : ""}.`);
}

async function drgInstall() {
  if (!drg.src || !drg.check || !drg.check.fits) { toast("Pick your Northern Lights RPF first.", true); return; }
  if (!(await confirmHost(`Close FiveM first.\n\nThis puts ${drg.name}.rpf in FiveM's mods folder: your Northern Lights pack with two of its sky models swapped for the dragon and the pillars. ` +
    `If the original Northern Lights RPF (or a UFO, shooting-star or other one made from it) is in mods too, take it out so they don't sit on top of each other.`))) return;
  drg.busy = "Building…"; drgRender();
  const res = await request({ op: "dragon.install", src: drg.src, name: drg.name, image: drgImage(), blank: drgBlank(), ...drgArgs() });
  drg.busy = ""; drgRender();
  if (res) drgDone(res, "Installed");
}

async function drgSave() {
  if (!drg.src || !drg.check || !drg.check.fits) { toast("Pick your Northern Lights RPF first.", true); return; }
  const pick = await request({ op: "host.saveDialog", filter: "rpf", path: drg.name + ".rpf" });
  if (!pick || pick.cancelled) return;
  drg.busy = "Building…"; drgRender();
  const res = await request({ op: "dragon.make", src: drg.src, dest: pick.path, image: drgImage(), blank: drgBlank(), ...drgArgs() });
  drg.busy = ""; drgRender();
  if (res) { drgDone(res, "Saved"); Host.raw({ op: "host.showFile", path: res.rpf }); }
}

function drgRender() {
  const root = drg.root;
  if (!root) return;
  let timer = 0;
  const changed = (shape) => {
    store.set("dragon.o3", drg.o);
    drgSheet();
    if (shape) { clearTimeout(timer); timer = setTimeout(drgLoadMesh, 250); }
  };
  const slider = (label, key, min, max, step, show, hint, shape) => {
    const out = h("b", { text: show(drg.o[key]) });
    return h("label.cxq", { title: hint || "" }, h("span", {}, label, out),
      h("input", { type: "range", min: String(min), max: String(max), step: String(step), value: drg.o[key],
        oninput: (ev) => { drg.o[key] = +ev.target.value; out.textContent = show(drg.o[key]); changed(shape); } }));
  };
  const colour = (label, key) => h("label.cxq", {}, h("span", {}, label),
    h("input", { type: "color", value: drg.o[key], oninput: (ev) => { drg.o[key] = ev.target.value; changed(false); } }));
  const tick = (label, key, shape) => h("label.check", {},
    h("input", { type: "checkbox", checked: drg.o[key], onchange: (ev) => { drg.o[key] = ev.target.checked; changed(shape); } }), label);
  const m = (v) => v + " m";
  const c = drg.check, island = drg.o.island;
  const setStyle = (isl) => {
    Object.assign(drg.o, isl ? { island: true, height: 650, length: 150, flight: 420, tallest: 260, pillars: 10 }
      : { island: false, height: 0, length: 340, flight: 900, tallest: 1100, pillars: 12 });
    store.set("dragon.o3", drg.o); drg.meshKey = ""; drgRender();
  };
  const style = h("div.pkrow", {}, h("div.pklabel", {}, h("b", { text: "Style" }),
      h("small.wrap", { text: island ? "A floating island of crystal pillars high over the city, the dragon circling it." : "Giant black towers standing round the city with neon crystals floating over them, the dragon flying between them." })),
    h("div.pkbtns", {},
      h(island ? "button.btn" : "button.btn.pink", { text: "Giant towers", onclick: () => setStyle(false) }),
      h(island ? "button.btn.pink" : "button.btn", { text: "Floating island", onclick: () => setStyle(true) })));
  const play = h("canvas#drgPlay", { width: 1280, height: 640, style: { width: "100%", borderRadius: "8px", display: "block", cursor: "grab", touchAction: "none" },
    onpointerdown: (ev) => { drg.drag = { x: ev.clientX, y: ev.clientY, spin: drg.spin, tilt: drg.tilt }; ev.target.setPointerCapture(ev.pointerId); },
    onpointermove: (ev) => { if (!drg.drag) return; drg.spin = drg.drag.spin - (ev.clientX - drg.drag.x) * 0.008; drg.tilt = Math.max(-0.6, Math.min(1.2, drg.drag.tilt + (ev.clientY - drg.drag.y) * 0.006)); },
    onpointerup: () => { drg.drag = null; },
    onwheel: (ev) => { ev.preventDefault(); drg.zoom = Math.max(0.5, Math.min(4, drg.zoom * (ev.deltaY < 0 ? 1.1 : 0.9))); } });
  root.replaceChildren(h("div.pk", {},
    h("div.pkhead", {},
      h("h2", { text: "Dragon & crystal pillars" }),
      h("p", { text: "Giant black stone towers round Los Santos with glowing crystals floating over them, and a dragon flying between them beating its wings. Like the UFOs, it rides on a Northern Lights sky pack you have: two of its sky models become the towers and the dragon. No script needed." }),
      style),
    h("div.pkcard", {},
      h("div.pkrow", {},
        h("div.pklabel", {}, h("b", { text: "1. Your Northern Lights RPF" }),
          h("small.wrap", { text: drg.src ? drg.src + (c ? (c.fits ? ` — ${c.textures.length} sheet picture${c.textures.length === 1 ? "" : "s"}` : " — no aurora.ytd: not a Northern Lights pack") : "")
            : "The tool doesn't come with one — pick the Northern Lights RPF you have (or one made from it)." })),
        h("div.pkbtns", {},
          h("button.btn", { text: "Use the one in FiveM", title: "Looks in FiveM's mods folder for a Northern Lights RPF or one made from it", onclick: async () => {
            const r = await request({ op: "meteors.installed" });
            if (r && r.path) await drgUse(r.path); else toast("There's no Northern Lights RPF (or one made from it) in FiveM's mods folder.", true);
          } }),
          h("button.btn", { text: "Pick an RPF…", onclick: drgPick })))),
    h("div.pkcard", {},
      h("small.optnote", { text: "Preview — drag to look round, scroll to zoom. The dragon moves the way it will in the game: one step of its loop per flipbook picture." }),
      play,
      h("div.cbctl", { style: { marginTop: "10px" } },
        colour("Dragon", "body"), colour("Wing skin", "wing"), colour("Wing glow", "glow"), colour("Eyes", "eyes"),
        colour("Crystals", "crystal"), colour("Pillar stone", "stone"), colour("Island rock", "rock"),
        slider("Dragon size", "length", 60, 600, 10, m, "Nose to tail", true),
        slider("Flight loop", "flight", 220, 2500, 10, m, "How far from the middle the dragon flies", true),
        slider("Tallest pillar", "tallest", 120, island ? 450 : 1600, 10, m, "The other pillars are shorter", true),
        slider("Pillars", "pillars", 4, 16, 1, String, "How many pillars there are", true),
        ...(island ? [] : [
          slider("Tower distance", "spread", 800, 3800, 50, (v) => (v / 1000).toFixed(2) + " km", "How far out from the middle the towers stand", true),
          slider("Floating crystals", "floating", 0, 24, 1, String, "Extra crystals floating in the sky between the towers", true)]),
        slider("Layout", "seed", 1, 50, 1, (v) => "#" + v, "A different set of pillars", true),
        slider("One lap takes", "loop", 5, 30, 1, (v) => v + " s", "How long the dragon takes to fly once round (the pack plays its flipbook at this speed)"),
        slider(island ? "Height over the city" : "Ground level", "height", island ? 300 : -100, island ? 1500 : 300, island ? 25 : 10, m, island ? "Where the island floats" : "Raise this if the towers' feet show above the ground"),
        slider("East / west", "x", -3000, 3000, 50, (v) => (v / 1000).toFixed(2) + " km", "Map position of the island (city centre is about -0.3 km)"),
        slider("North / south", "y", -3500, 7000, 50, (v) => (v / 1000).toFixed(2) + " km", "Map position of the island (city centre is about -0.7 km)"),
        slider("Brightness", "bright", 0.4, 1, 0.05, (v) => Math.round(v * 100) + "%"),
        slider("Night glow", "nightGlow", 0.2, 3, 0.1, (v) => Math.round(v * 100) + "%", "How brightly the stone and the dragon show at night"),
        tick("Dragon flying round (it moves in steps, one per flipbook picture)", "dragon", true),
        tick("Beams from the crystals to the dragon", "beams", true),
        tick("Show all day and night (the pack's own models only show 8 pm – 6 am)", "allHours", false)),
      h("small.optnote", { text: island ? "Everything else from the Northern Lights pack is hidden. The island floats over the city by default: look up from downtown, Vespucci or the Vinewood Hills."
        : "Everything else from the Northern Lights pack is hidden. The towers stand round the city: you'll see them over the rooftops from anywhere in Los Santos. For the purple sky and purple light over everything, set the timecycle colours in your graphics pack too." })),
    h("div.pkcard", {},
      h("label.npfield", {}, h("span", { text: "Name of the RPF" }),
        h("input.field", { value: drg.name, maxlength: "40", spellcheck: "false", oninput: (ev) => { drg.name = ev.target.value.replace(/[^A-Za-z0-9_-]+/g, "_"); store.set("dragon.name", drg.name); } })),
      h("small.optnote", { text: "Install puts it in FiveM's mods folder; if the original Northern Lights RPF (or the UFOs made from it) is in there too, take that one out so the two don't overlap." })),
    h("div.pkfoot", {},
      h("small", { text: drg.busy || "One RPF. No script, no weather files, and your other packs stay as they are." }),
      h("div.pkbtns", {},
        h("button.btn", { text: "Save as…", disabled: !!drg.busy || !c || !c.fits, onclick: drgSave }),
        h("button.btn.pink.big", { text: drg.busy ? "Working…" : "Install into FiveM", disabled: !!drg.busy || !c || !c.fits, onclick: drgInstall })))));
  drgSheet();
  drgLoadMesh();
  cancelAnimationFrame(drg.raf);
  drg.raf = requestAnimationFrame(drgDraw);
}

defineView("dragon", {
  enter(root) { drg.root = root; drgRender(); if (drg.src && !drg.check) drgUse(drg.src); },
  leave() { cancelAnimationFrame(drg.raf); drg.raf = 0; },
  toolbar() { return []; },
});
