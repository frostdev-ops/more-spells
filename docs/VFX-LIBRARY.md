# The library of looks

A small set of excellent parts, built once. A spell is a short **recipe** that picks parts and tweaks them. Nobody draws a new
effect for a spell, except the few things that make it that spell (the "its own" column below).

Status: design and first build on `vfx/library`. **No shipped spell uses it yet.** The numbers in here (sprites, brightness) are
from the previewer, not the game.

## Four layers

| Layer | Where | Rule |
|---|---|---|
| Materials | `vfx/kit-*.png`, baked by `tools/kit-*.py` | Neutral white and grey, so one picture serves every tint. Fire comes twice: in its real colours, and in grey |
| Motions | `shaders/kit.hlsl`, one module, a mode each | A particle's place is a function of its number and its age. Nothing drifts, nothing has to be sent |
| Pieces | `blocks/kit.json` and `blocks/kit-more.json`, `-force`, `-fire`, `-control`, one VFX each | Kiln's five factors tweak them per play: `color`, `size`, `speed`, `brightness`, `count`. `size` scales the whole piece |
| Recipes | `looks/recipes.json` | Data. Take a piece that exists before you build one. A piece may serve a single spell if nothing else can show it; `tools/looks.py` notes such pieces |

**Why the colour works.** A tint multiplies, and one colour times a picture stays one colour. Real fire doesn't: it is yellow-white where one looks
through much of it, orange, then dark red where it is thin or nearly out, with soot in the gaps. So fire is two pictures with the same shapes. The **real** one has
these colours in it and is drawn when the tint is warm (red over green over blue); the tint then only shifts it, so ember, fire and holy gold still differ. Its **pale** twin
is the same brightness in grey and takes any other tint. A block carries both layers and the shader kills one of them at birth. What isn't fire is white or grey;
smoke and dust take a fifth of the tint.

**One big picture, not a heap of small ones.** A ball of fire is one picture of a real one (64 moments of a simulated gas), with a few small copies thrown out of it,
sparks and smoke. Many small balls look like popcorn whatever one does to them. Dust is the same: three flat pictures of a blow seen from above lie on the ground
and grow with the front, and low streaks stand on it, dragged outwards.

**Three kinds of sprite.** Most particles face the eye. What moves fast is stretched along its way. And what is drawn as a whole, a beam,
a bolt, a ring, a sign, a mark on the ground, is one **flat picture that lies still in the world** (`"mesh": "quad-xz"`). Lines made of many stretched
sprites looked right from the side and broke into sticks for the one who casts, who looks along the line. A flat picture holds from every side and
costs one sprite. A line is three such pictures, a third of a turn apart, so one of them always faces you.

**On the ground.** Kiln has no decals and nothing tells a block how the ground slopes. A flat picture lies 0.11 m above the effect's place, in the effect's own
rotation: on level ground it looks painted on, and a slope of about 5 degrees starts to swallow its rim. A caller that knows the slope should pass
it as the rotation. Every flat mark has something with height on it (needles, dust, bubbles, embers), so the place still reads where the picture is cut.

## Materials

| New | What | Existing, reused |
|---|---|---|
| `fireball`, `fireball-pale` | A ball of fire: opens, tears, goes black from the rim, dissolves. Real gas, 64 pictures of 256 pixels | `orbital-smoke` |
| `fire`, `fire-pale` | A standing fire whose tongues tear off, looping. Real gas, 64 of 256 | `orbital-impact-billow` (soft dust) |
| `dust-1`, `dust-2`, `dust-3` | Three moments of a blow on dusty ground, from above. Flat | |
| `dust-right`, `dust-left` | Dust dragged over the ground, from the side, 64 of 256 x 128 | |
| `clod` | A tumbling lump of earth | |
| `kick` | Earth thrown up by a blow, from the side: jets, gaps, thin veils. 64 pictures of 256 pixels | |
| `flame`, `burst` | A tongue of black fire; a small ball of gas. Older, for the shroud pieces only | |
| `wisp` | A thread of smoke that curls and thins | `orbital-cloud`, `orbital-corona`, `orbital-void` |
| `spray` | Water struck in the air, from fifty thousand drops with the light from above: threads leave, tear into drops, slow down and fall. 64 pictures of 256 | `orbital-stroke` (drawn lines) |
| `gust` | Fine dust in a gust, streaming up the picture, looping: for sprites stretched along their way. 8 columns, 4 rows | |
| `drop` | A wobbling ball of liquid | `orbital-shale` |
| `crystal` | A tumbling splinter of ice or glass | `glow`, `sparkle` |
| `sun` | A ball with a boiling crust | |
| `fork` | Sixteen different forks of lightning | |
| `shell` | A shield that lights up from where it was struck | |
| `leaf`, `spike`, `ribbon` | A tumbling leaf, a thorn or icicle, a streaked band | |
| `flare` | Light that breaks out of a point: a hot heart and hundreds of hair-fine rays of uneven length. Two of them turning against each other shimmer | |
| `veil` (`kit-more-veil`) | Four soft curtains of light, brighter in the middle, without an edge: many faint ones make a shaft | |
| `beam`, `ray`, `bolt` | An even beam from end to end; a thread of heat in eight moments, from the flare until it falls to pieces; eight whole bolts of lightning. Flat | |
| `ring`, `sigil`, `star`, `swirl` | The front of a wave from above; the outer and inner half of a sign; a ring of wind that turns for ever. Flat | |
| `cracks`, `heat`, `ash`, `embers`, `rime`, `pool`, `gleam` | Torn ground and what glows deep in it, burnt ground and the coals in it, a crust of frost, a puddle and the light that plays on it. Flat | |

`glow` and `sparkle` have no alpha channel: use them with `"blend": "additive"` only.

## Motions

Twenty-two: `gather` drawn into the hand · `burst` thrown, falls, stops at the ground · `trail` left behind by something that flies, straight or
braided · `orbit` · `beam` strands along a line · `sheet` a flat picture along a whole line, a new one with every strike · `cone` · `front` a ring
that runs out along the ground · `tail` a chain that hangs behind a flight · `patch` a crowd that wakes as the front passes · `fall` rain, hail, ash ·
`rise` · `stroke` circles drawn by hand · `billow` a slow volume · `arms` clouds wound around a point · `stream` motes that travel from one to
another · `slash` · `hold` stays with what carries it, also a flat picture that opens · `rays` needles that shoot out and stand ·
`low` dust that stands on the ground and is dragged outwards · `shed` torn off a flight and left on its way ·
`crown` flames that stand up behind a round body, never in front of it (for an eye that looks down, however little; from exactly level they don't show)

What the eight constants of each mean is written beside it in `shaders/kit.hlsl`. Seven things to know before you write a piece:

- **Tails take their direction from the flight's own movement**, not from the effect's rotation, which nobody has checked for projectiles.
  They hang on the flight like a towed rope, so they bend with its way. A body of fire is `shed` instead: many round,
  ragged flames that stay on the way and shorten by themselves when it leads away from the eye. Never align those: where the way leads straight off,
  the smallest bend throws a long flame to the other side, and from the one angle a hook gets it can't tell that from a view from the side. The motion
  test measures the whole burning shape from the caster's place, picture by picture.
  A `tail` can also be a stiff body (its sixth constant 2): round sprites close behind each other that make a splinter with a point at both ends, whole from the first
  moment, right from everywhere. One long sprite along the flight isn't: it shows its full length even when it points at the eye.
  Give a `tail` one fixed `lifetime` and a `rate` of about 60: one puff per tick is what makes it even.
- **Stretched sprites are drawn as if the eye were endlessly far away.** Kiln turns a sprite with `"align": "velocity"` towards its way but gives it no
  perspective and its full length, even when it points at the eye. `seen()` in the shader puts that right for lines that are drawn. A hook can't ask
  where the camera is, so it assumes one: it looks down 22 degrees (8 for what flies or goes round a body) from about 6 m, more for what is large. From above or
  below it is off. That is why whole lines are flat pictures.
- **A flat picture can't be turned about its own upright axis.** Its rotation is the effect's, times `roll` about the way ahead. `roll` tilts it; a
  random turn each time has to come from the caller. Whether the game draws its back is not known yet, so nothing depends on it: of the three sheets
  of a line one always shows its front, and marks on the ground are only seen from above.
- **Two sprites on the very same spot have no fixed order**, in the game as in the previewer. Put the one that must be in front a little higher,
  which is nearer to an eye that looks down: a black disc stands 2 to 6 cm above its corona.
- **Flipbooks start at their first picture.** The flag `+0.125` starts them anywhere, which a crowd of flames needs. Then `size`, `alpha`
  and `color` are plain numbers and the fade comes from the shader.
- **Fire is a pair of layers**: `+0.0625` on the one with the real colours, then the same layer with the `-pale` picture and `+0.03125`. The motion test checks that they match.
  Fire that thins out has to cool, or it turns into pale petals: a `color` list through orange to dark red, and as many greys for its twin.
- **Smoke, dust, breath and frost are `"lit": true`**, or they glow at night.
- **What only glows shares its light between colour and `alpha`** (`shine()` in `tools/kit-art.py`). White with the glow in `alpha` alone has 255 even steps; times an
  `intensity` of 10 the first of them draws lines round the glow at night. Both at the square root of it give the same light and fine steps in the dark. Not for a
  picture that some layer uses with `"blend": "alpha"`.
- **The `light` of a piece that loops needs a `fadeOut`**: it counts from the stop. Without it the ground goes dark from one picture to the next.

## Pieces

Metres at `size` 1.

| Family | Pieces |
|---|---|
| Casts, in the hand, 0.5 to 0.9 s | `cast-ember` sparks drawn in, then a lick of flame · `cast-frost` needles grow, breath falls · `cast-spark` arcs crawl over the fist · `cast-veil` black fire and smoke · `cast-leaf` leaves unroll in a spiral · `cast-dawn` rays open · `cast-rune` a sign drawn in the air · `cast-dew` drops hang and join · `cast-gale` torn bands of dust whirl round the arm |
| Flights, body, trail and light | `bolt-flame` a ball that sheds flames and lets them burn out on its way · `bolt-frost` · `bolt-spark` jumps · `bolt-star` two threads of light wound round its way · `bolt-shard` a long splinter, point first, that turns slowly |
| Hits, about 1.5 m | `hit-flame` · `hit-frost` · `hit-spark` · `hit-shroud` falls in, then smokes · `hit-star` · `hit-grit` |
| Blasts, about 4 m | `blast-fire` · `blast-frost` · `blast-thunder` streaks of light race out and drag the dust off the ground, nothing in the middle |
| Along the ground | `wave-dust` 14 m · `wave-light` 10 m |
| Beams and cones | `beam-ray` a white-hot thread that throws licks and sparks, then breaks into pieces · `beam-lattice` ice stays in the beam's place and falls · `beam-bolt` leaves its channel glowing, then a little smoke · `beam-thread` one line of light flies over and is drawn in · `cone-flame` 8 m · `cone-breath` 10 m |
| Skies and columns | `sky-storm` a thunderhead turns, 30 m wide · `sky-rain` · `column-light` soft veils of light come down and turn past each other |
| Left on the ground, 6 to 10 s | `ground-scorch` · `ground-frost` · `ground-spikes` · `ground-pool` a dark puddle, drops leave rings of light · `ground-crack` · `ground-bloom` stalks come up in a breath of light and open points of light · `ground-thorns` |
| Places | `sigil` 5 m · `volume-flame` · `volume-void` |
| On somebody | `aura-motes` · `aura-flame` · `aura-spark` · `aura-wind` bands of dust and bright threads run round · `aura-veil` · `aura-drip` runs down in threads, splashes at the feet · `heal-bloom` · `mark` |
| Things | `orb-sun` · `lamp` a small steady light · `slash` an arc that hangs in the air |

## More pieces

`blocks/kit-more.json` (motions `shaders/kit-more.hlsl`, pictures `vfx/kit-more-*.png`) holds what the first set can't show: things with a shape of their own. They are played like all the others,
with the same five factors. A piece here may serve a single spell. How each is filmed stands in `looks/pieces-more.json`, which always names exactly the same pieces.

| Piece | What | Lasts |
|---|---|---|
| `beam-hold` | A beam that is held: it streams, loose strands wind about it, mist sinks from it, it is thrown back at the end | until stopped, then 0.3 s |
| `beam-shaft` | Soft light as through coloured glass, 1.6 m wide at the end | 0.9 s |
| `beam-vine` | A thorny vine is thrown, cracks, stands taut, sags and breaks | 1.5 s |
| `sky-hail` | Hail driven by the wind, 6 m round, two gusts. With a tint of fire: cinders | 4 s |
| `ground-smoke` | Smoke stands up where something hot was | 4 s |
| `ground-web` | A web of 4 m radius with a second one over it, spun from the middle, goes from its edge | 12 s |
| `ground-dial` | A clock face of 5 m radius whose hands tick later and later. **Play it with `pitch=-90`** | 4 s |
| `bind-chain` | One chain snaps shut round a body. Three with other `yaw` and `pitch`, 200 ms apart, cross | until stopped, then 0.9 s |
| `cast-berries` | Berries and leaves in the palm, in their own colours | 1.3 s |
| `aura-feathers` | Slender feathers rock as they sink | until stopped, then up to 4 s |
| `aura-guardians` | Three hooded guardians of light walk round somebody at 4.5 m, 9 s a round | until stopped, then up to 3.5 s |
| `ring-swords` | Two rings of swords against each other, at chest and head height, 2.05 and 1.45 m; they come and go one after the other; faint behind the one who wears them, where the player's eye is | until stopped, then 1.1 s |
| `spirit-blade` | A spirit's sword, 2.1 m, stands point down in the air, sways 50 degrees to either side in 9 s and bobs; a ring of signs and motes under it, a soft light. Its middle is where it is played, the ground 1.5 m below. `speed` 1, 2, 3 | until stopped, then 1.1 s |
| `shell-plates` | Splinters of light close round a body and go one after another | 1.5 s |
| `hit-grasp` | A hand of bones closes | 1 s |

**Spare pieces.** `beam-draw`, `column-shaft`, `ground-rim`, `aura-silk`, `bolt-drop`, `bolt-shroud`, `hit-splash`, `beam-stream`, `volume-gas`, `shell-ward`: no spell uses them, so they are neither cooked nor packed. They wait in `looks/spare/` (`kit-spare.json`, how each is filmed
in `pieces-spare.json`, a picture of their own in `vfx/`) for the public effects library; their motions stay in the shaders, and the motion tests still play them.

What to know before changing one:

- **What is held has to be able to end.** Stopping an effect stops births, not what is already born. So such a layer lives a little longer than the time between two births, and two that follow each
  other are the same picture in the same place: `even()` makes them cover each other so that nothing is seen of it. Something that goes round is reborn after the time in which each has come to the place of
  the next one (`tests/kit_more_motion.py` checks it), and with `"loop": true`, never with `"rate"`: a sprite born in between would stand between two places.
- **`speed` and loops.** Kiln shortens a sprite's life by `speed`, but not the time until the next burst. What hands over in a loop (`loops()` in the shader) therefore keeps its life and only moves
  faster. What goes round can't take every speed, or it would be reborn between two places: `aura-guardians` 1, 2, 3, `ring-swords` in thirds and halves; anything else is rounded. Pieces that are
  born with a `"rate"` get denser when they are slower and thinner when they are faster: give `count` the same number as `speed`.
- **Places.** A particle has a random number but no number in a row. A chain, a vine or a ring of swords therefore has *places*, about five times as many sprites as places, and everything about a sprite
  comes from its place: several in one place are one and the same picture. That works for solid things (`"blend": "alpha"`), not for light, which would add up.
- **A line that runs away from the eye** is made of flat pictures along it (`"mesh": "quad-xz"`), whole or in short pieces, never of stretched sprites: those break into sticks for the one who casts.
- **One picture of a flipbook** is held with `"fps": 0.01`; the last constant says how many there are to choose from, or, below 0, which one. `size`, `alpha` and `color` have to be plain numbers then.
- **No loops of more than four rounds** in the shader: Kiln cuts them off there, silently.
- The solid things (berry, link, hand, feather, guardian, sword) are modelled and rendered by `tools/kit-more-models.py` (Blender) and laid out by `tools/kit-more-sheets.py`; the rest is painted by
  `tools/kit-more.py`.

## A recipe

```json
"call-lightning": { "class": "event", "tint": "spark",
  "cast":  ["cast-spark"],
  "place": ["sky-storm", "sky-rain tint=water"],
  "land":  ["beam-bolt pitch=90 long=22", "hit-spark size=2.4", "blast-thunder at=30", "wave-dust size=0.5 at=60", "ground-scorch size=0.9"] }
```

A line is a piece and what this spell changes: `size`, `speed`, `brightness`, `count` (factors), `tint` (a name from `tints`, or a
colour), `up`, `ahead` and `side` (metres; `side` is to the right of the way the spell looks and doesn't turn the piece), `yaw` and `pitch` (degrees; 90 stands a line upright), `long` (metres of a line), `at` (milliseconds after the moment), `every` (milliseconds: played again and
again while the spell is held or its place lasts), `for` (milliseconds: then a piece that loops, an aura or a mark, makes nothing new and fades). `nth` (only this one of several blows,
the first is 1; after the highest number a moment names they start again from the first: Meteor Swarm's four falls). A spell's `"blow"` is when what its class
gives (kick, breath of colour) comes, milliseconds after the release: Resurrection's at 1900. What stands on the ground (`ground-`, `blast-`, `wave-`) is played on the ground under the place that was struck. A `count` below 0.5
leaves out every layer that is a single picture: `beam-lattice count=0.45` is the crystals without the flash and the line. The sounds of a
spell's moments are in `tools/spell-sounds.json`; `tools/spell-sounds.py` writes them where they are played.

**What starts what.** Kiln's blocks carry a look, a sound and a screen effect on any *effect*, but `cast` and `projectile` take a look only,
and nothing in a block can wait. So:

| Moment | Look | Sound | Camera and screen |
|---|---|---|---|
| `cast` | the block's `cast.vfx` | an effect in `onCast`, the moment the spell leaves the staff | the show |
| `fly` | `delivery.vfx`, one piece | a sound on the release and one on the hit; none in between (Kiln gap) | none |
| `place` | `delivery.vfx`, more in `onCast` with `"at": "aim"` | with them | the show |
| `hit`, `land` | an effect in `onHit`, `onImpact`, the area or the zone's `effects` | the same effect | the show |
| `wear` | the status's `vfx`, or the attached looks of `CharacterEffects` | the status's `onApply` | none |
| anything with `at` or `yaw`, and every `trace` | the show | the show | the show |

- **Data first.** `tools/looks-blocks.py --write` writes the data part into the blocks of the spells listed in `looks/on.json`, as
  `tools/translations.py` does with the texts. The game itself sends that part to everybody, also to players who join later. What the
  blocks can't say goes into `looks/show.json`, today's looks into `looks/today.json`, and `content/looks.json` keeps the game's Ice Bolt
  away from bolts whose flight or end has no look in their block. None of the four is edited by hand. Take a spell off the list and write
  again, and it has its old looks back; its sounds stay the new ones. On an installed copy, bring all four along.
- **The show** (`src/Show/LookShow.cs`) plays the rest: the server hears `SpellEvents.OnCast` and `OnImpact` (they only run
  there), plays late pieces from the recipe with `Beats`, and sends each player near it a note. Their own game kicks the camera and tints the
  screen through `Stagecraft`, so `cameraRush`, `screenFlashes` and the limit of three flashes a second hold for every spell. Screen effects are never
  put in the blocks: those would skip the player's settings.
- **Classes** decide how much of it a spell may use: *everyday* nothing but particles, light and sound; *strong* a kick of 5 cm and
  a breath of colour; *event* its own beats with camera and screen. The numbers are in `recipes.json` under `classes`.
- One kick at a time per player, and none for a cast that comes less than 0.7 s after the last one.

## Budgets

An everyday spell has at most 400 sprites at any moment (`tools/looks.py` checks it). All mods together have 473 effects: the
mod takes 230 while it still carries the looks of 0.3.0, half of them the library's. Its pictures take 49 MiB of the 256 MiB the
game has for the pictures of all effects, and the game's own need all of that (0.3.1 took 127 MiB, and other effects went missing): when something is
added, something should go. `tools/picture-sizes.json` says how large each picture is, `tools/shrink.py` makes it so. The sizes named above are those
the scripts paint. The grey ball of fire (`fireball-pale`) is at a quarter, since no spell tints that fire cold yet: give it 1024 when one does.

Add a piece only when two spells need it and no tint, size or mix of what is here does it.

## Working on it

| To | Run |
|---|---|
| Check the recipes and see what each piece costs | `python3 -I tools/looks.py` |
| Draw the materials again (`kit-fluid.py` needs an OpenGL 4.6 GPU) | `python3 -I tools/kit-fluid.py`, `python3 -I tools/kit-art.py` |
| Burn the fire and blow the dust again: Blender 5 without a window, processor only, 15 s to 4 min each; `fireball` 144 cells, `flame` 128, `dust` 144 | `blender -b --factory-startup -P tools/kit-gas.py -- bake fireball 144 CACHE/fireball-144`, then `... -- look fireball CACHE/fireball-144 GAS/fireball.npz` |
| Turn that into the pictures (colour, brightness, window: seconds, no simulation) | `python3 -I tools/kit-sheets.py GAS [fireball fire dust]` |
| Check every motion on the CPU | `python3 -B tests/kit_motion.py <Kiln checkout> <kiln-vfxcook> [part/parts]`, about 3 minutes in one process, `1/8` to `8/8` side by side |
| Write scores for the previewer: all pieces, the demo spells, and those as they are today | `python3 -I tools/looks.py --scores DIR` |
| Film them (`tools/vfx-preview/README.md`) | `preview.py COOKED PIECES --view piece --sky day,night --video --poster --out GALLERY/loops --then DIR/seen-*.json --view caster --video --poster --then DIR/spell-*.json DIR/today-*.json --view caster,side --video --poster`, or `on-mac.sh` with the same arguments. PIECES are the scores without a prefix; `seen-` is the same piece as its caster sees it |
| Write the gallery page | `python3 -I tools/gallery.py GALLERY` |

`looks/gallery.json` says how each piece is filmed and what it is for.

## Every spell

Made from `recipes.json` by `tools/looks.py --table --write`. Factors are left out here.

<!-- recipes -->
| Spell | Class | In the hand | On the way | At the place | On who it hits | Where it lands, stays | Worn | Its own |
|---|---|---|---|---|---|---|---|---|
| mage-armor | everyday | cast-rune |  | sigil |  |  | shell-plates ×2 |  |
| elemental-ward | everyday | cast-rune |  |  |  |  | aura-flame, cast-frost, aura-spark, aura-drip, aura-motes |  |
| lesser-restoration | everyday | cast-dawn |  | wave-light | aura-veil ×2, hit-star, aura-motes |  |  |  |
| greater-invisibility | everyday | cast-rune |  | column-light |  |  | aura-flame ×3, aura-motes |  |
| spirit-guardians | strong | cast-dawn |  | column-light, wave-light, heal-bloom |  |  | sigil, aura-guardians |  |
| warding-circle | strong | cast-rune |  | sigil ×3, wave-light, column-light ×2 | column-light |  |  |  |
| web | everyday | cast-gale |  | ground-web, ground-silk | ground-snare |  |  |  |
| spike-growth | everyday | cast-leaf |  | ground-briar | hit-grit, ground-sap |  |  |  |
| stinking-cloud | everyday | cast-veil |  | volume-creep |  |  |  |  |
| spiritual-weapon | everyday | cast-dawn |  | beam-shaft, column-light, hit-star, wave-dust, sigil |  |  | aura-motes |  |
| goodberry | everyday | cast-leaf |  |  | cast-berries |  |  |  |
| word-of-recall | everyday | cast-dawn |  | sigil ×3, column-light, hit-star |  |  | aura-motes ×3 |  |
| blink | strong |  |  |  |  |  |  | stays as it is |
| dimension-door | strong |  |  |  |  |  |  | stays as it is |
| ray-of-frost | everyday | cast-frost | bolt-shard, bolt-frost, beam-lattice |  | hit-frost, beam-lattice | ground-frost, ground-spikes |  |  |
| thunderclap | strong | cast-press |  | blast-clap |  |  |  |  |
| burning-hands | everyday | cast-ember |  | cone-flame ×3 | hit-flame | volume-flame, ground-scorch | aura-flame |  |
| thunderwave | strong | cast-press |  | wave-air | hit-grit |  |  |  |
| frost-shard | everyday | cast-frost | bolt-shard, bolt-frost |  |  | blast-frost, ground-spikes ×2, ground-frost |  |  |
| drenching-orb | everyday | cast-dew | bolt-wave |  |  | blast-water | aura-drip |  |
| faerie-fire | everyday | cast-leaf |  | ground-bloom ×5, aura-motes ×3 | hit-star, aura-motes |  | aura-motes |  |
| shatter | strong | cast-press |  | blast-glass, ground-crack |  |  |  |  |
| lightning-bolt | strong | cast-spark | bolt-spark, beam-bolt ×2 |  | hit-spark, beam-bolt ×2 | ground-scorch, ground-smoke |  |  |
| ice-storm | strong | cast-frost |  | blast-frost, ground-frost, ground-spikes ×4, sky-hail, sky-rain, cone-breath ×2 | hit-frost |  |  |  |
| cone-of-cold | strong | cast-frost |  | cone-breath, ground-frost, ground-spikes ×3 | hit-frost |  |  |  |
| prismatic-spray | strong | cast-dawn, cast-rune |  | hit-star, beam-shaft ×7, column-light ×7 | hit-star |  |  |  |
| sunburst | event | cast-dawn, aura-motes |  | hit-star, wave-light ×2, column-light, beam-shaft ×9 | hit-star, hit-flame |  | aura-motes ×2 |  |
| false-life | everyday | cast-veil |  |  | heal-bloom, hit-shroud |  | aura-veil, aura-motes |  |
| armor-of-agathys | everyday | cast-frost |  | cast-frost, ground-frost, ground-spikes | hit-frost, shell-plates, ground-spikes |  | shell-plates ×2, aura-motes |  |
| cloudkill | strong | cast-veil |  | volume-creep, volume-front |  |  |  |  |
| conjure-animals | everyday | cast-leaf |  | ground-pack, volume-mist, hit-grit |  |  |  |  |
| blade-barrier | strong | cast-rune |  | wave-dust, slash ×2 | slash ×2, hit-star |  | ring-swords |  |
| earthquake | event | hit-grit |  | hit-grit ×41, blast-dusk ×9, wave-dust ×10, ground-crack ×12 | hit-grit |  |  |  |
| shape-earth | everyday | hit-grit | beam-crumbs |  |  | ground-bite, hit-grit ×3, wave-dust |  |  |
| magic-missile | everyday |  | bolt-comet |  |  | hit-star |  |  |
| fire-darts | everyday | cast-ember | bolt-flame |  |  | hit-flame, ground-scorch |  |  |
| frost-darts | everyday | cast-frost | bolt-shard, bolt-frost |  | beam-lattice | hit-frost, blast-frost, ground-frost |  |  |
| shocking-darts | everyday | cast-spark | bolt-spark |  |  | hit-spark | aura-spark |  |
| venom-darts | everyday | cast-dew | bolt-gob |  |  | hit-gob, ground-pool | aura-drip |  |
| eldritch-blast | everyday | cast-veil | bolt-rift |  | hit-rift |  |  |  |
| scorching-ray | everyday | cast-ember | beam-ray ×3 |  | hit-flame | ground-scorch | aura-flame |  |
| moonbeam | everyday | cast-dawn |  | column-light ×3, lamp, aura-motes |  |  |  |  |
| flaming-sphere | everyday | cast-ember | orb-roll | blast-fire | hit-flame |  | aura-flame |  |
| call-lightning | event | cast-spark |  | sky-storm, sky-rain |  | beam-bolt, hit-spark, blast-thunder, wave-dust, ground-scorch |  |  |
| wall-of-fire | strong | cast-ember |  | volume-flame ×5, ground-scorch ×3 | hit-flame |  | aura-flame |  |
| meteor-swarm | event | cast-ember | bolt-meteor ×4 | sky-fire | hit-flame | blast-fire ×4, ground-scorch ×3, hit-grit, volume-flame ×3, wave-dust ×2, ground-crack ×2 |  |  |
| healing-word | everyday | cast-leaf | beam-thread |  | heal-bloom, cast-dawn |  |  |  |
| mass-healing-word | everyday | cast-dawn |  | wave-light | heal-bloom |  |  |  |
| mass-cure-wounds | everyday | cast-dawn | beam-thread | hit-star | heal-bloom, column-light |  |  |  |
| healing-grove | everyday | cast-leaf |  | ground-bloom ×7, aura-motes, lamp | heal-bloom |  |  |  |
| resurrection | strong | cast-dawn |  | sigil ×2, column-light ×3 | aura-motes, heal-bloom, hit-star |  |  |  |
| bless | everyday | cast-dawn |  | wave-light, column-light |  |  | mark, cast-dawn, aura-motes |  |
| hunters-mark | everyday | cast-rune | bolt-star |  | hit-star |  | mark |  |
| searing-strike | everyday | cast-ember |  |  | slash, hit-flame |  | aura-flame |  |
| thunder-strike | strong | cast-spark |  |  | beam-bolt ×2, hit-spark, ground-crack, ground-scorch, hit-grit, blast-thunder |  | aura-spark |  |
| chill-touch | everyday | cast-frost | bolt-hand |  | hit-chill, hit-grasp | hit-chill | aura-veil |  |
| heat-metal | everyday | cast-ember | bolt-forge |  | hit-forge |  | aura-heat |  |
| void-hunger | strong | cast-veil |  | hit-shroud ×2, volume-maw |  |  |  |  |
| disintegrate | strong | cast-veil | beam-rot |  | hit-shroud, ash-fall | ground-crack |  |  |
| circle-of-death | event | cast-veil, volume-void |  | wave-shroud, wave-dust | hit-shroud |  | aura-veil |  |
| thorn-lash | everyday | cast-leaf | beam-vine |  | slash, hit-grit, ground-thorns |  |  |  |
| gust-of-wind | strong | cast-gale |  | cone-gust | hit-grit |  |  |  |
| hold-person | everyday | cast-rune | bolt-star |  | hit-star |  | ground-tether, bind-chain |  |
| slow | everyday | cast-rune |  | ground-dial ×2, volume-lull |  |  | aura-motes |  |
| longstrider | everyday | cast-gale |  |  | wave-dust, cone-breath |  | aura-wind ×2 |  |
| feather-fall | everyday | cast-gale |  |  | cast-dawn, aura-feathers |  | aura-feathers, aura-motes |  |
| haste | everyday | cast-gale |  |  | blast-thunder, slash ×3 |  | aura-wind, slash ×2 |  |
| fly | everyday | cast-gale |  |  | wave-dust, cone-breath |  | aura-wind ×3, aura-motes |  |
| light | everyday | cast-dawn |  |  |  |  | lamp, aura-motes |  |
| fire-breath | strong | cast-ember |  | cone-flame ×2 | hit-flame | ground-scorch, volume-flame | aura-flame |  |
| ice-beam | everyday | cast-frost | beam-hold, beam-lattice |  | hit-frost, beam-lattice ×2 | ground-frost, ground-spikes, blast-frost |  |  |
| meteor | strong | cast-ember | bolt-flame, orb-sun |  |  | blast-fire, hit-grit, ground-scorch |  |  |
| drain-life | everyday | cast-veil | beam-siphon |  | hit-shroud | cast-gift |  |  |
<!-- /recipes -->
