#!/usr/bin/env python3
"""Writes src/Impacts/programs/prop_hits.kimp: one hit of the caster on each of up to 16 things.

    python3 -I tools/programs/prop-hits.py            check: exit 1 when the file differs
    python3 -I tools/programs/prop-hits.py --write    write it

Then assemble it with Kiln's tool (tools/impact in the Kiln repository, no game files needed) and commit the .bin beside it:

    python3 <kiln>/tools/impact/impact.py asm src/Impacts/programs/prop_hits.kimp -o src/Impacts/programs/prop_hits.bin
"""
import sys
from pathlib import Path

SLOTS = 16
OUT = Path(__file__).resolve().parents[2] / "src/Impacts/programs/prop_hits.kimp"

HEAD = """.kimp 1
; More Spells: one hit of the caster on each of up to %(n)d things, for the areas of the spells (src/Impacts/PropBreaking.cs). Kiln's areas reach
; creatures only; a thing of the world (a crate, a door, a chest) loses health to the game's own applyDamage alone, which also gives it its
; health at the first hit. Run with Abilities.RunProgram, Root = the caster, configs "Hit::damage" and "Target0::value" .. "Target%(last)d::value"
; (one left out is no entity and is skipped). It stays a second, as the game's hits do, and ends.
; Written by tools/programs/prop-hits.py. Its GUID never changes.
program 6d6f7265-7370-656c-8c73-000000000001
stack 256
streams none

; the game writes a used item's power into a program's first impact.DamageSetup variable: this one takes it, Hit::damage stays as set
var $power                  impact.DamageSetup
var $Hit::damage            impact.DamageSetup = {woodDamage: 1}
var $HitNormal::value       float3 = (0, 1, 0)
var $HitDirection::value    impact.MajorDirection = BackToFront
var $HitReaction::value     impact.HitReactionType = None
var $Pushback::value        impact.PushBackForce = None
var $Linger::value          Time = 1s
var $root                   ecs.EntityId
var $none                   ecs.EntityId               ; never written: no entity
var $at                     float3
"""
SLOT = """t%(i)d:     ecall isSameEntity($Target%(i)d::value, $none)
        brt t%(next)s
        ecall getTransform(_, $at, $Target%(i)d::value)
        pop
        ecall applyDamage(_, $root, $Target%(i)d::value, $at, $HitNormal::value, $HitDirection::value, _, _, _, _, _, _, $Pushback::value, $HitReaction::value, $Hit::damage, _, _, _, _, _, _, _, _, _, _)
        pop
"""
TAIL = """t%(n)d:    gload $Linger::value
        ltime
        iadd
wait:   dup
        ltime
        ileq
        brt end
        rvm
        br wait
end:    pop
        dself
        halt
"""


def text():
    out = [HEAD % {"n": SLOTS, "last": SLOTS - 1}]
    out += [f"var $Target{i}::value".ljust(28) + "ecs.EntityId\n" for i in range(SLOTS)]
    out.append("\ncode:\n        ecall getRoot($root)\n        pop\n")
    out += [SLOT % {"i": i, "next": i + 1} for i in range(SLOTS)]
    out.append(TAIL % {"n": SLOTS})
    return "".join(out)


if __name__ == "__main__":
    if "--write" in sys.argv:
        OUT.parent.mkdir(parents=True, exist_ok=True)
        OUT.write_text(text(), encoding="utf-8")
    elif not OUT.exists() or OUT.read_text(encoding="utf-8") != text():
        print(f"{OUT} differs from tools/programs/prop-hits.py")
        sys.exit(1)
