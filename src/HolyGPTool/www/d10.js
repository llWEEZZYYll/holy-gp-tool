"use strict";
/* D10 packs: one click makes a complete pack with a new sky. A D10 pack is the
 * full game look - a day and night cycle, water, grass, bushes, clouds, nothing
 * taken out - made from the game's own defaults (D10.cs), with a sky from the
 * sky generator written across the whole day and copied to every weather. The
 * sun and the moon stay the game's. */

const d10 = {
  folder: store.get("d10.folder", ""),
  vibe: store.get("d10.vibe", "mix"),
  packs: [],
  busy: "",
  root: null,
};

// Which looks each kind of sky is rolled from, and how far a style may drift.
const D10_VIBES = [
  ["real", "Realistic", "Blue days, warm sunsets, dark starry nights.", ["classic", "golden", "b:bluesky", "b:optisunny", "b:sensation", "b:bluenight"], 15],
  ["play", "Playful", "Pinks, purples, teals and pastels.", ["pink", "pastel", "neon", "b:pinkdusk", "b:lavenderstars", "b:tealnight", "remix"], 35],
  ["mix", "Surprise me", "Either kind — a new one every time.", null, 25],
];

function d10Pool(vibe) {
  const v = D10_VIBES.find((x) => x[0] === vibe) || D10_VIBES[2];
  const ids = v[3] || [...D10_VIBES[0][3], ...D10_VIBES[1][3]];
  return { ids: ids.filter((id) => MOODS[id] || genStyle(id) || (id === "remix" && genStyles().length)), variation: v[4] };
}

async function d10Load() {
  const res = await request({ op: "d10.list", folder: d10.folder || undefined });
  if (!res) return;
  d10.folder = res.folder;
  d10.packs = res.packs;
  d10Render();
}

async function d10PickFolder() {
  const pick = await request({ op: "host.folderDialog", title: "Where should D10 packs be made?" });
  if (!pick || pick.cancelled) return;
  d10.folder = pick.path; store.set("d10.folder", d10.folder);
  await d10Load();
}

/** Makes one pack: the files, then a sky rolled into the first weather and copied to the rest. */
async function d10Generate() {
  if (d10.busy) return;
  if (tc.info && tc.info.dirty && !(await confirmHost("Discard the unsaved changes to " + fileName(tc.info.path) + "?\n\nThe new pack opens in the Timecycle Editor."))) return;
  const { ids, variation } = d10Pool(d10.vibe);
  const mood = ids[Math.floor(Math.random() * ids.length)];
  const seed = newSeed();
  const look = mood === "remix" ? "Remix" : moodName(mood);
  const step = (text) => { d10.busy = text; d10Render(); };

  step("Reading the game's defaults…");
  const made = await request({ op: "d10.new", folder: d10.folder, name: `D10 ${look} ${seed}`, gta: store.get("newpack.gta", "") || undefined });
  if (!made) { step(""); return; }

  step("Painting the sky…");
  const info = await request({ op: "tc.open", path: made.first });
  if (!info) { step(""); await d10Load(); return; }
  tc.info = info;
  tc.cycle = info.cycles[0] ? info.cycles[0].name : "";
  tc.region = tcDefaultRegion();
  tc.open.clear();
  await tcReload();

  // The generator's own switches, set for a whole new day and put back after.
  const was = { parts: gen.parts, scope: gen.scope, onlyTime: gen.onlyTime, daymode: gen.daymode, keep: gen.keep, variation: gen.variation, blendWith: gen.blendWith, history: gen.history, seed: gen.seed };
  Object.assign(gen, { parts: { sky: true, clouds: true, fog: false, light: false, stars: true }, scope: "all", onlyTime: false, daymode: "cycle", keep: true, variation, blendWith: "" });
  let swatch = null;
  try {
    await genApply(mood, seed, { allTimes: true });
    swatch = genSwatch({ mood, seed });
  } finally {
    Object.assign(gen, was);
  }
  if (!tc.info.dirty) { step(""); toast("The sky couldn't be written to the new pack.", true); await d10Load(); return; }

  step("Copying the sky to every weather…");
  const sib = await request({ op: "tc.siblings", cycle: tc.cycle });
  const done = sib && await request({ op: "tc.matchTo", cycle: tc.cycle, sections: [...new Set(tc.groups.map((g) => g.section))],
    files: sib.files.map((f) => f.path), cycles: sib.otherCycles });
  if (done) { tc.info = done; await tcReload(); }
  await request({ op: "d10.mark", pack: made.pack, look, seed, swatch });
  step("");
  await d10Load();
  if (done) toast(`Made “${fileName(made.pack)}” — ${look} sky, ${made.files} files.`);
}

async function d10Edit(p) {
  show("timecycle");
  await tcOpen(p.first);
}

async function d10Export(p) {
  pk.folder = p.citizen; store.set("pack.folder", pk.folder);
  // The pack's own cloud archive goes in the zip too, if it has one.
  const clouds = await Host.raw({ op: "crpf.target", folder: p.pack });
  pk.rpfs = clouds && clouds.exists ? [clouds.target] : []; pk.scan = null;
  show("pack");
}

function d10Render() {
  if (!d10.root) return;
  d10.root.replaceChildren(h("div.pk", {},
    h("div.pkhead", {},
      h("h2", { text: "D10 packs" }),
      h("p", { text: "A D10 pack is the full look: a real day and night cycle with all the water, grass, bushes and clouds left in. Each click makes a whole new pack from the game's own defaults and gives it a new sky — the sun and moon stay as the game has them." })),
    h("div.pkcard", {},
      h("div.pkrow", {},
        h("div.pklabel", {}, h("b", { text: "Where packs are made" }), h("small", { text: d10.folder || "…", title: d10.folder })),
        h("div.pkbtns", {},
          h("button.btn", { text: "Open", onclick: () => request({ op: "host.openFolder", path: d10.folder }), disabled: !d10.folder }),
          h("button.btn", { text: "Change folder", onclick: d10PickFolder }))),
      h("div.npfield", {}, h("span", { text: "Kind of sky" }),
        h("div.nptypes", {}, D10_VIBES.map(([id, title, text]) =>
          h("button.nptype" + (d10.vibe === id ? ".on" : ""), { onclick: () => { d10.vibe = id; store.set("d10.vibe", id); d10Render(); } },
            h("b", { text: title }), h("span", { text }))))),
      h("div.pkfoot", {},
        h("small", { text: d10.busy || [quotaText("d10"), "The first pack takes a little longer while the game's files are read."].filter(Boolean).join(" · ") }),
        h("button.btn.pink.big", { onclick: d10Generate, disabled: !!d10.busy || !d10.folder }, icon(""), d10.busy ? "Working…" : "Generate random D10"))),
    h("div.pkcard", {},
      h("div.d10head", {}, h("b", { text: "Packs" }), h("small", { text: d10.packs.length ? String(d10.packs.length) : "" })),
      d10.packs.length ? h("div.d10list", {}, d10.packs.map((p) => h("div.d10item", {},
        h("span.d10sw", { style: { background: p.swatch || "var(--line)" } }),
        h("div.pklabel", {}, h("b", { text: p.name }),
          h("small", { text: [p.look, p.seed ? "seed " + p.seed : "", p.made].filter(Boolean).join(" · ") })),
        h("div.pkbtns", {},
          h("button.btn", { text: "Edit", title: "Open this pack in the Timecycle Editor", onclick: () => d10Edit(p) }),
          h("button.btn", { text: "Folder", title: "Open the pack's folder", onclick: () => request({ op: "host.openFolder", path: p.pack }) }),
          h("button.btn", { text: "Add clouds", title: "Add cloud hats and sky from an .rpf to this pack", onclick: async () => { show("cloudrpf"); await crSetPack(p.pack); } }),
          h("button.btn", { text: "Export .zip", title: "Zip this pack to share", onclick: () => d10Export(p) })))))
        : h("div.muted.d10none", { text: "No packs yet — press Generate random D10." })),
    h("small.optnote", { text: "To use a pack, copy its citizen folder over FiveM's (FiveM Application Data\\citizen), then restart FiveM." })));
}

defineView("d10", {
  enter(root) { d10.root = root; d10Render(); d10Load(); },
  toolbar() { return []; },
});
