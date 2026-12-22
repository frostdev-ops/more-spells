#!/usr/bin/env python3
"""tools/looks-blocks.py on a copy of the mod: the committed blocks are what the recipes give, a second run changes nothing, a spell
switched off gets today's blocks back byte for byte, only looks ever change (and the one native that only shows), every line of a recipe is in a block or in looks/show.json
and not in both, no bolt flies or bursts as the game's Ice Bolt, a foe's look is on the foe, a change from a merge is taken over with --resync (the sounds branch's blocks too), and a piece slowed by
"speed" counts as long as it is then seen.

    python3 -I tests/looks_blocks.py
"""
import collections
import importlib.util
import json
import re
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "tools"))
import looks  # noqa: E402
import translations  # noqa: E402

TOOL = ROOT / "tools/looks-blocks.py"
NEVER = ("blink", "dimension-door", "orbital-strike")
MOMENTS = ("cast", "place", "trace", "hit", "land", "fly", "wear")
SHOWN = ("more-spells.ThunderStrikeLook", "more-spells.SearingStrikeLook")      # the natives that only show
SOUNDS = "vfx/sounds"

_spec = importlib.util.spec_from_file_location("looks_blocks_tool", TOOL)
tool = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(tool)


def git(*args):
    done = subprocess.run(["git", "-C", str(ROOT), *args], capture_output=True, text=True)
    return done.stdout if done.returncode == 0 else None


def every(x, key):
    """Every value of `key` anywhere in a block."""
    if isinstance(x, dict):
        for k, v in x.items():
            if k == key:
                yield v
            if k != "texts":
                yield from every(v, key)
    elif isinstance(x, list):
        for v in x:
            yield from every(v, key)


def sounds(block):
    """The sound natives a block runs."""
    return collections.Counter(r for r in every(block, "run") if re.fullmatch(r"more-spells\.\w*Sound\w*", str(r)))


def looks_in(block):
    return sorted(json.dumps([k, v], sort_keys=True) for k in ("vfx", "vfxAhead", "vfxSpacing") for v in every(block, k))


def plain(text):
    return translations.plain(translations.parse(text))


def only_looks_apart(x):
    """A block without "vfx", "vfxAhead", "vfxSpacing" and without effects that are nothing but a look."""
    if isinstance(x, dict):
        out = {}
        for k, v in x.items():
            if k in ("vfx", "vfxAhead", "vfxSpacing"):
                continue
            w = only_looks_apart(v)
            if (isinstance(v, list) and v and not w) or (k in ("cast", "style") and w == {}):
                continue
            out[k] = w
        return out
    if isinstance(x, list):
        return [only_looks_apart(v) for v in x
                if not (isinstance(v, dict) and "vfx" in v and set(v) <= {"vfx", "on", "at", "aimRange", "onFail"} and not v.get("onFail"))
                and not (isinstance(v, dict) and set(v) == {"run"} and v["run"] in SHOWN)]
    return x


def refs(x):
    """Every library look a block names."""
    if isinstance(x, dict):
        for k, v in x.items():
            if k == "vfx" and isinstance(v, dict) and v.get("name", "").startswith("kit-"):
                yield v
            elif k != "texts":
                yield from refs(v)
    elif isinstance(x, list):
        for v in x:
            yield from refs(v)


class Copy:
    """The mod's blocks, content and looks somewhere else, and the tool run on them."""

    def __init__(self, test):
        folder = tempfile.TemporaryDirectory(prefix="looks-blocks-")
        test.addCleanup(folder.cleanup)
        self.root = Path(folder.name)
        for part in ("blocks", "content", "looks"):
            shutil.copytree(ROOT / part, self.root / part)

    def run(self, *args, code=0):
        done = subprocess.run([sys.executable, "-I", str(TOOL), "--root", str(self.root), *args], capture_output=True, text=True)
        assert done.returncode == code, f"{args}: exit {done.returncode}, not {code}\n{done.stdout}{done.stderr}"
        return done.stdout

    def on(self, spells=None):
        path = self.root / "looks/on.json"
        data = json.loads(path.read_text())
        if spells is not None:
            path.write_text(json.dumps(data | {"spells": spells}))
        return data["spells"]

    def files(self):
        return {p.relative_to(self.root).as_posix(): p.read_bytes() for p in sorted(self.root.rglob("*")) if p.is_file()}

    def blocks(self, section):
        """{name: (file, its text)} of every spell or status."""
        out = {}
        for path in sorted((self.root / "blocks").glob("*.json")):
            if not path.name.startswith("kit"):
                text = path.read_text(encoding="utf-8")
                found = translations.parse(text).member(section)
                for name, _, node in found[2].members if found else []:
                    out[name] = (path.name, text[node.start:node.end])
        return out

    def stored(self, section):
        path = self.root / "looks/today.json"
        if not path.exists():
            return {}
        text = path.read_text(encoding="utf-8")
        found = translations.parse(text).member(section)
        return {name: text[node.start:node.end] for name, _, node in found[2].members} if found else {}


class LooksBlocks(unittest.TestCase):
    def test_the_blocks_are_what_the_recipes_say_and_a_second_run_changes_nothing(self):
        mod = Copy(self)
        mod.run()
        before = mod.files()
        mod.run("--write")
        self.assertEqual(before, mod.files())

    def test_off_gives_todays_blocks_back_and_on_again_the_same_as_before(self):
        mod = Copy(self)
        dressed, on = mod.files(), (mod.root / "looks/on.json").read_text()
        today = {s: mod.blocks(s) for s in ("spells", "statuses")}
        today_stored = {s: mod.stored(s) for s in ("spells", "statuses")}
        mod.on([])
        mod.run("--write")
        self.assertFalse((mod.root / "looks/today.json").exists())
        self.assertEqual(json.loads((mod.root / "looks/show.json").read_text())["spells"], {})
        for section in ("spells", "statuses"):
            for name, (file, text) in mod.blocks(section).items():
                self.assertEqual(text, today_stored[section].get(name, today[section][name][1]), f"{file} {name}")
        undressed = mod.files()
        (mod.root / "looks/on.json").write_text(on)
        mod.run("--write")
        self.assertEqual(dressed, mod.files())
        # one spell alone: nothing else moves
        mod.on([])
        mod.run("--write")
        self.assertEqual(undressed, mod.files())
        mod.on(["fire-darts"])
        mod.run("--write")
        changed = [n for n, (_, text) in mod.blocks("spells").items() if text != today_stored["spells"].get(n, today["spells"][n][1])]
        self.assertEqual(changed, ["fire-darts"])

    def test_only_looks_differ_from_todays_text(self):
        mod = Copy(self)
        for section in ("spells", "statuses"):
            now = mod.blocks(section)
            for name, text in mod.stored(section).items():
                self.assertEqual(only_looks_apart(plain(now[name][1])), only_looks_apart(plain(text)), name)

    def test_the_untouched_spells_stay_untouched(self):
        mod = Copy(self)
        self.assertFalse(set(NEVER) & set(mod.on()))
        self.assertFalse(set(NEVER) & set(mod.stored("spells")))
        mod.on(mod.on() + ["orbital-strike"])
        self.assertIn("never dressed", mod.run("--write", code=1))

    def test_every_line_of_a_recipe_plays_from_one_place(self):
        mod = Copy(self)
        book = looks.recipes()
        spells, statuses = mod.blocks("spells"), mod.blocks("statuses")
        shows = json.loads((mod.root / "looks/show.json").read_text())["spells"]
        have = set(looks.kit())                 # a spell that names a piece this checkout hasn't got waits, in today's look
        ready = [n for n in mod.on() if all(p["piece"] in have for ps in looks.parts(n, book).values() for p in ps)]
        self.assertEqual(sorted(shows), sorted(ready))
        for name, show in shows.items():
            parts = looks.parts(name, book)
            if name == "meteor":                # its stones and their ends are looks of its own names; the show has the cast
                self.assertEqual([m for m in MOMENTS if m in show], ["cast"])
                continue
            want = collections.Counter((p["piece"], p.get("size", 1)) for ps in parts.values() for p in ps)
            shown = collections.Counter((p["piece"], p.get("size", 1)) for m in MOMENTS for p in show.get(m, []))
            for worn in list(show.get("worn", {}).values())[:1]:
                shown.update((p["piece"], p.get("size", 1)) for p in worn)
            mine = [plain(spells[name][1])] if name in spells else []
            mine += [plain(text) for s, (_, text) in statuses.items() if s.startswith(name) or (name, s) == ("resurrection", "resurrection-second-wind")]
            ends = [v for _, vs in tool.ENDS.values() for v in vs]     # how a status ends is the tool's, no line of the recipe
            blocked = {(v["name"][4:], v.get("size", 1)) for block in mine for v in refs(block) if v not in ends}
            for key in set(want) | set(shown) | blocked:
                self.assertEqual(want[key], shown[key] + (key in blocked), f"{name}: {key} recipe {want[key]}, show {shown[key]}, block {key in blocked}")

    def test_every_projectile_and_every_impact_names_a_look(self):
        """Kiln's projectile and its burst are copies of the game's Ice Bolt: what names no look of its own must be told to have none."""
        def check(mod, spells):
            path = mod.root / "content/looks.json"
            rules = json.loads(path.read_text())["templates"] if path.exists() else {}
            self.assertTrue(all(r == {"VfxComponentResource.vfx": "none"} for r in rules.values()))
            bolts = {n: d for n, (_, text) in spells.items() if (d := plain(text).get("delivery") or {}).get("type") == "projectile"}
            for name, d in bolts.items():
                bursts = any("vfx" in e or "vfx" in (e.get("area") or {}) for e in d.get("onImpact", []))      # Kiln takes the Ice Bolt's away itself
                self.assertNotEqual("vfx" in d, f"more-spells.{name}.projectile" in rules, f"{name} in flight")
                self.assertNotEqual(bursts, f"more-spells.{name}.impact" in rules, f"{name} where it stops")
            self.assertLessEqual({r.split(".")[1] for r in rules}, set(bolts))
            return bolts
        mod = Copy(self)
        bolts = check(mod, mod.blocks("spells"))
        self.assertLessEqual({"scorching-ray", "frost-shard", "magic-missile"}, set(bolts))
        self.assertLessEqual(set(bolts), set(mod.on()))         # every bolt is dressed, so no spell of the mod is left out
        mod.on([])                      # today's looks are today's: no rule stays behind
        mod.run("--write")
        self.assertFalse((mod.root / "content/looks.json").exists())

    def test_a_foes_look_is_on_the_foe(self):
        """A spell cast on oneself strikes through its areas: what a struck foe wears is there, not on the caster."""
        mod = Copy(self)
        shows = json.loads((mod.root / "looks/show.json").read_text())["spells"]
        spells, statuses = mod.blocks("spells"), mod.blocks("statuses")

        def names(found):
            return {v["name"] for v in refs(found)}
        burst = plain(spells["sunburst"][1])["delivery"]["effects"]
        pulse = plain(statuses["sunburst-aura"][1])["onTick"]
        self.assertIn("kit-hit-star", names([e["area"]["effects"] for e in burst if "area" in e]))
        self.assertIn("kit-hit-flame", names([e["area"]["effects"] for e in pulse if "area" in e]))
        self.assertNotIn("hit", shows["sunburst"])
        guardians = plain(statuses["spirit-guardians-aura"][1])["onTick"]
        self.assertTrue(list(every([e["area"]["effects"] for e in guardians if "area" in e], "vfx")))
        self.assertNotIn("kit-hit-flame", names(plain(spells["meteor-swarm"][1])))       # its code strikes: the show has the look
        self.assertEqual([p["piece"] for p in shows["meteor-swarm"]["hit"]], ["hit-flame"])

    def test_what_repeats_at_its_place_says_until_when(self):
        """Without "seconds" the show plays a line with "every" once. What is held (a copy of the game's spell) ends with the hand."""
        shows = json.loads((ROOT / "looks/show.json").read_text())["spells"]
        films, found = looks.films(), []
        for name, show in shows.items():
            again = [p for p in show.get("place", []) if "every" in p]
            if again and show["delivery"] != "copy":
                found.append(name)
                self.assertGreaterEqual(show.get("seconds", 0), films.get(name, {}).get("lasts", 1), name)
                for p in again:
                    self.assertGreater(show["seconds"] * 1000, p.get("at", 0) + p["every"], f"{name}: {p['piece']} never comes again")
        self.assertIn("sunburst", found)

    def test_a_status_starts_and_ends_in_its_spells_own_look(self):
        """Hold Person's chains break, Word of Recall leaves in gold; switched back, a crystal shatters and the game's Blink bursts as before. What the
        effects do stays in both."""
        def shown(copy, status, where):
            effects = plain(copy.blocks("statuses")[status][1])[where]
            names = [v["name"] if isinstance(v, dict) else v for v in (e["vfx"] for e in effects if "vfx" in e)]
            return names, [{k: v for k, v in e.items() if k != "vfx"} for e in effects if set(e) != {"vfx"}]
        copy = Copy(self)
        new = {status: shown(copy, status, where) for status, (where, _) in tool.ENDS.items()}
        copy.on([s for s in copy.on() if s not in ("hold-person", "word-of-recall")])
        copy.run("--write")
        old = {status: shown(copy, status, where) for status, (where, _) in tool.ENDS.items()}
        self.assertEqual({s: names for s, (names, _) in new.items()}, {"hold-person-held": ["kit-hit-grit", "kit-hit-star"],
                         "word-of-recall-jump-ammo": ["kit-heal-bloom"], "word-of-recall-jump": ["kit-heal-bloom"]})
        self.assertEqual({s: names for s, (names, _) in old.items()}, {"hold-person-held": ["hold-shatter"],
                         "word-of-recall-jump-ammo": ["game:VFX_Skill_Blink_Attack_Explosion"], "word-of-recall-jump": ["game:VFX_Skill_Blink_Attack_Explosion"]})
        for status in new:
            self.assertEqual(new[status][1], old[status][1], status)
        self.assertEqual(new["word-of-recall-jump"][1][0]["teleport"], {"to": "respawn"})

    def test_the_rays_lines_lie_on_the_rays(self):
        """Kiln turns the extra bolts of a fan by "spread" to each side (docs/kiln/modding/blocks.md, "Multishot"). They leave together, and each foe is
        struck by one of them: one flame on it, in its middle."""
        spell = plain(Copy(self).blocks("spells")["scorching-ray"][1])
        show = json.loads((ROOT / "looks/show.json").read_text())["spells"]["scorching-ray"]
        fan = spell["delivery"]["spread"]
        self.assertEqual(sorted(p.get("yaw", 0) for p in show["trace"]), [-fan, 0, fan])
        self.assertLess(max(p.get("at", 0) for p in show["trace"]), 200, "one fan, not one ray after another")
        self.assertEqual([(p["piece"], p.get("side", 0)) for p in show["hit"]], [("hit-flame", 0)])

    def test_what_comes_three_times_a_second_is_dim(self):
        """More than three bright flashes a second are too many, and the game pays four darts a second. Measured on films with a foe at 7 m: the lights one
        dart carries add up to 3 at most, and nothing it strikes lights up above 5. Fire Darts' hit was measured alone, at full brightness, and is well under."""
        recipes = json.loads((ROOT / "looks/recipes.json").read_text())["spells"]
        kit, fast = looks.kit(), []

        def light(line):
            piece, *numbers = line.split()
            return (kit[piece].get("light") or {}).get("brightness", 0) * float(dict(n.split("=") for n in numbers).get("brightness", 1))

        for name, film in looks.films().items():
            if name not in recipes or (film.get("shots") or 1) < 2 or not 0 < film["every"] <= 0.34:
                continue
            fast.append(name)
            with self.subTest(spell=name):
                self.assertLessEqual(sum(map(light, recipes[name]["fly"])), 3, f"{name}: the light of its flight")
                for line in recipes[name].get("hit", []) + recipes[name].get("land", []):
                    if (name, line) != ("fire-darts", "hit-flame"):
                        self.assertLessEqual(light(line), 5, f"{name}: {line}")
        self.assertEqual(sorted(fast), ["fire-darts", "frost-darts", "magic-missile", "shocking-darts", "venom-darts"])

    def test_a_merged_change_is_refused_until_resync_takes_it_over(self):
        mod = Copy(self)
        path = mod.root / "blocks/evocation.json"
        before = mod.blocks("spells")["cone-of-cold"][1]
        today = mod.stored("spells")["cone-of-cold"]
        self.assertIn('"manaCost": 140, "vfx"', before)
        text = path.read_text(encoding="utf-8").replace(before, before.replace('"manaCost": 140, "vfx"', '"manaCost": 140, "releaseAt": 0.65, "vfx"'))
        path.write_text(text, encoding="utf-8")
        merged = path.read_bytes()
        self.assertIn("--resync", mod.run(code=1))
        self.assertIn("--resync", mod.run("--write", code=1))
        self.assertEqual(path.read_bytes(), merged)
        said = plain(mod.blocks("spells")["cone-of-cold"][1])
        mod.run("--resync")
        mod.run()
        self.assertEqual(plain(mod.blocks("spells")["cone-of-cold"][1]), said)
        self.assertEqual(len(path.read_bytes()), len(merged))
        mod.on([])
        mod.run("--write")
        back = mod.blocks("spells")["cone-of-cold"][1]
        expected = plain(today)
        expected["cast"]["releaseAt"] = 0.65
        self.assertEqual(plain(back), expected)
        lines = [(a, b) for a, b in zip(today.splitlines(), back.splitlines()) if a != b]        # laid out as it was written
        self.assertEqual((len(back.splitlines()), len(lines)), (len(today.splitlines()), 1))

    @unittest.skipIf(git("rev-parse", "--verify", "-q", SOUNDS) is None, "no sounds branch here")
    def test_the_sounds_branchs_blocks_take_the_looks(self):
        """Merging vfx/sounds: take its version of each block file, then --resync. Every block has that branch's sound natives and
        release times, and the looks it has now."""
        names = [n.split("/")[-1] for n in git("ls-tree", "--name-only", SOUNDS, "blocks/").split()]
        names = [n for n in names if not n.startswith("kit")]
        now, theirs, mod = Copy(self), Copy(self), Copy(self)
        for name in names:
            for copy in (theirs, mod):
                (copy.root / "blocks" / name).write_text(git("show", f"{SOUNDS}:blocks/{name}"), encoding="utf-8")
        mod.run("--resync")
        mod.run()
        merged_here = any(sounds(plain(text)) for s in ("spells", "statuses") for _, text in now.blocks(s).values())
        heard = 0
        for section in ("spells", "statuses"):
            result, current = mod.blocks(section), now.blocks(section)
            for name, (file, text) in theirs.blocks(section).items():
                said, got = plain(text), plain(result[name][1])
                self.assertEqual(sounds(said) - sounds(got), collections.Counter(), f"{file} {name}")
                self.assertEqual(list(every(said, "releaseAt")), list(every(got, "releaseAt")), f"{file} {name}")
                self.assertEqual(only_looks_apart(said), only_looks_apart(got), f"{file} {name}")
                self.assertEqual(looks_in(got), looks_in(plain(current[name][1])), f"{file} {name}")
                if merged_here:         # and in this checkout itself, once the branches are one
                    self.assertEqual(sounds(said) - sounds(plain(current[name][1])), collections.Counter(), f"{file} {name}")
                heard += sum(sounds(got).values())
        self.assertGreater(heard, 10)
        mod.on([])                      # switched off, the files are the sounds branch's, byte for byte
        mod.run("--write")
        for name in names:
            self.assertEqual((mod.root / "blocks" / name).read_bytes(), (theirs.root / "blocks" / name).read_bytes(), name)

    def test_a_moving_zone_carries_no_looping_look_in_its_block(self):
        """Kiln replays a moving zone's block look at every hit, so a looping one would pulse; the show holds it and moves it."""
        mod, pieces = Copy(self), looks.kit()
        shows = json.loads((mod.root / "looks/show.json").read_text())["spells"]
        moving = {n: z for n, (_, text) in mod.blocks("spells").items() if "moves" in (z := plain(text).get("delivery") or {})}
        self.assertIn("cloudkill", moving)
        for name, zone in moving.items():
            look = zone.get("vfx")
            if isinstance(look, dict) and look.get("name", "").startswith("kit-"):
                self.assertIsNotNone(tool.span(pieces[look["name"][4:]]), name)
        self.assertNotIn("vfx", moving["cloudkill"])
        # Flaming Sphere's ball rides too: held and carried by the show (no "seconds"), and the block shows none
        self.assertNotIn("vfx", moving["flaming-sphere"])
        ball = shows["flaming-sphere"]["place"][0]
        self.assertEqual((ball["piece"], "moves" in ball, "seconds" in ball), ("orb-roll", True, False))
        self.assertEqual([p["piece"] for p in shows["cloudkill"]["place"] if "moves" in p], ["volume-creep", "volume-front"])

    def test_every_ground_field_still_gets_its_edge_lights(self):
        """src/Impacts/GroundRim.cs starts them from the zone's own signal: each of its spells is a round zone that stays put and
        says where it appears, with the new looks in its block and with today's back."""
        rim = (ROOT / "src/Impacts/GroundRim.cs").read_text(encoding="utf-8")
        palette = re.findall(r'\("([a-z-]+)", 0x[0-9a-f]{8}\)', rim.split("Palette =")[1].split("];")[0])
        self.assertEqual(len(palette), 13)
        table = json.loads((ROOT / "src/Show/SpellSounds.json").read_text(encoding="utf-8"))["spells"]
        game = (ROOT / "src/Show/LookGame.cs").read_text(encoding="utf-8")
        self.assertLess(game.index("GroundRim.Appeared(spell, at);"), game.index("if (Spell(spell) is { } look) _show?.Zone("))
        mod, off = Copy(self), Copy(self)
        off.on([])
        off.run("--write")
        for copy in (mod, off):
            spells = copy.blocks("spells")
            for name in palette:
                block = plain(spells[name][1])
                zone = block["delivery"]
                self.assertEqual(zone["type"], "zone", name)
                self.assertFalse({"shape", "followsCaster", "moves"} & set(zone), name)
                self.assertIn({"run": "more-spells.SoundZone"}, block.get("onCast", []), name)
                self.assertIn("zone", [m.get("play") for m in table[name].values() if isinstance(m, dict)], name)

    def test_a_piece_slowed_by_speed_lasts_longer_and_is_not_laid_on_itself(self):
        """The kit's spawn hook divides a particle's life by "speed", so a slowed piece may fill its zone by itself."""
        for shader in tool.STRETCHED:
            source = ROOT / "shaders" / (Path(shader).stem + ".hlsl")
            self.assertIn("s.life /= quick(c);", source.read_text(encoding="utf-8"), shader)
        particle = {"burst": 1, "lifetime": [2, 4], "delay": 0.5}
        kit = {"particles": [particle | {"shader": {"file": tool.STRETCHED[0]}}]}
        self.assertEqual((tool.span(kit), tool.span(kit, 0.5), tool.span(kit, 0)), (4.5, 8.5, 80.5))
        self.assertEqual(tool.span({"particles": [particle]}, 0.5), 4.5)
        mod, pieces = Copy(self), looks.kit()
        for name, (_, text) in mod.blocks("spells").items():
            zone = plain(text).get("delivery") or {}
            look = zone.get("vfx")
            if isinstance(look, dict) and look.get("loop"):
                length = tool.span(pieces[look["name"][4:]], (look.get("parameters") or {}).get("speed", 1))
                self.assertLess(length, zone["seconds"] - 0.5, name)
        circle = plain(mod.blocks("spells")["warding-circle"][1])["delivery"]["vfx"]
        self.assertNotIn("loop", circle)


if __name__ == "__main__":
    unittest.main()
