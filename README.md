# More Spells

![A mage weaving fire, ice and lightning above the valley](art/banner_1300x372.png)

Discover 73 new staff spells for Enshrouded, made with [Kiln](https://frostdev.io/kiln). Find a few charges while
exploring, make more at the Alchemist and turn your favourites into Eternal spells. There's also a
[creative-only spell](#orbital-strike) for experimenting in a spare world.

Recording a test? The [visual checklist](docs/PLAYTEST.md) follows the spell book and includes a short retest route.

**Needs Kiln 0.2.0-dev.33.28 or later**, on the server and on every player's game.

More Spells uses its own particle shaders, so Kiln marks the mod **advanced**. Install the same build on
the server and each player’s client. Launch through Kiln so it prepares the mod's own sounds and effects on
each client before play. Orbital Strike has its own recordings; the other spells use sounds the game already has.

**Before you switch More Spells off or remove it, make a backup of your characters and worlds.** Spells and Eternals can be gone for good
once a character or world loads without the mod, even if you switch it back on later. Spells stored in chests are at the most risk.

## What changed in 0.3.8

Replace More Spells on the host and every player's game. Kiln 0.2.0-dev.33.28 or later, as for 0.3.7, is all it needs. The spells you have
keep their item IDs.

- **Stinking Cloud leaves things alone,** as Cloudkill has since 0.3.7. Crates, doors, furniture and the rest take nothing from it any more.
  Creatures take what they took before.

## What changed in 0.3.7

Replace More Spells on the host and every player's game. Kiln 0.2.0-dev.33.28 or later, as for 0.3.6, is all it needs. The spells you have
keep their item IDs.

- **Drain Life, Venom Darts and Cloudkill leave things alone.** Crates, doors, furniture and the rest take nothing from these three any more.
  Your other spells break what they broke before, Wall of Fire and Moonbeam too. Creatures take what they took before.
- **Drain Life shows no life coming back from things.** While the beam was on a bookshelf, a red puff showed in your hand and a health orb
  sounded, though 0.3.6 healed you nothing for it.
- The page and this file say where the recipes are: in the Alchemist's own Spells tab, not under Ammo.

## What changed in 0.3.6

Replace More Spells on the host and every player's game. Kiln 0.2.0-dev.33.28 or later, as for 0.3.5, is all it needs. The spells you have
keep their item IDs.

- **Only creatures and players pay.** Drain Life healed you off furniture, and some Eternals gave their reward for hitting or breaking a chest:
  mana from Soul Harvest, Static Charge, Feast and Reclaimed, health from Life Taken, and the bursts that follow a kill, such as Shatter and
  Wildfire. Things no longer count for any of these, and a training dummy is a thing too. Hunter's Mark no longer sticks to things either. Your
  spells still break them.

## What changed in 0.3.5

Replace More Spells on the host and every player's game. Kiln 0.2.0-dev.33.28 or later, as for 0.3.4, is all it needs. The spells you have
keep their item IDs.

- **Damage spells hurt things too.** Crates, barrels, doors, furniture and whatever else a hit can break took nothing from most of the
  mod's spells. Now every damage spell that hits a spot hurts them, each in its own way: fire burns wood, frost cracks stone, lightning and thunder
  shake metal, poison eats wood and metal (until 0.3.8), and shroud wears down all three alike. Creatures take exactly what they took before.
  - **Mind your base.** The areas that last count as well, such as Wall of Fire, Moonbeam, Blade Barrier and Earthquake (Cloudkill too until
    0.3.7, Stinking Cloud until 0.3.8), and most furniture can break. A vase, a basket or a banner is gone within a few hits. A storage chest
    with something in it takes nothing, an empty one can break. The Flame Altar and the few pieces the game itself protects take nothing either.
  - Crops, plants, trees and ore take nothing from these areas.
  - Spirit Guardians and Sunburst spare the things around you as you walk. Blade Barrier does not.
- **Healing grows with your staff.** Healing Word, Mass Healing Word and Mass Cure Wounds add your staff's damage number to each heal, once,
  as your damage spells do with their hit. With a staff that shows 23 damage, Healing Word heals 83 instead of 60. Healing Grove adds a quarter of it to
  every second. The Healer skill counts on top of both.

## What changed in 0.3.4

Replace More Spells on the host and every player's game. Kiln 0.2.0-dev.33.28 or later, as for 0.3.3, is all it needs. The spells you have
keep their item IDs.

- **Fixed: your healing bonus counts.** The Healer skill, and any other bonus to your healing, did nothing for Healing Word, Mass
  Healing Word, Mass Cure Wounds and Healing Grove. Each level of Healer now adds 15% to what they heal: with one level, Healing Word heals 69
  instead of 60. The numbers in the spells' descriptions, Healing Grove's "at most 40 a second" too, are before this bonus. Without a
  bonus they heal as before. Measured on a dedicated server with lab bots, at Healer levels 0, 1 and 3; not yet cast by a person in the
  game.

## What changed in 0.3.3

Update Kiln to 0.2.0-dev.33.28 or later first, then replace More Spells on the host and every player's game. No spell, look, sound,
cost or recipe changed, and the spells you have keep their item IDs.

- **Made for Kiln 0.2.0-dev.33.28**, which makes the game's room for effects bigger by what your mods bring. With 0.3.1 and 0.3.2 some
  players lost effects, the game's own included.

## What changed in 0.3.2

Replace More Spells on the host and every player's game. Kiln 0.2.0-dev.33.27 or later was all it needed.

- **Smaller effect pictures.** Those of 0.3.1 took so much of the memory the game has for effects that other effects could turn invisible.

## What changed in 0.3.1

Update Kiln to 0.2.0-dev.33.27 or later first, then replace More Spells on the host and every player's game. No spell's damage,
healing, cost or recipe changed, and the spells you have keep their item IDs.

- **A new look for 71 of the 73 spells.** Every spell but Blink and Dimension Door, which keep theirs, has been drawn anew with the
  mod's own effects: at the staff as you cast, in flight, where it lands and on whom it hits.
- **New sounds for all 73 spells.** They are the game's own sounds, chosen, layered and tuned for each spell.
- **Orbital Strike is a new show** with sounds made from real recordings of rockets, thunder, fire and falling stone. It now reaches
  up to 400 m (was 100): look at the ground and cast. There is no ring on the ground any more, and aimed at a slope or a cliff it
  lands on top of it.
- **Two settings for your own screen**, in `more-spells-client.json` or Kiln's settings: `cameraRush` turns off the camera flights and
  now every shake too, and the new `screenFlashes` turns off the full-screen flashes.
- **Fixed: Word of Recall** takes you home. In 0.3.0 the five seconds passed and nothing happened.
- **Fixed: Spiritual Weapon** stays for its full 30 seconds instead of 9, and you can see it: a golden spirit blade.
- **Fixed: Cloudkill** rolls slowly ahead along the ground instead of flying off, and the other areas, such as Moonbeam, Web, Wall of
  Fire and Call Lightning, stay where you put them.
- **Fixed: `/spells`** finds a French or German name typed without its accents.

## What changed in 0.3.0

Update Kiln to 0.2.0-dev.33.23 or later first, then replace More Spells on the host and every player's game. The spells you have keep
their item IDs and recipes.

- **Seven new spells**, thanks to sailia for the ideas. Each has an Eternal version with a signature perk of its own, drops from
  treasure chests of its tier (the four darts from enemy casters too), is crafted at the Alchemist under its school and is in the
  `/spells` guide.
  - **Fire, Frost, Shocking and Venom Darts** (Greater Evocation, T2–T3): Magic Missile's held stream of homing darts in four
    elements. Fire Darts set foes burning, Frost Darts slow them by half, Shocking Darts slow them and make lightning hurt them more,
    and Venom Darts poison them for 5 seconds after the last dart.
  - **Drenching Orb** (Evocation, T2): an orb of water that bursts where it lands. Foes in the splash are soaked: for 10 seconds
    their lightning resistance drops by 25%, so it sets up Shocking Darts, Lightning Bolt and Call Lightning. It also puts out the
    flames on you and your allies.
  - **Warding Circle** (Abjuration, T5): a wide circle on the ground where you aim. For 16 seconds, every 2 seconds, it gives you and
    every ally inside a shield that soaks the next 80 damage of any kind, explosions included. It is a shield, not a wall: arrows and
    spells still fly through.
  - **Resurrection** (Healing, T4): raises the nearest downed ally within 30 m at half their health, with your Shroud time, warmth and
    breath, and they take half damage for the next 6 seconds. With nobody downed in reach it tells you so in chat, and the charge
    comes back.
- **Fly climbs and sinks gently.** Holding jump or sneak now moves you up or down at 3 m a second (7.5 while sprinting), not 8. A
  player whose game still has an older Kiln flies as before at the old speed; Fly still works for them.
- **The poison clouds hit harder and spread wider.** Stinking Cloud is 7 m wide (was 6) and lasts 12 seconds (was 10): 15 poison a
  second plus 1% of the foe's maximum health, at most 8 more (less on bosses). Cloudkill is 6 m wide (was 5) and rolls for 18 seconds
  (was 15), a little slower: 18 poison a second plus 1.5% of maximum health, at most 12 more (less on bosses).
- **Spike Growth's thorns** cover 5 m (was 4) for 14 seconds (was 12) and deal 14 pierce a second (was 12).
- **Healing Grove** is 8 m wide (was 5) and heals 16 a second (was 12), plus 1 for every 5 points of your Intelligence, at most 40 a
  second.
- **Faerie Fire** lights up 8 m of ground (was 5).
- **Bless** now cuts the damage your side takes by 20% (was 10%). The 10% more damage stays.
- **Spirit Guardians** reach 6.5 m (was 5), and you and your allies inside take 10% less damage while they circle you.
- **Call Lightning** is a 12-second storm (was 20) with a bolt every 1.5 seconds (was 2), 52 damage a bolt (was 40). Each bolt stuns
  the foes within 2.5 m of where it strikes for a second; bosses shrug it off and a foe stunned again soon is stunned for less.
- **Searing Strike and Thunder Strike** last 12 seconds and work on every melee or ranged hit, not only the next one. Each hit adds
  less (10 fire and a short burn, or 15 lightning and a small push), and the cast takes half a second. They cost a little more mana.
- **Sunburst** is now 15 seconds of sunlight around you: every foe within 8 m burns for 35 fire a second, and the first flash stuns
  them as before. Eternal Sunburst's Healing Light heals you 3 a second for each foe in the light.
- **Wall of Fire** stands where you aim, up to 30 m away: a 15 m wall from side to side across your view, level, that follows the
  ground's slope. With no ground in reach under your aim, no wall rises, and the cast is still used up.
- **French and German.** Players whose game is set to French or German now read More Spells in their language: every spell and
  Eternal name and description, the Fire Breath, Ice Beam, Meteor and Drain Life items, the statuses, perks and signature perks, the
  Alchemist's tab and headings, the `/spells` guide and every chat line (Fly, Word of Recall, Resurrection and Orbital Strike). The
  words follow the game's own: Brume and Miasma for Shroud, Bâton and Magierstab for staff, éternel and Ewiger for Eternal. Each player
  gets their own language, so a French and a German player on one server each read theirs. Other languages stay in English. If a word
  reads wrong in game, please tell us.
- **The spells have their own tab at the Alchemist.** The school headings moved out of the Ammo tab into a new **Spells** tab (Sorts,
  Zauber) with the Ammo tab's icon, in the same order: each school, each spell's charges just before its Eternal. If other mods have
  already filled the Alchemist's tabs, the headings go into the Ammo tab as before.

See [BALANCE.md](docs/BALANCE.md#030) for every old and new number and the reasons.

## What changed in 0.2.3

- **Casting looks match the spell.** Only the ice spells (Ray of Frost, Frost Shard and Armor of Agathys) still throw ice crystals from the
  staff as they are cast. Searing Strike, Heat Metal, Scorching Ray and Meteor Swarm release embers. Thunder Strike, Thunderclap, Thunderwave,
  Lightning Bolt, Shatter and Blade Barrier release sparks. Shape Earth throws grit, Spike Growth and Thorn Lash release spores, and
  Disintegrate releases a thin red spiral.
- **Ray of Frost, Frost Shard and Chill Touch look different.** Ray of Frost leaves a ray of frost from your staff to where the bolt stops.
  Chill Touch's hit is a violet shroud hand instead of pale blue trails.
- **Fly and Word of Recall say why they did nothing.** If Fly can't make you fly, or Word of Recall can't find your respawn point or carry
  you home, a chat line explains why and says when your charge came back. When the server's rules.json is what keeps flight off, Fly's
  message tells the host which setting allows it.
- **The Alchemist lists the spells by school.** Its Ammo tab now has a heading for each spell group below (Core Spells, Evocation,
  Greater Evocation, Conjuration and so on) after the game's own headings, with each spell's charges just before its Eternal. Before,
  most Eternals sat under the game's Fire heading and most charges under Ice. As with the game's headings, one shows once the menu lists
  one of its recipes. If the headings are missing, close the menu and open it again. The headings are in English for now.
- **Blink and Dimension Door rush your view to where you land.** Your body still arrives at once, but your view sweeps
  from where you stood to the landing, widening a little halfway (0.3 s for Blink and Eternal Blink, 0.5 s for Dimension Door and
  its Eternal). Walking through a Dimension Door doorway does the same. Everyone nearby sees a brief blue and violet streak along the
  jump. If fast camera moves bother you, set `cameraRush` to `false` in your own More Spells settings (`more-spells-client.json`);
  the streak stays.
- Nothing changes for spell numbers, recipes or item IDs.

## What changed in 0.2.2

- Five Eternal spells — Mage Armor, Elemental Ward, Lesser Restoration, Cloudkill and Blade Barrier — asked for a cut or poison resistance enhancement that only newer game builds have. On an older build the game could not find it, so those spells came up one enhancement short and the log filled with errors. They now use the resistance enhancement every supported build has, and Miasma and Razor Ward get their icon back there too.
- Nothing changes for spells, recipes or item IDs. On a current game build the five spells keep all five enhancement slots as before.

## What changed in 0.2.1

- New hosts start with flight enabled. More Spells creates a missing `rules.json` in the host’s Kiln config folder with `allowCharacterFlight` set to `true`. This permission also applies to other mods and Creative. It does not grant permanent flight. Existing files stay untouched.
- Early damage spells such as Eldritch Blast and Thunderclap take less mana. Thorn Lash now costs about as much as a bolt because it also pulls the target.
- Eternal spells cost at least as much as a charge before equipment and perks. Signature perks, extra projectiles and duration all count toward the price.
- Repeating fields have explicit damage per pulse. Call Lightning retries an unloaded sky check once. Disintegrate keeps its fast single hit with less burst damage. Shields cost less to refill.
- Utility spells and effects that deal their damage separately no longer inherit the Eternal Fireball damage number.

See [every pair, vanilla comparisons and testing steps](docs/BALANCE.md) for exact numbers. Orbital Strike remains free and Creative only.

## What changed in 0.2.0

Update Kiln first, then replace the old More Spells package on the host and every player’s game.
The 66 spells, their Eternal versions and Creative-only Orbital Strike keep their existing item IDs.

- **Blink** tracks your ground ring until release, even behind a creature. **Dimension Door** keeps the
  first destination you marked. Both still need a clear path and room to land.
- **Ice Storm, Healing Grove and ten other stationary fields** use the same patch of ground for the
  spell and its effects. Earthquake digs there too. Healing Grove’s Eternal cleanse follows its healing ticks.
- **Fly** uses an upright idle on supported builds. You can still aim and cast in the air.
- **False Life** and other shields use Kiln’s health bar, including at full health. Healing bonuses leave
  the backpack clear. A character can have both Mage Armor and Elemental Ward visible at once.
- **Conjure Animals** benefits from Kiln’s fix for wolves losing their owner as they spawn. The pack can
  switch targets and the spell can dismiss it.

## Placing a spell

Hold the staff on a patch of ground to preview the area. Healing Grove, Ice Storm, Faerie Fire, Shatter,
Web, Spike Growth, Stinking Cloud, Slow and Void Hunger now reach 30 m. Small points of light trace each
area after release. They follow the terrain independently and leave gaps at drop-offs.

Stationary areas aim past creatures and use the same floor position for hits and effects. If there’s no
valid ground in range, the area fizzles. Movement spells and travelling clouds use their own rules.

## Getting your first spell

1. **Look for treasure.** Open a fresh wood, silver or gold treasure chest, or loot a defeated enemy caster. Early
   finds include Magic Missile, Ray of Frost and Light. Equip a staff and select the charges to cast.
2. **Restock at the Alchemist.** The recipes are in the Alchemist's own **Spells** tab, not in the Ammo tab with the
   game's spells. You can craft all 73 directly, even if you have never found it. If a recipe
   is missing, pick up one of its ingredients in this world. A batch makes 20 charges. Goodberry makes four charges
   because each cast gives ten berries.
3. **Keep a favourite.** Bring the Alchemist 20 charges of the same spell plus the listed rare materials. Found
   and crafted charges both count. Eternals are only available through crafting.

Type `/spells` in chat for help. Try `/spells T1` to browse a tier or `/spells Hold Person` to see where to find
it and the ingredients for both versions. The guide reads the server's recipes. The first time you loot charges
in a session, a private message points you to the recipe unless you've already used the guide.

## Where to find charges

| Source | Chance of a bonus stack | Selection |
|---|---:|---|
| Wood treasure chest | 10% | Any spell in the chest's tier |
| Silver treasure chest | 25% | Any spell in the chest's tier |
| Gold treasure chest | 40% | Any spell in the chest's tier |
| Mage sarcophagus in the Hollow Halls | 100% | Any spell in the sarcophagus's tier |
| Skeleton mage, Drak mage, Fell banshee or heavy mage | 25% | A smaller selection of caster spells |
| Elite necromancer or elite banshee | 50% | The same caster selection |

Each roll adds at most one stack of 1–6 charges if there is room. The original loot stays in place.
The roll belongs to the inventory, so reopening a chest or taking turns in multiplayer gives no extra rolls.
Storage at your base, fixed quest chests and ordinary enemies are unaffected.

The game's loot level determines the tier. A gold chest increases your odds, while the area determines which spells
you can find. For example, a T4 caster can drop Drain Life, Slow, Hold Person or Spiritual Weapon.

| Loot level | Browse in chat | Examples from that tier |
|---|---|---|
| 1–11 | `/spells T1` | Magic Missile, Light, Mage Armor |
| 12–14 | `/spells T2` | Healing Word, Eldritch Blast, Thunderwave |
| 15–20 | `/spells T3` | Blink, Moonbeam, Web |
| 21–27 | `/spells T4` | Hold Person, Meteor, Word of Recall |
| 28–36 | `/spells T5` | Fire Breath, Call Lightning, Conjure Animals |
| 37–45 | `/spells T6` | Blade Barrier, Dimension Door, Fly |
| 46+ | `/spells T7` | Earthquake, Meteor Swarm, Sunburst |

## Eternal spells
Each spell has an Eternal twin called `Eternal <Spell>`.
- **Legendary**, one per stack, and **never used up**. Some Eternals have a higher level than their ammo spell.
- **Five perks.** Four stat bonuses come first. The fifth is the **signature perk** listed for each spell below.
- **Individual upgrades.** Some increase the main hit. Others add control, extra projectiles or a signature effect while keeping the original hit.

## Spells
Tiers follow the game's (T1 to T7). The Eternal's signature is its fifth perk.

### Core
| Spell | Tier | What it does | Eternal's signature |
|---|---|---|---|
| Fire Breath | T5 | A held beam of fire that sets foes burning. | Wildfire: a foe you kill bursts into flame and sets those near it burning. |
| Ice Beam | T5 | A held beam of ice that slows, and freezes a foe held in it for 3 seconds. | Shatter: a foe you kill shatters, hurting and slowing those near it. |
| Meteor | T4 | A volley of molten stones breaks into cinders at the cursor and sets foes burning. | Aftershock: your hits have a 20% chance to stun for 2 seconds. |
| Drain Life | T4 | A held beam of shroud that heals you a quarter of the damage it does. | Soul Harvest: each foe you kill gives you 30 mana. |
| Blink | T3 | Move the marker while charging and release to jump up to 25 m (Eternal: 35 m). A wall or closed door in the way stops it and you keep the charge. | Slipstream: when you are hit, a 20% chance to move 30% faster for 4 seconds. |

### Evocation
| Spell | Tier | What it does | Eternal's signature |
|---|---|---|---|
| Ray of Frost | T1 | A fast ray of cold that hurts and chills. | Deep Freeze: foes it hits take more ice damage for 4 seconds. |
| Thunderclap | T2 | A crack of thunder that hits everything close and shoves it back. | Static Charge: each foe hit has a 1 in 4 chance to give you 25 mana back. |
| Frost Shard | T2 | A shard of ice that bursts where it lands. | Splinters: a 35% chance to throw ice splinters at foes nearby. |
| Drenching Orb | T2 | An orb of water that bursts where it lands; foes in the splash lose 25% lightning resistance for 10 seconds. | Deep Soak: they are drenched too, 15% more. |
| Burning Hands | T2 | A fan of flame that sets foes alight. | Spreading Fire: a kill sets foes within 4 m alight. |
| Thunderwave | T2 | A wave of thunder that throws everything near you back. | Ringing Ears: everything it hits is stunned for 1 second. |
| Faerie Fire | T2 | Lights up a wide patch of ground; foes in it take more damage. | Exposed: whoever hits you is lit up and takes more damage. |
| Shatter | T3 | A burst of sound at the cursor hits hard and staggers foes. | Crack: foes it hits take more physical damage for 6 seconds. |
| Lightning Bolt | T4 | A bolt along a line, through up to eight foes. | Fork: a 35% chance to fork to foes near each one it hits. |
| Ice Storm | T4 | A burst of ice at the cursor, then four seconds of wind-driven hail. | Flash Freeze: the first burst freezes foes for 1.5 seconds. |
| Cone of Cold | T5 | A blast of cold in front of you that hurts, slows and may freeze. | Shatter: frozen foes may shatter and hurt those near them. |
| Prismatic Spray | T6 | A fan of colours; each foe is struck by a random element. | Second Colour: every foe is also struck by lightning and slowed. |
| Sunburst | T7 | Sunlight pours from you for 15 seconds and burns foes within 8 m; the first flash stuns them. | Healing Light: each foe in the light heals you 3 health a second. |

### Greater Evocation
| Spell | Tier | What it does | Eternal's signature |
|---|---|---|---|
| Magic Missile | T1 | Hold to loose a stream of shroud darts that lock on to the enemy you aim at. | Twin Darts: two darts each time. |
| Frost Darts | T2 | Magic Missile's homing stream in frost: each dart slows the foe by half. | Frostbite: a 10% chance to freeze the foe for 1 second. |
| Fire Darts | T2 | Magic Missile's homing stream in fire: each dart sets the foe burning. | Flare: a 15% chance to burst and set foes within 2.5 m burning. |
| Shocking Darts | T3 | Magic Missile's homing stream in lightning: shocked foes move slower and take more lightning damage. | Chain Spark: a 20% chance to shock every foe within 4 m. |
| Venom Darts | T3 | Magic Missile's homing stream in poison: foes are poisoned for 5 seconds after the last dart. | Contagion: a kill spreads the venom to foes within 4 m. |
| Eldritch Blast | T2 | A shroud bolt that shoves what it hits. | Twin Bolt: two bolts, not one. |
| Scorching Ray | T3 | Three rays of fire that fan out and set foes burning. | Fanned Rays: five rays, not three. |
| Moonbeam | T3 | A column of light where you aim that burns foes in it for 10 seconds. | Dazzling Moonlight: foes in it move 35% slower. |
| Flaming Sphere | T3 | An orb of fire where you aim that rolls after the nearest foe. | Clinging Flame: foes it touches keep burning for 6 seconds. |
| Call Lightning | T5 | A 12-second storm where you aim; every 1.5 seconds a bolt from the sky strikes a foe under it and stuns the foes beside it. | Forked Strike: each bolt forks to a second foe. |
| Wall of Fire | T5 | A 15 m wall of fire across the ground where you aim, for 15 seconds. | Roaring Wall: foes keep burning after they leave it. |
| Meteor Swarm | T7 | Four meteors fall where you aim and around it. | Fifth Meteor: five meteors, not four. |

### Conjuration
| Spell | Tier | What it does | Eternal's signature |
|---|---|---|---|
| Goodberry | T1 | Ten berries that feed and heal. | Wild Bounty: heals you receive are 25% stronger. |
| Web | T3 | Sticky strands where you aim slow foes by 70%. | Sticky Hide: whoever hits you is slowed. |
| Spike Growth | T3 | Thorns where you aim hurt and slow foes. | Thornmail: whoever hits you takes pierce damage and is slowed. |
| Stinking Cloud | T4 | A foul cloud at the cursor poisons and staggers foes. | Foul Breath: whoever hits you is poisoned and slowed. |
| Spiritual Weapon | T4 | A spirit blade ahead shoots lightning at foes for 30 seconds. | Guardian Spirit: you heal 6 health each time you are hit. |
| Word of Recall | T4 | After 5 seconds, you are carried home to where you respawn. | Traveller's Stride: you move 10% faster. |

### Greater Conjuration
| Spell | Tier | What it does | Eternal's signature |
|---|---|---|---|
| Shape Earth | T1 | Digs a 1 m ball of soft ground where you aim. | Stone Skin: +20 physical armor. |
| Conjure Animals | T5 | Two wolves fight for you for 60 seconds. | Pack Tactics: whoever hits you is marked and takes more damage. |
| Cloudkill | T5 | A wide cloud of poison rolls forward for 18 seconds. | Miasma: whoever hits you is poisoned and slowed. |
| Blade Barrier | T6 | A ring of whirling swords circles you for 15 seconds, cutting foes the blades pass through. | Razor Ward: whoever hits you bleeds for 5 seconds. |
| Dimension Door | T6 | After a long cast, jump to the ground you aim at, up to 120 m away, leaving a glowing door at both ends for 20 seconds that anyone can walk through. A wall or closed door in the way stops it and you keep the charge. | Slipstream: the cast takes 35% less time. |
| Earthquake | T7 | The ground shakes where you aim, knocking foes down and opening a crater. | Tremor: a foe the first shock kills sends out a tremor. |

### Abjuration
| Spell | Tier | What it does | Eternal's signature |
|---|---|---|---|
| Mage Armor | T1 | +15 physical and magical armor for 10 minutes. | Bulwark: a shield that soaks the first 50 damage. |
| Elemental Ward | T2 | Half damage from fire, ice, lightning and poison for 6 seconds. | Siphon: a shield that soaks elemental damage and heals you a little. |
| Lesser Restoration | T3 | Cleanses poison, burning, frost and bleeding from your side within 8 m. | Purity: those it reaches resist fire, ice and poison for 5 seconds. |
| Spirit Guardians | T5 | Spirits around you hurt and slow foes within 6.5 m for 30 seconds; your side there takes 10% less damage. | Grace: the spirits also heal your side. |
| Warding Circle | T5 | A wide circle where you aim; for 16 seconds, every 2 seconds, you and your allies inside get a shield that soaks 80 damage, explosions too. | Hallowed Ground: each pulse also cleanses burning, poison and frost. |
| Greater Invisibility | T6 | For 6 seconds foes lose track of you and can't hurt you. | Ambush: your first hit in the next 6 seconds is a critical hit. |

### Greater Abjuration
| Spell | Tier | What it does | Eternal's signature |
|---|---|---|---|
| False Life | T2 | Soaks the next 30 damage you take. | Vital Surge: +40 max health. |
| Armor of Agathys | T3 | A frost shell soaks 40 damage and hurts whoever hits you. | Hoarfrost: whoever hits you takes ice damage and is slowed, shell or not. |

### Healing
| Spell | Tier | What it does | Eternal's signature |
|---|---|---|---|
| Healing Word | T2 | Heals the ally you face for 60, or you. | Safeguard: also a shield that soaks 40 damage. |
| Bless | T2 | Your side within 10 m deals more and takes less damage for a minute. | Fortune: 5% more critical chance too. |
| Healing Grove | T4 | A wide glade grows where you aim and heals allies inside for 12 seconds, more with your Intelligence. | Balm: it also stops bleeding. |
| Resurrection | T4 | Raises the nearest downed ally within 30 m at half health; they take half damage for 6 seconds. Nobody to raise: the charge comes back. | Mass Revival: raises every downed ally in reach. |
| Mass Healing Word | T5 | Heals your side within 15 m for 90 each. | Quickening: everyone it reaches runs 40% faster for 3 seconds. |
| Mass Cure Wounds | T6 | Heals your side within 10 m for 180 each and stops bleeding. | Purge: also cleanses poison and burning. |

### Martial
| Spell | Tier | What it does | Eternal's signature |
|---|---|---|---|
| Hunter's Mark | T2 | Marks a foe: it takes 20% more damage, and a marked kill gives mana. | Quarry: a marked kill gives stamina too. |
| Searing Strike | T3 | For 12 seconds every hit adds fire and sets the target burning. | Spreading Flame: foes near the target burn too. |
| Thunder Strike | T3 | For 12 seconds every hit adds lightning and pushes the target back. | Arc: lightning hits every foe within 5 m. |

### Necromancy
| Spell | Tier | What it does | Eternal's signature |
|---|---|---|---|
| Chill Touch | T1 | A shroud hand; heals on the target do half for 6 seconds. | Life Taken: a kill heals you 30. |
| Heat Metal | T3 | Sets the target burning hard for 10 seconds. | Spreading Heat: the heat jumps to foes near it. |
| Void Hunger | T5 | A patch of darkness where you aim hurts and slows foes for 10 seconds. | Feast: a kill gives you 40 mana. |
| Disintegrate | T6 | A ray that does huge shroud damage and digs a small hole in soft ground. | Reclaimed: a kill gives you 108 mana. |
| Circle of Death | T7 | A wave of death around you that spares your friends. | Last Breath: a kill sends out a second wave. |

### Transmutation
| Spell | Tier | What it does | Eternal's signature |
|---|---|---|---|
| Light | T1 | A light follows over your shoulder for 10 minutes. | Radiance: 15% more damage to the Fell. |
| Longstrider | T1 | You move 15% faster for 10 minutes. | Easy Breath: sprinting costs 25% less stamina. |
| Feather Fall | T1 | You and friends near you take no fall damage for a minute. | Light Step: climbing costs 25% less stamina. |
| Thorn Lash | T1 | A whip of thorns that hurts and pulls the target to you. | Barbed Hide: whoever hits you is rooted for 1 second. |
| Gust of Wind | T3 | A gust that knocks foes back, no damage. | Gale Ward: whoever hits you is blown back. |
| Slow | T4 | Foes in the targeted area move 50% slower. | Borrowed Time: your spells charge 15% faster. |
| Haste | T4 | You move, swing and shoot 30% faster for 30 seconds, then tire. | Quick Feet: you sprint 15% faster. |
| Hold Person | T4 | Chains shoot out of the ground and pin the target for 4 seconds. | Numbing Touch: 1 hit in 5 you take holds the attacker. |
| Fly | T6 | You fly for 30 seconds, on servers that allow flying. | Wind Rider: gliding costs 30% less stamina. |

Most signature perks work while the Eternal is your selected spell, as the game's own spell perks do.

## Orbital Strike

**Use a disposable world.** This spell has bright flashes and removes terrain. It can leave a crater 40 m across
and 10 m deep. Ground follows the world's usual save and reset rules.

With creative mode enabled (`/creative on` for admins), type `/orbital` with a free backpack slot. Equip a staff
and select Orbital Strike. Look at open ground up to 400 m away and cast: there is no ring on the ground, the strike
lands where your crosshair points. Aimed at a steep slope or a
cliff, it lands on top of it. Far ground can take a moment to load before the strike starts. For a wide view
of the whole beam, cast from 60 m away or more. The spell needs world-edit permission and clear ground away from bases and protected areas.

The day goes dark and a black star opens 110 m up, drawing light out of the ground. Your view leaves your body and
climbs above it. At 2.5 seconds the lance comes down, sears a 6 m radius and leaves six rings hanging in the air. At
3.9 seconds everything goes quiet. Then the star falls through the rings with your view right behind it, and lands at
5.8 seconds. You are back in your body for the flash, and the wall of dust reaches you a moment later. Watch for the
last rocks landing around the crater while the cloud climbs and dry lightning crawls over it.

From further out than 100 m you get the same show, except that the dust stops short of you and only its thunder arrives.

Players near the strike keep their own view. They see the sky go dark, the flash and the dust front, weaker with
distance and gone at about 250 m. Two settings in `more-spells-client.json` (or Kiln's settings) are each player's own:
`cameraRush` turns off the flight and every shake, `screenFlashes` turns off the full-screen flashes. Both hold for the
short kick and breath of colour of the other strong spells too.

The strike hits enemies within 35 m and cuts the full bowl into the terrain. Only one strike runs at a time, with 16 seconds between launches
across the world. There is no loot drop, recipe or separate Eternal version. Switching creative mode off disables
the spell even if you still have the item.

## Known limits
- **Fly** lasts 30 seconds. If you already have a `rules.json`, set `"allowCharacterFlight": true` there to enable it.
  Set it to `false` to disable character flight for the host and all players. If Kiln cannot use the upright idle
  on either side, the game uses the dive pose. Aim and casting animations take priority.
- **Blink and Dimension Door** can fail at closed doors, steep walls and ledges without safe footing.
- **Stuns on players are roots.** A "stun" or "hold" stops a creature completely; a player can still act but can't move.
- **No charge-up spells.** Holding a cast longer does not make it stronger, so Delayed Blast Fireball is not built.
- **No invisibility fade.** Greater Invisibility hides you from foes, but you don't look see-through.
- **Shape Earth only digs.** It can't raise ground.
- **An area hurts a limited number of things.** One hit reaches the 64 nearest (Orbital Strike's blast 160), and each bolt of Call Lightning
  strikes one. What you put into an area while it stands stays whole.

## Credits
Some spell names and ideas are adapted from the System Reference Document 5.1 by Wizards of the Coast LLC, available at
https://dnd.wizards.com/resources/systems-reference-document, licensed under CC-BY-4.0
(https://creativecommons.org/licenses/by/4.0/legalcode).

Orbital Strike's sounds are made from recordings of real things, all in the public domain:

- **NASA**: [Artemis II launch, pad camera site 2](https://images.nasa.gov/details/KSC-20260401-AU-LMM01-0001-Artemis_II_Live_Launch_Coverage_Pad_CS2); [Artemis II launch, South Beach](https://images.nasa.gov/details/KSC-20260401-AU-LMM01-0001-Artemis_II_Live_Launch_Coverage_South_Beach); [SpaceX Crew-13 launch, pad UCS-3 microphone](https://images.nasa.gov/details/KSC-20261001-AU-LMM01-0001-SpaceX_Crew_13_Live_Launch_Coverage_Pad_UCS3_Landing-M26153); [Falcon Heavy launch of the Roman Space Telescope: causeway and Landing Zone 2](https://images.nasa.gov/details/KSC-20260830-AU-RTD01-0001-Roman_Space_Telescope_Live_Launch_Coverage_CH1_Causeway_CH2_Landing_Zone_2-M26246); [NASA Marshall implodes historic test stands (video with sound)](https://images.nasa.gov/details/MSFC_Demolition_T_Stand_Dynamic_Test_Stand_Broll_wsound).
- **National Park Service**: [Dragon's Mouth Spring](https://www.nps.gov/yell/learn/photosmultimedia/sounds-dragonsmouth.htm) (David Restivo, 2013); [Hurricane Vent, binaural](https://www.nps.gov/yell/learn/photosmultimedia/sounds-hurricanevent.htm) (Peter Comley, 2015); [Maple Fire, 1](https://www.nps.gov/yell/learn/photosmultimedia/sounds-fire.htm) (Jennifer Jerrett, 2016); [Maple Fire, 2](https://www.nps.gov/yell/learn/photosmultimedia/sounds-fire.htm) (Jennifer Jerrett, 2016).
- **PDSounds.org**, through Wikimedia Commons: [Storm, Thunderbolts](https://commons.wikimedia.org/wiki/File:Storm_thunderbolts.ogg) (stephan); [Thunderstorm after hot Summer Day, 02 of 04](https://commons.wikimedia.org/wiki/File:Thunderstorm_after_hot_summer_day_17_minutes_02_of_04.ogg) (stephan); [Thunderstorm after hot Summer Day, 03 of 04](https://commons.wikimedia.org/wiki/File:Thunderstorm_after_hot_summer_day_17_minutes_03_of_04.ogg) (stephan); [Grinding and tapping Rocks](https://commons.wikimedia.org/wiki/File:Grinding_and_tapping_ro.ogg) (stilgar).

NASA and the National Park Service do not endorse this mod.
