"use strict";
/* Lightning: adds lightning to the pack the open timecycle belongs to, or changes
 * the lightning it has. The app does the work (Lightning.cs): the pack's weather
 * list gets <Lightning value="true"/> and the lightning settings file gets how
 * often it strikes, the colour, the bolt, the flash in the clouds and the shake. */

const LT_OFTEN = [[6000, "rare"], [2200, "now and then"], [1000, "often"], [400, "very often"], [120, "constant"]];

const lt = {
  on: true,
  rgb: store.get("lightning.rgb", [0.71, 0.68, 0.82]),
  often: store.get("lightning.often", 1),      // index into LT_OFTEN
  bolt: store.get("lightning.bolt2", 20),
  flash: store.get("lightning.flash", 100),
  shake: store.get("lightning.shake", 10),     // %
  screenFlash: store.get("lightning.screenFlash", false),   // light up the whole screen on a strike
  info: null,
  forPath: "",
  busy: false,
};

const LT_COLOURS = [
  ["White", [1, 1, 1]], ["Pale violet", [0.71, 0.68, 0.82]], ["Blue", [0.15, 0.35, 1]], ["Purple", [0.6, 0.25, 1]],
  ["Pink", [1, 0.4, 0.75]], ["Red", [1, 0.12, 0.12]], ["Gold", [1, 0.8, 0.25]], ["Green", [0.3, 1, 0.45]],
];

/** What the open file's pack has now; the controls start from its lightning if it has some. */
async function lightningLoad() {
  if (!tc.info || !tc.info.path) { lt.info = null; return; }
  if (lt.forPath === tc.info.path && lt.info) return;
  lt.forPath = tc.info.path;
  const res = await Host.raw({ op: "lightning.info", path: tc.info.path });
  lt.info = res && res.ok ? res : null;
  const i = lt.info;
  if (i && i.hasFile) {
    if (i.rgb) lt.rgb = i.rgb;
    if (i.chance != null) lt.often = LT_OFTEN.reduce((best, [c], k) => (Math.abs(Math.log(c / i.chance)) < Math.abs(Math.log(LT_OFTEN[best][0] / i.chance)) ? k : best), 0);
    if (i.bolt != null) lt.bolt = Math.min(200, Math.round(i.bolt));
    if (i.flash != null) lt.flash = Math.round(i.flash);
    if (i.shake != null) lt.shake = Math.round(i.shake * 100);
    if (i.screenFlash != null && i.on) lt.screenFlash = i.screenFlash;
  }
  if (i && i.hasList && i.on != null) lt.on = i.on || !i.hasFile;
  renderLightning();
}

async function lightningApply(on) {
  if (!tc.info || lt.busy) return;
  let gta = store.get("newpack.gta", "");
  const found = await Host.raw({ op: "pack.findGta", folder: gta || undefined });
  gta = found && found.path ? found.path : ((await Host.raw({ op: "pack.findGta" })) || {}).path || "";
  if (!gta) {
    const pick = await request({ op: "host.folderDialog", title: "Pick your GTA V folder (the one with GTA5.exe in it) — the lightning starts from the game's own files" });
    if (!pick || pick.cancelled) return;
    const ok = await request({ op: "pack.findGta", folder: pick.path });
    if (!ok || !ok.path) { toast("That isn't a GTA V folder — it needs GTA5.exe and common.rpf in it.", true); return; }
    gta = ok.path;
  }
  store.set("newpack.gta", gta);
  lt.busy = true; renderLightning();
  const res = await request({ op: "lightning.apply", path: tc.info.path, gta, on, chance: LT_OFTEN[lt.often][0],
    rgb: lt.rgb, bolt: lt.bolt, flash: lt.flash, shake: lt.shake / 100, screenFlash: lt.screenFlash });
  lt.busy = false;
  if (!res) { renderLightning(); return; }
  lt.info = null; lt.forPath = "";
  await lightningLoad();
  renderLightning();
  toast(on ? "Lightning is on in the pack's weather list (Lightning value=\"true\") and its look is saved. Restart FiveM to see it."
    : "Lightning is switched off in the pack's weather list. Restart FiveM to see it.");
}

function renderLightning() {
  const box = $("tcLightning");
  if (!box) return;
  if (!tc.info) { box.replaceChildren(); return; }
  const i = lt.info;
  const inPack = !i || i.inPack;
  const isOn = !!(i && i.on);
  const sw = h("button.swatch.snsw", { title: "Pick the lightning's colour", style: { background: rgbToHex(lt.rgb) } });
  sw.onclick = (ev) => { ev.stopPropagation(); openPicker(sw, lt.rgb, (next) => { lt.rgb = next.map((v) => Math.max(0, Math.min(1, v))); store.set("lightning.rgb", lt.rgb); renderLightning(); }); };
  const slider = (label, key, min, max, step, show, title) => h("label.genslider", { title },
    h("span", {}, label, h("b", { text: show(lt[key]) })),
    h("input", { type: "range", min, max, step, value: lt[key],
      oninput: (ev) => { lt[key] = +ev.target.value; store.set("lightning." + (key === "bolt" ? "bolt2" : key), lt[key]); ev.target.previousSibling.lastChild.textContent = show(lt[key]); } }));

  box.replaceChildren(
    h("div.sidehead", {}, "Lightning", i && i.hasList ? h("span.count", { text: isOn ? "on" : "off" }) : null),
    h("div.gen.snbox", {},
      h("div.snrow", {}, sw, h("div.sncols", {}, LT_COLOURS.map(([name, rgb]) =>
        h("button.snchip", { title: name, style: { background: rgbToHex(rgb) },
          onclick: () => { lt.rgb = rgb.slice(); store.set("lightning.rgb", lt.rgb); renderLightning(); } })))),
      slider("How often", "often", "0", String(LT_OFTEN.length - 1), "1", (v) => LT_OFTEN[v][1], "How often lightning strikes"),
      slider("Bolt", "bolt", "0", "200", "5", (v) => (v <= 0 ? "no bolt" : v < 15 ? "faint (" + v + ")" : v <= 60 ? "clear (" + v + ")" : "very bright (" + v + ")"),
        "How bright the bolt itself is. Around 20 is a clear bolt; at 0 there's no visible bolt."),
      slider("Flash in the clouds", "flash", "0", "200", "10", (v) => (v <= 0 ? "none" : v + "%"), "How strongly a strike lights up the clouds"),
      slider("Camera shake", "shake", "0", "100", "5", (v) => (v <= 0 ? "none" : v + "%"), "How much the camera shakes on a strike"),
      h("label.check", { title: "On: a strike lights up the whole screen for a moment, like the normal game. Off: you get the bolt and the glow in the clouds, but the picture doesn't flash." },
        h("input", { type: "checkbox", checked: lt.screenFlash, onchange: (ev) => { lt.screenFlash = ev.target.checked; store.set("lightning.screenFlash", lt.screenFlash); } }),
        "Flash the whole screen on a strike"),
      h("button.btn.pink.genroll", { onclick: () => lightningApply(true), disabled: lt.busy || !inPack },
        h("span", { text: "⚡ " }), lt.busy ? "Saving lightning…" : isOn ? "Update the pack's lightning" : "Add lightning to this pack"),
      isOn ? h("button.btn.wide", { onclick: () => lightningApply(false), disabled: lt.busy, title: "Sets Lightning back to false in the pack's weather list. The lightning's look is kept for next time." },
        "Turn lightning off") : null,
      h("div.genhint", { text: !inPack
        ? "Lightning is added to a pack: open a timecycle that's inside one (…\\citizen\\common\\data\\timecycle), or make a pack with New pack."
        : (isOn ? "This pack has lightning on — change the settings and update it. " : "") +
          "Adding lightning sets <Lightning value=\"true\"/> for " + (i && i.hasList ? (i.weathers === 1 ? "the pack's weather" : "every weather in the pack's list") : "every weather (the pack gets the game's weather list)") +
          " and saves the look in effects\\vfxlightningsettings.xml" + (i && i.hasFile ? ", keeping the rest of the pack's own lightning file" : ", starting from the game's own") +
          ". Anything replaced is kept in the backups folder." })));
}
