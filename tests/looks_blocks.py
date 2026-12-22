#!/usr/bin/env python3
"""tools/looks-blocks.py on a copy of the mod: the committed blocks are what the recipes give, a second run changes nothing, a spell
switched off gets today's blocks back byte for byte, only looks ever change (and the one native that only shows), every line of a recipe is in a block or in looks/show.json
and not in both, and a change from a merge is taken over with --resync.

    python3 -I tests/looks_blocks.py
"""
import collections
import json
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
            if (isinstance(v, list) and v and not w) or (k == "cast" and w == {}):
                continue
            out[k] = w
        return out
    if isinstance(x, list):
        return [only_looks_apart(v) for v in x
                if not (isinstance(v, dict) and "vfx" in v and set(v) <= {"vfx", "on", "at", "aimRange", "onFail"} and not v.get("onFail"))
                and v != {"run": "more-spells.ThunderStrikeLook"}]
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
            blocked = {(v["name"][4:], v.get("size", 1)) for block in mine for v in refs(block)}
            for key in set(want) | set(shown) | blocked:
                self.assertEqual(want[key], shown[key] + (key in blocked), f"{name}: {key} recipe {want[key]}, show {shown[key]}, block {key in blocked}")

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
        mod.run("--resync")
        mod.run()
        self.assertEqual(path.read_bytes(), merged)
        mod.on([])
        mod.run("--write")
        back = mod.blocks("spells")["cone-of-cold"][1]
        expected = plain(today)
        expected["cast"]["releaseAt"] = 0.65
        self.assertEqual(plain(back), expected)


if __name__ == "__main__":
    unittest.main()
