"use strict";
/* Rain colour: gives the rain of the pack the open timecycle belongs to a colour.
 * The app does the work (Rain.cs): the six rain files (drops, mist and splashes,
 * for rain and for thunderstorms) get the colour, starting from the game's own
 * read from GTA V. Nothing else in the pack changes; the rain shows whenever the
 * weather is one that rains. */

const rn = {
  rgb: store.get("rain.rgb", [0.3, 0.6, 1]),
  opacity: store.get("rain.opacity", 40),      // % solid (the game's is 20)
  strength: store.get("rain.strength", 70),    // % of the drop that is its colour (the game's is 10)
  size: store.get("rain.size", 100),           // % of the game's drop
  amount: store.get("rain.amount", 60),             // % : how hard it rains when rain is on
  info: null,
  forPath: "",
  busy: false,
};

const RAIN_COLOURS = [
  ["Blue", [0.3, 0.6, 1]], ["Ice", [0.7, 0.9, 1]], ["Purple", [0.65, 0.3, 1]], ["Pink", [1, 0.4, 0.75]],
  ["Red", [1, 0.15, 0.15]], ["Gold", [1, 0.8, 0.25]], ["Green", [0.3, 1, 0.45]], ["White", [1, 1, 1]],
];

const rainAmountName = (v) => (v <= 25 ? "drizzle" : v <= 55 ? "light" : v <= 80 ? "steady" : "heavy") + " (" + v + "%)";

async function rainLoad() {
  if (!tc.info || !tc.info.path) { rn.info = null; return; }
  if (rn.forPath === tc.info.path && rn.info) return;
  rn.forPath = tc.info.path;
  const res = await Host.raw({ op: "rain.info", path: tc.info.path });
  rn.info = res && res.ok ? res : null;
  if (rn.info && rn.info.own && rn.info.rgb) {
    rn.rgb = rn.info.rgb.map((v) => Math.max(0, Math.min(1, v)));
    if (rn.info.opacity != null) rn.opacity = Math.round(rn.info.opacity * 100);
    if (rn.info.strength != null) rn.strength = Math.round(rn.info.strength * 100);
  }
  if (rn.info && rn.info.mode === "always" && rn.info.amount) rn.amount = Math.round(rn.info.amount * 100);
  renderRain();
}

/** GTA V is where the starting rain files come from; asks for it once if it isn't found. */
async function rainGta() {
  let gta = store.get("newpack.gta", "");
  const found = await Host.raw({ op: "pack.findGta", folder: gta || undefined });
  gta = found && found.path ? found.path : ((await Host.raw({ op: "pack.findGta" })) || {}).path || "";
  if (!gta) {
    const pick = await request({ op: "host.folderDialog", title: "Pick your GTA V folder (the one with GTA5.exe in it) — the rain starts from the game's own files" });
    if (!pick || pick.cancelled) return "";
    const ok = await request({ op: "pack.findGta", folder: pick.path });
    if (!ok || !ok.path) { toast("That isn't a GTA V folder — it needs GTA5.exe and common.rpf in it.", true); return ""; }
    gta = ok.path;
  }
  store.set("newpack.gta", gta);
  return gta;
}

async function rainApply(reset) {
  if (!tc.info || rn.busy) return;
  if (reset && !(await confirmHost("Put the game's normal rain back in this pack?"))) return;
  const gta = await rainGta();
  if (!gta) return;
  rn.busy = true; renderRain();
  const res = await request({ op: "rain.apply", path: tc.info.path, gta, rgb: rn.rgb, opacity: rn.opacity / 100, strength: rn.strength / 100, size: rn.size / 100, reset: !!reset });
  rn.busy = false;
  rn.info = null; rn.forPath = "";
  if (res) toast(reset
    ? "The pack's rain is the game's own again. Restart FiveM to see it."
    : res.written.length ? `Rain coloured — ${res.written.length} rain file${res.written.length === 1 ? "" : "s"} written. Restart FiveM to see it (rain has to be on, or the weather a rainy one).`
      : "The pack's rain is already like that.");
  await rainLoad();
  renderRain();
}

const RAIN_MODES = [["always", "On"], ["game", "Auto"], ["off", "Off"]];

/** Rain on, off or left to the server's weather, for the whole pack (Rain.SetMode). */
async function rainMode(mode) {
  if (!tc.info || rn.busy) return;
  const gta = await rainGta();
  if (!gta) return;
  rn.busy = true; renderRain();
  const res = await request({ op: "rain.mode", path: tc.info.path, gta, mode, amount: rn.amount / 100 });
  rn.busy = false;
  if (res && rn.info) { rn.info.mode = res.mode; rn.info.amount = res.amount; }
  renderRain();
  if (res) toast(mode === "always" ? `Rain is on — it rains in every weather (${rn.amount}%). Restart FiveM to see it.`
    : mode === "off" ? "Rain is off — no weather in this pack rains now. Restart FiveM to see it."
      : "Rain is on Auto — it rains when the weather is rain or thunder, like the normal game. Restart FiveM to see it.");
}

function renderRain() {
  const box = $("tcRain");
  if (!box) return;
  if (!tc.info) { box.replaceChildren(); return; }
  const i = rn.info;
  const inPack = !i || i.inPack;
  const sw = h("button.swatch.snsw", { title: "Pick the rain's colour", style: { background: rgbToHex(rn.rgb) } });
  sw.onclick = (ev) => { ev.stopPropagation(); openPicker(sw, rn.rgb, (next) => { rn.rgb = next.map((v) => Math.max(0, Math.min(1, v))); store.set("rain.rgb", rn.rgb); renderRain(); }); };
  const slider = (label, key, min, max, step, show, title) => h("label.genslider", { title },
    h("span", {}, label, h("b", { text: show(rn[key]) })),
    h("input", { type: "range", min, max, step, value: rn[key],
      oninput: (ev) => { rn[key] = +ev.target.value; store.set("rain." + key, rn[key]); ev.target.previousSibling.lastChild.textContent = show(rn[key]); } }));

  box.replaceChildren(
    h("div.sidehead", { text: "Rain" }),
    h("div.gen.snbox", {},
      h("div.genseg", {}, h("small", { text: "Rain in this pack" }),
        h("div.seg2", {}, RAIN_MODES.map(([id, text]) => h("button" + (i && i.mode === id ? ".on" : ""), { text, disabled: rn.busy || !inPack,
          title: id === "always" ? "It rains in every weather, whatever the server sets (weathers that snow keep their snow)"
            : id === "off" ? "It never rains in this pack, even when the server's weather is rain or thunder"
              : "Like the normal game: it rains when the server's weather is rain or thunder",
          onclick: () => rainMode(id) })))),
      i && i.mode === "always" ? h("label.genslider", { title: "100% is the game's full rain. Let go of the slider to apply it." },
        h("span", {}, "How much rain", h("b", { text: rainAmountName(rn.amount) })),
        h("input", { type: "range", min: "10", max: "100", step: "5", value: rn.amount,
          oninput: (ev) => { rn.amount = +ev.target.value; store.set("rain.amount", rn.amount); ev.target.previousSibling.lastChild.textContent = rainAmountName(rn.amount); },
          onchange: () => rainMode("always") })) : null,
      h("div.gennatural", {}, h("small.rnlabel", { text: "Rain colour" })),
      h("div.snrow", {}, sw, h("div.sncols", {}, RAIN_COLOURS.map(([name, rgb]) =>
        h("button.snchip", { title: name, style: { background: rgbToHex(rgb) },
          onclick: () => { rn.rgb = rgb.slice(); store.set("rain.rgb", rn.rgb); renderRain(); } })))),
      slider("How coloured", "strength", "10", "100", "5", (v) => v + "%", "A raindrop is mostly see-through. This is how much of it is your colour: the game's own rain is 10%, which hardly shows a colour at all."),
      slider("How solid", "opacity", "10", "100", "5", (v) => v + "%", "How solid each drop looks. The game's rain is 20%."),
      slider("Drop size", "size", "50", "300", "10", (v) => v + "%", "100% is the game's normal raindrop"),
      h("button.btn.pink.genroll", { onclick: () => rainApply(false), disabled: rn.busy || !inPack },
        icon(""), rn.busy ? "Colouring the rain…" : i && i.own ? "Update the pack's rain" : "Colour this pack's rain"),
      i && i.own ? h("button.btn.wide", { text: "Back to the game's rain", onclick: () => rainApply(true), disabled: rn.busy }) : null,
      h("div.genhint", { text: !inPack
        ? "Rain is coloured for a pack: open a timecycle that's inside one (…\\citizen\\common\\data\\timecycle), or make a pack with New pack."
        : "On, Auto and Off change straight away (Auto = it rains when the server's weather is rain or thunder). The colour is for the drops, the mist and the splashes on the ground, in rain and in thunderstorms, and is applied with the button. Anything replaced is kept in the backups folder." })));
}
