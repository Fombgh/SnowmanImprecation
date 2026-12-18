# Be the Monster

One player is the monster, everyone else survives. Built by **Tools > Snowman Imprection > Build Game Scene** into
`Assets/Scenes/SnowmanImprection_BeTheMonster.unity` (reached from the BE THE MONSTER pedestal in the main lobby; the
SURVIVAL pedestal takes you back).

## A round

| Phase | Length | What happens |
|---|---|---|
| Waiting | until 2 players are in | Nothing to press: as soon as 2 or more players are in the lobby, the vote opens. |
| Map vote | 10 s | The voting tower in the middle of the lobby shows a card per map (a picture taken from the map, its description, VOTE, the votes). Press VOTE with a mitten; press again to take it back. |
| Mode vote | 10 s | REGULAR, SHAPESHIFTER or INFECTION, same way. |
| Starting | 10 s | The tower shows the winning map and mode and counts down. The round starts 30 s after the second player arrived. |
| Head start | 15 s | Everyone is teleported to the map: survivors together, the monster in its den (Shapeshifter: among the survivors). |
| Hunt | 2 min (under 5 players) / 4 min (5 or more) | The monster hunts. |
| Round over | 8 s | MONSTER WINS or SURVIVORS WIN, then back to the lobby and the next vote. |

Most votes win; a tie is decided at random; no map votes = a random map, no mode votes = Regular. The vote stops if
fewer than 2 players are left. **Nobody is told who the monster is**: not on the tower, not in the announcements.

**Modes:**
- **Regular:** one monster starts in its den, the survivors at their spawn.
- **Shapeshifter:** the monster spawns with the survivors, disguised as a normal snowman. The **flashlight button**
  (B on Quest, Y on Steam Frame, F on the keyboard) swaps between snowman and monster (2 s cooldown, with a burst of
  goo and a sound everyone hears). Disguised it can't attack but can press door buttons to blend in; the pinger
  shows it blue, like a survivor.
- **Infection:** whoever a monster eliminates gets up as a monster too (their own pick of monster) after 3 s at a
  monster spawn. The monsters win when nobody is left; the survivors win if anyone lasts until the timer runs out.

A monster that leaves gives the survivors the win; if every survivor leaves, the monster wins. Eliminated survivors
go back to the lobby. In the editor you can test alone: the vote runs with just you and you're the monster.

All numbers are on the **Be the Monster** object (`BtmRound > Settings`): vote and start times, head start, round
length, hits, knock-down and web times, ability cooldowns, shapeshift cooldown, infection wait, door health.

### Who is the monster

The round's host draws the monster with weights (`Runtime/BeTheMonster/MonsterLottery.cs`):

- never been the monster: weight 8.5 (the highest)
- otherwise 1 + 1.25 per round since you last were, up to 8.5
- last round's monster: skipped while anyone else is ready (0.25 if it's only them)

With 4 players over 20,000 simulated rounds, nobody was the monster twice in a row, everyone was picked about 25% of
the time and the longest anyone waited was 16 rounds. Counts are kept per player for the session (a player who
rejoins with the same id keeps theirs).

**Choosing vs. being picked:** the monster tube picks *which* monster you play when you're picked. The round
decides *who* is the monster.

## Monsters

| | Hoarclaw | Broodpincer |
|---|---|---|
| Movement | Gorilla arms (the normal movement), launches 90% harder and with about 2.2x the push of a survivor | Joystick: left stick walk (8 m/s, faster than any survivor; smooth acceleration, slides along walls, steps up ledges), right stick smooth turn, **X** jump (6.8 m/s). **Hold both triggers to crawl** on the nearest wall or ceiling: the stick walks along it where you look, X jumps off, let go to drop. (C on the keyboard.) |
| Ability (**A**) | **Frost patch:** freezes the ground around you for 12 s (6.4 m across: ice, shards and mist). Survivors on it are slowed to 45%. 18 s cooldown. | **Tap A: web ball** from your right pincer where it points. A hit takes **one heart** and knocks the survivor over like a ragdoll for 3 s. 7 s cooldown. **Hold A: web rope** (Spider-Man): a twisted silk rope shoots up to 45 m to where your pincer points and sticks with a little web; you swing on it (the stick pumps the swing, the rope reels in a little), and let go of A to fly off with your speed. Everyone sees the rope. |
| Body | Walks on its arms: its arms are your arms (two-bone IK to your hands), fingers close with your grip, the body leans and bends to keep its head at yours, the tail sways, the ice crown spins | Eight legs that plant their feet and step by themselves in two groups (raycasts, so they climb slopes); its pincers follow your hands and snap shut with your grip; the abdomen sways |
| Sounds | Growls, roar, heavy frosty steps, breathing | Clicks, screech, skittering steps, hiss loop |

**No canned animations:** `MonsterRig` poses every bone from your head and hands each frame, on your headset and on
everyone else's (from your network pose). **On your own headset you are the monster, first person:** the parts around
your eyes (head, neck, chest, shoulders, eyes: `localCollapseBones`, `localHideMeshes`) are folded away so they
never block your view; you see its arms reaching to your real hands (they stretch a little so its hands are always
where yours are) and its body and legs when you look down.

**Monsters have no flashlight; they have night vision** (a green tint, brighter ambient light, thinner fog).
Monsters stay faster than survivors (the boosts multiply the survivors' own speed).

**The monster tube:** a big glass tube by the west wall of the lobby with the monster you've picked standing inside,
slowly turning and moving its arms. The panel in front shows its name, movement, ability and description; **<** and
**>** switch monster. Your pick is saved (PlayerPrefs `btm.monster`); the default is Hoarclaw.

To add a monster, add an entry to `MonsterRoster.monsters` (or a `...Definition` in
`Editor/SnowmanSceneBuilder.Btm.cs`): model, its bone names (eyes, head, spine, hips, arm chain per side, leg name
patterns for spiders, grip bones), rig type, ability, movement numbers, sounds. The tube shows it by itself.

## Seeing each other: the pinger

Every minute during the hunt a ping (a soft sonar blip) shows everyone for 4 s, through walls:
- the monster sees every survivor as a **blue** outline with a marker;
- survivors see the other survivors in **blue** and the monster in **red** (a disguised shapeshifter shows blue).
The wrist watch says when the next ping is coming.

## Fighting

The monster's real hands are the weapons. Every hit is checked by the round's host (is the hand really at that
survivor, is it the hunt, is the survivor already down) before it counts.

- **Punch:** swing a hand into a survivor fast enough (Hoarclaw 2.2, Broodpincer 2.0 m/s, scaled with the player
  size). Slow touches don't count; a hand has to leave before it can hit again; a survivor who's down can't be hit
  again until they're up. Each punch knocks the survivor back and down for 2.5 s and **caves the snowman in** where it landed:
  the snow mesh itself is dented (harder punches, deeper dents; they add up), no stickers or cracks in anyone's face. **3 punches
  eliminate.** You see your own hearts on your wrist watch and a red edge while hurt; **nobody else sees your
  hearts.** The red edge is gone as soon as you're out of the round (no more red screen after dying).
- **Grab:** squeeze the grip with a hand on a survivor. They're carried with your hand (their body glides after it
  every frame, so they can't slip through walls) for up to 10 s. While you hold someone their solid body is switched
  off and you ignore survivors' bodies, so nothing fights your hand (no more shaking). Open the hand to drop them: they're thrown with your
  hand's speed.
- **Finishers while holding:**
  - Grab them with your other hand too, and pull your hands apart. **Everyone sees it stretch** (`BtmCarnage`): the
    part comes away and follows your pulling hand while gooey strands of snow and blood stretch between, sag, thin out
    and snap one by one, until it tears (0.6 snowman heights of pull). Let go of the second hand before then and it
    snaps back. Where your second hand grabs decides what comes off:
  - *Arm* (upper body / arm): the arm nearest your hand. The survivor lives, dropped and bleeding from the stump.
    **That arm is useless** (it can't push off or press buttons). With **both arms gone they can't move at all**:
    they just sit there, but **after 20 s both arms grow back** (they spring out of the shoulders). Tearing the last
    arm off tears them in two.
  - *Head* (on the head): the neck stretches and the head comes off. Eliminates.
  - *Halves* (lower body): the snowman splits down the middle into two halves, red and wet where they came apart.
    Eliminates. Slamming the holding hand into the ground does it too.
  - The pieces are **the victim's own snowman, in their own colour**: a loose head and a headless body, an arm, two
    halves. They stay in your hands while you keep gripping and fall with real physics when you let go (they lie
    there for 30 s). The last punch knocks the head off the same way.
  - No headset: keys **1 / 2 / 3** (arm, head, halves).
- **Gore** (`BtmCarnage`, `BtmGore`, pooled): solid glossy blood drops that fly, stretch as they fall and splat where
  they land; fountains from the torn faces that follow the pieces; blood pools and splats on the floor and walls; and
  **blood stains on everyone nearby**. Soft round particles only (no more black squares). Cleared when the round ends.
- **Voices:** monsters talk with a deep voice; to the monster, everyone else sounds high and squeaky (a disguised
  shapeshifter keeps its own voice). **Snowmen's coal eyes bulge out the louder they talk.**

## Blast doors (Foundation)

7 blast doors in the passages between the rooms. Each has a big red button on both sides; its light shows the door
(green open, red closed). Survivors press it to close the door and again to open it (1.2 s cooldown); the monster
can't (the button says BREAK IT; a disguised shapeshifter can). The monster punches a closed door: harder punches do
more damage (12 health, 1 to 3 per punch by its speed). The slab shakes and sparks, sags as it weakens, its lights
flicker, and at 0 it's torn out and falls; that doorway stays open for the rest of the round. Doors reset when a new
round starts. A door never closes on you: you're pushed out to the side you came from.

## Maps

Every map has `Survivor Spawn` and `Monster Spawn` objects (move them to change where people start), a preview
point (for the tower's picture), its own fog, three-colour ambient light (sky, horizon, ground), view distance,
ambience loop, random sounds and a reverb zone (all on its `BtmMap`); the Forest also has moonlight that's only on
while you're there. The maps are smaller than before so the monster finds people.

Textures are made by Build Game Scene: 512 x 512 seamless PNGs with colour (rust creeping out of the floor plate
seams, water stains and pits in the concrete, grime along panel edges, white lab tiles with dirty grout, wood, crate
and fabric), each with a normal map made from its height, so surfaces catch the light. The rock, wood and grass
sample textures used by the Forest and Cave get a normal map the same way. (`_v2` files under BtmTextures.)

- **Foundation** (at 1000, 0, 0): a buried containment facility, 114 x 96 m from a 19 x 16 grid of 6 m cells, made
  of **big open rooms** instead of long corridors: a huge central Atrium (42 x 30 m, 16 m tall, catwalk ring, two
  staircases, cover crates and consoles), an open-plan Lab, the Generators, Storage (tall racks, crates), the
  Containment hall (glass cells) watched from Observation through a glass wall, a second Lab, the Break Room with its
  security checkpoint (survivors start) and the Specimen Cell (monster starts). Short passages with blast doors join
  them; low maintenance tunnels down both sides are the shortcuts; one dead end. Floors are 1.5 m thick.
- **Forest** (at 0, 0, 1000): 200 x 200 m at night (was 360). A hill, a rocky plateau, a stream ravine, cliffs round
  the edge. A few hundred pines and dead trees in dense stands with clearings and three trails, lanterns along the
  main trail, boulders, logs, bushes, three rock shelters. **All survivors start together at the camp**
  (south-west); **the monster starts in the den** in the far north-east, about 190 m away. Cool moonlight, blue sky
  light, lighter fog.
- **Cave** (at -1000, 0, 0): about 180 x 180 m and 80 m deep (was 260). Entry cavern (survivors), Crystal Hall,
  the Chasm (largest chamber: a pit with water, two rock bridges, a ramp out), Lake Grotto, Fungus Grotto (raised),
  Spire Chamber, Upper Gallery (long ramp, or climb the shaft out of the Chasm), the Lair (monster). Wide main
  tunnels, a narrow shortcut, a hidden crawlway, two dead ends, and a glowing crystal cluster with a light halfway
  along every tunnel. Every chamber can be walked to (checked: all connected with at least 4 m of headroom), so
  Broodpincer can go everywhere; climbing gives Hoarclaw shortcuts.

**Stuck or fallen out:** if your head is inside something solid for over a second, or you fall below the map, you're
put back where you last stood safely (or at a spawn).

To add a map: build it somewhere far from the others, add a `BtmMap` with the next index, spawns, a preview point and
bounds (Build Game Scene's `FinishMap` works them out). The voting tower and the round pick it up by themselves.

## The lobby

A 40 x 34 m hall. In the middle, the **voting tower** (the same screen on all four sides). West wall: the **monster
tube**. North: the lobby computer on its desk (solid now: the monitor and speakers block hands; **no shop** in this
mode, so no pickaxes). East: a break area with three round tables and chairs, two sofas and vending machines. South:
a basketball hoop with balls you can grab and throw, a can pyramid to knock down with them, and the SURVIVAL
pedestal. Benches round the tower and crates to climb in the corner. (The balls, cans and mugs are physics toys on
your own headset; they aren't synced.)

## Multiplayer

- One headset is the round's **host** (`BtmRound`). It alone runs the rules (`BtmRules`): rounds, the monster draw,
  roles, spawns, hits, grabs, finishers, doors. Everyone else sends claims and shows what the host decides.
- The host sends the whole round state (about 77 bytes for 2 players, under 500 for 20) on every change, reliably,
  and 4 times a second unreliably, so lost packets and late joiners catch up. Effects (punch landed, elimination,
  door hit) are one-off messages every headset plays at once.
- Late joiners wait 2.5 s for the state, then appear in the lobby and join the next round.
- If the host leaves, the player with the lowest id carries on from the last state.
- Movement is the normal player sync (every player sends their head and hands); a held survivor is drawn at the
  monster's hand on every headset. Monster bodies are posed from that same head and hand data.
- Abilities: the monster claims an ability; the host checks the cooldown, flies the web itself and decides who it
  hits (once per survivor per shot), then tells everyone. Frost patches are placed by the host's message and slow
  survivors on every headset the same way. Shapeshifting and infection are part of the round state.
- Pulling apart (start / stop) and Broodpincer's rope and wall crawl (on change) are small claims the host passes on
  to everyone, so the stretch, the rope and the crawling pose look the same on every headset.
- New message type `NetMsg.BeTheMonster = 9` on the headset-to-headset links. The lobby server only relays bytes, so
  `Server/lobby-server.js`, `LocalLobbyServer` and the Pi installer don't change.

## Performance

- Maps are static (static batching), with box meshes whose textures keep their real size, few realtime lights
  without shadows (lamps and crystals are unlit glowing materials), fog and a short far plane per map.
- Trees: two LODs, only trunks collide; bushes don't collide. Cave walls: about 19,500 triangles in 11 chunks.
- Effects (blood sprays, gibs, splats, sparks, dust, frost patches, webs) are pooled; nothing is spawned per hit.
- Doors only move (kinematic) while opening, closing or shaking.

## Testing without a headset

Play the Be the Monster scene in the editor: the vote runs with just you and you're the monster. **WASD** moves
(Broodpincer: joystick movement), **Q / E** turn, **Space** jumps, **G** grips both hands, **R** ability (hold R for
the web rope), **C** wall crawl, **F** shapeshift, **1 / 2 / 3** finishers. With two editors / a build plus the editor in the same room code you can test a
real round.

## Known limits

- Not run on a headset from this change: it compiles against Unity 2021.3 / 2022.3 APIs and the round rules, map
  layouts and meshes are tested outside Unity, but feel (punch speed, knock-back, door strength) will want tuning in
  play. Everything is on the Settings / MonsterRoster fields.
- Lighting is realtime with no shadows so nothing needs baking. Baking the maps would look better and run faster on
  Quest if you want to do it later (they're static).
- Hand collisions use the existing mitten rig: mittens stop at walls (no hands through doors); punches use the head
  and body shape from the player's network pose.
- The monster bodies are posed by code from the head and hands only (no leg tracking), so the legs (Broodpincer)
  and the lean are a best guess; the bone names and limits are on MonsterRoster / MonsterRig.
- Blood stains and punch wounds are effects on each headset (driven by the synced hits), not saved.
