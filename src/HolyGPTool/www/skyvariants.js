"use strict";
/* New skies from an archive ("Clouds from an archive"): the open archive's real clouds -
 * wispy edges, dense cores, real shading - in other patterns and amounts, saved as a new
 * archive with the account's clouds (Clouds\CloudVariants.cs). Real cloud archives are what
 * look right in game, so changing one keeps everything that makes it work. */

const sv = { busy: "", mixWith: store.get("sv.mixWith", "") };

const SV_KINDS = [
  ["scattered", "Scattered", "Fewer, separate clouds — the thin parts go, the rest keep their soft edges"],
  ["thick", "Thicker", "More solid clouds"],
  ["light", "Lighter", "Thinner, lighter clouds"],
  ["bigger", "Bigger clouds", "The clouds blown up, joined up round the sky with no seam"],
  ["shifted", "Shifted", "The same clouds moved half way round the sky"],
  ["flipped", "Flipped", "Turned upside down — other clouds overhead and on the horizon"],
];

async function svMake(kind) {
  if (!cr.source || sv.busy) return;
  if (kind === "mix" && !sv.mixWith) { toast("Pick the clouds to mix in first.", true); return; }
  sv.busy = kind; crRender();
  const res = await request({ op: "crpf.variant", path: cr.source, kind, with: kind === "mix" ? sv.mixWith : undefined });
  sv.busy = "";
  if (res) {
    toast(`Made “${res.name}” and saved it to your clouds — it's open now, ready to add to a pack.`);
    await crLibrary();
    await crOpen(res.path);
  } else crRender();
}

function svCard() {
  if (!cr.items || !cr.items.some((i) => i.kind === "hat")) return null;
  const others = (cr.library || []).filter((a) => a.path !== cr.source);
  return h("div.pkcard", {},
    h("div.pkrow", {},
      h("div.pklabel", {}, h("b", { text: "Make a new sky from these clouds" }),
        h("small.wrap", { text: "The same real clouds in another pattern or amount, saved as a new cloud archive. Real cloud archives are what look right in game, so changing one keeps their soft edges, dense middles and real shading." }))),
    h("div.crlib", {}, SV_KINDS.map(([id, text, hint]) =>
      h("button.nptype" + (sv.busy === id ? ".on" : ""), { title: hint, disabled: !!sv.busy, onclick: () => svMake(id) },
        h("b", { text: sv.busy === id ? "Making…" : text }), h("span", { text: hint })))),
    others.length ? h("div.npfield", {}, h("span", { text: "Mix with another archive's clouds" }),
      h("small.optnote", { text: "Its clouds are laid over these: where they're thicker they show, with their own shading — like cumulus with mackerel ripples between." }),
      h("div.pkrow", {},
        h("select.field", { onchange: (ev) => { sv.mixWith = ev.target.value; store.set("sv.mixWith", sv.mixWith); } },
          h("option", { value: "", text: "Pick clouds to mix in…" }),
          ...others.map((a) => h("option", { value: a.path, text: a.name, selected: a.path === sv.mixWith }))),
        h("div.pkbtns", {}, h("button.btn", { text: sv.busy === "mix" ? "Making…" : "Mix them", disabled: !!sv.busy, onclick: () => svMake("mix") })))) : null);
}
