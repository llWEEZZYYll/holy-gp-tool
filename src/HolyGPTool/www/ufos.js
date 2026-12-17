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

/** The whole flipbook, at the pack's size: 64 pictures, left to right, row by row. Each is drawn
 *  `stretch` times taller than it will be stored, then squashed into its place, so the game's
 *  stretch puts it back the right shape. */
function ufoSheet() {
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
    x.drawImage(ufo.sheet, (f % UFO_GRID) * cw, Math.floor(f / UFO_GRID) * ch, cw, ch, 0, 0, w, hgt);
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

function ufoDone(res, verb) {
  const parts = [`${res.ufoSheets} UFO sheet${res.ufoSheets === 1 ? "" : "s"}`];
  if (res.cleared) parts.push(`${res.cleared} long-curtain sheet${res.cleared === 1 ? "" : "s"} emptied`);
  toast(`${verb} ${fileName(res.rpf)} (${parts.join(", ")}).` + (res.endsOnly ? "" : " This pack has no curtain-end pictures, so the UFOs are on every sheet."));
}

async function ufoInstall() {
  if (!ufo.src || !ufo.check || !ufo.check.fits) { toast("Pick your Northern Lights RPF first.", true); return; }
  if (!(await confirmHost(`Close FiveM first.\n\nThis puts ${ufo.name}.rpf in FiveM's mods folder: your Northern Lights pack with its pictures swapped for UFOs. ` +
    `If the original Northern Lights RPF (or a shooting-star, fireworks or other one made from it) is in mods too, take it out so they don't sit on top of each other.`))) return;
  ufo.busy = "Building…"; ufoRender();
  const res = await request({ op: "ufos.install", src: ufo.src, name: ufo.name, image: ufoImage(), main: ufoMainImage() });
  ufo.busy = ""; ufoRender();
  if (res) ufoDone(res, "Installed");
}

async function ufoSave() {
  if (!ufo.src || !ufo.check || !ufo.check.fits) { toast("Pick your Northern Lights RPF first.", true); return; }
  const pick = await request({ op: "host.saveDialog", filter: "rpf", path: ufo.name + ".rpf" });
  if (!pick || pick.cancelled) return;
  ufo.busy = "Building…"; ufoRender();
  const res = await request({ op: "ufos.make", src: ufo.src, dest: pick.path, image: ufoImage(), main: ufoMainImage() });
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
  const c = ufo.check;
  root.replaceChildren(h("div.pk", {},
    h("div.pkhead", {},
      h("h2", { text: "UFOs" }),
      h("p", { text: "A saucer hovering in the night sky with chasing lights and a tractor beam, and a smaller one flying past firing lasers. Like the shooting stars, they ride on a Northern Lights sky pack: the UFOs go on its few curtain-end sheets round the edge of the map, so there are a handful in the sky rather than a wall of them. Its models and the way it sits in the sky stay exactly as they are." })),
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
        h("div", {}, h("small.optnote", { text: "Playing, the shape one sheet shows it in the game" }), h("canvas#ufoPlay", { width: 1024, height: 716, style: { width: "100%", borderRadius: "8px", display: "block" } })),
        h("div", {}, h("small.optnote", { text: "The whole flipbook: 64 pictures" }), h("canvas#ufoSheetView", { width: 1024, height: 512, style: { width: "100%", borderRadius: "8px", display: "block", background: "#05070f" } }))),
      h("div.cbctl", { style: { marginTop: "10px" } },
        colour("Hull", "hull"), colour("Rim lights", "lights"), colour("Dome & core", "core"), colour("Beam", "beamColour"),
        colour("Laser 1", "laserA"), colour("Laser 2", "laserB"),
        slider("Size", "size", 0.6, 1.4, 0.05, (v) => Math.round(v * 100) + "%", "How big the saucers are"),
        slider("Beam strength", "beamPower", 0.2, 1, 0.05, (v) => Math.round(v * 100) + "%"),
        slider("Brightness", "bright", 0.4, 1, 0.05, (v) => Math.round(v * 100) + "%"),
        slider("Star amount", "stars", 0.3, 3, 0.1, (v) => Math.round(v * 100) + "%", "How many twinkling stars"),
        slider("Star layout", "seed", 1, 50, 1, (v) => "#" + v, "A different spread of stars and beam specks"),
        tick("Hide the pack's long curtains (recommended: they'd make a wall of stretched UFOs)", "clearMain"),
        tick("Hovering saucer", "saucer"), tick("Tractor beam", "beam"), tick("A second saucer flying past with lasers", "flyby"), tick("Twinkling stars", "sparkles")),
      h("small.optnote", { text: "The UFOs go on the few sheets at the ends of the pack's curtains, round the edge of the map, low over the horizon. Look out towards the sea or past the hills at night." })),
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
