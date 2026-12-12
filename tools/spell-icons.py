#!/usr/bin/env python3
"""Generate or check the Kiln boot manifest against the mod's actual spell items."""
import argparse
import json
from pathlib import Path
import re
from uuid import UUID, uuid5

ROOT = Path(__file__).resolve().parents[1]
ASSETS = ROOT / "assets"
MANIFEST = ASSETS / "assets.json"
# Kiln.BlockIds.Derive("more-spells", "item", key), including the pre-rename key.
NAMESPACE = UUID("6f6d2a44-53c1-5c52-9d51-0a3c6e1f2b77")


def spell_ids():
    for path in sorted((ROOT / "blocks").glob("*.json")):
        # Keep quoted strings (including schema URLs) intact when removing JSONC comments.
        data = re.sub(r'("(?:[^"\\]|\\.)*")|//[^\n]*', r'\1', path.read_text())
        for name, spell in json.loads(data).get("spells", {}).items():
            key = spell.get("was", name)
            for suffix in ("", "-eternal") if "eternal" in spell else ("",):
                yield name + suffix, uuid5(NAMESPACE, f"more-spells:item:{key}{suffix}")
    # The four copied spells and their Eternals have explicit save IDs.
    for item in json.loads((ROOT / "content/core.json").read_text())["items"]["add"]:
        yield item["name"].removeprefix("more-spells."), UUID(item["guid"])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--write", action="store_true", help="refresh spell entries in assets/assets.json")
    args = parser.parse_args()
    items = sorted(spell_ids())
    names = {name for name, _ in items}
    if len(names) != len(items) or len({guid for _, guid in items}) != len(items):
        raise SystemExit("Duplicate spell name or item GUID")
    files = {path.stem for path in (ASSETS / "icons").glob("*.png")}
    if names != files:
        raise SystemExit(f"Missing icons: {sorted(names-files)}. Extra icons: {sorted(files-names)}")
    entries = [dict(kind="icon", guid=str(guid), file=f"icons/{name}.png") for name, guid in items]
    manifest = json.loads(MANIFEST.read_text()) if MANIFEST.exists() else {"format": 1, "entries": []}
    other = [e for e in manifest["entries"] if not (e["kind"] == "icon" and e["file"].startswith("icons/"))]
    if args.write:
        manifest["entries"] = other + entries
        MANIFEST.write_text(json.dumps(manifest, indent=2) + "\n")
    elif manifest["entries"] != other + entries:
        raise SystemExit("Spell icon bindings are out of date. Run tools/spell-icons.py --write")
    print(f"Mapped {len(items)} spell items to {len(files)} icons.")


if __name__ == "__main__":
    main()
