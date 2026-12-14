// Servidor tab: mode tabs, the join console and the model ticker. site.js handles the rest.

const still = matchMedia("(prefers-reduced-motion: reduce)");

// Mode tabs, with arrow keys as in any tablist.
const tablist = document.querySelector("[data-tabs]");
if (tablist) {
  const tabs = [...tablist.querySelectorAll('[role="tab"]')];
  const bar = tablist.querySelector(".sv-tabs-bar");

  const moveBar = (tab) => {
    if (!bar) return;
    bar.style.width = `${tab.offsetWidth}px`;
    bar.style.transform = `translate(${tab.offsetLeft}px, ${tab.offsetTop + tab.offsetHeight + 6}px)`;
  };

  const select = (tab, focus) => {
    for (const t of tabs) {
      const on = t === tab;
      t.setAttribute("aria-selected", String(on));
      t.tabIndex = on ? 0 : -1;
      const panel = document.getElementById(t.getAttribute("aria-controls"));
      panel.hidden = !on;
      if (on) {
        panel.classList.remove("is-entering");
        void panel.offsetWidth;   // restart the entrance when the same panel comes back
        panel.classList.add("is-entering");
      }
    }
    moveBar(tab);
    if (focus) tab.focus();
    history.replaceState(null, "", `#${tab.dataset.mode}`);
  };

  tablist.addEventListener("click", (e) => {
    const tab = e.target.closest('[role="tab"]');
    if (tab) select(tab, false);
  });
  tablist.addEventListener("keydown", (e) => {
    const i = tabs.indexOf(document.activeElement);
    if (i < 0) return;
    const next = { ArrowRight: i + 1, ArrowLeft: i - 1, Home: 0, End: tabs.length - 1 }[e.key];
    if (next === undefined) return;
    e.preventDefault();
    select(tabs[(next + tabs.length) % tabs.length], true);
  });

  // Stagger index for the map entrance.
  document.querySelectorAll(".sv-maps").forEach((list) => {
    list.querySelectorAll(".map").forEach((li, n) => li.style.setProperty("--n", n));
  });

  const fromHash = tabs.find((t) => `#${t.dataset.mode}` === location.hash);
  const first = fromHash || tabs[0];
  requestAnimationFrame(() => {
    select(first, false);
    if (!fromHash) history.replaceState(null, "", location.pathname);
  });
  addEventListener("resize", () => moveBar(tabs.find((t) => t.getAttribute("aria-selected") === "true")));
}

// Open the tab of the mode that is running now, once the status arrives.
const modeName = document.querySelector("[data-live-mode]");
if (modeName && tablist) {
  const byName = { "vanilla+": "vanilla", "mann vs. machine": "mvm", "mvm": "mvm", "saxton hale": "vsh", "vsh": "vsh", "zombie": "zombie", "medieval": "medieval" };
  let done = false;
  new MutationObserver(() => {
    if (done || location.hash) return;
    const id = byName[modeName.textContent.trim().toLowerCase()];
    const tab = id && tablist.querySelector(`[data-mode="${id}"]`);
    if (!tab) return;
    done = true;
    tab.click();
    history.replaceState(null, "", location.pathname);
  }).observe(modeName, { childList: true, characterData: true, subtree: true });
}

// The join console plays once when it scrolls into view.
const screen = document.querySelector("[data-console]");
if (screen) {
  const lines = [...screen.querySelectorAll("[data-line]")];
  const play = () => {
    if (still.matches) { lines.forEach((l) => l.classList.add("is-on")); return; }
    let t = 0;
    for (const line of lines) {
      setTimeout(() => line.classList.add("is-on"), t);
      t += line.classList.contains("sv-dl") ? 1000 : 520;
    }
  };
  new IntersectionObserver((entries, obs) => {
    if (!entries[0].isIntersecting) return;
    obs.disconnect();
    play();
  }, { threshold: 0.35 }).observe(screen);
}

// The ticker needs a second copy of the names to loop without a jump.
const row = document.querySelector(".sv-ticker-row");
if (row) {
  for (const li of [...row.children]) {
    const copy = li.cloneNode(true);
    copy.setAttribute("aria-hidden", "true");
    row.append(copy);
  }
}

// Map preview: one card follows whichever map is under the mouse or has keyboard focus.
const peek = document.querySelector("[data-peek-card]");
if (peek) {
  const img = peek.querySelector("img");
  const title = peek.querySelector("strong");
  const where = peek.querySelector("figcaption span");
  const base = document.querySelector('link[rel="stylesheet"]').href;
  let current = null;
  let hideTimer = 0;

  const place = (link, pointerX) => {
    const r = link.getBoundingClientRect();
    const w = peek.offsetWidth, h = peek.offsetHeight;
    const cx = pointerX ?? r.left + r.width / 2;
    const x = Math.min(innerWidth - w - 12, Math.max(12, cx - w / 2));
    const above = r.top - h - 14;
    const y = above > 8 ? above : r.bottom + 14;
    peek.style.setProperty("--x", `${Math.round(x)}px`);
    peek.style.setProperty("--y", `${Math.round(y)}px`);
    peek.style.setProperty("--ox", `${Math.round(cx - x)}px`);
    // A small lean toward the side the mouse is on, so the card feels attached to it.
    const lean = pointerX == null ? 0 : ((pointerX - (r.left + r.width / 2)) / Math.max(r.width, 1)) * 4;
    peek.style.setProperty("--tilt", `${lean.toFixed(2)}deg`);
  };

  const show = (link, pointerX) => {
    clearTimeout(hideTimer);
    if (current !== link) {
      const moving = peek.classList.contains("is-on");
      peek.classList.toggle("is-moving", moving);
      peek.classList.remove("has-img");
      current = link;
      title.textContent = link.textContent.trim();
      where.textContent = link.dataset.where;
      const src = new URL(`assets/maps/${link.dataset.peek}.webp`, base).href;
      img.onload = () => { if (current === link) peek.classList.add("has-img"); };
      img.src = src;
      if (img.complete && img.naturalWidth) peek.classList.add("has-img");
    }
    place(link, pointerX);
    peek.classList.add("is-on");
  };

  const hide = () => {
    hideTimer = setTimeout(() => {
      peek.classList.remove("is-on", "is-moving");
      current = null;
    }, 60);
  };

  document.addEventListener("pointerover", (e) => {
    if (e.pointerType !== "mouse") return;
    const link = e.target.closest?.(".map-link");
    if (link) show(link, e.clientX);
  });
  document.addEventListener("pointermove", (e) => {
    if (e.pointerType === "mouse" && current && e.target.closest?.(".map-link") === current) place(current, e.clientX);
  });
  document.addEventListener("pointerout", (e) => {
    const link = e.target.closest?.(".map-link");
    if (link && !link.contains(e.relatedTarget)) hide();
  });
  document.addEventListener("focusin", (e) => {
    const link = e.target.closest?.(".map-link");
    if (link && link.matches(":focus-visible")) show(link);
  });
  document.addEventListener("focusout", (e) => { if (e.target.closest?.(".map-link")) hide(); });
  addEventListener("scroll", () => { if (current) place(current); }, { passive: true });
}
