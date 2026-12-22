# SPDX-License-Identifier: MIT
"""Writes the library's gallery page: every piece alone, and the demo spells next to today's look.

  python3 -I tools/gallery.py DIR

DIR/index.html needs no server. It shows what is in DIR/loops (from tools/vfx-preview, NAME-day.mp4, NAME-night.mp4, seen-NAME-caster.mp4,
spell-NAME-caster.mp4, today-NAME-side.mp4, ... with a .jpg each) and DIR/sound (NAME-1.wav, .ogg, .flac or .mp3; a name that is no piece gets a place at the end).
What is missing is said so on the page. Run it again after adding files.
"""
import html
import importlib.util
import json
import re
import sys
from pathlib import Path

from PIL import Image

HERE = Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("looks", HERE / "looks.py")
looks = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(looks)
ROOT = HERE.parent

FAMILIES = [("cast", "In the hand", "While casting"), ("bolt", "Flights", "Body, trail and light of something that flies"), ("hit", "Hits", "On whoever is struck, about 1.5 m"),
            ("blast", "Blasts", "From the ground, about 4 m"), ("wave", "Waves", "Along the ground"), ("beam", "Lines", "From here to there; the length follows the target"),
            ("cone", "Cones", "Out of the hand"), ("sky", "Skies", "From above"), ("column", "Columns", "From above"), ("ground", "Left on the ground", "Stays 6 to 10 seconds"),
            ("sigil", "Places", "Stays as long as the spell"), ("volume", "Places", "Stays as long as the spell"), ("aura", "Worn", "On somebody, until it ends"), ("shell", "Worn", "On somebody, until it ends"),
            ("heal", "Worn", ""), ("mark", "Worn", ""), ("orb", "Things", ""), ("slash", "Things", "")]
SOUNDS = (".ogg", ".mp3", ".wav", ".flac")
e = html.escape


def title(name):
    return name.replace("-", " ").capitalize()


def megabytes(files):
    return sum(map(looks.texture, files)) / 1e6


def clip(out, name, note="Not filmed yet"):
    """A loop that plays while it is on the screen, or a word why there is none."""
    if not (out / "loops" / f"{name}.mp4").exists():
        return f'<div class="none">{e(note)}</div>'
    poster = f' poster="loops/{name}.jpg"' if (out / "loops" / f"{name}.jpg").exists() else ""
    return f'<video src="loops/{name}.mp4"{poster} muted loop playsinline preload="none"></video>'


def three(out, name):
    return "".join(f'<div class="{view}">{clip(out, file)}</div>' for view, file in (("day", f"{name}-day"), ("night", f"{name}-night"), ("seen", f"seen-{name}-caster")))


def players(files):
    if not files:
        return ""
    return '<div class="sounds">' + "".join(f'<button type="button" data-sound="sound/{e(f.name)}">&#9654; {e(re.sub("^.*?-(?=[^-]*$)", "", f.stem))}</button>' for f in files) + "</div>"


def materials(out, names):
    """A strip of four pictures of every new material, on grey."""
    (out / "materials").mkdir(exist_ok=True)
    cells = []
    for name in names:
        im = Image.open(ROOT / "vfx" / f"{name}.png").convert("RGBA")
        book = next((p["flipbook"] for x in looks.kit().values() for p in x["particles"] if p["texture"] == f"vfx/{name}.png" and "flipbook" in p), dict(columns=1, rows=1))
        across, n = book["columns"], book["columns"] * book["rows"]
        w, h, frames = im.width // across, im.height // book["rows"], [0] if n == 1 else [int(n * f) for f in (.06, .28, .52, .80)]
        strip = Image.new("RGB", (128 * len(frames), 128), (38, 41, 48))
        for i, f in enumerate(frames):
            c = im.crop((f % across * w, f // across * h, (f % across + 1) * w, (f // across + 1) * h))
            c = c.resize((128 * w // max(w, h), 128 * h // max(w, h)), Image.LANCZOS)
            strip.paste(c, (128 * i + (128 - c.width) // 2, 0), c)
        strip.save(out / "materials" / f"{name}.jpg", quality=88)
        cells.append(f'<figure><img src="materials/{name}.jpg" alt="" loading="lazy"><figcaption>{title(name[4:])} <span>{looks.texture(f"vfx/{name}.png") / 1e6:.1f} MB</span></figcaption></figure>')
    return "".join(cells)


def main():
    out = Path(sys.argv[1])
    out.mkdir(parents=True, exist_ok=True)
    book, kit, shown = looks.recipes(), looks.kit(), json.loads((ROOT / "looks/gallery.json").read_text())
    use = looks.users(book)
    sound = sorted(f for f in (out / "sound").glob("*") if f.suffix in SOUNDS) if (out / "sound").exists() else []
    def heard(name):
        return [f for f in sound if re.fullmatch(re.escape(name) + r"(-[a-z]+)?(-\d+)?", f.stem)]

    blocks = [looks.jsonc(p) for p in sorted((ROOT / "blocks").glob("*.json"))]
    effects = {k: v for b in blocks for k, v in b.get("vfx", {}).items()}
    all_files = {p["texture"] for v in effects.values() for p in v.get("particles", []) if "texture" in p}
    old = {p["texture"] for k, v in effects.items() if not k.startswith("kit-") for p in v.get("particles", []) if "texture" in p}
    new = sorted(Path(f).stem for f in all_files - old if Path(f).name.startswith("kit-"))

    demos = []
    for name, d in shown["spells"].items():
        spell = book["spells"][name]
        rows = []
        for view, label in (("caster", "What the caster sees"), ("side", "From the side")):
            today = f'<div class="pair-side"><h4>Today</h4>{clip(out, f"today-{name}-{view}", d["today"].get("none", "Not filmed yet"))}</div>'
            made = f'<div class="pair-side"><h4>From the library</h4>{clip(out, f"spell-{name}-{view}")}</div>'
            rows.append(f'<div class="pair"><p>{label}</p>{today}{made}</div>')
        lines = "".join(f"<li><b>{m}</b> {e(', '.join(spell[m]))}</li>" for m in looks.MOMENTS if spell.get(m))
        demos.append(f'<article class="demo"><h3>{title(name)} <span>{spell["class"]}</span></h3>{"".join(rows)}<details><summary>Its recipe</summary><ul>{lines}</ul></details></article>')

    groups, order = {}, []
    for prefix, family, about in FAMILIES:
        if family not in groups:
            groups[family] = [about, []]
            order.append(family)
        for name, effect in kit.items():
            if name.split("-")[0] != prefix:
                continue
            files = sorted({p["texture"] for p in effect["particles"]})
            spells = ", ".join(title(s) for s in use[name])
            groups[family][1].append(
                f'<article class="piece" id="{name}"><div class="film">{three(out, name)}</div><h3>{title(name)}</h3><p>{e(shown["pieces"][name]["what"])}</p>{players(heard(name))}'
                f'<dl><div><dt>Sprites, at most</dt><dd>{looks.sprites(effect)}</dd></div><div><dt>Effect slots</dt><dd>1</dd></div><div><dt>Textures, shared</dt><dd>{megabytes(files):.1f} MB</dd></div></dl>'
                f'<details><summary>{len(use[name])} spells</summary><p>{e(spells)}</p></details></article>')
    if sum(len(g[1]) for g in groups.values()) != len(kit):
        raise SystemExit("a piece belongs to no family")
    sections = "".join(f'<section id="{f.lower().replace(" ", "-")}"><h2>{f}</h2><p class="about">{groups[f][0]}</p><div class="grid">{"".join(groups[f][1])}</div></section>' for f in order)
    links = "".join(f'<a href="#{f.lower().replace(" ", "-")}">{f}</a>' for f in order)
    loose = [f for f in sound if not any(f in heard(n) for n in kit)]
    more = f'<section id="other-sounds"><h2>Other sounds</h2><div class="sounds">{"".join(players([f]) for f in loose)}</div></section>' if loose else ""
    facts = [(len(kit), "pieces, one effect slot each"), (sum(any(looks.parts(n, book).values()) for n in book["spells"]), "spells they build"), (f"{megabytes(f'vfx/{n}.png' for n in new):.0f} MB", f"for the {len(new)} new materials"),
             (f"{megabytes(all_files):.0f} MB", "textures of the whole mod"), (len(effects), "effect slots of the whole mod")]
    facts = "".join(f"<div><b>{a}</b><span>{b}</span></div>" for a, b in facts)
    page = PAGE.replace("{{facts}}", facts).replace("{{demos}}", "".join(demos)).replace("{{links}}", links).replace("{{sections}}", sections + more).replace("{{materials}}", materials(out, new))
    (out / "index.html").write_text(page)
    want = [f"{n}-{s}" for n in kit for s in ("day", "night")] + [f"seen-{n}-caster" for n in kit] + [f"{k}-{n}-{v}" for n, d in shown["spells"].items() for k in (("spell",) if "none" in d["today"] else ("spell", "today")) for v in ("caster", "side")]
    gone = [n for n in want if not (out / "loops" / f"{n}.mp4").exists()]
    print(f"{out / 'index.html'}: {len(kit)} pieces, {len(want) - len(gone)} of {len(want)} loops, {len(sound)} sounds")
    if gone:
        print("not filmed yet:", " ".join(gone))


PAGE = """<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><title>More Spells: the library of looks</title>
<style>
:root { color-scheme: dark; --bg: #14161a; --card: #1d2026; --line: #30343d; --text: #e8e9ec; --soft: #a3a8b3; --mark: #ffb35c; }
* { box-sizing: border-box; }
html { scroll-padding-top: 4.5rem; scroll-behavior: smooth; }
body { margin: 0; background: var(--bg); color: var(--text); font: 16px/1.5 system-ui, sans-serif; }
main, header { max-width: 1500px; margin: auto; padding: 0 1.5rem; }
header { padding-top: 2.5rem; }
h1 { font-size: 2rem; line-height: 1.2; margin: 0 0 .5rem; } h2 { font-size: 1.4rem; margin: 3rem 0 .2rem; } h3 { font-size: 1.05rem; margin: .8rem 0 .1rem; } h4 { font-size: .85rem; font-weight: 600; margin: 0 0 .35rem; color: var(--soft); }
p { margin: 0 0 .6rem; } .about, header p { color: var(--soft); max-width: 70ch; }
.facts { display: flex; flex-wrap: wrap; gap: .6rem 2.2rem; margin: 1.4rem 0; } .facts div { display: flex; flex-direction: column; } .facts b { font-size: 1.5rem; line-height: 1.2; } .facts span { color: var(--soft); font-size: .88rem; }
nav { position: sticky; top: 0; z-index: 2; background: var(--bg); border-bottom: 1px solid var(--line); } nav > div { max-width: 1500px; margin: auto; padding: .6rem 1.5rem; display: flex; gap: .4rem 1.1rem; align-items: center; flex-wrap: wrap; }
nav a { color: var(--soft); text-decoration: none; font-size: .92rem; } nav a:hover, nav a:focus-visible { color: var(--text); text-decoration: underline; }
.switch { display: inline-flex; border: 1px solid var(--line); border-radius: 6px; overflow: hidden; margin-right: .6rem; }
button { font: inherit; color: var(--text); background: var(--card); border: 1px solid var(--line); border-radius: 6px; padding: .3rem .8rem; cursor: pointer; } button:hover { border-color: var(--soft); }
.switch button { border: 0; border-radius: 0; } .switch button[aria-pressed=true] { background: var(--text); color: var(--bg); }
:focus-visible { outline: 2px solid var(--mark); outline-offset: 2px; }
.grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(340px, 1fr)); gap: 1.2rem; margin-top: .8rem; }
.piece { background: var(--card); border: 1px solid var(--line); border-radius: 8px; overflow: hidden; } .piece > :not(.film) { margin-left: 1rem; margin-right: 1rem; } .piece > p { color: var(--soft); }
video, .none { display: block; width: 100%; aspect-ratio: 16 / 9; background: #0c0d10; } video { cursor: zoom-in; object-fit: cover; }
.none { display: grid; place-items: center; text-align: center; color: var(--soft); padding: 1rem 2rem; font-size: .92rem; }
.piece .day, .piece .night, .piece .seen { display: none; } [data-view=day] .day, [data-view=night] .night, [data-view=seen] .seen { display: block; }
dl { display: flex; gap: 1.4rem; margin: .6rem 0; } dt { font-size: .78rem; color: var(--soft); } dd { margin: 0; font-variant-numeric: tabular-nums; }
details { margin: 0 0 .9rem; font-size: .92rem; } summary { cursor: pointer; color: var(--soft); } details p, details ul { margin: .4rem 0 0; } details ul { padding-left: 1.1rem; } details b { color: var(--soft); font-weight: 600; }
.demo { background: var(--card); border: 1px solid var(--line); border-radius: 8px; padding: .4rem 1.2rem .2rem; margin: 1rem 0; } .demo h3 { font-size: 1.2rem; } .demo h3 span { font-size: .85rem; font-weight: 400; color: var(--soft); margin-left: .5rem; }
.pair { display: grid; grid-template-columns: 1fr 1fr; gap: .2rem 1rem; margin: .6rem 0 1.1rem; } .pair p { grid-column: 1 / -1; margin: 0; } .pair video, .pair .none { border-radius: 6px; }
.sounds { display: flex; flex-wrap: wrap; gap: .4rem; margin: .4rem 0; } .sounds button { padding: .15rem .6rem; font-size: .88rem; }
.strip { display: flex; flex-wrap: wrap; gap: 1rem; } figure { margin: 0; } figure img { display: block; height: 96px; border-radius: 6px; } figcaption { font-size: .88rem; margin-top: .3rem; } figcaption span { color: var(--soft); }
dialog { border: 0; padding: 0; background: #000; width: min(96vw, 1400px); max-width: none; } dialog video { cursor: zoom-out; } dialog::backdrop { background: rgb(0 0 0 / .8); }
footer { height: 4rem; }
@media (max-width: 800px) { .pair { grid-template-columns: 1fr; } }
@media (prefers-reduced-motion: reduce) { html { scroll-behavior: auto; } }
</style></head><body data-view="day">
<header><h1>More Spells: the library of looks</h1>
<p>Every piece is filmed alone, at its true size, beside a person who is 1.8 m tall. Each comes in two of the colours its spells give it, by day and by night, and once more as the one who casts it sees it. Filmed in the previewer, not in the game: judge shape, size and timing here, brightness in the game.</p>
<div class="facts">{{facts}}</div></header>
<nav><div><span class="switch" role="group" aria-label="How the pieces are shown"><button type="button" data-show="day" aria-pressed="true">Day</button><button type="button" data-show="night" aria-pressed="false">Night</button><button type="button" data-show="seen" aria-pressed="false">As its caster sees it</button></span><a href="#spells">Three spells</a>{{links}}<a href="#materials">Materials</a></div></nav>
<main><section id="spells"><h2>Three spells made from pieces alone</h2><p class="about">One of each class. Nothing of this is in the mod yet; the spells you play look like the left side.</p>{{demos}}</section>
{{sections}}
<section id="materials"><h2>Materials</h2><p class="about">The new pictures the pieces are drawn with, neutral grey so that one flame serves every colour.</p><div class="strip">{{materials}}</div></section><footer></footer></main>
<dialog><video muted loop playsinline controls></video></dialog>
<script>
const still = matchMedia("(prefers-reduced-motion: reduce)").matches, near = new Set();
const run = v => { if (near.has(v) && v.offsetParent && !still) v.play().catch(() => {}); else v.pause(); };
const eye = new IntersectionObserver(es => es.forEach(x => { near[x.isIntersecting ? "add" : "delete"](x.target); run(x.target); }), { rootMargin: "120px" });
const all = document.querySelectorAll("main video"), box = document.querySelector("dialog"), big = box.firstElementChild;
all.forEach(v => { eye.observe(v); v.tabIndex = 0; v.onclick = () => { big.src = v.src; box.showModal(); big.play(); }; v.onkeydown = k => { if (k.key === "Enter") v.onclick(); }; });
// the two sides of a pair keep together
document.querySelectorAll(".pair").forEach(p => { const [a, b] = p.querySelectorAll("video"); if (b) a.addEventListener("timeupdate", () => { if (Math.abs(a.currentTime - b.currentTime) > .15) b.currentTime = a.currentTime; }); });
box.onclick = k => { if (k.target === box) box.close(); }; box.onclose = () => { big.pause(); big.removeAttribute("src"); };
document.querySelectorAll("[data-show]").forEach(b => b.onclick = () => { document.body.dataset.view = b.dataset.show;
  document.querySelectorAll("[data-show]").forEach(x => x.setAttribute("aria-pressed", x === b)); requestAnimationFrame(() => all.forEach(run)); });
let sound; document.querySelectorAll("[data-sound]").forEach(b => b.onclick = () => { sound?.pause(); sound = new Audio(b.dataset.sound); sound.play(); });
</script></body></html>
"""

if __name__ == "__main__":
    main()
