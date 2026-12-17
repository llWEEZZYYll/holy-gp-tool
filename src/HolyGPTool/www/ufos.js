"use strict";
/* UFOs. Like the shooting stars, they ride on a Northern Lights sky pack: that kind of pack plays a
 * 64-picture flipbook (8 × 8 pictures on a 4096 × 2048 sheet, about 13 pictures a second, row by
 * row) on big sheets high in the sky. Clouds\Ufos.cs puts this flipbook only on the pack's
 * curtain-end pictures (aurora_l_end / aurora_r_end): a handful of sheets round the edge of the map
 * that each show one picture the right way up. The pack's main "aurora" picture is used by dozens of
 * long curtains that show it on its side, four pictures long - UFOs there make a wall of stretched
 * saucers - so it is sent empty (or left as the pack's own lights). The end sheets show a picture
 * about 1993 m wide and 1391 m tall, so a picture (2:1) comes out 1.4 times taller in the game than
 * it is drawn: each picture is drawn squashed by that much, and faded off at its edges so the
 * neighbouring pictures don't bleed in. Each picture holds:
 *  - a big saucer hovering and drifting in a small loop, its rim lights chasing round, a glowing
 *    core underneath and a pulsing tractor beam with specks rising up it;
 *  - optionally a smaller saucer flying past and firing laser bolts ahead of it;
 *  - optionally twinkling four-point sparkles around them.
 * Everything moves as a whole number of cycles over the 64 pictures, so the loop has no jump.
 * The pack adds the sheet's light on top of the sky, so a darker colour comes out see-through and
 * a bright one solid: the hull is kept bright silver for that reason. Nothing here is taken from
 * any other pack or tool; it is all drawn below. */

const ufo = {
  src: store.get("ufos.src", "") || store.get("meteors.src", ""),
  check: null,
  name: store.get("ufos.name", "holy_ufos"),
  o: Object.assign({
    hull: "#dfe6ee", lights: "#ffcf7a", core: "#7fe3ff", beamColour: "#a9dcff",
    laserA: "#3dff74", laserB: "#ff3b3b",
    size: 1, saucer: true, stars: 1, beam: true, beamPower: 0.7, flyby: true, sparkles: false, bright: 1, seed: 7,
    stretch: 1.4, clearMain: true,
    style: "3d", count: 6, size3d: 160, low: 450, high: 800, layout: 5, spread: 3200,
  }, store.get("ufos.o", {})),
  busy: "",
  root: null,
  raf: 0, frame: 0, last: 0,
  sheet: null,
};

const UFO_W = 4096, UFO_H = 2048, UFO_GRID = 8, UFO_FRAMES = 64;
const UFO_FPS = 64 / 4.9667;     // the pack steps one picture every 20 of its 1280 animation frames
const TAU = Math.PI * 2;

const ufoRgb = (hex) => [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16));
const ufoRgba = (hex, a) => { const [r, g, b] = ufoRgb(hex); return `rgba(${r},${g},${b},${Math.max(0, Math.min(1, a))})`; };
/** hex mixed toward white (k > 0) or black (k < 0). */
const ufoShade = (hex, k) => {
  const c = ufoRgb(hex).map((v) => Math.round(k >= 0 ? v + (255 - v) * k : v * (1 + k)));
  return "#" + c.map((v) => v.toString(16).padStart(2, "0")).join("");
};
/** A small seeded random, so the sparkles and specks stay put between redraws. */
function ufoRand(seed) { let s = seed >>> 0 || 1; return () => ((s = (s * 1664525 + 1013904223) >>> 0) / 4294967296); }
const frac = (v) => v - Math.floor(v);

/** A soft round glow. */
function ufoGlow(x, cx, cy, r, colour, a) {
  if (a <= 0 || r <= 0) return;
  const g = x.createRadialGradient(cx, cy, 0, cx, cy, r);
  g.addColorStop(0, `rgba(255,255,255,${Math.min(1, a)})`);
  g.addColorStop(0.25, ufoRgba(colour, a * 0.9));
  g.addColorStop(1, ufoRgba(colour, 0));
  x.fillStyle = g; x.beginPath(); x.arc(cx, cy, r, 0, TAU); x.fill();
}

/** The tractor beam: wide at the bottom, a few brighter shafts in it, specks rising. */
function ufoBeam(x, cx, top, bottom, R, t, o, s) {
  const pulse = 0.75 + 0.25 * Math.sin(t * TAU * 4);
  const a = o.beamPower * pulse * o.bright;
  const wTop = R * 0.32, wBot = R * 1.25;
  const g = x.createLinearGradient(0, top, 0, bottom);
  g.addColorStop(0, ufoRgba(o.beamColour, 0.55 * a));
  g.addColorStop(0.5, ufoRgba(o.beamColour, 0.25 * a));
  g.addColorStop(1, ufoRgba(o.beamColour, 0));
  x.fillStyle = g;
  x.beginPath(); x.moveTo(cx - wTop, top); x.lineTo(cx + wTop, top); x.lineTo(cx + wBot, bottom); x.lineTo(cx - wBot, bottom); x.closePath(); x.fill();
  // Brighter shafts, swaying a little.
  for (let k = 0; k < 3; k++) {
    const off = (k - 1) * 0.45 + 0.08 * Math.sin(t * TAU * 2 + k * 2.1);
    const sa = a * (0.55 + 0.45 * Math.sin(t * TAU * 3 + k * 1.7));
    const sg = x.createLinearGradient(0, top, 0, bottom);
    sg.addColorStop(0, `rgba(255,255,255,${0.5 * sa})`);
    sg.addColorStop(0.6, ufoRgba(o.beamColour, 0.18 * sa));
    sg.addColorStop(1, ufoRgba(o.beamColour, 0));
    x.fillStyle = sg;
    const tw = wTop * 0.22, bw = wBot * 0.16, bx = cx + off * wBot * 0.75, tx = cx + off * wTop * 0.6;
    x.beginPath(); x.moveTo(tx - tw, top); x.lineTo(tx + tw, top); x.lineTo(bx + bw, bottom); x.lineTo(bx - bw, bottom); x.closePath(); x.fill();
  }
  // Specks drifting up the beam: each goes round a whole number of times per loop.
  const rnd = ufoRand(o.seed * 31 + 5);
  for (let i = 0; i < 26; i++) {
    const lane = rnd() * 2 - 1, speed = 1 + Math.floor(rnd() * 3), start = rnd();
    const v = 1 - frac(start + t * speed);                     // 1 at the bottom → 0 at the top
    const y = top + (bottom - top) * v;
    const half = wTop + (wBot - wTop) * v;
    const fade = Math.sin(Math.PI * v) * a;
    ufoGlow(x, cx + lane * half * 0.8, y, (1.2 + rnd() * 1.8) * s, o.beamColour, fade);
  }
}

/** A saucer centred at (cx, cy), R = half its width, tilted by `tilt`. */
function ufoSaucer(x, cx, cy, R, tilt, t, o, s, lightCount) {
  const hull = o.hull, b = o.bright;
  x.save();
  x.translate(cx, cy); x.rotate(tilt);
  // Glow under the hull.
  const under = x.createRadialGradient(0, R * 0.2, 0, 0, R * 0.2, R * 0.45);
  under.addColorStop(0, ufoRgba(o.core, 0.4 * b)); under.addColorStop(1, ufoRgba(o.core, 0));
  x.fillStyle = under; x.beginPath(); x.ellipse(0, R * 0.2, R * 0.45, R * 0.16, 0, 0, TAU); x.fill();

  // Lower hull: the wide disc, lit from above.
  const lg = x.createLinearGradient(0, -R * 0.2, 0, R * 0.24);
  lg.addColorStop(0, ufoShade(hull, 0.55)); lg.addColorStop(0.45, hull); lg.addColorStop(1, ufoShade(hull, -0.45));
  x.fillStyle = lg; x.beginPath(); x.ellipse(0, 0, R, R * 0.22, 0, 0, TAU); x.fill();
  // Panel lines across the underside.
  x.save();
  x.beginPath(); x.ellipse(0, 0, R, R * 0.22, 0, 0, TAU); x.clip();
  x.strokeStyle = ufoRgba("#1a222c", 0.35); x.lineWidth = Math.max(0.6, 0.9 * s);
  for (let k = 0; k < 18; k++) {
    const a = (k / 18) * Math.PI;
    x.beginPath(); x.moveTo(Math.cos(a) * R * 0.3, R * 0.07 + Math.sin(a) * R * 0.05); x.lineTo(Math.cos(a) * R * 1.02, Math.sin(a) * R * 0.23); x.stroke();
  }
  x.beginPath(); x.ellipse(0, R * 0.05, R * 0.62, R * 0.13, 0, 0, Math.PI); x.stroke();
  x.restore();
  // Rim band and its highlight.
  x.strokeStyle = ufoRgba("#ffffff", 0.55 * b); x.lineWidth = Math.max(0.8, 1.4 * s);
  x.beginPath(); x.ellipse(0, -R * 0.01, R * 0.985, R * 0.2, 0, Math.PI * 1.05, Math.PI * 1.95); x.stroke();

  // Upper hull: a shallower disc.
  const ug = x.createLinearGradient(0, -R * 0.24, 0, 0);
  ug.addColorStop(0, ufoShade(hull, 0.7)); ug.addColorStop(1, ufoShade(hull, -0.15));
  x.fillStyle = ug; x.beginPath(); x.ellipse(0, -R * 0.06, R * 0.64, R * 0.15, 0, Math.PI, TAU); x.fill();

  // Glass dome with a soft inner light and a shine.
  const dg = x.createLinearGradient(-R * 0.3, -R * 0.42, R * 0.3, -R * 0.08);
  dg.addColorStop(0, ufoRgba(ufoShade(o.core, 0.6), 0.95)); dg.addColorStop(0.6, ufoRgba(o.core, 0.75)); dg.addColorStop(1, ufoRgba(ufoShade(o.core, -0.5), 0.85));
  x.fillStyle = dg; x.beginPath(); x.ellipse(0, -R * 0.12, R * 0.3, R * 0.27, 0, Math.PI, TAU); x.closePath(); x.fill();
  x.fillStyle = `rgba(255,255,255,${0.7 * b})`;
  x.beginPath(); x.ellipse(-R * 0.1, -R * 0.29, R * 0.08, R * 0.035, -0.4, 0, TAU); x.fill();

  // Rim lights, chasing round the front of the rim.
  for (let i = 0; i < lightCount; i++) {
    const a = ((i + 0.5) / lightCount) * Math.PI;              // the front (lower) half of the rim
    const lx = -Math.cos(a) * R * 0.9, ly = Math.sin(a) * R * 0.17;
    const phase = frac(i / lightCount - t * 4);
    const on = 0.55 + 0.45 * Math.pow(Math.max(0, Math.cos(phase * TAU)), 6);
    const colour = i % 2 ? o.lights : ufoShade(o.lights, 0.7);
    ufoGlow(x, lx, ly, R * 0.13 * (0.7 + on * 0.6), colour, on * b);
    x.fillStyle = `rgba(255,255,255,${on * b})`;
    x.beginPath(); x.arc(lx, ly, Math.max(0.8, R * 0.022), 0, TAU); x.fill();
  }
  // A ring of small lights round the underside, blinking in turn.
  const ring = 12;
  for (let i = 0; i < ring; i++) {
    const a = (i / ring) * TAU;
    const lx = Math.cos(a) * R * 0.5, ly = R * 0.11 + Math.sin(a) * R * 0.075;
    const on = 0.45 + 0.55 * Math.pow(Math.max(0, Math.cos((frac(i / ring + t * 2)) * TAU)), 4);
    ufoGlow(x, lx, ly, R * 0.07, i % 3 ? o.lights : o.core, on * b * 0.9);
  }
  // Glowing ring in the middle of the underside.
  const corePulse = 0.7 + 0.3 * Math.sin(t * TAU * 8);
  x.strokeStyle = ufoRgba(ufoShade(o.core, 0.5), corePulse * b); x.lineWidth = Math.max(1, 2.2 * s);
  x.beginPath(); x.ellipse(0, R * 0.17, R * 0.2, R * 0.05, 0, 0, TAU); x.stroke();
  ufoGlow(x, 0, R * 0.17, R * 0.24, o.core, 0.8 * corePulse * b);
  x.restore();
}

/** A laser bolt from (x0, y0) along (dx, dy), `len` long. */
function ufoBolt(x, x0, y0, dx, dy, len, colour, s, a) {
  if (a <= 0) return;
  const x1 = x0 + dx * len, y1 = y0 + dy * len;
  x.lineCap = "round";
  x.strokeStyle = ufoRgba(colour, 0.35 * a); x.lineWidth = 7 * s;
  x.beginPath(); x.moveTo(x0, y0); x.lineTo(x1, y1); x.stroke();
  x.strokeStyle = ufoRgba(colour, 0.9 * a); x.lineWidth = 3 * s;
  x.beginPath(); x.moveTo(x0, y0); x.lineTo(x1, y1); x.stroke();
  x.strokeStyle = `rgba(255,255,255,${a})`; x.lineWidth = 1.2 * s;
  x.beginPath(); x.moveTo(x0, y0); x.lineTo(x1, y1); x.stroke();
}

/** A twinkling star: a thin, sharp cross with a bright centre (the vertical arm a little longer). */
function ufoSparkle(x, cx, cy, r, a) {
  if (a <= 0.02) return;
  ufoGlow(x, cx, cy, r * 0.28, "#dbe8ff", a * 0.9);
  x.lineCap = "round";
  for (const [ax, ay, len] of [[1, 0, 1], [0, 1, 1.25]]) {
    const x0 = cx - ax * r * len, y0 = cy - ay * r * len, x1 = cx + ax * r * len, y1 = cy + ay * r * len;
    const g = x.createLinearGradient(x0, y0, x1, y1);
    g.addColorStop(0, "rgba(255,255,255,0)");
    g.addColorStop(0.5, `rgba(255,255,255,${a})`);
    g.addColorStop(1, "rgba(255,255,255,0)");
    x.strokeStyle = g; x.lineWidth = Math.max(0.8, r * 0.09);
    x.beginPath(); x.moveTo(x0, y0); x.lineTo(x1, y1); x.stroke();
  }
  x.fillStyle = `rgba(255,255,255,${a})`;
  x.beginPath(); x.arc(cx, cy, Math.max(0.7, r * 0.1), 0, TAU); x.fill();
}

/** One picture of the flipbook, drawn into a cell (cw × ch) at (ox, oy). f: 0-63. */
function ufoFrame(x, ox, oy, cw, ch, f, o) {
  const t = f / UFO_FRAMES, s = cw / 512;
  x.save();
  x.beginPath(); x.rect(ox, oy, cw, ch); x.clip();

  if (o.sparkles) {
    const rnd = ufoRand(o.seed * 97 + 3);
    // Tiny dots that flicker quickly, under the crosses.
    for (let i = 0; i < Math.round(90 * o.stars); i++) {
      const px = ox + rnd() * cw, py = oy + rnd() * ch, speed = 2 + Math.floor(rnd() * 6), ph = rnd();
      const tw = 0.35 + 0.65 * Math.pow(Math.max(0, Math.sin((t * speed + ph) * TAU)), 2);
      x.fillStyle = `rgba(235,242,255,${tw * o.bright * 0.9})`;
      x.beginPath(); x.arc(px, py, (0.6 + rnd() * 1.1) * s, 0, TAU); x.fill();
    }
    // Sharp crosses that blink on and off, a few large, most small.
    for (let i = 0; i < Math.round(55 * o.stars); i++) {
      const px = ox + rnd() * cw, py = oy + rnd() * ch, big = rnd();
      const sz = (big > 0.85 ? 9 + rnd() * 7 : 3 + rnd() * 5) * s;
      const speed = 2 + Math.floor(rnd() * 5), ph = rnd();
      const tw = Math.pow(Math.max(0, Math.sin((t * speed + ph) * TAU)), 4);
      ufoSparkle(x, px, py, sz * (0.5 + 0.5 * tw), tw * o.bright);
    }
  }

  // The big saucer: a slow figure-of-eight, leaning into the way it drifts.
  const R = cw * 0.2 * o.size;
  const cx = ox + cw * (0.5 + 0.07 * Math.sin(t * TAU));
  const cy = oy + ch * (0.36 + 0.035 * Math.sin(t * TAU * 2));
  const tilt = 0.1 * Math.cos(t * TAU) + 0.03 * Math.sin(t * TAU * 3);
  if (o.saucer) {
    if (o.beam) ufoBeam(x, cx, cy + R * 0.18, oy + ch, R, t, o, s);
    ufoSaucer(x, cx, cy, R, tilt, t, o, s, 9);
  }

  if (o.flyby) {
    // A smaller saucer crossing once per loop, firing ahead of it.
    const r2 = R * 0.42;
    const path = (u) => [ox + cw * (-0.15 + 1.3 * u), oy + ch * (0.16 + 0.05 * Math.sin(u * TAU)), -0.12 + 0.05 * Math.cos(u * TAU)];
    const SHOTS = 6, life = 0.14;
    for (let k = 0; k < SHOTS; k++) {
      const tk = k / SHOTS, age = frac(t - tk);
      if (age > life) continue;
      const [fx, fy, ft] = path(tk);
      const dx = Math.cos(ft), dy = Math.sin(ft);
      const dist = cw * 3.2 * age + r2;
      const a = (1 - age / life) * o.bright;
      ufoBolt(x, fx + dx * dist, fy + dy * dist, dx, dy, cw * 0.07, k % 2 ? o.laserB : o.laserA, s, a);
    }
    const [fx, fy, ft] = path(t);
    ufoSaucer(x, fx, fy, r2, ft, t, o, s * 0.6, 7);
  }
  x.restore();
}

/** A picture-sized mask: solid in the middle, fading to nothing at the edges. */
function ufoEdgeMask(cw, ch) {
  const m = document.createElement("canvas");
  m.width = cw; m.height = ch;
  const x = m.getContext("2d"), ex = cw * 0.06, ey = ch * 0.06;
  const gx = x.createLinearGradient(0, 0, cw, 0);
  gx.addColorStop(0, "rgba(0,0,0,0)"); gx.addColorStop(ex / cw, "#000"); gx.addColorStop(1 - ex / cw, "#000"); gx.addColorStop(1, "rgba(0,0,0,0)");
  x.fillStyle = gx; x.fillRect(0, 0, cw, ch);
  const gy = x.createLinearGradient(0, 0, 0, ch);
  gy.addColorStop(0, "rgba(0,0,0,0)"); gy.addColorStop(ey / ch, "#000"); gy.addColorStop(1 - ey / ch, "#000"); gy.addColorStop(1, "rgba(0,0,0,0)");
  x.globalCompositeOperation = "destination-in"; x.fillStyle = gy; x.fillRect(0, 0, cw, ch);
  return m;
}

/* ---- 3D saucers ------------------------------------------------------------------------------
 * Clouds\Ufo3D.cs swaps one of the pack's sky models for a real saucer and skins it from the
 * pack's main picture. Each of the 64 pictures holds the same atlas, a step further on: the top
 * view (upper hull, dome and the rim, where the rim lights are) centred at (124, 128), the
 * underside centred at (372, 128), both 116 px in radius, and the beam as a strip at x = 496 from
 * y = 14 (where it leaves the saucer) to y = 242 (its end). Keep these in step with Ufo3D.cs. The
 * sheet shader isn't lit, so the light and shade are painted in. */
const U3 = { topX: 124, topY: 128, botX: 372, botY: 128, R: 116, beamX: 496, beamTop: 14, beamBottom: 242 };

function u3Disc(x, cx, cy, r, stops) {
  const g = x.createRadialGradient(cx, cy, 0, cx, cy, r);
  for (const [k, c] of stops) g.addColorStop(k, c);
  x.fillStyle = g; x.beginPath(); x.arc(cx, cy, r, 0, TAU); x.fill();
}

function u3Spokes(x, cx, cy, r0, r1, n, colour, width) {
  x.strokeStyle = colour; x.lineWidth = width;
  for (let k = 0; k < n; k++) {
    const a = (k / n) * TAU;
    x.beginPath(); x.moveTo(cx + Math.cos(a) * r0, cy + Math.sin(a) * r0); x.lineTo(cx + Math.cos(a) * r1, cy + Math.sin(a) * r1); x.stroke();
  }
}

function u3Ring(x, cx, cy, r, colour, width) {
  x.strokeStyle = colour; x.lineWidth = width; x.beginPath(); x.arc(cx, cy, r, 0, TAU); x.stroke();
}

/** Lights round a circle, chasing: `speed` times round per loop. */
function u3Lights(x, cx, cy, r, n, size, t, speed, colourA, colourB, bright) {
  for (let i = 0; i < n; i++) {
    const a = (i / n) * TAU, lx = cx + Math.cos(a) * r, ly = cy + Math.sin(a) * r;
    const on = 0.45 + 0.55 * Math.pow(Math.max(0, Math.cos(frac(i / n - t * speed) * TAU)), 6);
    const col = i % 2 ? colourA : colourB;
    ufoGlow(x, lx, ly, size * (0.8 + 0.6 * on), col, on * bright);
    x.fillStyle = `rgba(255,255,255,${0.35 + 0.65 * on})`;
    x.beginPath(); x.arc(lx, ly, size * 0.32, 0, TAU); x.fill();
  }
}

/** One picture of the saucer's atlas at (ox, oy). */
function u3Frame(x, ox, oy, f, o) {
  const t = f / UFO_FRAMES, R = U3.R, b = o.bright;
  x.save(); x.translate(ox, oy);
  x.beginPath(); x.rect(0, 0, 512, 256); x.clip();

  // Top view: upper hull, lit from above, then the dome, then the rim with its lights.
  const tx = U3.topX, ty = U3.topY;
  u3Disc(x, tx, ty, R + 4, [[0, ufoShade(o.hull, 0.65)], [0.32, ufoShade(o.hull, 0.45)], [0.7, o.hull], [0.93, ufoShade(o.hull, -0.25)], [1, ufoShade(o.hull, -0.45)]]);
  u3Ring(x, tx, ty, R * 0.55, ufoRgba("#1d2630", 0.28), 1.4);
  u3Ring(x, tx, ty, R * 0.8, ufoRgba("#1d2630", 0.28), 1.4);
  u3Ring(x, tx, ty, R * 0.56, ufoRgba("#ffffff", 0.35), 0.8);
  u3Spokes(x, tx, ty, R * 0.32, R * 0.93, 24, ufoRgba("#1d2630", 0.22), 1);
  // Dome glass, lit from one side, glowing from inside.
  u3Disc(x, tx, ty, R * 0.31, [[0, ufoShade(o.core, 0.75)], [0.55, o.core], [0.85, ufoShade(o.core, -0.35)], [1, ufoShade(o.core, -0.6)]]);
  const inner = 0.55 + 0.25 * Math.sin(t * TAU * 4);
  ufoGlow(x, tx, ty, R * 0.2, ufoShade(o.core, 0.4), inner * 0.5 * b);
  x.fillStyle = "rgba(255,255,255,0.75)";
  x.beginPath(); x.ellipse(tx - R * 0.1, ty - R * 0.1, R * 0.08, R * 0.04, -0.7, 0, TAU); x.fill();
  // Rim: a dark band with the chasing lights on it.
  u3Ring(x, tx, ty, R * 0.985, ufoShade(o.hull, -0.55), R * 0.06);
  u3Lights(x, tx, ty, R * 0.985, 18, R * 0.1, t, 4, o.lights, ufoShade(o.lights, 0.7), b);

  // Underside: darker, panels, a ring of blinking lights and the glowing core.
  const bx = U3.botX, by = U3.botY;
  u3Disc(x, bx, by, R + 4, [[0, ufoShade(o.hull, -0.8)], [0.38, ufoShade(o.hull, -0.72)], [0.75, ufoShade(o.hull, -0.55)], [1, ufoShade(o.hull, -0.35)]]);
  u3Ring(x, bx, by, R * 0.8, ufoRgba("#ffffff", 0.22), 1.2);
  u3Ring(x, bx, by, R * 0.5, ufoRgba("#ffffff", 0.22), 1.2);
  u3Spokes(x, bx, by, R * 0.37, R * 0.96, 24, ufoRgba("#0c1118", 0.35), 1.2);
  u3Lights(x, bx, by, R * 0.95, 18, R * 0.09, t, 4, o.lights, ufoShade(o.lights, 0.7), b);
  u3Lights(x, bx, by, R * 0.65, 12, R * 0.08, t, -2, o.core, o.lights, b);
  const pulse = 0.7 + 0.3 * Math.sin(t * TAU * 8);
  u3Disc(x, bx, by, R * 0.36, [[0, "#ffffff"], [0.3, ufoShade(o.core, 0.5)], [0.75, o.core], [1, ufoShade(o.core, -0.55)]]);
  ufoGlow(x, bx, by, R * 0.34, o.core, pulse * b);
  u3Ring(x, bx, by, R * 0.27, ufoRgba(ufoShade(o.core, 0.7), pulse), 2.5);

  // Beam strip: bright where it leaves the saucer, fading to nothing, with rings running down it.
  if (o.beam) {
    const top = U3.beamTop, bot = U3.beamBottom, len = bot - top;
    for (let y = top - 4; y <= bot + 4; y++) {
      const v = Math.min(1, Math.max(0, (y - top) / len));
      let a = (1 - v) * (1 - v) * 0.6 + 0.04 * (1 - v);
      for (let k = 0; k < 3; k++) {
        const c = frac(k / 3 + t * 2);                 // each ring goes down the beam twice a loop
        a += 0.35 * (1 - v) * Math.exp(-Math.pow((v - c) / 0.035, 2));
      }
      a *= o.beamPower * (0.85 + 0.15 * Math.sin(t * TAU * 4)) * b;
      x.fillStyle = ufoRgba(o.beamColour, a);
      x.fillRect(U3.beamX - 10, y, 20, 1);
    }
  }
  x.restore();
}

/** The saucer's atlas as the pack's 64-picture sheet. */
function u3Sheet() {
  const cv = document.createElement("canvas");
  cv.width = UFO_W; cv.height = UFO_H;
  const x = cv.getContext("2d");
  for (let f = 0; f < UFO_FRAMES; f++) u3Frame(x, (f % UFO_GRID) * 512, Math.floor(f / UFO_GRID) * 256, f, ufo.o);
  return cv;
}

/** The whole flipbook, at the pack's size: 64 pictures, left to right, row by row. Each is drawn
 *  `stretch` times taller than it will be stored, then squashed into its place, so the game's
 *  stretch puts it back the right shape. */
function ufoSheet() {
  if (ufo.o.style === "3d") return (ufo.sheet = u3Sheet());
  const cv = document.createElement("canvas");
  cv.width = UFO_W; cv.height = UFO_H;
  const x = cv.getContext("2d");
  const cw = UFO_W / UFO_GRID, ch = UFO_H / UFO_GRID, st = ufo.o.stretch || 1;
  const pic = document.createElement("canvas"); pic.width = cw; pic.height = ch;
  const px = pic.getContext("2d"), mask = ufoEdgeMask(cw, ch);
  for (let f = 0; f < UFO_FRAMES; f++) {
    px.setTransform(1, 0, 0, 1, 0, 0); px.globalCompositeOperation = "source-over"; px.clearRect(0, 0, cw, ch);
    px.setTransform(1, 0, 0, 1 / st, 0, 0);
    ufoFrame(px, 0, 0, cw, ch * st, f, ufo.o);
    px.setTransform(1, 0, 0, 1, 0, 0);
    px.globalCompositeOperation = "destination-in"; px.drawImage(mask, 0, 0);
    x.drawImage(pic, (f % UFO_GRID) * cw, Math.floor(f / UFO_GRID) * ch);
  }
  ufo.sheet = cv;
  return cv;
}

/** The preview: the flipbook playing on a night sky, stretched back to the shape it has in the game. */
function ufoDraw(now) {
  const cv = $("ufoPlay");
  if (!cv || !cv.isConnected || current !== "ufos") { ufo.raf = 0; return; }
  const x = cv.getContext("2d"), w = cv.width, hgt = cv.height;
  const g = x.createLinearGradient(0, 0, 0, hgt);
  g.addColorStop(0, "#02030a"); g.addColorStop(0.75, "#0a1030"); g.addColorStop(1, "#18204a");
  x.fillStyle = g; x.fillRect(0, 0, w, hgt);
  for (let i = 0; i < 140; i++) {
    x.globalAlpha = 0.25 + 0.5 * (Math.sin(i * 12.9 + now / 700) * 0.5 + 0.5);
    x.fillStyle = "#cfe0ff";
    x.fillRect((Math.sin(i * 91.7) * 0.5 + 0.5) * w, (Math.sin(i * 47.3 + 2) * 0.5 + 0.5) * hgt * 0.9, i % 9 ? 1 : 2, i % 9 ? 1 : 2);
  }
  x.globalAlpha = 1;
  if (now - ufo.last > 1000 / UFO_FPS) { ufo.frame = (ufo.frame + 1) % UFO_FRAMES; ufo.last = now; }
  if (ufo.sheet) {
    const cw = UFO_W / UFO_GRID, ch = UFO_H / UFO_GRID, f = ufo.frame;
    if (ufo.o.style === "3d") {
      const sw = w, sh = w / 2;                       // the skin as it is: top, underside, beam
      x.drawImage(ufo.sheet, (f % UFO_GRID) * cw, Math.floor(f / UFO_GRID) * ch, cw, ch, 0, (hgt - sh) / 2, sw, sh);
    } else {
      x.drawImage(ufo.sheet, (f % UFO_GRID) * cw, Math.floor(f / UFO_GRID) * ch, cw, ch, 0, 0, w, hgt);
    }
  }
  ufo.raf = requestAnimationFrame(ufoDraw);
}

async function ufoUse(path) {
  ufo.src = path; store.set("ufos.src", path);
  ufo.check = await request({ op: "meteors.check", path });
  if (ufo.check && !ufo.check.fits) toast("That RPF has no aurora.ytd, so it isn't a Northern Lights sky pack.", true);
  ufoRender();
}

async function ufoPick() {
  const pick = await request({ op: "host.openDialog", filter: "rpf", title: "Pick your Northern Lights RPF (or one made from it)" });
  if (pick && !pick.cancelled) await ufoUse(pick.path);
}

function ufoImage() { return (ufo.sheet || ufoSheet()).toDataURL("image/png"); }

/** What the pack's main "aurora" picture becomes: empty, or (null) left as the pack's own. */
function ufoMainImage() {
  if (!ufo.o.clearMain) return null;
  const cv = document.createElement("canvas");
  cv.width = UFO_W; cv.height = UFO_H;
  return cv.toDataURL("image/png");
}

function ufoBlank() {
  const cv = document.createElement("canvas");
  cv.width = UFO_W; cv.height = UFO_H;
  return cv.toDataURL("image/png");
}

/** What Ufo3D.cs needs besides the pictures. */
function u3Args() {
  const o = ufo.o;
  return { count: o.count, size: o.size3d, low: o.low, high: o.high, seed: o.layout, spread: o.spread, beam: o.beam };
}

function ufoDone(res, verb) {
  if (res.ufos != null) { toast(`${verb} ${fileName(res.rpf)}: ${res.ufos} 3D UFO${res.ufos === 1 ? "" : "s"} over Los Santos.`); return; }
  const parts = [`${res.ufoSheets} UFO sheet${res.ufoSheets === 1 ? "" : "s"}`];
  if (res.cleared) parts.push(`${res.cleared} long-curtain sheet${res.cleared === 1 ? "" : "s"} emptied`);
  toast(`${verb} ${fileName(res.rpf)} (${parts.join(", ")}).` + (res.endsOnly ? "" : " This pack has no curtain-end pictures, so the UFOs are on every sheet."));
}

async function ufoInstall() {
  if (!ufo.src || !ufo.check || !ufo.check.fits) { toast("Pick your Northern Lights RPF first.", true); return; }
  if (!(await confirmHost(`Close FiveM first.\n\nThis puts ${ufo.name}.rpf in FiveM's mods folder: your Northern Lights pack with its pictures swapped for UFOs. ` +
    `If the original Northern Lights RPF (or a shooting-star, fireworks or other one made from it) is in mods too, take it out so they don't sit on top of each other.`))) return;
  ufo.busy = "Building…"; ufoRender();
  const res = ufo.o.style === "3d"
    ? await request({ op: "ufo3d.install", src: ufo.src, name: ufo.name, image: ufoImage(), blank: ufoBlank(), ...u3Args() })
    : await request({ op: "ufos.install", src: ufo.src, name: ufo.name, image: ufoImage(), main: ufoMainImage() });
  ufo.busy = ""; ufoRender();
  if (res) ufoDone(res, "Installed");
}

async function ufoSave() {
  if (!ufo.src || !ufo.check || !ufo.check.fits) { toast("Pick your Northern Lights RPF first.", true); return; }
  const pick = await request({ op: "host.saveDialog", filter: "rpf", path: ufo.name + ".rpf" });
  if (!pick || pick.cancelled) return;
  ufo.busy = "Building…"; ufoRender();
  const res = ufo.o.style === "3d"
    ? await request({ op: "ufo3d.make", src: ufo.src, dest: pick.path, image: ufoImage(), blank: ufoBlank(), ...u3Args() })
    : await request({ op: "ufos.make", src: ufo.src, dest: pick.path, image: ufoImage(), main: ufoMainImage() });
  ufo.busy = ""; ufoRender();
  if (res) { ufoDone(res, "Saved"); Host.raw({ op: "host.showFile", path: res.rpf }); }
}

function ufoRender() {
  const root = ufo.root;
  if (!root) return;
  const redraw = () => { store.set("ufos.o", ufo.o); ufoSheet(); ufoSheetView(); };
  const slider = (label, key, min, max, step, show, hint) => {
    const out = h("b", { text: show(ufo.o[key]) });
    return h("label.cxq", { title: hint || "" }, h("span", {}, label, out),
      h("input", { type: "range", min: String(min), max: String(max), step: String(step), value: ufo.o[key],
        oninput: (ev) => { ufo.o[key] = +ev.target.value; out.textContent = show(ufo.o[key]); redraw(); } }));
  };
  const colour = (label, key) => h("label.cxq", {}, h("span", {}, label),
    h("input", { type: "color", value: ufo.o[key], oninput: (ev) => { ufo.o[key] = ev.target.value; redraw(); } }));
  const tick = (label, key) => h("label.check", {},
    h("input", { type: "checkbox", checked: ufo.o[key], onchange: (ev) => { ufo.o[key] = ev.target.checked; redraw(); } }), label);
  const c = ufo.check, is3d = ufo.o.style === "3d";
  const style = h("div.pkrow", {}, h("div.pklabel", {}, h("b", { text: "Style" }),
      h("small.wrap", { text: is3d ? "Real 3D saucers hovering over Los Santos, solid and sharp from any angle." : "Pictures painted on the pack's sky sheets, far off at the edge of the map." })),
    h("div.pkbtns", {},
      h(is3d ? "button.btn.pink" : "button.btn", { text: "3D models", onclick: () => { ufo.o.style = "3d"; store.set("ufos.o", ufo.o); ufoRender(); } }),
      h(is3d ? "button.btn" : "button.btn.pink", { text: "Flat sky sheets", onclick: () => { ufo.o.style = "flat"; store.set("ufos.o", ufo.o); ufoRender(); } })));
  const controls3d = () => h("div.cbctl", { style: { marginTop: "10px" } },
    colour("Hull", "hull"), colour("Lights", "lights"), colour("Dome & core", "core"), colour("Beam", "beamColour"),
    slider("How many", "count", 1, 12, 1, (v) => String(v), "How many saucers hover over the map"),
    slider("Size", "size3d", 80, 300, 10, (v) => v + " m", "How wide each saucer is"),
    slider("Lowest", "low", 250, 1200, 25, (v) => v + " m", "The lowest a saucer hovers"),
    slider("Highest", "high", 300, 1500, 25, (v) => v + " m", "The highest a saucer hovers"),
    slider("Spread", "spread", 1500, 6000, 100, (v) => (v / 1000).toFixed(1) + " km", "How far from the city centre they can be"),
    slider("Layout", "layout", 1, 50, 1, (v) => "#" + v, "A different set of spots"),
    slider("Beam strength", "beamPower", 0.2, 1, 0.05, (v) => Math.round(v * 100) + "%"),
    slider("Brightness", "bright", 0.4, 1, 0.05, (v) => Math.round(v * 100) + "%"),
    tick("Tractor beam", "beam"));
  root.replaceChildren(h("div.pk", {},
    h("div.pkhead", {},
      h("h2", { text: "UFOs" }),
      h("p", { text: "Saucers in the night sky with chasing lights, a glowing core and a tractor beam. Like the shooting stars, they ride on a Northern Lights sky pack you have. 3D models swaps one of its sky models for a real saucer and hovers a few over Los Santos; flat sky sheets paints them on the pack's far-off curtain ends instead." }),
      style),
    h("div.pkcard", {},
      h("div.pkrow", {},
        h("div.pklabel", {}, h("b", { text: "1. Your Northern Lights RPF" }),
          h("small.wrap", { text: ufo.src ? ufo.src + (c ? (c.fits ? ` — ${c.textures.length} sheet picture${c.textures.length === 1 ? "" : "s"} (${c.textures[0].width} × ${c.textures[0].height})` : " — no aurora.ytd: not a Northern Lights pack") : "")
            : "The tool doesn't come with one — pick the Northern Lights RPF you have (or one made from it)." })),
        h("div.pkbtns", {},
          h("button.btn", { text: "Use the one in FiveM", title: "Looks in FiveM's mods folder for a Northern Lights RPF or one made from it", onclick: async () => {
            const r = await request({ op: "meteors.installed" });
            if (r && r.path) await ufoUse(r.path); else toast("There's no Northern Lights RPF (or one made from it) in FiveM's mods folder.", true);
          } }),
          h("button.btn", { text: "Pick an RPF…", onclick: ufoPick })))),
    h("div.pkcard", {},
      h("div", { style: { display: "grid", gridTemplateColumns: "minmax(0,1fr) minmax(0,1fr)", gap: "14px" } },
        h("div", {}, h("small.optnote", { text: is3d ? "The saucer's skin, playing: top, underside and beam" : "Playing, the shape one sheet shows it in the game" }), h("canvas#ufoPlay", { width: 1024, height: is3d ? 512 : 716, style: { width: "100%", borderRadius: "8px", display: "block" } })),
        h("div", {}, h("small.optnote", { text: "The whole flipbook: 64 pictures" }), h("canvas#ufoSheetView", { width: 1024, height: 512, style: { width: "100%", borderRadius: "8px", display: "block", background: "#05070f" } }))),
      is3d ? controls3d() : h("div.cbctl", { style: { marginTop: "10px" } },
        colour("Hull", "hull"), colour("Rim lights", "lights"), colour("Dome & core", "core"), colour("Beam", "beamColour"),
        colour("Laser 1", "laserA"), colour("Laser 2", "laserB"),
        slider("Size", "size", 0.6, 1.4, 0.05, (v) => Math.round(v * 100) + "%", "How big the saucers are"),
        slider("Beam strength", "beamPower", 0.2, 1, 0.05, (v) => Math.round(v * 100) + "%"),
        slider("Brightness", "bright", 0.4, 1, 0.05, (v) => Math.round(v * 100) + "%"),
        slider("Star amount", "stars", 0.3, 3, 0.1, (v) => Math.round(v * 100) + "%", "How many twinkling stars"),
        slider("Star layout", "seed", 1, 50, 1, (v) => "#" + v, "A different spread of stars and beam specks"),
        tick("Hide the pack's long curtains (recommended: they'd make a wall of stretched UFOs)", "clearMain"),
        tick("Hovering saucer", "saucer"), tick("Tractor beam", "beam"), tick("A second saucer flying past with lasers", "flyby"), tick("Twinkling stars", "sparkles")),
      h("small.optnote", { text: is3d ? "Everything else from the Northern Lights pack is hidden. The saucers show at night: look up over the city, the port or Vinewood Hills." : "The UFOs go on the few sheets at the ends of the pack's curtains, round the edge of the map, low over the horizon. Look out towards the sea or past the hills at night." })),
    h("div.pkcard", {},
      h("label.npfield", {}, h("span", { text: "Name of the RPF" }),
        h("input.field", { value: ufo.name, maxlength: "40", spellcheck: "false", oninput: (ev) => { ufo.name = ev.target.value.replace(/[^A-Za-z0-9_-]+/g, "_"); store.set("ufos.name", ufo.name); } })),
      h("small.optnote", { text: "Install puts it in FiveM's mods folder; if the original Northern Lights RPF is in there too, take that one out so the two don't overlap. The UFOs show at night, wherever the Northern Lights would." })),
    h("div.pkfoot", {},
      h("small", { text: ufo.busy || "One RPF. No script, no weather files, and your other packs stay as they are." }),
      h("div.pkbtns", {},
        h("button.btn", { text: "Save as…", disabled: !!ufo.busy || !c || !c.fits, onclick: ufoSave }),
        h("button.btn.pink.big", { text: ufo.busy ? "Working…" : "Install into FiveM", disabled: !!ufo.busy || !c || !c.fits, onclick: ufoInstall })))));
  ufoSheet();
  ufoSheetView();
  cancelAnimationFrame(ufo.raf);
  ufo.raf = requestAnimationFrame(ufoDraw);
}

function ufoSheetView() {
  const cv = $("ufoSheetView");
  if (!cv || !ufo.sheet) return;
  const x = cv.getContext("2d");
  x.fillStyle = "#05070f"; x.fillRect(0, 0, cv.width, cv.height);
  x.drawImage(ufo.sheet, 0, 0, cv.width, cv.height);
}

defineView("ufos", {
  enter(root) { ufo.root = root; ufoRender(); if (ufo.src && !ufo.check) ufoUse(ufo.src); },
  leave() { cancelAnimationFrame(ufo.raf); ufo.raf = 0; },
  toolbar() { return []; },
});
