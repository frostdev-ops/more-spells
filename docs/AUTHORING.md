# Authoring More Spells

More Spells is 66 staff spells, each an ammo spell and an Eternal twin. The list, with each Eternal's signature, is in `README.md`;
keep it up to date when a spell is added or changed.

**Needs Kiln 0.2.0-dev.32.37 or later.** Read first, in the 32.37 worktree `/mnt/Dongus/kiln-wave/dev32/wt/more-spells-3237`:
`docs/kiln/modding/spells.md` (the spell builder, `like`, `eternal`, events, limits), `docs/kiln/modding/blocks.md` (effects,
statuses, deliveries), `docs/kiln/release-notes/0.2.0-dev.32.37.md`, and the schema `schema/kiln-blocks.schema.json`. Samples:
`mods/samples/FrostboltBlock`, `AbilityBlocks`, `FireNova`, `ImpactSample`, `FrostMark`. Worked examples of every delivery:
`~/Work/kiln-mods/kiln-equipment/blocks/{sunspire,hoarfrost-quill,greenwardens-tine,shared}.json`. Nothing in this mod may use
an API that 32.37 doesn't ship.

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
- **`<spell>`, the ammo version.** A cast uses up a charge. Made 20 at a time at the Alchemist.
- **`<spell>-eternal`, the Eternal.** Built with the spell builder's `eternal` (the four copied game spells in
  `content/core.json` copy the game's own Eternal items instead).
  - **Legendary**, one item (stack 1), **never used up**, with its own, higher level.
  - **Five perks:** four stat perks (the game's perks by name are fine), then one **signature perk** last, an extra effect
    only the Eternal has.
  - **Numbers:** a main hit about 1.5x the ammo version's (the game's Eternals hit about 1.5x harder). Ticking (flat) damage
    and a delivery can't differ between the two today, so the signature is where an Eternal is more.
  - **Recipe:** 20 of the ammo spell plus rare materials of a higher tier, at the Alchemist.
  - **Text:** the ammo spell's text plus "It never runs out." Never promise what the Eternal doesn't do.

### How signatures work today
The Eternal casts exactly what the ammo spell casts, so a signature is one of:
- **A plain perk block** (`perks`): `modifies` a stat, or `onHit` / `onHitTaken` / `onKill` effects. It acts while the Eternal is
  the selected spell, as the game's own spell perks do. A perk's `onHit` sees the game's hits and a Kiln spell's main hit, not
  zone ticks or a summon's bites.
- **A hidden mod attribute plus C#**, for what only the Eternal's cast may do (more darts, a second wave, a heal on cast): the
  signature perk grants the attribute, and the C# reads it on the cast (`SpellEvents`) and adds the effect. See
  `src/Impacts/GreaterEvocation.cs` and `SupportSpells.cs`.
- **The cast record**, where the code only needs to tell the two apart (Blink, Dimension Door, Word of Recall, Fly):
  `SpellEvents.OnCast` names the item that was cast.

`TODO(32.37 eternal-overrides)`: once Kiln's eternal overrides land, each signature moves into the spell's own `eternal` block
and the attributes and C# go.

## Jumps (Blink, Dimension Door)
Both spells use the one native `more-spells.Blink` (`src/Impacts/CoreSpells.cs`); its table holds each spell's reach (Blink 25 m,
Eternal Blink 35 m, Dimension Door 120 m), whether the aim must meet a surface, and the flash. Add a jump spell as a row there,
never as a new `[ImpactNative]`: the game has 21 native slots shared by Kiln and every mod, and this mod uses 18. Don't use
Kiln's `teleport` effect for a jump yet: it doesn't see doors, lets a jump through when its wall check can't run, can leave the
caster in the air, jumps when aimed at the sky, and gives nothing back (`TODO(32.37 teleport-blink)`).

## Aim ranges
Kiln's aim cache (blocks with `"at": "aim"`) keeps only the last four ranges asked for, across every mod. This mod's blocks ask
for 20, 30 and 40 m; reuse one of those before adding a new one. `Players.AimPoint` in C# casts its own ray and takes no slot.

## Known limits (Kiln 32.37)
- A stun on a player is a root: the player can't move but can still act. Say "hold" or "can't move" for players.
- No charge-up ("hold longer for more"), so Delayed Blast Fireball is not built.
- No invisibility fade: Greater Invisibility hides the player from enemies but doesn't look see-through.
- Shape Earth only digs; no effect raises ground.
- Spiritual Weapon is the game's totem at its own size.
- `items.debuff` doesn't work: make a copied spell burn or slow from C# (`EntityDamagedEvent` + `Abilities.CauseOf`, or
  `SpellEvents.OnImpact`, then `Abilities.ApplyBuff`).
- A held cast (`cast.channel`) can't combine with `like`, a game delivery, `cast.chargeSeconds` or `eternal`.
- `leech` blocks don't cover a spell's own hits; a spell's leech stays in C#.
- `Players.AimPoint` returns null in the Cinder Vault start area.
- Not yet checked in a real client: "never used up" on an Eternal, and how VFX parameters look.
