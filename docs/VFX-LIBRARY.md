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
| Pieces | `blocks/kit.json`, one VFX each | Kiln's five factors tweak them per play: `color`, `size`, `speed`, `brightness`, `count`. `size` scales the whole piece |
| Recipes | `looks/recipes.json` | Data. A piece that only one spell can use stays out of `blocks/kit.json`; it goes into a `blocks/kit-*.json` of its own |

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
| Flights, body, trail and light | `bolt-flame` a ball that sheds flames and lets them burn out on its way · `bolt-frost` · `bolt-spark` jumps · `bolt-drop` drips · `bolt-shroud` black smoke, bright edge · `bolt-star` two threads of light wound round its way · `bolt-shard` a long splinter, point first, that turns slowly |
| Hits, about 1.5 m | `hit-flame` · `hit-frost` · `hit-spark` · `hit-splash` water bursts, tears into drops and falls · `hit-shroud` falls in, then smokes · `hit-star` · `hit-grit` |
| Blasts, about 4 m | `blast-fire` · `blast-frost` · `blast-thunder` streaks of light race out and drag the dust off the ground, nothing in the middle |
| Along the ground | `wave-dust` 14 m · `wave-light` 10 m |
| Beams and cones | `beam-ray` a white-hot thread that throws licks and sparks, then breaks into pieces · `beam-lattice` ice stays in the beam's place and falls · `beam-bolt` leaves its channel glowing, then a little smoke · `beam-stream` · `beam-thread` one line of light flies over and is drawn in · `cone-flame` 8 m · `cone-breath` 10 m |
| Skies and columns | `sky-storm` a thunderhead turns, 30 m wide · `sky-rain` · `column-light` soft veils of light come down and turn past each other |
| Left on the ground, 6 to 10 s | `ground-scorch` · `ground-frost` · `ground-spikes` · `ground-pool` a dark puddle, drops leave rings of light · `ground-crack` · `ground-bloom` stalks come up in a breath of light and open points of light · `ground-thorns` |
| Places | `sigil` 5 m · `volume-gas` · `volume-flame` · `volume-void` |
| On somebody | `aura-motes` · `aura-flame` · `aura-spark` · `aura-wind` bands of dust and bright threads run round · `aura-veil` · `aura-drip` runs down in threads, splashes at the feet · `shell-ward` · `heal-bloom` · `mark` |
| Things | `orb-sun` · `lamp` a small steady light · `slash` an arc that hangs in the air |

## A recipe

```json
"call-lightning": { "class": "event", "tint": "spark",
  "cast":  ["cast-spark"],
  "place": ["sky-storm", "sky-rain tint=water"],
  "land":  ["beam-bolt pitch=90 long=22", "hit-spark size=2.4", "blast-thunder at=30", "wave-dust size=0.5 at=60", "ground-scorch size=0.9"] }
```

A line is a piece and what this spell changes: `size`, `speed`, `brightness`, `count` (factors), `tint` (a name from `tints`, or a
colour), `up` and `ahead` (metres), `yaw` and `pitch` (degrees; 90 stands a line upright), `long` (metres of a line), `at` (milliseconds after the moment). `sounds` will name a cue per moment the same way, once
the sound library exists.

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

- **Data first.** `tools/looks.py` will write the data part into the spells' blocks, as `tools/translations.py` does with the
  texts. The game itself sends that part to everybody, also to players who join later.
- **The show** is what `src/Impacts/OrbitalShow.cs` does today, made general: the server hears `SpellEvents.OnCast` and `OnImpact` (they only run
  there), plays late pieces from the recipe with `Beats`, and sends each player near it a note. Their own game kicks the camera and tints the
  screen through `Stagecraft`, so `cameraRush`, `screenFlashes` and the limit of three flashes a second hold for every spell. Screen effects are never
  put in the blocks: those would skip the player's settings.
- **Classes** decide how much of it a spell may use: *everyday* nothing but particles, light and sound; *strong* a kick of 5 cm and
  a breath of colour; *event* its own beats with camera and screen. The numbers are in `recipes.json` under `classes`.
- One kick at a time per player, and none for a cast that comes less than 0.7 s after the last one.

## Budgets

An everyday spell has at most 400 sprites at any moment (`tools/looks.py` checks it). The library has at most 60 VFX slots: all mods
together have 473. Textures of the whole mod under 100 MB, the package under 60 MB.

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
| mage-armor | everyday | cast-rune |  |  |  |  | shell-ward |  |
| elemental-ward | everyday | cast-rune |  |  |  |  | shell-ward, aura-motes |  |
| lesser-restoration | everyday | cast-dew |  | wave-light | heal-bloom |  |  |  |
| greater-invisibility | strong | cast-veil |  |  | volume-gas |  | aura-veil |  |
| spirit-guardians | strong | cast-dawn |  | sigil, column-light |  |  | aura-motes | the guardian figures |
| warding-circle | strong | cast-rune |  | sigil ×3 |  |  | shell-ward |  |
| web | everyday | cast-veil |  |  |  |  | shell-bands | the strands, spun from the centre |
| spike-growth | everyday | cast-leaf |  | ground-thorns | hit-grit |  |  |  |
| stinking-cloud | everyday | cast-veil |  | volume-gas |  |  | aura-drip |  |
| spiritual-weapon | everyday | cast-dawn |  | column-light, hit-star |  |  |  |  |
| goodberry | everyday | cast-leaf |  | ground-bloom |  |  |  | the berries |
| word-of-recall | strong | cast-dawn |  | sigil, column-light |  |  | aura-motes |  |
| blink | strong |  |  |  |  |  |  | stays as it is |
| dimension-door | strong |  |  |  |  |  |  | stays as it is |
| ray-of-frost | everyday | cast-frost | bolt-frost, beam-lattice |  | hit-frost | ground-frost |  |  |
| thunderclap | strong | cast-gale |  | blast-thunder, wave-dust |  |  |  |  |
| burning-hands | everyday | cast-ember |  | cone-flame | hit-flame | ground-scorch |  |  |
| thunderwave | strong | cast-gale |  | cone-breath, blast-thunder, wave-dust |  |  |  |  |
| frost-shard | everyday | cast-frost | bolt-frost |  |  | blast-frost, ground-spikes, ground-frost |  |  |
| drenching-orb | everyday | cast-dew | bolt-drop |  |  | hit-splash, ground-pool | aura-drip |  |
| faerie-fire | everyday | cast-leaf |  | ground-bloom |  |  | mark, aura-motes |  |
| shatter | strong | cast-gale |  | volume-void, blast-thunder, blast-frost, ground-crack |  |  |  |  |
| lightning-bolt | strong | cast-spark | bolt-spark, beam-bolt |  | hit-spark | ground-scorch |  |  |
| ice-storm | strong | cast-frost |  | sky-storm, sky-rain |  | blast-frost, ground-spikes, ground-frost |  |  |
| cone-of-cold | strong | cast-frost |  | cone-breath, ground-spikes ×3, ground-frost | hit-frost |  |  |  |
| prismatic-spray | strong | cast-rune |  | beam-ray ×7 | hit-star |  |  |  |
| sunburst | event | cast-dawn |  | column-light, hit-star, wave-light |  |  | aura-flame |  |
| false-life | everyday | cast-veil |  |  |  |  | shell-ward |  |
| armor-of-agathys | everyday | cast-frost |  |  | hit-frost |  | shell-ward |  |
| cloudkill | strong | cast-veil |  | volume-gas, ground-pool |  |  | aura-drip |  |
| conjure-animals | everyday | cast-leaf |  | volume-gas, hit-grit |  |  |  |  |
| blade-barrier | strong | cast-rune |  |  | slash |  |  | the swords |
| earthquake | event | hit-grit |  | wave-dust ×3, ground-crack |  |  |  |  |
| shape-earth | everyday | hit-grit |  |  |  | hit-grit, ground-crack |  |  |
| magic-missile | everyday | cast-rune | bolt-star |  |  | hit-star |  |  |
| fire-darts | everyday | cast-ember | bolt-flame |  |  | hit-flame, ground-scorch |  |  |
| frost-darts | everyday | cast-frost | bolt-frost |  |  | hit-frost, ground-frost |  |  |
| shocking-darts | everyday | cast-spark | bolt-spark |  |  | hit-spark | aura-spark |  |
| venom-darts | everyday | cast-dew | bolt-drop |  |  | hit-splash, ground-pool | aura-drip |  |
| eldritch-blast | everyday | cast-veil | bolt-shroud |  | hit-shroud |  |  |  |
| scorching-ray | everyday | cast-ember | bolt-flame, beam-ray |  | hit-flame | ground-scorch |  |  |
| moonbeam | strong | cast-dawn |  | column-light, ground-bloom |  |  | aura-motes |  |
| flaming-sphere | everyday | cast-ember |  | orb-sun | hit-flame | volume-flame, ground-scorch |  |  |
| call-lightning | event | cast-spark |  | sky-storm, sky-rain |  | beam-bolt pitch=90 long=22, hit-spark, blast-thunder, wave-dust, ground-scorch |  |  |
| wall-of-fire | strong | cast-ember |  | volume-flame, ground-scorch |  |  |  |  |
| meteor-swarm | event | cast-ember | orb-sun | sky-storm |  | blast-fire, wave-dust, ground-crack, ground-scorch |  |  |
| healing-word | everyday | cast-dew | beam-stream |  | heal-bloom |  |  |  |
| mass-healing-word | everyday | cast-dew |  | wave-light | heal-bloom |  |  |  |
| mass-cure-wounds | strong | cast-dew | beam-stream | wave-light | heal-bloom |  |  |  |
| healing-grove | everyday | cast-leaf |  | ground-bloom | heal-bloom |  |  |  |
| resurrection | event | cast-dawn |  | sigil, column-light, wave-light | heal-bloom |  |  |  |
| bless | everyday | cast-dawn |  | wave-light |  |  | aura-motes, mark |  |
| hunters-mark | everyday | cast-leaf | bolt-star |  | mark |  |  |  |
| searing-strike | everyday | cast-ember |  |  | slash, hit-flame |  | aura-flame |  |
| thunder-strike | strong | cast-spark |  |  | slash, hit-spark, blast-thunder |  | aura-spark |  |
| chill-touch | everyday | cast-veil | bolt-shroud |  | hit-shroud |  | aura-veil | the closing hand |
| heat-metal | everyday | cast-ember | bolt-flame |  | hit-spark |  | aura-flame |  |
| void-hunger | strong | cast-veil |  | volume-void |  |  | aura-veil |  |
| disintegrate | strong | cast-veil | beam-ray |  | volume-void, hit-grit | ground-crack |  |  |
| circle-of-death | event | cast-veil |  | volume-void, wave-dust | hit-shroud |  |  |  |
| thorn-lash | everyday | cast-leaf | bolt-star |  | slash, ground-thorns |  | shell-bands |  |
| gust-of-wind | strong | cast-gale |  | cone-breath | hit-grit |  |  |  |
| hold-person | everyday | cast-rune | bolt-star |  | hit-star |  | shell-bands |  |
| slow | everyday | cast-rune |  | sigil |  |  | shell-bands | the clock's hands |
| longstrider | everyday | cast-gale |  |  | wave-dust |  | aura-wind |  |
| feather-fall | everyday | cast-gale |  |  |  |  | aura-wind | the feathers |
| haste | everyday | cast-gale |  |  | blast-thunder |  | aura-wind |  |
| fly | everyday | cast-gale |  |  | wave-dust |  | aura-wind |  |
| light | everyday | cast-dawn |  |  |  |  | orb-sun |  |
| fire-breath | strong | cast-ember |  | cone-flame | hit-flame | ground-scorch |  |  |
| ice-beam | everyday | cast-frost | beam-lattice |  | hit-frost | ground-frost |  |  |
| meteor | event | cast-ember | orb-sun | sky-storm |  | blast-fire, wave-dust, ground-crack, ground-scorch |  |  |
| drain-life | everyday | cast-veil | beam-stream |  | hit-shroud |  | aura-veil |  |
<!-- /recipes -->
