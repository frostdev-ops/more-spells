# More Spells • recording checklist

For mana and damage, use the [balance checks](BALANCE.md#check-the-balance-in-play) with a fixed staff and equipment.

The numbers follow the [spell book](https://frostdev.io/kiln/morespells) with all filters cleared. Either order works, including inventory order. Flash the selected spell name on screen or say it as you switch. One clear Eternal cast per spell is enough for a first pass.

Keep the health bar, status icons and the target in frame. A second before release and a few seconds after contact usually tell the story. For a lasting effect, take a few steps, turn the camera and let it fade before stacking another. A quick look at the backpack will also show whether the stray Healing Received panel is gone.

**Use a disposable world for terrain spells.** Shape Earth, Disintegrate, Earthquake and Orbital Strike can remove ground. Try heals with missing health and bring an ally if available. If a target is missing, move on. A skipped cast is easy to revisit.

## 0.3.8 checks

Cast Stinking Cloud over an empty chest and a creature. The chest should lose nothing, the creature as much as before.

## 0.3.7 checks

Hold Drain Life and Venom Darts on an empty chest, then let Cloudkill roll over it. The chest should lose nothing. Drain Life should show no red
puff in your hand and play no health orb sound there. Then on a creature: the same damage as before, and Drain Life's puff, sound and heal are
back. The log of the server (or of your own game, when you host) names the first five heals.

## 0.3.6 checks

With missing health, hold Drain Life on a bookshelf or an empty chest: you should gain none (since 0.3.7 the chest loses none either). Then on
a creature: you should heal a quarter of the harm, also from the hit that kills it. A training dummy is a thing and heals nothing.

## 0.3.5 checks

The numbers are measured on a server with lab bots. These need a person in the game. Use a world you can lose: furniture breaks.

1. **Single hits.** Cast Magic Missile, Fire Darts, Ray of Frost and Scorching Ray at a crate and at an empty chest. The numbers should no longer say
   "ineffective", and the crate should break.
2. **Areas.** Put an empty chest just inside and one just outside the ring of Spike Growth, Wall of Fire and Moonbeam. Only the inner one should lose
   health, with every tick. Do the same with Burning Hands and Cone of Cold to the side of the cone.
3. **At home.** Cast Spike Growth in a room with a basket, a banner and a filled chest. The basket and the banner should break, the chest and
   the Flame Altar stand. Try a door too. Walk through the same room with Spirit Guardians: nothing should break.
4. **Smoothness.** Cast Circle of Death in a room full of furniture. The game should not hitch.
5. **Healing.** With missing health, cast Healing Word with a weak staff and with a strong one. The difference should be the difference of the
   two staffs' damage numbers.

## 0.3.0 checks

These need Kiln 0.2.0-dev.33.23 or later on the host and on every client. The offline tests cover the numbers; these checks cover what
only the game can show.

1. **Fly.** Cast Fly, then hold jump and sneak, walking and then sprinting. Climbing and sinking should be gentle, about 3 m a second
   (7.5 sprinting). On a client with an older Kiln, Fly should still cast and fly at the old speed. The host's `kiln.log` should have
   one More Spells info line about the slower climb not being available, and no refusal.
2. **Gas clouds.**
   - Cast Stinking Cloud and Cloudkill on one ordinary foe, one large foe and a boss.
   - Each tick's poison number should be higher on the large foe than on the small one, up to the cap: 15–23 for Stinking Cloud,
     18–30 for Cloudkill, before your damage bonuses and the foe's poison resistance (test with no poison or magic bonus worn).
   - On a boss it should be lower than that cap: at most 19 and 23.
   - Both clouds should look as wide as they hit: Stinking Cloud 7 m, Cloudkill 6 m.
   - Cloudkill should roll forward slowly for 18 seconds.
3. **Spike Growth and Faerie Fire.** The thorns (5 m, 14 s) and the faerie glade (8 m) should fill their ground ring. A foe at the ring's
   edge should be hurt or marked.
4. **Healing Grove.**
   - Cast it with low Intelligence, then with high Intelligence (gear or the skill tree), on a hurt ally standing near the 8 m edge.
   - Both casts should heal 16 a second. The high-Intelligence cast should add more on top, up to 40 a second in all.
   - A healing bonus (the Healer skill, gear) comes on top of both: 15% for each level of Healer.
   - The extra heal may show no number of its own: it is a silent heal.
   - The plants should spread to the edge.
   - With a downed ally inside the grove, note whether its heal stands them up. On a server with lab bots it does not: a zone skips players at 0 health.
5. **Bless and Spirit Guardians.**
   - Take the same hit with and without Bless: about 20% less with it.
   - Cast Spirit Guardians next to an ally. Spirit Ward should show on you both while you are within 6.5 m, and the same hit should do
     about 10% less.
   - Foes at 6 m should be hurt and slowed.
   - The Eternal's Grace should still heal.
6. **Call Lightning.**
   - Cast it into a group. Bolts should come every 1.5 seconds for 12 seconds (seven bolts).
   - Each bolt should stun the struck foe and anyone within 2.5 m for about a second.
   - A boss should not be stunned. A foe struck again within 6 seconds should be stunned for less.
   - Watch whether the tooltip's radius row shows the storm's 5 m or the stun's 2.5 m.
7. **Searing Strike and Thunder Strike.**
   - The cast should be quick, half a second.
   - For 12 seconds, every melee and ranged hit should add fire (and restart the burn) or lightning (and a small push).
   - Spells should not trigger it.
   - The flames or sparks around you should stay for the whole 12 seconds.
   - With the Eternals' enhancements, each hit should spread the burn within 3 m or arc 8 lightning within 5 m.
   - With a fast weapon on Thunder Strike, a foe should still get attacks in: the flinch on every hit shouldn't hold it for the whole 12 s.
8. **Sunburst.**
   - Cast it among foes. The flash should stun every foe within 8 m once.
   - For 15 seconds the caster should glow gold-white each second, and foes within 8 m should take 35 fire a second. Walking should
     carry the burning circle with you.
   - A recast should restart the aura, not stack a second one.
   - With Healing Light unlocked on the Eternal, health should rise each second by 3 for each foe in the light.
   - The burns should not make foes flinch, so they keep attacking.
   - Go down with the Eternal's sunlight on and foes beside you. The light should go out, and Healing Light should not stand you up.
9. **Wall of Fire.**
   - Aim at ground 10–30 m away, first on flat ground and then across a slope or a ditch.
   - The wall should stand across your view, 15 m from side to side, level even when you aim up or down. Its fire should sit on the
     ground along the slope.
   - The ground ring should span the wall.
   - Aiming at the sky or beyond 30 m should raise no wall anywhere, not even in front of you (the mana and the charge are still used).
10. **The four darts (new).**
    - Hold each of Fire, Frost, Shocking and Venom Darts on a moving foe. The darts should curve onto it as Magic Missile's do, four a
      second, in their element's colour, with no camera jolt on release or on landing.
    - Fire Darts should set the foe burning, Frost Darts should slow it, Shocking Darts should slow it a little, and Venom Darts should
      keep poisoning it for about 5 seconds after you stop.
    - Eternal Fire Darts: now and then a dart should burst and set foes within 2.5 m burning.
    - Eternal Frost Darts: now and then a dart should freeze its foe for a second; a boss should never freeze, and a foe frozen again
      soon should thaw sooner.
    - Eternal Shocking Darts: now and then a spark should leap to the foes beside the target. A spark's own hits should never set off
      another spark.
    - Eternal Venom Darts: kill a foe standing in a group. The foes within 4 m should be poisoned. A foe the venom finishes off
      (after you stop) should spread nothing.
11. **Drenching Orb (new).**
    - Throw it into a group. The splash should be about 4 m wide, and the foes in it should show Soaked for 10 seconds.
    - Hit a soaked foe and a dry one of the same kind with the same lightning spell: the soaked one should take more, about a quarter
      more if the kind has no lightning resistance of its own (Kiln adds the 25% to the foe's own resistance). Note how much.
    - Stand in a fire, burning, and throw the orb at your feet: the burning should go out. Foes on fire should keep burning.
    - With Deep Soak on the Eternal, the foes should also show Drenched.
12. **Warding Circle (new).**
    - Cast it on the ground near an ally. The golden circle should fill the 8 m ground ring for 16 seconds.
    - You and the ally inside should show the Warding Circle shield. Let a foe hit you: the shield should soak the hit, and come back
      full at the next pulse, every 2 seconds.
    - An explosion (a bomb, a meteor, a foe's blast) should hit the shield first.
    - Arrows and spells should still fly through the circle: it is a shield, not a wall.
    - Walk out just after a pulse: the shield should stay until about half a second after the next pulse, at most 2.5 seconds.
    - With Hallowed Ground on the Eternal, standing in the circle while burning or poisoned should clear it at the next pulse. A foe
      burning inside the circle should keep burning.
    - Two circles over one ally (two casters, or a recast): the shield should still read 80, never more.
    - Aiming at the sky or beyond 30 m should place no circle.
13. **Resurrection (new; needs two players).**
    - Let the ally go down 20 m away and cast Resurrection without facing them. They should stand up where they lay at half their
      health, glow gold and show Second Wind, and take about half damage for 6 seconds.
    - Go down in the Shroud with the timer low, then be raised by a caster with a full timer: your timer should be theirs.
    - With nobody downed, or the downed ally more than 30 m away, the cast should raise no one, chat should say
      "Resurrection • No downed ally within 30 m to raise. Your charge came back." and the charge count should go back up by one.
      With the Eternal, the line should end after "to raise." and nothing should come back.
    - Second Wind should end by itself after 6 seconds. Raising the same ally again inside those 6 seconds should restart it, never
      show two.
    - Eternal with Mass Revival: with two allies downed in reach, both should get up. With one in reach and one 35 m away, only the near
      one should get up, and chat should say nothing.
    - The host's `kiln.log` should have no More Spells warning about Resurrection.
14. **French and German (needs a French and a German game client).** Set one client's game language to French and another's to
    German. An English host or dedicated server is best: it shows that each player gets their own language.
    - Pick up a spell, open the inventory and hover it. The name and the description should be French on the French client and German
      on the German one, with the same numbers as in English. An Eternal should read "… éternel/éternelle" and "Ewiger/Ewige/Ewiges …".
    - Check Fire Breath or Ice Beam (Core Spells) too: those are copied items, and their names come from another place in Kiln.
    - Hover a status icon (Bless's Béni / Gesegnet, Haste's Hâte / Hast) and open an Eternal's perks at the Flame Altar. Perks and
      signature perks should be translated too.
    - Type `/spells`, then `/spells T3`, then `/spells` with a French or German spell name, with and without accents ("Éclat de
      givre", "eclat de givre", "Frostsplitter", "Personenbann"). The guide's lines should be in the player's language and should find
      the spell.
    - Trigger a chat line: Resurrection with nobody downed, Fly on a server whose rules.json turns flight off, or Word of Recall with
      no respawn point. French should read "Résurrection • Aucun allié à terre à moins de 30 m à relever. Votre charge vous est
      rendue." German should read "Auferstehung • Kein niedergestreckter Verbündeter im Umkreis von 30 m, den du wiederbeleben
      könntest. Deine Ladung kommt zurück." An English client on the same server should still get English.
    - Note any word that reads wrong next to the game's own text, or any text that gets cut off. German words are long.
    - Right after joining, Kiln may not know the language yet for a few seconds, and a chat line may still come in English.
15. **The Spells tab.** Open the Alchemist's crafting menu.
    - A new tab with the Ammo tab's icon should be there, named Spells (Sorts in French, Zauber in German). It should hold the
      school headings in the README's order, each spell's charges just before its Eternal. Headings should be translated in French and
      German.
    - The Ammo tab should no longer have the More Spells headings, only the game's own.
    - Close and reopen the menu, and craft a charge from the tab: the tab and the headings should stay as they were.
    - With other mods that add many Alchemist tabs, the headings should fall back to the Ammo tab. The client's `kiln.log` should say
      where they went.

## 0.2.3 checks

1. Cast Searing Strike, Thunder Strike, Heat Metal and Shape Earth. Only the cold spells (Ice Beam, Ray of Frost, Frost Shard, Frost
   Darts, Ice Storm, Cone of Cold, Armor of Agathys, Chill Touch) should show frost at the staff.
2. Cast Ray of Frost, Frost Shard and Chill Touch at a dummy and at bare ground. Ray of Frost should leave a ray from the staff, and
   Chill Touch's hit should show a hand of bone closing around the target.
3. On a host with `"allowCharacterFlight": false`, cast Fly from a charge, then its Eternal. Each cast should get a chat line that
   explains the refusal and names the setting. Only the charge cast should say the charge came back.
4. Open the Alchemist's Ammo tab. After the game's own headings (Fire to Throwables) the More Spells headings follow in the README's
   order, Core Spells to Transmutation: each one whose recipes the menu lists, all 11 once every spell's recipes are listed. Each
   spell's charges should sit just before its Eternal, and no More Spells recipe should remain under Fire, Heal, Ice, Lightning, Poison,
   Special or Throwables.
5. Cast Blink, Eternal Blink and Dimension Door, each over a long and a short distance. Your view should rush from where you stood to
   the landing and settle on the game's own view there, and a second player should see a streak along the jump. Walk through one of
   Dimension Door's doorways too: the walker's view should rush to the other doorway the same way, with the streak. Do it once as the
   host and once as a player who joined: each one's own view should rush. A jump a closed door stops should show no rush. With
   `cameraRush` set to `false`, the view should cut straight to the landing while the streak still shows.

## 0.2.0 checks on Kiln 32.38

1. Hold Blink on a nearby paving stone, sweep to a distant one, and release. Turn the camera as you land.
   Repeat in reverse, then hold for several seconds before releasing. Only the last marker should count.
2. Try Eternal Blink beyond 25 m. Repeat behind a dummy, on a slope and beside a closed door.
   A passing creature should leave the destination alone. A closed door should stop the jump.
3. Charge Dimension Door, sweep to a second spot and release. Check that the first marked spot wins.
4. Cast Ice Storm and Healing Grove behind a moving creature. Watch the edge lights on a slope
   and compare the first hit or heal with later ticks. Check both charge types.
5. At full health, cast False Life and take a small hit. Check for one shield indicator. Cast Mage Armor,
   Elemental Ward and Spirit Guardians together. Check recasts, movement and expiry from a second client.
6. Call the wolves near two foes. Watch both wolves bite, move to the next foe, bite again and disappear
   at expiry. Try another summon once the cooldown ends.
7. In a disposable Creative world, try [Orbital Strike](#bonus--orbital-strike) from a ridge, then near ground level.
   Capture the rocks lifting into the beam, the descending pulse and at least 16 seconds after impact.
   Check that separate tumbling chunks stay readable against the cloud and that the landing dust meets the ground.

## Other regression checks

Record game audio. Let each effect finish before casting the next so its shape and sound are easy to identify.

1. Hold Magic Missile on a dummy for five seconds, then on bare ground. Repeat with the Eternal. Check for shake at both release and impact. Compare the volleys from Eldritch Blast and Scorching Ray.
2. Put Ice Storm behind a dummy, on a slope, and at a cliff edge. The hail should fall from above the selected patch. The small edge lights should sit on solid ground and leave gaps over empty space. Check Slow, Web, Void Hunger and Earthquake the same way.
3. Aim Healing Grove across the room. Walk around the sprouting plants and through the edge. Check healing on both sides of the boundary. With Balm unlocked, check a bleeding ally inside the grove while aiming elsewhere.
4. Start outside the Shroud without an active fatigue timer. Cast Fire Breath, Ice Beam, Drain Life and Meteor separately. Check both versions for a new fatigue timer. An existing timer should count down normally.
5. Record Meteor alone. Frame the charge, falling stones, ground flashes and embers. Compare with Meteor Swarm. Use Gust of Wind and Blink to check the view stays clear at release.

## Quick pass

1. Stand behind a practice target and aim Blink at empty ground several metres beyond it. Compare the ring and landing. Repeat with a closed door blocking the route. Try Dimension Door from a safe distance.
2. Hold one enemy and circle it. Check the chains, body and release, then run past the next one with Blade Barrier and Spirit Guardians. Turn sharply, sprint for 15 seconds and cross the five-metre boundary.
3. Cast Longstrider, Mage Armor, False Life and Elemental Ward. Run sideways, stop and turn. Check the light stays with you. Take a few hits and watch the shield disappear.
4. Cast Fly while the speed buffs are active. Lift off, stop, strafe, charge the staff, release and land. Listen for water sounds throughout. Record the Kiln versions on both ends.
5. Sweep Burning Hands, Gust of Wind and Prismatic Spray across a line of targets. Compare the near and far edges. Check Ice Storm, Spike Growth and Void Hunger on an empty patch of ground.
6. Use one low-health enemy for the wolves, then let both wolves reach and bite a second enemy. Stationary practice targets that survive cannot test this transition.

## Full pass

| # | Eternal spell | What to keep in view |
|---:|---|---|
| 1 | Fire Breath | Sweep two foes and keep the burn in view after release. |
| 2 | Ice Beam | Hold on one foe for three seconds to catch the freeze. |
| 3 | Magic Missile | Track a moving foe through a volley. |
| 4 | Blink | Put a dummy in front of the selected ground. Compare the ring and landing. |
| 5 | Hold Person | Circle the chains and keep the four-second release in frame. |
| 6 | Blade Barrier | Let one blade clip a foe. Look for the cut on the foe. |
| 7 | Greater Invisibility | Pan around the body and gear during disappearance and return. |
| 8 | Conjure Animals | Get both wolves and their switch to a second enemy in the same shot. |
| 9 | Drain Life | Start hurt and hold the beam with both health bars visible. |
| 10 | Chill Touch | Watch the target at contact and as the curse fades. |
| 11 | Feather Fall | Make a short drop and watch the feathers sink around you. |
| 12 | Goodberry | Show the fruit appearing and the change in berry count. |
| 13 | Light | Move from shade to sunlight, then recast to check for doubled lights. |
| 14 | Longstrider | Run past a dark wall to show the wind at your heels. |
| 15 | Mage Armor | Turn sideways and run. Check the plates stay on you as they close from the feet up. |
| 16 | Ray of Frost | Lead a moving foe and watch the chill on hit. |
| 17 | Shape Earth | Keep a fixed view of the ground before and after. |
| 18 | Thorn Lash | Frame the full pull from the target to the caster. |
| 19 | Bless | Show the halo above each recipient. |
| 20 | Burning Hands | Aim across two foes at the edge of the flame fan. |
| 21 | Eldritch Blast | Let the bolts knock a target back in open space. |
| 22 | Elemental Ward | Watch fire, frost, lightning and poison pass over you one after another. |
| 23 | Faerie Fire | Show an enemy entering and leaving the lit patch. |
| 24 | False Life | Cast at full health and take small hits. Watch the barrier disappear. |
| 25 | Frost Shard | Aim beside a group and catch the burst and any splinters. |
| 26 | Healing Word | Face an injured ally and watch where the light lands. |
| 27 | Hunter's Mark | Put two enemies side by side and mark just one. |
| 28 | Thunderclap | Stand between two foes to show the outward push. |
| 29 | Thunderwave | Keep a group in frame through the knockback and stun. |
| 30 | Armor of Agathys | Let a foe hit the ice shell, break it and hit again. |
| 31 | Flaming Sphere | Move aside so the sphere and its target stay visible. |
| 32 | Gust of Wind | Frame both the cone and the tumbling targets. |
| 33 | Heat Metal | Watch the burn on two nearby enemies. |
| 34 | Lesser Restoration | Keep a harmful status in frame during the cleanse. |
| 35 | Moonbeam | Lure a foe across the edge of the column. |
| 36 | Scorching Ray | Aim at a group in front of a distant wall. |
| 37 | Searing Strike | Show the flames around you, then land two hits. |
| 38 | Shatter | Leave room between you and the group to see the point of impact. |
| 39 | Spike Growth | Lead a foe through the thorn perimeter and back out. |
| 40 | Thunder Strike | Show the sparks around you, the bolt on contact and any arcs to nearby foes. |
| 41 | Web | Watch the strands close around a target's feet and release. |
| 42 | Haste | Sprint, turn and watch the streaks behind you give way to Longstrider when Haste expires. |
| 43 | Healing Grove | Walk a wounded ally through the edge of the glade. |
| 44 | Ice Storm | Hold the camera still through the initial burst and later hail. |
| 45 | Lightning Bolt | Line up several foes to show the main bolt and forks. |
| 46 | Meteor | Leave room above the target for the descent. |
| 47 | Slow | Walk a foe across the clock on the ground. |
| 48 | Spiritual Weapon | Show the summon, its first shot and the target. |
| 49 | Stinking Cloud | Keep the low yellow cloud and its edge visible. |
| 50 | Word of Recall | Record the full five-second channel and the arrival. |
| 51 | Call Lightning | Watch two foes under open sky through successive bolts. |
| 52 | Cloudkill | Follow the green cloud past two landmarks. |
| 53 | Cone of Cold | Put a target at the edge of the cone. |
| 54 | Mass Healing Word | Frame two allies at different distances. |
| 55 | Spirit Guardians | Walk the ring between two foes. Watch three spirits, repeated hits, slow and healing. |
| 56 | Void Hunger | Show the dark field against bright ground. |
| 57 | Wall of Fire | Look along the wall as an enemy passes through it. |
| 58 | Dimension Door | Show both ends and the passage between them. |
| 59 | Disintegrate | Show a direct hit, then a clear patch of soft ground. |
| 60 | Fly | Lift off, strafe, aim, cast and land. Look for an upright idle between casts. Listen for splashing. |
| 61 | Mass Cure Wounds | Catch the heal and cleanse together on a wounded ally. |
| 62 | Prismatic Spray | Frame the full fan of colours against a group. |
| 63 | Circle of Death | Stand near a group and watch for the second wave after a kill. |
| 64 | Earthquake | Look down across the cracks and stay for all three shocks. |
| 65 | Meteor Swarm | Use a wide shot to include the surrounding impacts. |
| 66 | Sunburst | Keep the outer burn and the caster's healing visible. |
| 67 | Frost Darts | Hold on a foe running at you and watch it slow, then freeze. |
| 68 | Fire Darts | Keep the burning foe and any flare beside it in frame. |
| 69 | Shocking Darts | Aim at a group so a spark leaps between foes. |
| 70 | Venom Darts | Kill one foe in a group and watch the venom spread. |
| 71 | Drenching Orb | Throw it into a group, then hit them with lightning. |
| 72 | Warding Circle | Fight inside the circle with an ally; keep the shield bar in view. |
| 73 | Resurrection | Show the downed ally, the cast from a distance and the stand-up. |

## Bonus • Orbital Strike

Use an empty stretch of open terrain in a **throwaway world**. The strike has bright flashes and removes terrain. Enable creative mode with `/creative on`, then type `/orbital` with a free slot. Equip a staff, select Orbital Strike and aim 60–90 m away. Record four casts:

1. **As the caster.** The view climbs, looks down the lance, holds still, falls with the star and cuts to black at contact. You are back in your body for the flash. Listen for the two silences, at 3.9 seconds and just before contact.
2. **As the caster, turning the mouse away during the flight.** The view comes down facing the blast, then turns back to where you look.
3. **With `cameraRush` off, then with `screenFlashes` off** (`more-spells-client.json`). No camera movement at all, then no bright screen and a slow fade in place of the cut.
4. **From about 75 m beside a second player's cast.** Your own view stays with you. The dust front should shake it as the wall of dust arrives, and less from farther away.

Interrupt one as well: switch creative mode off during the flight. The view and the light come back at once. Keep recording for about 16 seconds after impact, then approach the rim to show both the depth and width. Skip this in any world you want to preserve.
