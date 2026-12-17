"use strict";
/* Sky from a photo: drop in a picture of a sky and the tool reads its colours -
 * the top of the sky, the band below it, the horizon left / middle / right, the
 * clouds, the sun's glow and what's under the horizon - and writes them to the
 * matching sky settings at the chosen times as one undo step. All of it runs
 * here in the page; the picture never leaves the PC. */

const ph = {
  img: null,             // HTMLImageElement of the photo
  name: "",
  horizon: 0.62,         // where the horizon is, 0 = top of the photo, 1 = bottom
  result: null,          // what analyse() found
  times: "all",          // picked | day | night | all
  amount: store.get("photo.amount", 100),
  swap: false,           // swap left/right = east/west
  parts: { sky: true, clouds: true, layer: true, sun: false, balance: true, haze: false, ...store.get("photo.parts4", {}) },
  compare: store.get("photo.compare", true),
};

// ---- reading the photo ------------------------------------------------------------------

const PH_W = 220;   // the photo is shrunk to this width for reading

function phPixels() {
  const W = PH_W, H = Math.max(8, Math.round((ph.img.naturalHeight / ph.img.naturalWidth) * PH_W));
  const cv = document.createElement("canvas");
  cv.width = W; cv.height = H;
  const x = cv.getContext("2d", { willReadFrequently: true });
  x.drawImage(ph.img, 0, 0, W, H);
  return { W, H, d: x.getImageData(0, 0, W, H).data };
}

const phLum = (r, g, b) => 0.2126 * r + 0.7152 * g + 0.0722 * b;
const phSat = (r, g, b) => { const mx = Math.max(r, g, b), mn = Math.min(r, g, b); return mx <= 0 ? 0 : (mx - mn) / mx; };

/** The middle value of each channel - a cloud or a lamp post doesn't drag it around. */
function phMedian(px) {
  if (!px.length) return null;
  return [0, 1, 2].map((c) => { const v = px.map((p) => p[c]).sort((a, b) => a - b); return v[v.length >> 1]; });
}

function phRect(P, x0, x1, y0, y1) {
  const out = [];
  const xa = Math.max(0, Math.floor(x0 * P.W)), xb = Math.min(P.W, Math.ceil(x1 * P.W));
  const ya = Math.max(0, Math.floor(y0)), yb = Math.min(P.H, Math.ceil(y1));
  for (let y = ya; y < yb; y++) for (let x = xa; x < xb; x++) {
    const i = (y * P.W + x) * 4;
    out.push([P.d[i] / 255, P.d[i + 1] / 255, P.d[i + 2] / 255, x, y]);
  }
  return out;
}

/** Three groups of colours by brightness (k-means on the cloud pixels). */
function phThree(px) {
  const sorted = px.slice().sort((a, b) => phLum(...a) - phLum(...b));
  let c = [sorted[Math.floor(sorted.length * 0.15)], sorted[sorted.length >> 1], sorted[Math.floor(sorted.length * 0.9)]].map((p) => p.slice(0, 3));
  for (let it = 0; it < 8; it++) {
    const sum = c.map(() => [0, 0, 0, 0]);
    for (const p of px) {
      let best = 0, bd = 1e9;
      c.forEach((q, k) => { const d = (p[0] - q[0]) ** 2 + (p[1] - q[1]) ** 2 + (p[2] - q[2]) ** 2; if (d < bd) { bd = d; best = k; } });
      sum[best][0] += p[0]; sum[best][1] += p[1]; sum[best][2] += p[2]; sum[best][3]++;
    }
    c = c.map((q, k) => (sum[k][3] ? [sum[k][0] / sum[k][3], sum[k][1] / sum[k][3], sum[k][2] / sum[k][3]] : q));
  }
  return c.sort((a, b) => phLum(...a) - phLum(...b));   // dark, middle, light
}

function phAnalyse() {
  if (!ph.img) { ph.result = null; return; }
  const P = phPixels();
  const hz = Math.max(4, Math.round(P.H * ph.horizon));

  // Clouds first: sky pixels that stand out from the sky around them (same height
  // band). They're left out of the sky colours and read on their own.
  const sky = phRect(P, 0, 1, 0, hz);
  const rowMed = [];
  // The sky behind the clouds, per height band: clouds are brighter and greyer than
  // the sky, so the band's least cloud-like 40% stands for the sky there.
  const cloudiness = (q) => phLum(q[0], q[1], q[2]) - phSat(q[0], q[1], q[2]) * 0.5;
  for (let y = 0; y < hz; y += 4) {
    const row = phRect(P, 0, 1, y, y + 4).sort((a, b) => cloudiness(a) - cloudiness(b));
    rowMed.push(phMedian(row.slice(0, Math.max(1, Math.ceil(row.length * 0.4)))));
  }
  const isCloud = new Uint8Array(P.W * P.H);
  const clouds = [];
  for (const q of sky) {
    const m = rowMed[Math.min(rowMed.length - 1, q[4] >> 2)];
    const dist = Math.hypot(q[0] - m[0], q[1] - m[1], q[2] - m[2]);
    if (dist > 0.1 && (phSat(q[0], q[1], q[2]) < phSat(...m) + 0.05 || phLum(q[0], q[1], q[2]) > phLum(...m))) {
      isCloud[q[4] * P.W + q[3]] = 1; clouds.push(q);
    }
  }
  const clear = (px) => { const c = px.filter((q) => !isCloud[q[4] * P.W + q[3]]); return c.length > px.length * 0.08 ? c : px; };
  const band = (y0, y1, x0 = 0, x1 = 1) => phMedian(clear(phRect(P, x0, x1, hz * y0, hz * y1)));
  const L = ph.swap ? [2 / 3, 1] : [0, 1 / 3], R = ph.swap ? [0, 1 / 3] : [2 / 3, 1];
  const r = {
    zenith: band(0, 0.14),
    zenithTrans: band(0.32, 0.5),
    azTrans: band(0.8, 0.97, 1 / 3, 2 / 3),
    east: band(0.8, 0.97, ...L),
    west: band(0.8, 0.97, ...R),
  };
  // Under the horizon: the ground/sea strip, or (no ground in the photo) a darker horizon.
  const below = hz < P.H - 2 ? phMedian(phRect(P, 0, 1, hz + 1, Math.min(P.H, hz + 1 + P.H * 0.12))) : null;
  r.plane = below || r.azTrans.map((v) => v * 0.6);

  r.cloudShare = clouds.length / Math.max(1, sky.length);
  if (r.cloudShare > 0.03 && clouds.length > 30) {
    const [dark, mid, light] = phThree(clouds);
    Object.assign(r, { cloudShadow: dark, cloudBase: mid, cloudMid: light, cloudSmall: light });
  }

  // The sun: the brightest spot in the sky; its colour is the bright glow around it.
  const lums = sky.map((q) => phLum(q[0], q[1], q[2]));
  const top = lums.slice().sort((x, y) => y - x)[Math.floor(lums.length * 0.003)] || 1;
  if (top > 0.8) {
    const hot = sky.filter((_, i) => lums[i] >= top);
    const cx = hot.reduce((n, q) => n + q[3], 0) / hot.length, cy = hot.reduce((n, q) => n + q[4], 0) / hot.length;
    const rad = P.W * 0.14;
    const ring = sky.filter((q, i) => lums[i] < top * 0.97 && lums[i] > top * 0.55 && Math.hypot(q[3] - cx, q[4] - cy) < rad);
    if (ring.length > 6) { r.sun = phMedian(ring); r.sunAt = [cx / P.W, cy / P.H]; }
  }
  r.night = phLum(...phMedian(sky)) < 0.12;
  ph.result = r;
}

// ---- writing it to the timecycle -------------------------------------------------------------

/** Which settings each read colour goes to (only the ones the file has are written). */
const PH_TARGETS = [
  ["zenith", "sky", "sky_zenith_col", "Top of the sky"],
  ["zenithTrans", "sky", "sky_zenith_transition_col", "Below the top"],
  ["azTrans", "sky", "sky_azimuth_transition_col", "Horizon, middle"],
  ["east", "sky", "sky_azimuth_east_col", "Horizon, east"],
  ["west", "sky", "sky_azimuth_west_col", "Horizon, west"],
  ["plane", "sky", "sky_plane", "Under the horizon"],
  ["cloudBase", "clouds", "sky_cloud_base_col", "Cloud base"],
  ["cloudMid", "clouds", "sky_cloud_mid_col", "Cloud body"],
  ["cloudShadow", "clouds", "sky_cloud_shadow_col", "Cloud shadow"],
  ["cloudSmall", "clouds", "sky_small_cloud_col", "Small clouds"],
  ["sun", "sun", "sky_sun_col", "Sun glow"],
];

/** The grid entry for a setting stem (sky_zenith_col -> its _r/_g/_b row). */
function phEntry(stem) {
  for (const g of tc.groups) for (const e of g.entries) {
    const m0 = e.members[0];
    if (m0 === stem || m0 === stem + "_r" || m0 === stem + "_red") return e;
  }
  return null;
}

/** How strongly an hour of the day is written for the chosen times (half at the edges of day / night). */
function phHourWeight(hr) {
  hr = ((hr % 24) + 24) % 24;
  if (ph.times === "all") return 1;
  if (ph.times === "picked") return Math.abs(hr - hourOfLabel(tcLabels()[tc.time])) < 0.51 ? 1 : 0;
  if (ph.times === "day") return hr >= 7 && hr <= 18 ? 1 : hr >= 6 && hr <= 19 ? 0.5 : 0;
  return hr >= 21 || hr <= 4 ? 1 : hr >= 20 || hr <= 5 ? 0.5 : 0;
}

/** Weight per time of day in the open timecycle. */
function phWeights() {
  return tcLabels().map((l, t) => (ph.times === "picked" ? (t === tc.time ? 1 : 0) : phHourWeight(hourOfLabel(l))));
}

// ---- the cloud layer (cloudkeyframes.xml) ---------------------------------------------------------
// Packs with thick cloud hats show mostly cloud, not sky: their colours live in the
// pack's cloudkeyframes.xml, next to the timecycle folder.

/** Which read colour each cloud track gets. */
function phCloudTargets(r) {
  const light = (c, t) => c.map((v) => v + (1 - v) * t);
  const body = r.cloudMid || light(r.zenithTrans, 0.35);
  return {
    CloudColor: body,
    CloudLightColor: r.sun || light(body, 0.3),
    CloudAmbientColor: r.cloudShadow || r.zenithTrans,
    CloudSkyColor: r.zenith,
    CloudBounceColor: r.plane,
    CloudEastColor: r.east,
    CloudWestColor: r.west,
  };
}

const phCloudPath = () => (tc.info && tc.info.path ? tc.info.path.replace(/[\\/]timecycle[\\/][^\\/]+$/i, "\\cloudkeyframes.xml") : null);

/** Recolours every cloud setting in the pack's cloudkeyframes.xml and saves it
 *  (a one-time backup of the original is kept). Returns how many colours changed, or null. */
async function phApplyCloudLayer(k) {
  const path = phCloudPath();
  if (!path || path === tc.info.path) return null;
  const doc = await Host.raw({ op: "cx.open", path });
  if (!doc || !doc.ok || doc.kind !== "keys") return null;
  const targets = phCloudTargets(ph.result);
  const changes = [];
  let tracks = 0;
  for (const s of doc.settings) for (const tr of s.tracks) {
    const rgb = targets[tr.name];
    if (!rgb || !tr.colour) continue;
    let touched = false;
    for (const row of tr.rows) {
      const w = phHourWeight(row.time) * k;
      if (!w) continue;
      for (let i = 0; i < 3; i++) {
        const f = row.values[i], v = f.value + (rgb[i] - f.value) * w;
        if (Math.abs(v - f.value) > 1e-4) { changes.push({ id: f.id, value: v.toFixed(6) }); touched = true; }
      }
    }
    if (touched) tracks++;
  }
  if (!changes.length) return 0;
  if (!(await request({ op: "cx.set", kind: "keys", changes }))) return null;
  const saved = await request({ op: "cx.save", kind: "keys", path });
  if (!saved) return null;
  if (typeof cx !== "undefined") cx.keys = saved;
  return tracks;
}

async function phApply() {
  if (!tc.info || !ph.result) return;
  // One of the day's picture packs (the tier's limit); refused with the reason when they're used up.
  if (!(await request({ op: "quota.use", feature: "image" }))) return;
  const r = ph.result, w = phWeights(), k = ph.amount / 100;
  const changes = {};
  let colours = 0;
  const write = (e, rgb, strength) => {
    let touched = false;
    e.members.forEach((m, i) => {
      const row = (changes[m] || e.values[i]).slice();
      w.forEach((wt, t) => {
        if (!wt) return;
        const v = Math.round((row[t] + (rgb[i] - row[t]) * wt * strength) * 10000) / 10000;
        if (v !== row[t]) { row[t] = v; touched = true; }
      });
      changes[m] = row;
    });
    if (touched) colours++;
  };
  for (const [key, part, stem] of PH_TARGETS) {
    if (!ph.parts[part] || !r[key]) continue;
    const e = phEntry(stem);
    if (!e || e.kind !== "color") continue;
    if (part !== "clouds") { write(e, r[key], k); continue; }
    // Clouds: the photo's hue only, at each colour's own brightness. A photo's clouds are
    // white all over, and written as they are the dark cloud base turns as light as the
    // tops - no shading left, so the clouds look flat. Kept at their own brightness, the
    // dark undersides and bright tops (what makes them look solid) stay.
    const target = r[key], tl = phLum(...target);
    const rows = e.members.map((m, i) => (changes[m] || e.values[i]).slice());
    w.forEach((wt, t) => {
      if (!wt) return;
      const own = rows.map((row) => row[t]), ol = phLum(...own);
      const tinted = tl > 1e-4 ? target.map((v) => v * (ol / tl)) : own;
      rows.forEach((row, i) => { row[t] = Math.round((row[t] + (tinted[i] - row[t]) * wt * k) * 10000) / 10000; });
    });
    if (rows.some((row, i) => row.some((v, t) => v !== e.values[i][t]))) { e.members.forEach((m, i) => (changes[m] = rows[i])); colours++; }
  }
  // Haze: the horizon colour, gently, into the fog colours (fog thickness untouched).
  if (ph.parts.haze) {
    for (const stem of ["fog_col", "fog_near_col", "fog_haze_col", "fog_east_col"]) {
      const e = phEntry(stem);
      if (e && e.kind === "color") write(e, r.azTrans, k * 0.5);
    }
  }
  // A sky colour is multiplied by its own strength and by the overall sky
  // brightness. Left as the pack had them (tuned for its old colours) the new
  // colours come out washed white or black, so at the written times each
  // strength goes to 1 and the sky brightness is set from how bright the
  // photo's sky is: night hours get under half the daytime brightness, so the
  // colours still show at night instead of going black.
  let brightened = 0;
  if (ph.parts.sky && ph.parts.balance) {
    const strengths = ["sky_zenith_col_inten", "sky_zenith_transition_col_inten", "sky_azimuth_east_col_inten",
      "sky_azimuth_west_col_inten", "sky_azimuth_transition_col_inten"];
    for (const stem of strengths) {
      const e = phEntry(stem);
      if (!e || e.kind === "color") continue;
      const row = e.values[0].slice();
      w.forEach((wt, t) => { if (wt) row[t] = Math.round((row[t] + (1 - row[t]) * wt) * 10000) / 10000; });
      if (row.some((v, t) => v !== e.values[0][t])) { changes[e.members[0]] = row; brightened++; }
    }
    // The sky as bright as it was at every time: only its colour comes from the photo. A sky
    // left darker than the pack's makes the game raise the exposure of the whole picture to
    // make up for it - stars show in the daytime and the clouds blow out to flat white.
    const e = phEntry("sky_hdr");
    if (e && e.kind !== "color") {
      const sky = ["sky_zenith_col", "sky_zenith_transition_col", "sky_azimuth_transition_col", "sky_azimuth_east_col", "sky_azimuth_west_col"];
      const light = (t, after) => {
        let sum = 0, n = 0;
        for (const stem of sky) {
          const c = phEntry(stem), k = phEntry(stem + "_inten");
          if (!c || c.kind !== "color") continue;
          const rgb = c.members.map((m, i) => (after && changes[m] ? changes[m] : c.values[i])[t]);
          const kv = k && k.kind !== "color" ? (after && changes[k.members[0]] ? changes[k.members[0]] : k.values[0])[t] : 1;
          sum += phLum(...rgb) * kv; n++;
        }
        return n ? sum / n : 0;
      };
      const row = e.values[0].slice();
      w.forEach((wt, t) => {
        if (!wt) return;
        const was = light(t, false), now = light(t, true);
        if (was <= 1e-5 || now <= 1e-5) return;
        const want = Math.min(row[t] * 6, e.values[0][t] * was / now);   // never more than 6 times what it was
        row[t] = Math.round((row[t] + (want - row[t]) * wt) * 100) / 100;
      });
      if (row.some((v, t) => v !== e.values[0][t])) { changes[e.members[0]] = row; brightened++; }
    }
  } else if (ph.parts.sky) {
    // Not balancing: at least switch on a brightness that's 0, or the game draws black.
    for (const stem of ["sky_hdr", "sky_zenith_col_inten", "sky_zenith_transition_col_inten", "sky_azimuth_east_col_inten",
      "sky_azimuth_west_col_inten", "sky_azimuth_transition_col_inten", "sky_plane_inten"]) {
      const e = phEntry(stem);
      if (!e || e.kind === "color") continue;
      const row = e.values[0].slice(), peak = Math.max(...row);
      let touched = false;
      w.forEach((wt, t) => { if (wt && row[t] <= 1e-6) { row[t] = peak > 1e-6 ? peak : 1; touched = true; } });
      if (touched) { changes[e.members[0]] = row; brightened++; }
    }
  }
  if (!colours && !ph.parts.layer) { toast("Nothing to change — this file has none of the sky settings that are switched on.", true); return; }
  if (colours && !(await tcWrite(changes))) return;
  tcRenderGrid();
  const layer = ph.parts.layer ? await phApplyCloudLayer(k) : null;
  const when = { picked: "at " + tcLabels()[tc.time], day: "in the daytime", night: "at night", all: "at every time" }[ph.times];
  toast(`Matched ${colours} colour${colours === 1 ? "" : "s"} to ${ph.name || "the photo"} ${when}` +
    (brightened ? ", and set the sky's brightness to suit them" : "") + " (Ctrl+Z to undo)." +
    (layer ? ` Cloud layer: ${layer} colour track${layer === 1 ? "" : "s"} recoloured and saved in cloudkeyframes.xml (original kept in backups).`
      : ph.parts.layer && layer === null ? " No cloudkeyframes.xml found next to this pack's timecycle folder, so the cloud layer wasn't changed." : "") +
    " Save this file to keep the sky.", false);
}

// ---- loading a photo ----------------------------------------------------------------------------

function phLoad(file) {
  if (!file || !/^image\//.test(file.type)) { toast("That isn't a picture — use a JPG, PNG or WebP.", true); return; }
  const url = URL.createObjectURL(file);
  const img = new Image();
  img.onload = () => {
    ph.img = img; ph.name = file.name || "pasted picture";
    ph.horizon = 0.62;
    phAnalyse();
    renderSkyPhoto();
    tcDrawSky();
  };
  img.onerror = () => toast("Couldn't read that picture.", true);
  img.src = url;
}

document.addEventListener("paste", (ev) => {
  if (current !== "timecycle" || !$("tcPhoto")) return;
  const item = [...(ev.clipboardData ? ev.clipboardData.items : [])].find((i) => i.type.startsWith("image/"));
  if (item) { ev.preventDefault(); phLoad(item.getAsFile()); }
});

// ---- the panel ------------------------------------------------------------------------------------

function phDrawThumb(cv) {
  const x = cv.getContext("2d");
  const W = cv.width, H = Math.round((ph.img.naturalHeight / ph.img.naturalWidth) * W);
  cv.height = H;
  x.drawImage(ph.img, 0, 0, W, H);
  const y = H * ph.horizon;
  x.fillStyle = "rgba(0,0,0,.35)"; x.fillRect(0, y, W, H - y);
  x.strokeStyle = "#ff5fae"; x.lineWidth = 2; x.setLineDash([6, 4]);
  x.beginPath(); x.moveTo(0, y); x.lineTo(W, y); x.stroke(); x.setLineDash([]);
  x.font = "bold 11px Segoe UI, sans-serif";
  const label = "horizon — drag up or down", lw = x.measureText(label).width + 10, ly = Math.max(2, y - 20);
  x.fillStyle = "rgba(10,8,12,.8)"; x.fillRect(4, ly, lw, 16);
  x.fillStyle = "#ff8cc6"; x.fillText(label, 9, ly + 12);
  if (ph.result && ph.result.sunAt) {
    x.strokeStyle = "#fff"; x.lineWidth = 1.5;
    x.beginPath(); x.arc(ph.result.sunAt[0] * W, ph.result.sunAt[1] * H, 9, 0, 7); x.stroke();
  }
}

function renderSkyPhoto() {
  const box = $("tcPhoto");
  if (!box) return;
  const r = ph.result;
  const file = h("input", { type: "file", accept: "image/*", style: { display: "none" }, onchange: (ev) => phLoad(ev.target.files[0]) });
  const drop = h("div.phdrop" + (ph.img ? ".has" : ""), {
    onclick: () => { if (!ph.img) file.click(); },
    ondragover: (ev) => { ev.preventDefault(); drop.classList.add("over"); },
    ondragleave: () => drop.classList.remove("over"),
    ondrop: (ev) => { ev.preventDefault(); drop.classList.remove("over"); phLoad(ev.dataTransfer.files[0]); },
  });
  if (ph.img) {
    const cv = h("canvas.phthumb", { width: 300 });
    phDrawThumb(cv);
    let dragging = false;
    const move = (ev) => {
      const b = cv.getBoundingClientRect();
      ph.horizon = Math.max(0.15, Math.min(1, (ev.clientY - b.top) / b.height));
      phDrawThumb(cv);
    };
    cv.onpointerdown = (ev) => { dragging = true; cv.setPointerCapture(ev.pointerId); move(ev); };
    cv.onpointermove = (ev) => { if (dragging) move(ev); };
    cv.onpointerup = () => { if (!dragging) return; dragging = false; phAnalyse(); renderSkyPhoto(); tcDrawSky(); };
    drop.append(cv);
  } else {
    drop.append(h("div.phempty", {}, h("b", { text: "Drop a sky photo here" }), h("span", { text: "or click to pick one · Ctrl+V pastes" })));
  }

  const part = (key, label) => h("label.genpart" + (ph.parts[key] ? ".on" : ""), {},
    h("input", { type: "checkbox", checked: ph.parts[key], onchange: (ev) => { ph.parts[key] = ev.target.checked; store.set("photo.parts4", ph.parts); renderSkyPhoto(); } }),
    label);
  const sw = (rgb, label) => rgb ? h("span.phsw", { title: label + "\n" + rgb.map((v) => v.toFixed(3)).join(", ") }, h("i", { style: { background: rgbToHex(rgb) } }), label) : null;

  box.replaceChildren(
    h("div.sidehead", { text: "Sky from a photo" }),
    h("div.gen.phbox", {}, file, drop,
      ph.img ? h("div.phrow", {},
        h("small.phname", { text: ph.name }),
        h("button.btn.ghost.phsmall", { text: "Other photo", onclick: () => file.click() }),
        h("button.btn.ghost.phsmall", { text: "Remove", onclick: () => { ph.img = null; ph.result = null; renderSkyPhoto(); tcDrawSky(); } })) : null,
      r ? h("div.phpal", {},
        PH_TARGETS.filter(([key, part]) => r[key] && ph.parts[part]).map(([key, , , label]) => sw(r[key], label)),
        r.sun ? null : h("small.phnote", { text: "No sun in the photo — sun glow stays as it is." }),
        r.cloudMid ? null : h("small.phnote", { text: "No clear clouds found — cloud colours stay as they are." })) : null,
      r ? h("div.genparts", {}, part("sky", "Sky"), part("clouds", "Sky clouds"), part("layer", "Cloud layer (cloudkeyframes.xml)"), part("sun", "Sun glow (off: the sun stays as the pack has it)"),
        part("balance", "Balance sky brightness (so the colours show true)"), part("haze", "Horizon haze (tints the ground a little)")) : null,
      r ? genSeg("Write to", [["all", "All times"], ["day", "Daytime"], ["night", "Night"], ["picked", "Only " + (tcLabels()[tc.time] || "picked")]], ph.times,
        (v) => { ph.times = v; renderSkyPhoto(); }) : null,
      r ? h("label.genslider", { title: "100% = exactly the photo's colours; lower = blended with what the file has" },
        h("span", {}, "How close to the photo", h("b", { text: ph.amount + "%" })),
        h("input", { type: "range", min: "20", max: "100", step: "5", value: ph.amount,
          oninput: (ev) => { ph.amount = +ev.target.value; store.set("photo.amount", ph.amount); ev.target.previousSibling.lastChild.textContent = ph.amount + "%"; } })) : null,
      r ? h("div.phrow", {},
        h("label.check", { title: "The photo's left side becomes the west horizon instead of the east" },
          h("input", { type: "checkbox", checked: ph.swap, onchange: (ev) => { ph.swap = ev.target.checked; phAnalyse(); renderSkyPhoto(); } }), "Swap east / west"),
        h("label.check", { title: "Show the photo in the corner of the live preview" },
          h("input", { type: "checkbox", checked: ph.compare, onchange: (ev) => { ph.compare = ev.target.checked; store.set("photo.compare", ph.compare); tcDrawSky(); } }), "Show in preview")) : null,
      r ? h("button.btn.pink.genroll", { onclick: phApply, disabled: !tc.info }, icon(""), "Match this sky") : null,
      r ? h("button.btn.wide", { title: "Opens the Cloud builder with this photo, cut at the horizon line, so its clouds become a real cloud for the pack", onclick: () => cbFromPhoto(ph.img, ph.name, ph.horizon) },
        icon("\uE753"), "Build this photo's clouds too…") : null,
      h("div.genhint", { text: ph.img
        ? "Drag the pink line onto the photo's horizon. The tool reads the colours above it (top, middle, horizon left/centre/right), the clouds and the sun's glow, and writes them as one undo step. Cloud layer recolours the pack's thick clouds (its cloudkeyframes.xml, saved straight away with a backup) — on cloudy packs that's most of what you see. " +
          "All times puts the photo's sky into every hour, so it shows whatever the server clock says; Daytime or Night only changes those hours. "
        : "Use a photo of a real sky, a screenshot from another pack, or any picture. Nothing is uploaded — it's read here on your PC." })));
}
