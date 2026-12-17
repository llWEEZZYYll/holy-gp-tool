"use strict";
/* Cloud check: measures an archive's cloud pictures the way a dozen cloud packs that look
 * right in game were measured, and says in plain words how this one compares. What those
 * packs share (the "good" ranges below):
 *   - a soft, see-through edge: where a cloud starts it's only about a quarter thick (55-95 of 255)
 *   - a dense core: the thickest tenth of each cloud at 170-245
 *   - strong, broad shading in the main layer's normal map (35-60, 80%+ of it surviving a
 *     small blur - fine grain reads as crumpled paper in game; a top layer can be light)
 * (Numbers are on this page's scale - pictures measured at 512 across.)
 *   - 2048 or more across
 *   - often a second, sparser cloud layer (another hat) drifting over the first
 * The pictures come from the app (Clouds\CloudCheck.cs); the measuring happens here. */

const ck = { archive: "", busy: false, rows: null };

const CK_GOOD = { edge: [55, 95], core: [170, 245], shade: [35, 60] };

async function ckLoad(src) {
  const img = new Image();
  await new Promise((ok) => { img.onload = ok; img.onerror = ok; img.src = src; });
  const w = 512, h = Math.max(8, Math.round(512 * img.naturalHeight / Math.max(1, img.naturalWidth)));
  const cv = document.createElement("canvas"); cv.width = w; cv.height = h;
  const x = cv.getContext("2d", { willReadFrequently: true });
  x.drawImage(img, 0, 0, w, h);
  return { w, h, px: x.getImageData(0, 0, w, h).data };
}

/** A box blur of a grid of numbers (radius r, 2 passes). */
function ckBlur(a, w, h, r) {
  let src = a, out = new Float32Array(a.length);
  for (let pass = 0; pass < 2; pass++) {
    for (let y = 0; y < h; y++) {
      let s = 0; const o = y * w;
      for (let k = -r; k <= r; k++) s += src[o + Math.min(w - 1, Math.max(0, k))];
      for (let x = 0; x < w; x++) {
        out[o + x] = s / (2 * r + 1);
        s += src[o + Math.min(w - 1, x + r + 1)] - src[o + Math.max(0, x - r)];
      }
    }
    const t = new Float32Array(a.length);
    for (let x = 0; x < w; x++) {
      let s = 0;
      for (let k = -r; k <= r; k++) s += out[Math.min(h - 1, Math.max(0, k)) * w + x];
      for (let y = 0; y < h; y++) {
        t[y * w + x] = s / (2 * r + 1);
        s += out[Math.min(h - 1, y + r + 1) * w + x] - out[Math.max(0, y - r) * w + x];
      }
    }
    src = t;
  }
  return src;
}

/** One cloud picture (and its shading map) measured. */
async function ckMeasure(row) {
  const p = await ckLoad(row.picture);
  const n = p.w * p.h;
  // Most cloud pictures are grey (dark = cloud). A few - picture layers like a dragon - keep
  // their shape in the see-through channel instead.
  let alphaSum = 0;
  for (let i = 0; i < n; i++) alphaSum += p.px[i * 4 + 3];
  const byAlpha = alphaSum / n < 128;
  const d = new Float32Array(n), mask = new Float32Array(n);
  for (let i = 0; i < n; i++) {
    d[i] = byAlpha ? p.px[i * 4 + 3] / 255 : 1 - p.px[i * 4] / 255;
    mask[i] = d[i] > 40 / 255 ? 1 : 0;
  }
  const near = ckBlur(mask, p.w, p.h, 2), deep = ckBlur(mask, p.w, p.h, 10);
  let cover = 0, edgeSum = 0, edgeN = 0;
  const inside = [];
  for (let i = 0; i < n; i++) {
    if (!mask[i]) continue;
    cover++;
    if (near[i] < 0.995) { edgeSum += d[i]; edgeN++; }
    if (deep[i] > 0.995) inside.push(d[i]);
  }
  inside.sort((a, b) => a - b);
  const core = inside.length ? inside[Math.floor(inside.length * 0.9)] * 255 : 0;
  let shade = null, broad = null;
  if (row.shading) {
    const s = await ckLoad(row.shading);
    const m = s.w * s.h, r = new Float32Array(m), g = new Float32Array(m);
    for (let i = 0; i < m; i++) { r[i] = s.px[i * 4]; g[i] = s.px[i * 4 + 1]; }
    const sd = (a) => { let mu = 0; for (const v of a) mu += v; mu /= a.length; let q = 0; for (const v of a) q += (v - mu) ** 2; return Math.sqrt(q / a.length); };
    shade = (sd(r) + sd(g)) / 2;
    broad = shade > 0.5 ? ((sd(ckBlur(r, s.w, s.h, 4)) + sd(ckBlur(g, s.w, s.h, 4))) / 2) / shade : 0;
  }
  return {
    ...row, byAlpha, cover: cover / n, edge: edgeN ? edgeSum / edgeN * 255 : 0, core, shade, broad,
  };
}

async function ckRun() {
  if (!cr.source || ck.busy) return;
  ck.busy = true; ck.rows = null; ck.archive = cr.source; crRender();
  const res = await request({ op: "crpf.check", path: cr.source });
  if (res && res.hats) {
    const rows = [];
    for (const row of res.hats) rows.push(await ckMeasure(row));
    ck.rows = rows;
  }
  ck.busy = false;
  crRender();
}

/** What the numbers mean, in words: [ok, text]. */
function ckVerdicts(m, top) {
  const out = [];
  if (m.byAlpha) { out.push([true, "A picture layer (its shape is in the see-through channel), like a logo or a dragon - drawn as it is, not lit like cloud."]); return out; }
  const [e0, e1] = CK_GOOD.edge, [c0, c1] = CK_GOOD.core, [s0, s1] = CK_GOOD.shade;
  if (m.cover < 0.08) {
    out.push([true, `Thin wisps over ${Math.round(m.cover * 100)}% of the picture — a light, high layer, so it's not judged like full clouds.`]);
    return out;
  }
  out.push(m.edge > e1 + 15 ? [false, `Hard edges (${Math.round(m.edge)}): good packs fade in from a see-through rim (${e0}–${e1}). Hard edges look cut out.`]
    : m.edge < e0 - 15 ? [true, `Very soft, wispy edges (${Math.round(m.edge)}).`]
    : [true, `Soft edges (${Math.round(m.edge)}) — like the good packs.`]);
  out.push(m.core < c0 - 10 ? [false, `Thin cores (${Math.round(m.core)}): good packs build to dense middles (${c0}–${c1}). Thin clouds look flat and washed out.`]
    : [true, `Dense cores (${Math.round(m.core)}) — that's where the depth comes from.`]);
  if (m.shade == null) out.push([false, "No shading map found for it, so the game can't light its shapes."]);
  else if (top && m.shade < s0) out.push([true, `Light shading (${Math.round(m.shade)}) — fine for a top layer, the one under it does the shaping.`]);
  else out.push(m.shade < s0 - 5 ? [false, `Weak shading (${Math.round(m.shade)}): good packs' shading is ${s0}–${s1}. Weak shading looks flat.`]
    : [true, `Strong shading (${Math.round(m.shade)}${m.broad != null ? `, ${Math.round(m.broad * 100)}% broad` : ""}).`]);
  if (m.shade != null && !top && m.broad != null && m.broad < 0.76)
    out.push([false, `Crinkly shading (only ${Math.round(m.broad * 100)}% broad): good packs' shading is smooth swells (80%+ broad). Lots of fine grain looks like crumpled paper in game.`]);
  out.push(Math.max(m.width, m.height) < 2048 ? [false, `${m.width} × ${m.height}: most good packs are 2048 or more across — sharper up close.`]
    : [true, `${m.width} × ${m.height}.`]);
  out.push([true, `${Math.round(m.cover * 100)}% of the picture is cloud.`]);
  return out;
}

function ckCard() {
  if (!cr.items) return null;
  const same = ck.rows && ck.archive === cr.source;
  const layers = same ? new Set(ck.rows.filter((r) => !r.byAlpha).map((r) => r.hat)).size : 0;
  return h("div.pkcard", {},
    h("div.pkrow", {},
      h("div.pklabel", {}, h("b", { text: "Cloud check" }),
        h("small.wrap", { text: "How these clouds are made, measured against a dozen cloud packs that look right in game: soft see-through edges, dense cores, strong shading, 2048 or bigger, often two layers." })),
      h("div.pkbtns", {}, h("button.btn" + (same ? "" : ".pink"), { text: ck.busy ? "Checking…" : same ? "Check again" : "Check these clouds", disabled: ck.busy, onclick: ckRun }))),
    same ? h("div", {},
      ...ck.rows.map((m) => h("div.ckrow", { style: { padding: "8px 0", borderTop: "1px solid var(--line, #2a2030)" } },
        h("b", { text: `${m.hat} · ${m.name}` }),
        ...ckVerdicts(m, !!ck.rows.find((r) => r !== m && r.hat !== m.hat && /rain/i.test(r.hat)) && !/rain/i.test(m.hat)).map(([ok, text]) => h("div", { style: { fontSize: "12.5px", margin: "3px 0", color: ok ? "inherit" : "var(--pink, #ff4fa3)" } }, (ok ? "✓ " : "✗ ") + text)))),
      h("div", { style: { fontSize: "12.5px", marginTop: "8px", color: layers >= 2 ? "inherit" : "var(--pink, #ff4fa3)" } },
        layers >= 2 ? `✓ ${layers} cloud layers — the layers drift at different speeds, which gives the sky depth.`
          : "✗ One cloud layer. The best-looking packs add a second, sparser layer (another cloud hat, like cloudhat_shower) over the first — tick the hats you want from another archive and add them with “Replace the pack's clouds” off, so they sit over the clouds already there.")) : null);
}
