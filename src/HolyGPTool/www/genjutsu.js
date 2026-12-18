"use strict";
/* Red moon genjutsu. Like the towers scene, this rides on a Northern Lights sky pack: Clouds\
 * GenjutsuScene.cs swaps two of its sky models for a giant blood-red moon with a swirl of dark
 * cloud round it, tall wooden crosses with torn banners standing round the city, and crows hanging
 * still in the sky. This page paints the one picture both models read (the pack's 64-picture
 * flipbook, 8 × 8 pictures of 512 × 256 px; every picture is the same, so nothing flickers):
 *   moon 0,0 256×256 · wood 256,0 64×256 · banner 320,0 96×256 · crow (wings out) 416,0 96×64 ·
 *   crow (wings up) 416,64 96×64 · glow 416,128 64×64 · cloud streak 416,192 96×64
 * (the same numbers as GenjutsuScene.cs). Everything here is our own drawing: no symbol, emblem or
 * picture from any show, game or other pack. */

const gj = {
  src: store.get("genjutsu.src", "") || store.get("dragon.src", "") || store.get("ufos.src", ""),
  check: null,
  name: store.get("genjutsu.name", "holy_genjutsu"),
  o: Object.assign({
    moon: "#ff2a1a", cloth: "#1c0606", band: "#9e0f0f", wood: "#2a1912", vortex: "#5a0606",
    crosses: 0, tallest: 520, spread: 2000, moonSize: 1600, moonHeight: 4200, moonDistance: 10000, moonAngle: 70,
    vortexOn: false, crows: 0, seed: 5, allHours: true, nightGlow: 2.5, x: -300, y: -700, height: 0, eye: true,
    spin: true, change: true, loop: 8, big: true,
  }, store.get("genjutsu.o3", {})),
  frame: 0, last: 0, pixels: null,
  busy: "", root: null, raf: 0,
  cell: null, sheet: null,
  mesh: null, meshKey: "", spin: -1.9, tilt: 0.12, zoom: 1, drag: null, dirty: true,
};

const GJ = {
  moon: [0, 0, 256, 256], wood: [256, 0, 64, 256], banner: [320, 0, 96, 256],
  crowOut: [416, 0, 96, 64], crowUp: [416, 64, 96, 64], glow: [416, 128, 64, 64], streak: [416, 192, 96, 64],
  // Plain colour swatches for the eye moon (built from shapes in GenjutsuScene.cs): black, rim, ring.
  swatch: (i) => [480 + (i % 2) * 16, 128 + Math.floor(i / 2) * 16, 16, 16],
};

const gjRgb = (hex) => [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16));
const gjCol = (hex, k = 1, a = 1) => { const [r, g, b] = gjRgb(hex).map((v) => Math.max(0, Math.min(255, Math.round(v * k)))); return `rgba(${r},${g},${b},${Math.max(0, Math.min(1, a))})`; };
function gjRand(seed) { let s = seed >>> 0 || 1; return () => ((s = (s * 1664525 + 1013904223) >>> 0) / 4294967296); }

/** The blood moon: deep red, mottled, cracked, a bright rim and a dark ring. */
function gjMoon(x, [X, Y, W], o) {
  const r = gjRand(41), cx = X + W / 2, cy = Y + W / 2, R = W / 2 - 3;
  x.save();
  x.beginPath(); x.arc(cx, cy, R, 0, Math.PI * 2); x.clip();
  const g = x.createRadialGradient(cx - R * 0.15, cy - R * 0.2, R * 0.05, cx, cy, R);
  g.addColorStop(0, gjCol(o.moon, 1.25)); g.addColorStop(0.55, gjCol(o.moon, 0.85)); g.addColorStop(1, gjCol(o.moon, 0.42));
  x.fillStyle = g; x.fillRect(X, Y, W, W);
  // Dark patches and lighter blotches, like a scarred surface.
  for (let i = 0; i < 70; i++) {
    const px = cx + (r() - 0.5) * 2 * R, py = cy + (r() - 0.5) * 2 * R, pr = 4 + r() * 22, dark = r() < 0.65;
    const bg = x.createRadialGradient(px, py, 0, px, py, pr);
    bg.addColorStop(0, dark ? "rgba(40,0,0,0.32)" : gjCol(o.moon, 1.4, 0.22)); bg.addColorStop(1, "rgba(0,0,0,0)");
    x.fillStyle = bg; x.fillRect(px - pr, py - pr, pr * 2, pr * 2);
  }
  // Cracks: wandering dark lines that branch.
  x.lineCap = "round";
  const crack = (px, py, ang, len, w) => {
    x.strokeStyle = `rgba(25,0,0,${0.55 + w * 0.12})`; x.lineWidth = w;
    x.beginPath(); x.moveTo(px, py);
    for (let s = 0; s < len; s++) {
      ang += (r() - 0.5) * 0.9; px += Math.cos(ang) * 4; py += Math.sin(ang) * 4; x.lineTo(px, py);
      if (w > 0.8 && r() < 0.08) { x.stroke(); crack(px, py, ang + (r() < 0.5 ? 1 : -1) * (0.6 + r()), len * 0.5, w * 0.6); x.beginPath(); x.moveTo(px, py); x.strokeStyle = `rgba(25,0,0,${0.55 + w * 0.12})`; x.lineWidth = w; }
    }
    x.stroke();
  };
  for (let i = 0; i < 7; i++) { const a = r() * Math.PI * 2, d = R * (0.2 + r() * 0.7); crack(cx + Math.cos(a) * d, cy + Math.sin(a) * d, r() * Math.PI * 2, 10 + r() * 18, 1.4 + r() * 1.4); }
  // A dark ring round the middle and a glowing hot core.
  x.strokeStyle = "rgba(30,0,0,0.6)"; x.lineWidth = 4; x.beginPath(); x.arc(cx, cy, R * 0.62, 0, Math.PI * 2); x.stroke();
  const core = x.createRadialGradient(cx, cy, 0, cx, cy, R * 0.35);
  core.addColorStop(0, gjCol(o.moon, 1.6, 0.55)); core.addColorStop(1, "rgba(0,0,0,0)");
  x.fillStyle = core; x.fillRect(X, Y, W, W);
  // Shadowed edge, bright rim.
  const edge = x.createRadialGradient(cx, cy, R * 0.75, cx, cy, R);
  edge.addColorStop(0, "rgba(0,0,0,0)"); edge.addColorStop(1, "rgba(20,0,0,0.45)");
  x.fillStyle = edge; x.fillRect(X, Y, W, W);
  x.restore();
  x.strokeStyle = gjCol(o.moon, 1.7, 0.75); x.lineWidth = 2.5; x.beginPath(); x.arc(cx, cy, R - 1, 0, Math.PI * 2); x.stroke();
}

/** Old dark wood, the grain running down the post. */
function gjWood([X, Y, W, H], x, o) {
  const r = gjRand(7);
  x.fillStyle = gjCol(o.wood); x.fillRect(X, Y, W, H);
  for (let i = 0; i < 26; i++) {
    let px = X + r() * W; const light = r() < 0.4;
    x.strokeStyle = light ? gjCol(o.wood, 1.6, 0.5) : gjCol(o.wood, 0.45, 0.8); x.lineWidth = 1 + r() * 2;
    x.beginPath(); x.moveTo(px, Y);
    for (let yy = 0; yy <= H; yy += 16) { px += (r() - 0.5) * 2.5; x.lineTo(px, Y + yy); }
    x.stroke();
  }
  for (let i = 0; i < 5; i++) { const kx = X + 8 + r() * (W - 16), ky = Y + r() * H; x.fillStyle = gjCol(o.wood, 0.35); x.beginPath(); x.ellipse(kx, ky, 3 + r() * 3, 6 + r() * 6, 0, 0, Math.PI * 2); x.fill(); }
}

/** A torn cloth banner: dark, with folds, a faded band near the top, a ragged bottom and holes. */
function gjBanner([X, Y, W, H], x, o) {
  const r = gjRand(19);
  x.save();
  // The outline: straight top, frayed sides, deep ragged tears at the bottom.
  x.beginPath(); x.moveTo(X + 1, Y);
  x.lineTo(X + W - 1, Y);
  for (let yy = 0; yy < H * 0.7; yy += 10) x.lineTo(X + W - 1 - r() * 5, Y + yy);
  let px = X + W - 2;
  while (px > X + 2) {
    const nx = Math.max(X + 2, px - (6 + r() * 12));
    x.lineTo((px + nx) / 2, Y + H * (0.6 + r() * 0.38)); x.lineTo(nx, Y + H * (0.72 + r() * 0.26)); px = nx;
  }
  for (let yy = H * 0.7; yy > 0; yy -= 10) x.lineTo(X + 1 + r() * 5, Y + yy);
  x.closePath(); x.clip();
  x.fillStyle = gjCol(o.cloth); x.fillRect(X, Y, W, H);
  // Folds.
  for (let i = 0; i < 7; i++) {
    const fx = X + (i + 0.5) * W / 7 + (r() - 0.5) * 6, fw = 4 + r() * 8;
    const g = x.createLinearGradient(fx - fw, 0, fx + fw, 0);
    g.addColorStop(0, "rgba(0,0,0,0)"); g.addColorStop(0.5, r() < 0.5 ? gjCol(o.cloth, 2.2, 0.45) : "rgba(0,0,0,0.55)"); g.addColorStop(1, "rgba(0,0,0,0)");
    x.fillStyle = g; x.fillRect(fx - fw, Y, fw * 2, H);
  }
  // A worn band near the top and a thin one under it.
  x.fillStyle = gjCol(o.band, 1, 0.85); x.fillRect(X, Y + 14, W, 12);
  x.fillStyle = gjCol(o.band, 0.8, 0.7); x.fillRect(X, Y + 32, W, 3);
  // Wear: scuffs and a few holes.
  for (let i = 0; i < 40; i++) { x.fillStyle = `rgba(0,0,0,${0.15 + r() * 0.3})`; x.fillRect(X + r() * W, Y + r() * H, 2 + r() * 6, 1 + r() * 3); }
  x.globalCompositeOperation = "destination-out";
  for (let i = 0; i < 6; i++) { x.beginPath(); x.ellipse(X + 8 + r() * (W - 16), Y + H * (0.25 + r() * 0.45), 2 + r() * 6, 3 + r() * 8, r(), 0, Math.PI * 2); x.fill(); }
  x.restore();
  // The hem along the top.
  x.fillStyle = gjCol(o.cloth, 0.5); x.fillRect(X, Y, W, 4);
}

/** A crow seen from below: body, head and beak, spread or raised wings with ragged feathers. */
function gjCrow([X, Y, W, H], x, up) {
  const cx = X + W / 2, cy = Y + H * (up ? 0.62 : 0.5);
  x.save(); x.fillStyle = "rgba(6,2,3,1)";
  // Body and tail.
  x.beginPath(); x.ellipse(cx, cy, 7, 4.5, 0, 0, Math.PI * 2); x.fill();
  x.beginPath(); x.moveTo(cx - 5, cy); x.lineTo(cx - 17, cy - 5); x.lineTo(cx - 19, cy + 1); x.lineTo(cx - 17, cy + 5); x.closePath(); x.fill();
  // Head and beak.
  x.beginPath(); x.arc(cx + 8, cy - 1, 3.6, 0, Math.PI * 2); x.fill();
  x.beginPath(); x.moveTo(cx + 11, cy - 2.5); x.lineTo(cx + 17, cy - 0.5); x.lineTo(cx + 11, cy + 0.8); x.closePath(); x.fill();
  // Wings: one each side, feather tips jagged.
  for (const side of [-1, 1]) {
    x.beginPath(); x.moveTo(cx - 3, cy + side * 2); x.lineTo(cx + 4, cy + side * 2);
    const tipY = up ? cy + side * 26 : cy + side * 29, tipX = up ? cx - 6 : cx - 2;
    x.quadraticCurveTo(cx + 10, cy + side * (up ? 16 : 12), tipX + 6, tipY);
    for (let f = 0; f < 5; f++) { x.lineTo(tipX - f * 3, tipY - side * (f % 2 ? 1 : 4)); }
    x.quadraticCurveTo(cx - 10, cy + side * (up ? 12 : 10), cx - 3, cy + side * 2);
    x.closePath(); x.fill();
  }
  x.restore();
}

/** The moon's glow: a red ring of light just outside its edge (the moon's edge is at 0.417). */
function gjGlow([X, Y, W], x, o) {
  const c = X + W / 2, cy = Y + W / 2, R = W / 2 - 1;
  const g = x.createRadialGradient(c, cy, 0, c, cy, R);
  g.addColorStop(0, "rgba(0,0,0,0)"); g.addColorStop(0.36, "rgba(0,0,0,0)");
  g.addColorStop(0.42, gjCol(o.moon, 1.1, 0.95)); g.addColorStop(0.5, gjCol(o.moon, 0.9, 0.6)); g.addColorStop(0.65, gjCol(o.moon, 0.7, 0.25));
  g.addColorStop(0.85, gjCol(o.moon, 0.5, 0.07)); g.addColorStop(1, "rgba(0,0,0,0)");
  x.fillStyle = g; x.fillRect(X, Y, W, W);
}

/** Dark red cloud streaks for the vortex: wisps along the swirl, fading at both edges. */
function gjStreak([X, Y, W, H], x, o) {
  const r = gjRand(53);
  for (let i = 0; i < 55; i++) {
    const sy = Y + 4 + r() * (H - 8), sw = 20 + r() * 60, sx = X + r() * W - sw / 2, sh = 2 + r() * 7;
    const fade = Math.sin(((sy - Y) / H) * Math.PI);
    const g = x.createLinearGradient(sx, 0, sx + sw, 0);
    const col = r() < 0.55 ? gjCol(o.vortex, 0.6 + r() * 0.8, 0.5 * fade) : `rgba(8,0,0,${0.55 * fade})`;
    g.addColorStop(0, "rgba(0,0,0,0)"); g.addColorStop(0.5, col); g.addColorStop(1, "rgba(0,0,0,0)");
    x.fillStyle = g; x.fillRect(Math.max(X, sx), sy, Math.min(sw, X + W - sx), sh);
  }
}

/** The eye moon's iris: a smooth red blend, hot in the middle, deeper towards the rim, with fine streaks. */
function gjIris(x, [X, Y, W], o) {
  const cx = X + W / 2, cy = Y + W / 2, R = W / 2;
  const g = x.createRadialGradient(cx, cy, 0, cx, cy, R);
  g.addColorStop(0, gjCol(o.moon, 1.35)); g.addColorStop(0.35, gjCol(o.moon, 1.1)); g.addColorStop(0.7, gjCol(o.moon, 0.85)); g.addColorStop(1, gjCol(o.moon, 0.6));
  x.fillStyle = g; x.fillRect(X, Y, W, W);
  // Faint streaks running out from the middle, like the fibres of an iris.
  const r = gjRand(77);
  x.save(); x.beginPath(); x.rect(X, Y, W, W); x.clip();
  for (let i = 0; i < 160; i++) {
    const a = r() * Math.PI * 2, r0 = R * (0.2 + r() * 0.2), r1 = R * (0.6 + r() * 0.4);
    x.strokeStyle = r() < 0.5 ? gjCol(o.moon, 1.5, 0.12) : "rgba(60,0,0,0.12)"; x.lineWidth = 1 + r() * 1.5;
    x.beginPath(); x.moveTo(cx + Math.cos(a) * r0, cy + Math.sin(a) * r0); x.lineTo(cx + Math.cos(a) * r1, cy + Math.sin(a) * r1); x.stroke();
  }
  x.restore();
}

/** One 512 × 256 picture. */
function gjCell(sc = 1) {
  const cv = document.createElement("canvas");
  cv.width = 512 * sc; cv.height = 256 * sc;
  const x = cv.getContext("2d"), o = gj.o;
  x.scale(sc, sc);
  if (o.eye) gjIris(x, GJ.moon, o); else gjMoon(x, GJ.moon, o);
  const sw = (i, col) => { const [sx, sy, sw2, sh] = GJ.swatch(i); x.fillStyle = col; x.fillRect(sx, sy, sw2, sh); };
  sw(0, "rgba(4,0,0,1)"); sw(1, gjCol(o.moon, 0.45)); sw(2, "rgba(30,0,0,1)");
  gjWood(GJ.wood, x, o);
  gjBanner(GJ.banner, x, o);
  gjCrow(GJ.crowOut, x, false);
  gjCrow(GJ.crowUp, x, true);
  gjGlow(GJ.glow, x, o);
  if (o.vortexOn) gjStreak(GJ.streak, x, o);
  return cv;
}

/** The whole flipbook: the same picture 64 times. */
/** How far picture f is from the commas (0) to the pinwheel (1); GenjutsuScene.Morph has the same numbers. */
function gjMorph(f) {
  const ease = (v) => { v = Math.max(0, Math.min(1, v)); return v * v * (3 - 2 * v); };
  if (f < 24) return 0;
  if (f < 32) return ease((f - 23) / 8);
  if (f < 56) return 1;
  return 1 - ease((f - 55) / 8);
}

/**
 * The moving eye in picture f: the red iris with the rim darkened, and the ring, the pupil, the edge
 * and the three marks cut out (see-through). It shines from the pack's added-light model over a
 * black disc, so what is cut out shows black. The marks turn two thirds of a circle per loop (they
 * repeat every third, so the loop is seamless) and change from commas to a pinwheel and back.
 */
function gjEyeFrame(x, [X, Y, W], f, o) {
  const cx = X + W / 2, cy = Y + W / 2, Rp = W / 2 - 2;
  const P = (r, a) => [cx + Math.cos(a) * r * Rp, cy - Math.sin(a) * r * Rp];
  x.save();
  x.beginPath(); x.rect(X, Y, W, W); x.clip();
  x.clearRect(X, Y, W, W);
  x.save(); x.beginPath(); x.arc(cx, cy, Rp, 0, Math.PI * 2); x.clip();
  gjIris(x, [X, Y, W], o);
  // The rim: darker towards the edge.
  const rim = x.createRadialGradient(cx, cy, Rp * 0.86, cx, cy, Rp);
  rim.addColorStop(0, "rgba(0,0,0,0)"); rim.addColorStop(0.35, "rgba(0,0,0,0.45)"); rim.addColorStop(1, "rgba(0,0,0,0.6)");
  x.fillStyle = rim; x.fillRect(X, Y, W, W);
  x.restore();
  x.globalCompositeOperation = "destination-out";
  x.fillStyle = "#000"; x.strokeStyle = "#000";
  // The edge, the ring and the pupil.
  x.lineWidth = Rp * 0.03; x.beginPath(); x.arc(cx, cy, Rp * 0.99, 0, Math.PI * 2); x.stroke();
  const track = 0.6, head = 0.125;
  const sh = o.change ? gjMorph(f) : 0;
  x.lineWidth = Rp * 0.024 * (1 - sh * 0.5); x.beginPath(); x.arc(cx, cy, Rp * track, 0, Math.PI * 2); x.stroke();
  x.beginPath(); x.arc(cx, cy, Rp * 0.17, 0, Math.PI * 2); x.fill();
  // The marks.
  const turn = o.spin ? -f * (Math.PI * 4 / 3) / 64 : 0;
  for (let k = 0; k < 3; k++) {
    const a = Math.PI / 2 + k * Math.PI * 2 / 3 + turn;
    const hr = head * (1 - sh);
    if (hr > 0.004) { const [hx, hy] = P(track + (0.17 - track) * sh, a); x.beginPath(); x.arc(hx, hy, hr * Rp, 0, Math.PI * 2); x.fill(); }
    const outer = [], inner = [];
    for (let i = 0; i <= 48; i++) {
      const t = i / 48;
      const angT = a + t * 1.1, outT = track + head * (1 - 0.2 * t * t), inT = track - head + head * 1.8 * Math.pow(t, 0.65);
      const mid = 0.17 + 0.72 * t, hw = 0.16 * Math.pow(1 - t, 0.9) + 0.1 * Math.sin(Math.PI * t), angB = a + 1.75 * Math.pow(t, 1.15);
      const ang = angT + (angB - angT) * sh;
      outer.push(P(outT + (mid + hw - outT) * sh, ang));
      inner.push(P(inT + (Math.max(0.1, mid - hw) - inT) * sh, ang));
    }
    x.beginPath(); x.moveTo(...outer[0]);
    for (const p of outer) x.lineTo(...p);
    for (const p of inner.reverse()) x.lineTo(...p);
    x.closePath(); x.fill();
  }
  x.restore();
}

/** True when the eye's marks move: then each picture paints the eye a step further on. */
const gjMoving = () => gj.o.eye && (gj.o.spin || gj.o.change);

/** How much bigger than the pack's own picture the sheet is painted (2: 8192 × 4096, every picture twice as sharp). */
const gjScale = () => (gj.o.big ? 2 : 1);

/** The whole flipbook: the same picture 64 times; when the marks move, picture f paints swatch f only. */
function gjSheet() {
  const sc = gjScale();
  gj.cell = gjCell(sc);
  const cv = document.createElement("canvas");
  cv.width = 4096 * sc; cv.height = 2048 * sc;
  const x = cv.getContext("2d");
  for (let f = 0; f < 64; f++) {
    const ox = (f % 8) * 512 * sc, oy = Math.floor(f / 8) * 256 * sc;
    x.drawImage(gj.cell, ox, oy);
    if (gjMoving()) {
      x.save(); x.translate(ox, oy); x.scale(sc, sc);
      gjEyeFrame(x, GJ.moon, f, gj.o);
      x.restore();
    }
  }
  gj.sheet = cv;
  gj.pixels = null;
  gj.dirty = true;
  return cv;
}

function gjArgs() {
  const o = gj.o;
  return { x: o.x, y: o.y, height: o.height, crosses: o.crosses, tallest: o.tallest, spread: o.spread, moonSize: o.moonSize, moonHeight: o.moonHeight,
    moonDistance: o.moonDistance, moonAngle: o.moonAngle, vortex: o.vortexOn, crows: o.crows, seed: o.seed, allHours: o.allHours, glow: o.nightGlow, eye: o.eye,
    spin: o.spin, change: o.change, loop: o.loop };
}

// ---------------------------------------------------------------- the 3D preview

async function gjLoadMesh() {
  const a = gjArgs();
  const key = JSON.stringify(a);
  if (key === gj.meshKey && gj.mesh) return;
  gj.meshKey = key;
  const m = await request({ op: "genjutsu.preview", ...a });
  if (m && key === gj.meshKey) { gj.mesh = m; gj.dirty = true; }
}

/** Draws the scene from a camera standing in the city, each triangle with its piece of the picture. */
function gjRender3d(cv, cam) {
  const x = cv.getContext("2d"), W = cv.width, H = cv.height;
  const g = x.createLinearGradient(0, 0, 0, H);
  g.addColorStop(0, "#2a0303"); g.addColorStop(0.55, "#7a0b08"); g.addColorStop(0.8, "#c3241a"); g.addColorStop(1, "#3a0505");
  x.fillStyle = g; x.fillRect(0, 0, W, H);
  const m = gj.mesh, sheet = gj.sheet, sc = gjScale(), f = cam.frame || 0;
  const fx0 = (f % 8) * 512 * sc, fy0 = Math.floor(f / 8) * 256 * sc;
  if (!gj.pixels && gj.cell) gj.pixels = { d: gj.cell.getContext("2d").getImageData(0, 0, gj.cell.width, gj.cell.height).data, w: gj.cell.width };
  // Whether a point of the picture is painted in this picture of the flipbook: in the block of the
  // marks' copies only copy f's swatch is; elsewhere, wherever the picture isn't see-through.
  const seen = (u, vv) => {
    const P = gj.pixels; if (!P) return true;
    return P.d[(Math.floor(vv * sc) * P.w + Math.floor(u * sc)) * 4 + 3] > 8;
  };
  const cell = sheet;
  if (!m || !cell) return;
  // The eye: in the city, a little above the roofs, looking out round it.
  const ex = -Math.cos(cam.spin) * 600, ey = -Math.sin(cam.spin) * 600, ez = 180;
  let fx = Math.cos(cam.spin), fy = Math.sin(cam.spin), fz = Math.sin(cam.tilt);
  const fl = Math.hypot(fx, fy, fz); fx /= fl; fy /= fl; fz /= fl;
  let rx = fy, ry = -fx; const rl = Math.hypot(rx, ry); rx /= rl; ry /= rl;
  const ux = ry * fz, uy = -rx * fz, uz = rx * fy - ry * fx;
  const focal = (W / 2 / Math.tan(0.5 * 70 * Math.PI / 180)) * cam.zoom;
  const hx0 = Math.cos(cam.spin), hy0 = Math.sin(cam.spin);
  const horizon = H / 2 - (hx0 * ux + hy0 * uy) / (hx0 * fx + hy0 * fy) * focal;
  x.fillStyle = "#140202"; x.fillRect(0, Math.max(0, horizon + 4), W, H);
  const tris = [];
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
      if (cross >= 0) continue;
      const tu = (i) => (v[i * 6 + 3] / 0.125) * 512, tv = (i) => ((v[i * 6 + 4] + 1) / 0.125) * 256;
      if (!seen((tu(a) + tu(b) + tu(c)) / 3, (tv(a) + tv(b) + tv(c)) / 3)) continue;
      tris.push([sz[a] + sz[b] + sz[c], add, sx[a], sy[a], sx[b], sy[b], sx[c], sy[c], tu(a), tv(a), tu(b), tv(b), tu(c), tv(c)]);
    }
  }
  tris.sort((p, q) => q[0] - p[0]);
  for (const [, add, x0, y0, x1, y1, x2, y2, u0, v0, u1, v1, u2, v2] of tris) {
    // The affine map from the picture to the screen for this triangle.
    const d = (u1 - u0) * (v2 - v0) - (u2 - u0) * (v1 - v0);
    if (Math.abs(d) < 1e-6) continue;
    const a = ((x1 - x0) * (v2 - v0) - (x2 - x0) * (v1 - v0)) / d, b = ((y1 - y0) * (v2 - v0) - (y2 - y0) * (v1 - v0)) / d;
    const c = ((x2 - x0) * (u1 - u0) - (x1 - x0) * (u2 - u0)) / d, e = ((y2 - y0) * (u1 - u0) - (y1 - y0) * (u2 - u0)) / d;
    x.save();
    x.globalCompositeOperation = add ? "lighter" : "source-over";
    x.beginPath(); x.moveTo(x0, y0); x.lineTo(x1, y1); x.lineTo(x2, y2); x.closePath();
    // Grow the clip a hair so neighbouring triangles meet.
    x.lineWidth = 1; x.clip();
    x.setTransform(a, b, c, e, x0 - a * u0 - c * v0, y0 - b * u0 - e * v0);
    x.drawImage(cell, fx0, fy0, 512 * sc, 256 * sc, 0, 0, 512, 256);
    x.restore();
  }
  x.setTransform(1, 0, 0, 1, 0, 0);
  x.globalCompositeOperation = "source-over";
}

function gjDraw(now) {
  const cv = $("gjPlay");
  if (!cv || !cv.isConnected || current !== "genjutsu") { gj.raf = 0; return; }
  if (gjMoving() && now - gj.last > 1000 * gj.o.loop / 64) { gj.frame = (gj.frame + 1) % 64; gj.last = now; gj.dirty = true; }
  if (gj.dirty) { gj.dirty = false; gjRender3d(cv, { spin: gj.spin, tilt: gj.tilt, zoom: gj.zoom, frame: gjMoving() ? gj.frame : 0 }); }
  gj.raf = requestAnimationFrame(gjDraw);
}

// ---------------------------------------------------------------- the page

async function gjUse(path) {
  gj.src = path; store.set("genjutsu.src", path);
  gj.check = await request({ op: "meteors.check", path });
  if (gj.check && !gj.check.fits) toast("That RPF has no aurora.ytd, so it isn't a Northern Lights sky pack.", true);
  gjRender();
}

function gjImage() { return (gj.sheet || gjSheet()).toDataURL("image/png"); }

/** The curtain ends show nothing: a small empty picture keeps the pack light. */
function gjBlank() { const cv = document.createElement("canvas"); cv.width = 64; cv.height = 32; return cv.toDataURL("image/png"); }

function gjDone(res, verb) {
  toast(`${verb} ${fileName(res.rpf)}: the red moon, ${res.crosses} crosses and ${res.crows} crows over Los Santos${res.allHours ? ", day and night" : ""}.`);
}

async function gjInstall() {
  if (!gj.src || !gj.check || !gj.check.fits) { toast("Pick your Northern Lights RPF first.", true); return; }
  if (!(await confirmHost(`Close FiveM first.\n\nThis puts ${gj.name}.rpf in FiveM's mods folder. It uses the same two sky models as the dragon / towers scene and the UFOs, ` +
    `so take those RPFs (and the original Northern Lights one) out of mods so they don't sit on top of each other.`))) return;
  gj.busy = "Building…"; gjRender();
  const res = await request({ op: "genjutsu.install", src: gj.src, name: gj.name, image: gjImage(), blank: gjBlank(), ...gjArgs() });
  gj.busy = ""; gjRender();
  if (res) gjDone(res, "Installed");
}

async function gjSave() {
  if (!gj.src || !gj.check || !gj.check.fits) { toast("Pick your Northern Lights RPF first.", true); return; }
  const pick = await request({ op: "host.saveDialog", filter: "rpf", path: gj.name + ".rpf" });
  if (!pick || pick.cancelled) return;
  gj.busy = "Building…"; gjRender();
  const res = await request({ op: "genjutsu.make", src: gj.src, dest: pick.path, image: gjImage(), blank: gjBlank(), ...gjArgs() });
  gj.busy = ""; gjRender();
  if (res) { gjDone(res, "Saved"); Host.raw({ op: "host.showFile", path: res.rpf }); }
}

async function gjRedSky() {
  if (!(await confirmHost("Close FiveM first.\n\nThis turns every timecycle in FiveM (its citizen folder and inside your mods) blood red: red sky day and night, red fog and red light over everything. Each file is backed up first."))) return;
  const res = await request({ op: "tc.paletteFiveM", palette: "red", gta: store.get("newpack.gta", "") || undefined });
  if (!res) return;
  const r = res.result, n = r.Files.length + r.InMods.length;
  toast(r.Note ? r.Note : `Red sky on ${n} place${n === 1 ? "" : "s"}${r.CopiedGame ? " (the game's timecycle was added to FiveM for it)" : ""}. Start FiveM to see it.`, !!r.Note);
}

function gjRender() {
  const root = gj.root;
  if (!root) return;
  let timer = 0;
  const changed = (shape) => {
    store.set("genjutsu.o3", gj.o);
    gjSheet();
    if (shape) { clearTimeout(timer); timer = setTimeout(gjLoadMesh, 250); }
  };
  const slider = (label, key, min, max, step, show, hint, shape = true) => {
    const out = h("b", { text: show(gj.o[key]) });
    return h("label.cxq", { title: hint || "" }, h("span", {}, label, out),
      h("input", { type: "range", min: String(min), max: String(max), step: String(step), value: gj.o[key],
        oninput: (ev) => { gj.o[key] = +ev.target.value; out.textContent = show(gj.o[key]); changed(shape); } }));
  };
  const colour = (label, key) => h("label.cxq", {}, h("span", {}, label),
    h("input", { type: "color", value: gj.o[key], oninput: (ev) => { gj.o[key] = ev.target.value; changed(false); } }));
  const tick = (label, key, shape) => h("label.check", {},
    h("input", { type: "checkbox", checked: gj.o[key], onchange: (ev) => { gj.o[key] = ev.target.checked; changed(shape); } }), label);
  const m = (v) => v + " m", km = (v) => (v / 1000).toFixed(1) + " km";
  const c = gj.check;
  const play = h("canvas#gjPlay", { width: 1280, height: 640, style: { width: "100%", borderRadius: "8px", display: "block", cursor: "grab", touchAction: "none" },
    onpointerdown: (ev) => { gj.drag = { x: ev.clientX, y: ev.clientY, spin: gj.spin, tilt: gj.tilt }; ev.target.setPointerCapture(ev.pointerId); },
    onpointermove: (ev) => { if (!gj.drag) return; gj.spin = gj.drag.spin - (ev.clientX - gj.drag.x) * 0.006; gj.tilt = Math.max(-0.3, Math.min(1.0, gj.drag.tilt + (ev.clientY - gj.drag.y) * 0.004)); gj.dirty = true; },
    onpointerup: () => { gj.drag = null; },
    onwheel: (ev) => { ev.preventDefault(); gj.zoom = Math.max(0.5, Math.min(3, gj.zoom * (ev.deltaY < 0 ? 1.1 : 0.9))); gj.dirty = true; } });
  root.replaceChildren(h("div.pk", {},
    h("div.pkhead", {},
      h("h2", { text: "Red moon genjutsu" }),
      h("p", { text: "A giant glowing red eye moon over Los Santos — a red iris, a black ring with three marks and a pupil, built from clean shapes so it stays sharp however close it looks. Crows, crosses with banners and a cloud swirl are there if you want them. Like the towers, it rides on a Northern Lights sky pack you have. Pair it with the red sky below." })),
    h("div.pkcard", {},
      h("div.pkrow", {},
        h("div.pklabel", {}, h("b", { text: "1. Your Northern Lights RPF" }),
          h("small.wrap", { text: gj.src ? gj.src + (c ? (c.fits ? "" : " — no aurora.ytd: not a Northern Lights pack") : "")
            : "The tool doesn't come with one — pick the Northern Lights RPF you have (or one made from it)." })),
        h("div.pkbtns", {},
          h("button.btn", { text: "Use the one in FiveM", onclick: async () => {
            const r = await request({ op: "meteors.installed" });
            if (r && r.path) await gjUse(r.path); else toast("There's no Northern Lights RPF (or one made from it) in FiveM's mods folder.", true);
          } }),
          h("button.btn", { text: "Pick an RPF…", onclick: async () => {
            const pick = await request({ op: "host.openDialog", filter: "rpf", title: "Pick your Northern Lights RPF (or one made from it)" });
            if (pick && !pick.cancelled) await gjUse(pick.path);
          } })))),
    h("div.pkcard", {},
      h("small.optnote", { text: "Preview from the middle of the city — drag to look round, scroll to zoom." }),
      play,
      h("div.cbctl", { style: { marginTop: "10px" } },
        colour("Moon", "moon"), colour("Banners", "cloth"), colour("Banner band", "band"), colour("Wood", "wood"), colour("Cloud swirl", "vortex"),
        slider("Moon size", "moonSize", 300, 4000, 50, m, "Radius of the moon"),
        slider("Moon height", "moonHeight", 500, 7000, 50, m, "How high the moon hangs"),
        slider("Moon distance", "moonDistance", 3000, 15000, 250, km, "How far from the city the moon is"),
        slider("Moon direction", "moonAngle", 0, 359, 1, (v) => v + "°", "0° east, 90° north (towards Vinewood), 180° west, 270° south (towards the sea)"),
        tick("Eye moon: a black ring with three marks and a pupil (off: a cracked blood moon)", "eye", true),
        tick("The marks spin", "spin", true),
        tick("The marks change into a three-bladed pinwheel and back", "change", true),
        slider("One cycle takes", "loop", 3, 30, 1, (v) => v + " s", "How long one full spin-and-change takes (the pack plays its flipbook at this speed)", false),
        tick("Big sharp picture (8192 × 4096, twice the pack's size)", "big", false),
        tick("Dark cloud swirling round the moon", "vortexOn", true),
        slider("Crosses", "crosses", 0, 30, 1, String, "How many crosses with banners stand round the city (0: none)"),
        slider("Tallest cross", "tallest", 100, 1200, 10, m),
        slider("Cross distance", "spread", 500, 3800, 50, km, "How far out from the middle they stand"),
        slider("Crows", "crows", 0, 80, 1, String),
        slider("Layout", "seed", 1, 50, 1, (v) => "#" + v, "A different set of crosses and crows"),
        slider("Ground level", "height", -100, 300, 10, m, "Raise this if the crosses' feet show above the ground"),
        slider("Moon brightness", "nightGlow", 0.5, 5, 0.1, (v) => Math.round(v * 100) + "%", "How brightly the moon shines", false),
        tick("Show all day and night", "allHours", false))),
    h("div.pkcard", {},
      h("div.pkrow", {},
        h("div.pklabel", {}, h("b", { text: "Blood-red sky" }),
          h("small.wrap", { text: "Turns FiveM's timecycle red: red sky day and night, red fog, red light over everything. Works on what's in FiveM now; every file is backed up first." })),
        h("div.pkbtns", {}, h("button.btn", { text: "Make FiveM's sky red", onclick: gjRedSky })))),
    h("div.pkcard", {},
      h("label.npfield", {}, h("span", { text: "Name of the RPF" }),
        h("input.field", { value: gj.name, maxlength: "40", spellcheck: "false", oninput: (ev) => { gj.name = ev.target.value.replace(/[^A-Za-z0-9_-]+/g, "_"); store.set("genjutsu.name", gj.name); } })),
      h("small.optnote", { text: "It uses the same sky models as the towers and the UFOs: only have one of them in FiveM's mods folder at a time." })),
    h("div.pkfoot", {},
      h("small", { text: gj.busy || "One RPF. No script needed." }),
      h("div.pkbtns", {},
        h("button.btn", { text: "Save as…", disabled: !!gj.busy || !c || !c.fits, onclick: gjSave }),
        h("button.btn.pink.big", { text: gj.busy ? "Working…" : "Install into FiveM", disabled: !!gj.busy || !c || !c.fits, onclick: gjInstall })))));
  gjSheet();
  gjLoadMesh();
  cancelAnimationFrame(gj.raf);
  gj.raf = requestAnimationFrame(gjDraw);
}

defineView("genjutsu", {
  enter(root) { gj.root = root; gjRender(); if (gj.src && !gj.check) gjUse(gj.src); },
  leave() { cancelAnimationFrame(gj.raf); gj.raf = 0; },
  toolbar() { return []; },
});
