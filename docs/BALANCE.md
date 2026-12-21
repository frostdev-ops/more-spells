# Mana and damage in 0.2.1 and 0.3.0

This pass covers the 66 progression spells and their 66 Eternal versions. It keeps the recipes, drops, item levels, cast times and signature unlocks of 0.2.0. Orbital Strike remains a free Creative experiment outside progression.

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
| Healing Word | 13/15 | 30/24 → 30/36 | — | 60 health for one target. A small emergency heal fits the starter pool. |
| Mass Healing Word | 29/30 | 75/60 → 68/78 | — | 90 health per ally in 15 m. Kept below the stronger close heal. |
| Mass Cure Wounds | 37/38 | 95/76 → 95/110 | — | 180 health in 10 m plus bleed removal. Purge adds two cleanses. |
| Healing Grove | 23/27 | 55/44 → 60/72 | — | 0.3.0: 192–480 health per ally over 12 s in 8 m (16 a second plus Intelligence), for staying in the field. |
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
