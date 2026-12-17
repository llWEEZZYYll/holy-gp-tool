"use strict";
/* Sky generator: rolls a whole day of matching sky colours and writes them into
 * the open timecycle as one undo step.
 *
 * Two kinds of source:
 *  - moods: small hand-made palettes (night sky, day sky, horizon, sunrise and
 *    sunset glow, sun, moon, clouds, fog), mixed per time of day by how high the
 *    sun is. "Keep brightness" keeps each colour's current luminance.
 *  - styles: the real colours of a pack, per time of day (built-in ones in
 *    styles-builtin.js, or saved from any open timecycle). A style also carries
 *    the starfield and sky brightness numbers. "Variation" shifts its hue and
 *    saturation a little per roll; 0 copies it exactly.
 * Any source can be blended with a second one. */

const gen = {
  mood: store.get("gen.mood", "random"),
  seed: "",
  keep: store.get("gen.keep", true),
  parts: { sky: true, clouds: true, fog: true, light: false, stars: true, ...store.get("gen.parts", {}) },
  scope: store.get("gen.scope", "all"),   // "all" colours, or "one"
  one: "",                                 // the colour setting picked for "one"
  onlyTime: false,                         // only the picked time of day
  variation: store.get("gen.variation", 20),
  blendWith: store.get("gen.blendWith", ""),
  blendAmt: store.get("gen.blendAmt", 30),
  natural: store.get("gen.natural", 85),
  keepSky: store.get("gen.keepSky", true),   // night brightness leaves the sky as it looks
  nightSky: 0,                               // "Night sky" slider, stops
  night: store.get("gen.night", 0),         // night camera exposure, stops     // strength of "Natural ground light", %
  daymode: store.get("gen.daymode", "cycle"),   // "cycle", "day" (12:00 look all day) or "night" (midnight all day)
  purple: store.get("gen.purple", 100),          // Purple space sky: how purple the sky is, %
  purpleLight: store.get("gen.purpleLight", 65),  // ... how purple the light on the world is, %
  purpleNight: store.get("gen.purpleNight", 1),   // ... night sky brightness, share of the day sky
  noSnow: store.get("gen.noSnow", true),          // ... and take all the snow out
  saving: false,                           // the "name this style" row is open
  history: [],     // [{seed, mood, used}] newest first
};

// ---- colour and random helpers ---------------------------------------------------------

function hsl(hDeg, s, l) {
  const h = (((hDeg % 360) + 360) % 360) / 360;
  const f = (n) => {
    const k = (n + h * 12) % 12;
    return l - s * Math.min(l, 1 - l) * Math.max(-1, Math.min(k - 3, 9 - k, 1));
  };
  return [f(0), f(8), f(4)];
}
function toHsl([r, g, b]) {
  const max = Math.max(r, g, b), min = Math.min(r, g, b), l = (max + min) / 2, d = max - min;
  if (d < 1e-9) return [0, 0, l];
  const s = d / (1 - Math.abs(2 * l - 1));
  const h = max === r ? ((g - b) / d) % 6 : max === g ? (b - r) / d + 2 : (r - g) / d + 4;
  return [h * 60, Math.min(1, s), l];
}
const mix = (a, b, t) => a.map((v, i) => v + (b[i] - v) * t);
const lum = (c) => 0.2126 * c[0] + 0.7152 * c[1] + 0.0722 * c[2];
const clamp01g = (v) => Math.max(0, Math.min(1, v));

function rngFrom(text) {
  let h = 1779033703 ^ text.length;
  for (let i = 0; i < text.length; i++) { h = Math.imul(h ^ text.charCodeAt(i), 3432918353); h = (h << 13) | (h >>> 19); }
  let a = h >>> 0;
  return () => {               // mulberry32
    a = (a + 0x6D2B79F5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}
const newSeed = () => Math.random().toString(36).slice(2, 8).toUpperCase();

// ---- moods ------------------------------------------------------------------------------
// Each returns a palette; r() is the seeded random (0..1), j(range) a jitter.

const MOODS = {
  classic: { name: "Classic blue", make: (r, j) => ({
    dayZ: hsl(210 + j(12), 0.62, 0.45), dayH: hsl(200 + j(10), 0.35, 0.78),
    nightZ: hsl(228 + j(10), 0.6, 0.05), nightH: hsl(225 + j(12), 0.4, 0.12),
    dawn: hsl(32 + j(12), 0.85, 0.6), dusk: hsl(18 + j(14), 0.9, 0.55),
    sun: hsl(45, 0.4, 0.92), moon: hsl(215, 0.25, 0.85), cloud: hsl(210, 0.1, 0.88), fog: hsl(205, 0.2, 0.72) }) },
  pink: { name: "Pink dream", make: (r, j) => ({
    dayZ: hsl(305 + j(20), 0.5, 0.58), dayH: hsl(338 + j(12), 0.6, 0.82),
    nightZ: hsl(278 + j(14), 0.6, 0.07), nightH: hsl(300 + j(14), 0.45, 0.14),
    dawn: hsl(335 + j(10), 0.9, 0.66), dusk: hsl(345 + j(12), 0.95, 0.6),
    sun: hsl(330, 0.6, 0.9), moon: hsl(300, 0.4, 0.86), cloud: hsl(320, 0.35, 0.86), fog: hsl(325, 0.35, 0.75) }) },
  neon: { name: "Neon night", make: (r, j) => ({
    dayZ: hsl(265 + j(15), 0.7, 0.34), dayH: hsl(190 + j(12), 0.8, 0.6),
    nightZ: hsl(275 + j(10), 0.85, 0.07), nightH: hsl(300 + j(20), 0.7, 0.16),
    dawn: hsl(185 + j(10), 0.95, 0.55), dusk: hsl(315 + j(10), 0.95, 0.55),
    sun: hsl(290, 0.7, 0.85), moon: hsl(180, 0.7, 0.8), cloud: hsl(285, 0.45, 0.6), fog: hsl(290, 0.5, 0.45) }) },
  golden: { name: "Golden hour", make: (r, j) => ({
    dayZ: hsl(205 + j(10), 0.45, 0.5), dayH: hsl(42 + j(8), 0.65, 0.76),
    nightZ: hsl(230 + j(10), 0.5, 0.06), nightH: hsl(30 + j(10), 0.35, 0.12),
    dawn: hsl(35 + j(8), 0.95, 0.58), dusk: hsl(26 + j(8), 0.95, 0.54),
    sun: hsl(38, 0.85, 0.8), moon: hsl(40, 0.3, 0.85), cloud: hsl(38, 0.4, 0.82), fog: hsl(35, 0.4, 0.7) }) },
  stormy: { name: "Stormy", make: (r, j) => ({
    dayZ: hsl(210 + j(15), 0.12, 0.34), dayH: hsl(205 + j(15), 0.1, 0.55),
    nightZ: hsl(220 + j(10), 0.18, 0.04), nightH: hsl(215, 0.12, 0.09),
    dawn: hsl(25 + j(15), 0.25, 0.42), dusk: hsl(15 + j(15), 0.3, 0.38),
    sun: hsl(40, 0.1, 0.75), moon: hsl(210, 0.1, 0.7), cloud: hsl(210, 0.06, 0.5), fog: hsl(210, 0.08, 0.45) }) },
  pastel: { name: "Pastel", make: (r, j) => ({
    dayZ: hsl(200 + j(25), 0.45, 0.72), dayH: hsl(r() * 60 - 20, 0.5, 0.86),
    nightZ: hsl(250 + j(20), 0.35, 0.14), nightH: hsl(280 + j(20), 0.3, 0.22),
    dawn: hsl(30 + j(15), 0.65, 0.76), dusk: hsl(340 + j(15), 0.6, 0.76),
    sun: hsl(50, 0.5, 0.92), moon: hsl(260, 0.3, 0.9), cloud: hsl(0, 0.2, 0.92), fog: hsl(260, 0.25, 0.82) }) },
  blood: { name: "Blood moon", make: (r, j) => ({
    dayZ: hsl(0 + j(8), 0.55, 0.32), dayH: hsl(15 + j(8), 0.65, 0.5),
    nightZ: hsl(355 + j(8), 0.7, 0.06), nightH: hsl(5 + j(8), 0.65, 0.12),
    dawn: hsl(10 + j(8), 0.9, 0.45), dusk: hsl(0 + j(8), 0.95, 0.42),
    sun: hsl(15, 0.8, 0.7), moon: hsl(0, 0.85, 0.55), cloud: hsl(5, 0.4, 0.4), fog: hsl(5, 0.45, 0.35) }) },
  alien: { name: "Alien", make: (r, j) => {
    const base = r() * 360, s = 0.55 + r() * 0.3;
    return {
      dayZ: hsl(base, s, 0.42), dayH: hsl(base + 120 + j(30), s * 0.8, 0.72),
      nightZ: hsl(base + 40, s, 0.06), nightH: hsl(base + 80, s * 0.7, 0.14),
      dawn: hsl(base + 200 + j(30), 0.9, 0.58), dusk: hsl(base + 240 + j(30), 0.9, 0.55),
      sun: hsl(base + 180, 0.6, 0.88), moon: hsl(base + 60, 0.5, 0.85), cloud: hsl(base + 150, 0.3, 0.78), fog: hsl(base + 100, 0.35, 0.65) };
  } },
};
const MOOD_ORDER = ["random", "classic", "pink", "neon", "golden", "pastel", "stormy", "blood", "alien"];

/** Colours for one hour of the day from a mood palette, by role. */
function genAt(p, hour) {
  const alt = hour >= 5.5 && hour <= 20 ? Math.sin(((hour - 5.5) / 14.5) * Math.PI) : -0.3;
  const day = Math.max(0, Math.min(1, (alt + 0.12) / 0.55));
  const smooth = day * day * (3 - 2 * day);
  const dawn = Math.exp(-(((hour - 6.3) / 1.3) ** 2));
  const dusk = Math.exp(-(((hour - 19.2) / 1.4) ** 2));
  const glow = Math.min(1, dawn + dusk);
  const glowCol = dawn >= dusk ? p.dawn : p.dusk;

  const zenith = mix(p.nightZ, p.dayZ, smooth);
  const horizon = mix(p.nightH, p.dayH, smooth);
  const east = mix(horizon, p.dawn, dawn * 0.9 + dusk * 0.25);
  const west = mix(horizon, p.dusk, dusk * 0.9 + dawn * 0.25);
  const nightDim = 0.25 + 0.75 * smooth;
  return {
    zenith,
    zenithTrans: mix(zenith, horizon, 0.45),
    east, west,
    azTrans: mix(horizon, mix(east, west, 0.5), 0.5),
    plane: mix(horizon, [0, 0, 0], 0.35),
    sun: mix(p.sun, glowCol, Math.min(1, glow * 1.2 + (1 - Math.max(0, alt)) * 0.3)),
    moon: p.moon,
    cloud: mix(mix(p.cloud.map((v) => v * nightDim), p.cloud, smooth), glowCol, glow * 0.5),
    fog: mix(mix(p.fog.map((v) => v * nightDim), p.fog, smooth), glowCol, glow * 0.35),
    light: mix(mix(p.nightZ, p.sun, smooth), glowCol, glow * 0.6),
    ambient: mix(mix(zenith, [1, 1, 1], 0.3), horizon, 0.3),
    generic: mix(mix(horizon, zenith, 0.4), glowCol, glow * 0.5),
  };
}

// Which colour settings each role writes to, and which switch controls it.
const ROLES = [
  ["zenith", "sky", (s) => s.includes("zenith") && !s.includes("transition")],
  ["zenithTrans", "sky", (s) => s.includes("zenith") && s.includes("transition")],
  ["east", "sky", (s) => s.includes("azimuth") && s.includes("east")],
  ["west", "sky", (s) => s.includes("azimuth") && s.includes("west")],
  ["azTrans", "sky", (s) => s.includes("azimuth") && s.includes("transition")],
  ["plane", "sky", (s) => s.includes("plane")],
  // The sun and the moon have no part: a roll never changes them, so they stay as
  // the pack being edited (or the game's default) has them. A wrong sun or moon
  // colour wrecks a pack, and a generated one is a guess.
  ["sun", null, (s) => s.includes("sun") && !s.includes("light") && !s.includes("disc")],
  ["moon", null, (s) => s.includes("moon")],
  ["cloud", "clouds", (s) => s.includes("cloud")],
  ["fog", "fog", (s) => s.includes("fog") || s.includes("haze")],
  ["light", "light", (s) => s.startsWith("light_dir") || s.includes("sun light")],
  ["ambient", "light", (s) => s.includes("amb")],
];

/** Starfield and sky brightness numbers a style carries (the "Stars & sky" part). */
const STYLE_NUMS = /^sky_(hdr|stars_iten|(zenith|zenith_transition|azimuth_east|azimuth_west|azimuth_transition)_col_inten|plane_inten)$/;

// ---- styles -----------------------------------------------------------------------------

function genStyles() {
  const builtIn = typeof BUILTIN_STYLES === "undefined" ? [] : BUILTIN_STYLES;
  return [...builtIn, ...store.get("gen.styles", [])];
}
const genStyle = (id) => genStyles().find((s) => s.id === id) || null;
const moodName = (id) => (MOODS[id] ? MOODS[id].name : id === "random" ? "Any" : id === "remix" ? "Remix of packs"
  : (genStyle(id) || { name: "Deleted style" }).name);

/** A style's colours averaged per role, for settings the style doesn't have by name. */
const styleRoleCache = new Map();
function styleRoles(s) {
  if (styleRoleCache.has(s.id)) return styleRoleCache.get(s.id);
  const sums = {};
  for (const [name, series] of Object.entries(s.vars)) {
    const { role } = genRole({ name, label: "" });
    const acc = sums[role] || (sums[role] = { n: 0, v: series.map(() => [0, 0, 0]) });
    acc.n++;
    series.forEach((rgb, t) => rgb.forEach((c, i) => (acc.v[t][i] += c)));
  }
  const out = {};
  for (const [role, acc] of Object.entries(sums)) out[role] = acc.v.map((rgb) => rgb.map((c) => c / acc.n));
  styleRoleCache.set(s.id, out);
  return out;
}

/** A style's series at any hour: linear between its times, wrapping past midnight. */
function sampleAt(hours, series, hour) {
  const n = hours.length;
  const h = hour < hours[0] ? hour + 24 : hour;
  for (let i = 0; i < n; i++) {
    const a = hours[i], b = i + 1 < n ? hours[i + 1] : hours[0] + 24;
    if (h >= a && h <= b) {
      const t = b > a ? (h - a) / (b - a) : 0;
      const x = series[i], y = series[(i + 1) % n];
      return Array.isArray(x) ? mix(x, y, t) : x + (y - x) * t;
    }
  }
  return series[0];
}

/** Shifts a (possibly HDR) colour's hue and saturation. */
function vary(rgb, dh, sm) {
  if (!dh && sm === 1) return rgb;
  const peak = Math.max(...rgb);
  if (peak <= 1e-6) return rgb;
  const scale = peak > 1 ? peak : 1;
  const [h, s, l] = toHsl(rgb.map((v) => v / scale));
  return hsl(h + dh, clamp01g(s * sm), l).map((v) => v * scale);
}

/** One day from a mood or style: colour(settingName, role, t) and num(settingName, t). */
function genDay(mood, seed, hours) {
  const r = rngFrom(seed + "|" + mood);
  const j = (range) => (r() * 2 - 1) * range;
  let pick = mood;
  if (mood === "random") {
    const pool = [...Object.keys(MOODS), ...genStyles().map((s) => s.id)];
    pick = pool[Math.floor(r() * pool.length)];
  }
  if (pick === "remix" && genStyles().length) return genRemix(r, j, hours);
  const s = MOODS[pick] ? null : genStyle(pick);
  if (!s) {
    if (!MOODS[pick]) pick = "classic";
    const p = MOODS[pick].make(r, j);
    const per = hours.map((hr) => genAt(p, hr));
    return { used: pick, style: false, colour: (name, role, t) => per[t][role], num: () => null };
  }
  const v = gen.variation / 100;
  const hueShift = j(50 * v), satMul = 1 + j(0.4 * v);
  const roleShift = {};
  const roles = styleRoles(s);
  return {
    used: pick,
    style: true,
    flat: styleFlat(s, roles),
    colour(name, role, t) {
      const src = s.vars[name] || roles[role] || roles.generic;
      if (!src) return null;
      if (!(role in roleShift)) roleShift[role] = j(12 * v);
      return vary(sampleAt(s.hours, src, hours[t]), hueShift + roleShift[role], satMul);
    },
    num(name, t) { return s.nums && s.nums[name] ? sampleAt(s.hours, s.nums[name], hours[t]) : null; },
  };
}

/** A style taken from an all-day or all-night pack: its sky is (near enough) the same
 *  brightness at every hour, so on its own it gives a day-and-night pack no night. */
function styleFlat(s, roles) {
  const src = roles.zenith || roles.generic;
  if (!src || !s.hours || s.hours.length < 2) return false;
  const l = s.hours.map((hr) => lum(sampleAt(s.hours, src, hr)));
  const hi = Math.max(...l), lo = Math.min(...l);
  return hi <= 1e-6 || lo / hi > 0.6;
}

/** Hue distance a -> b in degrees, -180..180. */
const hueDiff = (a, b) => ((((b - a) % 360) + 540) % 360) - 180;

/** A new pack from the styles: one style (sometimes two, mixed) gives the
 *  brightness of every colour at every time; a new base hue re-colours it,
 *  keeping how the colours sit around the sky's daytime hue. Every colour keeps
 *  the template's luminance, so the lighting stays as good as the pack's. */
function genRemix(r, j, hours) {
  const pool = genStyles();
  const a = pool[Math.floor(r() * pool.length)];
  let b = null;
  if (pool.length > 1 && r() < 0.6) { do { b = pool[Math.floor(r() * pool.length)]; } while (b === a); }
  const wb = b ? 0.2 + r() * 0.4 : 0;
  const base = r() * 360;
  const spread = (0.55 + r() * 0.9) * (r() < 0.5 ? -1 : 1);   // how far other hues sit from the base, mirrored or not
  const satMul = 0.8 + r() * 0.55;
  const starMul = 0.6 + r() * 0.9;
  const src = (name, role, hour) => {
    const pick = (s) => {
      const roles = styleRoles(s);
      const series = s.vars[name] || roles[role] || roles.generic;
      return series ? sampleAt(s.hours, series, hour) : null;
    };
    const x = pick(a), y = b ? pick(b) : null;
    return x && y ? mix(x, y, wb) : x || y;
  };
  const norm = (rgb) => { const p = Math.max(...rgb); return p > 1 ? rgb.map((v) => v / p) : rgb; };
  const anchorRgb = src("sky_zenith_col", "zenith", 13) || [0.3, 0.5, 0.8];
  const anchor = toHsl(norm(anchorRgb))[0];
  return {
    used: "remix",
    style: true,
    label: "Remix of " + a.name + (b ? ` + ${Math.round(wb * 100)}% ${b.name}` : ""),
    colour(name, role, t) {
      const rgb = src(name, role, hours[t]);
      if (!rgb) return null;
      const peak = Math.max(...rgb);
      if (peak <= 1e-6) return rgb;
      const scale = peak > 1 ? peak : 1;
      const [h, s0, l] = toHsl(rgb.map((v) => v / scale));
      let out = hsl(base + hueDiff(anchor, h) * spread, clamp01g(s0 * satMul), l).map((v) => v * scale);
      const lo = lum(rgb), ln = lum(out);
      if (ln > 1e-6) out = out.map((v) => v * (lo / ln));
      return out;
    },
    num(name, t) {
      const one = (s) => (s.nums && s.nums[name] ? sampleAt(s.hours, s.nums[name], hours[t]) : null);
      const x = one(a), y = b ? one(b) : null;
      const v = x != null && y != null ? x + (y - x) * wb : x ?? y;
      return v == null ? null : v * (name === "sky_stars_iten" ? starMul : 1);
    },
  };
}

// ---- targets -----------------------------------------------------------------------------

/** The role a colour setting plays; anything unrecognised is "generic". */
function genRole(e) {
  const key = (e.name + " " + e.label).toLowerCase();
  const role = ROLES.find(([, , test]) => test(key));
  return role ? { role: role[0], part: role[1] } : { role: "generic", part: null };
}

/** The sun and moon colours: never rolled, not even one at a time. */
function genFixed(e) {
  const { role } = genRole(e);
  return role === "sun" || role === "moon";
}

/** Every colour setting in the open preset a roll may change, for the "one colour" list. */
function genColours() {
  const out = [];
  for (const g of tc.groups) for (const e of g.entries) if (e.kind === "color" && !genFixed(e)) out.push({ e, group: g.name });
  return out;
}

/** What a roll writes to: one named colour, or every colour whose part is switched on. */
function genTargets(only) {
  const out = [];
  for (const { e } of genColours()) {
    const { role, part } = genRole(e);
    if (only ? e.name === only : part && gen.parts[part]) out.push({ e, role });
  }
  return out;
}

function hourOfLabel(label) {
  const m = /^(\d+):(\d+)/.exec(label || "");
  return m ? +m[1] + +m[2] / 60 : 12;
}

// ---- rolling ------------------------------------------------------------------------------

/** Builds the changes for a mood/style + seed and writes them as one undo step.
 *  opts.only: the name of a single colour setting to change (the row dice). */
async function genApply(mood, seed, opts = {}) {
  if (!tc.info) return;
  const only = opts.only || (gen.scope === "one" ? gen.one : null);
  const targets = genTargets(only);
  if (!targets.length) {
    toast(only ? "Pick a colour to change first." : "No sky colours found to change — try switching on more parts.", true);
    return;
  }
  const hours = tcLabels().map(hourOfLabel);
  // Pack type: "All day" / "All night" read every time from one reference hour.
  const refHour = gen.daymode === "day" ? 12 : gen.daymode === "night" ? 0 : null;
  const sampleHours = refHour == null ? hours : hours.map(() => refHour);
  // The file's own time closest to that hour, for "keep brightness" and locking numbers.
  const refT = refHour == null ? null
    : hours.reduce((best, hr, i) => (Math.abs(hr - refHour) < Math.abs(hours[best] - refHour) ? i : best), 0);
  const day = genDay(mood, seed, sampleHours);
  const other = gen.blendWith && gen.blendWith !== mood && gen.blendAmt > 0 ? genDay(gen.blendWith, seed + "~", sampleHours) : null;
  const w = other ? gen.blendAmt / 100 : 0;
  // Styles bring their own brightness; "keep brightness" only applies to moods - except a
  // style with one brightness all day (from an all-day/all-night pack) on a pack that goes
  // through day and night: its colours, at the file's own brightness for each hour, so the
  // night is still dark.
  const flatOnCycle = day.style && day.flat && refHour == null;
  const keep = (gen.keep && !day.style) || flatOnCycle;
  // "Only the picked time" leaves every other time as it is.
  const times = gen.onlyTime && !opts.allTimes ? [tc.time] : hours.map((_, i) => i);
  const changes = {};
  const filled = new Set();   // times where a black sky colour got a real colour
  for (const { e, role } of targets) {
    const series = [[], [], []];
    hours.forEach((_, t) => {
      const old = e.members.map((_, i) => e.values[i][t] ?? 0);
      const ref = refT == null ? old : e.members.map((_, i) => e.values[i][refT] ?? 0);
      let rgb = day.colour(e.name, role, t);
      if (other) {
        const b = other.colour(e.name, role, t);
        rgb = rgb && b ? mix(rgb, b, w) : rgb || b;
      }
      if (!rgb || !times.includes(t)) rgb = old.slice();
      else if (keep) {
        // Same luminance as before, new hue - but a time that was black gets
        // the new colour at its own brightness instead of staying black.
        const lo = lum(ref), ln = lum(rgb);
        if (lo > 0.002 && ln > 1e-6) rgb = rgb.map((v) => v * (lo / ln));
        else if (["zenith", "zenithTrans", "east", "west", "azTrans", "plane"].includes(role)) filled.add(t);
      }
      rgb.forEach((v, i) => series[i].push(Math.round(Math.max(0, v) * 10000) / 10000));
    });
    e.members.forEach((m, i) => (changes[m] = series[i]));
  }

  // Styles: the starfield and sky brightness numbers too.
  let numbers = 0;
  const numbersSet = new Set();
  if (!only && gen.parts.stars && (day.style || (other && other.style) || refT != null)) {
    for (const g of tc.groups) for (const e of g.entries) {
      if (e.kind !== "number" || !STYLE_NUMS.test(e.name)) continue;
      const row = e.values[0].slice();
      let touched = false;
      for (const t of times) {
        // A flat style's one brightness would light the sky the same at every hour: the file keeps its own.
        let v = flatOnCycle ? null : day.num(e.name, t);
        const b = other ? other.num(e.name, t) : null;
        v = v != null && b != null ? v + (b - v) * w : v ?? (b != null ? row[t] + (b - row[t]) * w : null);
        if (v == null && refT != null) v = e.values[0][refT];   // moods: lock the file's own look
        if (v == null) continue;
        v = Math.round(v * 10000) / 10000;
        if (v !== row[t]) { row[t] = v; touched = true; }
      }
      if (touched) { changes[e.members[0]] = row; numbers++; numbersSet.add(e.name); }
    }
  }

  // A sky colour is multiplied by the sky's brightness settings; where those are
  // 0 the game still draws black, so they're switched on at the filled times
  // (to the highest value the row has anywhere else, or 1).
  let brightened = 0;
  if (filled.size) {
    for (const g of tc.groups) for (const e of g.entries) {
      if (e.kind === "color" || numbersSet.has(e.name)) continue;
      const key = (e.name + " " + e.label).toLowerCase();
      const skyBrightness = key.includes("sky_hdr") || key.includes("overall sky brightness") ||
        ((key.includes("zenith") || key.includes("azimuth")) && (key.includes("inten") || key.includes("intensity")));
      if (!skyBrightness) continue;
      const row = e.values[0].slice();
      const peak = Math.max(...row);
      let touched = false;
      for (const t of filled) if (row[t] <= 1e-6) { row[t] = peak > 1e-6 ? peak : 1; touched = true; }
      if (touched) { changes[e.members[0]] = row; brightened++; }
    }
  }
  // All day / All night: the traditional lighting block goes in too, so the
  // world is lit the same way at every time - not just the sky.
  let lighting = 0;
  if (refHour != null && !only) {
    const block = await genLightingBlock(gen.daymode, times);
    if (block) { Object.assign(changes, block); lighting = Object.keys(block).length; }
    for (const g of tc.groups) for (const e of g.entries) e.members.forEach((m, i) => {
      const base = changes[m] || e.values[i];
      const next = base.slice();
      for (const t of times) next[t] = base[refT];
      if (next.some((v, t) => v !== e.values[i][t])) changes[m] = next;
    });
  }
  if (!(await tcWrite(changes))) return;
  tcRenderGrid();
  gen.seed = seed;
  gen.history = [{ seed, mood, used: day.used }, ...gen.history.filter((x) => x.seed !== seed || x.mood !== mood)].slice(0, 8);
  renderSkyGen();
  const what = targets.length === 1 ? targets[0].e.label : `${targets.length} colours`;
  const when = times.length === 1 ? "at " + tcLabels()[times[0]] : "across the day";
  const src = (day.label || moodName(day.used)) + (other ? ` + ${gen.blendAmt}% ${other.label || moodName(other.used)}` : "") +
    (refHour == null ? "" : refHour === 12 ? " (all day)" : " (all night)");
  toast(`${src} · seed ${seed} — ${what} ${when}` +
    (numbers ? `, plus ${numbers} starfield/sky brightness setting${numbers === 1 ? "" : "s"}` : "") +
    (brightened ? `, and switched on sky brightness where it was 0` : "") +
    (lighting ? `, plus the ${refHour === 12 ? "all-day" : "all-night"} lighting — every setting now uses its ${refHour === 12 ? "12:00" : "00:00"} value at all times` : "") + " (Ctrl+Z to undo)");
}

/** The all-day / all-night lighting block (from the app), limited to settings this
 *  file has, as changes for tcWrite. Only the given times are replaced. */
const lightingBlocks = {};
async function genLightingBlock(kind, times) {
  if (!lightingBlocks[kind]) {
    const res = await request({ op: "tc.lightingPreset", preset: kind });
    if (!res) return null;
    lightingBlocks[kind] = res.values;
  }
  const rows = new Map();
  for (const g of tc.groups) for (const e of g.entries) e.members.forEach((m, i) => rows.set(m, e.values[i]));
  const out = {};
  for (const [name, values] of Object.entries(lightingBlocks[kind])) {
    const row = rows.get(name);
    if (!row) continue;
    const next = row.slice();
    const at = values[Math.min(lightingColumn(kind), values.length - 1)];
    for (const t of times) next[t] = at;
    out[name] = next;
  }
  return out;
}

/** The template column an all-day / all-night pack uses everywhere: 12:00 or 00:00. */
function lightingColumn(kind) {
  const hours = tcLabels().map(hourOfLabel);
  const want = kind === "day" ? 12 : 0;
  return hours.reduce((best, hr, i) => (Math.abs(hr - want) < Math.abs(hours[best] - want) ? i : best), 0);
}

/** Just the lighting block, without touching the sky. One undo step. */
async function genApplyLighting() {
  if (!tc.info || gen.daymode === "cycle") return;
  const times = gen.onlyTime ? [tc.time] : tcLabels().map((_, i) => i);
  const block = await genLightingBlock(gen.daymode, times);
  if (!block || !Object.keys(block).length) { toast("This file has none of the lighting settings to change.", true); return; }
  if (!(await tcWrite(block))) return;
  await tcReload();
  refreshToolbar();
  toast(`${gen.daymode === "day" ? "All-day" : "All-night"} lighting applied — ${Object.keys(block).length} settings, ` +
    `${tc.region === "*" ? "every region" : tc.region}. Ctrl+Z to undo.`);
}

/** Natural ground light: the lights on the world go back towards white, keeping
 *  their brightness (done by the app, NaturalLight.cs). One undo step. */
async function genNatural() {
  if (!tc.info) return;
  const info = await request({ op: "tc.naturalLight", cycle: tc.cycle, region: tc.region, strength: gen.natural });
  if (!info) return;
  tc.info = info;
  await tcReload();
  refreshToolbar();
  toast(info.touched
    ? `Ground light made natural (${gen.natural}%) — ${tc.region === "*" ? "every region" : tc.region}. Ctrl+Z to undo.`
    : "The ground light is already natural here.");
}

/** Purple space sky (PurpleSky.cs): every weather file of the pack gets a purple sky day and
 *  night, lilac light over everything and purple fog; optionally white snow. Saved straight away
 *  (each file is backed up first). */
async function genPurple() {
  if (!tc.info || !tc.info.path) return;
  if (!(await confirmHost(`Give the whole pack a purple space sky?\n\nEvery weather file in the folder of ${fileName(tc.info.path)} gets a purple sky day and night, ` +
    `purple-lilac light over everything and purple fog${gen.noSnow ? ", and all the snow is taken out" : ""}. ` +
    (tc.info.dirty ? "Your unsaved changes are saved first. " : "") + "The files are saved straight away; each one is backed up first."))) return;
  if (tc.info.dirty && !(await request({ op: "tc.save", path: tc.info.path }))) return;
  const res = await request({ op: "tc.purpleSky", path: tc.info.path, strength: gen.purple, light: gen.purpleLight, night: gen.purpleNight, noSnow: gen.noSnow, gta: store.get("newpack.gta", "") || undefined });
  if (!res) return;
  const info = await request({ op: "tc.open", path: tc.info.path });
  if (info) { tc.info = info; await tcReload(); refreshToolbar(); }
  const n = res.files.filter((f) => f.changed > 0).length;
  const snow = res.snow ? " " + noSnowText(res.snow) : "";
  toast(`Purple sky on ${n} weather file${n === 1 ? "" : "s"}.${snow} Restart FiveM to see it.`);
}

function noSnowText(s) {
  const parts = [];
  const w = (s.removed && s.removed.weathers || 0) + (s.otherLists ? s.otherLists.length : 0);
  if (w) parts.push(`snow taken out of ${w} weather${w === 1 ? "" : "s"}`);
  if (s.copiedGameList) parts.push("the game's weather list was added to the pack");
  const pics = (s.pictures || []).length + (s.added ? 1 : 0);
  if (pics) parts.push(`snowflakes made invisible (${[...(s.pictures || []), ...(s.added ? [s.added.split(/[\\/]/).pop()] : [])].join(", ")})`);
  if (s.effects && s.effects.length) parts.push("snow effects made see-through");
  let t = parts.length ? parts.join("; ") : "No snow found to take out";
  t = t[0].toUpperCase() + t.slice(1) + ".";
  if (s.note) t += " " + s.note;
  return t;
}

/** Takes all the snow out of the pack (PurpleSky.NoSnow): saved straight away. */
async function genNoSnow() {
  if (!tc.info || !tc.info.path) return;
  if (!(await confirmHost("Take all the snow out of this pack?\n\nEvery snowy weather (XMAS too) gets no falling snow, no snow mist and no snow on the ground, and every snowflake picture (in this pack and in FiveM's mods folder) is made invisible, so even snow a server forces can't be seen. The files are saved straight away; each one is backed up first."))) return;
  const res = await request({ op: "tc.noSnow", path: tc.info.path, gta: store.get("newpack.gta", "") || undefined });
  if (res) toast(noSnowText(res.snow) + " Restart FiveM to see it.", !!res.snow.note);
}

/** "0 (dark)", "+1.5 (bright)"... for the Night brightness slider. */
function nightLabel(v) {
  const n = (v > 0 ? "+" : "") + v;
  const word = v <= -1 ? "very dark" : v < 0.5 ? "dark" : v < 1.5 ? "dim" : v < 2.5 ? "bright" : "very bright";
  return `${n} (${word})`;
}

function nightSkyLabel(v) {
  return v === 0 ? "no change" : `${v > 0 ? "+" : ""}${v} (${v < 0 ? "darker" : "brighter"})`;
}

/** Night brightness: camera exposure at night (done by the app, NightBrightness.cs). One undo step. */
async function genNight() {
  if (!tc.info) return;
  const info = await request({ op: "tc.nightBrightness", cycle: tc.cycle, region: tc.region, stops: gen.night, keepSky: gen.keepSky, allTimes: genEveryHour() });
  if (!info) return;
  tc.info = info;
  await tcReload();
  refreshToolbar();
  toast(info.touched
    ? `Night brightness set to ${nightLabel(gen.night)} — ${tc.region === "*" ? "every region" : tc.region}` +
      (gen.keepSky ? "; the sky was turned down to match, so it looks as it did" : "; the sky got brighter with it") + ". Ctrl+Z to undo."
    : "Night brightness is already at that level (or this file has no exposure settings).");
}

/** A pack locked to one look uses its night values at every hour: there, night
 *  tools write every time, or the pack would stop being the same all day. */
function genEveryHour() {
  return !!(tc.type && tc.type.type !== "cycle");
}

/** The night sky alone, brighter or darker (NightBrightness.Sky). One undo step. */
async function genNightSky() {
  if (!tc.info || !gen.nightSky) { if (tc.info) toast("Move the Night sky slider first.", true); return; }
  const by = gen.nightSky;
  const info = await request({ op: "tc.nightSky", cycle: tc.cycle, region: tc.region, stops: by, allTimes: genEveryHour() });
  if (!info) return;
  tc.info = info;
  gen.nightSky = 0;
  await tcReload();
  refreshToolbar();
  toast(info.touched
    ? `Night sky made ${by < 0 ? "darker" : "brighter"} (${by > 0 ? "+" : ""}${by}) — ${tc.region === "*" ? "every region" : tc.region}. The ground wasn't touched. Ctrl+Z to undo.`
    : "This file has no sky brightness settings to change.");
}

// ---- saving a style ---------------------------------------------------------------------

/** Saves the open preset's current colours (and starfield numbers) as a style. */
function genSaveStyle(name) {
  name = name.trim();
  if (!name) return;
  const hours = tcLabels().map(hourOfLabel);
  const round = (v) => Math.round((v ?? 0) * 10000) / 10000;
  const vars = {}, nums = {};
  for (const g of tc.groups) for (const e of g.entries) {
    if (e.kind === "color") vars[e.name] = hours.map((_, t) => e.members.map((_, i) => round(e.values[i][t])));
    else if (STYLE_NUMS.test(e.name)) nums[e.name] = hours.map((_, t) => round(e.values[0][t]));
  }
  const style = { id: "u:" + Date.now().toString(36), name, hours, vars, nums, from: fileName(tc.info.path) };
  store.set("gen.styles", [...store.get("gen.styles", []), style]);
  gen.mood = style.id; store.set("gen.mood", gen.mood);
  gen.saving = false;
  renderSkyGen();
  toast(`Saved “${name}” — ${Object.keys(vars).length} colours and ${Object.keys(nums).length} starfield/sky settings`);
}

async function genDeleteStyle(s) {
  if (!(await confirmHost(`Delete the style “${s.name}”?`))) return;
  store.set("gen.styles", store.get("gen.styles", []).filter((x) => x.id !== s.id));
  styleRoleCache.delete(s.id);
  if (gen.mood === s.id) { gen.mood = "random"; store.set("gen.mood", gen.mood); }
  if (gen.blendWith === s.id) { gen.blendWith = ""; store.set("gen.blendWith", ""); }
  renderSkyGen();
}

// ---- panel -----------------------------------------------------------------------------------

/** The Sky generator panel is gone from the editor (the generator itself is
 *  still what D10 packs are coloured with). What's left here are the two
 *  lighting tools that lived in it. */
function renderSkyGen() {
  const box = $("tcGen");
  if (!box) return;
  box.replaceChildren(
    h("div.sidehead", { text: "Light" }),
    h("div.gen", {},
      h("label.genslider", { title: "How far the ground lights move towards natural white. 100 = fully natural, 0 = unchanged" },
        h("span", {}, "Natural ground light", h("b", { text: gen.natural + "%" })),
        h("input", { type: "range", min: "10", max: "100", step: "5", value: gen.natural,
          oninput: (ev) => { gen.natural = +ev.target.value; store.set("gen.natural", gen.natural); ev.target.previousSibling.lastChild.textContent = gen.natural + "%"; } })),
      h("button.btn.wide", { onclick: genNatural, disabled: !tc.info, title: "Sun/moon light and ambient light go back towards white (keeping their brightness); the screen colour tint goes back to none. The sky is left alone." },
        icon("\uE706"), "Make ground light natural"),
      h("div.gennatural", {},
        h("label.genslider", { title: "Camera exposure at night, in stops: every +1 doubles the brightness. 0 = normal dark GTA night" },
          h("span", {}, "Night brightness", h("b", { text: nightLabel(gen.night) })),
          h("input", { type: "range", min: "-2", max: "3", step: "0.25", value: gen.night,
            oninput: (ev) => { gen.night = +ev.target.value; store.set("gen.night", gen.night); ev.target.previousSibling.lastChild.textContent = nightLabel(gen.night); } })),
        h("label.check", { title: "Night brightness works through the camera, which brightens the sky too and can wash it out to white. On: the sky, moon, stars and horizon haze are turned down by the same amount, so only the ground gets brighter." },
          h("input", { type: "checkbox", checked: gen.keepSky, onchange: (ev) => { gen.keepSky = ev.target.checked; store.set("gen.keepSky", gen.keepSky); } }),
          "Keep the sky as it is — only the ground gets brighter"),
        h("button.btn.wide", { onclick: genNight, disabled: !tc.info, title: "Sets the camera exposure at 21:00-04:00 (half at 05:00 and 20:00). Daytime is left alone." },
          icon("\uE708"), "Set night brightness")),
      h("div.gennatural", {},
        h("label.genslider", { title: "The night sky on its own: left = darker, right = brighter. Each step is half or double. Use it to bring back a night sky that's washed out white. Each press adds to the last." },
          h("span", {}, "Night sky", h("b", { text: nightSkyLabel(gen.nightSky) })),
          h("input", { type: "range", min: "-4", max: "2", step: "0.5", value: gen.nightSky,
            oninput: (ev) => { gen.nightSky = +ev.target.value; ev.target.previousSibling.lastChild.textContent = nightSkyLabel(gen.nightSky); } })),
        h("button.btn.wide", { onclick: genNightSky, disabled: !tc.info, title: "Changes how bright the sky, moon, stars and horizon haze are at night. The ground is left alone." },
          icon("\uE706"), "Change the night sky")),
      h("div.genhint", { text: (tc.region === "*" ? "Writes to every region. " : `Writes to ${tc.region || "this region"}. Pick BOTH above to change every region. `) + "Each one is a single undo step." })),
    h("div.sidehead", { text: "Purple space sky" }),
    h("div.gen", {},
      h("label.genslider", { title: "How far the sky, fog and clouds turn purple. 100 = fully" },
        h("span", {}, "Purple sky", h("b", { text: gen.purple + "%" })),
        h("input", { type: "range", min: "20", max: "100", step: "5", value: gen.purple,
          oninput: (ev) => { gen.purple = +ev.target.value; store.set("gen.purple", gen.purple); ev.target.previousSibling.lastChild.textContent = gen.purple + "%"; } })),
      h("label.genslider", { title: "How purple the light on the ground, buildings and snow gets. 0 = left as it is" },
        h("span", {}, "Purple light", h("b", { text: gen.purpleLight + "%" })),
        h("input", { type: "range", min: "0", max: "100", step: "5", value: gen.purpleLight,
          oninput: (ev) => { gen.purpleLight = +ev.target.value; store.set("gen.purpleLight", gen.purpleLight); ev.target.previousSibling.lastChild.textContent = gen.purpleLight + "%"; } })),
      h("label.genslider", { title: "How bright the purple night sky is, as a share of the day sky. 0 = the pack's own night" },
        h("span", {}, "Night sky glow", h("b", { text: Math.round(gen.purpleNight * 100) + "%" })),
        h("input", { type: "range", min: "0", max: "2", step: "0.1", value: gen.purpleNight,
          oninput: (ev) => { gen.purpleNight = +ev.target.value; store.set("gen.purpleNight", gen.purpleNight); ev.target.previousSibling.lastChild.textContent = Math.round(gen.purpleNight * 100) + "%"; } })),
      h("label.check", { title: "Every snowy weather (XMAS too) gets no falling snow, no snow mist and no snow on the ground" },
        h("input", { type: "checkbox", checked: gen.noSnow, onchange: (ev) => { gen.noSnow = ev.target.checked; store.set("gen.noSnow", gen.noSnow); } }),
        "No snow"),
      h("button.btn.wide.pink", { onclick: genPurple, disabled: !tc.info || !tc.info.path, title: "Every weather file in this timecycle's folder, saved straight away (backed up first)" },
        icon("\uE706"), "Make the whole pack purple"),
      h("button.btn.wide", { onclick: genNoSnow, disabled: !tc.info || !tc.info.path, title: "Only takes the snow out; the colours are left alone" },
        "Remove all snow")));
}

function genSaveRow() {
  const input = h("input.field", { placeholder: "Name, e.g. Blue night", maxlength: "30", spellcheck: "false" });
  input.onkeydown = (ev) => { if (ev.key === "Enter") genSaveStyle(input.value); else if (ev.key === "Escape") { gen.saving = false; renderSkyGen(); } };
  setTimeout(() => input.focus(), 0);
  return h("div.genrow", {}, input, h("button.btn.pink", { text: "Save", onclick: () => genSaveStyle(input.value) }));
}

function genBlendRow(styles) {
  const sel = h("select.field", { onchange: (ev) => { gen.blendWith = ev.target.value; store.set("gen.blendWith", gen.blendWith); renderSkyGen(); } },
    h("option", { value: "", text: "Don't blend", selected: !gen.blendWith }),
    h("optgroup", { label: "Moods" }, MOOD_ORDER.filter((m) => m !== "random").map((m) => h("option", { value: m, text: MOODS[m].name, selected: gen.blendWith === m }))),
    styles.length ? h("optgroup", { label: "Styles" }, styles.map((s) => h("option", { value: s.id, text: "★ " + s.name, selected: gen.blendWith === s.id }))) : null);
  return h("div.genseg", {}, h("small", { text: "Blend with" }), sel,
    gen.blendWith ? h("label.genslider", {},
      h("span", {}, moodName(gen.blendWith), h("b", { text: gen.blendAmt + "%" })),
      h("input", { type: "range", min: "5", max: "95", step: "5", value: gen.blendAmt,
        oninput: (ev) => { gen.blendAmt = +ev.target.value; store.set("gen.blendAmt", gen.blendAmt); ev.target.previousSibling.lastChild.textContent = gen.blendAmt + "%"; } })) : null);
}

/** A two-way switch with a label. */
function genSeg(label, options, value, onPick) {
  return h("div.genseg", {}, h("small", { text: label }),
    h("div.seg2", {}, options.map(([v, text]) => h("button" + (v === value ? ".on" : ""), { text, onclick: () => onPick(v) }))));
}

/** The list of colour settings for "One colour", grouped like the sidebar. */
function genColourPick() {
  const list = genColours();
  if (!gen.one || !list.some((x) => x.e.name === gen.one)) gen.one = list.length ? list[0].e.name : "";
  const sel = h("select.field.genone", { onchange: (ev) => { gen.one = ev.target.value; } });
  let group = null, og = null;
  for (const { e, group: g } of list) {
    if (g !== group) { group = g; og = h("optgroup", { label: g }); sel.append(og); }
    og.append(h("option", { value: e.name, text: e.label, selected: e.name === gen.one }));
  }
  return sel;
}

/** A little gradient of a roll's sunset -> day -> night, for the history chips. */
function genSwatch(x) {
  const d = genDay(x.mood, x.seed, [19, 12, 0]);
  const c = (rgb) => `rgb(${(rgb || [0, 0, 0]).map((v) => Math.round(Math.min(1, v) * 255))})`;
  return `linear-gradient(135deg, ${c(d.colour("sky_azimuth_west_col", "west", 0))}, ${c(d.colour("sky_zenith_col", "zenith", 1))} 55%, ${c(d.colour("sky_zenith_col", "zenith", 2))})`;
}
