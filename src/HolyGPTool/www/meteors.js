"use strict";
/* Shooting stars. A Northern Lights sky pack puts big sheets high in the sky and plays a
 * 64-picture flipbook on them, over and over. This draws a flipbook of meteors in that same
 * layout - 8 × 8 pictures, played left to right and row by row: one meteor streaking across
 * in the first half and another the other way in the second, with quiet pictures after
 * each - and the app swaps it in for the pack's own pictures (Clouds\Meteors.cs). The
 * Northern Lights pack is the person's own copy; nothing of it comes with the tool. */

const mtr = {
  src: store.get("meteors.src", ""),        // the Northern Lights (or shooting-star) RPF to build on
  check: null,                               // what that RPF holds
  name: store.get("meteors.name", "holy_shootingstars"),
  o: Object.assign({ colour: "#bfe0ff", trail: 0.55, width: 3, glow: 1.2, speed: 22, both: true, bright: 1 }, store.get("meteors.o", {})),
  busy: "",
  root: null,
  raf: 0, frame: 0, last: 0,
  sheet: null,                               // the drawn flipbook (canvas)
};

const MTR_W = 4096, MTR_H = 2048, MTR_GRID = 8;   // the sheet the pack's pictures use, and its 8 × 8 pictures

/** One picture of the flipbook, drawn into a cell (cw × ch) at (ox, oy). f: 0-63. */
function mtrFrame(x, ox, oy, cw, ch, f, o) {
  const half = f < 32 ? 0 : 1, k = f % 32;
  if (half === 1 && !o.both) return;
  const travel = Math.round(o.speed);                // pictures the meteor takes to cross
  if (k > travel + 3) return;                        // quiet until the next one
  const mirror = half === 1;
  const S = [0.05, 0.08], E = [0.84, 0.80];
  const px = (u, v) => [ox + (mirror ? 1 - u : u) * cw, oy + v * ch];
  const u = Math.min(1, k / travel);
  const head = [S[0] + (E[0] - S[0]) * u, S[1] + (E[1] - S[1]) * u];
  const back = Math.max(0, u - o.trail);
  const tail = [S[0] + (E[0] - S[0]) * back, S[1] + (E[1] - S[1]) * back];
  // In over the first two pictures, out over the three after it arrives.
  const fade = Math.min(1, (k + 1) / 2) * (k > travel ? Math.max(0, 1 - (k - travel) / 3) : 1) * o.bright;
  if (fade <= 0) return;
  const [hx, hy] = px(head[0], head[1]), [tx, ty] = px(tail[0], tail[1]);
  const scale = cw / 512;
  const c = o.colour;
  const g = x.createLinearGradient(tx, ty, hx, hy);
  g.addColorStop(0, c + "00");
  g.addColorStop(0.75, c + Math.round(200 * Math.min(1, fade)).toString(16).padStart(2, "0"));
  g.addColorStop(1, "#ffffff" + Math.round(255 * Math.min(1, fade)).toString(16).padStart(2, "0"));
  x.strokeStyle = g; x.lineCap = "round"; x.lineWidth = Math.max(1, o.width * scale);
  x.beginPath(); x.moveTo(tx, ty); x.lineTo(hx, hy); x.stroke();
  const r = Math.max(2, (3 + 7 * o.glow) * scale);
  const glow = x.createRadialGradient(hx, hy, 0, hx, hy, r);
  glow.addColorStop(0, `rgba(255,255,255,${Math.min(1, fade)})`);
  glow.addColorStop(0.35, c + Math.round(180 * Math.min(1, fade)).toString(16).padStart(2, "0"));
  glow.addColorStop(1, c + "00");
  x.fillStyle = glow; x.beginPath(); x.arc(hx, hy, r, 0, Math.PI * 2); x.fill();
}

/** The whole flipbook, at the pack's size: 64 pictures, left to right, row by row. */
function mtrSheet() {
  const cv = document.createElement("canvas");
  cv.width = MTR_W; cv.height = MTR_H;
  const x = cv.getContext("2d");
  const cw = MTR_W / MTR_GRID, ch = MTR_H / MTR_GRID;
  for (let f = 0; f < 64; f++) mtrFrame(x, (f % MTR_GRID) * cw, Math.floor(f / MTR_GRID) * ch, cw, ch, f, mtr.o);
  mtr.sheet = cv;
  return cv;
}

/** The preview: the flipbook playing on a night sky, the way a sheet shows it. */
function mtrDraw(now) {
  const cv = $("mtrPlay");
  if (!cv || !cv.isConnected || current !== "meteors") { mtr.raf = 0; return; }
  const x = cv.getContext("2d"), w = cv.width, h = cv.height;
  const g = x.createLinearGradient(0, 0, 0, h);
  g.addColorStop(0, "#02030a"); g.addColorStop(0.75, "#0a1030"); g.addColorStop(1, "#18204a");
  x.fillStyle = g; x.fillRect(0, 0, w, h);
  for (let i = 0; i < 120; i++) {
    x.globalAlpha = 0.25 + 0.5 * (Math.sin(i * 12.9 + now / 700) * 0.5 + 0.5);
    x.fillStyle = "#cfe0ff";
    x.fillRect((Math.sin(i * 91.7) * 0.5 + 0.5) * w, (Math.sin(i * 47.3 + 2) * 0.5 + 0.5) * h * 0.9, i % 9 ? 1 : 2, i % 9 ? 1 : 2);
  }
  x.globalAlpha = 1;
  if (now - mtr.last > 1000 / 16) { mtr.frame = (mtr.frame + 1) % 64; mtr.last = now; }
  if (mtr.sheet) {
    const cw = MTR_W / MTR_GRID, ch = MTR_H / MTR_GRID, f = mtr.frame;
    x.globalCompositeOperation = "lighter";
    x.drawImage(mtr.sheet, (f % MTR_GRID) * cw, Math.floor(f / MTR_GRID) * ch, cw, ch, 0, 0, w, h);
    x.globalCompositeOperation = "source-over";
  }
  mtr.raf = requestAnimationFrame(mtrDraw);
}

async function mtrUse(path) {
  mtr.src = path; store.set("meteors.src", path);
  mtr.check = await request({ op: "meteors.check", path });
  if (mtr.check && !mtr.check.fits) toast("That RPF has no aurora.ytd, so it isn't a Northern Lights sky pack.", true);
  mtrRender();
}

async function mtrPick() {
  const pick = await request({ op: "host.openDialog", filter: "rpf", title: "Pick your Northern Lights RPF (or a shooting-star one made from it)" });
  if (pick && !pick.cancelled) await mtrUse(pick.path);
}

function mtrImage() { return (mtr.sheet || mtrSheet()).toDataURL("image/png"); }

async function mtrInstall() {
  if (!mtr.src || !mtr.check || !mtr.check.fits) { toast("Pick your Northern Lights RPF first.", true); return; }
  if (!(await confirmHost(`Close FiveM first.\n\nThis puts ${mtr.name}.rpf in FiveM's mods folder: your Northern Lights pack with its pictures swapped for shooting stars. ` +
    `If the original Northern Lights RPF is in mods too, take it out so the two don't sit on top of each other.`))) return;
  mtr.busy = "Building…"; mtrRender();
  const res = await request({ op: "meteors.install", src: mtr.src, name: mtr.name, image: mtrImage() });
  mtr.busy = ""; mtrRender();
  if (res) toast(`Installed ${fileName(res.rpf)} (${res.textures} picture${res.textures === 1 ? "" : "s"} swapped). Start FiveM and look up at night.`);
}

async function mtrSave() {
  if (!mtr.src || !mtr.check || !mtr.check.fits) { toast("Pick your Northern Lights RPF first.", true); return; }
  const pick = await request({ op: "host.saveDialog", filter: "rpf", path: mtr.name + ".rpf" });
  if (!pick || pick.cancelled) return;
  mtr.busy = "Building…"; mtrRender();
  const res = await request({ op: "meteors.make", src: mtr.src, dest: pick.path, image: mtrImage() });
  mtr.busy = ""; mtrRender();
  if (res) { toast(`Saved ${fileName(res.rpf)}.`); Host.raw({ op: "host.showFile", path: res.rpf }); }
}

function mtrRender() {
  const root = mtr.root;
  if (!root) return;
  const redraw = () => { store.set("meteors.o", mtr.o); mtrSheet(); };
  const slider = (label, key, min, max, step, show, hint) => {
    const out = h("b", { text: show(mtr.o[key]) });
    return h("label.cxq", { title: hint || "" }, h("span", {}, label, out),
      h("input", { type: "range", min: String(min), max: String(max), step: String(step), value: mtr.o[key],
        oninput: (ev) => { mtr.o[key] = +ev.target.value; out.textContent = show(mtr.o[key]); redraw(); } }));
  };
  const c = mtr.check;
  root.replaceChildren(h("div.pk", {},
    h("div.pkhead", {},
      h("h2", { text: "Shooting stars" }),
      h("p", { text: "Shooting stars across the night sky. They ride on a Northern Lights sky pack: that kind of pack plays a flipbook of 64 pictures on big sheets high in the sky, and this swaps those pictures for meteors you design here. Its models and the way it sits in the sky stay exactly as they are." })),
    h("div.pkcard", {},
      h("div.pkrow", {},
        h("div.pklabel", {}, h("b", { text: "1. Your Northern Lights RPF" }),
          h("small.wrap", { text: mtr.src ? mtr.src + (c ? (c.fits ? ` — ${c.textures.length} sheet picture${c.textures.length === 1 ? "" : "s"} (${c.textures[0].width} × ${c.textures[0].height})` : " — no aurora.ytd: not a Northern Lights pack") : "")
            : "The tool doesn't come with one — pick the Northern Lights RPF you have (or a shooting-star RPF made from it)." })),
        h("div.pkbtns", {},
          h("button.btn", { text: "Use the one in FiveM", title: "Looks in FiveM's mods folder for a Northern Lights or shooting-star RPF", onclick: async () => {
            const r = await request({ op: "meteors.installed" });
            if (r && r.path) await mtrUse(r.path); else toast("There's no Northern Lights or shooting-star RPF in FiveM's mods folder.", true);
          } }),
          h("button.btn", { text: "Pick an RPF…", onclick: mtrPick })))),
    h("div.pkcard", {},
      h("div", { style: { display: "grid", gridTemplateColumns: "minmax(0,1fr) minmax(0,1fr)", gap: "14px" } },
        h("div", {}, h("small.optnote", { text: "Playing, as one sheet shows it" }), h("canvas#mtrPlay", { width: 512, height: 256, style: { width: "100%", borderRadius: "8px", display: "block" } })),
        h("div", {}, h("small.optnote", { text: "The whole flipbook: 64 pictures" }), h("canvas#mtrSheetView", { width: 512, height: 256, style: { width: "100%", borderRadius: "8px", display: "block", background: "#05070f" } }))),
      h("div.cbctl", { style: { marginTop: "10px" } },
        h("label.cxq", {}, h("span", {}, "Colour"), h("input", { type: "color", value: mtr.o.colour, oninput: (ev) => { mtr.o.colour = ev.target.value; redraw(); mtrSheetView(); } })),
        slider("Trail length", "trail", 0.15, 0.9, 0.05, (v) => Math.round(v * 100) + "%", "How much of its path the glowing trail covers"),
        slider("Thickness", "width", 1, 10, 0.5, (v) => v + " px"),
        slider("Glow", "glow", 0.3, 3, 0.1, (v) => v.toFixed(1) + "×", "How big the bright head is"),
        slider("Brightness", "bright", 0.4, 1, 0.05, (v) => Math.round(v * 100) + "%"),
        slider("Speed", "speed", 10, 28, 1, (v) => (v <= 14 ? "fast" : v >= 24 ? "slow" : "medium"), "How many of the 32 pictures one meteor takes to cross. Faster ones leave a longer quiet gap before the next."),
        h("label.check", {}, h("input", { type: "checkbox", checked: mtr.o.both, onchange: (ev) => { mtr.o.both = ev.target.checked; redraw(); mtrSheetView(); } }), "A second meteor, the other way"))),
    h("div.pkcard", {},
      h("label.npfield", {}, h("span", { text: "Name of the RPF" }),
        h("input.field", { value: mtr.name, maxlength: "40", spellcheck: "false", oninput: (ev) => { mtr.name = ev.target.value.replace(/[^A-Za-z0-9_-]+/g, "_"); store.set("meteors.name", mtr.name); } })),
      h("small.optnote", { text: "Install puts it in FiveM's mods folder; if the original Northern Lights RPF is in there too, take that one out so the two don't overlap. Shooting stars show at night, wherever the Northern Lights would." })),
    h("div.pkfoot", {},
      h("small", { text: mtr.busy || "One RPF. No script, no weather files, and your other packs stay as they are." }),
      h("div.pkbtns", {},
        h("button.btn", { text: "Save as…", disabled: !!mtr.busy || !c || !c.fits, onclick: mtrSave }),
        h("button.btn.pink.big", { text: mtr.busy ? "Working…" : "Install into FiveM", disabled: !!mtr.busy || !c || !c.fits, onclick: mtrInstall })))));
  mtrSheet();
  mtrSheetView();
  cancelAnimationFrame(mtr.raf);
  mtr.raf = requestAnimationFrame(mtrDraw);
}

function mtrSheetView() {
  const cv = $("mtrSheetView");
  if (!cv || !mtr.sheet) return;
  const x = cv.getContext("2d");
  x.fillStyle = "#05070f"; x.fillRect(0, 0, cv.width, cv.height);
  x.drawImage(mtr.sheet, 0, 0, cv.width, cv.height);
}

defineView("meteors", {
  enter(root) { mtr.root = root; mtrRender(); if (mtr.src && !mtr.check) mtrUse(mtr.src); },
  leave() { cancelAnimationFrame(mtr.raf); mtr.raf = 0; },
  toolbar() { return []; },
});
