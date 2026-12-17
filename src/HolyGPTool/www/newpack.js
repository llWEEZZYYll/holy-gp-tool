"use strict";
/* New pack: a whole graphics pack from nothing. Give it a name, a place and a
 * type; the app (NewPack.cs) writes a timecycle for every weather with a
 * neutral starting look, and the first one opens in the Timecycle Editor to be
 * coloured from a photo or by hand. */

const np = {
  name: "My pack",
  folder: store.get("newpack.folder", ""),
  mode: store.get("newpack.mode", "cycle"),
  same: store.get("newpack.same", false),   // every weather shares one look
  gta: store.get("newpack.gta", ""),         // GTA V folder: its default weather files are the starting point
  gtaLooked: false,
  busy: false,
  clouds: "",          // an .rpf whose clouds go on the new pack (left where it is - nothing is saved first)
  made: null,          // the last pack.new reply
  root: null,
};

const NP_TYPES = [
  ["cycle", "Day & night", "The sky and light change through the day, like the normal game."],
  ["day", "All day", "Looks like midday at every time, whatever the server clock says."],
  ["night", "All night", "Looks like night at every time, whatever the server clock says."],
];

async function npPickFolder() {
  const pick = await request({ op: "host.folderDialog", title: "Where should the new pack's folder be made?" });
  if (!pick || pick.cancelled) return;
  np.folder = pick.path; store.set("newpack.folder", np.folder);
  npRender();
}

/** Finds GTA V the first time the screen opens (FiveM's setting, then the usual places). */
async function npFindGta() {
  if (np.gtaLooked) return;
  np.gtaLooked = true;
  const res = await Host.raw({ op: "pack.findGta", folder: np.gta || undefined });
  if (res && res.ok && res.path) np.gta = res.path;
  else if (np.gta) {
    const again = await Host.raw({ op: "pack.findGta" });
    np.gta = again && again.path ? again.path : "";
  }
  store.set("newpack.gta", np.gta);
  npRender();
}

async function npPickGta() {
  const pick = await request({ op: "host.folderDialog", title: "Pick your GTA V folder (the one with GTA5.exe in it)" });
  if (!pick || pick.cancelled) return;
  const res = await request({ op: "pack.findGta", folder: pick.path });
  if (!res) return;
  if (!res.path) { toast("That isn't a GTA V folder — it needs GTA5.exe and common.rpf in it.", true); return; }
  np.gta = res.path; store.set("newpack.gta", np.gta);
  npRender();
}

/** The .rpf whose clouds the new pack gets (picked, or dropped on the window). */
function npSetClouds(path) {
  np.clouds = path || "";
  npRender();
  if (path) toast(`${fileName(path)}'s clouds go on the pack when it's made.`);
}

async function npPickClouds() {
  const pick = await request({ op: "host.openDialog", filter: "rpf", title: "Pick an archive with clouds in it (usually clouds.rpf)" });
  if (pick && !pick.cancelled) npSetClouds(pick.path);
}

async function npCreate() {
  if (np.busy) return;
  const name = np.name.trim();
  if (!name) { toast("Give the pack a name first.", true); return; }
  if (!np.gta) { await npPickGta(); if (!np.gta) return; }
  if (!np.folder) { await npPickFolder(); if (!np.folder) return; }
  np.busy = true; npRender();
  const res = await request({ op: "pack.new", folder: np.folder, name, mode: np.mode, sameLook: np.same || np.mode !== "cycle", gta: np.gta });
  np.busy = false;
  if (!res) { npRender(); return; }
  np.made = res;
  // The picked clouds go on, lit the way the game lights them - kept to one look for an
  // all-day or all-night pack, at full strength, so night clouds aren't thin and flat.
  let clouds = "";
  if (np.clouds) {
    np.busy = true; npRender();
    const put = await request({ op: "crpf.replace", source: np.clouds, pack: res.pack, entries: [], gta: np.gta });
    const night = typeof cr === "undefined" ? true : cr.night, stars = typeof cr === "undefined" ? false : cr.stars;
    const lit = put ? await request({ op: "crpf.gameLight", pack: res.pack, gta: np.gta, hold: np.mode === "cycle" ? undefined : np.mode, night, stars }) : null;
    np.busy = false;
    clouds = put ? `, clouds from ${fileName(np.clouds)}${lit ? " lit like the game" : ""}` : " (the clouds couldn't be added — use Clouds from an archive)";
  }
  npRender();
  toast(`Made "${name}" — ${res.files} weather files${clouds}. Opening the first one…`);
  show("timecycle");
  await tcOpen(res.first);
}

function npRender() {
  if (!np.root) return;
  const nameIn = h("input.field", { value: np.name, maxlength: "60", spellcheck: "false", placeholder: "Pack name",
    oninput: (ev) => { np.name = ev.target.value; } });
  nameIn.onkeydown = (ev) => { if (ev.key === "Enter") npCreate(); };
  const made = np.made;
  np.root.replaceChildren(h("div.pk", {},
    h("div.pkhead", {},
      h("h2", { text: "New pack" }),
      h("p", { text: "Start a graphics pack from nothing. You don't need an existing citizen folder or timecycle — the tool starts from the game's own default look, read from your GTA V, so the sun, moon and lighting begin exactly as in the normal game. Then it opens the pack for you to colour." })),
    h("div.pkcard", {},
      h("label.npfield", {}, h("span", { text: "Pack name" }), nameIn),
      h("div.pkrow", {},
        h("div.pklabel", {}, h("b", { text: "Where to make it" }),
          h("small", { text: np.folder ? np.folder + "\\" + (np.name.trim() || "…") : "No folder picked yet", title: np.folder })),
        h("div.pkbtns", {}, h("button.btn", { text: np.folder ? "Change…" : "Pick a folder…", onclick: npPickFolder }))),
      h("div.pkrow", {},
        h("div.pklabel", {}, h("b", { text: "GTA V folder" }),
          h("small", { text: np.gta || "Not found yet — pick the folder with GTA5.exe in it", title: np.gta })),
        h("div.pkbtns", {}, h("button.btn", { text: np.gta ? "Change…" : "Pick GTA V…", onclick: npPickGta }))),
      h("div.npfield", {}, h("span", { text: "Pack type" }),
        h("div.nptypes", {}, NP_TYPES.map(([id, title, text]) =>
          h("button.nptype" + (np.mode === id ? ".on" : ""), { onclick: () => { np.mode = id; store.set("newpack.mode", id); npRender(); } },
            h("b", { text: title }), h("span", { text }))))),
      h("div.pkrow", {},
        h("div.pklabel", {}, h("b", { text: "Clouds (optional)" }),
          h("small", { text: np.clouds || "Pick a cloud pack (.rpf), or drop one on this window — its clouds go on the new pack, lit like the game. Nothing needs saving first.", title: np.clouds })),
        h("div.pkbtns", {},
          np.clouds ? h("button.btn.ghost", { text: "Clear", onclick: () => npSetClouds("") }) : null,
          h("button.btn", { text: np.clouds ? "Change…" : "Pick an .rpf…", onclick: npPickClouds }))),
      h("label.check", { title: "Off: rain is grey, fog is foggy, storms are dark - like the normal game. On: all 15 weathers get the same clear look, so the pack never changes with the server's weather." },
        h("input", { type: "checkbox", checked: np.same || np.mode !== "cycle", disabled: np.mode !== "cycle",
          onchange: (ev) => { np.same = ev.target.checked; store.set("newpack.same", np.same); } }),
        np.mode === "cycle" ? "Every weather looks the same (rain and fog don't change the look)" : "Every weather looks the same (always, for all-day and all-night packs)")),
    h("div.pkfoot", {},
      h("small", { text: "Makes <name>\\citizen\\common\\data\\timecycle with a file for each of the game's weathers. The first pack takes a little longer while the game's files are read." }),
      h("button.btn.pink.big", { onclick: npCreate, disabled: np.busy }, icon(""), np.busy ? "Reading the game's defaults…" : "Create pack")),
    made ? h("div.pkcard.npdone", {},
      h("div", {}, "Last pack made: ", h("b", { text: fileName(made.pack) })),
      h("ol.npsteps", {},
        h("li", { text: "Colour it in the Timecycle Editor: match a sky photo, or set the colours by hand." }),
        h("li", { text: "Click “Make other weathers match” so every weather gets the same look, and save." }),
        h("li", { text: "To use it, copy the pack's citizen folder over FiveM's (FiveM Application Data\\citizen), or zip it with Export pack to share." }),
        h("li", { text: "If FiveM still has another pack's weather list (citizen\\common\\data\\levels\\gta5\\weather.xml), delete that file first — it tells the game to use the old pack's timecycle and ignore these." })),
      h("div.pkbtns", {},
        h("button.btn", { text: "Open the pack folder", onclick: () => request({ op: "host.openFolder", path: made.pack }) }),
        h("button.btn", { text: "Open its timecycle", onclick: async () => { show("timecycle"); await tcOpen(made.first); } }))) : null));
}

defineView("newpack", {
  enter(root) { np.root = root; npRender(); npFindGta(); },
  toolbar() { return []; },
});
