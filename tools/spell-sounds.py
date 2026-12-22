#!/usr/bin/env python3
"""The spells' sounds, from the one data file (tools/spell-sounds.json) to what the mod ships.

    python3 -I tools/spell-sounds.py           writes the three files below
    python3 -I tools/spell-sounds.py --check   exit 1 when one of them no longer matches the data

  assets/cook.json          one soundcook "cue" step per cue (every other step is left as it is)
  content/spell-sounds.json the data pack: the cue of a sound the game's data can carry itself, and "none" for every
                            sound the spells played before
  src/Show/SpellSounds.json the table src/Show/SpellSounds.cs plays everything else from

A moment's "play" says what starts it:
  sequence    cast: the spell's cast sequence plays the one cue (data; the player's own game predicts it)
  projectile  flight: the projectile carries the one cue (data)
  charge      cast, charge: the mod, while the staff charges. Each layer starts "lead" ms before the release, which is as long as it
              takes to its loudest moment (or, with an even swell, to its end). A charge too short for that starts it at once, and
              it fades over "fade" ms from the release on; so it does when the cast is broken off
  release     cast: the mod, at the release
  launch      flight: the mod, as each of Meteor Swarm's meteors starts to fall
  impact      hit: the first hit or landing of each thing the cast launched; "stagger" spaces the ones of one cast
  struck      hit: each foe struck, "max" per cast, "stagger" ms apart
  after       hit, place: "delay" ms after the release, which is when the burst of an instant spell is seen (the approved page
              counts from the cast's sound, which the game plays at the release too); a summon's is heard where the summon stands
  zone        place, loop, hit: when the zone or summon appears ("delay" ms later); a loop ends with it
  during      a zone's later blows, at each of its "times" (ms after it appeared) while it stands; one that ends sooner fades the last
              over "fade" ms and has no more
  tick        hit: a zone's or beam's hit, at most once "every" ms for each
  status      loop, worn: while the status is on them ("delay" ms after it starts)
  beam        loop: from the release while the cast is held
  event, landing: the spell's own code says when (src/Impacts)

The sounds themselves are the game's and are only ever named by GUID.
"""
import json
import re
import sys
import uuid
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
DATA = ROOT / "tools" / "spell-sounds.json"
COOK = ROOT / "assets" / "cook.json"
PACK = ROOT / "content" / "spell-sounds.json"
TABLE = ROOT / "src" / "Show" / "SpellSounds.json"

# What the spells played before, apart from the cast (the cast sequence's sound, whatever it was, is always set here).
# Orbital Strike keeps its own recorded sounds (src/Impacts/OrbitalStrike.cs): only its borrowed Fireball cast goes.
ALSO_SILENT = {"sequences": ["more-spells.orbital-strike.cast"],
               "templates": {"more-spells.meteor.impact": ["AudioResourceComponent.soundContainer", "OnDestroy.sfx"]}}
BEAMS = ["fire-breath", "ice-beam", "drain-life"]
# Their casts had no sound of their own to replace: the game's bone channel has an empty sound event.
SILENT_BEFORE = {"magic-missile", "fire-darts", "frost-darts", "shocking-darts", "venom-darts", *BEAMS}


def jsonc(path):
    """A block file: JSON with // comments and trailing commas."""
    text = path.read_text(encoding="utf-8")
    text = re.sub(r'("(?:\\.|[^"\\])*")|//[^\n]*|/\*.*?\*/', lambda m: m.group(1) or "", text, flags=re.S)
    return json.loads(re.sub(r'("(?:\\.|[^"\\])*")|,(?=\s*[}\]])', lambda m: m.group(1) or "", text))


def spells():
    found = {}
    for path in sorted((ROOT / "blocks").glob("*.json")):
        found.update(jsonc(path).get("spells", {}))
    return found


def line(value):
    return json.dumps(value, separators=(", ", ": "), ensure_ascii=False)


def build():
    data = json.loads(DATA.read_text(encoding="utf-8"))
    namespace = uuid.UUID(data["guidNamespace"])
    guid = {name: str(uuid.uuid5(namespace, "cue:" + name)) for name in data["cues"]}
    blocks = spells()
    cores = {entry["name"] for entry in json.loads((ROOT / "content" / "core.json").read_text())["sequences"]["add"]}

    used = {l["cue"] for moments in data["spells"].values() for m in moments.values() for l in m["layers"]}
    if used != set(data["cues"]):
        raise SystemExit(f"cues without a layer or layers without a cue: {sorted(used ^ set(data['cues']))[:8]}")

    # ---- the cue steps ----
    cook = COOK.read_text(encoding="utf-8")
    if json.loads(cook)["guidNamespace"] != data["guidNamespace"]:
        raise SystemExit("assets/cook.json has another guidNamespace: every cue GUID would change")
    head = cook[: cook.rindex("\n  ]\n}")]
    head = re.sub(r',?\n    \{"op": "cue", "tool": "soundcook", "name": "gs\.[^\n]*', "", head).rstrip(",")
    steps = [line({"op": "cue", "tool": "soundcook", "name": name, "sounds": c["sounds"], "volume": c["volume"],
                   "pitch": c["pitch"], "positional": {"min": c["min"], "max": c["max"]}, "loop": c["loop"],
                   "maxCount": c["maxCount"], "stealingMode": c["stealing"], "scene": "Sfx"})
             for name, c in data["cues"].items()]
    cook = head + ",\n" + ",\n".join("    " + s for s in steps) + "\n  ]\n}\n"

    # ---- the data pack ----
    sequences = {name: {"events[SfxNotifierEvent#0].sound": "none"} for name in ALSO_SILENT["sequences"]}
    templates = {name: {f: "none" for f in fields} for name, fields in ALSO_SILENT["templates"].items()}
    for spell, moments in data["spells"].items():
        cast, block = moments["cast"], blocks.get(spell)
        sequence = f"more-spells.{spell}.cast"
        if spell not in SILENT_BEFORE:
            own = sequence in cores or block is not None and ("vfx" in block["cast"] or "releaseAt" in block["cast"])
            if not own:
                raise SystemExit(f"{spell} plays a game spell's own cast: give its block a cast.releaseAt, so it has a copy")
            sound = guid[cast["layers"][0]["cue"]] if cast["play"] == "sequence" else "none"
            sequences[sequence] = {"events[SfxNotifierEvent#0].sound": sound}
        elif cast["play"] == "sequence":
            raise SystemExit(f"{spell}: its cast sequence has no sound event to carry a cue")
    for spell, block in blocks.items():
        if spell not in data["spells"] or block.get("delivery", {}).get("type") != "projectile":
            continue
        flight = data["spells"][spell].get("flight")
        sound = guid[flight["layers"][0]["cue"]] if flight and flight["play"] == "projectile" else "none"
        templates[f"more-spells.{spell}.projectile"] = {"AudioResourceComponent.soundContainer": sound}
        templates[f"more-spells.{spell}.impact"] = {"OnDestroy.sfx": "none", "OnDestroy.notifier": "none"}
    for spell in BEAMS:
        templates[f"more-spells.{spell}.beam"] = {"AudioResourceComponent.soundContainer": "none"}

    pack = ["{", '  "format": 1,',
            '  "comment": ' + line("Generated by tools/spell-sounds.py from tools/spell-sounds.json: do not edit. The sounds the "
                                   "spells borrowed are silenced on the mod's own copies (never on the game's), and a moment with one "
                                   "layer carries its new cue here.") + ",",
            '  "sequences": {', ",\n".join(f"    {line(n)}: {line(v)}" for n, v in sorted(sequences.items())), "  },",
            '  "templates": {', ",\n".join(f"    {line(n)}: {line(v)}" for n, v in sorted(templates.items())), "  }", "}"]
    pack = "\n".join(pack) + "\n"

    # ---- the mod's table ----
    rows = []
    for spell, moments in data["spells"].items():
        kept = []
        for moment, m in moments.items():
            if m["play"] in ("sequence", "projectile"):
                continue
            if m["play"] == "zone" and "seconds" in m and m["seconds"] != blocks[spell]["delivery"]["seconds"]:
                raise SystemExit(f"{spell}: the zone lasts {blocks[spell]['delivery']['seconds']} s, the data says {m['seconds']}")
            if m["play"] == "during" and max(m["times"]) >= blocks[spell]["delivery"]["seconds"] * 1000:
                raise SystemExit(f"{spell}: {moment} comes when its zone is over")
            layers = []
            for l in m["layers"]:
                if ("lead" in l) != (m["play"] == "charge"):
                    raise SystemExit(f"{spell} {moment}: a charge's layers, and no others, have a lead")
                c = data["cues"][l["cue"]]
                row = {"cue": guid[l["cue"]], "name": l["cue"], "radius": c["max"]}
                row.update({k: l[k] for k in ("at", "repeat", "endBy", "lead") if k in l})
                if c["loop"]:
                    row["loop"] = True
                layers.append(row)
            extra = {k: v for k, v in m.items() if k != "layers"}
            delivery = blocks.get(spell, {}).get("delivery", {})
            if m["play"] == "after" and delivery.get("type") == "summon":
                extra["ahead"] = delivery["ahead"]
            kept.append(f"      {line(moment)}: " + line({**extra, "layers": layers}))
        if kept:
            rows.append(f"    {line(spell)}: {{\n" + ",\n".join(kept) + "\n    }")
    table = ('{\n  "comment": "Generated by tools/spell-sounds.py from tools/spell-sounds.json: do not edit.",\n'
             f'  "fadeOutMs": {data["fadeOutMs"]},\n  "spells": {{\n' + ",\n".join(rows) + "\n  }\n}\n")

    for text in (cook, pack, table):
        json.loads(text)
    return {COOK: cook, PACK: pack, TABLE: table}


def main():
    outputs = build()
    if "--check" in sys.argv[1:]:
        stale = [p.relative_to(ROOT).as_posix() for p, text in outputs.items()
                 if not p.exists() or p.read_text(encoding="utf-8") != text]
        if stale:
            raise SystemExit("stale, run python3 -I tools/spell-sounds.py: " + ", ".join(stale))
        print("the sound files match tools/spell-sounds.json")
        return
    for path, text in outputs.items():
        path.write_text(text, encoding="utf-8")
        print("wrote", path.relative_to(ROOT).as_posix())


if __name__ == "__main__":
    main()
