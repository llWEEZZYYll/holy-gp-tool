"use strict";
/* Clouds from an archive: a pack's clouds live in an .rpf (clouds.rpf) - the
 * cloud hats and the skydome. Open any such archive, tick the clouds wanted and
 * add them to a pack: they go into the pack's own mods\clouds.rpf, which is made
 * if the pack hasn't got one. The reading and copying is done by the app
 * (CloudRpf.cs) - no OpenIV. */

const cr = {
  source: store.get("crpf.source", ""),
  items: null,              // the archive's files, or null before one is open
  library: [],              // the archives saved to the account: {path, name, clouds, count}
  save: store.get("crpf.save", true),   // archives opened or used are saved to the account
  picked: new Set(),        // entries ticked
  pack: store.get("crpf.pack", ""),
  target: null,             // crpf.target reply for the pack
  light: store.get("crpf.light", true),       // the pack also gets the game's own cloud lighting, so the clouds look solid
  night: store.get("crpf.night", true),       // ...with the clouds kept solid at night (day-and-night packs)
  stars: store.get("crpf.stars", false),      // ...and softer stars
  replace: store.get("crpf.replace", true),   // the pack's clouds become the picked ones only
  busy: "",
  root: null,
};

const crClouds = () => (cr.items || []).filter((i) => i.kind !== "other");

async function crOpen(path) {
  if (!path) {
    const pick = await request({ op: "host.openDialog", filter: "rpf", title: "Open an archive with clouds in it (usually clouds.rpf)" });
    if (!pick || pick.cancelled) return;
    path = pick.path;
    // Saved to the account (if that's switched on), so it's there to pick from next time.
    if (cr.save) path = (await crKeep(path)) || path;
  }
  cr.busy = "Reading the archive…"; crRender();
  const res = await request({ op: "crpf.list", path });
  cr.busy = "";
  if (!res) { crRender(); return; }
  cr.source = res.path; store.set("crpf.source", cr.source);
  cr.items = res.items;
  cr.picked = new Set(crClouds().map((i) => i.entry));
  crRender();
  if (!crClouds().length) toast("No cloud files were found in that archive.", true);
}

/** Saves an archive to the account's clouds; returns where it's kept. */
async function crKeep(path) {
  cr.busy = "Saving the archive to your clouds…"; crRender();
  const kept = await request({ op: "crpf.keep", path });
  cr.busy = "";
  if (!kept) { crRender(); return null; }
  await crLibrary();
  return kept.path;
}

const crSaved = () => cr.library.some((a) => a.path === cr.source);

async function crSaveNow() {
  const path = await crKeep(cr.source);
  if (!path) return;
  cr.source = path; store.set("crpf.source", path);
  crRender();
  toast("Saved to your clouds.");
}

/** Takes an archive out of the saved clouds (it goes to the Recycle Bin). */
async function crForget(a) {
  const name = a.name.split(" - ")[0];
  if (!(await confirmHost(`Remove “${name}” from your saved clouds?\n\nThe archive goes to the Recycle Bin. Packs you've already put these clouds on keep them.`))) return;
  const res = await request({ op: "crpf.forget", path: a.path });
  if (!res) return;
  if (cr.source === a.path) { cr.source = ""; cr.items = null; cr.picked = new Set(); store.set("crpf.source", ""); }
  if (typeof cb !== "undefined" && cb.base === a.path) { cb.base = ""; store.set("cbuild.base", ""); }
  await crLibrary();
  toast(`Removed “${name}” from your saved clouds.`);
}

async function crLibrary() {
  const res = await Host.raw({ op: "crpf.library" });
  cr.library = (res && res.archives) || [];
  cr.libraryFolder = res && res.folder;
  crRender();
}

async function crSetPack(folder) {
  const res = await request({ op: "crpf.target", folder });
  if (!res) return;
  cr.pack = res.pack; store.set("crpf.pack", cr.pack);
  cr.target = res;
  crRender();
}

async function crPickPack() {
  const pick = await request({ op: "host.folderDialog", title: "Pick the pack's folder (the one its citizen folder is in)" });
  if (pick && !pick.cancelled) await crSetPack(pick.path);
}

/** FiveM's own folders: the pack that's in use right now. */
async function crUseFiveM() {
  const res = await request({ op: "host.fivemMods" });
  if (res) await crSetPack(res.folder);
}

async function crTake() {
  if (cr.busy || !cr.target || !cr.picked.size) return;
  const n = cr.picked.size, all = n === crClouds().length;
  if (cr.replace) return crReplace(n, all);
  const msg = cr.target.exists
    ? `Add ${n} cloud file${n === 1 ? "" : "s"} to this pack's cloud archive?\n\n${cr.target.target}\n\nClouds with the same name are replaced. The archive is backed up first.`
    : `Make a cloud archive for this pack with ${all ? "all the clouds" : n + " cloud file" + (n === 1 ? "" : "s")} from ${fileName(cr.source)}?\n\n${cr.target.target}`;
  if (!(await confirmHost(msg))) return;
  cr.busy = "Copying the clouds…"; crRender();
  const res = await request({ op: "crpf.take", source: cr.source, target: cr.target.target, entries: all ? [] : [...cr.picked] });
  cr.busy = "";
  if (res) toast(res.made
    ? `Made ${fileName(res.target)} for the pack with ${res.copied} cloud file${res.copied === 1 ? "" : "s"}.`
    : `Added ${res.copied} cloud file${res.copied === 1 ? "" : "s"} to the pack${res.replaced ? ` (${res.replaced} replaced)` : ""}.`);
  await crSetPack(cr.pack);
}

/** The pack's clouds become the picked ones and nothing else (CloudRpf.Replace). */
async function crReplace(n, all) {
  const msg = `Replace this pack's clouds with ${all ? "all the clouds" : n + " cloud file" + (n === 1 ? "" : "s")} from ${fileName(cr.source)}?\n\n${cr.pack}\n\n` +
    "• The clouds the pack has now are taken out of its cloud archive.\n• Its clouds.xml is pointed at the new clouds, so the game's default clouds don't show.\n\nBoth are backed up first.";
  if (!(await confirmHost(msg))) return;
  cr.busy = "Replacing the clouds…"; crRender();
  const res = await request({ op: "crpf.replace", source: cr.source, pack: cr.pack, entries: all ? [] : [...cr.picked], gta: store.get("newpack.gta", "") || undefined });
  // Real-looking clouds need the game's own cloud lighting behind them (see crGameLight).
  const lit = res && cr.light ? await request({ op: "crpf.gameLight", pack: cr.pack, night: cr.night, stars: cr.stars, gta: store.get("newpack.gta", "") || undefined }) : null;
  cr.busy = "";
  if (res) toast(`The pack now uses ${res.copied} cloud file${res.copied === 1 ? "" : "s"} from ${fileName(cr.source)}` +
    (res.xml ? ` — clouds.xml updated (${res.hats} cloud type${res.hats === 1 ? "" : "s"})` : " — no cloud model was picked, so clouds.xml was left alone") +
    (lit ? ", with the game's cloud lighting." : "."));
  await crSetPack(cr.pack);
}

/** The pack's cloud lighting becomes the game's own. Clouds look solid when their base colour is dark
 *  and the light on them is bright and warm, which is how the game sets them; a pack whose cloud colours
 *  are all near-white shows them as flat, pale shapes whatever cloud pictures it uses. */
async function crGameLight() {
  if (!cr.pack) return;
  if (!(await confirmHost(`Give this pack the game's own cloud lighting?\n\n${cr.pack}\n\n` +
    "• How its clouds are coloured and lit (cloudkeyframes.xml) is replaced with GTA V's own, read from your game.\n" +
    "• The clouds lose any colour tint the pack gave them, and look solid and real: dark bodies, bright warm light.\n\nThe pack's file is backed up first."))) return;
  cr.busy = "Setting the cloud lighting…"; crRender();
  const res = await request({ op: "crpf.gameLight", pack: cr.pack, night: cr.night, stars: cr.stars, gta: store.get("newpack.gta", "") || undefined });
  cr.busy = "";
  if (res) toast("The pack's clouds now use the game's own lighting. Restart FiveM to see it.");
  crRender();
}

/** The picked clouds' textures as pictures, and the files themselves, into a folder. */
async function crExport() {
  if (cr.busy || !cr.items || !cr.picked.size) return;
  const pick = await request({ op: "host.folderDialog", title: "Where should the cloud textures be saved?" });
  if (!pick || pick.cancelled) return;
  const folder = pick.path + "\\" + fileName(cr.source).replace(/\.rpf$/i, "") + " textures";
  cr.busy = "Getting the textures out…"; crRender();
  const res = await request({ op: "crpf.export", source: cr.source, folder, entries: cr.picked.size === crClouds().length ? [] : [...cr.picked] });
  cr.busy = ""; crRender();
  if (!res) return;
  toast(`Saved ${res.textures} texture${res.textures === 1 ? "" : "s"} as pictures and ${res.files} cloud file${res.files === 1 ? "" : "s"}` +
    (res.failed.length ? ` — ${res.failed.length} couldn't be read` : "") + ".", res.failed.length > 0);
  Host.raw({ op: "host.openFolder", path: res.folder });
}

async function crLook() {
  show("textures");
  await txOpen(cr.source);
}

/** Your own picture as the moon (Clouds\\SkyMoon.cs): the page reads it, the app takes out its
 *  background (a painted checkerboard too), trims and squares it, and swaps only the moon. */
function crMoonPicture() {
  if (!cr.pack) return;
  const input = h("input", { type: "file", accept: "image/*", style: { display: "none" } });
  input.onchange = async () => {
    const file = input.files[0];
    if (!file) return;
    const img = new Image();
    img.src = URL.createObjectURL(file);
    try { await img.decode(); } catch { toast("Couldn't read that picture.", true); return; }
    const cv = document.createElement("canvas"); cv.width = img.naturalWidth; cv.height = img.naturalHeight;
    cv.getContext("2d").drawImage(img, 0, 0);
    cr.busy = "Putting in the moon…"; crRender();
    const res = await request({ op: "sky.moon", image: cv.toDataURL("image/png"), pack: cr.pack, gta: store.get("newpack.gta", "") || undefined });
    cr.busy = ""; crRender();
    if (res) toast(`Your picture is the moon now${res.cleared ? " (its background taken out)" : ""}. Restart FiveM and look up at night.`);
  };
  input.click();
}

/** The game's own clouds of one kind as the pack's only clouds - no cloud archive needed. */
const CR_GAME_CLOUDS = [
  ["Contrails", "Jet trails streaking across the sky", ["cloudhat_contrails_a", "cloudhat_contrails_b", "cloudhat_contrails_c", "cloudhat_contrails_d"]],
  ["Stripey", "Long thin bands", ["cloudhat_stripey_a", "cloudhat_stripey_b"]],
  ["Puffy", "Small fair-weather puffs", ["cloudhat_PUFF_a"]],
  ["Stratocumulus", "A broken grey layer", ["cloudhat_stratocumulus"]],
  ["Nimbus", "Thick rain clouds", ["cloudhat_nimbus_a", "cloudhat_nimbus_b", "cloudhat_nimbus_c"]],
  ["Stormy", "Dark storm clouds", ["cloudhat_stormy01_a", "cloudhat_stormy01_b", "cloudhat_stormy01_c", "cloudhat_stormy01_d"]],
];

async function crGameClouds(models, name) {
  if (!cr.pack) return;
  cr.busy = "Setting the clouds…"; crRender();
  const res = await request({ op: "crpf.gameClouds", pack: cr.pack, models: models || undefined, gta: store.get("newpack.gta", "") || undefined });
  cr.busy = ""; crRender();
  if (res) toast(models ? `${name} are the pack's only clouds now, in every weather. For night packs, press "Use the game's cloud lighting" below so they show in the dark.` : "The game's usual mix of clouds is back.");
}

function crGameCloudsCard() {
  if (!cr.pack) return null;
  return h("div.pkcard", {},
    h("div.pkrow", {},
      h("div.pklabel", {}, h("b", { text: "The game's own clouds" }),
        h("small.wrap", { text: "Make one of the game's own cloud kinds the only clouds in the pack — in every weather. They're part of the game, so no cloud archive is needed. (A clouds archive in the pack's mods folder can replace some of them.)" }))),
    h("div.crlib", {},
      ...CR_GAME_CLOUDS.map(([name, hint, models]) => h("button.nptype", { title: hint, disabled: !!cr.busy, onclick: () => crGameClouds(models, name) },
        h("b", { text: name }), h("span", { text: hint }))),
      h("button.nptype", { title: "The game's own clouds.xml - its usual mix of clouds", disabled: !!cr.busy, onclick: () => crGameClouds(null) },
        h("b", { text: "Game's mix" }), h("span", { text: "The usual clouds back" }))));
}

/** The moon of the picked pack: its picture, size, brightness, colours, and whether it shows by day. */
function crMoonLook() { return Object.assign({ size: 1, bright: 1, own: true, hideDay: false }, store.get("crpf.moon." + (cr.pack || ""), {})); }

async function crMoonApply(o) {
  store.set("crpf.moon." + cr.pack, o);
  cr.busy = "Changing the moon…"; crRender();
  const res = await request({ op: "sky.moonLook", pack: cr.pack, size: o.size, bright: o.bright, own: o.own, hideDay: o.hideDay });
  cr.busy = ""; crRender();
  if (res) toast(`Moon updated in ${res.files} weather file${res.files === 1 ? "" : "s"}. Restart FiveM to see it.`);
}

async function crMoonGame() {
  if (!cr.pack) return;
  cr.busy = "Putting the game's moon back…"; crRender();
  const res = await request({ op: "sky.moonGame", pack: cr.pack, gta: store.get("newpack.gta", "") || undefined });
  cr.busy = ""; crRender();
  if (res) toast("The game's own moon is back.");
}

function crMoonCard() {
  if (!cr.pack) return null;
  const o = crMoonLook();
  const slider = (label, key, min, max, step, show, hint) => {
    const out = h("b", { text: show(o[key]) });
    return h("label.cxq", { title: hint }, h("span", {}, label, out),
      h("input", { type: "range", min, max, step, value: o[key], oninput: (ev) => { o[key] = +ev.target.value; out.textContent = show(o[key]); store.set("crpf.moon." + cr.pack, o); } }));
  };
  return h("div.pkcard", {},
    h("div.pkrow", {},
      h("div.pklabel", {}, h("b", { text: "Moon" }),
        h("small.wrap", { text: "Your own picture as the moon, and how it looks. Works on any pack — with its own clouds or the game's." })),
      h("div.pkbtns", {},
        h("button.btn", { text: "Use a picture as the moon…", title: "Make any picture the moon. A see-through background is used as it is; a white or checkered one (like pictures saved from the web) is taken out for you. The stars stay as they are.", disabled: !!cr.busy, onclick: crMoonPicture }),
        h("button.btn", { text: "Game's moon", title: "Puts the game's own moon picture back", disabled: !!cr.busy, onclick: crMoonGame }))),
    h("div.cbctl", {},
      slider("Size", "size", "0.5", "4", "0.1", (v) => Math.round(v * 100) + "%", "How big the moon is in the sky, against the pack's own"),
      slider("Brightness", "bright", "0.25", "3", "0.05", (v) => Math.round(v * 100) + "%", "How bright the moon is, against the pack's own"),
      h("label.check", { title: "The game tints the moon pale blue. On: no tint, so a coloured picture (a yellow moon, a logo) shows in its own colours." },
        h("input", { type: "checkbox", checked: o.own, onchange: (ev) => { o.own = ev.target.checked; store.set("crpf.moon." + cr.pack, o); } }), "Keep the picture's own colours"),
      h("label.check", { title: "Keeps the moon at night, fades it out at dawn, gone from 07:00 to 18:00, back at dusk. For packs that go through day and night - an all-night pack is always night, so its moon always shows." },
        h("input", { type: "checkbox", checked: o.hideDay, onchange: (ev) => { o.hideDay = ev.target.checked; store.set("crpf.moon." + cr.pack, o); } }), "Hide the moon by day")),
    h("div.pkbtns", {}, h("button.btn.pink", { text: cr.busy || "Update the moon", disabled: !!cr.busy, onclick: () => crMoonApply(crMoonLook()) })));
}

/** Stars hidden by day in the picked pack (Clouds\StarsByDay.cs), or its own stars back. */
async function crStarsDay() {
  if (!cr.pack) return;
  const res = await request({ op: "crpf.starsByDay", pack: cr.pack, on: !cr.starsDay });
  if (res) {
    cr.starsDay = res.on;
    toast(res.on ? `Stars hidden by day in ${res.files} weather file${res.files === 1 ? "" : "s"} — they still come out at night.` : "The pack's own stars are back.");
  }
  crRender();
}

function crRender() {
  if (cr.pack && cr.starsDayFor !== cr.pack) {
    cr.starsDayFor = cr.pack;
    Host.raw({ op: "crpf.starsByDay", pack: cr.pack }).then((r) => { if (r && r.ok) { cr.starsDay = r.on; crRender(); } });
  }
  if (!cr.root) return;
  const clouds = crClouds();
  const groups = [["hat", "Cloud hats"], ["sky", "Sky dome, moon and stars"]];
  const tick = (i) => h("label.optpart" + (cr.picked.has(i.entry) ? ".on" : ""), { title: i.display },
    h("input", { type: "checkbox", checked: cr.picked.has(i.entry), onchange: (ev) => { if (ev.target.checked) cr.picked.add(i.entry); else cr.picked.delete(i.entry); crRender(); } }),
    h("span", {}, h("b", { text: i.name }),
      h("small", { text: (/\.ytd$/i.test(i.name) ? "Textures" : /\.ydr$/i.test(i.name) ? "Model" : "File") + " · " + mb(i.size) })));
  const allOn = clouds.length > 0 && cr.picked.size === clouds.length;

  cr.root.replaceChildren(h("div.pk", {},
    h("div.pkhead", {},
      h("h2", { text: "Clouds from an archive" }),
      h("p", { text: "A pack's clouds live in an .rpf — usually clouds.rpf in the mods folder. Open one here, pick the cloud hats and sky you want, and add them to a pack you're making. No OpenIV needed." })),
    h("div.pkcard", {},
      h("div.pkrow", {},
        h("div.pklabel", {}, h("b", { text: "Take clouds from" }),
          h("small", { text: cr.items ? cr.source : cr.library.length ? "Pick one of your archives below, or add another" : "No archive added yet", title: cr.source })),
        h("div.pkbtns", {},
          cr.items && !crSaved() ? h("button.btn", { text: "Save to my clouds", title: "Keeps a copy of this archive under your account", onclick: crSaveNow }) : null,
          cr.items ? h("button.btn", { text: "Export textures…", title: "Saves the picked clouds' textures as PNG pictures, and the cloud files themselves, into a folder — no OpenIV needed", onclick: crExport, disabled: !cr.picked.size || !!cr.busy }) : null,
          cr.items ? h("button.btn", { text: "Look at the textures", title: "Opens this archive in the Textures editor", onclick: crLook }) : null,
          h("button.btn", { text: "Build a cloud…", title: "Make your own cloud from a picture", onclick: () => show("cloudbuild") }),
          h("button.btn" + (cr.items || cr.library.length ? "" : ".pink"), { text: cr.library.length ? "Add an archive…" : "Open an archive…", title: "Adds a clouds .rpf to your cloud archives", onclick: () => crOpen() }))),
      h("label.check", { title: "On: every archive you open here is copied into your own clouds, kept under your Discord account on this PC, so it's still there later even if the original file is moved or deleted." },
        h("input", { type: "checkbox", checked: cr.save, onchange: (ev) => { cr.save = ev.target.checked; store.set("crpf.save", cr.save); } }),
        "Save the clouds I add or use to my account" + (Licence.state && Licence.state.user ? ` (${Licence.state.user.username})` : "")),
      cr.library.length ? h("div.crgroup", {}, h("div.crhead", {}, h("div.crtitle", { text: "Your saved clouds" }),
          cr.libraryFolder ? h("button.linkbtn", { text: "Open folder", title: cr.libraryFolder, onclick: () => request({ op: "host.openFolder", path: cr.libraryFolder }) }) : null),
        h("div.crlib", {}, cr.library.map((a) => h("div.crchip", {},
          h("button.nptype" + (cr.items && a.path === cr.source ? ".on" : ""), { title: a.path, onclick: () => crOpen(a.path) },
            h("b", { text: a.name.split(" - ")[0] }), h("span", { text: `${a.clouds} · ${a.count} file${a.count === 1 ? "" : "s"}` })),
          h("button.crx", { text: "×", title: "Remove from your saved clouds", onclick: () => crForget(a) }))))) : null,
      clouds.length ? h("div.crhead", {},
        h("small", { text: `${cr.picked.size} of ${clouds.length} picked` }),
        h("button.linkbtn", { text: allOn ? "Untick all" : "Tick all", onclick: () => { cr.picked = new Set(allOn ? [] : clouds.map((i) => i.entry)); crRender(); } })) : null,
      ...groups.map(([kind, title]) => {
        const list = clouds.filter((i) => i.kind === kind);
        return list.length ? h("div.crgroup", {}, h("div.crtitle", { text: title }), h("div.crlist", {}, list.map(tick))) : null;
      }),
      cr.items && !clouds.length ? h("div.muted", { text: "This archive has no cloud hat or skydome files in it." }) : null),
    typeof ckCard === "function" ? ckCard() : null,
    typeof svCard === "function" ? svCard() : null,
    crGameCloudsCard(),
    crMoonCard(),
    h("div.pkcard", {},
      h("div.pkrow", {},
        h("div.pklabel", {}, h("b", { text: "Add them to this pack" }),
          h("small", { text: cr.target ? cr.target.target + (cr.target.exists ? "" : "  (will be made)") : "No pack picked yet", title: cr.target ? cr.target.target : "" })),
        h("div.pkbtns", {},
          h("button.btn", { text: "FiveM's own pack", title: "The pack FiveM is using now (its mods folder)", onclick: crUseFiveM }),
          h("button.btn", { text: cr.target ? "Change pack…" : "Pick a pack…", onclick: crPickPack }))),
      h("label.optpart" + (cr.replace ? ".on" : ""), {},
        h("input", { type: "checkbox", checked: cr.replace, onchange: (ev) => { cr.replace = ev.target.checked; store.set("crpf.replace", cr.replace); crRender(); } }),
        h("span", {}, h("b", { text: "Replace the pack's clouds" }),
          h("small", { text: "Takes out the clouds the pack uses now and the game's default clouds, so only the ones you picked show in every weather. Off: the picked clouds are only added beside what's there." }))),
      cr.replace ? h("label.optpart" + (cr.light ? ".on" : ""), {},
        h("input", { type: "checkbox", checked: cr.light, onchange: (ev) => { cr.light = ev.target.checked; store.set("crpf.light", cr.light); crRender(); } }),
        h("span", {}, h("b", { text: "Light them like the game does (recommended)" }),
          h("small", { text: "Also gives the pack GTA V's own cloud lighting, so the clouds look solid and real — dark bodies with bright, warm light on them. Without it, a pack with pale cloud colours shows any clouds flat and washed out. Off: the pack's own cloud colours are kept." }))) : null,
      cr.target && cr.target.exists ? h("div.pkrow", {},
        h("div.pklabel", {}, h("b", { text: "Stars and moon" }),
          h("small", { text: "A cloud pack brings its own star and moon pictures. See the ones this pack has now, and swap them if you like." })),
        h("div.pkbtns", {},
          h("button.btn", { text: cr.starsDay ? "Show stars by day again" : "Hide stars by day", title: "Many packs keep the stars as bright at noon as at midnight, so they show in a blue daytime sky. This keeps them as they are at night, fades them out at dawn, off from 07:00 to 18:00, and back in at dusk - in every weather of the pack. Press again to put the pack's own stars back.", disabled: !!cr.busy, onclick: crStarsDay }),
          h("button.btn", { text: "See this pack's stars…", disabled: !!cr.busy, onclick: () => txOpenPackSky(cr.target) }))) : null,
      cr.target && (cr.light || !cr.replace) ? h("div.optrow", {},
        h("label.check", { title: "For a pack that goes through day and night. The game's own night cloud settings fade clouds almost to nothing after dark. On: at night they stay solid and keep their shape, in the night's own darker colours. (An all-night pack always gets this.)" },
          h("input", { type: "checkbox", checked: cr.night, onchange: (ev) => { cr.night = ev.target.checked; store.set("crpf.night", cr.night); } }), "Keep clouds solid at night"),
        h("label.check", { title: "Turns the stars down to about a third, in every weather of the pack - for a cloud pack whose stars are too bright. Off: the pack's own stars are put back (if the tool made them softer before)." },
          h("input", { type: "checkbox", checked: cr.stars, onchange: (ev) => { cr.stars = ev.target.checked; store.set("crpf.stars", cr.stars); } }), "Softer stars")) : null,
      cr.target ? h("div.pkrow", {},
        h("div.pklabel", {}, h("b", { text: "Clouds look flat or washed out?" }),
          h("small", { text: "Give this pack the game's own cloud lighting without changing which clouds it uses." })),
        h("div.pkbtns", {}, h("button.btn", { text: "Use the game's cloud lighting", disabled: !!cr.busy, onclick: crGameLight }))) : null,
      cr.target && !cr.replace ? h("small.optnote", { text: cr.target.exists
        ? "This pack already has a cloud archive: the clouds you picked go in beside its own, and ones with the same name are replaced. It's backed up first."
        : "This pack has no cloud archive yet, so one is made from the archive above with the clouds you picked." }) : null),
    h("div.pkfoot", {},
      h("small", { text: cr.busy || "Which clouds show in which weather is set in clouds.xml (Cloud XMLs). Restart FiveM to see new clouds." }),
      h("button.btn.pink.big", { onclick: crTake, disabled: !!cr.busy || !cr.target || !cr.picked.size },
        icon(""), cr.busy ? "Working…" : cr.replace ? "Replace the pack's clouds" : "Add clouds to the pack"))));
}

defineView("cloudrpf", {
  enter(root) {
    cr.root = root; crRender();
    if (cr.pack && !cr.target) crSetPack(cr.pack);
    crLibrary();
  },
  toolbar() { return []; },
});
