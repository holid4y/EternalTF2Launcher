const root = document.documentElement;
const logos = document.querySelectorAll("[data-logo]");
const favicon = document.querySelector('link[rel="icon"]');
const tiles = document.querySelectorAll("[data-pick]");
const heroShot = document.querySelector("[data-shot]");

function showTheme(id) {
  root.dataset.theme = id;
  for (const tile of tiles) tile.setAttribute("aria-pressed", String(tile.dataset.pick === id));
  const logo = `assets/logos/${id}.png`;
  for (const img of logos) img.src = logo;
  favicon.href = logo;
  const shot = `assets/screens/themes/${id}`;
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
steps[0].classList.add("is-on");
