"use strict";
/* Photo clouds (a look of the cloud builder): the clouds of a photo put in the sky as they
 * were photographed - their own colours, light and shadow - the way the most photo-like cloud
 * packs do it. Those packs have a cloud model drawn with the game's self-lit see-through
 * picture shader (emissive_alpha) instead of the cloud shader: the game doesn't light it, so a
 * cut-out cloud photo on a clear background shows exactly as it is. The model is a ring
 * standing on the horizon - the lower 42% of its picture, repeated three times round the sky -
 * under a small cap overhead that's left clear (Clouds\PhotoLayer.cs).
 *
 * Here the photo's clouds are picked out from its sky (the builder's own cloud finder), the
 * sky's colour is taken back out of their soft edges so they don't come out with a blue rim,
 * holes in shaded undersides are filled, and the strip is laid along the bottom of the picture
 * with its left and right ends joined, so it runs on unbroken round the sky. */

const PC_RING = 0.42;   // how much of the picture (from the bottom) is on the horizon ring

/** The finished picture (RGBA, see-through where there's no cloud) at w x h, and the strip
 *  that goes on the ring, for the preview. */
function pcPicture(w, h) {
  const bh = Math.round(h * PC_RING);
  const strip = document.createElement("canvas");
  strip.width = w; strip.height = bh;
  const x = strip.getContext("2d", { willReadFrequently: true });
  x.fillStyle = "#000"; x.fillRect(0, 0, w, bh);
  if (!cb.img) return { cv: strip, strip, bh };
  // The photo across the whole ring, its horizon (bottom, or where it was cut) on the
  // ring's bottom edge; what doesn't fit goes off the top.
  const iw = cb.img.naturalWidth, ih = Math.max(8, Math.round(cb.img.naturalHeight * cb.crop));
  const k = Math.max(w / iw, bh / ih), dw = iw * k, dh = ih * k;
  // Seen from inside the ring the picture is turned left to right, so it's made mirrored.
  if (cb.mirror) { x.translate(w, 0); x.scale(-1, 1); }
  x.drawImage(cb.img, 0, 0, iw, ih, (w - dw) / 2, bh - dh, dw, dh);
  x.setTransform(1, 0, 0, 1, 0, 0);
  const data = x.getImageData(0, 0, w, bh), d = data.data, n = w * bh;
  let a = cbCloudness(d, w, bh, null);
  // A cloud's shaded underside is close to the sky's colour and comes out see-through,
  // which shows as holes; where a spot is mostly surrounded by cloud it's cloud.
  const s = w / 2048;
  const around = cbBlur(a, w, bh, Math.max(2, Math.round(12 * s)));
  for (let i = 0; i < n; i++) {
    let f = Math.max(0, Math.min(1, (around[i] - 0.5) / 0.3));
    f = f * f * (3 - 2 * f);
    if (f > a[i]) a[i] = f;
  }
  a = cbBlur(a, w, bh, Math.max(1, Math.round(1 * s)));
  // The sky's colour at each height, from the parts with no cloud.
  const sky = new Float32Array(bh * 3);
  let last = [110, 160, 220];
  for (let y = 0; y < bh; y++) {
    let r = 0, g = 0, b = 0, c = 0;
    for (let i = y * w, end = i + w; i < end; i++) if (a[i] < 0.05) { r += d[i * 4]; g += d[i * 4 + 1]; b += d[i * 4 + 2]; c++; }
    if (c > w * 0.02) last = [r / c, g / c, b / c];
    sky[y * 3] = last[0]; sky[y * 3 + 1] = last[1]; sky[y * 3 + 2] = last[2];
  }
  // Soft edges are part cloud, part sky: the sky is taken back out, so the edge is the
  // cloud's own colour fading out and not a blue fringe.
  const px = new Float32Array(n * 4);
  for (let i = 0; i < n; i++) {
    const y = (i / w) | 0, al = a[i], o = i * 4;
    const keep = Math.max(al, 0.3);
    for (let c = 0; c < 3; c++) px[o + c] = Math.max(0, Math.min(255, (d[o + c] - (1 - keep) * sky[y * 3 + c]) / keep));
    px[o + 3] = al;
  }
  // The ring's top edge would cut the clouds off in a straight line: they fade out towards it.
  const fade = Math.round(bh * 0.18);
  for (let y = 0; y < fade; y++) {
    let f = y / fade; f = f * f * (3 - 2 * f);
    for (let i = y * w, end = i + w; i < end; i++) px[i * 4 + 3] *= f;
  }
  // Left and right ends joined: near each end the strip fades into itself moved half way
  // round, which carries on unbroken across the join.
  if (cb.join) {
    const band = Math.max(4, Math.round(w * cb.blend / 100)), half = w >> 1, own = px.slice();
    for (let y = 0; y < bh; y++)
      for (let q = 0; q < band; q++) {
        let t = q / band; t = t * t * (3 - 2 * t);
        for (const xx of [q, w - 1 - q]) {
          const i = y * w + xx, j = y * w + (xx + half) % w;
          const ai = own[i * 4 + 3] * t, aj = own[j * 4 + 3] * (1 - t), at = ai + aj;
          for (let c = 0; c < 3; c++) px[i * 4 + c] = at > 0.001 ? (own[i * 4 + c] * ai + own[j * 4 + c] * aj) / at : own[i * 4 + c];
          px[i * 4 + 3] = at;
        }
      }
  }
  for (let i = 0; i < n * 4; i += 4) {
    d[i] = Math.round(px[i]); d[i + 1] = Math.round(px[i + 1]); d[i + 2] = Math.round(px[i + 2]);
    d[i + 3] = Math.round(Math.min(1, px[i + 3]) * 255);
  }
  x.putImageData(data, 0, 0);
  // The whole picture: clear (and white, as the packs have it) with the strip along the bottom.
  const cv = document.createElement("canvas");
  cv.width = w; cv.height = h;
  const cx = cv.getContext("2d");
  cx.clearRect(0, 0, w, h);
  cx.drawImage(strip, 0, h - bh);
  return { cv, strip, bh };
}

/** The preview: the ring's strip over a plain sky, the way it shows on the horizon. */
function pcPreview(canvas, width) {
  const pc = pcPicture(1024, 1024);
  const hgt = Math.round(width * pc.bh / 1024);
  canvas.width = width; canvas.height = hgt;
  const x = canvas.getContext("2d");
  const g = x.createLinearGradient(0, 0, 0, hgt);
  g.addColorStop(0, "#3d7fd1"); g.addColorStop(1, "#a9cdef");
  x.fillStyle = g; x.fillRect(0, 0, width, hgt);
  // Shown the right way round (as seen from the ground), not mirrored as it's stored.
  if (cb.mirror) { x.translate(width, 0); x.scale(-1, 1); }
  x.drawImage(pc.strip, 0, 0, width, hgt);
  x.setTransform(1, 0, 0, 1, 0, 0);
}

/** Which saved archives have a picture layer to build on (asked once, kept). */
async function pcBases() {
  if (cb.picBases) return cb.picBases;
  const res = await Host.raw({ op: "cbuild.photoBases" });
  cb.picBases = (res && res.bases) || [];
  if (!cb.picBases.some((b) => b.path === cb.picBase)) cb.picBase = (cb.picBases.find((b) => b.canMake) || {}).path || "";
  return cb.picBases;
}

async function pcMake() {
  const name = cb.name.trim();
  if (!name) { toast("Give the cloud a name first.", true); return; }
  const base = (cb.picBases || []).find((b) => b.path === cb.picBase);
  if (!base) { toast("Add an archive with a picture layer first (like gg.2d or gsdf) — the photo goes onto its horizon ring.", true); return; }
  if (!base.canMake) { toast(`That archive's picture is ${base.format}, which can't be made here. Pick one with a DXT5 picture layer.`, true); return; }
  cb.busy = "Building the photo clouds…"; cbRender();
  await new Promise((r) => setTimeout(r, 30));
  const pc = pcPicture(base.width, base.height);
  const res = await request({ op: "cbuild.photoMake", base: base.path, with: cb.picWith || "", name, image: pc.cv.toDataURL("image/png") });
  cb.busy = "";
  if (res) {
    cb.made = { ...res, picture: base.model, ytd: base.model, normal: "", photo: true };
    toast(`Built “${fileName(res.path).replace(/\.rpf$/i, "")}” and saved it to your clouds.`);
  }
  cbRender();
}

/** The builder's "build it on" part for this look: the picture layer, and the clouds to put it under. */
function pcBaseCard() {
  const bases = cb.picBases;
  const pick = (list, key, store_, empty) => list.length
    ? h("div.crlib", {}, list.map((a) => h("button.nptype" + (a.path === cb[key] ? ".on" : ""), { title: a.path, onclick: () => { cb[key] = a.path; store.set(store_, a.path); cbRender(); } },
      h("b", { text: a.name.split(" - ")[0] }), h("span", { text: a.text }))))
    : h("small.optnote", { text: empty });
  return h("div", {},
    h("div.npfield", {}, h("div.crhead", {}, h("span", { text: "Put the photo on this picture layer" }),
        h("button.linkbtn", { text: "Add an archive…", onclick: async () => { await cbAddBase(); cb.picBases = null; await pcBases(); cbRender(); } })),
      bases == null ? h("small.optnote", { text: "Looking through your saved clouds for picture layers…" })
        : pick(bases.map((b) => ({ ...b, text: `${b.model.replace(/\.ydr$/i, "")} · ${b.width} × ${b.height} ${b.format}` + (b.canMake ? "" : " (can't be made)") })), "picBase", "cbuild.picBase",
          "None of your saved clouds has a picture layer. Add an archive that has one — a self-lit cloud picture model, like cloudhat_cloudy_c in gg.2d or gsdf.")),
    h("div.npfield", {}, h("span", { text: "Under these clouds (optional)" }),
      h("small.optnote", { text: "The best packs put the photo ring under real cloud layers overhead. Pick a cloud archive and the photo layer is added to it; pick none for just the photo ring and what its own archive has." }),
      h("div.crlib", {},
        h("button.nptype" + (!cb.picWith ? ".on" : ""), { onclick: () => { cb.picWith = ""; store.set("cbuild.picWith", ""); cbRender(); } }, h("b", { text: "None" }), h("span", { text: "just the picture layer's archive" })),
        ...cb.library.filter((a) => a.path !== cb.picBase).map((a) => h("button.nptype" + (a.path === cb.picWith ? ".on" : ""), { title: a.path, onclick: () => { cb.picWith = a.path; store.set("cbuild.picWith", a.path); cbRender(); } },
          h("b", { text: a.name.split(" - ")[0] }), h("span", { text: a.clouds }))))));
}
