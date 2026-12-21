#!/usr/bin/env python3
"""More Spells' French and German texts.

The English texts stay where they are: each block's "name" and "description" in blocks/*.json, each copied spell's "displayName"
and "description" in content/core.json, and the lines the C# code says (chat, the /spells guide, the crafting menu) in i18n/en.json.
Every translation of a language sits in one table, i18n/<language>.json: per text a key, the English it translates ("en") and the
translation ("text"). The C# code reads its lines from the tables (embedded in MoreSpells.dll); this script writes the blocks' lines
into each block as Kiln's "texts" map.

    python3 -I tools/translations.py            check: exit 1 when a text has no translation, a translation's English changed, a
                                                table holds a key nothing uses, or the blocks' "texts" differ from the tables
    python3 -I tools/translations.py --write    put the tables' texts into the blocks (and keep the tables in source order)

A changed English text leaves its translation out of the blocks until the table's "en" is set to the new English along with the
reviewed "text". tests/Translations.cs checks the same and the numbers in each translation against the English.
"""
import argparse
import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
LANGUAGES = ("fr", "de")
SECTIONS = ("spells", "statuses", "perks", "abilities", "items")
CODE_TEXTS = ROOT / "i18n" / "en.json"


# ---------------------------------------------------------------- JSONC with positions: just enough to edit a block in place ----

class Node:
    def __init__(self, kind, start, end, value=None, members=None):
        self.kind, self.start, self.end, self.value, self.members = kind, start, end, value, members or []

    def member(self, key):
        return next((m for m in self.members if m[0] == key), None)


class Parser:
    def __init__(self, text):
        self.t, self.n = text, len(text)

    def skip(self, i):
        t = self.t
        while i < self.n:
            if t[i] in " \t\r\n\ufeff":
                i += 1
            elif t.startswith("//", i):
                j = t.find("\n", i)
                i = self.n if j < 0 else j
            elif t.startswith("/*", i):
                i = t.index("*/", i + 2) + 2
            else:
                break
        return i

    def string(self, i):
        j = i + 1
        while self.t[j] != '"':
            j += 2 if self.t[j] == "\\" else 1
        return json.loads(self.t[i:j + 1]), j + 1

    def value(self, i):
        i = self.skip(i)
        c = self.t[i]
        if c == "{":
            members, j = [], self.skip(i + 1)
            while self.t[j] != "}":
                key_start = j
                key, j = self.string(j)
                j = self.skip(j)
                assert self.t[j] == ":", f"':' expected at {j}"
                node, j = self.value(j + 1)
                members.append((key, key_start, node))
                j = self.skip(j)
                if self.t[j] == ",":
                    j = self.skip(j + 1)
            return Node("object", i, j + 1, members=members), j + 1
        if c == "[":
            items, j = [], self.skip(i + 1)
            while self.t[j] != "]":
                node, j = self.value(j)
                items.append(node)
                j = self.skip(j)
                if self.t[j] == ",":
                    j = self.skip(j + 1)
            return Node("array", i, j + 1, value=items), j + 1
        if c == '"':
            s, j = self.string(i)
            return Node("string", i, j, value=s), j
        m = re.compile(r"-?[0-9.eE+-]+|true|false|null").match(self.t, i)
        assert m, f"value expected at {i}"
        return Node("scalar", i, m.end(), value=m.group()), m.end()


def parse(text):
    node, _ = Parser(text).value(0)
    return node


# ------------------------------------------------------------------------------------------------ the English texts, in order ----

def sources():
    """Yields (path, object node, key prefix, {field: English}, text) per block that has English texts, in file order."""
    for path in sorted((ROOT / "blocks").glob("*.json")):
        text = path.read_text(encoding="utf-8")
        root = parse(text)
        for section in SECTIONS:
            sec = root.member(section)
            if not sec:
                continue
            for name, _, block in sec[2].members:
                fields = english(block)
                if fields:
                    yield path, block, f"{section}/{name}", fields, text
                eternal = block.member("eternal") if section == "spells" else None
                if eternal:
                    e = eternal[2]
                    efields = english(e)
                    # Kiln names an eternal "Eternal <spell>" in English only: every language needs a name of its own
                    efields.setdefault("name", "Eternal " + fields["name"])
                    yield path, e, f"{section}/{name}/eternal", efields, text
    path = ROOT / "content" / "core.json"
    text = path.read_text(encoding="utf-8")
    for item in parse(text).member("items")[2].member("add")[2].value:
        fields = {}
        for field, source in (("name", "displayName"), ("description", "description")):
            m = item.member(source)
            if m and m[2].value:
                fields[field] = m[2].value
        yield path, item, "content/" + item.member("name")[2].value, fields, text


def english(block):
    out = {}
    for field in ("name", "description"):
        m = block.member(field)
        if m and m[2].kind == "string" and m[2].value.strip():
            out[field] = m[2].value
    return out


def english_texts():
    """Every key with its English text: the blocks', then the code's (i18n/en.json)."""
    texts = {}
    for _, _, prefix, fields, _ in sources():
        for field, value in fields.items():
            texts[f"{prefix}/{field}"] = value
    for key, value in json.loads(CODE_TEXTS.read_text(encoding="utf-8")).items():
        texts[key] = value
    return texts


# --------------------------------------------------------------------------------------------------------- tables and checks ----

def table(language):
    path = ROOT / "i18n" / f"{language}.json"
    return json.loads(path.read_text(encoding="utf-8")) if path.exists() else {}


def write_table(language, entries, order):
    keys = [k for k in order if k in entries] + sorted(k for k in entries if k not in order)
    out = {k: {"en": entries[k]["en"], "text": entries[k]["text"]} for k in keys}
    body = "{\n" + ",\n".join(f"  {json.dumps(k, ensure_ascii=False)}: {json.dumps(v, ensure_ascii=False)}" for k, v in out.items()) + "\n}\n"
    (ROOT / "i18n" / f"{language}.json").write_text(body, encoding="utf-8")


def current(entry, en):
    return entry and entry.get("en") == en and (entry.get("text") or "").strip()


def wanted(prefix, fields, tables):
    """The "texts" map a block should carry: per language the current translations of its English fields."""
    out = {}
    for language in LANGUAGES:
        lang = {}
        for field, en in fields.items():
            entry = tables[language].get(f"{prefix}/{field}")
            if current(entry, en):
                lang[field] = entry["text"]
        if lang:
            out[language] = lang
    return out


def render(texts, indent):
    def one(lang):
        return "{ " + ", ".join(f'"{f}": {json.dumps(v, ensure_ascii=False)}' for f, v in lang.items()) + " }"
    if all(set(v) == {"name"} for v in texts.values()):
        return '"texts": { ' + ", ".join(f'"{k}": {one(v)}' for k, v in texts.items()) + " }"
    inner = ",\n".join(f'{indent}  "{k}": {one(v)}' for k, v in texts.items())
    return f'"texts": {{\n{inner}\n{indent}}}'


def line_indent(text, pos):
    start = text.rfind("\n", 0, pos) + 1
    return re.match(r"[ \t]*", text[start:]).group()


def edits_for(block, fields, texts, text, source_field):
    """The edit that makes the block carry exactly `texts` (an empty map: no "texts" member)."""
    existing = block.member("texts")
    if existing:
        key_start, node = existing[1], existing[2]
        if texts:
            return [(key_start, node.end, render(texts, line_indent(text, key_start)))]
        index = block.members.index(existing)
        if index > 0:  # from the end of the member before it: its comma goes too
            return [(block.members[index - 1][2].end, node.end, "")]
        # the first member: up to the next member's key, so no comma is left leading
        end = block.members[1][1] if len(block.members) > 1 else node.end
        return [(key_start, end, "")]
    if not texts:
        return []
    anchor = block.member(source_field("description") if "description" in fields and block.member(source_field("description"))
                          else source_field("name"))
    if anchor is None:  # an eternal without a name or description of its own: after its first member
        anchor = block.members[0]
    line_end = text.find("\n", anchor[1])
    line_end = len(text) if line_end < 0 else line_end
    for member in block.members[block.members.index(anchor) + 1:]:  # after the rest of the anchor's line
        if member[2].end > line_end:
            break
        anchor = member
    indent = line_indent(text, anchor[1])
    body = render(texts, indent)
    sep = " " if "\n" not in body and "\n" not in text[block.start:block.end] else "\n" + indent
    return [(anchor[2].end, anchor[2].end, "," + sep + body)]


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--write", action="store_true", help="write the tables' texts into the blocks")
    args = parser.parse_args()

    tables = {language: table(language) for language in LANGUAGES}
    en = english_texts()
    problems = []
    for language in LANGUAGES:
        missing = [k for k in en if not ((tables[language].get(k) or {}).get("text") or "").strip()]
        stale = [k for k in en if k not in missing and tables[language][k].get("en") != en[k]]
        unused = [k for k in tables[language] if k not in en]
        for k in missing:
            problems.append(f"{language}: no translation of {k}: {en[k]!r}")
        for k in stale:
            problems.append(f"{language}: the English of {k} changed; translate it again and set its \"en\" to {en[k]!r}")
        for k in unused:
            problems.append(f"{language}: {k} translates nothing (gone or renamed); remove it")
        if args.write:
            write_table(language, tables[language], list(en))

    files = {}
    for path, block, prefix, fields, text in sources():
        texts = wanted(prefix, fields, tables)
        is_content = prefix.startswith("content/")
        source_field = (lambda f: "displayName" if f == "name" else f) if is_content else (lambda f: f)
        existing = block.member("texts")
        have = json.loads(json.dumps(plain(existing[2]))) if existing else {}
        if have != texts:
            if args.write:
                files.setdefault(path, [text, []])[1].extend(edits_for(block, fields, texts, text, source_field))
            else:
                problems.append(f"{path.relative_to(ROOT)}: {prefix} carries other texts than the tables say (run --write)")
    for path, (text, edits) in files.items():
        for start, end, replacement in sorted(edits, reverse=True):
            text = text[:start] + replacement + text[end:]
        path.write_text(text, encoding="utf-8")
        print(f"wrote {path.relative_to(ROOT)}")

    for p in problems:
        print(p)
    counts = ", ".join(f"{language} {sum(1 for k in en if current(tables[language].get(k), en[k]))}/{len(en)}" for language in LANGUAGES)
    print(f"translations: {counts}")
    return 1 if problems else 0


def plain(node):
    if node.kind == "object":
        return {k: plain(v) for k, _, v in node.members}
    if node.kind == "array":
        return [plain(v) for v in node.value]
    if node.kind == "string":
        return node.value
    return json.loads(node.value)


if __name__ == "__main__":
    sys.exit(main())
