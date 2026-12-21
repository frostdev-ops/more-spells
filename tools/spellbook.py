#!/usr/bin/env python3
"""Write the frostdev.io spellbook data (src/data/moreSpells.json) from this mod's own files.

    python3 -I tools/spellbook.py <catalog client.json> <out.json>

Every number and text comes from the blocks, content/core.json and blocks/loot.json, so the page says what the game does:
  - school and order: the Spells tab's headings (src/SpellMenu.cs, i18n/en.json "menu/<key>")
  - tier: the treasure-t<N> loot table that holds the charges; caster: any caster-t<N> table holds them
  - effect: the charges' description; perk/bonus: the Eternal's signature perk, the one perk in its list that is a block of this mod
    (core spells: the blocks/core.json perk whose GUID the content/core.json Eternal item lists)
  - mana/eterMana: the cast's mana cost (core spells: the item rule impactValues.ManaCost)
  - recipe/eternal/makes: the two Alchemist recipes, with the game's English item names from Kiln's catalog
The catalog is the one `kiln lint` reads (~/.local/share/kiln/catalog/client.json).
"""
import json
import pathlib
import re
import sys
import uuid

ROOT = pathlib.Path(__file__).resolve().parent.parent
BLOCKS_NS = uuid.UUID('6f6d2a44-53c1-5c52-9d51-0a3c6e1f2b77')   # Kiln's block GUIDs: uuid5(this, '<mod>:<kind>:<name>')


def jsonc(path):
    """Read a JSONC file: drop // and /* */ comments outside strings and trailing commas."""
    text, out, i, in_str = path.read_text(encoding='utf-8'), [], 0, False
    while i < len(text):
        c = text[i]
        if in_str:
            out.append(c)
            if c == '\\':
                out.append(text[i + 1])
                i += 2
                continue
            if c == '"':
                in_str = False
        elif c == '"':
            in_str = True
            out.append(c)
        elif text.startswith('//', i):
            j = text.find('\n', i)
            i = j if j >= 0 else len(text)
            continue
        elif text.startswith('/*', i):
            i = text.index('*/', i) + 2
            continue
        else:
            out.append(c)
        i += 1
    return json.loads(re.sub(r',(\s*[}\]])', r'\1', ''.join(out)))


def schools():
    """The Spells tab's headings in order, each with its spells, from src/SpellMenu.cs."""
    src = (ROOT / 'src/SpellMenu.cs').read_text(encoding='utf-8')
    body = src[src.index('internal static readonly School[] Schools'):]
    body = body[:body.index('\n    ];')]
    en = json.loads((ROOT / 'i18n/en.json').read_text(encoding='utf-8'))
    out = []
    for key, spells in re.findall(r'new\("([a-z-]+)",\s*\[(.*?)\]\)', body, re.S):
        heading = en['menu/' + key]
        heading = heading['en'] if isinstance(heading, dict) else heading
        out.append((heading, re.findall(r'"([a-z-]+)"', spells)))
    return out


def main(catalog_path, out_path):
    catalog = json.loads(pathlib.Path(catalog_path).read_text(encoding='utf-8'))
    game_names = {i['name']: i.get('displayName') for i in catalog['sections']['items'] if i.get('name')}

    spells, perks, core_perks = {}, {}, {}
    for path in sorted((ROOT / 'blocks').glob('*.json')):
        blocks = jsonc(path)
        spells.update(blocks.get('spells') or {})
        perks.update(blocks.get('perks') or {})
        if path.name == 'core.json':
            core_perks.update(blocks.get('perks') or {})

    core = json.loads((ROOT / 'content/core.json').read_text(encoding='utf-8'))
    core_items = {a['name']: a for a in core['items']['add']}
    core_rules = core['items']
    core_recipes = {r['outputs'][0]['item']: r for r in core['recipes']['add']}

    loot = jsonc(ROOT / 'blocks/loot.json')['lootTables']
    tier_of, caster = {}, set()
    for table, body in loot.items():
        kind, n = re.fullmatch(r'(treasure|caster)-t(\d)', table).groups()
        for e in body['entries']:
            key = e['item'].removeprefix('more-spells.')
            if kind == 'treasure':
                if key in tier_of and tier_of[key] != int(n):
                    raise SystemExit(f'{key} is in two treasure tiers')
                tier_of[key] = int(n)
            else:
                caster.add(key)

    def item_name(name):
        if name.startswith('more-spells.'):
            key = name.removeprefix('more-spells.')
            if key in spells:
                return spells[key]['name']
            if name in core_items:
                return core_items[name]['displayName']
            raise SystemExit(f'unknown mod item {name}')
        shown = game_names.get(name)
        if not shown:
            raise SystemExit(f'no English name for {name} in the catalog')
        return shown

    def needs(pairs):
        return ' · '.join(f'{count} × {item_name(name)}' for name, count in pairs)

    book = []
    for school, keys in schools():
        for key in keys:
            if key in spells:
                s = spells[key]
                e = s['eternal']
                signature = [p for p in e['perks'] if p in perks]
                if len(signature) != 1:
                    raise SystemExit(f'{key}: expected one signature perk, found {signature}')
                perk = perks[signature[0]]
                entry = dict(name=s['name'], effect=s['description'], mana=s['cast']['manaCost'],
                             eterMana=e.get('manaCost', s['cast']['manaCost']), makes=s['recipe'].get('makes', 1),
                             recipe=needs(s['recipe']['needs'].items()), eternal=needs(e['recipe']['needs'].items()))
            else:
                item = 'more-spells.' + key
                if item not in core_items:
                    raise SystemExit(f'{key} is in the Spells tab but has no block or core item')
                listed_perks = core_items[item + '-eternal']['perks']   # blocks/core.json holds the core signatures
                found = [p for p in core_perks if str(uuid.uuid5(BLOCKS_NS, f'more-spells:perk:{p}')) in listed_perks]
                if len(found) != 1:
                    raise SystemExit(f'{key}: expected one signature perk block, found {found}')
                perk = perks[found[0]]
                recipe, eternal = core_recipes[item], core_recipes[item + '-eternal']
                entry = dict(name=core_items[item]['displayName'], effect=core_items[item]['description'],
                             mana=core_rules[item]['impactValues.ManaCost'],
                             eterMana=core_rules[item + '-eternal']['impactValues.ManaCost'],
                             makes=recipe['outputs'][0]['count'],
                             recipe=needs((i['item'], i['count']) for i in recipe['inputs']),
                             eternal=needs((i['item'], i['count']) for i in eternal['inputs']))
            if key not in tier_of:
                raise SystemExit(f'{key} is in no treasure table')
            book.append(dict(key=key, name=entry['name'], school=school, tier=tier_of[key], effect=entry['effect'],
                             perk=perk['name'], bonus=perk['description'], mana=entry['mana'], eterMana=entry['eterMana'],
                             caster=key in caster, makes=entry['makes'], recipe=entry['recipe'], eternal=entry['eternal']))

    listed = {b['key'] for b in book}
    missing = sorted(set(spells) - listed - {'orbital-strike'})   # Orbital Strike is creative mode's only: no loot, no recipe
    if missing:
        raise SystemExit(f'spells missing from the Spells tab: {missing}')
    pathlib.Path(out_path).write_text(json.dumps(book, indent=2, ensure_ascii=False) + '\n', encoding='utf-8')
    print(f'{len(book)} spells in {len({b["school"] for b in book})} schools -> {out_path}')


if __name__ == '__main__':
    if len(sys.argv) != 3:
        raise SystemExit(__doc__)
    main(sys.argv[1], sys.argv[2])
