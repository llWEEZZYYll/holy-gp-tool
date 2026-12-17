"use strict";
/* Make other weathers match: copies the open weather's values (all regions,
 * the chosen sections) onto other weathers - other cycles in this file and the
 * other timecycle files in the same folder - so in game every weather looks
 * the same. */

async function tcMatchDialog() {
  if (!tc.info) return;
  const sib = await request({ op: "tc.siblings", cycle: tc.cycle });
  if (!sib) return;
  const sections = [...new Set(tc.groups.map((g) => g.section))];
  const pickSec = new Set(sections);
  const pickFile = new Set(sib.files.map((f) => f.path));
  const pickCycle = new Set(sib.otherCycles);
  const count = () => pickFile.size + pickCycle.size;

  const overlay = h("div.modalwrap", { onclick: (ev) => { if (ev.target === overlay) overlay.remove(); } });

  const tick = (set, key, label, sub) => h("label.pick" + (set.has(key) ? ".on" : ""), {},
    h("input", { type: "checkbox", checked: set.has(key), onchange: (ev) => { if (ev.target.checked) set.add(key); else set.delete(key); render(); } }),
    h("span", {}, h("b", { text: label }), sub ? h("small", { text: sub }) : null));

  function render() {
    const allFiles = pickFile.size === sib.files.length;
    const n = count();
    overlay.replaceChildren(h("div.modal", {},
      h("div.mhead", {}, icon(""), h("div", {},
        h("h2", { text: `Make other weathers look like ${tc.cycle}` }),
        h("small", { text: `From ${fileName(tc.info.path)} — every region (Global & Urban), including unsaved changes.` }))),

      h("div.msec", {}, h("div.mlabel", { text: "What to copy" }),
        h("div.picks", {}, sections.map((sec) => tick(pickSec, sec, sec)))),

      sib.otherCycles.length ? h("div.msec", {}, h("div.mlabel", { text: "Other weathers in this file" }),
        h("div.picks", {}, sib.otherCycles.map((c) => tick(pickCycle, c, c)))) : null,

      h("div.msec", {},
        h("div.mlabel", {}, `Other timecycle files in this folder (${sib.files.length})`,
          sib.files.length ? h("button.linkbtn", {
            text: allFiles ? "Untick all" : "Tick all",
            onclick: () => { if (allFiles) pickFile.clear(); else sib.files.forEach((f) => pickFile.add(f.path)); render(); },
          }) : null),
        sib.files.length
          ? h("div.picks.files", {}, sib.files.map((f) => tick(pickFile, f.path, f.name, f.cycles.join(", "))))
          : h("div.muted", { text: "No other timecycle files next to this one. Open the weather from your pack's timecycle folder to see the others." })),

      h("div.mnote", {}, icon(""),
        h("span", { text: `${fileName(tc.info.path)} is saved as well, so it matches in game too. Each file that changes is backed up once first, in Holy GP Tool's own backups folder.` })),

      h("div.mfoot", {},
        h("button.btn", { text: "Cancel", onclick: () => overlay.remove() }),
        h("button.btn.pink", { disabled: !n || !pickSec.size, onclick: run },
          icon(""), `Copy to ${n} weather${n === 1 ? "" : "s"}`))));
  }

  async function run() {
    const n = count();
    const what = pickSec.size === sections.length ? "whole look" : [...pickSec].join(", ");
    if (!(await confirmHost(`Copy ${tc.cycle}'s ${what} onto ${n} weather${n === 1 ? "" : "s"}?\n\nFiles are backed up first.`))) return;
    overlay.querySelector(".mfoot").replaceChildren(h("div.spinner"));
    const res = await request({ op: "tc.matchTo", cycle: tc.cycle, sections: [...pickSec], files: [...pickFile], cycles: [...pickCycle] });
    if (!res) { render(); return; }
    tc.info = res;
    await tcReload();
    refreshToolbar();
    const bad = res.results.filter((r) => r.error);
    const good = res.results.length - bad.length;
    overlay.querySelector(".modal").replaceChildren(
      h("div.mhead", {}, icon(""), h("div", {}, h("h2", { text: "Done" }),
        h("small", { text: `${good} weather${good === 1 ? "" : "s"} now match ${tc.cycle}.` }))),
      h("div.results", {}, res.results.map((r) => h("div.res" + (r.error ? ".bad" : ""), {},
        h("b", { text: r.target }), h("span", { text: r.error ? r.error : r.saved ? "saved" : `${r.changed} setting${r.changed === 1 ? "" : "s"} changed` })))),
      h("div.mfoot", {}, h("button.btn.pink", { text: "Close", onclick: () => overlay.remove() })));
  }

  render();
  document.body.append(overlay);
}
