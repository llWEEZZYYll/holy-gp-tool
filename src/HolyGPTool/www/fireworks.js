"use strict";
/* Fireworks. Like the shooting stars, they ride on a Northern Lights sky pack: that kind of pack
 * plays a 64-picture flipbook (8 × 8) on big sheets high in the sky. This draws a flipbook of one
 * firework - the rocket climbs with a spark trail, bursts with a flash, its stars fly out as a ball,
 * slow down, droop and fade with a crackle, then the sky is quiet - and the app swaps it in for the
 * pack's pictures and cuts the pack's sheets down to the places picked (Clouds\Fireworks.cs).
 * The sheets show a picture several times taller than it's drawn, so each picture is drawn round on
 * a tall canvas and squeezed down: in game it comes out round again. The Northern Lights pack is
 * the person's own copy; nothing of it comes with the tool. */

const fw = {
  src: store.get("fireworks.src", "") || store.get("meteors.src", ""),
  check: null,
  name: store.get("fireworks.name", "holy_fireworks"),
  o: Object.assign({ colour: "#ff4659", crackle: "#ffcd82", size: 1, stars: 170, bright: 1, spots: "two", stretch: 5, rocket: true }, store.get("fireworks.o", {})),
  busy: "",
  root: null,
  raf: 0, frame: 0, last: 0,
  sheet: null,
};

const FW_W = 4096, FW_H = 2048, FW_GRID = 8, FW_CW = FW_W / FW_GRID, FW_CH = FW_H / FW_GRID;
const FW_RISE = 11, FW_LIFE = 28;

/** A small seeded random, so the same settings always draw the same firework. */
function fwRand(seed) {
  let a = seed >>> 0;
  return () => { a = (a + 0x6d2b79f5) >>> 0; let t = a; t = Math.imul(t ^ (t >>> 15), t | 1); t ^= t + Math.imul(t ^ (t >>> 7), t | 61); return ((t ^ (t >>> 14)) >>> 0) / 4294967296; };
}

const fwRgb = (hex) => [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16));
const fwCss = (rgb, k) => `rgba(${rgb.map((v) => Math.round(Math.min(255, v))).join(",")},${Math.max(0, Math.min(1, k))})`;
const fwMix = (a, b, t) => a.map((v, i) => v + (b[i] - v) * t);

/** The stars of the burst: a ball of them, seen from the ground (a disc, thickest at the rim). */
function fwSparks(o) {
  const r = fwRand(7), out = [];
  for (let i = 0; i < o.stars; i++) {
    const a = r() * Math.PI * 2, cosphi = r() * 2 - 1;
    out.push({ a, sp: Math.sqrt(1 - cosphi * cosphi) * (0.93 + r() * 0.07), ph: r(), lf: 0.8 + r() * 0.4 });
  }
  return out;
}

/** One picture, drawn round on a tall canvas (512 × 256·stretch). */
function fwTall(x, f, o, sparks) {
  const W = FW_CW, H = FW_CH * o.stretch;
  const X0 = W / 2, START = H - 30, BURST = H * 0.42, RADIUS = 175 * o.size;
  const col = fwRgb(o.colour), crk = fwRgb(o.crackle), white = [255, 255, 255];
  x.globalCompositeOperation = "lighter";
  if (f < FW_RISE) {
    if (!o.rocket) return;
    const u = (f + 1) / FW_RISE;
    const hy = START + (BURST - START) * (1 - (1 - u) ** 2), hx = X0 + Math.sin(u * 4) * 3;
    const r = fwRand(100 + f);
    for (let j = 0; j < 18; j++) {
      const t = j / 18;
      x.fillStyle = fwCss([255, 190, 110], (1 - t) * 0.95 * o.bright);
      x.beginPath(); x.arc(hx + (r() * 6 - 3) * (0.4 + t), hy + t * 120 + (r() * 8 - 4), 2, 0, Math.PI * 2); x.fill();
    }
    x.fillStyle = fwCss([255, 245, 220], o.bright);
    x.beginPath(); x.arc(hx, hy, 4, 0, Math.PI * 2); x.fill();
    return;
  }
  const t = f - FW_RISE;
  if (t > FW_LIFE + 6) return;
  if (t <= 1) {
    x.fillStyle = fwCss([255, 250, 235], (1 - t * 0.45) * o.bright);
    x.beginPath(); x.arc(X0, BURST, (46 - t * 16) * o.size, 0, Math.PI * 2); x.fill();
  }
  const pos = (sp, a, tt) => {
    const d = RADIUS * sp * (1 - Math.exp(-0.22 * tt)) / (1 - Math.exp(-0.22 * FW_LIFE));
    return [X0 + Math.cos(a) * d, BURST + Math.sin(a) * d + 0.5 * 0.55 * o.size * tt * tt];
  };
  x.lineCap = "round";
  for (const s of sparks) {
    const L = FW_LIFE * s.lf;
    if (t > L + 6) continue;
    const fade = Math.max(0, 1 - t / L) ** 1.3;
    const p1 = pos(s.sp, s.a, t);
    if (t <= L) {
      const c = fwMix(col, white, Math.max(0, 1 - t / 5) * 0.8), k = (0.25 + 0.95 * fade) * o.bright;
      let prev = p1;
      x.lineWidth = 2;
      for (let q = 1; q <= 6; q++) {                   // the trail: where the star was, dimmer further back
        const tt = Math.max(0, t - q * 0.9), pq = pos(s.sp, s.a, tt);
        x.strokeStyle = fwCss(c, k * (1 - q / 7) * 0.75);
        x.beginPath(); x.moveTo(prev[0], prev[1]); x.lineTo(pq[0], pq[1]); x.stroke();
        prev = pq;
        if (tt === 0) break;
      }
      x.fillStyle = fwCss(c, Math.min(1, k * 1.15));
      x.beginPath(); x.arc(p1[0], p1[1], 2.5, 0, Math.PI * 2); x.fill();
    }
    if (t > L * 0.6) {                                  // the crackle
      const rr = fwRand(Math.floor(s.ph * 1e6) + Math.floor(t) * 31);
      if (rr() < 0.45) {
        x.fillStyle = fwCss(crk, 0.9 * Math.max(0.2, 1 - (t - L * 0.6) / (L * 0.4 + 6)) * o.bright);
        x.beginPath(); x.arc(p1[0] + rr() * 12 - 6, p1[1] + rr() * 12 - 6, 2, 0, Math.PI * 2); x.fill();
      }
    }
  }
}

/** The whole flipbook at the pack's size: each tall picture with its glow, squeezed into its cell. */
function fwSheet() {
  const o = fw.o, sparks = fwSparks(o);
  const cv = document.createElement("canvas"); cv.width = FW_W; cv.height = FW_H;
  const x = cv.getContext("2d");
  const tall = document.createElement("canvas"); tall.width = FW_CW; tall.height = FW_CH * o.stretch;
  const tx = tall.getContext("2d");
  x.globalCompositeOperation = "lighter";
  for (let f = 0; f < 64; f++) {
    tx.globalCompositeOperation = "source-over";
    tx.clearRect(0, 0, tall.width, tall.height);
    fwTall(tx, f, o, sparks);
    const cx = (f % FW_GRID) * FW_CW, cy = Math.floor(f / FW_GRID) * FW_CH;
    x.save();
    x.beginPath(); x.rect(cx, cy, FW_CW, FW_CH); x.clip();
    // halo, glow, then the sharp picture - blurred on the tall canvas, so the glow is round in game too
    x.filter = `blur(${26 / o.stretch}px)`; x.drawImage(tall, cx, cy, FW_CW, FW_CH);
    x.filter = `blur(${9 / o.stretch}px)`; x.drawImage(tall, cx, cy, FW_CW, FW_CH); x.drawImage(tall, cx, cy, FW_CW, FW_CH);
    x.filter = "none"; x.drawImage(tall, cx, cy, FW_CW, FW_CH);
    x.restore();
  }
  fw.sheet = cv;
  return cv;
}

/** The preview: the flipbook playing on a night sky, stretched back up the way the sky sheets show it. */
function fwDraw(now) {
  const cv = $("fwPlay");
  if (!cv || !cv.isConnected || current !== "fireworks") { fw.raf = 0; return; }
  const x = cv.getContext("2d"), w = cv.width, h = cv.height;
  const g = x.createLinearGradient(0, 0, 0, h);
  g.addColorStop(0, "#02030a"); g.addColorStop(0.8, "#0a1030"); g.addColorStop(1, "#18204a");
  x.fillStyle = g; x.fillRect(0, 0, w, h);
  for (let i = 0; i < 90; i++) {
    x.globalAlpha = 0.25 + 0.5 * (Math.sin(i * 12.9 + now / 700) * 0.5 + 0.5);
    x.fillStyle = "#cfe0ff";
    x.fillRect((Math.sin(i * 91.7) * 0.5 + 0.5) * w, (Math.sin(i * 47.3 + 2) * 0.5 + 0.5) * h * 0.9, i % 9 ? 1 : 2, i % 9 ? 1 : 2);
  }
  x.globalAlpha = 1;
  if (now - fw.last > 1000 / 16) { fw.frame = (fw.frame + 1) % 64; fw.last = now; }
  if (fw.sheet) {
    const f = fw.frame, sw = FW_CW, sh = FW_CH;
    // the cell is shown stretched back to how it looks in the sky (round), centred
    const dh = h, dw = dh * sw / (sh * fw.o.stretch);
    x.globalCompositeOperation = "lighter";
    x.drawImage(fw.sheet, (f % FW_GRID) * sw, Math.floor(f / FW_GRID) * sh, sw, sh, (w - dw) / 2, 0, dw, dh);
    x.globalCompositeOperation = "source-over";
  }
  fw.raf = requestAnimationFrame(fwDraw);
}

async function fwUse(path) {
  fw.src = path; store.set("fireworks.src", path);
  fw.check = await request({ op: "meteors.check", path });
  if (fw.check && !fw.check.fits) toast("That RPF has no aurora.ytd, so it isn't a Northern Lights sky pack.", true);
  fwRender();
}

async function fwPick() {
  const pick = await request({ op: "host.openDialog", filter: "rpf", title: "Pick your Northern Lights RPF" });
  if (pick && !pick.cancelled) await fwUse(pick.path);
}

const fwImage = () => (fw.sheet || fwSheet()).toDataURL("image/png");
const FW_SPOTS = { two: "Two, far off (south and north)", south: "One, far off south of the city", all: "Every sheet (lots, all around)" };

function fwDone(res) {
  const where = res.spots === "all" ? "on every sky sheet" : `in ${res.sheets} place${res.sheets === 1 ? "" : "s"} far off`;
  toast(`Saved ${fileName(res.rpf)} — fireworks ${where}. Start FiveM and look up at night.`);
}

async function fwInstall() {
  if (!fw.src || !fw.check || !fw.check.fits) { toast("Pick your Northern Lights RPF first.", true); return; }
  if (!(await confirmHost(`Close FiveM first.\n\nThis puts ${fw.name}.rpf in FiveM's mods folder: your Northern Lights pack with its pictures swapped for fireworks. ` +
    `Take the Northern Lights RPF (and any shooting-star one) out of mods - they use the same sky sheets, so only one of them can show.`))) return;
  fw.busy = "Building…"; fwRender();
  const res = await request({ op: "fireworks.install", src: fw.src, name: fw.name, image: fwImage(), spots: fw.o.spots });
  fw.busy = ""; fwRender();
  if (res) fwDone(res);
}

async function fwSave() {
  if (!fw.src || !fw.check || !fw.check.fits) { toast("Pick your Northern Lights RPF first.", true); return; }
  const pick = await request({ op: "host.saveDialog", filter: "rpf", path: fw.name + ".rpf" });
  if (!pick || pick.cancelled) return;
  fw.busy = "Building…"; fwRender();
  const res = await request({ op: "fireworks.make", src: fw.src, dest: pick.path, image: fwImage(), spots: fw.o.spots });
  fw.busy = ""; fwRender();
  if (res) { fwDone(res); Host.raw({ op: "host.showFile", path: res.rpf }); }
}

function fwRender() {
  const root = fw.root;
  if (!root) return;
  const redraw = () => { store.set("fireworks.o", fw.o); fwSheet(); };
  const slider = (label, key, min, max, step, show, hint) => {
    const out = h("b", { text: show(fw.o[key]) });
    return h("label.cxq", { title: hint || "" }, h("span", {}, label, out),
      h("input", { type: "range", min: String(min), max: String(max), step: String(step), value: fw.o[key],
        onchange: (ev) => { fw.o[key] = +ev.target.value; out.textContent = show(fw.o[key]); redraw(); },
        oninput: (ev) => { out.textContent = show(+ev.target.value); } }));
  };
  const colour = (label, key) => h("label.cxq", {}, h("span", {}, label),
    h("input", { type: "color", value: fw.o[key], onchange: (ev) => { fw.o[key] = ev.target.value; redraw(); } }));
  const c = fw.check;
  root.replaceChildren(h("div.pk", {},
    h("div.pkhead", {},
      h("h2", { text: "Fireworks" }),
      h("p", { text: "A firework going up and bursting in the night sky, far off. It rides on a Northern Lights sky pack: that kind of pack plays a flipbook of 64 pictures on big sheets high in the sky. This swaps those pictures for a firework you design here, and keeps only the sheets in the places you pick — the pack has over a hundred, so without that there'd be fireworks everywhere." })),
    h("div.pkcard", {},
      h("div.pkrow", {},
        h("div.pklabel", {}, h("b", { text: "1. Your Northern Lights RPF" }),
          h("small.wrap", { text: fw.src ? fw.src + (c ? (c.fits ? ` — ${c.textures.length} sheet picture${c.textures.length === 1 ? "" : "s"}` : " — no aurora.ytd: not a Northern Lights pack") : "")
            : "The tool doesn't come with one — pick the Northern Lights RPF you have." })),
        h("div.pkbtns", {},
          h("button.btn", { text: "Use the one in FiveM", title: "Looks in FiveM's mods folder for a Northern Lights (or shooting-star / fireworks) RPF", onclick: async () => {
            const r = await request({ op: "meteors.installed" });
            if (r && r.path) await fwUse(r.path); else toast("There's no Northern Lights RPF in FiveM's mods folder.", true);
          } }),
          h("button.btn", { text: "Pick an RPF…", onclick: fwPick })))),
    h("div.pkcard", {},
      h("div", { style: { display: "grid", gridTemplateColumns: "minmax(0,1fr) minmax(0,1fr)", gap: "14px" } },
        h("div", {}, h("small.optnote", { text: "Playing, the way it shows in the sky" }), h("canvas#fwPlay", { width: 512, height: 256, style: { width: "100%", borderRadius: "8px", display: "block" } })),
        h("div", {}, h("small.optnote", { text: "The flipbook: 64 pictures (squeezed — the sky stretches them back)" }), h("canvas#fwSheetView", { width: 512, height: 256, style: { width: "100%", borderRadius: "8px", display: "block", background: "#05070f" } }))),
      h("div.cbctl", { style: { marginTop: "10px" } },
        colour("Colour", "colour"),
        colour("Crackle", "crackle"),
        slider("Size", "size", 0.5, 1.4, 0.05, (v) => Math.round(v * 100) + "%", "How wide the burst opens"),
        slider("Stars", "stars", 60, 260, 10, (v) => String(v), "How many stars fly out of the burst"),
        slider("Brightness", "bright", 0.4, 1, 0.05, (v) => Math.round(v * 100) + "%"),
        slider("Shape fix", "stretch", 1, 8, 0.5, (v) => v + "×", "The sky sheets show a picture about 5 times taller than it's drawn, so it's drawn squashed by this much. If fireworks look tall in game, raise it; if they look flat, lower it."),
        h("label.check", {}, h("input", { type: "checkbox", checked: fw.o.rocket, onchange: (ev) => { fw.o.rocket = ev.target.checked; redraw(); fwSheetView(); } }), "Show the rocket going up"))),
    h("div.pkcard", {},
      h("label.npfield", {}, h("span", { text: "Where they show" }),
        h("select.field", { onchange: (ev) => { fw.o.spots = ev.target.value; store.set("fireworks.o", fw.o); } },
          ...Object.entries(FW_SPOTS).map(([k, v]) => h("option", { value: k, selected: fw.o.spots === k, text: v })))),
      h("label.npfield", {}, h("span", { text: "Name of the RPF" }),
        h("input.field", { value: fw.name, maxlength: "40", spellcheck: "false", oninput: (ev) => { fw.name = ev.target.value.replace(/[^A-Za-z0-9_-]+/g, "_"); store.set("fireworks.name", fw.name); } })),
      h("small.optnote", { text: "Fireworks show at night, like the Northern Lights would — use a night or all-night pack to see them. Only one of Northern Lights, shooting stars or fireworks can be in mods at a time: they use the same sky sheets." })),
    h("div.pkfoot", {},
      h("small", { text: fw.busy || "One RPF. No script, no weather files, and your other packs stay as they are." }),
      h("div.pkbtns", {},
        h("button.btn", { text: "Save as…", disabled: !!fw.busy || !c || !c.fits, onclick: fwSave }),
        h("button.btn.pink.big", { text: fw.busy ? "Working…" : "Install into FiveM", disabled: !!fw.busy || !c || !c.fits, onclick: fwInstall })))));
  fwSheet();
  fwSheetView();
  cancelAnimationFrame(fw.raf);
  fw.raf = requestAnimationFrame(fwDraw);
}

function fwSheetView() {
  const cv = $("fwSheetView");
  if (!cv || !fw.sheet) return;
  const x = cv.getContext("2d");
  x.fillStyle = "#05070f"; x.fillRect(0, 0, cv.width, cv.height);
  x.drawImage(fw.sheet, 0, 0, cv.width, cv.height);
}

defineView("fireworks", {
  enter(root) { fw.root = root; fwRender(); if (fw.src && !fw.check) fwUse(fw.src); },
  leave() { cancelAnimationFrame(fw.raf); fw.raf = 0; },
  toolbar() { return []; },
});
