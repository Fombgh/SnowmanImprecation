# Be the Monster

One player is the monster, everyone else survives. Built by **Tools > Snowman Imprection > Build Game Scene** into
`Assets/Scenes/SnowmanImprection_BeTheMonster.unity` (reached from the BE THE MONSTER pedestal in the main lobby; the
SURVIVAL pedestal takes you back).

## A round

| Phase | Length | What happens |
|---|---|---|
| Waiting | until 2 players are ready | Players press **PLAY** on the main board (it turns into READY!; press again to cancel). |
| Countdown | 10 s | Cancelled if fewer than 2 ready players are left. |
| Head start | 15 s | Everyone is teleported to the voted map: survivors together, the monster in its den on the far side, held there. |
| Hunt | 4 min | The monster hunts. |
| Round over | 8 s | MONSTER WINS (every survivor out) or SURVIVORS WIN (time's up). Then everyone is back in the lobby. |

A monster that leaves gives the survivors the win; if every survivor leaves, the monster wins. Eliminated survivors
go back to the lobby and watch the round status on the main board. In the editor you can test alone (Play with no
headset, press PLAY): you're the monster on your own map.

All numbers are on the **Be the Monster** object (`BtmRound > Settings`): minimum players, countdown, head start,
round length, hits to eliminate, knock-down time, longest hold, door health, cooldowns.

### Who is the monster

The round's host draws the monster with weights (`Runtime/BeTheMonster/MonsterLottery.cs`):

- never been the monster: weight 8.5 (the highest)
- otherwise 1 + 1.25 per round since you last were, up to 8.5
- last round's monster: skipped while anyone else is ready (0.25 if it's only them)

With 4 players over 20,000 simulated rounds, nobody was the monster twice in a row, everyone was picked about 25% of
the time and the longest anyone waited was 16 rounds. Counts are kept per player for the session (a player who
rejoins with the same id keeps theirs).

**Choosing vs. being picked:** the monster board picks *which* monster you play when you're picked. The round
decides *who* is the monster.

## Monsters

| | Hoarclaw | Broodpincer |
|---|---|---|
| Movement | Gorilla arms (the normal movement), launches 30% harder | Joystick: left stick walk (accelerates and slows smoothly, slides along walls, steps up ledges), right stick smooth turn, A jump |
| Hands | Icy talons | Pincers |
| Model others see | Hoarclaw_Quest (ArmWalk / ArmRun / Leap / ClawSwipe...) | Broodpincer_Quest (Walk / Skitter / Pounce / PincerStrike...) |
| Sounds | Growls, roar, heavy frosty steps, breathing | Clicks, screech, skittering steps, hiss loop |

Your choice is saved (PlayerPrefs `btm.monster`); the default is Hoarclaw. To add a monster, add an entry to
`MonsterRoster.monsters` on the Be the Monster object (or in `HoarclawDefinition` / `BroodpincerDefinition` in
`Editor/SnowmanSceneBuilder.Btm.cs`): name, movement type, description, model + clips, clip names, sounds, punch speed.
The monster board makes a card for every entry.

## Fighting

The monster's real hands are the weapons. Every hit is checked by the round's host (is the hand really at that
survivor, is it the hunt, is the survivor already down) before it counts.

- **Punch:** swing a hand into a survivor fast enough (Hoarclaw 2.2, Broodpincer 2.0 m/s, scaled with the player
  size). Slow touches don't count; a hand has to leave before it can hit again; a survivor who's down can't be hit
  again until they're up. Each punch knocks the survivor back and down for 2.5 s. **3 punches eliminate.** Survivors
  see their hits as hearts on their wrist watch and a red flash; others see hearts over their head.
- **Grab:** squeeze the grip with a hand on a survivor. They're carried with your hand (their body follows it every
  frame, so they can't slip through walls) for up to 10 s. Open the hand to drop them: they're thrown with your
  hand's speed.
- **Finishers while holding** (each eliminates at once):
  - *Limb:* put your other hand on their body, grip, and pull your hands apart.
  - *Head:* put your other hand on their head, grip, and pull apart.
  - *Full body:* slam the holding hand down into the ground.
  - No headset: keys **1 / 2 / 3**.
  They're stylised: the snowman bursts into snow and tumbling snowball pieces with a silhouette effect, no gore.

## Blast doors (Foundation)

8 blast doors (B-1 to B-8) in the corridors. Each has a big red button on the pillar at both ends; its light shows
the door (green open, red closed). Survivors press it to close the door and again to open it (1.2 s cooldown); the
monster can't (the button says BREAK IT). The monster punches a closed door: harder punches do more damage (12 health,
1 to 3 per punch by its speed: 4 of the hardest punches, or 12 light ones). The slab shakes and sparks, sags as it weakens, its lights flicker, and at 0 it's torn out and
falls; that doorway stays open for the rest of the round. Doors reset when a new round starts. A door never closes on
you: you're pushed out to the side you came from.

## Maps

Every map has `Survivor Spawn` and `Monster Spawn` objects (move them to change where people start), a preview
point (for the map board's picture), its own fog, ambient light, view distance, ambience loop, random sounds and a
reverb zone (all on its `BtmMap`).

- **Foundation** (at 1000, 0, 0): a buried containment facility, 174 x 156 m from a grid of 6 m cells. A corridor ring
  with cross corridors into the 16 m tall Atrium (catwalk, stairs, specimen tank); Generators, Storage (tall racks,
  crates), two Labs, the Containment hall (glass cells, one smashed) watched from Observation through a glass wall,
  the Security Checkpoint, the Break Room (survivors start) and Specimen Cell 07 (monster starts) on the far side.
  Low maintenance tunnels with pipes are the shortcuts, with dead ends. Fluorescent panels, red emergency beacons that
  spin faster with an alarm when the hunt starts or a door falls.
- **Forest** (at 0, 0, 1000): 360 x 360 m at night. A big hill, a rocky plateau, a stream ravine, cliffs round the
  edge. About a thousand pines and dead trees in dense stands with clearings and three trails, boulders, logs,
  bushes, three rock shelters. **All survivors start together at the camp** (south-west, tents and a campfire); **the
  monster starts in the den** in the far north-east, about 350 m away.
- **Cave** (at -1000, 0, 0): 260 x 260 m and 80 m deep. Entry cavern (survivors), Crystal Hall (giant crystal
  landmark, ledges), the Chasm (largest chamber: a pit with water, two rock bridges, a ramp out), Lake Grotto,
  Fungus Grotto (raised), Spire Chamber (huge stalagmite), Upper Gallery (reached by a long ramp, or by climbing a
  shaft out of the Chasm), the Lair (monster). Wide main tunnels, a narrow shortcut straight from the Entry to the
  Chasm, a hidden crawlway, two dead ends. Every chamber can be walked to (checked: all chambers are connected with
  at least 3.8 m of headroom), so Broodpincer can go everywhere; climbing just gives Hoarclaw shortcuts.

Players vote on the map board; the most votes from ready players wins (ties at random, no votes = random).

To add a map: build it somewhere far from the others, add a `BtmMap` with the next index, spawns, a preview point and
bounds (Build Game Scene's `FinishMap` works them out). The map board and the round pick it up by themselves.

## Multiplayer

- One headset is the round's **host** (`BtmRound`). It alone runs the rules (`BtmRules`): rounds, the monster draw,
  roles, spawns, hits, grabs, finishers, doors. Everyone else sends claims and shows what the host decides.
- The host sends the whole round state (about 70 bytes for 2 players, under 400 for 20) on every change, reliably,
  and 4 times a second unreliably, so lost packets and late joiners catch up. Effects (punch landed, elimination,
  door hit) are one-off messages every headset plays at once.
- Late joiners wait 2.5 s for the state, then appear in the lobby and join the next round.
- If the host leaves, the player with the lowest id carries on from the last state.
- Movement is the normal player sync (every player sends their head and hands); a held survivor is drawn at the
  monster's hand on every headset.
- New message type `NetMsg.BeTheMonster = 9` on the headset-to-headset links. The lobby server only relays bytes, so
  `Server/lobby-server.js`, `LocalLobbyServer` and the Pi installer don't change.

## Performance

- Maps are static (static batching), with box meshes whose textures keep their real size, few realtime lights
  without shadows (lamps and crystals are unlit glowing materials), fog and a short far plane per map.
- Trees: two LODs, only trunks collide; bushes don't collide. Cave walls: about 31,000 triangles in 23 chunks.
- Effects (punch puffs, sparks, dust, finisher pieces) are pooled; nothing is spawned per hit.
- Doors only move (kinematic) while opening, closing or shaking.

## Testing without a headset

Play the Be the Monster scene, press PLAY with the mouse (push a mitten into it) and you're the monster on your
own (editor only). **WASD** moves (Broodpincer: joystick movement), **Q / E** turn, **Space** jumps, **G** grips both
hands, **1 / 2 / 3** finishers. With two editors / a build plus the editor in the same room code you can test a real
round.

## Known limits

- Not run on a headset from this change: it compiles against Unity 2021.3 / 2022.3 APIs and the round rules, map
  layouts and meshes are tested outside Unity, but feel (punch speed, knock-back, door strength) will want tuning in
  play. Everything is on the Settings / MonsterRoster fields.
- Lighting is realtime with no shadows so nothing needs baking. Baking the maps would look better and run faster on
  Quest if you want to do it later (they're static).
- Hand collisions use the existing mitten rig: mittens stop at walls (no hands through doors), but other players'
  bodies aren't solid (as in the main game); punches use the head and body shape from the player's network pose.
