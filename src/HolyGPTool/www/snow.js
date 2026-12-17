"use strict";
/* Snow: adds falling snow to the pack the open timecycle belongs to, in any
 * colour. The app does the work (Snow.cs): the pack's look becomes the
 * SNOWLIGHT weather's timecycle (w_snowlight.xml), the weather list is set to
 * that one snowing weather, and the snow files get the chosen colour, opacity
 * and flake size. The starting files are the game's own, read from GTA V. */

const sn = {
  rgb: store.get("snow.rgb", [1, 1, 1]),
  opacity: store.get("snow.opacity", 70),     // %
  size: store.get("snow.size", 100),          // % of the game's flake
  amount: store.get("snow.amount", 30),       // % : the weather's Snow value
  density: store.get("snow.density", 100),    // % of the game's flakes around you
  fall: store.get("snow.fall", 100),          // % of the game's fall speed
  spin: store.get("snow.spin", 100),          // % of the game's flake spin
  drift: store.get("snow.drift", 100),        // % of the game's sideways wander and wind
  far: store.get("snow.far", 100),            // % of the game's 100 m: how far away flakes still show
  flakes: null,        // snow.flakesInfo reply for a snow pack picked for its snowflakes
  colourable: store.get("snow.colourable", true),   // your picture made white, so the snow colour paints it
  info: null,          // snow.info reply for the open file
  forPath: "",
  busy: false,
};

const SNOW_COLOURS = [
  ["White", [1, 1, 1]], ["Ice blue", [0.55, 0.8, 1]], ["Blue", [0.1, 0.3, 1]], ["Purple", [0.6, 0.25, 1]],
  ["Pink", [1, 0.4, 0.75]], ["Red", [1, 0.12, 0.12]], ["Gold", [1, 0.8, 0.25]], ["Green", [0.3, 1, 0.45]],
];

/** What the open file's pack has now; the sliders start from its snow if it has some. */
async function snowLoad() {
  if (!tc.info || !tc.info.path) { sn.info = null; return; }
  if (sn.forPath === tc.info.path && sn.info) return;
  sn.forPath = tc.info.path;
  const res = await Host.raw({ op: "snow.info", path: tc.info.path });
  sn.info = res && res.ok ? res : null;
  if (sn.info && sn.info.hasFlakes && sn.info.rgb) {
    sn.rgb = sn.info.rgb.map((v) => Math.max(0, Math.min(1, v)));
    if (sn.info.opacity != null) sn.opacity = Math.round(sn.info.opacity * 100);
    if (sn.info.size != null) sn.size = Math.round(sn.info.size * 100);
    if (sn.info.amount != null && sn.info.snowing) sn.amount = Math.round(sn.info.amount * 100);
    if (sn.info.density != null) sn.density = Math.round(sn.info.density * 100);
    if (sn.info.fall != null) sn.fall = Math.round(sn.info.fall * 100);
    if (sn.info.spin != null) sn.spin = Math.round(sn.info.spin * 100);
    if (sn.info.drift != null) sn.drift = Math.round(sn.info.drift * 100);
    if (sn.info.far != null) sn.far = Math.round(sn.info.far * 100);
  }
  renderSnow();
}

async function snowApply() {
  if (!tc.info || sn.busy) return;
  if (tc.info.dirty) {
    if (!(await confirmHost("Save " + fileName(tc.info.path) + " first? Snow is added using the saved file."))) return;
    await tcSave(false);
    if (tc.info.dirty) return;
  }
  let gta = store.get("newpack.gta", "");
  const found = await Host.raw({ op: "pack.findGta", folder: gta || undefined });
  gta = found && found.path ? found.path : ((await Host.raw({ op: "pack.findGta" })) || {}).path || "";
  if (!gta) {
    const pick = await request({ op: "host.folderDialog", title: "Pick your GTA V folder (the one with GTA5.exe in it) — the snow starts from the game's own files" });
    if (!pick || pick.cancelled) return;
    const ok = await request({ op: "pack.findGta", folder: pick.path });
    if (!ok || !ok.path) { toast("That isn't a GTA V folder — it needs GTA5.exe and common.rpf in it.", true); return; }
    gta = ok.path;
  }
  store.set("newpack.gta", gta);
  sn.busy = true; renderSnow();
  const res = await request({ op: "snow.apply", path: tc.info.path, gta, rgb: sn.rgb, opacity: sn.opacity / 100, size: sn.size / 100, amount: sn.amount / 100, density: sn.density / 100, fall: sn.fall / 100, spin: sn.spin / 100, drift: sn.drift / 100, far: sn.far / 100 });
  sn.busy = false;
  if (!res) { renderSnow(); return; }
  sn.info = null; sn.forPath = "";
  const moved = res.timecycle && res.timecycle.toLowerCase() !== tc.info.path.toLowerCase();
  const here = fileName(tc.info.path);
  // The file on disk may have changed (its weather name inside is now SNOWLIGHT): reopen it.
  await tcOpen(moved ? res.timecycle : tc.info.path);
  toast("Snow added to the pack" + (moved ? " — its look now lives in w_snowlight.xml, which is open now; edit this file from here on"
    : res.ownList ? ` — the pack's own weather list now snows and uses ${here}` : "") +
    ". Restart FiveM to see it (copy the pack's citizen folder in first if this isn't FiveM's own).");
}

/** A snow pack's snowflake picture into this pack (Clouds\SnowFlakes.cs): pick the pack's .rpf,
 *  see its flake, then put it in. Only the flake is taken - rain and mist stay the game's. */
async function snowPickFlakes() {
  const pick = await request({ op: "host.openDialog", filter: "rpf", title: "Pick a snow pack (.rpf) with custom snowflakes" });
  if (!pick || pick.cancelled) return;
  const info = await request({ op: "snow.flakesInfo", source: pick.path });
  if (!info) return;
  if (!info.found) { toast("That archive has no snowflake picture in it (no \"snow\" in an fxweather.ytd).", true); return; }
  sn.flakes = { ...info, source: pick.path };
  renderSnow();
}

async function snowUseFlakes() {
  if (!sn.flakes || !sn.info || !sn.info.pack || sn.busy) return;
  const gta = store.get("newpack.gta", "") || undefined;
  sn.busy = true; renderSnow();
  const res = await request({ op: "snow.flakes", source: sn.flakes.source, pack: sn.info.pack, gta });
  sn.busy = false;
  if (res) { toast(`The snowflakes from ${fileName(sn.flakes.source)} are in the pack (${res.width} × ${res.height}). Restart FiveM to see them.`); sn.info.customFlakes = true; sn.flakes = null; }
  renderSnow();
}

/** Your own picture (a logo) as the snowflake: the page reads it (any picture type), the app
 *  takes out a dark background, cleans away specks and trims it to fill the flake. */
function snowPictureFlake() {
  const input = h("input", { type: "file", accept: "image/*", multiple: true, style: { display: "none" } });
  input.onchange = async () => {
    const files = [...input.files].slice(0, 4);
    if (!files.length || !sn.info || !sn.info.pack) return;
    if (input.files.length > 4) toast("Using the first 4 pictures — the game's snowflake grid has four squares.");
    const images = [];
    for (const file of files) {
      const img = new Image();
      img.src = URL.createObjectURL(file);
      try { await img.decode(); } catch { toast("Couldn't read " + file.name + ".", true); return; }
      const cv = document.createElement("canvas"); cv.width = img.naturalWidth; cv.height = img.naturalHeight;
      cv.getContext("2d").drawImage(img, 0, 0);
      images.push(cv.toDataURL("image/png"));
    }
    sn.busy = true; renderSnow();
    const res = await request({ op: "snow.flakesPicture", images, pack: sn.info.pack, gta: store.get("newpack.gta", "") || undefined, colourable: sn.colourable });
    sn.busy = false;
    if (res) {
      sn.info.customFlakes = true; sn.mine = res.picture;
      toast(res.pictures > 1 ? `Your ${res.pictures} pictures are the snowflakes now — each flake falls as one of them${res.colourable ? ", white so the colour above paints them" : ""}. Restart FiveM to see them.`
        : `Your picture is the snowflake now (${res.width} × ${res.height}${res.keyed ? ", dark background taken out" : ""}${res.colourable ? ", white so the colour above paints it" : ""}). Press Update the pack's snow to colour it, then restart FiveM.`);
    }
    renderSnow();
  };
  input.click();
}

/** The pack's snow as a ready-to-share zip: its snowflakes as a mods pack of their own, the
 *  flake settings, and the SNOWLIGHT weather they need. */
async function snowExport() {
  if (!sn.info || !sn.info.pack) return;
  const pick = await request({ op: "host.saveDialog", filter: "zip", path: (store.get("snow.exportDir", "") || "") + "\\" + "holy snow.zip" });
  if (!pick || pick.cancelled) return;
  store.set("snow.exportDir", pick.path.replace(/[\\/][^\\/]+$/, ""));
  const name = fileName(pick.path).replace(/\.zip$/i, "").replace(/[^a-z0-9_]+/gi, "_").toLowerCase() || "holy_snow";
  const res = await request({ op: "snow.export", pack: sn.info.pack, path: pick.path, name });
  if (res) toast(`Exported the snow to ${fileName(res.path)} — the snowflakes, their settings and the snowing weather, with install steps inside.`);
}

/** Snow taken out of the pack: its weather keeps its name and look, it just stops snowing, and its
 *  own snowflake pictures go. Clouds, moon and stars stay. */
async function snowRemove() {
  if (!tc.info || sn.busy) return;
  if (!(await confirmHost("Take the snow out of this pack?\n\nIts weather keeps its name and look - it just stops snowing - and the pack's own snowflake pictures are taken out. Clouds, moon and stars stay as they are. Everything changed is kept in the backups folder."))) return;
  sn.busy = true; renderSnow();
  const res = await request({ op: "snow.remove", path: tc.info.path });
  sn.busy = false;
  if (res) {
    sn.info = null; sn.forPath = ""; sn.mine = null; sn.flakes = null;
    toast(res.weathers || res.flakes ? `Snow taken out${res.weathers ? ` of ${res.weathers} weather${res.weathers === 1 ? "" : "s"}` : ""}${res.flakes ? ", and the custom snowflakes" : ""}. Restart FiveM to see it.`
      : "This pack doesn't snow — nothing to take out.");
    await snowLoad();
  }
  renderSnow();
}

async function snowGameFlakes() {
  if (!sn.info || !sn.info.pack || sn.busy) return;
  const res = await request({ op: "snow.flakesRemove", pack: sn.info.pack });
  if (res) { toast(res.removed ? "The game's own snowflakes are back." : "This pack already uses the game's snowflakes."); sn.info.customFlakes = false; }
  renderSnow();
}

function renderSnow() {
  const box = $("tcSnow");
  if (!box) return;
  if (!tc.info) { box.replaceChildren(); return; }
  const i = sn.info;
  const inPack = !i || i.inPack;
  const sw = h("button.swatch.snsw", { title: "Pick any colour for the snow", style: { background: rgbToHex(sn.rgb) } });
  sw.onclick = (ev) => { ev.stopPropagation(); openPicker(sw, sn.rgb, (next) => { sn.rgb = next.map((v) => Math.max(0, Math.min(1, v))); store.set("snow.rgb", sn.rgb); renderSnow(); }); };
  const slider = (label, key, min, max, step, show, title) => {
    const out = h("b.snval", { text: show(sn[key]) });
    return h("label.snslider", { title },
      h("span.snlabel", {}, h("span", { text: label }), out),
      h("input", { type: "range", min, max, step, value: sn[key],
        oninput: (ev) => { sn[key] = +ev.target.value; store.set("snow." + key, sn[key]); out.textContent = show(sn[key]); } }));
  };
  const section = (title, ...kids) => h("div.snsec", {}, h("div.snhead", { text: title }), ...kids);
  const amountName = (v) => (v <= 20 ? "a few flakes" : v <= 45 ? "light" : v <= 75 ? "steady" : "heavy") + " · " + v + "%";
  const pic = sn.flakes ? sn.flakes.picture : sn.mine;
  const flakeName = sn.flakes ? fileName(sn.flakes.source)
    : sn.mine ? "Your picture" : i && i.customFlakes ? "Custom snowflakes" : "The game's own snowflakes";
  const flakeNote = sn.flakes ? `${sn.flakes.width} × ${sn.flakes.height} — not in the pack yet`
    : i && i.customFlakes ? "In this pack" : "Small white flakes";
  const how = !inPack
    ? "Snow is added to a pack: open a timecycle that's inside one (…\\citizen\\common\\data\\timecycle), or make a pack with New pack."
    : (i && i.ownList
      ? "This pack has its own weather list, so it's kept (its clouds and other settings stay) and its weather becomes the snowing SNOWLIGHT one, using " + fileName(tc.info.path) +
        (i.usedFile && i.usedFile.toLowerCase() !== fileName(tc.info.path).toLowerCase() ? " (it points at " + i.usedFile.toLowerCase() + " now)" : "") + ". "
      : "Falling snow only shows in the game's SNOWLIGHT weather, so this file's look is saved as w_snowlight.xml and the pack's weather list is set to that one snowing weather — it snows whatever weather the server sets. ") +
      "Anything replaced is kept in the backups folder.";

  box.replaceChildren(
    h("div.sidehead", { text: "Snow" }),
    h("div.gen.snbox", {},
      section("Snowflakes",
        h("div.snflake", {},
          h("div.snpic", {}, pic ? h("img", { src: pic, alt: "" }) : h("span", { text: "❄" })),
          h("div.sninfo", {}, h("b", { text: flakeName }), h("small", { text: flakeNote }))),
        h("div.snbtns", {},
          sn.flakes
            ? h("button.btn.pink", { text: sn.busy ? "Putting them in…" : "Use these snowflakes", disabled: sn.busy || !inPack, onclick: snowUseFlakes })
            : h("button.btn", { text: "Use pictures…", title: "Your own logo or picture as the snowflake - or pick 2 to 4 pictures (a heart and a butterfly, say) and the flakes fall as a mix of them. A see-through or dark background works best: it's taken out and each picture is trimmed to fill its flake.", disabled: sn.busy || !inPack, onclick: snowPictureFlake }),
          sn.flakes
            ? h("button.btn", { text: "Cancel", disabled: sn.busy, onclick: () => { sn.flakes = null; renderSnow(); } })
            : h("button.btn", { text: "From a snow pack…", title: "Custom-flake packs (like seraph flakes) change the snowflake picture. Pick one and only its snowflake is put into this pack - rain and mist stay the game's.", disabled: sn.busy || !inPack, onclick: snowPickFlakes }),
          i && i.customFlakes && !sn.flakes ? h("button.btn", { text: "Back to the game's flakes", disabled: sn.busy, onclick: snowGameFlakes }) : null),
        h("label.check.sncheck", { title: "On: your pictures go in white (their light and dark kept), so the colour below paints them any colour. Off: their own colours stay - the colour can then only tint them darker." },
          h("input", { type: "checkbox", checked: sn.colourable, onchange: (ev) => { sn.colourable = ev.target.checked; store.set("snow.colourable", sn.colourable); } }), "Let me colour my pictures")),
      section("Colour and look",
        h("div.snrow", {}, sw, h("div.sncols", {}, SNOW_COLOURS.map(([name, rgb]) =>
          h("button.snchip", { title: name, style: { background: rgbToHex(rgb) },
            onclick: () => { sn.rgb = rgb.slice(); store.set("snow.rgb", sn.rgb); renderSnow(); } })))),
        slider("How solid", "opacity", "10", "100", "5", (v) => v + "%", "How solid each snowflake looks - lower is more see-through"),
        slider("Flake size", "size", "50", "400", "10", (v) => v + "%", "100% is the game's normal snowflake")),
      section("How much snow",
        slider("Snowfall", "amount", "5", "100", "5", amountName, "How hard it snows - the weather's snow amount. The game's own light snow is 30%"),
        slider("Flakes around you", "density", "25", "400", "25", (v) => v + "%", "How many flakes you see around you. Higher packs them closer (thicker snow), lower spreads them out. 100% is the game's"),
        slider("How far you see them", "far", "10", "200", "5", (v) => Math.round(v) + " m", "How far away flakes still show. Far-off flakes are tiny specks that look like dust; lower keeps just the clear flakes near you. The game's is 100 m")),
      section("How it falls",
        slider("Fall speed", "fall", "25", "300", "25", (v) => v + "%", "How fast the flakes fall. 100% is the game's slow drift; lower floats, higher falls like heavy snow"),
        slider("Drift", "drift", "0", "400", "25", (v) => (v ? v + "%" : "straight down"), "How much the flakes wander and get blown about - this also sets the snowing weather's wind. 0 is still air: a slow, straight drop"),
        slider("Spin", "spin", "0", "400", "25", (v) => (v ? v + "%" : "no spin"), "How fast each flake turns as it falls. 100% is the game's; it shows most with logo or shaped flakes. 0 keeps them still")),
      h("button.btn.pink.genroll", { onclick: snowApply, disabled: sn.busy || !inPack },
        h("span", { text: "❄ " }), sn.busy ? "Working…" : i && i.snowing ? "Update the pack's snow" : "Add snow to this pack"),
      i && i.customFlakes ? h("button.btn.snwide", { text: "Export snow…", title: "Save this pack's snow as a zip to share: the snowflakes as a mods pack of their own, how they look and fall, and the snowing weather.", disabled: sn.busy, onclick: snowExport }) : null,
      i && i.snowing ? h("div.snnote", { text: "This pack already snows — change anything above, then update it." }) : null,
      i && (i.snowing || i.customFlakes) ? h("button.btn.snwide.sndanger", { text: "Remove snow from this pack", title: "Stops the pack snowing: its weather keeps its name and look, its snow is switched off and its own snowflake pictures are taken out. Clouds, moon and stars stay.", disabled: sn.busy, onclick: snowRemove }) : null,
      h("details.snhow", {}, h("summary", { text: "How this works" }), h("div", { text: how }))));
}
