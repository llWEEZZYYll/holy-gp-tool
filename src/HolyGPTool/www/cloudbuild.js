"use strict";
/* Cloud builder: a cloud made from a picture. Drop a picture in, shape it with
 * the sliders (what's bright becomes cloud), pick one of the saved cloud
 * archives to build on and the app (CloudBuild.cs) makes the two textures a
 * cloud hat needs - the picture as DXT1 and a normal map as BC5 - in a new
 * archive saved with the account's clouds. The picture is worked on here in
 * the page; it never leaves the PC. */

const cb = {
  look: store.get("cbuild.look", "real"),     // real: clouds made the way real cloud packs are | flat: a 2D picture on the sky
  useMat: store.get("cbuild.useMat", true),   // Realistic: the picture's cloud shapes filled with the base archive's real cloud texture
  mat: null,                 // that texture as thickness: { base, w, h, d: Float32Array } (loaded by cbLoadMaterial)
  img: null,                 // HTMLImageElement of the picture
  file: "",
  name: "My cloud",
  size: store.get("cbuild.size", "2048x1024"),
  fit: store.get("cbuild.fit", "fill"),       // fill (crop) | fit (bars) | stretch
  invert: false,             // dark parts become the cloud
  white: false,              // only white counts (a picture with a blue or coloured sky)
  photo: false,              // a photo of a real sky: the clouds are picked out from the sky behind them
  crop: 1,                   // how much of the picture is used, from the top (a photo is cut at its horizon)
  shade: store.get("cbuild.shade", true),     // the picture's own light and dark shape the cloud's lighting
  join: store.get("cbuild.join", true),       // the left and right edges are blended into each other
  blend: store.get("cbuild.blend", 18),       // how wide that blend is, % of the picture at each side
  top: store.get("cbuild.top", 22),           // % of the picture's height, from the top, kept clear of cloud
  fluff: store.get("cbuild.fluff", 0),        // 0-100: soft billowy edges and rounded, pillowy shading
  detail: store.get("cbuild.detail", 0),      // 0-100: how much of the picture's light and dark is kept inside a cloud
  square: store.get("cbuild.square", true),   // rows are moved so shapes keep their proportions on the dome
  mirror: store.get("cbuild.mirror", true),   // the texture is flipped left-right: the sky is seen from inside the cloud dome
  cut: 10,                   // below this brightness is empty sky, %
  full: 90,                  // above this is solid cloud, %
  soft: 0,                   // blur, px at full size
  relief: store.get("cbuild.relief", 40),
  dds: store.get("cbuild.dds", false),
  base: store.get("cbuild.base", ""),
  picBase: store.get("cbuild.picBase", ""),   // Photo clouds: the archive whose picture layer the photo goes on (photocloud.js)
  picWith: store.get("cbuild.picWith", ""),   // Photo clouds: the cloud archive it's added to (none: just the picture layer's own)
  picBases: null,            // the saved archives that have a picture layer, once looked for
  library: [],
  busy: "",
  made: null,
  root: null,
};

const CB_SIZES = [["1024x512", "1024 × 512", "small file"], ["2048x1024", "2048 × 1024", "the usual size"], ["2048x2048", "2048 × 2048", "what the best-looking packs use"], ["4096x2048", "4096 × 2048", "sharpest, biggest"]];
const CB_LOOKS = [["real", "Realistic", "Soft, solid clouds shaded like the game's own — done for you"], ["photo", "Photo clouds", "Your photo's own clouds on the horizon, lit as they were photographed — the way the most photo-like packs do it"], ["flat", "Flat 2D", "The picture laid flat on the sky, shapes kept true — full control"]];

/** What each look starts from. Realistic is what real cloud packs measure as (see
 *  cbReal); Flat 2D is a clean cut-out of the picture, kept square on the dome. */
const CB_PRESETS = {
  real: { size: "2048x2048", photo: true, white: false, invert: false, cut: 6, full: 40, soft: 2, fluff: 60, detail: 0, shade: true, square: false, join: true, blend: 8, top: 8 },
  photo: { photo: true, white: false, invert: false, cut: 6, full: 40, soft: 0, fluff: 0, detail: 0, join: true, blend: 12, mirror: true },
  flat: { photo: false, white: false, invert: false, cut: 10, full: 90, soft: 0, fluff: 0, detail: 0, relief: 40, shade: true, square: true, join: true, blend: 18, top: 22 },
};

function cbLook(id) {
  cb.look = id; store.set("cbuild.look", id);
  Object.assign(cb, CB_PRESETS[id]);
  for (const k of ["fluff", "detail", "relief", "shade", "square", "join", "blend", "top", "size"]) if (k in CB_PRESETS[id]) store.set("cbuild." + k, cb[k]);
}

const CB_FITS =[["fill", "Fill", "Fills the whole cloud; the edges of the picture may be cut off"], ["fit", "Fit", "The whole picture shows, with empty sky beside it"], ["stretch", "Stretch", "The picture is stretched to the cloud's shape"]];

/** How much cloud each pixel of a picture is (0-1), by the builder's settings: brightness, or
 *  only white, or - for a photo of a real sky - how far it is from the sky behind it. When given,
 *  lums is filled with each pixel's brightness. */
function cbCloudness(d, w, h, lums) {
  const lo = cb.cut / 100, hi = Math.max(lo + 0.01, cb.full / 100);
  const sky = cb.photo ? cbSkyLine(d, w, h) : null;
  // A dark (night or dusk) sky: there, whatever is lighter than the dark of the sky is cloud.
  const dark = cb.photo && !cb.invert ? cbDarkSky(d, w, h) : null;
  // By day: whatever has lost the sky's blue. Not under a dark sky - a purple cloud is
  // "bluer" than a black sky, and would be taken for the sky itself.
  const blue = cb.photo && !cb.invert && dark == null ? cbBlueLine(d, w, h) : null;
  const vals = new Float32Array(w * h);
  for (let i = 0; i < d.length; i += 4) {
    if (lums) lums[i / 4] = (0.2126 * d[i] + 0.7152 * d[i + 1] + 0.0722 * d[i + 2]) / 255;
    // "Only white": the weakest of red, green and blue - a blue sky is bright but
    // has little red in it, a white cloud has all three.
    // A photo: how much whiter this spot is than the clear sky at its height.
    let v = sky ? Math.max(0, Math.min(d[i], d[i + 1], d[i + 2]) - sky[(i / 4 / w) | 0]) / 110
      : cb.white ? Math.min(d[i], d[i + 1], d[i + 2]) / 255 : (0.2126 * d[i] + 0.7152 * d[i + 1] + 0.0722 * d[i + 2]) / 255;
    if (cb.invert) v = 1 - v;
    v = Math.max(0, Math.min(1, (v - lo) / (hi - lo)));
    v = v * v * (3 - 2 * v);              // a soft shoulder at both ends
    // Under a blue sky a cloud's shaded side isn't white - but it isn't sky-blue
    // either. Whatever has lost the sky's blue is cloud as well, so a cloud
    // comes out whole and not just as its lit faces.
    if (blue) {
      const level = blue[(i / 4 / w) | 0];
      let n = Math.max(0, Math.min(1, ((level - (d[i + 2] - d[i])) / level - 0.25) / 0.35));
      n = n * n * (3 - 2 * n);
      if (n > v) v = n;
    }
    if (dark != null) {
      let n = Math.max(0, Math.min(1, ((0.2126 * d[i] + 0.7152 * d[i + 1] + 0.0722 * d[i + 2]) - (dark + 8)) / 40));
      n = n * n * (3 - 2 * n);
      if (n > v) v = n;
    }
    vals[i / 4] = v;
  }
  return vals;
}

/** The picture as the cloud texture: grey, white is cloud. Drawn at w x h. */
function cbDraw(cv, w, h, mirror, texture, reliefCv) {
  cv.width = w; cv.height = h;
  const x = cv.getContext("2d", { willReadFrequently: true });
  x.fillStyle = "#000"; x.fillRect(0, 0, w, h);
  if (!cb.img) return;
  // Only the part above the horizon of a photo: its bottom edge is where the
  // sky's horizon is in game too.
  const iw = cb.img.naturalWidth, ih = Math.max(8, Math.round(cb.img.naturalHeight * cb.crop));
  let dw = w, dh = h;
  if (cb.fit !== "stretch") {
    const k = cb.fit === "fill" ? Math.max(w / iw, h / ih) : Math.min(w / iw, h / ih);
    dw = iw * k; dh = ih * k;
  }
  const blur = cb.soft * (w / 2048);
  // The picture goes onto a canvas with a margin first, its edges carried out
  // into the margin, and is softened from there. Softened straight onto the
  // cloud's own canvas, the blur fades into nothing at the edges, and that
  // faint strip of "no cloud" down each side is a line in the sky.
  const pad = blur > 0.05 ? Math.ceil(blur * 3) + 2 : 0;
  const src = document.createElement("canvas");
  src.width = w + pad * 2; src.height = h + pad * 2;
  const sx = src.getContext("2d");
  sx.fillStyle = "#000"; sx.fillRect(0, 0, src.width, src.height);
  // From the ground a cloud is seen from underneath, which turns the picture
  // left to right: the texture is made mirrored so it reads the right way in the sky.
  if (mirror) { sx.translate(src.width, 0); sx.scale(-1, 1); }
  sx.drawImage(cb.img, 0, 0, iw, ih, pad + (w - dw) / 2, pad + (h - dh) / 2, dw, dh);
  sx.setTransform(1, 0, 0, 1, 0, 0);
  if (pad) {
    sx.drawImage(src, pad, 0, 1, src.height, 0, 0, pad, src.height);
    sx.drawImage(src, pad + w - 1, 0, 1, src.height, pad + w, 0, pad, src.height);
    sx.drawImage(src, 0, pad, src.width, 1, 0, 0, src.width, pad);
    sx.drawImage(src, 0, pad + h - 1, src.width, 1, 0, pad + h, src.width, pad);
  }
  x.filter = pad ? `blur(${blur.toFixed(2)}px)` : "none";
  x.drawImage(src, -pad, -pad);
  x.filter = "none";
  const data = x.getImageData(0, 0, w, h), d = data.data;
  // How light the picture is at each spot, kept beside "how much cloud": it's what
  // gives the inside of a cloud its shape in the light (reliefCv).
  const real = cb.look === "real";
  const mat = real && cb.useMat && cb.mat && cb.mat.base === cb.base ? cb.mat : null;
  const lums = reliefCv || real ? new Float32Array(w * h) : null;
  const vals = cbCloudness(d, w, h, lums);
  // The cloud wraps right round the sky, so the picture's left and right edges
  // meet. Left as they are they don't match and show as a straight line down
  // the sky. Towards each edge the picture fades into itself moved half way
  // round: at the edges it IS the middle of the picture, which carries on
  // unbroken across the join. Nothing is mirrored, so no butterfly shapes either
  // side of where the line was.
  if (cb.join) {
    const band = Math.max(4, Math.min(Math.floor(w / 2) - 1, Math.round(w * cb.blend / 100)));
    const half = w >> 1, own = vals.slice(), ownLum = lums ? lums.slice() : null;
    // Where exactly each side changes over is chosen row by row: the line that
    // runs down through the places where the two pictures are most alike -
    // open sky on both, mostly - so it goes round clouds instead of through
    // them. A change-over through the middle of a cloud leaves a smear; one
    // through empty sky can't be seen at all. (The cheapest path from top to
    // bottom, moving at most two pixels sideways a row.)
    const INF = 1e30, cost = new Float32Array(band), next = new Float32Array(band), from = new Int16Array(band * h);
    for (let side = 0; side < 2; side++) {
      const at = (j) => (side ? w - 1 - j : j);
      const differ = (y, j) => {
        const px = y * w + at(j), other = y * w + (at(j) + half) % w;
        // Cutting a cloud costs most; keeping to the middle of the band costs a little less than its ends.
        const edge = Math.abs(j / band - 0.5) * 0.04;
        return Math.abs(own[px] - own[other]) + 0.25 * (own[px] + own[other]) + edge;
      };
      for (let j = 0; j < band; j++) cost[j] = j < 2 || j > band - 3 ? INF : differ(0, j);
      for (let y = 1; y < h; y++) {
        for (let j = 0; j < band; j++) {
          let best = INF, arg = j;
          for (let k = Math.max(0, j - 2); k <= Math.min(band - 1, j + 2); k++) if (cost[k] < best) { best = cost[k]; arg = k; }
          next[j] = j < 2 || j > band - 3 ? INF : best + differ(y, j);
          from[y * band + j] = arg;
        }
        cost.set(next);
      }
      let j = 2, low = INF;
      for (let k = 0; k < band; k++) if (cost[k] < low) { low = cost[k]; j = k; }
      for (let y = h - 1; y >= 0; y--) {
        const o = y * w;
        // Outside the line: the picture moved half way round. Inside: the picture itself. Two soft pixels between.
        for (let q = 0; q < band; q++) {
          const k = Math.max(0, Math.min(1, (q - j) / 3 + 0.5)), px = at(q), other = (px + half) % w;
          if (k >= 1) continue;
          vals[o + px] = own[o + px] * k + own[o + other] * (1 - k);
          if (lums) lums[o + px] = ownLum[o + px] * k + ownLum[o + other] * (1 - k);
        }
        if (y > 0) j = from[y * band + j];
      }
    }
  }
  // The top of the picture ends up straight overhead, where the whole width of the
  // texture is squeezed into a point: a cloud there is pulled out into long
  // streaks. So the top is faded to open sky, the last part of it gradually.
  if (cb.top > 0) {
    const rows = Math.round(h * cb.top / 100);
    for (let y = 0; y < rows; y++) {
      let k = Math.max(0, Math.min(1, (y / rows - 0.35) / 0.65));
      k = k * k * (3 - 2 * k);
      for (let i = y * w, end = i + w; i < end; i++) vals[i] *= k;
    }
  }
  // Fluff: the edges are softened and broken into billows, and each cloud is
  // given a swell (higher in its middle) for the shading.
  const puff = cb.fluff > 0 ? cbFluff(vals, w, h, cb.fluff / 100) : null;
  if (real) {
    cbReal(vals, lums, w, h, reliefCv, mat);
    // The preview shows how much cloud there is against the thickest a cloud gets, so it reads as before.
    if (!texture) for (let i = 0; i < vals.length; i++) vals[i] = Math.min(1, vals[i] / 0.72);
  } else if (reliefCv) cbRelief(reliefCv, vals, lums, w, h, puff);
  // Detail: inside a cloud its thickness follows the picture - the light parts
  // thick, the dark parts (eyes, lines, folds) thin - so what's painted in the
  // cloud can be read in the sky. Without it a cloud is one even thickness and
  // only its outline carries the picture.
  if (!real && cb.detail > 0 && lums) {
    const [base, range] = cbTones(vals, lums);
    const floor = 1 - 0.8 * cb.detail / 100;
    for (let i = 0; i < vals.length; i++)
      if (vals[i] > 0) vals[i] *= floor + (1 - floor) * Math.max(0, Math.min(1, (lums[i] - base) / range));
  }
  for (let i = 0; i < d.length; i += 4) {
    const v = vals[i / 4];
    // The preview shows cloud as white. In the game's texture it's the other way
    // round: dark is cloud and white is open sky (seen in game), so the texture is turned over.
    d[i] = d[i + 1] = d[i + 2] = Math.round((texture ? 1 - v : v) * 255); d[i + 3] = 255;
  }
  x.putImageData(data, 0, 0);
}

/** The picture the cloud's normal map is made from: how high the cloud stands at
 *  each spot. Without the picture's shading a cloud is a flat slab - only its
 *  outline catches the light, and the inside is one even colour. With it, the
 *  lighter parts of the picture stand higher than the darker ones, so the faces,
 *  folds and blocks painted inside a cloud are lit as shapes. Written the way the
 *  texture is (dark = high), for the app to turn into a normal map. */
function cbRelief(cv, vals, lums, w, h, puff) {
  const f = puff ? cb.fluff / 100 : 0;
  cv.width = w; cv.height = h;
  const x = cv.getContext("2d"), data = x.createImageData(w, h), d = data.data;
  const [base, range, n] = cbTones(vals, lums);
  for (let i = 0; i < vals.length; i++) {
    const shade = cb.shade && n > 50 ? Math.max(0, Math.min(1, (lums[i] - base) / range)) : 1;
    let height = vals[i] * (0.4 + 0.6 * shade);
    // With fluff, part of the height is the cloud's own swell, so even a cloud
    // painted in one flat colour is lit as a rounded shape and not a slab.
    if (puff) height = height * (1 - 0.6 * f) + vals[i] * puff[i] * 0.6 * f;
    const o = i * 4;
    d[o] = d[o + 1] = d[o + 2] = Math.round((1 - height) * 255); d[o + 3] = 255;
  }
  x.putImageData(data, 0, 0);
}

/** Realistic: the cloud and its shading made the way real cloud packs are. Measured
 *  from packs that look right in game: the cloud itself is mid-grey - never solid -
 *  with soft tones inside, and the shading is strong and mostly broad, one slope
 *  across each whole cloud, with only a little fine grain on top. Cut-out clouds
 *  are solid with fine edge shading instead, and that is what reads as flat or
 *  2D in the sky. Changes vals (how much cloud) in place and, when given, draws the
 *  height picture for the normal map (dark = high, as cbRelief does). */
/** The base archive's own cloud texture, as thickness (0 = sky, 1 = solid), for filling the
 *  picture's cloud shapes with real cloud detail. Kept until another archive is picked. */
async function cbLoadMaterial() {
  if (!cb.base || (cb.mat && cb.mat.base === cb.base)) return cb.mat;
  const res = await Host.raw({ op: "cbuild.material", base: cb.base });
  if (!res || !res.ok || !res.found) { cb.mat = { base: cb.base, w: 0, h: 0, d: null }; return cb.mat; }
  const img = new Image();
  await new Promise((ok) => { img.onload = ok; img.onerror = ok; img.src = res.image; });
  const cv = document.createElement("canvas");
  cv.width = img.naturalWidth; cv.height = img.naturalHeight;
  const x = cv.getContext("2d", { willReadFrequently: true });
  x.drawImage(img, 0, 0);
  const px = x.getImageData(0, 0, cv.width, cv.height).data;
  const d = new Float32Array(cv.width * cv.height);
  // In a cloud texture dark is cloud and white is open sky.
  for (let i = 0; i < d.length; i++) d[i] = 1 - px[i * 4] / 255;
  cb.mat = { base: cb.base, w: cv.width, h: cv.height, d };
  return cb.mat;
}

/** The base archive's cloud texture laid over this one at the same place in the sky (the same
 *  share of the width and height, so its detail keeps its own size), as thickness. */
function cbMatSample(mat, w, h) {
  const out = new Float32Array(w * h);
  if (!mat || !mat.d) return null;
  for (let y = 0; y < h; y++) {
    const my = Math.min(mat.h - 1, Math.floor(y / h * mat.h)) * mat.w;
    for (let x = 0; x < w; x++) out[y * w + x] = mat.d[my + Math.min(mat.w - 1, Math.floor(x / w * mat.w))];
  }
  return out;
}

function cbReal(vals, lums, w, h, reliefCv, mat) {
  const s = w / 2048;
  // Real cloud material (when there is one): the base archive's own cloud texture at this size.
  // Its lumps and wisps, not the photo's baked-in light, give the inside of each cloud its detail.
  const m = mat ? cbMatSample(mat, w, h) : null;
  const mSoft = m ? cbBlur(m, w, h, Math.max(1, Math.round(3 * s))) : null;
  const mBroad = m ? cbBlur(m, w, h, Math.max(2, Math.round(12 * s))) : null;
  // Holes inside a cloud filled in: a photo's shaded undersides are blue-grey, close enough to
  // the sky to be taken for it, and the cloud comes out full of gaps that show as flat patches of
  // sky in game. Where a spot is mostly surrounded by cloud it's cloud; the outer edges don't grow.
  const around = cbBlur(vals, w, h, Math.max(2, Math.round(16 * s)));
  for (let i = 0; i < vals.length; i++) {
    let f = Math.max(0, Math.min(1, (around[i] - 0.55) / 0.25));
    f = f * f * (3 - 2 * f);
    if (f > vals[i]) vals[i] = f;
  }
  const [base, range, n] = cbTones(vals, lums);
  const shade = new Float32Array(vals.length);
  for (let i = 0; i < vals.length; i++) shade[i] = n > 50 ? Math.max(0, Math.min(1, (lums[i] - base) / range)) : 1;
  if (reliefCv) {
    // The picture's own light and dark inside the clouds, for a little of the shading.
    const pic = new Float32Array(vals.length);
    for (let i = 0; i < vals.length; i++) pic[i] = vals[i] * (0.4 + 0.6 * shade[i]);
    // Good packs' shading is smooth and rounded - one swell per puff, almost no fine grain
    // (fine grain shows in game as crumpled paper), so everything here is blurred well.
    const wide = cbBlur(vals, w, h, Math.max(2, Math.round(26 * s)));
    const mid = cbBlur(pic, w, h, Math.max(2, Math.round(9 * s)));
    reliefCv.width = w; reliefCv.height = h;
    const x = reliefCv.getContext("2d"), data = x.createImageData(w, h), d = data.data;
    for (let i = 0; i < vals.length; i++) {
      // With real material: each cloud's broad swell from its shape, its bumps from the real texture.
      const height = Math.max(0, Math.min(1, m
        ? 0.62 * wide[i] + 0.18 * mid[i] + 0.20 * vals[i] * mBroad[i]
        : 0.72 * wide[i] + 0.28 * mid[i]));
      const o = i * 4;
      d[o] = d[o + 1] = d[o + 2] = Math.round((1 - height) * 255); d[o + 3] = 255;
    }
    x.putImageData(data, 0, 0);
  }
  // How thick: by how deep into the cloud a spot is, the way real cloud textures are - thin at
  // the ragged edge and building steadily to a dense core (measured from real packs: about a third
  // thick at the edge, three-quarters in the core). An even thickness right across a cloud is a
  // slab, and a slab looks flat in game however it's lit. A little of the picture's own light and
  // dark goes on top, so its shapes inside a cloud still show.
  // Measured from cloud packs that look right in game (see "Cloud check"): a soft, see-through
  // rim (about a quarter thick where a cloud starts) building slowly to a dense core (about
  // four-fifths) - a wider range than a cut-out cloud ever has, which is what reads as depth.
  const deep = cbBlur(vals, w, h, Math.max(2, Math.round(28 * s)));
  for (let i = 0; i < vals.length; i++) {
    const core = Math.max(0, Math.min(1, (deep[i] - 0.25) / 0.7));
    if (m) {
      // The real texture's own ups and downs inside the cloud, and towards the edge its wisps: where
      // the real clouds thin out, so does this one, so the edge comes out ragged the way theirs is.
      const lumps = (mSoft[i] - mBroad[i]) * 0.3;
      const edge = 0.6 + 0.4 * Math.max(core, Math.min(1, mSoft[i] / 0.45));
      // The real clouds' broad shapes shade the core too, so it's rounded puffs and not one flat slab.
      const puffs = 0.72 + 0.28 * Math.min(1, mBroad[i] / 0.6);
      vals[i] *= Math.max(0, Math.min(0.86, (0.15 + 0.65 * core * puffs + lumps) * edge));
    } else {
      vals[i] *= Math.min(0.86, 0.15 + 0.65 * core + 0.08 * (shade[i] - 0.5));
    }
  }
}

/** Fluff, 0-1. A cut-out cloud has a clean hard outline and a flat top, which is
 *  what makes it look like a print on the sky. Here the outline is feathered
 *  (the cloud thins out towards its edge), the edge is broken into uneven
 *  billows, and the swell of each cloud - how far inside it a spot is, with
 *  small bumps on top - is given back for the shading. Changes vals in place. */
function cbFluff(vals, w, h, f) {
  const s = w / 2048;
  const near = cbBlur(vals, w, h, Math.max(1, Math.round(6 * f * s)));
  const wide = cbBlur(vals, w, h, Math.max(2, Math.round(20 * s)));
  const big = cbNoise(w, h, 56 * s, 7), small = cbNoise(w, h, 16 * s, 19);
  const puff = new Float32Array(vals.length);
  for (let i = 0; i < vals.length; i++) {
    const n = big[i] * 0.65 + small[i] * 0.35;
    // Where the cloud ends: further in or out from spot to spot, so the edge billows.
    const lo = 0.3 + (n - 0.5) * 0.5 * f, hi = lo + 0.25 + 0.3 * f;
    let k = Math.max(0, Math.min(1, (near[i] - lo) / (hi - lo)));
    k = k * k * (3 - 2 * k);
    vals[i] *= 1 - f + f * k;
    let m = Math.max(0, Math.min(1, (wide[i] - 0.45) / 0.55));
    m = m * m * (3 - 2 * m);
    puff[i] = m * (0.7 + 0.3 * small[i]);
  }
  return puff;
}

/** A soft blur of a grid of numbers (three passes of a moving average, which is
 *  near enough a Gaussian). Wraps round left to right, as the sky does. */
function cbBlur(src, w, h, r) {
  let a = new Float32Array(src), b = new Float32Array(src.length);
  const n = 2 * r + 1;
  for (let pass = 0; pass < 3; pass++) {
    for (let y = 0; y < h; y++) {
      const o = y * w;
      let sum = 0;
      for (let k = -r; k <= r; k++) sum += a[o + ((k % w) + w) % w];
      for (let x = 0; x < w; x++) {
        b[o + x] = sum / n;
        sum += a[o + (x + r + 1) % w] - a[o + ((x - r) % w + w) % w];
      }
    }
    for (let x = 0; x < w; x++) {
      let sum = 0;
      for (let k = -r; k <= r; k++) sum += b[Math.max(0, Math.min(h - 1, k)) * w + x];
      for (let y = 0; y < h; y++) {
        a[y * w + x] = sum / n;
        sum += b[Math.min(h - 1, y + r + 1) * w + x] - b[Math.max(0, y - r) * w + x];
      }
    }
  }
  return a;
}

/** Smooth random blotches, 0-1, about `cell` pixels across; the same every time
 *  for the same seed (so the preview is what gets built), and it meets itself
 *  left to right. */
function cbNoise(w, h, cell, seed) {
  const gw = Math.max(2, Math.round(w / cell)), gh = Math.max(2, Math.ceil(h / cell) + 1);
  const g = new Float32Array(gw * gh);
  let t = seed * 2654435761 >>> 0;
  for (let i = 0; i < g.length; i++) { t = (Math.imul(t, 1664525) + 1013904223) >>> 0; g[i] = t / 4294967296; }
  const out = new Float32Array(w * h);
  for (let y = 0; y < h; y++) {
    const fy = y / h * (gh - 1), y0 = Math.min(gh - 2, Math.floor(fy));
    let ty = fy - y0; ty = ty * ty * (3 - 2 * ty);
    for (let x = 0; x < w; x++) {
      const fx = x / w * gw, x0 = Math.floor(fx) % gw, x1 = (x0 + 1) % gw;
      let tx = fx - Math.floor(fx); tx = tx * tx * (3 - 2 * tx);
      const top = g[y0 * gw + x0] * (1 - tx) + g[y0 * gw + x1] * tx, bot = g[(y0 + 1) * gw + x0] * (1 - tx) + g[(y0 + 1) * gw + x1] * tx;
      out[y * w + x] = top * (1 - ty) + bot * ty;
    }
  }
  return out;
}

/** The light and dark of the clouds only (what the sky does doesn't matter),
 *  for stretching to the full range: [darkest, range, how many spots were looked at]. */
function cbTones(vals, lums) {
  const hist = new Uint32Array(256);
  let n = 0;
  for (let i = 0; i < vals.length; i += 7) if (vals[i] > 0.5) { hist[Math.min(255, Math.round(lums[i] * 255))]++; n++; }
  let lo = 0, hi = 255, seen = 0;
  for (let b = 0; b < 256; b++) { seen += hist[b]; if (seen >= n * 0.04) { lo = b; break; } }
  seen = 0;
  for (let b = 255; b >= 0; b--) { seen += hist[b]; if (seen >= n * 0.04) { hi = b; break; } }
  return [lo / 255, Math.max(8, hi - lo) / 255, n];
}

/** The clear sky's whiteness at each height of a photo. A sky is one colour
 *  across at any height and changes smoothly going down; clouds stand out of it
 *  by being whiter (more of all three of red, green and blue). Each row's sky
 *  is taken as its least-white fifth, then smoothed up and down. */
function cbSkyLine(d, w, h) {
  const base = new Float32Array(h);
  const step = Math.max(1, Math.floor(w / 256)), row = [];
  for (let y = 0; y < h; y++) {
    row.length = 0;
    for (let x = 0; x < w; x += step) { const i = (y * w + x) * 4; row.push(Math.min(d[i], d[i + 1], d[i + 2])); }
    row.sort((a, b) => a - b);
    base[y] = row[Math.floor(row.length * 0.2)];
  }
  const out = new Float32Array(h), r = Math.max(2, Math.round(h * 0.06));
  for (let y = 0; y < h; y++) {
    let sum = 0, n = 0;
    for (let k = Math.max(0, y - r); k <= Math.min(h - 1, y + r); k++) { sum += base[k]; n++; }
    out[y] = sum / n;
  }
  return out;
}

/** How dark the sky of a photo is (its darkest twentieth, 0-255), when it's a dark
 *  sky - night or deep dusk; null for a daytime picture. */
function cbDarkSky(d, w, h) {
  const all = [], step = Math.max(1, Math.floor(w * h / 20000));
  for (let i = 0; i < w * h; i += step) { const o = i * 4; all.push(0.2126 * d[o] + 0.7152 * d[o + 1] + 0.0722 * d[o + 2]); }
  all.sort((a, b) => a - b);
  const level = all[Math.floor(all.length * 0.05)];
  return level < 45 ? level : null;
}

/** A blue sky's blueness (blue minus red) at each height of a photo, or null
 *  when the picture's sky isn't blue. Each row's sky is taken from its bluest
 *  part, smoothed up and down, and never far below the bluest of the whole
 *  picture - a row that is all cloud has no sky of its own to go by. */
function cbBlueLine(d, w, h) {
  const step = Math.max(1, Math.floor(w / 256)), row = [], all = [];
  const base = new Float32Array(h);
  for (let y = 0; y < h; y++) {
    row.length = 0;
    for (let x = 0; x < w; x += step) { const i = (y * w + x) * 4; row.push(d[i + 2] - d[i]); }
    row.sort((a, b) => a - b);
    base[y] = row[Math.floor(row.length * 0.85)];
    if (y % 4 === 0) for (let k = 0; k < row.length; k += 4) all.push(row[k]);
  }
  all.sort((a, b) => a - b);
  const top = all[Math.floor(all.length * 0.95)];
  if (!(top > 40)) return null;
  const out = new Float32Array(h), r = Math.max(2, Math.round(h * 0.06));
  for (let y = 0; y < h; y++) {
    let sum = 0, n = 0;
    for (let k = Math.max(0, y - r); k <= Math.min(h - 1, y + r); k++) { sum += base[k]; n++; }
    out[y] = Math.max(sum / n, 0.7 * top);
  }
  return out;
}

/** From "Sky from a photo": the same photo, cut at its horizon, read as a sky. */
function cbFromPhoto(img, name, horizon) {
  cb.img = img; cb.file = name || "sky photo";
  cb.name = (name || "Sky photo").replace(/\.[^.]+$/, "").slice(0, 34) + " clouds";
  cb.photo = true; cb.white = false; cb.invert = false;
  cb.crop = Math.max(0.2, Math.min(1, horizon || 1));
  cb.cut = 10; cb.full = 55; cb.soft = 2; cb.fit = "fill";
  if (cb.look === "real") cbLook("real");
  cb.made = null;
  show("cloudbuild");
}

/** A hazy photo: under a pale, whitish sky almost everything has lost the sky's blue, so the
 *  photo mode takes the whole picture for cloud and it comes out one big slab. When that
 *  happens, only what's really white counts as cloud instead, at the cut that leaves about
 *  half the picture as cloud - the setting that picked out a mackerel sky's ripples. Returns
 *  true when it changed the settings. */
function cbAutoHaze() {
  if (!cb.img || !cb.photo || cb.look === "flat") return false;
  const iw = cb.img.naturalWidth, ih = Math.max(8, Math.round(cb.img.naturalHeight * cb.crop));
  const w = 256, h = Math.max(16, Math.round(256 * ih / iw));
  const cv = document.createElement("canvas"); cv.width = w; cv.height = h;
  const x = cv.getContext("2d", { willReadFrequently: true });
  x.drawImage(cb.img, 0, 0, iw, ih, 0, 0, w, h);
  const d = x.getImageData(0, 0, w, h).data;
  const cover = (vals) => { let n = 0; for (const v of vals) if (v > 0.5) n++; return n / vals.length; };
  if (cover(cbCloudness(d, w, h, null)) < 0.72) return false;
  const keep = { photo: cb.photo, white: cb.white, cut: cb.cut, full: cb.full };
  cb.photo = false; cb.white = true;
  let best = null;
  for (let cut = 30; cut <= 92; cut += 2) {
    cb.cut = cut; cb.full = Math.min(99, cut + 24);
    const c = cover(cbCloudness(d, w, h, null));
    if (!best || Math.abs(c - 0.45) < Math.abs(best.c - 0.45)) best = { cut, c };
  }
  if (!best || best.c < 0.15) { Object.assign(cb, keep); return false; }
  cb.cut = best.cut; cb.full = Math.min(99, best.cut + 24);
  return true;
}

function cbLoad(file) {
  if (!file || !/^image\//.test(file.type)) { toast("That isn't a picture — use a JPG, PNG or WebP.", true); return; }
  const img = new Image();
  img.onload = () => {
    cb.img = img; cb.file = file.name || "pasted picture"; cb.crop = 1;
    // Each new picture starts from the chosen look's settings, so it comes out right before anything is touched.
    cbLook(cb.look);
    if (cbAutoHaze()) toast(`A hazy sky: almost all of it reads as cloud, so only what's really white is taken as cloud (from ${cb.cut}%). Check the preview.`);
    if (file.name && cb.name === "My cloud") cb.name = file.name.replace(/\.[^.]+$/, "").slice(0, 40) || "My cloud";
    cb.made = null;
    cbRender();
  };
  img.onerror = () => toast("Couldn't read that picture.", true);
  img.src = URL.createObjectURL(file);
}

document.addEventListener("paste", (ev) => {
  if (current !== "cloudbuild") return;
  const item = [...(ev.clipboardData ? ev.clipboardData.items : [])].find((i) => i.type.startsWith("image/"));
  if (item) { ev.preventDefault(); cbLoad(item.getAsFile()); }
});

async function cbLibrary() {
  const res = await Host.raw({ op: "crpf.library" });
  cb.library = (res && res.archives) || [];
  if (!cb.library.some((a) => a.path === cb.base)) cb.base = cb.library.length ? cb.library[0].path : "";
  cbRender();
  if (cb.look === "real" && cb.useMat && cb.base) { await cbLoadMaterial(); cbRender(); }
}

async function cbAddBase() {
  const pick = await request({ op: "host.openDialog", filter: "rpf", title: "Pick a cloud archive to build on (usually clouds.rpf)" });
  if (!pick || pick.cancelled) return;
  const kept = await request({ op: "crpf.keep", path: pick.path });
  if (!kept) return;
  cb.base = kept.path; store.set("cbuild.base", cb.base);
  await cbLibrary();
}

async function cbMake() {
  if (cb.busy || !cb.img) return;
  if (cb.look === "photo") return pcMake();
  const name = cb.name.trim();
  if (!name) { toast("Give the cloud a name first.", true); return; }
  if (!cb.base) { toast("Add a cloud archive to build on first — the picture goes onto that cloud's shape.", true); return; }
  const [w, h] = cb.size.split("x").map(Number);
  cb.busy = "Building the cloud…"; cbRender();
  if (cb.look === "real" && cb.useMat) await cbLoadMaterial();
  await new Promise((r) => setTimeout(r, 30));   // let "Building…" show before the big canvas work
  const cv = document.createElement("canvas"), reliefCv = document.createElement("canvas");
  cbDraw(cv, w, h, cb.mirror, true, reliefCv);
  const res = await request({ op: "cbuild.make", base: cb.base, name, image: cv.toDataURL("image/png"), reliefImage: reliefCv.toDataURL("image/png"), width: w, height: h, relief: cb.look === "real" ? 1100 : cb.relief, dds: cb.dds, square: cb.square, fine: cb.look !== "real" && cb.detail > 0 });
  cb.busy = "";
  if (res) { cb.made = res; toast(`Built “${fileName(res.path).replace(/\.rpf$/i, "")}” and saved it to your clouds.`); }
  cbRender();
}

/** Straight to "Clouds from an archive" with the new cloud open, ready to go into a pack. */
async function cbUse() {
  show("cloudrpf");
  await crLibrary();
  await crOpen(cb.made.path);
}

function cbRender() {
  if (!cb.root) return;
  const keepScroll = cb.root.firstChild ? cb.root.firstChild.scrollTop : 0;
  const file = h("input", { type: "file", accept: "image/*", style: { display: "none" }, onchange: (ev) => cbLoad(ev.target.files[0]) });
  const drop = h("div.phdrop.cbdrop" + (cb.img ? ".has" : ""), {
    onclick: () => { if (!cb.img) file.click(); },
    ondragover: (ev) => { ev.preventDefault(); drop.classList.add("over"); },
    ondragleave: () => drop.classList.remove("over"),
    ondrop: (ev) => { ev.preventDefault(); drop.classList.remove("over"); cbLoad(ev.dataTransfer.files[0]); },
  });
  let preview = null;
  if (cb.img) {
    const [w, h0] = cb.size.split("x").map(Number);
    preview = h("canvas.cbprev");
    if (cb.look === "photo") pcPreview(preview, 720);
    else cbDraw(preview, 720, Math.round((720 * h0) / w));
    drop.append(preview);
  } else {
    drop.append(h("div.phempty", {}, h("b", { text: "Drop a picture here" }), h("span", { text: "or click to pick one · Ctrl+V pastes" })));
  }
  const redraw = () => { if (preview) { const [w, h0] = cb.size.split("x").map(Number); if (cb.look === "photo") pcPreview(preview, 720); else cbDraw(preview, 720, Math.round((720 * h0) / w)); } };
  const slider = (label, hint, key, min, max, step, show, save) => {
    const out = h("b", { text: show(cb[key]) });
    return h("label.cxq", { title: hint }, h("span", {}, label, out),
      h("input", { type: "range", min: String(min), max: String(max), step: String(step), value: cb[key],
        oninput: (ev) => { cb[key] = +ev.target.value; out.textContent = show(cb[key]); if (save) store.set(save, cb[key]); redraw(); } }));
  };
  const nameIn = h("input.field", { value: cb.name, maxlength: "40", spellcheck: "false", placeholder: "Cloud name", oninput: (ev) => { cb.name = ev.target.value; } });
  const made = cb.made, real = cb.look === "real", photo = cb.look === "photo";
  if (photo && cb.picBases == null && !cb.picAsking) { cb.picAsking = true; pcBases().then(() => { cb.picAsking = false; cbRender(); }); }

  cb.root.replaceChildren(h("div.pk", {},
    h("div.pkhead", {},
      h("h2", { text: "Cloud builder" }),
      h("p", { text: "Make your own cloud from a picture. What's bright in the picture becomes cloud, what's dark becomes empty sky. The tool turns it into the two textures a cloud needs, in the right size and format, and saves it as a new cloud archive — no OpenIV or DDS tools needed." })),
    h("div.pkcard", {},
      file, drop,
      cb.img ? h("div.phrow", {},
        h("span.phname", { text: cb.file + (photo ? " — the clouds as they'll sit on the horizon, in their own colours" : " — shown as the cloud will be: white is cloud") }),
        h("button.btn.phsmall", { text: "Change picture", onclick: () => file.click() })) : h("small.optnote", { text: "Works best with a picture that has clear shapes on a dark background — a logo, some text, a photo of clouds. A see-through PNG counts as dark where it's see-through." }),
      cb.img ? h("div.cbctl", {},
        h("div.genseg", {}, h("small", { text: "Look" }),
          h("div.seg2", {}, CB_LOOKS.map(([id, text, hint]) => h("button" + (cb.look === id ? ".on" : ""), { text, title: hint,
            onclick: () => { if (cb.look === id) return; cbLook(id); cbRender(); toast(id === "real" ? "Realistic: the clouds are made soft and solid, shaded like the game's own. Check the preview, then build." : id === "photo" ? "Photo clouds: the photo's clouds go round the horizon exactly as photographed. Pick a picture layer below, then build." : "Flat 2D: the picture goes on the sky as a clean flat shape. All the sliders are yours."); } })))),
        h("small.optnote", { text: photo
          ? "Photo clouds keep your photo's clouds exactly as they look — colours, light and shadow — on a ring round the horizon, the way the most photo-like cloud packs do it. The game doesn't light them, so they look the same at every time of day — and under a bright pack sky the game's exposure darkens them, so coloured clouds can come out muddy or brown. White clouds from a photo with clouds near its horizon work best."
          : cb.look === "real"
          ? "Realistic is set up for you — the clouds are given the soft body and broad shading real cloud packs have. You can build straight away; the sliders below are only for fine-tuning."
          : "Flat 2D keeps the picture as a clean, flat shape on the sky — good for logos, lettering and cartoon clouds." }),
        slider("Empty sky below", "Anything darker than this becomes empty sky. Raise it to clean up a grey background.", "cut", 0, 98, 1, (v) => v + "%"),
        slider("Solid cloud above", "Anything brighter than this is full cloud. Lower it for a thicker, whiter cloud.", "full", 20, 100, 1, (v) => v + "%"),
        real || photo ? null : slider("Soften", "Blurs the picture so the cloud has soft edges", "soft", 0, 24, 1, (v) => (v ? v + " px" : "off")),
        cb.join ? slider("Edge blend", "How far in from each side the picture is blended to hide the join where its left and right edges meet in the sky. Wider = smoother, but more of the picture's sides is replaced.", "blend", 6, 40, 1, (v) => v + "%", "cbuild.blend") : null,
        photo ? null : slider(real ? "Softness" : "Fluff", "Makes clouds soft and billowy instead of cut out: their edges thin away and break into uneven puffs, and each cloud is shaded as a rounded swell. 0 = clean, exact edges (best for blocky clouds and small lettering). Higher is softer - fine features inside the picture soften with it.", "fluff", 0, 100, 5, (v) => (v ? v + "%" : "off"), "cbuild.fluff"),
        real || photo ? null : slider("Detail", "How much of what's painted inside the clouds is kept: a face, lettering, folds. The light parts of the picture become thick cloud and the dark parts thin, and the shading is made at full size. 0 = clouds are one even thickness. For a picture with fine features, also keep Soften low.", "detail", 0, 100, 5, (v) => (v ? v + "%" : "off"), "cbuild.detail"),
        photo ? null : slider("Clear sky overhead", "The top of the picture lands straight above you, where clouds get pulled into long streaks. This much of the top is faded to open sky. 0 = use the whole picture.", "top", 0, 50, 1, (v) => (v ? v + "%" : "off"), "cbuild.top"),
        real || photo ? null : slider("Shape in the light", "How much the picture's shapes catch the light (the normal map). 0 = flat.", "relief", 0, 100, 5, (v) => (v ? v + "%" : "flat"), "cbuild.relief")) : null,
      cb.img ? h("div.cbopts", {},
        photo ? null : h("div.genseg", {}, h("small", { text: "Picture" }),
          h("div.seg2", {}, CB_FITS.map(([id, text, hint]) => h("button" + (cb.fit === id ? ".on" : ""), { text, title: hint, onclick: () => { cb.fit = id; store.set("cbuild.fit", id); cbRender(); } })))),
        h("label.check", { title: "For a dark drawing on a light background" },
          h("input", { type: "checkbox", checked: cb.invert, onchange: (ev) => { cb.invert = ev.target.checked; redraw(); } }), "Dark parts are the cloud"),
        real && !photo ? h("label.check", { title: "Recommended. Your picture gives the clouds' shapes - where they are and their outlines - and the real cloud texture of the archive below (the one it's built on) fills them: its lumps, wisps and shading. A photo's own light and shade are baked in and look flat in game; a real cloud texture is made to be lit by the game. Pick a real cloud archive below (like Real cumulus) for the best result." },
          h("input", { type: "checkbox", checked: cb.useMat, onchange: async (ev) => { cb.useMat = ev.target.checked; store.set("cbuild.useMat", cb.useMat); if (cb.useMat) await cbLoadMaterial(); cbRender(); } }),
          "Fill with real cloud detail from the archive it's built on") : null,
        h("label.check", { title: "Clouds are seen from underneath, which mirrors the picture. On: the texture is flipped so text and logos read the right way in the sky. The preview always shows how it will look." },
          h("input", { type: "checkbox", checked: cb.mirror, onchange: (ev) => { cb.mirror = ev.target.checked; store.set("cbuild.mirror", cb.mirror); } }), "Reads the right way from the ground"),
        real || photo ? null : h("label.check", { title: "The sky is a dome, and it bends a flat picture: squashed near the horizon, pulled tall higher up. On: the picture is laid on so its shapes stay true - a square cloud looks square. The picture then sits from the horizon up to about 40 degrees, with open sky above it. The dome repeats the picture four times round the sky either way." },
          h("input", { type: "checkbox", checked: cb.square, onchange: (ev) => { cb.square = ev.target.checked; store.set("cbuild.square", cb.square); } }), "Keep shapes true on the dome (flat, 2D look)"),
        h("label.check", { title: "The cloud goes all the way round the sky, so the picture's left and right edges meet. On: they're blended into each other so there's no straight line where they join." },
          h("input", { type: "checkbox", checked: cb.join, onchange: (ev) => { cb.join = ev.target.checked; store.set("cbuild.join", cb.join); cbRender(); } }), "Join the left and right edges (no seam)"),
        real || photo ? null : h("label.check", { title: "On: the lighter and darker parts painted inside the clouds become shape in the light (the brighter a part, the higher it stands), so a cloud shows its faces and folds. Off: every cloud is a flat slab and only its outline catches the light. How strong it is: the Shape in the light slider." },
          h("input", { type: "checkbox", checked: cb.shade, onchange: (ev) => { cb.shade = ev.target.checked; store.set("cbuild.shade", cb.shade); } }), "Shape the clouds from the picture's light and shade"),
        h("label.check", { title: "For a photo of a real sky. The clouds are picked out from the sky behind them, whatever colour the sky is at each height — use this for sunsets and blue skies with soft clouds." },
          h("input", { type: "checkbox", checked: cb.photo, onchange: (ev) => { cb.photo = ev.target.checked; if (cb.photo) { cb.white = false; cb.cut = 10; cb.full = 55; } else { cb.cut = 10; cb.full = 90; } cbRender(); } }), "Photo of a real sky — pick out its clouds"),
        h("label.check", { title: "For a picture with a blue or coloured sky: the sky is bright too, so only what's really white is taken as cloud. Then raise “Empty sky below” until the sky goes black." },
          h("input", { type: "checkbox", checked: cb.white, onchange: (ev) => { cb.white = ev.target.checked; if (cb.white) cb.photo = false; if (cb.white && cb.cut < 60) cb.cut = 88; if (cb.white && cb.full < cb.cut + 4) cb.full = 97; cbRender(); } }), "Coloured sky in the picture — only white is cloud")) : null),
    h("div.pkcard", {},
      h("label.npfield", {}, h("span", { text: "Cloud name" }), nameIn),
      photo ? pcBaseCard() : null,
      photo ? null : h("div.npfield", {}, h("span", { text: "Texture size" }),
        h("div.nptypes", {}, CB_SIZES.map(([id, title, text]) =>
          h("button.nptype" + (cb.size === id ? ".on" : ""), { onclick: () => { cb.size = id; store.set("cbuild.size", id); cbRender(); } },
            h("b", { text: title }), h("span", { text }))))),
      photo ? null : h("div.npfield", {}, h("div.crhead", {}, h("span", { text: "Build it on this cloud" }),
          h("button.linkbtn", { text: "Add an archive…", onclick: cbAddBase })),
        cb.library.length ? h("div.crlib", {}, cb.library.map((a) => h("button.nptype" + (a.path === cb.base ? ".on" : ""), { title: a.path, onclick: async () => { cb.base = a.path; store.set("cbuild.base", a.path); cbRender(); if (cb.look === "real" && cb.useMat) { await cbLoadMaterial(); cbRender(); } } },
          h("b", { text: a.name.split(" - ")[0] }), h("span", { text: a.clouds }))))
          : h("small.optnote", { text: "No saved clouds yet. A cloud needs a shape to sit on, which comes from an existing cloud archive (a clouds.rpf from any pack) — add one and your picture is put onto it." })),
      photo ? null : h("label.check", { title: "The two textures as .dds files as well, in a folder beside the new archive — for use in other tools" },
        h("input", { type: "checkbox", checked: cb.dds, onchange: (ev) => { cb.dds = ev.target.checked; store.set("cbuild.dds", cb.dds); } }),
        "Also save the textures as .dds files")),
    h("div.pkfoot", {},
      h("small", { text: cb.busy || (quotaText("image") ? quotaText("image") + " · " : "") + (photo ? "Puts a see-through picture of your photo's clouds into the picture layer, at the size and format it has." : "Makes a DXT1 cloud texture and a BC5 normal map at half its size, one mip level each — the layout cloud packs use.") }),
      h("button.btn.pink.big", { onclick: cbMake, disabled: !!cb.busy || !cb.img }, icon(""), cb.busy ? "Working…" : "Build cloud")),
    made ? h("div.pkcard.npdone", {},
      h("div", {}, "Built: ", h("b", { text: fileName(made.path) })),
      h("small.optnote", { text: made.photo ? `Photo picture ${made.width} × ${made.height} ${made.format} in ${made.model}` + (made.with ? ` · added to ${fileName(made.with)}` : "") : `${made.picture} ${made.width} × ${made.height} DXT1` + (made.normal ? ` · ${made.normal} ${made.width / 2} × ${made.height / 2} BC5` : "") + ` · in ${made.ytd}` }),
      h("div.pkbtns", {},
        h("button.btn.pink", { text: "Put it in a pack", onclick: cbUse }),
        h("button.btn", { text: "Open folder", onclick: () => request({ op: "host.openFolder", path: made.dds || made.path.replace(/[\\/][^\\/]+$/, "") }) }))) : null));
  cb.root.firstChild.scrollTop = keepScroll;
}

defineView("cloudbuild", {
  enter(root) { cb.root = root; cbRender(); cbLibrary(); },
  toolbar() { return []; },
});
