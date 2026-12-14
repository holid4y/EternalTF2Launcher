#!/usr/bin/env python3
"""Builds the Maps page of the site (docs/mapas/ and docs/en/maps/) from the server's map cycles.

    python3 scripts/site-maps.py [path/to/EternalSBR/server/tf/cfg]

A map gets a picture when docs/assets/maps/<map>.webp exists; the others are listed by name.
Run it again after changing a map cycle or adding pictures.
"""
import html
import re
import sys
from pathlib import Path

DOCS = Path(__file__).resolve().parent.parent / "docs"
CFG = Path(sys.argv[1]) if len(sys.argv) > 1 else DOCS.parent.parent / "EternalSBR" / "server" / "tf" / "cfg"

MODES = [
    # cycle file, anchor, Portuguese title, English title
    ("mapcycle.txt", "vanilla", "Vanilla+", "Vanilla+"),
    ("mapcycle_mvm.txt", "mvm", "Mann vs. Machine", "Mann vs. Machine"),
    ("mapcycle_vsh.txt", "vsh", "Saxton Hale", "Saxton Hale"),
    ("mapcycle_zi.txt", "zombie", "Zombie", "Zombie"),
    ("mapcycle_medieval.txt", "medieval", "Medieval", "Medieval"),
]

KINDS = {
    "cp": ("Pontos de controle", "Control points"),
    "koth": ("Rei da colina", "King of the hill"),
    "pl": ("Payload", "Payload"),
    "plr": ("Payload Race", "Payload Race"),
    "ctf": ("Captura de bandeira", "Capture the flag"),
    "tow": ("Cabo de guerra", "Tug of war"),
    "dm": ("Mata-mata", "Deathmatch"),
    "mvm": ("Mann vs. Machine", "Mann vs. Machine"),
    "vsh": ("Saxton Hale", "Saxton Hale"),
    "zi": ("Zombie", "Zombie"),
}

# Names the general rule below gets wrong.
NAMES = {
    "ctf_2fort": "2Fort",
    "cp_5gorge": "5Gorge",
    "cp_granary_pro_rc8": "Granary Pro",
    "cp_brooklynn2_rc2": "Brooklynn",
    "cp_powerworks_final_v3_fix": "Powerworks",
    "cp_powerhouse_fix": "Powerhouse",
    "cp_canaveral_5cp": "Canaveral",
    "cp_degrootkeep_rats": "DeGroot Keep (Rats)",
    "cp_degrootkeep": "DeGroot Keep",
    "ctf_2fort_fall_rc5": "2Fort Fall",
    "ctf_2fort_nightmare": "2Fort Nightmare",
    "ctf_2fort_rainstorm": "2Fort Rainstorm",
    "ctf_doublecross_chz2": "Double Cross",
    "ctf_doublecross_daynightcycle": "Double Cross Day/Night",
    "ctf_doublecross_morning": "Double Cross Morning",
    "ctf_doublecross_sunset": "Double Cross Sunset",
    "koth_badlands": "Badlands KOTH",
    "cp_ambush_rc5": "Ambush",
    "mvm_hoovydam_b11": "Hoovy Dam",
    "ctf_turbine_improved": "Turbine Improved",
    "koth_towerfall_detailed2": "Towerfall",
    "koth_harvest_drought": "Harvest Drought",
    "koth_harvest_spring_rain": "Harvest Spring Rain",
    "pl_thundermountain_enh_rc1b": "Thunder Mountain",
    "pl_upward_night": "Upward Night",
    "mvm_goldshade_beta110139": "Goldshade",
    "vsh_06_military_area_nemesis_v02": "Military Area",
    "vsh_manncohq_v16": "Mann Co. HQ",
    "vsh_skyhigh_resort_b8": "Skyhigh Resort",
    "zi_devastation_final1": "Devastation",
    "cp_ambush_event": "Ambush Halloween",
    "plr_hightower": "Hightower",
}
VERSION = re.compile(r"_(final\d*|rc\w*|b\d+\w*|a\d+\w*|v\d+\w*|beta\w*|event|fix|w)$")


def pretty(name):
    if name in NAMES:
        return NAMES[name]
    base = name.split("_", 1)[1] if "_" in name else name
    while (shorter := VERSION.sub("", "_" + base)[1:]) != base and shorter:
        base = shorter
    return " ".join(part.capitalize() for part in base.split("_"))


def kind(name, lang):
    prefix = name.split("_", 1)[0]
    pt, en = KINDS.get(prefix, ("", ""))
    return pt if lang == "pt" else en


def read_cycle(path):
    maps = []
    for line in path.read_text(encoding="utf-8").splitlines():
        line = line.split("//", 1)[0].strip()
        if line and line not in maps:
            maps.append(line)
    return maps


def card(name, lang, up):
    label = html.escape(pretty(name))
    picture = DOCS / "assets" / "maps" / f"{name}.webp"
    if picture.exists():
        img = (f'<img src="{up}assets/maps/{name}.webp" width="960" height="540" alt="" loading="lazy">')
        return (f'<li class="map has-shot" data-map="{name}">{img}'
                f'<span class="map-name">{label}</span><span class="map-kind">{kind(name, lang)}</span></li>')
    return (f'<li class="map" data-map="{name}"><span class="map-name">{label}</span>'
            f'<span class="map-kind">{kind(name, lang)}</span></li>')


def page(lang):
    pt = lang == "pt"
    up = "../" if pt else "../../"
    out = DOCS / ("mapas" if pt else "en/maps") / "index.html"
    template = (Path(__file__).with_name("site-maps.html")).read_text(encoding="utf-8")
    sections = []
    for cycle, anchor, title_pt, title_en in MODES:
        path = CFG / cycle
        if not path.exists():
            continue
        maps = read_cycle(path)
        shots = [m for m in maps if (DOCS / "assets" / "maps" / f"{m}.webp").exists()]
        rest = [m for m in maps if m not in shots]
        title = title_pt if pt else title_en
        count = (f"{len(maps)} mapas" if pt else f"{len(maps)} maps")
        items = "\n".join(card(m, lang, up) for m in shots + rest)
        sections.append(f'''  <section id="{anchor}" class="map-mode" aria-labelledby="{anchor}-title">
    <div class="map-mode-head">
      <h2 id="{anchor}-title" data-reveal>{title}</h2>
      <p>{count}</p>
    </div>
    <ul class="map-grid">
{items}
    </ul>
  </section>''')
    text = template.replace("{{lang}}", "pt-BR" if pt else "en").replace("{{up}}", up)
    text = re.sub(r"\{\{pt:(.*?)\|en:(.*?)\}\}", lambda m: m.group(1) if pt else m.group(2), text, flags=re.S)
    text = text.replace("{{sections}}", "\n\n".join(sections))
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_text(text, encoding="utf-8")
    return out


if __name__ == "__main__":
    if not CFG.is_dir():
        sys.exit(f"site-maps: map cycles not found in {CFG}")
    for lang in ("pt", "en"):
        print(page(lang).relative_to(DOCS.parent))
