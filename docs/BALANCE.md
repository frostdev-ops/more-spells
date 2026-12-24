# Mana and damage in 0.2.1 to 0.3.8

This pass covers the progression spells (66 in 0.2.1, 73 since 0.3.0) and their Eternal versions. It keeps the recipes, drops, item levels, cast times and signature unlocks of 0.2.0. Orbital Strike remains a free Creative experiment outside progression.

## 0.3.8: Stinking Cloud leaves things alone

The other poison cloud now spares things too, as Cloudkill has since 0.3.7. From 0.3.5 on it had 8/1/8 in wood/stone/metal a tick, its Eternal
too; now it has 0. No poison spell breaks things any more. Damage to creatures, mana and times are as before.

## 0.3.7: three spells leave things alone

Drain Life, Venom Darts and Cloudkill take nothing from crates, doors, furniture and the rest. In wood/stone/metal, Venom Darts had 6/1/6
(Eternal 10/1/10) and Cloudkill 10/1/10 a tick since 0.3.5, Drain Life 5/5/5 (Eternal 7/7/7) from the game's beam it is a copy of. All are 0
now. A hit adds the staff's own wood, stone and metal damage, and the game's 36 staffs have none. Damage to creatures, mana and times are as before.

## 0.3.6: only foes pay

Since the spells break things, a chest paid like a foe. Measured on a server with 0.3.5: 16 bolts on a chest gave 50 mana through Static Charge,
and a chest that broke set off Shatter, Wildfire and Last Breath on the creature beside it. Drain Life healed its caster off furniture (a player
found it), as it always had: the game's spell under it could hurt things before 0.3.5 too. Now only creatures and players pay, for Healing
Light too, whose area could count a mine or a trap as an enemy. No number changed. A training dummy is a thing: it still shows the damage, but
measure a reward on a creature.

## 0.3.5: damage to things

Crates, doors and furniture have health like creatures, but only wood, stone and metal damage takes it from them. No spell of the mod had any,
and the areas (circles, cones, zones, walls) never touched things at all. Creatures take 0 from these three, so nothing changed for them.

- **How much:** a single hit goes by the spell's tier, as the game's own spells do: 2 plus 3 for each tier in the kind its element is good
  at, and the tier's number in the other two. That is 5/1/1 at tier 1 and 23/7/7 at tier 7. Rays, darts and the ticks of a lasting area come
  often, so they have smaller numbers of their own.
- **Which kind:** fire, thorns and blades: wood. Frost, water and quakes: stone. Lightning and thunder: metal. Poison: wood and metal
  (no spell since 0.3.8). Shroud: the same sum, all three alike.
- **What a thing takes** is the game's own rule: a wooden chest feels wood, an iron one metal. Its health is the game's too: a vase, a basket or
  a banner 8 or less, a cupboard 20, a lantern 50, a flower pot 100, a chest 250, a window 10,000.
- **A chest with something in it takes nothing.** The game protects it: 24 Circles of Death and the blast of Orbital Strike left one with 23
  logs untouched, the empty one beside it broke (measured on a server for 0.3.5 with the first wooden storage chest).
- **What is spared:** the Flame Altar and everything the game shields itself (95 of the 1,393 things you can place that could break);
  crops, plants, trees and ore, so no area harvests (six wild bushes, most of them hiding places, do break); and whatever stands around you
  under Spirit Guardians and Sunburst, which walk with you through your home. Blade Barrier walks with you too and does hurt things. Bolts and
  the blasts of Meteor Swarm are the game's own hits: there the game decides what is spared.

Wood / stone / metal, the spell and its Eternal:

| Spell | Each hit | Eternal |
|---|---|---|
| Ray of Frost | 1/5/1 | 2/8/2 |
| Chill Touch | 2/2/2 | 4/4/4 |
| Thorn Lash | 5/1/1 | 5/1/1 |
| Heat Metal | 6/3/3 | 8/4/4 |
| Scorching Ray, each ray | 6/3/3 | 10/5/5 |
| Lightning Bolt | 4/4/14 | 5/5/17 |
| Disintegrate | 11/11/11 | 12/12/12 |
| Magic Missile, each dart | 2/2/2 | 4/4/4 |
| Fire Darts, each | 4/2/2 | 8/4/4 |
| Frost Darts, each | 2/4/2 | 4/8/4 |
| Shocking Darts, each | 3/3/6 | 5/5/10 |
| Venom Darts, each | 0 since 0.3.7 (6/1/6) | 0 since 0.3.7 (10/1/10) |
| Eldritch Blast, each beam | 4/4/4 | 9/9/9 |
| Frost Shard, Drenching Orb | 2/8/2 | 3/11/3 |
| Burning Hands | 8/2/2 | 11/3/3 |
| Thunderclap, Thunderwave | 2/2/8 | 3/3/11 |
| Shatter | 3/3/11 | 4/4/14 |
| Cone of Cold | 5/17/5 | 6/20/6 |
| Prismatic Spray | 20/6/6 | 23/7/7 |
| Circle of Death | 12/12/12 | 12/12/12 |
| Meteor Swarm, each meteor | 23/7/7 | 23/7/7 |
| Ice Storm | 4/14/4 as it falls, then 2/4/2 a tick | 5/17/5, then 2/4/2 |
| Earthquake | 7/23/7 as it starts, then 7/14/7 a tick | the same |
| Spike Growth | 6/3/3 a tick | the same |
| Stinking Cloud | 0 since 0.3.8 (8/1/8 a tick) | the same |
| Cloudkill | 0 since 0.3.7 (10/1/10 a tick) | the same |
| Blade Barrier | 6/3/3 a tick | the same |
| Void Hunger | 5/5/5 a tick | the same |
| Moonbeam | 6/3/3 a tick | 9/4/4 |
| Flaming Sphere | 2/1/1 a tick | 3/2/2 |
| Call Lightning, one thing a bolt | 5/5/10 | 8/8/15 |
| Wall of Fire | 10/5/5 a tick | 15/8/8 |
| Orbital Strike | 100 each within 6 m, then 500 each within 35 m | — |

Fire Breath, Ice Beam and Meteor are the game's own hits and keep what they did to things. Drain Life did too until 0.3.7.

## 0.3.0

Phase A of 0.3.0 changes twelve spells. It needs Kiln 0.2.0-dev.33.23 or later, for slower flight climbs, damage as a share of maximum
health, and walls placed at the aim. Mana stays the same except for the two Strikes. Every Eternal still costs at least as much as its
charge. **Old → new**; pairs are charge / Eternal.

| Spell | What changed | Old → new | Why |
|---|---|---|---|
| Fly | How fast you rise and sink | 8 m/s (20 sprinting) → 3 m/s (7.5 sprinting: the game's own ×2.5 sprint factor, left unset) | 8 m/s overshot every ledge. A player on an older Kiln is held at 8 m/s; Fly still casts and only logs that. |
| Stinking Cloud | Size, time, poison | 6 m, 10 s, 14/s → 7 m, 12 s, 15/s + 1% of max health (at most 8 more, 4 on bosses) | Fields were weaker than a bolt for the same mana. Full contact goes from 140 to 180–276 (bosses at most 228). |
| Cloudkill | Size, time, speed, poison | 5 m, 15 s, 1 m/s, 16/s → 6 m, 18 s, 0.8 m/s, 18/s + 1.5% of max health (at most 12 more, 5 on bosses) | Slower and wider, so a foe stays inside for more ticks. Full contact goes from 240 to 324–540 (bosses at most 414); it rolls past, so real contact is less. |
| Spike Growth | Size, time, pierce | 4 m, 12 s, 12/s → 5 m, 14 s, 14/s | The third damage field. 144 → 196 full contact. Thorns are pierce, not gas, so they keep a flat number. |
| Healing Grove | Size, heal | 5 m, 12/s → 8 m, 16/s + 1 a second for every 5 Intelligence, at most +24 (40/s from 120 Intelligence) | 144 → 192–480 for each ally over 12 s. The cap keeps a stacked Intelligence build at 2.5× the base. |
| Faerie Fire | Size | 5 m → 8 m | Fits a group fight. Its marks are unchanged. |
| Bless | Damage taken | 10% less → 20% less (damage dealt stays +10%) | The defence half was too small to notice for a minute-long party buff. |
| Spirit Guardians | Reach, ally ward | 5 m → 6.5 m (Grace too); new: your side within 6.5 m, you included, takes 10% less damage (Spirit Ward, 2 s, renewed each second) | A ward, not a heal, so the Eternal's Grace (8 health a second) stays the healing one. Damage stays 10 a second (300). |
| Call Lightning | Storm, bolts, stun | 20 s, a bolt every 2 s, 9 bolts of 40/60 → 12 s, every 1.5 s, 7 bolts of 52/78; fork 30 → 39 | The same total (360/540 → 364/546) in a shorter, quicker storm. Each bolt and fork stuns foes within 2.5 m of what it strikes for 1 s. |
| Searing Strike | Hits, damage, cast, mana | Next hit within 30 s: 30 fire + 8/s burn for 6 s → every hit for 12 s: 10 fire + 4/s burn for 4 s (each hit restarts it); 1 s → 0.5 s cast; 42/50 → 48/56 mana | A buff for a fighter's whole flurry, not one swing. Ten hits make about 100 fire plus the burn. |
| Thunder Strike | Hits, damage, push, cast, mana | Next hit within 30 s: 45 lightning, big knockback → every hit for 12 s: 15 lightning, small knockback, medium flinch; 0.5 s cast; 36/44 → 44/52 mana; Arc 25 → 8 each hit | A big throw on every hit would push a melee fighter's foe out of reach. |
| Sunburst | Burst → aura | One 15 m burst of 145/170 (plus the staff's share) and a 2 s stun → 15 s of sunlight on you: 35 fire a second to every foe within 8 m (525 full contact); the first flash stuns them for 2 s, once | Built like Spirit Guardians, and like it the burns don't flinch. Mana stays 245/285. The aura has no hit of its own, so the Eternal's extra comes from its perks and Healing Light, as with Void Hunger. |
| Sunburst: Healing Light | Heal | 20 for each foe the burst hit, once → 3 a second for each foe in the 8 m light, for 15 s | A perk's onHit only sees the spell's own hit, not an aura's burns, so it is now signature code 14 (src/Impacts/SupportSpells.cs). |
| Wall of Fire | Placement | 15 m straight ahead, from 2 m in front of you → a 15 m wall across the ground where you aim (up to 30 m away), level, each 2 m stretch on the ground up to 6 m above or below the aim | You can place the wall between you and a group. With no ground in reach under the aim no wall rises, and the cast is still spent. Damage is unchanged (18/27 a second plus Burning). |

**Choices the owner left open:**

- **Which gas fields take a share of maximum health:** Stinking Cloud and Cloudkill. These were left flat:
  - Foul Breath and Miasma: retaliation statuses from the Eternals' perks, not fields.
  - Prismatic Spray's Venom: one colour of a spray.
  - Spike Growth: thorns, pierce.
- **How elites are treated:** like ordinary foes. Their larger health already reaches the cap sooner. Bosses get their own lower cap.
  A target whose rank is unknown (a dummy, a prop) gets the smallest cap, which is Kiln's rule.
- **Healing Grove's Intelligence scale:** 1 health a second for every 5 points, at most +24. The bonus comes from C#: the
  `GroveHeal` native adds a `Combat.Heal` on the tick thread. Kiln's block `heal` is a flat number.
- **The caster's staff and healing bonus:** the game multiplies its own spells' heals by the caster's HealingMod (the Healer skill, gear). A
  block's `heal` reads nothing of the caster, so Healing Word, Mass Healing Word, Mass Cure Wounds and Healing Grove add the difference the
  same way.
  - Since 0.3.5 the staff's power (the damage its tooltip shows: 5 at level 1, 14 at 12, 23 at 25, 38 at 45, 42 at 50 for a plain staff) is
    added first, once for each heal, as it is once in a damage spell's hit. Healing Grove heals twelve times, so each second takes a quarter
    of it, rounded down. The healing bonus counts on the whole.
  - With a level 25 staff: Healing Word 60 → 83, Mass Healing Word 90 → 113, Mass Cure Wounds 180 → 203, Healing Grove 16 → 21 a second. At
    level 50: 102, 132, 222 and 26.
  - A grove whose caster takes up another weapon keeps the staff's share for 15 s, longer than it stands.
  - It is read just after each heal, for the grove every second. An Eternal's own Healer enhancement counts while that spell is selected.
  - Healing Grove's comes on top of its Intelligence share: without a staff's, 40 a second is the most without a healing bonus, 58 with three
    levels of Healer. A level 50 staff makes that 50 and 73 (rounded).
  - Small heals that aren't healing spells (Grace, Healing Light, Siphon, Guardian Spirit, Life Taken, Goodberry, Drain Life) stay flat.
- **Call Lightning's stun:**
  - 1 s, within 2.5 m of each struck foe, the struck foe included.
  - Bosses are immune.
  - A foe stunned again within 6 s gets half as long, then a quarter. This is Kiln's `stunDiminish`, and it stops the storm from
    pinning one foe down.
- **The Strikes' length and price:**
  - 12 s, the middle of the owner's 10–15 s.
  - Mana rises by 6–8, because the buff now covers every hit.
  - The 0.5 s cast is `cast.chargeSeconds`.
- **Sunburst:**
  - The reach is 8 m: near the caster, like Spirit Guardians at 6.5 m, but more for T7.
  - The opening stun stays, once, so the spell keeps its control.
  - The burns don't flinch. The first build gave each burn a light flinch, which every second would hold everything within 8 m for the
    whole 15 s; the review took it out. Spirit Guardians' pulses and Wall of Fire's burns don't flinch either.
- **Wall of Fire:**
  - `maxGroundOffset` is 6 m (Kiln's default is 4), to cover a hillside.
  - The ground cursor's ring is 7.5 m, half the wall's length: the wall runs across the ring's middle.
  - With no ground in reach under the aim, Kiln skips the wall after the cast's mana and charge are paid, and can't give them back there
    (`"onFail": []` only reports it). A refund in `onFail` would also reach the Eternal, which has no charge to give back.

The tables below still show 0.2.1 prices, with each 0.3.0 change noted in its row.

## 0.3.0 new spells

Phase B of 0.3.0 adds seven spells, asked for by sailia: Magic Missile in four elements, a water ball, a bigger shield and a resurrection.
Pairs are charge / Eternal. Every Eternal has four of the game's stat perks and a signature perk of its own last, costs at least its
charge's mana, and is made from 20 charges plus rarer materials: a later tier's for the darts, as Magic Missile's, and the tier's own
rarer ones for the other three, as their schools' other Eternals.

| Spell | School, tier | Level | Mana | Power | What the cast buys |
|---|---|---:|---:|---:|---|
| Frost Darts | Greater Evocation, T2 | 12/24 | 15/30 | 12/17 ice | Magic Missile's homing stream; each dart slows the foe 50% for 2 s (the game's frost slow). |
| Fire Darts | Greater Evocation, T2 | 13/25 | 15/30 | 12/17 fire | The same stream; each dart sets the game's Burning for 3 s. |
| Shocking Darts | Greater Evocation, T3 | 17/30 | 17/34 | 14/20 lightning | Shocked for 3 s: 10% less lightning resistance and 15% slower, refreshed, never stacked. |
| Venom Darts | Greater Evocation, T3 | 19/32 | 17/34 | 9/13 poison | Envenomed: 6 poison a second for 5 s, restarted by each dart, so up to 30 more after the last one. |
| Drenching Orb | Evocation, T2 | 13 | 50/60 | 30/36 ice | A 4 m splash; Soaked foes have 25% less lightning resistance for 10 s. Puts out fire on your side in 4 m. |
| Warding Circle | Abjuration, T5 | 31/33 | 120/140 | — | An 8 m circle up to 30 m away for 16 s: every 2 s an 80-point shield on each ally inside, up to 640 each. |
| Resurrection | Healing, T4 | 25/27 | 60/75 | — | Raises the nearest downed ally within 30 m at half health, then 6 s of half damage taken. |

**Signatures (the Eternal's fifth perk):**

- **Frost Darts, Frostbite:** each dart has a 10% chance to freeze its foe for 1 s. Bosses are immune, and a foe frozen again within 6 s
  is frozen half as long, then a quarter (Kiln's `stunDiminish`, as Call Lightning's stun), so a held stream can't lock one foe down.
- **Fire Darts, Flare:** each dart has a 15% chance to burst: 15 fire and 3 s of Burning to every foe within 2.5 m.
- **Shocking Darts, Chain Spark:** each dart has a 20% chance to leap: 12 lightning to every foe within 4 m of the one it hit, and
  they are shocked too.
- **Venom Darts, Contagion:** a foe the darts kill spreads its venom to every foe within 4 m (5 s of 6 a second).
- **Drenching Orb, Deep Soak:** foes in the splash are also Drenched, a second status of 15% less lightning resistance for 10 s, so
  40% in all.
- **Warding Circle, Hallowed Ground** (signature code 15): each pulse also cleanses burning, poison and frost from your side inside.
  It is read once when the circle is cast and stays with that circle, as Healing Grove's Balm does.
- **Resurrection, Mass Revival** (signature code 16): raises every downed ally within 30 m, nearest first, at most 8 at once. It is
  read in the cast itself, so a spell swapped after the release can't change it.

**Why these numbers:**

- **The darts** fly exactly as Magic Missile does: the same speed, reach, homing and one dart a payment, four payments a second.
  Magic Missile (T1, 12 mana) pays 48 mana a second for 44 shroud a second. The two T2 darts pay 60 for 48 and the two T3 darts 68 for
  56 lightning or 36 poison plus the venom. The element's status is what the extra mana buys, so the raw hit per mana stays a little
  below Magic Missile's and well below Bonestorm I's (20 power for 19 mana at level 15). Each Eternal hits about 1.4× its charge, as
  Magic Missile's does (11 → 16). Venom Darts hit softest because the venom keeps working after you stop. Their signatures are plain
  perks (`onHit`, `onKill`), because each dart's hit is the spell's main hit, so they need no code. The four darts' casts and landings
  are as quiet as Magic Missile's (content/rapid-fire.json).
- **Drenching Orb** is a setup spell. Its 30 ice is below Frost Shard's 48 for 8 less mana, and it pays for 10 s of 25% lightning
  vulnerability on a group. Hunter's Mark gives 20% to every kind of damage, on one foe, for 30 mana. Shocking Darts' Shocked (10%)
  stacks with it, 35% in all and 50% with Deep Soak. T2, so it comes with the first lightning spells.
- **Warding Circle** absorbs; it does not block (the owner chose the shield circle over a dome that stops projectiles). Kiln takes a
  hit from a shield after armour and resistances, whatever dealt it, so explosions count. The shield is renewed at full strength each
  pulse ("refreshes": false), and lasts 2.5 s: long enough to bridge one pulse to the next, short enough to end half a second after
  the first pulse you miss, so at most 2.5 s after you leave. Two circles over one ally never add up: each pulse of either replaces the
  shield with a fresh 80. 40 damage a second per ally is the ceiling, at most 640 each over the 16 s. That is T5 money: Spirit
  Guardians costs 145 and Mass Healing Word 68 for 90 health once; the game's Protective Barrier costs 260 at level 38 for a much
  larger pool. Shields from several spells drain in the order they started, so it stacks with Mage Armor's Bulwark or False Life.
- **Resurrection** is the only spell of the mod that raises a downed player: the four healing spells skip targets at 0 health (measured on
  a server with lab bots for 0.3.4; a heal a mod gives directly does stand a player up since Kiln 33.23). Where it also differs from them:
  - Reach: 30 m from you, in any direction. Healing Word reaches 25 m but only the ally in front of you; Mass Healing Word 15 m;
    Mass Cure Wounds 10 m; Healing Grove only those standing in it.
  - Health: half the ally's maximum, which grows with their gear. A heal gives a flat number (60, 90, 180).
  - It is the game's own revive, with no hold: the ally takes your Shroud time, body heat and oxygen, so someone who went down deep
    in the Shroud or in the cold gets up with time to get out. A heal leaves them with what they had.
  - Second Wind: half damage taken for 6 s, so the fight that downed them doesn't down them again at once.
  - It is a T4 spell, so a group has a way to get a friend up before Mass Healing Word (T5).
  - With nobody downed in reach it raises no one, says why in chat and gives the charge back (like Fly and Word of Recall), so a
    charge is never wasted. The mana is spent, as theirs is.
  The price, 60 / 75 mana, is about Healing Grove's (60 / 72), and the charges drop rarely (1–2, like Word of Recall).

**Choices made where the request left them open:**

- **Names**, in the 5e style of the rest: Fire, Frost, Shocking and Venom Darts; Drenching Orb for the water ball (Watery Sphere is
  not in the SRD); Warding Circle for the bigger shield; Resurrection as asked.
- **Where they sit:** the darts in Greater Evocation right after Magic Missile, by level; Drenching Orb in Evocation after Frost Shard;
  Warding Circle in Abjuration after Spirit Guardians; Resurrection in Healing after Healing Grove.
- **Loot:** Fire and Frost Darts and Drenching Orb in T2 treasure (3–6); Shocking and Venom Darts in T3 treasure (3–6); all four darts
  in their tier's caster loot; Resurrection in T4 treasure (1–2); Warding Circle in T5 treasure (2–3).
- **Recipes**, each charge from three materials of its tier, 20 a craft:
  - Frost Darts: 2 Glow Dust, 2 Salt, 1 Amber.
  - Fire Darts: 2 Amber, 2 Tar, 1 Glow Dust.
  - Shocking Darts: 2 Bronze Bars, 1 Ammonia Gland, 1 Bone Dust.
  - Venom Darts: 1 Corrosive Blood, 2 Bone Dust, 1 Ammonia Gland.
  - Drenching Orb: 2 Salt, 2 Glow Dust, 1 Amber.
  - Warding Circle: 2 Amethyst, 2 Obsidian, 4 Shroud Adhesive.
  - Resurrection: 3 Lapis Lazuli, 2 Fell Mist, 1 Sulfur.
- **Eternal recipes**, 20 charges plus:
  - Frost Darts: 3 Lapis Lazuli, 2 Nitrate, 1 Fell Mist.
  - Fire Darts: 3 Sulfur, 2 Lapis Lazuli, 1 Fell Mist.
  - Shocking Darts: 2 Amethyst, 1 Obsidian, 3 Nitrate.
  - Venom Darts: 2 Amethyst, 2 Chitin Powder, 2 Fell Mist.
  - Drenching Orb: 3 Copper Bars, 2 Giant Critter Scales.
  - Warding Circle: 12 Amethyst, 8 Chitin Powder, 4 Obsidian.
  - Resurrection: 12 Lapis Lazuli, 4 Fell Mist, 6 Nitrate.
- **Resurrection's rules:**
  - The reach is measured in a straight line from you, height included.
  - "Nearest" picks among players who are downed now. The caster is never one; a dead caster can't cast.
  - If Kiln can't revive on that server (`players.revive` off), the ally got up or respawned before the spell reached them, or the
    revive itself failed, you are told which and the charge comes back, once. If Mass Revival raises at least one, nothing comes back.
  - The Eternal never gives anything back.
- **Icons:** no painter was at hand, so `tools/derived-icons.py` makes the fourteen from the set's own paint (Magic Missile recoloured
  for the darts, Flaming Sphere as water, Elemental Ward in gold over Mass Healing Word's ripples, Moonbeam's light under a gold cross)
  with the Eternal badge lifted from the existing pairs. A painted icon of the same name can replace any of them.

## Vanilla reference points

The [1.0 spell tables](https://allthings.how/enshrouded-1-0-how-to-get-every-spell/) list base card power, mana and charge time. The [Enshrouded Wiki](https://enshrouded.wiki.gg/wiki/Spells) and [item catalog](https://metabot.gg/en/enshrouded/items/ammunition) cover Eternal variants. The samples span early bolts, long casts, fields and held channels. These values describe the spell items before staff bonuses or enemy defenses.

| Vanilla staff spell | Level | Power | Mana | Charge time |
|---|---:|---:|---:|---:|
| Fire Bolt II | 5 | 23 | 29 | 0.75 s |
| Ice Bolt I | 5 | 31 | 47 | 1 s |
| Eternal Ice Bolt I | 5 | 31 | 52 | 1 s |
| Chain Lightning I | 12 | 64 | 65 | 1.2 s |
| Fireball II | 15 | 120 | 67 | 2.5 s |
| Eternal Fireball I | 15 | 120 | 95 | 2.5 s |
| Bonestorm I | 15 | 20 | 19 | 0.5 s |
| Blizzard II | 22 | 12 | 134 | 2 s |
| Shroud Meteor | 27 | 197 | 182 | 4 s |
| Shroud Beam | 30 | 59 | 42 | 2 s |
| Fireball III | 30 | 207 | 157 | 2.5 s |
| Eternal Shroud Beam | 45 | 82 | 62 | 2 s |
| Eternal Shroud Meteor | 45 | 304 | 389 | 4 s |
| Ice Bolt IV | 47 | 147 | 186 | 1 s |
| Chain Lightning II | 47 | 200 | 200 | 1.2 s |
| Fireball IV | 47 | 302 | 210 | 2.5 s |

[Keen’s combat notes](https://enshrouded.com/en-us/news/10-combat-changes-and-additions) tie mana and charge time to damage and usability. [Patch 1.0.2.0](https://enshrouded.com/en-us/news/changelog-for-patch-2) lowered Blizzard’s tick frequency and removed Pillar of Flames’ ability to keep small foes stunned. This pass prices control alongside output and considers both short exposure and full duration.

For utility, compare Entangle at 13, 22 and 39 mana with the Eternal at 58. Chain Heal costs 38 and 58. Protective Barrier costs 260 at level 38 and protects a much larger pool than False Life. A straight comparison of healing card power to a flat heal would overstate the difference. See the [support and utility tables](https://allthings.how/enshrouded-1-0-how-to-get-every-spell/).

## How to read the numbers

- Pairs show **charge / Eternal**. A single number applies to both. Mana and primary power show **0.2.0 → 0.2.1** when changed. Prices precede equipment bonuses and perk discounts.
- Power is the base of one hit, ray, opening burst or pulse. A dash means the item has no primary hit. Check the notes for summoned, delayed, healing or retaliation effects. All 33 Eternals without a primary hit now clear the Fireball power inherited from the starter item.
- Full-contact totals assume the target stays inside the effect for its whole duration. Real HP loss depends on the staff, attributes, hit type, criticals, resistances, overlap and enemy movement. Repeated flat effects skip the staff’s added item power. They still use combat modifiers. In Kiln 32.38 a burst and first pulse from one program on the same target in one step compete, so Ice Storm and Earthquake count the stronger opening impact only.
- A [base pool of 100 mana grows by 20 per Spirit](https://metabot.gg/en/enshrouded/mechanics). Zero, five, ten and fifteen Spirit give useful 100, 200, 300 and 400 mana comparisons before gear. At 100, Thorn Lash falls from 12 casts to two. At 200, a charge of Ice Storm leaves enough for a charge of Thunderwave. A 300 pool can fund a charge of Meteor Swarm, but its Eternal version calls for a larger pool or cost reductions.
- Held spells pay repeatedly. Magic Missile pays four times per nominal firing second, giving 48 / 104 mana per second for 44 / 64 base power before equipment, or 128 with Twin Darts if both connect. The three beam copies pay twice per loop second and can hit four times. Fire Breath and Ice Beam each spend 84 / 124 mana per second and Drain Life spends 72 / 104. Wind-up, missed hits and regeneration affect practical uptime.

## Bolts, bursts and volleys

| Spell | Level | Mana | Power | What the cast buys |
|---|---:|---:|---:|---|
| Ray of Frost | 6 | 36 → 40/48 | 30/45 → 30/36 | A cheaper Ice Bolt alternative with chill. Brittle rewards a follow-up. |
| Chill Touch | 8 | 34 → 36/42 | 32/48 → 32/38 | Withered counters healing but supplies no slow. |
| Thorn Lash | 8/18 | 8/6 → 38/44 | 34 | 34 pierce plus pull. The base pool covers two casts, like Ice Bolt I. |
| Magic Missile | 7/22 | 13/17 → 12/26 | 10/15 → 11/16 | Per payment. Homing helps accuracy. The signature doubles the volley to 32. |
| Thunderclap | 12 | 58 → 48/58 | 45/68 → 45/54 | Short 3 m shove. Static Charge can return 25 once per second. |
| Burning Hands | 13 | 62 → 54/64 | 52/78 → 52/62 | Short cone plus five seconds of burning. |
| Thunderwave | 14 | 78 → 65/76 | 52/78 → 56/66 | Pay more than Thunderclap for a 5 m push and stronger flinch. |
| Frost Shard | 12 | 66 → 58/70 | 48/72 → 48/57 | A small splash and chill trade single-target power for coverage. |
| Eldritch Blast | 13/28 | 70/90 → 52/115 | 44/66 → 48/64 | Knockback bolt. At full enhancement two bolts offer up to 128. |
| Scorching Ray | 16/31 | 85/110 → 80/145 | 26/39 → 26/32 | Three rays give 78 or 96, up to 160 with five rays. Spread limits overlap. |
| Shatter | 16 | 85 → 80/94 | 85/128 → 80/94 | A fast targeted stagger with a smaller burst than Fireball II. |
| Heat Metal | 16 | 72 → 68/80 | 25/38 → 25/30 | Add up to ten ticks of 8 with a chance to disarm. |
| Lightning Bolt | 22 | 105 → 108/128 | 95/143 → 95/112 | Piercing can pay out across a line. The fork increases group damage. |
| Cone of Cold | 29 | 150 → 140/164 | 115/173 → 110/130 | Pay for freeze and a wide cone. Shatter can add a nearby 70. |
| Prismatic Spray | 37 | 190 → 185/215 | 170/255 → 160/188 | A close cone with variable damage type and status. A second colour adds upside. |
| Disintegrate | 38 | 215 → 195/235 | 260/390 → 190/225 | Fast single hit below a charged Fireball. A killing blow can refund 108. |
| Sunburst | 46 | 280 → 245/285 | 140/210 → 145/170 → — | 0.3.0: a 15 s aura, 35 fire a second within 8 m (525 full contact), opening 2 s stun. |
| Circle of Death | 47 | 290 → 260/305 | 170/255 → 175/205 | 18 m reach. Last Breath can chain extra bursts of 35 from kills. |

## Native beams and meteors

| Spell | Level | Mana | Power | What the cast buys |
|---|---:|---:|---:|---|
| Fire Breath | 30/45 | 42/62 | 54/81 | 54 / 81 per contact. Burning offsets slightly lower power than Shroud Beam. |
| Ice Beam | 30/45 | 42/62 | 52/78 | 52 / 78 per contact. Slow and eventual freeze trade power for control. |
| Drain Life | 24/38 | 36/52 | 42/63 | 42 / 63 per contact. Lower power pays for life steal. Soul Harvest refunds 30 per kill. |
| Meteor | 27/45 | 182/389 | 190/285 | 190 / 285 on the native meteor schedule. Burning and Aftershock add value. |
| Meteor Swarm | 46/50 | 300/390 | — | 95 / 140 per impact plus burn. Four impacts, five with the signature. Coverage over single-target damage. |

## Persistent damage and summons

| Spell | Level | Mana | Power | What the cast buys |
|---|---:|---:|---:|---|
| Moonbeam | 16/31 | 95/120 → 86/138 | 20/30 | Ten ticks give 200 / 300 if you keep the target inside a 2.5 m radius. |
| Flaming Sphere | 17/32 | 100/130 → 96/162 | 4/6 | Up to 60 contacts give 240 / 360 plus burning. The moving orb made 46 contacts on a stationary enemy in the server test. |
| Call Lightning | 29/44 | 160/205 → 175/245 | 60/90 → 40/60 → 52/78 | 0.3.0: one selection pass then up to seven strikes in 12 s for 364 / 546, each stunning foes within 2.5 m for 1 s. The fork hits a second foe for 39. |
| Wall of Fire | 30/45 | 150/195 → 155/220 | 18/27 | One crossing can burn. Holding a target there for 15 ticks deals 270 / 405 before the burn. 0.3.0: stands across the aim point. |
| Ice Storm | 24 | 125 → 135/160 | 60/90 → 60/72 | Hail drops from 25 to 18 per pulse. The burst and seven later hits total 186 / 198. |
| Spike Growth | 17/27 | 24/19 → 65/76 | 12 → 14 | 0.3.0: fourteen ticks of 14 pierce in 5 m give 196 plus a slow. Strong at a choke point. |
| Stinking Cloud | 22/32 | 34/27 → 82/96 | 14 → 15 | 0.3.0: twelve ticks of 15 poison plus 1% of max health (at most 8) in 7 m give 180–276. Larger area and repeated flinch justify the premium. |
| Cloudkill | 29/45 | 150/120 → 150/180 | 16 → 18 | 0.3.0: eighteen ticks of 18 poison plus 1.5% of max health (at most 12) in 6 m give 324–540. At 1 m/s the cloud rolled past a stationary foe after 10 hits in the server test; it is 0.8 m/s now. |
| Void Hunger | 30 | 155 → 155/195 | 24 | Ten ticks of 10 ice and 14 shroud give 240. The twin boosts both schools and can refund 40 after a kill. |
| Earthquake | 46/50 | 300/240 → 270/320 | 90/135 | Opening 90 / 135 plus four later shocks of 15 gives 150 / 195. The stagger reaches 15 m. The crater has a 2 m radius. |
| Blade Barrier | 37/47 | 150/120 → 150/180 | 12 | Up to 30 contacts of 12 cut give 360. Foes can stand inside or outside the ring. |
| Spirit Guardians | 29/30 | 80/64 → 145/180 | — | Pulses drop from 15 to 10, up to 300 over 30 s plus slow. The server test recorded 28 hits. Grace can heal allies for 8 each pulse. 0.3.0: 6.5 m, and your side there takes 10% less damage. |
| Spiritual Weapon | 24/34 | 36/29 → 75/90 | — | One native shock totem with a 30 s cap. Its targeting and lifetime determine output. |
| Conjure Animals | 28/45 | 100/80 → 115/135 | — | Two wolves for up to a minute. Retargeting, travel and survival determine damage. |

## Control and marked attacks

| Spell | Level | Mana | Power | What the cast buys |
|---|---:|---:|---:|---|
| Web | 16/26 | 22/18 → 32/38 | — | A 12 s slowing field costs more than a similar early single-target snare. |
| Faerie Fire | 14 | 70 → 56/66 | — | Twenty seconds of party damage amplification on a chosen patch (8 m since 0.3.0). |
| Gust of Wind | 15/25 | 20/16 → 16/20 | — | Affordable push with no direct hit. |
| Hold Person | 25/34 | 32/26 → 38/46 | — | Four seconds of single-target stun, root against players. |
| Slow | 21/31 | 28/22 → 40/48 | — | Three seconds of area coverage can slow a crowd for 15 s. |
| Hunter’s Mark | 14/15 | 25/20 → 30/35 | — | Single-target 20% vulnerability. A marked kill returns 10. |
| Searing Strike | 16/17 | 30/24 → 42/50 → 48/56 | — | 0.3.0: for 12 s every melee or ranged hit adds 10 fire and a 4-tick burn of 4. 0.5 s cast. |
| Thunder Strike | 17 | 30/24 → 36/44 → 44/52 | — | 0.3.0: for 12 s every melee or ranged hit adds 15 shock and a small push. Arc adds 8 nearby. 0.5 s cast. |

## Healing and protection

| Spell | Level | Mana | Power | What the cast buys |
|---|---:|---:|---:|---|
| Healing Word | 13/15 | 30/24 → 30/36 | — | 60 health plus the staff's power (0.3.5) for one target. A small emergency heal fits the starter pool. |
| Mass Healing Word | 29/30 | 75/60 → 68/78 | — | 90 health plus the staff's power (0.3.5) per ally in 15 m. Kept below the stronger close heal. |
| Mass Cure Wounds | 37/38 | 95/76 → 95/110 | — | 180 health plus the staff's power (0.3.5) in 10 m plus bleed removal. Purge adds two cleanses. |
| Healing Grove | 23/27 | 55/44 → 60/72 | — | 0.3.0: 192–480 health per ally over 12 s in 8 m (16 a second plus Intelligence; since 0.3.5 a quarter of the staff's power too), for staying in the field. |
| Goodberry | 5/15 | 8/6 → 20/22 | — | Ten berries per cast. Food slots and time limit the value of stored healing. |
| Lesser Restoration | 16/17 | 35/28 → 35/50 | — | Nearby cleanse. The signature adds a short party ward. |
| Bless | 14/15 | 35/28 → 44/52 | — | A full minute of party offense and defense (20% less damage taken since 0.3.0). Fortune adds critical chance. |
| Mage Armor | 8/10 | 20/16 → 24/38 | — | Long armor buff. Bulwark also gives a 50-point shield. |
| Elemental Ward | 13/15 | 30/24 → 30/42 | — | Six seconds of elemental protection. Siphon adds a 60-point shield and healing. |
| False Life | 13/22 | 35/28 → 20/24 | — | 30 absorption. The cheapest refillable shield. |
| Armor of Agathys | 17/29 | 45/36 → 35/42 | — | 40 absorption plus 10 ice and slow on contact while shielded. |
| Greater Invisibility | 37/38 | 90/72 → 115/135 | — | Six seconds of protection and disengagement. Ambush rewards attacking from concealment. |

## Mobility and exploration

| Spell | Level | Mana | Power | What the cast buys |
|---|---:|---:|---:|---|
| Longstrider | 6/16 | 10/8 → 12/14 | — | Long travel buff without direct combat output. |
| Feather Fall | 7/17 | 12/10 → 12/15 | — | A minute of party fall protection must remain affordable in an emergency. |
| Haste | 23/33 | 30/24 → 48/56 | — | A substantial 30 s speed boost followed by a short penalty. |
| Blink | 16/38 | 50/40 → 44/56 | — | Two short jumps from 100 mana. The 35 m twin gets range and cost perks. |
| Dimension Door | 38/46 | 110/85 → 110/130 | — | Long jump and a party portal, well above a short Blink. |
| Word of Recall | 26/36 | 40/32 → 40/45 | — | Delayed return with a fixed destination. |
| Fly | 37/44 | 60/48 → 75/88 | — | Thirty seconds of flight and a soft landing, climbing at 3 m/s since 0.3.0. Still fits a base pool. |
| Shape Earth | 6/16 | 10/8 → 10/12 | — | Small terrain edit for repeat building use. |
| Light | 5/15 | 3/2 → 3 | — | Keep basic visibility accessible with either version. |

## What the server measured

In one dedicated-server run on Kiln 32.38, a test caster placed fields on an invulnerable enemy about 8 m away. Both versions of Moonbeam hit ten times, Wall of Fire hit 15 times, and Call Lightning hit nine times after a successful retry on unloaded terrain. Ice Storm produced a 60-point opening event and eight 18-point hail events. The opening and first hail event overlap. Spirit Guardians struck a separate nearby foe 28 times for 280 base power in total.

These counts come from the delivery programs. Each number measures the damage sent into combat before defenses, criticals and same-step hit selection. Treat it as a way to compare spells. Final HP loss and time spent in a moving field will vary.

## Check the balance in play

Keep the staff, armor, food, target level and distance fixed. Start without cost or critical perks. Use a training dummy for repeatability and a moving enemy for time in a zone. Repeat with the unenhanced Eternal, then the fully upgraded one. Record non-critical HP loss separately from criticals, starting and ending mana, and any refund. Compare a second staff with higher power to check scaling.

1. Alternate Fire Bolt, Ice Bolt, Thorn Lash and Ray of Frost from a full 100 pool. Check the card and immediate mana debit before regeneration.
2. Compare Disintegrate with Fireball III on one enemy, then three. Check the 108 refund on a killing shot with Reclaimed. Compare Thunderclap’s refund against one target and a group.
3. Hold each channel for two seconds after wind-up. Compare Magic Missile with Bonestorm. Count payments separately from visible darts. Repeat with Twin Darts.
4. Test two seconds of contact and full exposure to each field. Check the first and later pulses separately. Walk out and back in. Try Call Lightning in the open, then under a solid roof, and unlock Forked Strike with two separated foes.
5. Cast False Life, Armor of Agathys and Mage Armor separately. Record damage absorbed and recast costs. Compare each party heal on one injured player and a group. Time the wolves and the totem against two successive enemies.
