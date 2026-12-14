const root = document.documentElement;
const logos = document.querySelectorAll("[data-logo]");
const favicon = document.querySelector('link[rel="icon"]');
const tiles = document.querySelectorAll("[data-pick]");
const heroShot = document.querySelector("[data-shot]");
// Pages sit at different depths, so paths are resolved from the stylesheet, which is at the root.
const base = document.querySelector('link[rel="stylesheet"]').href;
const at = (path) => new URL(path, base).href;

function showTheme(id) {
  root.dataset.theme = id;
  for (const tile of tiles) tile.setAttribute("aria-pressed", String(tile.dataset.pick === id));
  const logo = at(`assets/logos/${id}.png`);
  for (const img of logos) img.src = logo;
  favicon.href = logo;
  if (!heroShot) return;
  const shot = at(`assets/screens/themes/${id}`);
  heroShot.srcset = `${shot}-1x.webp 1366w, ${shot}-2x.webp 2732w`;
  heroShot.src = `${shot}-1x.webp`;
  heroShot.closest("a").href = `${shot}-2x.webp`;
}

function pick(tile) {
  showTheme(tile.dataset.pick);
  try {
    localStorage.setItem("eternal-theme", tile.dataset.pick);
  } catch {
    // Private windows can refuse storage. The theme still applies for this visit.
  }
}

for (const tile of tiles) tile.addEventListener("click", () => pick(tile));
showTheme(root.dataset.theme || "mann-co");

const reveal = new IntersectionObserver((entries) => {
  for (const entry of entries) {
    if (!entry.isIntersecting) continue;
    entry.target.classList.add("is-in");
    reveal.unobserve(entry.target);
  }
}, { rootMargin: "100000px 0px -10% 0px" });
document.querySelectorAll("[data-reveal]").forEach((el) => reveal.observe(el));

const stage = document.querySelectorAll(".story-stage img");
const steps = document.querySelectorAll(".step");
const follow = new IntersectionObserver((entries) => {
  for (const entry of entries) {
    if (!entry.isIntersecting) continue;
    const id = entry.target.dataset.step;
    for (const step of steps) step.classList.toggle("is-on", step === entry.target);
    for (const img of stage) img.classList.toggle("is-on", img.dataset.step === id);
  }
}, { rootMargin: "-45% 0px -45% 0px" });
steps.forEach((step) => follow.observe(step));
steps[0]?.classList.add("is-on");


// Server status. The server writes status.js to the download bucket every minute; it's a
// script and not JSON so the bucket needs no CORS setup.

const live = document.querySelector("[data-live]");
const english = root.lang === "en";
const words = english
  ? { on: "Online", off: "Offline", empty: "Empty", onlyBots: "Bots only", playing: (n) => (n === 1 ? "1 player" : `${n} players`), bots: (n) => `${n} bots`, copied: "Copied" }
  : { on: "No ar", off: "Fora do ar", empty: "Vazio", onlyBots: "Só bots", playing: (n) => (n === 1 ? "1 jogando" : `${n} jogando`), bots: (n) => `${n} bots`, copied: "Copiado" };
const sources = [
  at("status.js"),
  "https://fastdl.redeeternal.com.br/status.js",
  "https://pub-85437f5ee32a4550870003ac545fde3c.r2.dev/status.js",
];

function field(name, text) {
  for (const el of document.querySelectorAll(`[data-live-${name}]`)) el.textContent = text;
}

function showStatus(s) {
  // The timer runs every minute; three missed runs means the machine itself is down.
  const fresh = s && Date.now() / 1000 - s.at < 180;
  const on = fresh && s.online;
  live.dataset.state = on ? "on" : "off";
  field("state", on ? words.on : words.off);
  field("map", on ? s.map : "-");
  field("mode", on ? s.mode : "-");
  field("players", !on ? "-" : s.humans ? words.playing(s.humans) : s.bots ? words.onlyBots : words.empty);
  field("bots", on && s.bots ? words.bots(s.bots) : "");
  if (s && s.address) {
    field("address", s.address);
    for (const a of document.querySelectorAll("[data-live-join]")) a.href = `steam://connect/${s.address}`;
  }
}

function loadStatus(i = 0) {
  if (i >= sources.length) return showStatus(null);
  const tag = document.createElement("script");
  tag.src = `${sources[i]}?t=${Date.now()}`;
  tag.onload = () => { tag.remove(); showStatus(window.eternalStatus); };
  tag.onerror = () => { tag.remove(); loadStatus(i + 1); };
  document.head.append(tag);
}

if (live) {
  loadStatus();
  setInterval(loadStatus, 60000);
}

for (const button of document.querySelectorAll("[data-copy]")) {
  button.addEventListener("click", async () => {
    const text = button.querySelector("code").textContent;
    const label = button.querySelector("span");
    const before = label.textContent;
    try {
      await navigator.clipboard.writeText(`connect ${text}`);
      label.textContent = words.copied;
      setTimeout(() => { label.textContent = before; }, 1600);
    } catch {
      // No clipboard over plain http or in some embedded browsers; the address is on screen anyway.
    }
  });
}
