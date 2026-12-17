"use strict";
/* Export pack: pick a pack folder (often a whole copy of FiveM's citizen
 * folder), see what goes in and what's left out, save a small .zip with only
 * the graphics files. The picking and zipping is done by the app (PackExport.cs). */

const pk = { folder: store.get("pack.folder", ""), rpfs: [], scan: null, busy: "", root: null, names: null, newName: "" };

const mb = (n) => (n >= 1048576 ? (n / 1048576).toFixed(1) + " MB" : Math.max(1, Math.round(n / 1024)) + " KB");

async function pkPickFolder() {
  const pick = await request({ op: "host.folderDialog", title: "Pick your pack's citizen folder (or the folder it's in)" });
  if (!pick || pick.cancelled) return;
  pk.folder = pick.path; store.set("pack.folder", pk.folder);
  await pkScan();
}

async function pkAddRpfs() {
  const pick = await request({ op: "host.openFiles", filter: "rpfmulti", title: "Add .rpf files to the pack (e.g. from FiveM's mods folder)" });
  if (!pick || pick.cancelled) return;
  for (const p of pick.paths) if (!pk.rpfs.includes(p)) pk.rpfs.push(p);
  await pkScan();
}

async function pkScan() {
  if (!pk.folder) { pkRender(); return; }
  pk.busy = "Looking through the folder…"; pkRender();
  const res = await request({ op: "pack.scan", folder: pk.folder, rpfs: pk.rpfs });
  pk.names = await Host.raw({ op: "pack.name", folder: pk.folder });
  pk.busy = "";
  pk.scan = res || null;
  pkRender();
}

/** Names the pack: its timecycle files and weather.xml are renamed together, so the name is what people see. */
async function pkRename() {
  const name = pk.newName.trim();
  if (!name) { toast("Type a name for the pack first.", true); return; }
  const res = await request({ op: "pack.rename", folder: pk.folder, name });
  if (!res) return;
  // Anything open from the old files now lives under the new names.
  for (const r of res.renamed) Recent.rename(r.from, r.to);
  toast(res.renamed.length ? `Named the pack ${res.name} — weather.xml points at the new name.` : `The pack is already called ${res.name}.`);
  pk.newName = "";
  await pkScan();
}

async function pkExport() {
  if (!pk.scan) return;
  // A pack with its own name is saved under it.
  const own = pk.names && pk.names.files && pk.names.files.filter((f) => f.inPack).length === 1 ? pk.names.files.find((f) => f.inPack).file.replace(/\.xml$/i, "") : "";
  const name = own || (fileName(pk.folder.replace(/[\\/]citizen[\\/]?$/i, "")) || "pack").replace(/[^\w\- ]+/g, "") || "pack";
  const pick = await request({ op: "host.saveDialog", filter: "zip", path: name + ".zip" });
  if (!pick || pick.cancelled) return;
  pk.busy = "Zipping…"; pkRender();
  const res = await request({ op: "pack.export", folder: pk.folder, rpfs: pk.rpfs, zip: pick.path });
  pk.busy = "";
  pkRender();
  if (!res) return;
  toast(`Saved ${fileName(res.zip)} — ${mb(res.size)}`);
  Host.raw({ op: "host.showFile", path: res.zip });
}

function pkRender() {
  const root = pk.root;
  if (!root) return;
  const s = pk.scan;
  root.replaceChildren(h("div.pk", {},
    h("div.pkhead", {},
      h("h2", { text: "Export pack" }),
      h("p", { text: "Makes a small .zip of your pack to share: everything in citizen\\common (timecycles, clouds, weather.xml, effects, shader files…), plus any .rpf files you add. FiveM's own program files, the tool's backups and leftover .bak/.tmp files stay out." })),

    h("div.pkcard", {},
      h("div.pkrow", {},
        h("div.pklabel", {}, h("b", { text: "1. Pack folder" }), h("small", { text: pk.folder || "Not picked yet" })),
        h("button.btn", { onclick: pkPickFolder }, icon(""), pk.folder ? "Change…" : "Pick folder…")),
      h("div.pkrow", {},
        h("div.pklabel", {}, h("b", { text: "2. .rpf files (optional)" }),
          h("small", { text: pk.rpfs.length ? pk.rpfs.map(fileName).join(", ") : "Any other .rpf the pack needs. Its clouds are added by themselves." })),
        h("div.pkbtns", {},
          pk.rpfs.length ? h("button.btn.ghost", { text: "Clear", onclick: () => { pk.rpfs = []; pkScan(); } }) : null,
          h("button.btn", { onclick: pkAddRpfs, disabled: !pk.folder }, icon(""), "Add .rpf…")))),

    s && !pk.busy && pk.names ? pkNameCard() : null,

    s && !pk.busy ? h("div.pkcard", {},
      h("div.pkrow", {},
        h("div.pklabel", {}, h("b", { text: s.clouds && s.clouds.length ? "The pack's clouds go in too" : "No clouds of its own" }),
          h("small.wrap", { text: s.clouds && s.clouds.length
            ? `${s.clouds.join(", ")} from the mods folder beside citizen — in the zip as mods\\, with a note on where it goes. Send the zip, not only the citizen folder, or the other person gets the sky without the clouds.`
            : "There's no cloud archive in a mods folder beside this citizen folder, so the pack uses the game's clouds. Put clouds on it with Clouds from an archive and they're exported with it." }))))
      : null,

    pk.busy ? h("div.pkcard.center", {}, h("div.spinner"), h("div", { text: pk.busy })) :
    s ? h("div.pkcard", {},
      h("div.pkstats", {},
        h("div.stat.in", {}, h("b", { text: mb(s.bytes) }), h("span", { text: `${s.files} files go in the zip` })),
        h("div.stat", {}, h("b", { text: mb(s.leftOutBytes) }), h("span", { text: `FiveM program files left out (${s.leftOutFiles})` })),
        h("div.stat", {}, h("b", { text: mb(s.junkBytes) }), h("span", { text: `backups and .bak/.tmp leftovers left out (${s.junkFiles})` }))),
      s.biggest.length ? h("div.pkbig", {}, h("small", { text: "Biggest files in the pack" }),
        s.biggest.map((f) => h("div", {}, h("span", { text: f.path }), h("b", { text: mb(f.size) })))) : null,
      h("div.pkfoot", {},
        h("small", { text: "The zip is usually much smaller than this — XML files compress well." }),
        h("button.btn.pink.big", { onclick: pkExport }, icon(""), "Save pack .zip…"))) : null));
}

/** The pack's name: the timecycle file(s) its weather list uses, which is how players tell packs apart. */
function pkNameCard() {
  const n = pk.names;
  const files = (n.files || []).filter((f) => f.inPack);
  const now = files.map((f) => f.file).join(", ");
  const input = h("input.field", { value: pk.newName, maxlength: "40", spellcheck: "false", placeholder: "e.g. HolyRealistic", style: { flex: "1", minWidth: "0" },
    oninput: (ev) => { const v = ev.target.value.replace(/[^A-Za-z0-9_\- ]/g, ""); if (v !== ev.target.value) ev.target.value = v; pk.newName = v; },
    onkeydown: (ev) => { if (ev.key === "Enter") pkRename(); } });
  return h("div.pkcard", {},
    h("div.pkrow", {},
      h("div.pklabel", {}, h("b", { text: "3. Pack name" }),
        h("small.wrap", { text: !n.hasWeather
          ? "This pack has no weather list (weather.xml), so it uses the game's own timecycle names and can't be named. A pack made with New pack has one."
          : files.length
            ? `People tell which pack this is by its timecycle file: right now ${now}. A new name renames ${files.length === 1 ? "that file" : "those files"} and points weather.xml at ${files.length === 1 ? "it" : "them"}, so the two always match.`
            : "None of the timecycle files the weather list uses are in this pack, so there's nothing to name." }))),
    n.hasWeather && files.length ? h("div.pkrow", {},
      h("div", { style: { display: "flex", gap: "8px", flex: "1" } }, input,
        h("button.btn.pink", { onclick: pkRename }, "Name the pack"))) : null,
    n.hasWeather && files.length > 1 ? h("small.optnote", { text: "This pack uses more than one timecycle file, so each becomes NAME_<old name>.xml." }) : null);
}

defineView("pack", {
  enter(root) { pk.root = root; if (pk.folder && !pk.scan) pkScan(); else pkRender(); },
  toolbar() { return []; },
});
