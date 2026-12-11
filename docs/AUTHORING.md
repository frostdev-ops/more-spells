# Authoring More Spells

Read first: Kiln `docs/kiln/modding/blocks.md` (read with `git -C ~/Work/kiln show dev32/rel3237:docs/kiln/modding/blocks.md`;
the working tree of ~/Work/kiln is stale), the schema `schema/kiln-blocks.schema.json` at the same ref, and the samples
`mods/samples/FrostboltBlock`, `AbilityBlocks`, `FireNova`, `ImpactSample`, `FrostMark`. Worked examples of every delivery:
`~/Work/kiln-mods/kiln-equipment/blocks/{sunspire,hoarfrost-quill,greenwardens-tine,shared}.json`. Target SDK: 0.2.0-dev.32.36
(`./kiln-sdk` symlink). Nothing in this mod may use an API that 32.36 doesn't ship.

## Files
- One file per school: `blocks/<school>.json`. `blocks/shared.json` only for pieces two schools use.
- Code only where a block can't say it: `[ImpactNative]` handlers in `src/Impacts/<Spell>.cs`, named from a block with `"run"`.
- Lab tests: `tests/` is excluded from the build; tests that must run in the lab go in `src/Tests/<School>Tests.cs` as `[KilnTest]`
  methods (pattern: `~/Work/kiln-mods/kiln-equipment/Tests.cs`).

## Names
- Spell block name = the spell in kebab case (`ray-of-frost`). Everything a spell owns starts with its name
  (`ray-of-frost-chill`, `ray-of-frost-trail`), so two files can never clash.
- Display names from the 5e SRD (CC-BY-4.0). Spells outside the SRD use our own name (README table).

## Crafting and tiers
Every spell is crafted at the Alchemist, `"station": "0xc86873f9"` (NPC_Crafter_Alchemist01), like the game's spells.
| Tier | `level` | Ingredients like the game's spells of that tier |
|---|---|---|
| T1 | 5–10 | Resin, Tar, Bonemeal, Salt, Shroud Liquid |
| T2 | 12–15 | Amber, Glow Dust, Corrupted Boar Tusk |
| T3 | 15–17 | Bronze Bar, Fossilized Bone Dust, Ammoniak Gland |
| T4 | 20–27 | Lapislazuli, Nitrate, Sulfur, Fell Mist |
| T5 | 28–30 | Amethyst, Obsidian, Chitin Powder, Shroud Adhesive |
| T6 | 36–38 | Gold Bar, Green Vitriol Dust, Aquamarine Dust |
| T7 | 45–47 | Moonstone, Diamond Dust, Magma Gel, Celesthium Bar |
Check every item id against the catalog (`kiln lint` does). Stacks: `"makes": 20` like the game's spells.

## Numbers
Start from the game's own spell of the same tier and shape (read them with `./kiln-sdk/kiln catalog search <name>`):
Fireball/Ice Bolt for projectiles, Shroud Beam for beams, Fire Pillar/Blizzard for zones, Heal Channel for heals. Mana and
damage within the game's band for that tier; area and control spells cost more and hit less. First pass, tuned after play.
A spell's first `damage` is its tooltip number and gets the staff's power; ticking damage uses `"flat": true`.

## Damage types (D&D → Enshrouded)
fire→fire · cold→ice · lightning→lightning · thunder→lightning + knockback · acid/poison→poison · necrotic/force→shroud ·
radiant→fire with gold-white VFX · piercing (thorns)→pierce.

## Looks
Prefer the game's own VFX by name (`"game:<template|sequence>"`; list them with `./kiln-sdk/kiln catalog search --section vfx <word>`).
Kiln-built particle VFX are allowed but nobody has seen one in a client yet; keep them small (all mods share room for 473).
Burning, frost slow, stun, poison, bleeding: use the game's buffs (`GameBuffs`, JSON names as the schema lists) before a
status of our own.

## Two versions of every spell (owner, 2026-12-11)
Every spell ships as:
- **`<spell>`, the ammunition version.** A cast uses up a charge. Made 20 at a time at the Alchemist. Built today.
- **`<spell>-eternal`, the eternal version.** It is never used up. It is Legendary, one item (stack 1), and has its own level.
  - **Upgrades:** five enhancement slots that unlock at the workbench like a weapon's.
  - **Slots:** four stat perks plus one **signature perk**, an extra effect only the eternal has.
  - **Numbers:** stronger than the ammo version (the game's eternals hit about 1.5× harder).
  - **Recipe:** like the game's: 20 of the ammo spell plus rare materials.
  - **Attributes:** rolled affixes if Kiln supports them on eternal spells.

  Eternals wait for Kiln's eternal-spell block (K19, asked of the 32.37 session). No Tweak hacks until then: keep the
  `-eternal` names free and record each spell's signature perk idea.
