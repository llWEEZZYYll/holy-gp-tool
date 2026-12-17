"use strict";
/* Textures: open a .ytd, look at every texture in it, replace any of them
 * with a PNG/JPG/DDS, export them, save.
 *
 *   left    every texture: thumbnail, name, size, format
 *   middle  the picked texture, large, on a checkerboard
 *   right   details, replace options, export
 */

const tx = {
  info: null,
  pick: null,                 // selected texture name
  thumbs: new Map(),          // "name|version|size" -> data URL
  format: store.get("tx.format", "SameAsOriginal"),
  matchSize: store.get("tx.matchSize", true),
  fullMips: store.get("tx.fullMips", false),
  seam: { blend: store.get("tx.seamBlend", 22), style: store.get("tx.seamStyle", "noise"), normal: true, strength: store.get("tx.seamStrength", 4), preview: null, for: null },
  rep: { size: 100, across: 1, raise: 0, preview: null, for: null },   // size and repeat
  bg: store.get("tx.bg", "checker"),
  busy: "",
  root: null,
};

const txSel = () => tx.info && tx.info.textures.find((t) => t.name === tx.pick);
const kb = (n) => (n >= 1048576 ? (n / 1048576).toFixed(1) + " MB" : Math.max(1, Math.round(n / 1024)) + " KB");

async function txOpen(path) {
  if (!path) {
    const pick = await request({ op: "host.openDialog", filter: "ytdrpf", title: "Open a .ytd or an .rpf archive" });
    if (!pick || pick.cancelled) return;
    path = pick.path;
  }
  if (tx.info && tx.info.dirty && !(await confirmHost("Discard the unsaved changes to " + fileName(tx.info.path) + "?"))) return;
  tx.busy = "Opening…"; txRender();
  const info = await request({ op: "tx.open", path });
  tx.busy = "";
  if (!info) { txRender(); return; }
  tx.info = info;
  tx.thumbs.clear();
  tx.pick = info.textures[0] ? info.textures[0].name : null;
  Recent.add(path, "textures");
  Host.raw({ op: "host.setTitle", title: fileName(path) + " — Holy GP Tool" });
  txRender();
  refreshToolbar();
  if (info.archive) toast(`Opened ${fileName(path)} — ${info.archive.entries.length} texture dictionar${info.archive.entries.length === 1 ? "y" : "ies"} inside`);
  else toast(`Opened ${info.textures.length} texture${info.textures.length === 1 ? "" : "s"}`);
}

/** A pack's stars and moon. They aren't in the pack's own files but in its cloud archive
 *  (mods\\clouds.rpf > skydome.ytd), so whichever cloud pack is on decides how the stars look.
 *  This opens that archive on the star picture, ready to look at or swap for another.
 *  target: what crpf.target gave for the pack; left out, FiveM's own pack is used. */
async function txOpenPackSky(target) {
  if (!target) {
    const mods = await request({ op: "host.fivemMods" });
    if (!mods) return;
    target = await request({ op: "crpf.target", folder: mods.folder });
    if (!target) return;
  }
  if (!target.exists) { toast("This pack has no cloud archive in its mods folder yet, so it uses the game's own stars and moon. Put a cloud pack on it first.", true); return; }
  show("textures");
  await txOpen(target.target);
  const arc = tx.info && tx.info.archive;
  if (!arc || String(tx.info.path).toLowerCase() !== String(target.target).toLowerCase()) return;      // not opened (cancelled, or it couldn't be read)
  const sky = arc.entries.find((e) => /skydome\.ytd$/i.test(e.display));
  if (!sky) { toast("This cloud archive has no skydome.ytd in it, so the pack uses the game's own stars and moon.", true); return; }
  await txOpenEntry(sky.entry);
  const stars = tx.info.textures.find((t) => /star/i.test(t.name));
  if (stars) { tx.pick = stars.name; txRender(); }
  toast(stars ? "This is the pack's star picture. Replace it with your own, then Save — with FiveM closed."
    : "These are the pack's sky textures. There's no star picture among them.");
}

/** Switches to another .ytd inside the open archive. */
async function txOpenEntry(entry) {
  if (tx.info && tx.info.entry === entry) return;
  if (tx.info && tx.info.dirty && !(await confirmHost("Discard the unsaved changes to " + tx.info.name + "?"))) return;
  tx.busy = "Opening…"; txRender();
  const info = await request({ op: "tx.openEntry", entry });
  tx.busy = "";
  if (!info) { txRender(); return; }
  tx.info = info;
  tx.thumbs.clear();
  tx.pick = info.textures[0] ? info.textures[0].name : null;
  txRender();
  refreshToolbar();
}

function txTook(info) {
  if (!info) return;
  tx.info = info;
  txRender();
  refreshToolbar();
}

async function txImage(t, size, img) {
  const key = `${t.name}|${t.version}|${size}`;
  if (tx.thumbs.has(key)) { img.src = tx.thumbs.get(key); return; }
  const res = await Host.raw({ op: "tx.image", name: t.name, size });
  if (res && res.ok && res.url) { tx.thumbs.set(key, res.url); img.src = res.url; }
  else img.replaceWith(h("div.noimg", { text: t.format + " can't be previewed" }));
}

async function txReplace(file) {
  const t = txSel();
  if (!t) return;
  if (!file) {
    const pick = await request({ op: "host.openDialog", filter: "texture", title: "Replace " + t.name + " with…" });
    if (!pick || pick.cancelled) return;
    file = pick.path;
  }
  tx.busy = "Converting " + fileName(file) + "…"; txRender();
  const info = await request({ op: "tx.replace", name: t.name, file, format: tx.format, matchSize: tx.matchSize, fullMips: tx.fullMips });
  tx.busy = "";
  if (info) { txTook(info); toast(`Replaced ${t.name} — save to keep it`); } else txRender();
}

// ---- make seamless ---------------------------------------------------------------------
// Sky and cloud textures wrap round a dome: the left edge meets the right one. If
// they don't match there's a straight line up the sky. The app (TextureDoc.Seamless)
// fades a strip from one edge into the other so the picture runs on unbroken.

/** Two copies side by side, as the texture will be, with the join down the middle. */
async function txSeamPreview() {
  const t = txSel();
  if (!t) return;
  tx.busy = "Working out the join…"; txRender();
  const res = await request({ op: "tx.seamlessPreview", name: t.name, blend: tx.seam.blend, style: tx.seam.style });
  tx.busy = "";
  if (res) { tx.seam.preview = res.url; tx.seam.for = t.name; }
  txRender();
}

async function txSeamApply() {
  const t = txSel();
  if (!t) return;
  const withNormal = tx.seam.normal && !!t.normalFor;
  tx.busy = "Making it seamless…"; txRender();
  const info = await request({ op: "tx.seamless", name: t.name, blend: tx.seam.blend, style: tx.seam.style, normal: withNormal, strength: tx.seam.strength });
  tx.busy = "";
  tx.seam.preview = null;
  if (!info) { txRender(); return; }
  txTook(info);
  toast(`${t.name} is seamless now` + (info.normalRebuilt ? `, and its normal map ${info.normalRebuilt} was made again to match` : "") + " — save to keep it.");
}

// ---- size and repeat ------------------------------------------------------------------
// A picture on a clear background (a dragon on a cloud model) made bigger or smaller and
// laid down several times across the texture. A cloud model shows its texture more than
// once round the sky, so each copy here is shown that many times again.

async function txRepeatPreview() {
  const t = txSel();
  if (!t) return;
  tx.busy = "Laying it out…"; txRender();
  const res = await request({ op: "tx.repeatPreview", name: t.name, size: tx.rep.size, across: tx.rep.across, raise: tx.rep.raise });
  tx.busy = "";
  if (res) { tx.rep.preview = res.url; tx.rep.for = t.name; tx.rep.sky = false; if (res.note) toast("Preview: " + res.note + "."); }
  txRender();
}

/** The texture in the sky, wrapped round its cloud model the way the game does it - with
 *  the Size and repeat settings tried out (withLayout), or as it is now. */
async function txSkyPreview(withLayout) {
  const t = txSel();
  if (!t) return;
  tx.busy = "Drawing the sky…"; txRender();
  const res = await request({ op: "tx.skyPreview", name: t.name, layout: !!withLayout, size: tx.rep.size, across: tx.rep.across, raise: tx.rep.raise });
  tx.busy = "";
  if (res) { tx.rep.preview = res.url; tx.rep.for = t.name; tx.rep.sky = true; if (res.note) toast("Preview: " + res.note + "."); }
  txRender();
}

async function txRepeatApply() {
  const t = txSel();
  if (!t) return;
  tx.busy = "Changing the texture…"; txRender();
  const info = await request({ op: "tx.repeat", name: t.name, size: tx.rep.size, across: tx.rep.across, raise: tx.rep.raise });
  tx.busy = "";
  tx.rep.preview = null;
  if (!info) { txRender(); return; }
  txTook(info);
  toast(`${t.name} changed` + (info.note ? ` (${info.note})` : "") + " — save to keep it.");
}

async function txExport(dds) {
  const t = txSel();
  if (!t) return;
  const pick = await request({ op: "host.saveDialog", filter: dds ? "dds" : "png", path: t.name + (dds ? ".dds" : ".png") });
  if (!pick || pick.cancelled) return;
  const res = await request({ op: "tx.export", name: t.name, file: pick.path });
  if (res) toast("Exported " + fileName(res.file));
}

async function txExportAll() {
  if (!tx.info) return;
  const pick = await request({ op: "host.folderDialog", title: "Export every texture to…" });
  if (!pick || pick.cancelled) return;
  tx.busy = "Exporting…"; txRender();
  const res = await request({ op: "tx.exportAll", folder: pick.path, dds: false });
  tx.busy = ""; txRender();
  if (res) { toast(`Exported ${res.count} texture(s)`); Host.raw({ op: "host.openFolder", path: res.folder }); }
}

async function txSave(asCopy) {
  const i = tx.info;
  if (!i || !i.name) return;
  const inArchive = !!i.entry;
  let path = null;   // null = save where it came from (the file, or back into the archive)
  if (asCopy) {
    const pick = await request({ op: "host.saveDialog", filter: "ytd", path: inArchive ? i.name : i.path });
    if (!pick || pick.cancelled) return;
    path = pick.path;
  } else if (inArchive && !i.archive.backup) {
    const arc = fileName(i.archive.path);
    const ok = await confirmHost(`Save ${i.name} back into ${arc}?\n\nA backup of the archive is made first, in Holy GP Tool's backups folder.`);
    if (!ok) return;
  }
  tx.busy = "Saving…"; txRender();
  const info = await request({ op: "tx.save", path });
  tx.busy = "";
  if (!info) { txRender(); return; }
  txTook(info);
  if (info.entry) toast(`Saved ${info.name} into ${fileName(info.archive.path)}`);
  else { Recent.add(info.path, "textures"); toast("Saved " + fileName(info.path)); }
}

// ---- rendering ---------------------------------------------------------------

function txRender() {
  const root = tx.root;
  if (!root) return;
  if (!tx.info) {
    root.replaceChildren(h("div.empty", {}, h("div", {},
      h("div.ei", { text: "" }),
      h("h2", { text: tx.busy || "Open textures" }),
      h("p", { text: "Pick an .rpf archive, a .ytd, or a model (.ydr, .ydd, .yft) — or drop one anywhere on this window. Every texture in it shows up with a preview, ready to export or swap for your own PNG or DDS. No OpenIV, and the pack doesn't have to be on." }),
      tx.busy ? h("div.spinner") : h("button.btn.pink.big", { onclick: () => txOpen() }, icon(""), "Open .rpf, .ytd or model…"),
      tx.busy ? null : h("button.btn.big", { title: "Opens the stars and moon of the pack FiveM is using now. They come from its cloud archive, so they change with the cloud pack.", onclick: () => txOpenPackSky() }, "My pack's stars and moon"))));
    return;
  }

  const arc = tx.info.archive;
  const list = h("aside.txlist", {},
    arc ? h("div.sidehead", {}, icon(""), fileName(arc.path), h("span.count", { text: String(arc.entries.length) })) : null,
    arc ? h("div.arclist", {}, arc.entries.length ? arc.entries.map((e) => {
      const parts = e.display.split("\\");
      const name = parts.pop();
      return h("button.arcitem" + (e.entry === tx.info.entry ? ".on" : ""), { title: e.display, onclick: () => txOpenEntry(e.entry) },
        icon(""), h("span.an", {}, h("b", { text: name }), h("small", { text: parts.slice(-2).join(" › ") })));
    }) : h("div.sideempty", { text: "No .ytd files in this archive." })) : null,
    h("div.sidehead", {}, "Textures", h("span.count", { text: String(tx.info.textures.length) })),
    ...tx.info.textures.map((t) => {
      const img = h("img", { alt: "" });
      txImage(t, 96, img);
      return h("button.txitem" + (t.name === tx.pick ? ".on" : ""), { onclick: () => { tx.pick = t.name; txRender(); } },
        h("div.thumb." + tx.bg, {}, img),
        h("div.meta", {},
          h("b", { text: t.name }),
          h("small", { text: `${t.width}×${t.height} · ${t.format}` }),
          t.replaced ? h("span.tag.edited", { text: "replaced" }) : null));
    }));

  const t = txSel();
  const big = h("img", { alt: "" });
  // The seamless preview stands in for the picture until another texture is picked.
  const seamShown = t && tx.seam.preview && tx.seam.for === t.name;
  if (!seamShown) tx.seam.preview = null;
  if (seamShown) big.src = tx.seam.preview;
  const repShown = t && !seamShown && tx.rep.preview && tx.rep.for === t.name;
  if (!repShown) tx.rep.preview = null;
  if (repShown) big.src = tx.rep.preview;
  else if (t) txImage(t, 1024, big);
  const stage = h("section.txstage", {},
    h("div.stagehead", {},
      h("div.stitle", {}, h("h2", { text: t ? t.name + (seamShown ? " — seamless preview, two copies side by side" : repShown ? (tx.rep.sky ? " — in the sky, all the way round (horizon at the bottom)" : " — new layout") : "") : "" }), h("small", { text: tx.info.name ? tx.info.name + (tx.info.archive ? " · in " + fileName(tx.info.archive.path) : "") : "" })),
      h("span.grow"),
      h("div.bgpick", {}, ["checker", "dark", "light"].map((b) =>
        h("button" + (tx.bg === b ? ".on" : ""), { title: "Background: " + b, onclick: () => { tx.bg = b; store.set("tx.bg", b); txRender(); } }, h("span." + b))))),
    h("div.canvas." + tx.bg, {}, t ? big : null, tx.busy ? h("div.busy", {}, h("div.spinner"), h("div", { text: tx.busy })) : null));

  const side = h("aside.txside", {},
    h("div.sidehead", { text: "Details" }),
    t ? h("div.facts", {},
      fact("Size", `${t.width} × ${t.height}`),
      fact("Format", t.format),
      fact("Mip levels", String(t.levels)),
      fact("Data", kb(t.bytes)),
      t.replaced ? fact("Status", "Replaced, not saved yet") : null) : null,
    t && t.warning ? h("div.txwarn", {}, icon(""), h("span", { text: t.warning })) : null,
    t && t.normal ? h("div.txwarn", {}, icon("\uE7BA"), h("span", { text: "This is a normal map: it holds the shape the light falls on, not a picture. Replace it with a real normal map, or use Make seamless on the colour texture with “rebuild normal map” ticked. An ordinary picture here makes the lighting look wrong." })) : null,

    h("div.sidehead", { text: "Replace" }),
    h("div.opts", {},
      h("label.opt", {}, h("span", { text: "Format" }),
        h("select.field", { onchange: (ev) => { tx.format = ev.target.value; store.set("tx.format", tx.format); } },
          [["SameAsOriginal", "Same as original"], ["Dxt5", "DXT5 (smooth alpha)"], ["Dxt1", "DXT1 (no alpha, smallest)"], ["Uncompressed", "Uncompressed (best, biggest)"]]
            .map(([v, l]) => h("option", { value: v, text: l, selected: tx.format === v })))),
      h("label.check", {},
        h("input", { type: "checkbox", checked: tx.matchSize, onchange: (ev) => { tx.matchSize = ev.target.checked; store.set("tx.matchSize", tx.matchSize); } }),
        "Resize to the original size"),
      h("label.check", { title: "Off: the new texture gets as many mip levels as the one it replaces (cloud textures have one). On: the whole chain of smaller copies down to 4 pixels, for textures seen from far away." },
        h("input", { type: "checkbox", checked: tx.fullMips, onchange: (ev) => { tx.fullMips = ev.target.checked; store.set("tx.fullMips", tx.fullMips); } }),
        "Full set of mip levels")),
    h("button.btn.pink.wide", { onclick: () => txReplace(), disabled: !t || !!tx.busy }, icon(""), "Replace with image or DDS…"),
    t && t.replaced ? h("button.btn.wide", { onclick: async () => txTook(await request({ op: "tx.revert", name: t.name })) }, icon(""), "Undo replace") : null,
    h("div.hint", { text: "PNG and JPG are resized if needed, mipmapped and compressed to match. A .dds is used exactly as it is." }),

    h("div.sidehead", { text: "Make seamless" }),
    h("div.opts", {},
      h("label.cxq", { title: "How much of the picture's width is used to fade one edge into the other. Wider = a softer join, but the picture is stretched a little more to make up the width." },
        h("span", {}, "Blend width", h("b", { text: tx.seam.blend + "%" })),
        h("input", { type: "range", min: "5", max: "40", step: "1", value: tx.seam.blend,
          oninput: (ev) => { tx.seam.blend = +ev.target.value; store.set("tx.seamBlend", tx.seam.blend); ev.target.previousSibling.lastChild.textContent = tx.seam.blend + "%"; } })),
      h("label.opt", {}, h("span", { text: "Blend" }),
        h("select.field", { onchange: (ev) => { tx.seam.style = ev.target.value; store.set("tx.seamStyle", tx.seam.style); } },
          [["noise", "Soft noise (like overlapping clouds)"], ["linear", "Even fade"]].map(([v, l]) => h("option", { value: v, text: l, selected: tx.seam.style === v })))),
      t && t.normalFor ? h("label.check", { title: "The normal map decides how light falls on the cloud. Made again from the seamless picture, its shapes line up with it and it joins without a line too." },
        h("input", { type: "checkbox", checked: tx.seam.normal, onchange: (ev) => { tx.seam.normal = ev.target.checked; txRender(); } }),
        "Also rebuild the normal map (" + t.normalFor + ")") : null,
      t && t.normalFor && tx.seam.normal ? h("label.cxq", { title: "How strongly the picture's shapes catch the light in the rebuilt normal map" },
        h("span", {}, "Normal strength", h("b", { text: String(tx.seam.strength) })),
        h("input", { type: "range", min: "0", max: "10", step: "0.5", value: tx.seam.strength,
          oninput: (ev) => { tx.seam.strength = +ev.target.value; store.set("tx.seamStrength", tx.seam.strength); ev.target.previousSibling.lastChild.textContent = String(tx.seam.strength); } })) : null),
    h("div.row2", {},
      h("button.btn", { onclick: txSeamPreview, disabled: !t || !!tx.busy, title: "Shows two copies side by side so you can see the join before changing anything" }, icon("\uE7B3"), seamShown ? "Preview again" : "Preview"),
      h("button.btn.pink", { onclick: txSeamApply, disabled: !t || !!tx.busy }, icon("\uE8B3"), "Make seamless")),
    seamShown ? h("button.btn.wide", { text: "Back to the texture", onclick: () => { tx.seam.preview = null; txRender(); } }) : null,
    h("div.hint", { text: "For sky and cloud textures, which wrap round the sky: the left and right edges are blended so there's no straight line where they meet. The size and format stay the same." }),

    h("div.sidehead", { text: "Size and repeat" }),
    h("div.opts", {},
      h("label.cxq", { title: "How big the picture is, compared with now. 100% = as it is." },
        h("span", {}, "Size", h("b", { text: tx.rep.size + "%" })),
        h("input", { type: "range", min: "10", max: "300", step: "5", value: tx.rep.size,
          oninput: (ev) => { tx.rep.size = +ev.target.value; ev.target.previousSibling.lastChild.textContent = tx.rep.size + "%"; } })),
      h("label.cxq", { title: "How many times the picture is laid down across the texture, evenly spaced. The model may repeat the whole texture round the sky as well (a cloud model often does it 3 or 4 times), so 2 here can mean 6 or 8 in the sky." },
        h("span", {}, "Copies across", h("b", { text: String(tx.rep.across) })),
        h("input", { type: "range", min: "1", max: "8", step: "1", value: tx.rep.across,
          oninput: (ev) => { tx.rep.across = +ev.target.value; ev.target.previousSibling.lastChild.textContent = String(tx.rep.across); } })),
      h("label.cxq", { title: "Moves the picture up or down in the texture. Which way that goes in the sky depends on the model - check it with In the sky." },
        h("span", {}, "Move up / down", h("b", { text: (tx.rep.raise > 0 ? "+" : "") + tx.rep.raise + "%" })),
        h("input", { type: "range", min: "-50", max: "50", step: "1", value: tx.rep.raise,
          oninput: (ev) => { tx.rep.raise = +ev.target.value; ev.target.previousSibling.lastChild.textContent = (tx.rep.raise > 0 ? "+" : "") + tx.rep.raise + "%"; } }))),
    h("div.row2", {},
      h("button.btn", { onclick: txRepeatPreview, disabled: !t || !!tx.busy, title: "Shows the new layout of the texture before changing anything" }, "Texture"),
      h("button.btn", { onclick: () => txSkyPreview(true), disabled: !t || !!tx.busy, title: "Shows the sky as you'd see it standing in game, all the way round, with these settings - wrapped round the cloud model the way the game does it" }, "In the sky")),
    h("button.btn.pink.wide", { onclick: txRepeatApply, disabled: !t || !!tx.busy }, "Apply"),
    h("button.btn.wide", { onclick: () => txSkyPreview(false), disabled: !t || !!tx.busy, title: "How this texture looks in the sky right now, before any change" }, "See it in the sky as it is now"),
    repShown ? h("button.btn.wide", { text: "Back to the texture", onclick: () => { tx.rep.preview = null; txRender(); } }) : null,
    h("div.hint", { text: "For a picture on a see-through background, like the dragon on a cloud model: make it bigger or smaller and have it appear more times. The texture keeps its size and format, so it can go straight back into the model." }),

    h("div.sidehead", { text: "Export" }),
    h("div.row2", {},
      h("button.btn", { onclick: () => txExport(false), disabled: !t }, icon(""), "PNG"),
      h("button.btn", { onclick: () => txExport(true), disabled: !t }, icon(""), "DDS")),
    h("button.btn.wide", { onclick: txExportAll }, icon(""), "Export all as PNG…"));

  root.replaceChildren(h("div.tx", {}, list, stage, side));
}

function fact(k, v) { return h("div.fact", {}, h("span", { text: k }), h("b", { text: v })); }

defineView("textures", {
  enter(root) { tx.root = root; txRender(); },
  open: (path) => txOpen(path),
  toolbar() {
    const i = tx.info;
    return [
      tb("", "Open", () => txOpen(), { title: "Open a .ytd (Ctrl+O)" }),
      tbsep(),
      tb("", i && i.entry ? "Save into archive" : "Save", () => txSave(false), { disabled: !i || !i.dirty, title: "Save (Ctrl+S)" }),
      tb("", i && i.entry ? "Export .ytd" : "Save As", () => txSave(true), { disabled: !i || !i.name, title: i && i.entry ? "Save this .ytd as its own file" : "Save a copy (Ctrl+Shift+S)" }),
    ];
  },
});

document.addEventListener("keydown", (ev) => {
  if (current !== "textures" || !ev.ctrlKey) return;
  const k = ev.key.toLowerCase();
  if (k === "o") { ev.preventDefault(); txOpen(); }
  else if (k === "s") { ev.preventDefault(); txSave(ev.shiftKey); }
});
