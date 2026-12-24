# Authoring More Spells

More Spells has 73 pairs of charge and Eternal staff spells plus one creative-only item. Keep the list in `README.md`
and the recording order in `docs/PLAYTEST.md` current. Orbital Strike uses a single Eternal starter. Keep it out of
crafting, drops and the tier guide. Never trigger its terrain jobs in the shipped in-world test suite.

**Needs Kiln 0.2.0-dev.33.28 or later.** Read these files in the Kiln 33.23 source tree:
`docs/kiln/modding/spells.md` (the spell builder, `like`, `eternal`, events, limits), `docs/kiln/modding/blocks.md` (effects,
statuses, deliveries; "Walls: across, level and on the ground" and the share of maximum health), `docs/kiln/release-notes/0.2.0-dev.33.23.md`,
and the schema `schema/kiln-blocks.schema.json`. Samples:
`mods/samples/FrostboltBlock`, `AbilityBlocks`, `FireNova`, `ImpactSample`, `FrostMark`. Worked examples of every delivery:
`~/Work/kiln-mods/kiln-equipment/blocks/{sunspire,hoarfrost-quill,greenwardens-tine,shared}.json`. Nothing in this mod may use
an API that 33.23 doesn't ship.

## Files
- One file per school: `blocks/<school>.json`. `blocks/shared.json` only for pieces two schools use.
- Code only where a block can't say it: `[ImpactNative]` handlers in `src/Impacts/<Spell>.cs`, named from a block with `"run"`.
- Lab tests: `tests/` is excluded from the build; tests that must run in the lab go in `src/Tests/<School>Tests.cs` as `[KilnTest]`
  methods (pattern: `~/Work/kiln-mods/kiln-equipment/Tests.cs`).

## Names
- Spell block name = the spell in kebab case (`ray-of-frost`). Everything a spell owns starts with its name
  (`ray-of-frost-chill`, `ray-of-frost-trail`), so two files can never clash.
- Display names from the 5e SRD (CC-BY-4.0). Spells outside the SRD use our own name (README table).

## Translations (French and German, 0.3.0)
Everything a player reads has French and German. English stays where it is: `name` and `description` in the blocks, `displayName` and
`description` in `content/core.json`, and the code's lines (chat, `/spells`, the Alchemist's tab and headings) in `i18n/en.json`.
- **The tables are the source.** `i18n/fr.json` and `i18n/de.json` hold one entry per English text: `"spells/fly/name": { "en": "Fly",
  "text": "Vol" }`. The key is the section, the block and the field (`spells/<spell>/eternal/name` for an Eternal,
  `content/<item>/name` for a copied spell, `chat/...`, `guide/...`, `orbital/...`, `menu/...` for the code). `en` is the English
  the translation was made from.
- **The blocks carry copies.** `python3 -I tools/translations.py --write` writes each table's texts into the blocks' `"texts"`
  maps (Kiln 33.23 reads those) and puts the tables in the source order. Never edit a `"texts"` map by hand: the next `--write`
  replaces it. The code reads its lines from the tables, which are built into the mod as resources.
- **Change a text:** edit the English, run `python3 -I tools/translations.py`. It lists each entry whose English changed (stale),
  is missing or is no longer used. Fix the `text` and the `en` in both tables, then run `--write`.
- **Add a spell, status, perk or ability:** write its English, run the script to see the missing keys, add an entry for each to
  both tables, then `--write`. An Eternal needs its own name in each language: Kiln only names it "Eternal ..." in English.
- **Add a code line:** add the key and English to `i18n/en.json` and an entry to both tables. In code, use `Texts.Get(language,
  key, args)` with `Texts.LanguageOf(player)` (French or German by the language part of the player's game language, English
  otherwise or when Kiln can't tell yet), `Texts.Ui(key)` for a menu label, and `Texts.SpellName(...)` for a spell's name in a line.
- **Words:** use the game's own: Brume (fr) and Miasma (de) for Shroud, Bâton and Magierstab for staff, "… éternel/éternelle" and
  "Ewiger/Ewige/Ewiges …" for Eternal, Alchimiste and Alchemist, Salles creuses and Hallen der Erloschenen, les Déchus and die Brut
  for the Fell. French says "vous", German "du". "It never runs out." is "Il ne s'épuise jamais." and "Er verbraucht sich nie.".
  Perk names in an Eternal's description match the perk's own name.
- **Checks:** `tests/Translations.cs` (offline) fails when an English name or description has no French or German in its block,
  when a language carries a field Kiln refuses (anything but `name` and `description`, or a description without an English one,
  KL109), when a translation's numbers or placeholders differ from the English (1.5 may be 1,5), or when the tables and the blocks
  disagree. `src/Tests/TextsTests.cs` checks the code's lines.
- **Another language:** add `i18n/<lang>.json`, the language to `LANGUAGES` in `tools/translations.py` and `Languages` in
  `tests/Translations.cs`, to `Translated`, `LanguageFor`, `Table`, `Translation` and `Ui` in `src/Texts.cs`, and its word for
  Eternal to `Prefixes` or `Suffixes` in `src/SpellGuide.cs` so `/spells` finds an Eternal by its name.
- The Spells tab's headings are `SpellMenu.Schools`. A new school needs a `menu/<key>` line in `i18n/en.json` and the tables, and its
  `###` heading in the README in the same order.

## Crafting and tiers
All 73 progression spells are crafted at the Alchemist, `"station": "0xc86873f9"` (NPC_Crafter_Alchemist01).

| Tier | Loot level | Typical ingredients |
|---|---|---|
| T1 | 1–11 | Resin, Tar, Bonemeal, Salt, Shroud Liquid |
| T2 | 12–14 | Amber, Glow Dust, Corrupted Boar Tusk |
| T3 | 15–20 | Bronze Bars, Fossilized Bone Dust, Ammonia Gland |
| T4 | 21–27 | Lapislazuli, Nitrate, Sulfur, Mist of a Fell Sicklescythe |
| T5 | 28–36 | Amethyst, Obsidian, Chitin Powder, Shroud Adhesive |
| T6 | 37–45 | Gold Bars, Green Vitriol Dust, Aquamarine Dust |
| T7 | 46+ | Moonstone, Diamond Dust, Magma Gel, Celestium Bars |

Check every item id against the catalog with `kiln lint`. A batch makes 20 charges, except Goodberry, which makes four.

## Discovery
Add each ammo item by its full name to exactly one `treasure-tN` table in `blocks/loot.json`. The `caster-tN` tables
hold a themed subset of that tier. Keep Eternals out of both. Use one weighted pick so adding a spell never increases
the number of rolls. Charge amounts should let a player try the spell without replacing a full craft.

`SpellLoot` uses the level of a fresh random fill (base plus offset), or the level of a fixed caster inventory.
Only mage sarcophagi in the Hollow Halls guarantee a roll. Keep other class rewards unchanged.
The game generates its own items first. The mod tries one extra stack and leaves full inventories alone.
`SpellGuide` uses the same tables and registered recipes for `/spells`. The server tests check the actual item
levels and recipe handles. When playtesting, check a fresh chest, reopen the same inventory, then try a caster drop.

## Icons and verification
Keep one transparent 256 × 256 PNG per item in `assets/icons/`, using the spell key and the suffix `-eternal` for its twin.
The 0.3.0 spells' icons (the four darts, Drenching Orb, Warding Circle, Resurrection) are made from the painted set by
`python3 -I tools/derived-icons.py --check`: recoloured and combined, with the Eternal badge lifted from the existing pairs. The script
only writes those fourteen files. Replace one with a painted icon of the same name at any time, and take that spell out of the script's
`NEW` list, or a rerun paints over it.
Run `python3 tools/spell-icons.py --write` after adding or renaming spells. The manifest maps spell blocks by their
stable Kiln item GUID and copied game spells by their explicit GUID in `content/core.json`. The SDK packs `assets/`,
`vfx/` and `mod-icon.png`. Promotional images and their sources stay in `art/` outside the game package.

Run the offline checks from the mod root. Use the directory containing `Kiln.Api.dll` from the same build as the
SDK in `MoreSpells.csproj`. On the shared runners the local feed and matching host require local filesystem access.

```sh
/mnt/Dongus/kiln-wave/tools/run exec "$PWD" --dirty --need local-fs -- \
  bash -ec 'python3 tools/spell-icons.py && dotnet run --project tests/Offline.csproj -c Release -p:KilnHost="$1"' \
  bash /path/to/kiln/host
```

The offline suite checks item GUIDs against `Kiln.BlockIds`, recipes, signatures, portal and hold geometry and spell
state. The server tests in `src/Tests/` also check the compiled blocks. Only the client can confirm the final appearance.

## Numbers
Use [the balance sheet](BALANCE.md) to match the tier and delivery. Compare a projectile with Ice Bolt or Fireball, a held beam with Shroud Beam and a field with Blizzard. Price a held channel by payments per second and include every projectile from its signature. Test ordinary contact and full exposure for fields.

The first damage in a delivery sets the card and normally draws power from the equipped staff. Use `"flat": true` for repeated field hits. An Eternal that scales flat hits needs `"damage": { "mul": 1.5 }` or another chosen factor. The factor also scales any extra hit on the Eternal delivery, including a fork. Separate status ticks have their own budget.

For a spell without a direct delivery hit, set `"damage": {}` on the Eternal item to clear the starter’s fire power. Keep actual damage on its status, summon or independent effect. Confirm both the card and the item’s mana value with the server tests.

## Damage types (D&D → Enshrouded)
fire→fire · cold→ice · lightning→lightning · thunder→lightning + knockback · acid/poison→poison · necrotic/force→shroud ·
radiant→fire with gold-white VFX · piercing (thorns)→pierce.

### Damage to things (0.3.5)

Crates, doors and furniture take only `wood`, `stone` and `metal`; creatures take none of these. So a damage spell names them in its main
hit's `damage`, by its tier (the rule and the table are in [BALANCE.md](BALANCE.md#035-damage-to-things)). Never use `explosion` for it: that
one hurts creatures.

- **A bolt or a ray** needs nothing more: the game's own hit reaches the thing.
- **An area** does. Kiln's circles, cones, zones and walls look for creatures only, so an area spell also has `{ "run": "more-spells.PropArea" }`
  in its `onCast`, and its name in `PropBreaking.Spells`. A bolt that bursts has `"run": "more-spells.PropBurst"` in the entry with its `area`.
  Shape, size, time and damage come from the block (`src/Impacts/PropAreas.cs`): a line must be `across`, and the Eternal can't have a
  `delivery` of its own. The offline checks say when something is missing or can't be read.
- **How it finds them:** an unseen ball of the area's size (`feeler-4` to `feeler-36` in `content/core.json`) is there for a moment, and the
  game's physics lists what it touches. Then one small program deals the hits, 16 things at a time.
- **Four spells do nothing to things:** Drain Life, Venom Darts and Cloudkill (0.3.7) and Stinking Cloud (0.3.8). A copy of a game spell keeps
  what that one did to things until its `gear` damage says `"wood": 0, "stone": 0, "metal": 0`.
- **What it spares:** crops, plants, trees and ore, the Flame Altar and what the game shields, by the components of the thing's template
  (`PropBreaking.Shields`).
- **The two programs** are in `src/Impacts/programs/`, as source (`.kimp`) and assembled (`.bin`), with Kiln's `tools/impact/impact.py`:
  `impact.py --natives tools/programs/natives.json asm prop_feel.kimp -o prop_feel.bin`. `tools/programs/prop-hits.py --write` writes the
  source of the second.

### Only foes pay (0.3.6)

To the game a chair is an enemy: `onHit` and `onKill` run for whatever isn't on the player's side, and most things have no side at all. Traps,
mines, nests and training dummies do have one, and an area for enemies finds some of those as well. So a reward asks first whether it was a
foe, which is whatever has the game's `Movement` component (every creature and player, no thing you can break):

- **A second effect at the place** (a burst, a spreading fire): `"run": "more-spells.AFoe"` on that effect.
- **Something for the caster** (health, mana, a buff): `{ "run": "more-spells.AFoe", "then": [ { "on": "caster", ... } ] }`. Never both on one
  effect: with `"on": "caster"` the question would be about the caster.
- **Something for the caster from each enemy in an area** (Healing Light): the same, on the effect inside the area.
- **In C#:** `Foes.IsFoe` on the tick thread, `Foes.AFoe` inside an `[ImpactNative]` (`src/Impacts/Foes.cs`). A look or a sound that says
  something came back asks `Foes.HasLife` (0.3.7: Drain Life's puff in the hand and its health orb).

An offline check (`OnlyFoesPay`) finds a reward that doesn't ask. What a spell only does to its target (a chill, a stun) needs none of it.

## Looks
Prefer the game's own VFX by name (`"game:<template|sequence>"`; list them with `./kiln-sdk/kiln catalog search --section vfx <word>`).
The hook sources in `shaders/` are built with `kiln-vfxcook shader build --mod . --linked` on the shared runner.
Commit every verified hook module in `shaders/build/` alongside its source. Leave the linked validation files
out of the package. Run `kiln-vfxcook check --mod <unpacked directory>` on the final archive. Kiln requires
`KilnAdvanced` for these hooks. The CPU check `python3 tests/particle_motion.py <Kiln checkout> <kiln-vfxcook>`
links the shipped modules and compares a stationary emitter with a moving one. It needs Kiln’s shader test harness.
`tests/kit_motion.py` takes the same two arguments and does this for the library of looks (`docs/VFX-LIBRARY.md`).
Use the same load-balanced runner as for the other tests.

- `aura.hlsl` keeps orbiting particles at the current emitter origin. Local shapes stay level as the wearer banks or turns.
  Use a single burst for persistent geometry. A 12-second play renews at 11.8 seconds, after the guardians travel five
  thirds of a turn. The three positions repeat as a set.
- `field.hlsl` places cones along the delivery transform, scatters hail and thorns, and animates the vortex and short
  projectile traces. Retune cone angle, range and origin with the corresponding spell. Field radii are in metres.
- `weather.hlsl` and `grove.hlsl` animate the stationary fields. The server samples the edge of each area in
  `GroundRim.cs`. Register new stationary spell keys there before the first block lookup on hosts with
  `Blocks.UseGroundAim`. Give both the caster and the zone the same range, and preserve the empty failure list.
- `meteor.hlsl` uses the cloned Meteor template’s half-second wait. Run `tests/meteor_motion.py` with the same
  arguments as the other motion checks. The mod’s private cast sequences clear the borrowed fatigue effect on
  the sequence and on each item.
- `kit.hlsl`, `kit-more.hlsl`, `kit-fire.hlsl` and `kit-zone.hlsl` move the library of looks: `docs/VFX-LIBRARY.md`.
- `orbital-star.hlsl` is Orbital Strike up to the impact, `orbital.hlsl` from there on. `fall()` is the same 110 m,
  1.55 second descent as `OrbitalStrike.PulseHeight`, and only the travelling light needs network position updates.
  `front()` is the inverse of `OrbitalShow.FrontMs`. Mode 9 and `OrbitalStrike.ReturnAt` share the timing and angles of the
  17 debris fans. The server checks terrain once per fan before placing the landing dust. Fragment paths
  are cosmetic and ballistic. They do not simulate collisions with buildings or apply extra damage.
- `tools/orbital-fluid.py` simulates the fireball and the smoke as a real 3D fluid on the GPU and bakes them into
  8 × 8 flipbooks. `tools/orbital-art.py` paints the eclipse, the torn cloud around it and the brush stroke. Both write under `vfx/`.
- **Picture sizes.** The game has one small memory pool (256 MiB) for the pictures of all effects, its own need all of it, and Kiln holds
  ours for the whole session. `tools/picture-sizes.json` says how large each picture under `vfx/` is. The scripts here write
  some of them larger: run `python3 -I tools/shrink.py` after them, it halves a picture as Kiln's cook makes a texture's next smaller level,
  and empties the border between two cells of a sheet where one of them is empty: a smaller sheet that is drawn large showed thin straight lines there.
  A new picture needs a line in the list. The offline tests compare (`tests/PictureSizes.cs`). Bright, sharp-edged fire does not take half
  the size: the compression's 4 x 4 blocks show beside it as orange squares (`kit-fireball`), and thin rays get steps (`kit-flare`).
- `tools/orbital-rocks.cpp` renders two rotating stones into 8 × 8 animation sheets. Build it with C++17
  and libpng, run it from the mod root and include both PNGs under `vfx/` in the package. The client
  advances frames and renders the animated fragments as particles.

## Cameras and screens
The parts in `src/Show/` are for any spell that does more than emit particles:

- `Beats` runs a sequence once and in order, however late the tick is. `Ease` holds the curves.
- `Stagecraft` is one player's camera, screen and ears. It respects their settings, ends everything it started and logs
  once what the game can't do. `CameraHold` keeps one camera lease through a sequence of shots, `FlashGate` allows at most
  three full-screen flashes a second.

`OrbitalShow` shows how they go together: the server sends a note when something happens, and each player's game runs its
own sequence from there. Write the show against `IStage`, then `src/Tests/OrbitalShowTests.cs` can play it offline. Give
every request a length. Never move the body or the aim.

Look at it before anyone plays it: `tools/vfx-preview/README.md` films the cooked effects, the camera and the screen.

## Sound

The character is a force of nature: recordings of real things, no instruments and nothing that sounds synthesized. Take
only recordings in the public domain, and name them in the README's credits.

`python3 -I tools/orbital-audio.py SOURCES` builds Orbital Strike's 15 files (48 kHz, 16 bit) with NumPy and ffmpeg.
SOURCES is a folder for the recordings, which are not in this repository: `--fetch` downloads what is missing, and each one
is checked against its SHA-256. The mono files have a place in the world. The stereo ones (`ride`, `blow`, `front`) play in
one player's own head and hold the width of the mix. A clip of up to one second plays at once, a longer one is streamed and
can start a little late, so each blow is two clips: its first second, and the rest that fades in under it. The script stops
if the mix loses its silence before contact, its weight or its headroom. `--mix FILE` writes the whole soundtrack.

Short clips are WAV, long ones FLAC, which keeps the package small. When changing
the recipe, run Kiln’s soundcook with `recipe assets/cook.json --update-manifest --cross-check`, then
`python3 tools/spell-icons.py --write`. Verify an extracted package by cooking the sources again in isolation.
Commit the sound files, recipe and manifest. Leave `assets/cooked/` to each player’s local installation.

Burning, frost slow, stun, poison, bleeding: use the game's buffs (`GameBuffs`, JSON names as the schema lists) before a
status of our own.

## Two versions of every spell (owner, 2026-12-11)
Every spell ships as:
- **`<spell>`, the ammo version.** A cast uses up a charge.
- **`<spell>-eternal`, the Eternal.** Built with the spell builder's `eternal` (the four copied game spells in
  `content/core.json` copy the game's own Eternal items instead).
  - **Legendary**, one item (stack 1), **never used up**. It inherits the base level unless a higher level is specified.
  - **Five perks:** four stat perks (the game's perks by name are fine), then one **signature perk** last, an extra effect
    only the Eternal has. A game perk by name has to exist on **every game build a player may be on**, not only the newest:
    `Perk_Resistance_Cut_T2` and `Perk_Resistance_Poison_T2` arrived with the game update of 2026-12-01, and on an older
    build they left five Eternal spells one perk short (fixed in 0.2.2). The T1 tiers are present on every build. Kiln's
    lint checks a name against the game data it can see, so it cannot catch this on its own.
  - **Mana and power** depend on the spell’s delivery and its fully unlocked perks. Check the charge and the Eternal together.
  - **Recipes** use 20 charges of the ammo spell plus rare materials at the Alchemist.
  - **Text:** the ammo spell's text plus "It never runs out." Never promise what the Eternal doesn't do.

### How signatures work today
Choose the hook that matches when the perk should apply.
- **Eternal delivery overrides** can add effects to the Eternal alone. Greater Evocation uses `eternal.onCast` to read
  the unlocked perk once for that zone. Switching spells before a foe enters cannot change its bonus.
- **A plain perk block** (`perks`): `modifies` a stat, or `onHit` / `onHitTaken` / `onKill` effects. It acts while the Eternal is
  the selected spell, as the game's own spell perks do. A perk's `onHit` sees the game's hits and a Kiln spell's main hit, not
  zone ticks or a summon's bites.
- **A hidden mod attribute plus C#**, for what only the Eternal's cast may do (more darts, a second wave, a heal on cast): the
  signature perk grants the attribute, and the C# reads it on the cast (`SpellEvents`) and adds the effect. See
  `src/Impacts/GreaterEvocation.cs` and `SupportSpells.cs`.
- **The cast record**, where the code only needs to tell the two apart (Blink, Dimension Door, Word of Recall, Fly):
  `SpellEvents.OnCast` names the item that was cast.

## Jumps (Blink, Dimension Door)
Both spells use the one native `more-spells.Blink` (`src/Impacts/CoreSpells.cs`); its table holds each spell's reach (Blink 25 m,
Eternal Blink 35 m, Dimension Door 120 m), whether the aim must meet a surface, and the flash. Blink tracks the last checked cursor in Pre
while charging. Release freezes that sample and falls back to a fresh aim if the marker is missing or stale.
The Eternal item uses its own 35 m cursor distance. Dimension Door retains its fixed initial marker
and links the two endpoints. A traveler must leave the portal before reentry.

The jump's look is `src/Impacts/BlinkLooks.cs`. When the server asks to move the caster it tells the caster's game (the
`more-spells:jump` channel, or `Client.Post` for the host's own player), which rushes its view to the landing with
`Camera.SetLocal`; a move the game refuses ends that rush. The channel is optional (`required: false`): it never keeps a player
out, and a game without it shows no rush. The streak is `blink-streak` in `blocks/impacts.json`, laid in 5 m pieces along the
jump like Ray of Frost's ray. Dimension Door's doorways (`src/Impacts/DimensionPortals.cs`) use the same rush and streak for
anyone who walks through one. Each player can turn the rush off (`cameraRush` in `more-spells-client.json`).

Word of Recall uses the game's respawn teleport. Only the ammo jump has an `onFail` refund. ControlSpells handles
failure before the jump starts, including a missing respawn point.

## Aim ranges
Kiln's aim cache (blocks with `"at": "aim"`) keeps only the last four ranges asked for, across every mod. This mod's blocks ask
for 20, 30 and 40 m; reuse one of those before adding a new one. `Players.AimPoint` in C# casts its own ray and takes no slot.

Call `GroundRim.SelectGroundZones` first in `OnLoad`. It calls `Blocks.UseGroundAim` before any block lookup
can compile a zone. Keep the Earthquake dig and field at the same aim range. For placement in C#, use
`Players.GroundAimPoint` and validate the floor. Combat targeting still uses `Players.AimPoint`.
`CharacterEffects` owns the attached ward and guardian emitters. Adding the same loop to `whileApplied`
would play it twice. Shield drawing belongs to Kiln when `Ui.ShieldBars.Available` is true.

## Known limits (Kiln 33.23)
- A stun on a player is a root: the player can't move but can still act. Say "hold" or "can't move" for players.
- No charge-up ("hold longer for more"), so Delayed Blast Fireball is not built.
- No invisibility fade: Greater Invisibility hides the player from enemies but doesn't look see-through.
- Shape Earth only digs; no effect raises ground.
- Spiritual Weapon is the game's totem at its own size. It has no body: the blade players see is the show's (`looks/show.json`).
- `items.debuff` doesn't work: make a copied spell burn or slow from C# (`EntityDamagedEvent` + `Abilities.CauseOf`, or
  `SpellEvents.OnImpact`, then `Abilities.ApplyBuff`).
- `leech` blocks don't cover a spell's own hits; a spell's leech stays in C#.
- `Players.AimPoint` returns null in the Cinder Vault start area.
- Not yet checked in a real client: "never used up" on an Eternal, and how VFX parameters look.
- Some text stays English: the `/spells` and `/orbital` command help, ingredient names in `/spells` on a dedicated server (Kiln reads
  no game texts there), a reason Kiln itself gives when it can't hand out Orbital Strike, and the detail of a crater job that stops
  midway. A player's language is unknown for the first seconds after joining and on an older Kiln client: those lines come in English.
