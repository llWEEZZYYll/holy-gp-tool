"use strict";
/* Optimiser: more frames out of a pack. Pick a pack's data folder (FiveM's own
 * by default), see what it has now, tick what to take out and press Optimise.
 * The work is done by the app (Optimise.cs); Restore puts every file back. */

const opt = {
  folder: store.get("opt.folder", ""),
  on: { water: false, grass: true, occlusion: true, modifiers: true, clouds: false, ...store.get("opt.on", {}) },
  scan: null,
  busy: "",
  root: null,
};

const OPT_PARTS = [
  ["water", "Remove the water", "No sea, rivers or pools at all — the game is given an empty water list. There's nothing to swim in either: you walk on the sea bed."],
  ["grass", "Grass and foliage to zero", "No grass, and the small bushes and plants scattered over the ground are gone. Trees stay."],
  ["occlusion", "Turn off ambient occlusion", "The soft shadows in corners and under cars go. One of the biggest savings."],
  ["modifiers", "Gut timecycle modifiers", "The game's extra looks for interiors, tunnels, underwater and cutscenes are emptied, so the pack's look is used everywhere."],
  ["clouds", "Cut cloud layers", "Every cloud type keeps only its first layer."],
];

async function optScan() {
  opt.busy = "Looking at the pack…"; optRender();
  const res = await request({ op: "opt.scan", folder: opt.folder || undefined });
  opt.busy = "";
  opt.scan = res && !res.none ? res : null;
  if (opt.scan && !opt.folder) opt.folder = opt.scan.data;
  optRender();
}

async function optPickFolder() {
  const pick = await request({ op: "host.folderDialog", title: "Pick the pack's citizen folder (or the common\\data folder in it)" });
  if (!pick || pick.cancelled) return;
  const res = await request({ op: "opt.scan", folder: pick.path });
  if (!res) return;
  opt.folder = res.data; store.set("opt.folder", opt.folder);
  opt.scan = res;
  optRender();
}

async function optApply() {
  if (opt.busy || !opt.scan) return;
  const picked = OPT_PARTS.filter(([k]) => opt.on[k]);
  if (!picked.length) { toast("Tick at least one thing to optimise.", true); return; }
  if (!(await confirmHost(`Optimise this pack?\n\n${opt.folder}\n\n${picked.map(([, t]) => "• " + t).join("\n")}\n\nThe files are backed up first — Restore puts them back.`))) return;
  opt.busy = "Optimising…"; optRender();
  const res = await request({ op: "opt.apply", folder: opt.folder, gta: store.get("newpack.gta", "") || undefined, ...opt.on });
  opt.busy = "";
  if (res) toast(res.changed.length ? `Optimised — ${res.changed.length} file${res.changed.length === 1 ? "" : "s"} changed. Restart FiveM to see it.` : "Nothing to change — the pack already has all of that.");
  await optScan();
}

async function optRestore() {
  if (opt.busy || !opt.scan) return;
  if (!(await confirmHost(`Put this pack's files back as they were before the optimiser?\n\n${opt.folder}`))) return;
  opt.busy = "Restoring…"; optRender();
  const res = await request({ op: "opt.restore", folder: opt.folder });
  opt.busy = "";
  if (res) {
    const n = res.restored.length + res.removed.length;
    toast(n ? `Restored — ${n} file${n === 1 ? "" : "s"} put back. Restart FiveM to see it.` : "Nothing to restore here.");
  }
  await optScan();
}

function optRender() {
  if (!opt.root) return;
  const s = opt.scan;
  const word = { removed: "Removed", cut: "Cut", there: "On", default: "Game default" };
  const tile = (label, state) => h("div.stat" + (state === "removed" || state === "cut" ? ".in" : ""), {},
    h("span", { text: label }), h("b", { text: word[state] || "—" }));
  opt.root.replaceChildren(h("div.pk", {},
    h("div.pkhead", {},
      h("h2", { text: "Optimiser" }),
      h("p", { text: "Get more frames out of a pack by taking out the things that cost the most. It changes the pack's own files — nothing in your GTA V install — and every file is backed up first." })),
    h("div.pkcard", {},
      h("div.pkrow", {},
        h("div.pklabel", {}, h("b", { text: "Pack to optimise" }),
          h("small", { text: opt.folder || "FiveM wasn't found — pick a pack's citizen folder", title: opt.folder })),
        h("div.pkbtns", {},
          opt.folder ? h("button.btn", { text: "Open", onclick: () => request({ op: "host.openFolder", path: opt.folder }) }) : null,
          h("button.btn", { text: opt.folder ? "Change folder" : "Pick a folder…", onclick: optPickFolder }))),
      s ? h("div.pkstats.four", {},
        tile("Water", s.water), tile("Grass", s.grass), tile("Occlusion", s.occlusion),
        h("div.stat" + (s.modifiers && s.gutted >= s.modifiers - 1 ? ".in" : ""), {}, h("span", { text: "Modifiers emptied" }),
          h("b", { text: s.modifiers == null ? "Game default" : `${s.gutted} / ${s.modifiers}` }))) : null,
      s && s.water === "removed" ? h("div.pkrow", {},
        h("div.pklabel", {}, h("b", { text: "This pack has no water" }),
          h("small", { text: "No sea, rivers or pools — you walk on the sea bed. Put the game's own water back, whatever took it out (this tool, another tool or a mod)." })),
        h("div.pkbtns", {}, h("button.btn.pink", { text: "Put the water back", disabled: !!opt.busy, onclick: optWaterBack }))) : null),
    s ? h("div.pkcard", {},
      OPT_PARTS.map(([key, title, text]) => h("label.optpart" + (opt.on[key] ? ".on" : ""), {},
        h("input", { type: "checkbox", checked: opt.on[key], onchange: (ev) => { opt.on[key] = ev.target.checked; store.set("opt.on", opt.on); optRender(); } }),
        h("span", {}, h("b", { text: title }), h("small", { text: text })))),
      h("small.optnote", { text: "New here: removing the grass hasn't been checked in every game build yet. If something looks wrong in game, press Restore." })) : null,
    h("div.pkfoot", {},
      h("small", { text: opt.busy || "Close FiveM first, or restart it afterwards — the game reads these files when it starts." }),
      h("div.pkbtns", {},
        h("button.btn.big", { text: "Restore", onclick: optRestore, disabled: !s || !!opt.busy, title: "Puts every file the optimiser changed back as it was" }),
        h("button.btn.pink.big", { onclick: optApply, disabled: !s || !!opt.busy }, icon(""), "Optimise")))));
}

/** The game's own water back in a pack that has none - whoever took it out (Optimise.WaterBack). */
async function optWaterBack() {
  if (!opt.folder || opt.busy) return;
  opt.busy = "Putting the water back…"; optRender();
  const res = await request({ op: "opt.waterBack", folder: opt.folder });
  opt.busy = "";
  if (res) toast(res.changed ? "The water is back — the game's own sea, rivers and pools. Restart FiveM to see it." : res.why);
  opt.scan = null; await optScan();
}

defineView("optimise", {
  enter(root) { opt.root = root; optRender(); optScan(); },
  toolbar() { return []; },
});
