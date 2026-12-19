# Changelog

## 0.35.1 - 2026-12-19
- **Imprecator rebuilt, far more detailed and much darker.** His head is now a realistic skull (proper eye sockets,
  nasal opening, cheekbones and arches, real teeth on both jaws) in scorched, aged bone with glowing cracks and a pinprick
  of fire deep in each socket, and fire bursts out from under his hat brim and pours back off his skull (8 `Flame` bones
  flicker it in every clip). He now wears blackened, spiked plate armor over his muscle: gauntlets, vambraces, layered
  pauldrons, a breastplate and greaves, worn to bare steel on the edges. A heavy chain hangs across his chest, and the
  cloak is torn, scorched and grimy. The white outline shell is gone. PC 258k triangles (13.1 MB), Quest 61k (3.5 MB).

## 0.35.0 - 2026-12-19
- **New model: the Imprecator, god of this universe** (new Imprecator sample, `Imprecator_PCVR.glb` and
  `Imprecator_Quest.glb`). 15.75 m tall, 1.5x ShardBorn, with the same heavy muscular build as Singularity and ShardBorn.
  Not a kind god: hunched, fists clenched, his head a wrathful cracked black skull with a scowling brow, eyes burning
  amber-red deep in the sockets and blunt bared teeth on a separate jaw; a tall white top hat tilted to
  one side; a white cloak wrapped around him (high-collared shoulder mantle over a robe that wraps closed, left flap over
  right) whose inside is a night sky full of stars and open eyes, with his sigil on the back and a band of little top
  hats round the hem; a pin of a black bowler hat on a gold badge on his chest; and a halo of light with sun rays and an all-seeing
  eye. White outline shell like the drawings. Rigged (57 bones) with Idle, Walk, Judgement, HatTip and RestPose.
  PC 75k triangles, Quest 28k. Model only for now: Build Game Scene imports it but doesn't place it anywhere.
  Notes in Docs/Imprecator.md, source in SourceArt/Imprecator.

## 0.34.1 - 2026-12-18
- **Fix: stashing tools on your back didn't work.** Whether your hand was "behind you" was measured from the back
  anchor, which sits on the back of the big snowman body ball, about 0.6 m behind your real back. A hand reaching
  over your shoulder was always in front of that point, so letting go there just dropped the tool. Now it's
  measured from your head: let go of a tool with your hand behind your eyes (over your shoulder, beside your ear or
  down behind your back) and it clips onto your back. Tune with **Stash Behind** and **Stash Reach** on NetItem.
  No scene rebuild needed.

## 0.33.0 - 2026-12-18
- **A mirror in the lobby.** A tall wood-framed mirror hangs on the lobby's east wall, to the right of the computer
  corner. It's a real reflection: you see your own snowman (your colours, hat, mittens, whatever you're holding),
  other players and the lobby behind you, with proper depth in the headset (one reflection per eye).
  Runtime/Lobby/LobbyMirror.cs + Resources/SnowmanImprection/Mirror.shader, placed by Build Game Scene
  (Editor/SnowmanSceneBuilder.Mirror.cs). Built-in pipeline and URP, single-pass / multiview / multi-pass VR.
  - Cheap on Quest: it only renders while you're within 16 m, in front of it and looking at it (otherwise it's
    dark glass and costs nothing). Reflection resolution is 40% of the eye texture on Quest, 70% on PC; short far
    clip; no shadows in the reflection on URP. All adjustable on the Mirror Glass object.
  - Your own head is normally hidden from your own eyes; the mirror switches it on just for its reflection.

## 0.34.0 - 2026-12-18
Be the Monster, round 3.
- **You are the monster, first person.** On your own headset the monster's head, neck, chest and shoulders are folded
  away so they never block your view; you see its arms reaching to your real hands (stretching a little so its hands
  are always on yours) and its body and legs when you look down (MonsterRig, `localCollapseBones`, `localHideMeshes`).
- **Much faster monsters.** Hoarclaw: jumpBoost 1.9, speedBoost 1.6. Broodpincer: 8 m/s walk, 6.8 m/s jump,
  quicker acceleration. Both stay faster than survivors.
- **Broodpincer: tap A throws the web ball, hold A shoots a web rope** and swings on it (pendulum physics, reels in,
  keep your speed when you let go). The rope is a twisted three-strand silk mesh with loose fibres and a twang, and
  leaves a small web where it sticks (BtmWebRope). Everyone sees it.
- **Broodpincer crawls on walls and ceilings** while you hold both triggers (C with no headset); the model lies flat
  on the wall and its legs plant on it, on every headset.
- **No more shaking when you pick someone up:** a held / knocked survivor's solid body is off, and a monster ignores
  survivors' bodies (they fought the monster's hand). The held survivor glides after the hand instead of snapping.
- **Monsters stop falling through floors:** the joystick mover lifts you back on top of any floor you sink into, and
  fast moves are swept so the head can't pass through a floor or wall in one frame.
- **No more black squares:** every Be the Monster particle (blood, snow, sparks, dust, mist, frost) uses a new soft
  round particle shader (Resources/SnowmanImprection/BtmParticle.shader) instead of untextured opaque materials.
- **Cheese-pull finishers** (BtmCarnage): grab a held survivor with your other hand and pull. Everyone sees the arm,
  head or (lower body) both halves stretch away with gooey strands of snow and blood that sag, thin and snap one by
  one, then tear. The pieces are made from the victim's own snowman in their colour: a headless body and a loose
  head, an arm, two halves cut down the middle with a red torn face. They stay in the monster's hands while it
  grips and fall with physics when it lets go. Blood is solid glossy drops that splat where they land.
- **Punches dent the snowman's mesh** (BtmSnowmanMesh) instead of sticking cracks on it.
- **Both arms gone for 20 s: they grow back** with an elastic pop and a puff of snow.
- **Voices:** monsters sound deep; to a monster, everyone else sounds high (VoiceChat.PitchFor, a pitch shifter on
  each remote voice). **Snowmen's eyes bulge with how loud they talk.**
- **Ping every minute.** **Hunt length:** 2 minutes under 5 players, 4 minutes with 5 or more.
- The Snowman Player model's meshes are imported readable now (needed for the dents, eyes and pieces); the import
  settings version is bumped so Unity re-imports it.

## 0.32.1 - 2026-12-18
- **Hat and mittens now change colour** with the lobby computer's Color tab. The colour multiplies the
  material's texture: the snow texture is white so it worked, but the hat's felt texture is near-black and the
  mittens' knit texture is red, so the hat stayed black and the mittens stayed red. SnowmanAvatar.SetColor now
  gives tinted hats and mittens a grey copy of their texture (same felt/knit pattern, made once at runtime).
  Works for your own snowman and other players'.

## 0.32.0 - 2026-12-18
- **Killed monsters come back.** Every monster that can be killed (all Slushcrawlers and Broodpincers placed
  by Build Game Scene) respawns at its spawn point 90 s after it died, but only while no living player is within
  40 m of that spawn. Runtime/Monsters/MonsterRespawner (on "Monsters/Monster Respawner"; respawnDelay,
  safeRadius) works in multiplayer: the headset that runs it decides, and every headset (late joiners too) swaps
  the corpse for a fresh copy with the same network id. Zombies made by infection don't come back.
- **10 more zombies in the forest** (16 in the snowy forest now), spread over open snow far from the tower.

## 0.31.0 - 2026-12-18
- **Silver ore is now iron ore.** Models, dropped item, sounds and names are renamed (Ore_Iron_*), the iron is
  recoloured dark steel grey with a warm glint, and it has a heavier, duller clank when you hit and break it.
  Saved silver counts move over to iron the first time the game loads (OreInventory). OreKind.Silver is now
  OreKind.Iron (same value, so the network stays compatible); OreField.ironHits keeps the old silverHits value.
- **Press grip once to pick something up, press again to drop it.** No more holding the grip the whole time
  (every Grabbable: pickaxe, torch, ore). The mitten stays closed around what it holds. A drop still keeps the
  hand's speed, so you can throw. SnowmanAvatar.LeftGrip / RightGrip are the raw grip buttons; LeftFingers /
  RightFingers are the mitten pose (closed while HoldingLeft / HoldingRight).
- **Ore drops no longer vanish when you touch them.** They are items you pick up with the grip (Grabbable),
  carry, throw and put down. Everyone in the room sees who holds one and where it lands; nobody else can take it
  while it's held or flying. A piece disappears 5 minutes after it was last let go of (never while held). For the
  shop: OreItem.All, item.Kind, item.Collect(toInventory) removes it for everyone.
- Ores sold in the shop box disappear for everyone (OreItem.ForgetSold removes them through the ore field).

## 0.30.0 - 2026-12-18
- **Shop TV with SHOP and SELL tabs.** The dispenser's small screen is now a big TV on a stand to the LEFT of the
  shop box. Poke the tabs at the top with a mitten. Your coins show in the top right.
  - SHOP: < and > pick the item, DISPENSE makes it in the box (items with a price now cost coins).
  - SELL: OPEN DOOR slides the box's door up. Put ores and tools inside and let go; the TV shows what's inside and
    what it's worth. SELL & CLOSE shuts the door and pays you (it also sells by itself after 60 s open).
    SELL POCKET ORE sells the ore you already collected. Held or back-stashed tools are never sold. Sold tools
    disappear for everyone (NetItem.DestroyEverywhere).
  - Prices (Shop Box component): carbon 2, iron 5, gold 12 coins each. A tool pays its Sell Price; -1 = half its
    shop price, so the free pickaxe and torch pay 0 (stops free-tool coin farming). Change them in the inspector.
- New Wallet (coins, saved on the headset like the ore counts). The computer's SHOP tab uses it too.
- **Run Build Game Scene again** to move the screen.

## 0.29.0 - 2026-12-18
- **Tools are shared with everyone in the room.** The pickaxe and the torch (NetItem on their prefabs) are no
  longer only on your headset: when you take one out of the shop box, everyone gets it. Everyone sees it in your
  mitten, on your back or lying where you dropped it, and anyone can pick it up when it's lying around (or still
  in the box). Whoever grabbed it last runs it. If two players grab it at the same moment, one wins and the other
  hand lets go. Late joiners get every item, and when a player leaves, what they had drops where they were.
  Tools held or stashed by another player can't be taken off them. Leaving a room or joining another one
  (or switching game mode) removes all tools, yours included; buy new ones in the new room.
- **Back stash.** Let go of a tool with your hand behind your shoulder and it clips onto your back (left hand over
  the left shoulder, right hand over the right, so two tools fit). Reach over your shoulder and grab to take it
  back. Other players see the tools on your back. (SnowmanAvatar.BackAnchor; Grabbable gains Locked, LastHand and
  grabRadiusBonus.)
- New network message 10 (Item). **Run Build Game Scene again** (it rebuilds the pickaxe and torch prefabs with NetItem).

## 0.28.2 - 2026-12-18
- **Mine walls are natural stone and rock, not bricks.** The mines' tunnel and room walls used the new "stone
  blocks" texture, which looked like a brick wall. They now use a new CaveStone texture: lumpy rocks of different
  sizes with warped, uneven edges, bedded in rough rock with cracks and iron stains (normal-mapped). The mines'
  outer rock (which used the frosty outdoor cliff texture) now uses the cave rock texture too. Only built stone
  (the boss door frame and the crystal cave pedestal) keeps the blocks. **Run Build Game Scene again.**

## 0.28.1 - 2026-12-18
- **Your snowman's body turns with your head.** The body used to lag behind and only turn once your head was 60°
  off; now it always faces where you look (SnowmanAvatar: Max Neck Twist 0, Body Turn Speed 1440).
- **Other players are solid.** Every other player's snowman has a solid head and body (two spheres on a new
  PlayerBody layer that follow the model), so you bump into them, can climb on them and stand on their heads.
  They turn off while that snowman is hidden (they're the monster, eliminated or blocked). Monster AI, monster
  sight, nav mesh baking and the ambience ignore the PlayerBody layer, so nothing else changes for them.
  Set Up Project For VR / Build Game Scene adds the layer.
- **Faster running.** Gorilla arm launches are stronger: top speed 6.5 → 7.8 m/s, launch multiplier 1.1 → 1.25.
  Be the Monster's gorilla-arm monsters scale on top of this, so they stay faster than survivors.
- **Much quieter game.** Everything the game plays (sound effects, ambience, monsters, jumpscares, heartbeat) is
  at 35% of its old loudness (GameSounds.MasterVolume, applied to the AudioListener). Voice chat is boosted back
  by the same amount, so other players sound as loud as before.
- **Run Build Game Scene again** (it rebuilds the remote player prefab and player settings).

## 0.28.0 - 2026-12-18
Be the Monster, round 2. **Run Build Game Scene again after updating** (it rebuilds the lobby, the three maps, the
new textures and the monsters). Details in Docs/BeTheMonster.md.
- **No ready button, no monster reveal.** As soon as 2 or more players are in, a **voting tower** in the middle of the
  lobby runs a 10 s **map vote**, then a 10 s **mode vote**, then a 10 s countdown: the round starts 30 s after the
  second player arrives. Nobody is told who the monster is. (BtmVoteHub replaces the old main menu and map boards.)
- **Three modes:** Regular; **Shapeshifter** (the monster spawns with the survivors disguised as a snowman and swaps
  form with the flashlight button); **Infection** (whoever a monster kills gets up as a monster).
- **Monster bodies driven by you, no canned animations** (MonsterRig): arms are two-bone IK to your hands, fingers and
  pincers close with your grip, the body leans to keep its head at yours, Broodpincer's eight legs step by
  themselves on the ground. You look out of its eyes.
- **Faster monsters:** Hoarclaw launches 60% harder with 40% more top speed than a survivor; Broodpincer walks
  4.6 m/s (was 3.1) and jumps 5.6 m/s (was 3.4), jump is now X.
- **Abilities on A (the button below the flashlight):** Hoarclaw's **frost patch** freezes the ground around it and
  slows survivors on the ice; Broodpincer's **web shot** fires from its right pincer, takes one heart and ragdolls the
  survivor. Host-checked cooldowns and hits.
- **Night vision for monsters**, and monsters have no flashlight.
- **Pinger:** every 20 s everyone sees where people are through walls for 4 s: survivors blue for everyone, the
  monster red for survivors.
- **Gore:** wet sprays, mist, fountains from wounds, torn arms / heads / halves of the body with blood trails, chunks,
  pools and splats, blood stains on everyone nearby, new wet sounds. A torn-off **arm is useless**; with **both arms
  gone you can't move**. Punched snowmen show **visible wounds**. Other players' hearts are hidden.
- **Fixed:** the red screen stayed after you died.
- **Lobby:** the monster selector is now a big **glass tube** with your monster turning inside it; tables, chairs,
  sofas, vending machines, benches, a hoop with balls to throw, a can pyramid; the computer is solid; **no shop** in
  Be the Monster (no pickaxes in rounds). The lobby computer is solid in the main game too.
- **Maps:** the Foundation is open rooms round a huge atrium instead of long corridors (114 x 96 m); the Forest is
  200 m across (was 360) and the Cave about 180 m (was 260), so people are found; new 512 px textures with colour and
  normal maps; better lighting (sky/ground ambient per map, moonlight in the Forest, crystal lights along the cave
  tunnels, lanterns along the forest trail); thicker floors and a rescue if your head is stuck inside something or you
  fall out of the map.
- Round state version 2 (new fields: mode, votes, lost arms, disguise, respawns). Still `NetMsg.BeTheMonster = 9`
  relayed as bytes, so the lobby server, LocalLobbyServer and the Pi installer don't change.

## 0.27.0 - 2026-12-18
Survival mode update. **Run Build Game Scene again after updating** (it makes the new textures, trees, webs and
the dispenser screen, and sets up the monsters with the new settings).
- **Dispenser screen.** The shop box (dispenser) has its own screen on a post at its front left corner: poke
  **<** and **>** with a mitten to pick an item and **DISPENSE** to get it, no need to scroll the lobby computer down
  to its SHOP tab (that still works too). New item: a **torch** (free) whose flickering flame lights up the caves
  around you as you carry it.
- **Broodpincer spider:** faster (chases at 8 m/s instead of 6.3, hunts at 2.2, roams at 1.6). Every 16-32 s while it
  roams or hunts it stops and spins a **sticky web** on the floor (playing its WebSpit clip), and while it chases
  someone it can see it spits one at their feet every 9 s. Touch a web with your body, head or a mitten and you're
  slowed to a crawl (your launches are capped at 1.1 m/s) while you touch it and a moment after, with a buzz. Webs
  fall apart after 2.5 minutes; each spider keeps at most 6. Synced: everyone sees the same webs
  (BroodpincerWebSpinner, SpiderWeb, WebSlow).
- **Broodpincer jumpscare fixed:** the spider came out 1.8x too big in the jumpscare (the model's scale times the
  player size), so its head lunged past your eyes and you saw legs, insides or nothing. It now has its real size,
  and its eyes are kept in front of you for the whole clip (`realSize` + `followFace` on the jumpscare).
- **Slushcrawler zombie:** a bit faster (chases at 2.5 m/s instead of 1.8, wanders at 0.8) and **one slam kills**,
  even with health upgrades (`oneShot` on SlushcrawlerAttack).
- **More webs in the mines:** silk webs stretched across the upper corners and under the ceilings of the mines'
  rooms (about half the upper junctions, most deep-level rooms, and lots in the spider nests, some on the floor).
  Decoration only; only the spiders' own webs are sticky.
- **New textures for the mines, caves and snowy forest.** Detailed seamless 512 x 512 textures with normal maps,
  made by Build Game Scene (SurvivalTextures): layered rock with strata, cracks and iron stains for the mine walls
  and ceilings, gravel for the floors, stone blocks, granite, timber beams, soft drifting snow with sparkles for
  the ground, frosty cliff rock, bark and snowy pine needles. The lobby keeps its own look.
- **Lighting and fog per area** (SurvivalAtmosphere), blended over 2 s as you walk between areas:
  forest = brighter cold moonlight, blue sky light from above and pale snow light from below, light blue mist;
  mines = no moonlight underground (it used to light the caves through the rock), a dim warm ambient so the rock
  shows, thick dark dust and a soft warm glow around you so nearby walls read; boss arena and crystal cave = cold
  purple; lobby = warm and clear.
- **Snowy forest:** 110 more pine trees (snowy tiers, climbable trunk and crown) spread over the open snow away
  from the tower and the mines entrance, and the map's own trees use the new bark and needles. **5 more zombies**
  in the forest (6 in all): at the other two forest monster spawns and 3 on open snow far from the tower.
- **Stuck in the floor:** new FloorRescue on the player. If your head ends up under a floor (a ray up from your
  head hits the back of a surface facing up) for half a second, you're lifted onto that floor; if you fall out of
  the map you go back to the spawn. Works with 0.26.3's stuck-hand fix.

## 0.26.3 - 2026-12-18
- **Hands no longer get glued to the floor.** Gorilla Locomotion only let a stuck hand go when nothing was between your head and your real hand, so a hand pushed into the floor, wedged in a crevice (rocks, tree trunks, rails) or caught between two overlapping surfaces stayed stuck. Now a hand is also let go when it is inside a collider, or when your real hand has stayed more than `stuckReleaseDistance` (0.5 m, scaled by PlayerSize) away for `stuckReleaseTime` (0.3 s). It goes back to the furthest free point between your head and your hand, so it can't end up through a wall or floor. Both settings are on the GorillaLocomotion Player component.
- Map v6: the snow ground poked 12 cm up through the floor of the mines entrance tunnel, which made a hand trap right at the entrance. The ground under the tunnel is lowered.

## 0.26.2 - 2026-12-18
- **Fix: in some rooms one player couldn't see another** (A sees C, but C doesn't see A), while everyone else
  looked fine. Three causes in the headset-to-headset links (PeerMesh):
  - A link counted as "direct" as soon as the other headset's packet arrived, even if that headset's router
    blocked our packets back. Now it only goes direct once a punch has gone both ways (an ack came back);
    otherwise both sides use the lobby server's relay.
  - A direct link that stops working later (router reset, Wi-Fi change) now falls back to the relay after
    3 seconds instead of silently sending into nothing.
  - A player who went quiet for 10 seconds (headset off, Wi-Fi drop) was removed for good on that headset
    only. Now the link reconnects by itself; only the lobby server removes players who really left.
- Reliable messages (mic state, colours, events) keep retrying for 15 seconds instead of 25 quick tries.
- No server or protocol change; works with players on older builds.

## 0.26.1 - 2026-12-18
- **Fix: builds failed to load the Be the Monster scene** ("level1 is corrupted! Position out of bounds"). The three
  lobby boards were three MonoBehaviours in one file (BtmMenus.cs); Unity only finds a scene component's script in a
  build when the file is named after the class. Now BtmMainMenu.cs, BtmMonsterSelector.cs and BtmMapSelector.cs
  (BtmMainMenu keeps the old file's GUID, so scenes built with 0.26.0 keep that board).
- Build Game Scene keeps the shaders the menus, HUD and effects use at runtime in the build (an inactive
  "Shader Keep-Alive" object), so they aren't stripped from players.
- **Run Build Game Scene again, then build.**

## 0.26.0 - 2026-12-18
- **Be the Monster is playable.** The Be the Monster scene is now a full multiplayer mode: one player is picked to be
  the monster and hunts everyone else; survivors run, hide, slam blast doors and try to last until the timer runs out.
  Details and tuning: Docs/BeTheMonster.md.
- **Rounds.** Lobby → press PLAY (ready) → 10 s countdown once 2+ players are ready → teleport to the voted map
  (survivors together, the monster in its den on the far side) → 15 s head start (the monster is held in its den) →
  4-minute hunt → the round ends when every survivor is out (monster wins) or time runs out (survivors win) → a
  victory announcement → everyone back to the lobby. A monster or every survivor leaving also ends it.
- **Fair monster pick.** Who becomes the monster is a weighted draw on the round's host: never been the monster =
  highest weight, the weight grows with every round since you last were, and last round's monster is skipped while
  anyone else is there. Your monster choice (below) is what you play as when you're picked.
- **Two monsters, selectable on the lobby's monster board** (saved between sessions):
  - **Hoarclaw** – gorilla arm movement (the normal movement, launches 30% harder), icy talons on your hands.
  - **Broodpincer** – joystick movement: left stick walks (smooth acceleration, collides with walls, steps up
    ledges), right stick turns smoothly, A jumps; pincers on your hands.
  Others see the monster's model (with its animations and sounds) where your snowman would be.
- **Combat.** Punch survivors with your real hands (only fast swings count, one hit per touch): each punch knocks the
  survivor down for 2.5 s; the third eliminates them. Grab a survivor with the grip and carry them; let go to throw.
  While holding: tear with your other hand on their body (limb) or head (head), or slam your hand into the floor
  (full body) for a finisher: a stylised snow-burst with flying snowball pieces, no gore.
- **Blast doors (Foundation).** 8 doors with a big button on both sides: survivors press it to close the door and
  again to open it. The monster can't use buttons; it punches the door (harder punches do more) until it dents,
  flickers and falls out of its frame, open for the rest of the round.
- **Three maps, voted for on the lobby's map board:** Foundation (underground containment facility, 174 x 156 m),
  Forest (360 x 360 m night forest, survivors' camp and the monster's den ~350 m apart) and Cave (260 x 260 m cave
  system with a chasm, lake, crystal hall, shortcuts and hidden crawlways). Each has its own fog, light, ambience,
  random sounds and reverb.
- **Lobby boards and HUD.** Main menu (title, PLAY, players, round status), monster selector (spinning model previews,
  movement type, description) and map vote (live preview pictures). In-game: a wrist watch with the timer, your role,
  survivors left and your hits, a floating announcement panel, a red vignette when hit.
- **Multiplayer.** The round's host decides everything (roles, hits, grabs, finishers, doors) and sends the state to
  everyone; late joiners get the current round and wait in the lobby; if the host leaves the next player takes over.
  Uses a new headset-to-headset message (NetMsg.BeTheMonster); the lobby server only relays it, so the server, the
  in-editor LocalLobbyServer and the Pi installer don't change.
- New sounds (49) made by SourceArt/Sounds/make_btm_sounds.py. Maps, meshes and textures are generated by Build Game
  Scene (Assets/SnowmanImprection/BtmMeshes and BtmTextures). **Run Build Game Scene again after updating.**

## 0.25.0 - 2026-12-17
- **Ores in the deep mines.** Carbon, silver and gold ore rocks grow on the walls of deep levels 1-3 (the map's 237
  OreSpawn markers, about 70% of them filled at a time), rolled by rarity per layer:
  layer 1 = mostly carbon (80%) with a bit of silver (20%); layer 2 = more silver (55%), less carbon (35%), a tiny bit
  of gold (10%); layer 3 = lots of gold (45%) and silver (40%), few carbon (15%). Each ore is level 1 (55%), 2 (30%) or
  3 (15%): level 1 is a rock with a little ore, level 3 a whole cluster. Weights are on the Ores object (OreField).
- **Only the pickaxe breaks them.** Hits needed: carbon 3/6/12, silver 5/10/15, gold 6/12/18 (level 1/2/3). Each ore
  has its own hit sound (carbon: dull crumbly crunch, silver: high bright clink, gold: warm lower ring) and break sound.
- **Ore items.** A broken ore drops as many items as its level (1, 2 or 3). Touch one with a mitten to pick it up
  ("+1 Gold ore (4)"). Counts are kept in `OreInventory` (saved between sessions) for the shop to use later.
- **Respawn.** 5 minutes after an ore breaks, a new one is rolled on an empty spot of the same layer.
- Multiplayer: one headset decides spawns, hit counts, breaks and who picked up an item; everyone sees and hears it.
- New sample **Ores** (Samples~/Ores, Quest models used in the scene). Sounds made by SourceArt/Sounds/make_ore_sounds.py,
  models by SourceArt/Ores/build_ores.py. Run Build Game Scene again after updating.

## 0.24.0 - 2026-12-17
- **Forest ambience.** A looping haunted-forest ambience plays outside in the snowy forest below the lobby tower and
  fades out over 2.5 s when you go up into the lobby or into the mines (where the mines ambience takes over). Silent
  in the lobby, the boss arena and the crystal cave. MinesAmbience is now Runtime/Audio/AreaAmbience, which runs both.
  It plays Resources/SnowmanImprection/Sounds/ForestAmbience if there is one (drop your own ForestAmbience.ogg in
  Assets/Resources/SnowmanImprection/Sounds/), else a built-in generated wind-in-the-pines loop.

## 0.23.0 - 2026-12-17
- **Mines ambience.** A looping cave ambience plays everywhere in the mines (entrance hall, upper tunnels, The Drop
  and all 3 deep levels) and fades in and out over 2.5 s as you cross in or out. It's silent in the lobby, outside,
  in the boss arena and in the crystal cave. Runtime/Audio/MinesAmbience works out where you are from the map floor
  under your head (by piece name) and starts by itself, no scene rebuild needed.
  It plays Resources/SnowmanImprection/Sounds/MinesAmbience if there is one (drop your own MinesAmbience.ogg in
  Assets/Resources/SnowmanImprection/Sounds/), else a built-in generated cave rumble (Mines_AmbienceFallback).

## 0.22.2 - 2026-12-17
- Built PC game starts in VR more reliably (Runtime/VRStartup). A build uses the PC's default OpenXR runtime,
  not the editor's Play Mode Headset choice, so on a PC whose default isn't SteamVR a Steam Frame started flat.
  Now: if SteamVR is running the game uses SteamVR's runtime; if VR still fails it tries SteamVR, then keeps
  retrying for 60 s (desktop controls switch off when the headset comes up). Launch options -steamvr / -defaultxr.

## 0.22.1 - 2026-12-17
- **The pickaxe no longer goes through the floor while you hold it.** Held items used to be teleported to your mitten
  with their colliders turned into triggers. Now they are pulled to the mitten by physics with solid colliders, so they
  stop at the floor and walls (if your hand gets more than 1.2 m away it jumps back into your hand). While held they are
  on the Ignore Raycast layer, so arm locomotion can't climb on them, and they don't bump your own body.
- The pickaxe has a capsule collider along the handle and a box round the head instead of one convex hull.
- Fix: the pickaxe was inside out (some faces pointed inwards). Pickaxe.fbx is re-exported with every face outwards.
- **Text no longer shows through walls and objects.** Unity's font material ignores depth; every TextMesh (Snowman OS
  screen, name tags, pedestal labels) now uses a depth-tested text shader (Resources/SnowmanImprection/DepthText.shader).
- Run Build Game Scene again after updating so the pickaxe prefab gets its new colliders.
## 0.22.0 - 2026-12-17
- **The pickaxe is a weapon: 10 damage per hit.** Swing the shop's pickaxe into a monster and the prong that touches
  it hurts it (`Runtime/Combat/PickaxeWeapon`). It has to be a real swing (prong moving 1.2 m/s or faster), and each
  monster can be hit once every 0.35 s. The controller buzzes on a hit. The headset holding the pickaxe finds the spot
  on the monster's skin, and the damage goes to whichever headset runs the monster, so it works in multiplayer.
  A Slushcrawler (20 health) dies in 2 hits.
- **Broodpincer spider: 150 health and a death.** 15 pickaxe hits kill it. The model has no Death clip, so
  `BroodpincerDeath` makes one: it drops off the wall or ceiling, flips onto its back on the floor, and curls its
  legs and pincers in with a few last twitches. The corpse stays 30 s. Its AI and pincers stop when it dies.
- **Hit reactions for the zombie and the spider** (`MonsterHitReaction`, on every headset): the part you hit snaps
  away from the blow and wobbles back, the body jolts and is shoved along the swing, and the whole rig shudders for a
  moment. It plays on top of whatever they're doing (crawling, skittering, attacking) and is aimed: hit it from the
  left and it recoils to the right.
- **Wound holes where the pickaxe hits:** small bloody holes with drips running down on the spider, dark slushy
  holes with cracks on the zombie. They stick to the body part that was hit and move with it (up to 30 per monster).
  Drawn in code with a new lit decal shader (`Resources/SnowmanImprection/Wound.shader`), so blood isn't glowing in
  the dark mines. Everyone in the room sees the same holes.
- Run Build Game Scene again after updating (it adds these to the pickaxe and the monsters).

## 0.21.0 - 2026-12-17
- **Sounds.** All made from noise and oscillators by SourceArt/Sounds/make_sounds.py (no recordings, free to ship),
  in Runtime/Resources/SnowmanImprection/Sounds. Everything is 3D and fades to silence at its range.
  - **Slushcrawler zombie:** wet breathing + gurgling while it wanders, random moans, a screech when it starts
    chasing you, a snarling loop while it chases and slushy drags as it crawls (paced by how fast it really moves).
  - **Broodpincer spider:** quiet chittering when idle, clicking leg taps when it walks (fast clatter when it runs),
    a hiss when it spots you and a mandible-clatter loop while it chases.
  - Monsters add MonsterSounds by themselves. Every headset plays them from the synced mode and position, so
    everyone hears the same monster. Dead monsters go quiet.
  - **Lobby computer keys** click (big keys a bit deeper). **Shop box** whirs and rattles while it makes the item,
    then dings and the shutter rolls up.
  - **Hands hitting the ground:** snow crunch, rock knock or wood thud (guessed from what you touch), louder the
    harder you hit. Other players' hand taps are heard too: the pose flags byte now carries which hands touch
    (bits 1-2; older builds ignore them). NetPlayer adds HandTapSounds by itself.
  - No need to rebuild the scene.

## 0.20.3 - 2026-12-17
- **The deepest mine level (3) is more dangerous:** a second Broodpincer and 5 Slushcrawlers. Build Game Scene puts
  them in level 3's rooms (Patrol_Deep3_* markers): the spider in the room furthest from the landing and the first
  spider, then the zombies spread out away from the landing and both spiders. The new spider is a level 3 spider, so
  it never leaves that level. Run Build Game Scene again after updating.

## 0.20.2 - 2026-12-17
- **3 Slushcrawlers on deep mine level 2** (the second level below The Drop). Build Game Scene puts them in that
  level's rooms (Patrol_Deep2_* markers), as far from the landing spot and from each other as possible. Each has the
  full chase AI, 20 health and infection, and they crawl on the monster NavMesh, which covers the deep levels.
  Run Build Game Scene again after updating.

## 0.20.1 - 2026-12-17
- Fix: a Broodpincer on the ceiling above you spun round on the spot instead of coming for you. It kept re-planning
  a path to the ceiling point it was already standing on and turned towards each tiny hop. Now it ignores points it is
  already on and stares at you when it has nowhere to go.
- When it sees you below it, it crawls across the ceiling until it is right above you and jumps down onto the floor.
  If it can't get closer across the ceiling (a hole or a ledge), it jumps down anyway. It still never lands outside
  its own level.

## 0.20.0 - 2026-12-17
- Every jumpscare now plays Anthony's new hit sound (`Runtime/Resources/SnowmanImprection/JumpscareHit.wav`). PlayerDeath
  uses it for every monster (**Same Sound For Every Jumpscare**, on by default; turn it off to let a monster's own
  DamageDealer sound win). Scenes built before this also get it: an empty **Default Scream** loads it from Resources.
  The old built-in synth scream is only a fallback now.
- The Broodpincer spider's jumpscare works like the Slushcrawler zombie's: the view goes pure black, the camera draws
  only the jumpscare, and the spider lunges out of the dark at your face playing its new `Jumpscare` clip (fangs
  spread, pincers snapping, front legs raised), lit from below and aimed at its new `EyeCenter` bone. Before, it used
  the generic in-world jumpscare, shrunk to 1.1 m in the dark mines, so you heard it but barely saw it. Brought over
  from PR 21 (new `BroodpincerJumpscare`, new Broodpincer .glb files with the clip); PR 27's 100-damage pincer AI is
  kept, PR 21's 50-damage touch hitbox is not.
- Jumpscare aim fixed at 1.8x player size (the face offset was divided by the player size twice), for both monsters.
- Respawn drift fixed: if you were moving when you died, you kept getting pulled that way after respawning. Gorilla
  Locomotion's averaged hand speed was never cleared on teleport, so the old run stayed in it for good and every hand
  touch pushed you in that direction. Teleport and the end of the death freeze now clear the speed, the averaged
  velocity, the hand contacts and the hand/head position history (`ArmLocomotion.ResetMomentum`).

## 0.19.0 - 2026-12-17
- New game mode: **Be the Monster**. A BE THE MONSTER pedestal stands in the lobby (open floor south of the computer
  corner, facing the spawn) with a small ShardBorn floating and turning above it. Poke JOIN with a mitten to go to
  the new scene `Assets/Scenes/SnowmanImprection_BeTheMonster.unity`.
- The Be the Monster scene is a closed box room (24 x 24 m) with the lobby computer running Snowman OS, its shop box,
  and a SURVIVAL pedestal (snowman figure) whose JOIN takes you back to the main game. The monster gameplay itself
  is not built yet.
- You keep your room code across modes, but every mode has its own rooms: code ABC in Survival and code ABC in Be the
  Monster are different rooms, so you only play with people in the same mode. Quick join and the public room list
  stay inside your mode. The Room tab shows "(MONSTER MODE)" in the monster scene.
- Code: `GameMode` + `SnowmanNetwork.SetMode` (rejoins the same code in the new mode), `GameModeScene` (one per scene),
  `ModePedestal` + `PedestalButton`. Lobby protocol: join/quickjoin/list take an optional `mode` (0 = Survival);
  older builds without it stay in Survival. Lobby server 1.1.0 and the in-editor LocalLobbyServer both support it.
  **Update the lobby server on the Pi** (snowman-lobby installer 1.1.0), or Survival and monster players with the
  same code share a room.
- Build Game Scene now builds both scenes and puts both in Build Settings (main scene first).

## 0.18.2 - 2026-12-17
- Monsters start a chase only when they actually SEE you: new MonsterSight casts rays from the monster's eyes to your
  head, chest and hips, and you must be inside its view with nothing in between. Being close no longer starts a chase,
  so a player behind a wall or behind the monster's back is safe however near they are.
- Broodpincer uses it (feelRange removed; sight rays reach 60 m down a tunnel). Hearing a runner still only changes
  its hunting route, never starts a chase. The Slushcrawler zombie keeps its range-based senses, as asked.

## 0.18.1 - 2026-12-17
- Snowman body tips with your head: look down and the body swings back behind you, so you don't see it below you
  (Anthony's sketch). Looking up swings it a little forward. Only the model moves; the head and body colliders,
  hitboxes and locomotion are unchanged. Tune with **Body Follows Look Down / Up** on SnowmanAvatar.

## 0.18.0 - 2026-12-17
- **Shop**: a new SHOP tab on the lobby computer (above Credits) and an industrial **shop box** standing on the floor to the left of the computer desk: steel plates with rivets, hazard stripes, side vents, a pipe, a warning beacon and a green ready light (1.6 x 1.5 x 2.2 m, a bit taller than the snowman). Buy something and the box shakes, the beacon flashes and the steel shutter door slides UP: the lower panel picks up the upper one and both stop inside the housing above the opening, below the roof. The item is standing inside. Take it out and the door slides back down a few seconds later.
- One item for now: a **pickaxe**, free. Squeeze the grip with a mitten on it to pick it up, let go to drop or throw it (`Grabbable`). Each player gets their own pickaxe (not synced over the network yet).
- New files in the Lobby Computer sample: `ShopBox.fbx`, `Pickaxe.fbx`, `Textures/T_ShopSign.png`, `T_ShopMetal.png`, `T_Hazard.png`. Run Build Game Scene again to get the box; it makes `Assets/SnowmanImprection/Pickaxe.prefab`.
- `ShopBox.items` lists what the shop sells (name, price, description, prefab). Prices above 0 say "can't afford" until there's money in the game.
## 0.17.0 - 2026-12-17
- **Broodpincer AI.** Each spider lives on its own deep mine level and crawls over the floor, up the walls and across
  the ceiling of that level's rooms and tunnels. It never leaves its level: it only moves over its own level's
  "surface map", never steps over a drop-shaft hole, and ignores players who aren't on its level.
  - Hunting (it hasn't seen you): it knows roughly where you are and creeps towards you at walking pace. If you're
    3 or more rooms away it takes the longest way round (the route through the most rooms, no room twice), then
    comes the short way. Hearing someone run nearby makes it stop taking the long way.
  - Chasing (it has seen you): it runs at its Skitter speed (6.3 m/s), straight across the floor when you're close,
    and drops off the ceiling onto you when you walk underneath. It gives up after 5 s without seeing you.
  - Pincer strike: 100 damage when a pincer snaps shut near you (players start with 100 health).
- New scripts in Runtime/Monsters: BroodpincerAI, BroodpincerAttack, SpiderSurfaceGraph. Every number is editable in the
  Inspector. Select a spider in Play mode to see its crawl points (green floor, blue ceiling, yellow walls) and its path.
- Build Game Scene sets the spiders up (level from the `SpiderSpawn_Deep<n>` marker name), so run it again after updating.
## 0.16.0 - 2026-12-17
- **Zombies spread.** When a Slushcrawler kills a player, every headset plays the infection cutscene where the zombie
  is (it drags the player down and bites, the player melts, a new zombie rises and rips off its own arm), then a new
  Slushcrawler with the full chase AI crawls off from where it rose. No cap: kill them instead (SlushcrawlerSpread).
- **Zombie health: 20.** New MonsterHealth (networked): weapons call `Damage(amount)` from any headset, the headset
  running the zombie subtracts it and tells everyone; at 0 it plays its Death clip, stops, and disappears after 6 s.
- NetEntity now lets several scripts on one object share its state and events (AI + health + spreading).
- Build Game Scene adds health + spreading to the Slushcrawler and an inactive "infection template" copy that new
  zombies are cloned from. Run Build Game Scene again after updating.
- Known limit: players who join a room later don't see zombies that spawned before they joined.

## 0.15.4 - 2026-12-17
- Snowman model: mittens were inside-out (faces pointing inward), so they looked see-through in Unity. All faces now point outward.
- The snowman's body follows your head again and the stick arms reach your mittens. Unity's "Strip Bones" import option
  was deleting the snowman's helper bones (eye point, wrists, closed-mitten poses), which switched SnowmanAvatar off.
  The model now always imports with Strip Bones off. Mesh objects are renamed `Mesh_*` so they never share a name with a bone.
- Run Build Game Scene again (it replaces the old sample copy).

## 0.15.3 - 2026-12-17
- Fix: the Slushcrawler slid around in one pose instead of playing Crawl. glTFast imports .glb clips for Mecanim but
  never saves an Animator Controller, so asking the Animator to play "Crawl" did nothing. New MonsterClipPlayer plays
  the model's clips directly (smooth cross-fades, no controller needed); the AI, the Attack slam and the jumpscare use
  it. Build Game Scene adds it with the clips from the model, so run Build Game Scene again after updating.

## 0.15.2 - 2026-12-17
- Map v6: three spider spawn markers, `SpiderSpawn_Deep1`, `SpiderSpawn_Deep2` and `SpiderSpawn_Deep3`, one on each deep mine level and none on the upper mines. `MonsterSpawn_Mines_B_Deep2_Spider` is gone.
- Build Game Scene places a Broodpincer at every `SpiderSpawn_` marker (3 spiders). If an older map has none, it falls back to one spider at `MonsterSpawn_Forest_2`.

## 0.15.0 - 2026-12-17
- **Head flashlight.** Press B on Quest (right controller) or Y on Steam Frame (right controller, needs Valve's Steam
  Frame Controller profile; without it the Frame acts like Touch and B works) to switch a spot light on your head on
  and off. It points wherever you look. F does the same with the desktop test controls.
- HeadFlashlight (Runtime/Player): intensity 6 (capped at 20), 25 m range, 50 degree cone, warm white. Shadows are off
  by default and always off on Quest. FlashlightInput (Runtime/Player/Input) holds the bindings; Steam Frame's X is
  deliberately not bound.
- Multiplayer: on/off rides on the player pose as 1 extra byte after the mittens, so other players see your beam.
  Older builds ignore it.
- Build Game Scene puts the flashlight on the head camera and on the remote snowman's head.

## 0.14.1 - 2026-12-17
- **Snowman Map v6** (replaces v5): the mines entrance hallway now leads into **The Drop**, a big cavern with a pit and a winch frame. Jump down the pit to reach **3 new deep levels** (22 m drop each; a ladder beside every drop climbs back up). Each deep level is a 4x4 grid of 20 x 20 x 14 m rooms joined by 12 m wide, 9 m tall tunnels with loops, sized for the Broodpincer spider. The east tunnel from The Drop still leads to the upper mines, the boss door and the crystal cave.
- 237 `OreSpawn_L<level>_*` markers (dark rock bumps on the walls) for a future ore update, plus `OrePocket_*` dead-end rooms with extra ore spots. Other new markers: `TheDrop_Hub`, `DropShaft_*`, `Patrol_Deep*`, `Nest_Deep*`, `DeepSpawn_L3`.
- New `MonsterSpawn_Mines_A_Deep1` and `MonsterSpawn_Mines_B_Deep2_Spider`: Build Game Scene now puts Hoarclaw on deep level 1 and the Broodpincer spider on deep level 2.
- The monster NavMesh bake (Build Game Scene / Bake Monster NavMesh) covers every map collider, so it includes The Drop and the deep levels. Each deep level is its own NavMesh area, because the drops between them are pits.

## 0.14.0 - 2026-12-17
- **The Slushcrawler now hunts you** (Runtime/Monsters/SlushcrawlerAI). It wanders around its forest spawn, notices
  players it can see in front of it (20 m), anyone within 4 m, and anyone running fast within 10 m, then crawls after
  the closest one along the NavMesh with its Crawl clip (sped up to match: 1.8 m/s chasing, 0.6 m/s wandering).
  In reach it slams with SlushcrawlerAttack (50 damage). If it loses sight of you for 6 s it crawls to where it last
  saw you, looks around for 5 s, then goes back to wandering. It gives up on players it can't reach for 15 s (up a
  tree) and ignores anyone near the lobby spawn, so respawning is safe. Every number is on the component.
- Multiplayer: one headset runs it (NetEntity + AuthorityBalancer) and sends its position, mode and animation. Its
  attacks are sent to every headset; each one plays the slam and checks its own player, so a hit counts once and
  anyone in the way can be hit or dodge. If that headset leaves, another one carries on the chase.
- New MonsterNavMesh: Build Game Scene bakes the walkable area from the map's colliders into
  Assets/SnowmanImprection/MonsterNavMesh.asset (re-bake: Tools > Snowman Imprection > Bake Monster NavMesh). Without
  a bake it is built when you press Play.
- SlushcrawlerAttack measures distance to the player's head (where you really are in VR) instead of the rig root.

## 0.13.5 - 2026-12-17
- The real reason the keyboard (and other model fixes) never showed up: Unity won't import a sample when an older
  version's copy is already in Assets/Samples, so since 0.13.1 no update brought new models in. Build Game Scene
  now replaces the old copy (same as Update on a sample in the Package Manager window), so the fixed Lobby
  Computer, map and snowman come in. Old copies of each sample are deleted.

## 0.13.4 - 2026-12-16
- Build Game Scene could keep using the previous version's samples after an update that changed no scripts
  (Unity doesn't reload then, and the version was remembered from before). It now reads the version every time,
  so it picks the newest Lobby Computer, map and snowman. About (version) shows the right number too.

## 0.13.3 - 2026-12-16
- Lobby computer: the keys sit on the keyboard again. The FBX was exported with Blender's "Apply Transform"
  (bake space transform), which mangles objects under a rotated parent: the keys came out standing up and off the
  tray. Re-exported without it (checked in Blender: every key and the screen match the .blend exactly).
  Build Game Scene imports the new Lobby Computer sample automatically.

## 0.13.2 - 2026-12-16
- **Movement is now Another Axiom's Gorilla Locomotion** (the Gorilla Tag movement, MIT licence, in
  Runtime/Locomotion/GorillaLocomotion with its licence). Build Game Scene puts it on the Player with Another
  Axiom's own settings; PlayerSize scales them for the 1.8x snowman. ArmLocomotion now just hands it the rig
  and keeps the mitten rotation, haptics, respawn teleport and the desktop test controls working.
- Lobby computer fix: it now sits on the lobby desk the right way up. The map has both a desk mesh and a marker
  called "Lobby_Computer", and the desk mesh was picked (its origin is outside the lobby). The computer model
  also lost Unity's import rotation, which tipped the keyboard over.

## 0.13.1 - 2026-12-16
- Build Game Scene now always uses this version's map, snowman and monster samples. Before, if an older copy of a
  sample was already in Assets/Samples it skipped the new one, so updates didn't reach the scene (old snowman,
  old map without the wall fixes). The remote-player prefab is rebuilt every time too.
- New menu **Tools > Snowman Imprection > Update Snowman Imprection** downloads the newest package from GitHub,
  and **About (version)** shows which version you have.

## 0.13.0 - 2026-12-16
- **One build with everything**, ready to test: bigger snowman with textures (PR 4), lobby computer and
  Snowman OS (PR 6), release multiplayer (PR 7), press-Play setup (PR 8), Slushcrawler (PR 9), Hoarclaw (PR 10),
  Broodpincer (PR 11), health, death and upgrades (PR 12).
- **Steam Frame in Play mode**: Play goes through SteamVR when it is installed (Tools > Snowman Imprection >
  Play Mode Headset to switch to the system default, e.g. Quest Link). Set Up Project For VR offers once to
  install Valve's OpenXR Utilities and then turns on the Steam Frame Controller Profile (D-pad down = left thumb,
  A = right thumb). Menu: Install Steam Frame Controller Support.
- OpenXR dependency raised to 1.16.1 (Valve's package needs 1.16).
- Desktop test controls wait 3 s for a headset and hand control back if one starts later.
- Build Game Scene places Hoarclaw and Broodpincer in the Mines (models only).

## 0.12.0 - 2026-12-16
- New monster sample **Slushcrawler** (`Samples~/Slushcrawler`): the snowman player (new look, scarf and hat band) melted into a crawling zombie with a wide, jagged icicle-fanged grin. Its left arm is torn off (splintered stick stump in a torn, icy socket) and its right mitten holds the severed left arm by the broken end, so the left mitten at the far end reaches far in front of it.
- Exported at in-game size to match the 1.8x player (about 0.8 m high, 2.6 m long including the stolen arm; the glTF root carries the 1.8 scale).
- `Slushcrawler_PCVR.glb` (about 21k triangles) and `Slushcrawler_Quest.glb` (about 6.8k): one skinned mesh, 11 bones, clips Idle (2.4 s loop), Crawl (1 s loop, move it at 0.83 m/s), Attack (1.4 s, the slam lands at 0.57 s), Death (2 s) and Rise (3.5 s, a new zombie forms out of a puddle and rips off its own left arm).
- `Slushcrawler_Infection_PCVR.glb` / `_Quest.glb`: the infection cutscene with the zombie, a player snowman and the new zombie. Clip KillPlayer (3.2 s): hooked with the severed arm, dragged down and bitten. Clip PlayerTurns (6 s): the dead player melts and sinks into the puddle, a new Slushcrawler rises from it with its left arm still on, grabs that arm, wrenches it, rips it out of the socket and swings it round to hold it by the broken end. The Rise clip on the main model does the same rise and rip (3.5 s).
- `SlushcrawlerInfection` component (Runtime/Monsters): plays KillPlayer then PlayerTurns, fires onPlayerKilled / onZombieRisen and can spawn a real Slushcrawler prefab where the new one rose.
- **Slushcrawler fights** (needs the health system from 0.11.0):
  - `SlushcrawlerAttack`: when you're in reach it turns to you and plays its **Attack** clip. Damage only lands when the arm slams down (0.57 s in), and only if you're near where the mitten hits, so you can dodge. **50 damage** per slam (two slams kill), dealt through DamageDealer, so knockback, death and respawn work like the other monsters. Touching its body doesn't hurt.
  - `SlushcrawlerJumpscare`: when a Slushcrawler kills you, the camera shows only the Slushcrawler on a **solid black background** as it lunges at your face playing its new **Jumpscare** clip (rears up, arm raised over its head, head thrashing), lit by a cold light. PlayerDeath still plays the scream, fades out and respawns you; its red pulse is turned off during this one so the background stays black.
  - New clip **Jumpscare** (1.4 s) on the Slushcrawler models.
  - Build Game Scene places a Slushcrawler at the forest monster spawn with both components (50 damage).
- Source: `SourceArt/Slushcrawler` (build script, .blend, preview renders).

## 0.11.0 - 2026-12-16
- **Player health and death** (`Runtime/Combat`):
  - `PlayerStats`: one per player. Health (100 by default), max health, alive/dead, deaths, what hit you last, time
    alive, a short no-damage window after each hit and after spawning, optional regeneration. Your own headset owns
    your health and tells the room (new `PlayerStats` message); hitting another player sends the hit to their headset
    (new `PlayerDamage` message). `PlayerStats.Local`, `PlayerStats.Of(peerId)`, `PlayerStats.All` for other scripts.
  - `DamageDealer`: put it on a monster, weapon or trap with a collider. Inspector: damage per hit, one-hit kill,
    hit once per touch or keep hitting every N seconds, only while armed (for attack animations), knockback, and
    the jumpscare model + scream to use if it kills you. Each headset checks only its own player, so a hit counts once.
  - `PlayerDeath`: at 0 health the monster that killed you lunges at your face with a scream, red flash and controller
    buzz, the screen fades to black, you're moved to the spawn point and get full health back.
  - **Health upgrades**: everyone spawns with 100 (`PlayerStats.startingHealth`). `HealthUpgrade` is a pickup
    (spinning, bobbing) that raises max health by "Extra Max Health" (25 by default, optionally healing that much
    too). Upgrades stay through death and respawn, up to `maxHealthCap` (500), and the new max is sent to the room.
    Either every player can grab it once, or it's shared: first to touch it takes it for everyone and it comes back
    after a set time. Scripts can call `PlayerStats.AddMaxHealth(amount)` / `ResetUpgrades()`.
  - `ArmLocomotion.Teleport` moves the rig and lets go of both hands.
- Build Game Scene adds PlayerStats + PlayerDeath to the player (respawn at the lobby spawn), PlayerStats to the
  remote snowman prefab, and a hitbox + DamageDealer to ShardBorn (34 per hit) and Singularity (40 per hit) so you can
  test it by walking into them. Run Build Game Scene again to get it.

## 0.10.0 - 2026-12-16
- New monster sample **Broodpincer** (`Samples~/Broodpincer`): a spider monster about 5.2 m tall with eight giant legs, a muscular torso, a spider head and long thin arms with pincers.
- `Broodpincer_PCVR.glb` (17,308 triangles) and `Broodpincer_Quest.glb` (8,420 triangles), 54 bones, clips Idle, Walk, Skitter, PincerStrike, RearUp, Pounce, WebSpit and RestPose. Imports through glTFast like ShardBorn. Speeds and hit times are in `Docs/Broodpincer.md`.
- Source: `SourceArt/Broodpincer` (.blend, build scripts, preview renders).

## 0.9.0 - 2026-12-16
- New monster sample **Hoarclaw** (`Samples~/Hoarclaw`): a legless white ice monster that moves on its arms, with ice claws and a skull frozen inside a spinning ice ball that floats above its neck.
- `Hoarclaw_PCVR.glb` (18,261 triangles) and `Hoarclaw_Quest.glb` (7,302 triangles): 47 bones, clips Idle, ArmWalk, ArmRun, Leap, ClawSwipe, GlacierSlam, BlizzardBreath, DeepFreeze and RestPose. Speeds and hit times are in `Docs/Hoarclaw.md`. Model and animations only: no effects or AI yet.
- Source: `SourceArt/Hoarclaw`.

## 0.7.0 - 2026-12-16
- **Release-ready multiplayer.**
  - Auto-reconnect: after a Wi-Fi drop, a server restart or the headset waking from sleep, the game reconnects (2 s, doubling up to 60 s) and goes back into the same room. Only one warning while no server can be reached.
  - `NetSettings.releaseServerHost` (used by builds on headsets; the editor keeps `serverHost`) and `NetSettings.buildNumber` (the server can turn away old builds with `MIN_BUILD`).
  - Block and report: `SnowmanNetwork.SetBlocked` / `ReportPlayer`, `GameComputerAPI.BlockPlayer` / `ReportPlayer`. Blocked players are hidden and silent, saved between sessions by their stable player id.
  - Network floats are checked: NaN, infinity or huge values from a broken or modded client drop the message.
  - The lobby connection counts as lost after 20 s of silence (catches dead Wi-Fi where TCP reports nothing).
- **Snowman OS**: Players tab: 1-9 pick, 0 next page, Option 1 mute, Option 2 block, Option 3 report (press again for another reason, Enter sends). Status bar and Room tab show "UPDATE THE GAME", "BANNED", "RECONNECTING..." or "CAN'T REACH THE SERVER".
- **Lobby server** (`Server/`): hello required first, message and join rate limits, connections per IP cap, name and room code word filter (+ `data/words.txt`), bans (`data/bans.json`, re-read every 30 s), reports (`data/reports.jsonl`), `MIN_BUILD`, stable public player ids, fullest-room-first quick join, per-minute stats log, clean shutdown (players reconnect). Dockerfile, docker-compose, systemd unit, `npm test` (8 tests).
- Docs: `Server/README.md` (hosting), `Docs/Release.md` (release checklist incl. Meta reporting + privacy policy), `Docs/PrivacyPolicy.md` (template).
- Protocol stays 1 and old messages still work; new hello fields (`uid`, `build`) and the `report` message are optional for other servers.

- **Press Play and it works.** Build Game Scene now also sets up the project (new menu **Set Up Project For VR**):
  Input System on, OpenXR for PC and Quest with the controller profiles (Touch, Touch Pro/Plus, Index, Vive, Simple,
  Steam Frame if Valve's package is there, Meta Quest Support on Android), layers Player/Monster/BossOnly, and the
  Android settings Quest needs. Only what is missing is changed; every change is logged.
- Package now depends on XR Plug-in Management 4.4.0 and OpenXR 1.15.1 (Unity installs them).
- **Desktop test controls** (`DesktopTestControls`): no headset? Mouse looks, WASD walks, left/right mouse push the
  mittens, G makes fists. Does nothing when a headset is running.
- **Local lobby** (`LocalLobbyServer`, `LocalLobbyHost`): with Server Host 127.0.0.1 and no server running, the game
  hosts the lobby itself (same protocol as `Server/lobby-server.js`), so rooms work in Play without Node.
- Map: Generate Colliders forced on, glass see-through, crystals/lamps/fire/screen/pictures glow, realtime lighting
  (no surprise bake). Boss-pen bars and invisible walls on the BossOnly layer, monsters on Monster.
- `BossSummonPad` stubs on the 4 giant crystals: log + `onSummon(colour)` event, ready for the boss summon.
- Run Build Game Scene again to get all of this.

## 0.6.0 - 2026-12-16
- **Lobby computer model** (sample "Lobby Computer"): a wooden computer with mitten-sized keys (0.195 m, 0.23 m apart, sized for the 1.8x snowman), a 3.2 x 1.8 m screen and speakers. Keys: 0-9, A-Z, Backspace, Up, Down, Option 1/2/3 and Enter. Build Game Scene puts it on the lobby desk in front of the map's old monitor.
- **Snowman OS** (`SnowmanOS`, `OSKey`): the computer's screen. Up/Down change tab:
  - Room: type a code, Enter joins it. Option 1 quick join, Option 2 leave, Option 3 random code. Shows your room, players in it, how many people are online and a reminder that Option 1 joins a random public lobby.
  - Name: type a name (up to 12), Enter saves it.
  - Color: Option 1/2/3 pick red/green/blue, 0-9 set the amount, Enter saves, with a little snowman preview. The snow becomes that colour, the mittens a darker shade of it, and the hat the opposite colour (black snowman = white hat, blue snowman = dark red hat). White (9/9/9, the default) is the classic look. Sent to everyone in the room.
  - Microphone: Option 1 mic on/off, Option 2 mic volume, Option 3 voice volume, plus a live mic level meter.
  - Players: everyone in your room with their headset, colour and mic. 1-9 pick a player, Option 1 mutes them, Option 2/3 change page.
  - Credits.
  A status bar (online, room, mic), a footer that says what the keys do on each tab, and short messages like "NAME SAVED!".
- Multiplayer: player colour (`SnowmanNetwork.SetPlayerColor`, new `PlayerLook` message, saved between sessions; older builds ignore it). `GameComputerAPI.PlayerColor`, `OnlineCount`, `Status`.
- Lobby server: the room list reply now carries `online` (everyone connected). Restart the server with the new `Server/lobby-server.js` to get the online count; without it the line is just hidden.
- Run Build Game Scene again to get the new computer. The old primitive keyboard (`LobbyComputer`) is only used if the sample is missing.

## 0.5.3 - 2026-12-16
- Snowman player looks better: bigger bottom snowball, slightly lumpy hand-packed snow, red and white striped scarf,
  red hat band, rounder mittens with a closer thumb. Re-import the Snowman Player sample (and run
  Build Game Scene again, or re-create the remote prefab) to get it.
- Snowman textures: packed snow (with a normal map), knitted mittens, cuffs and scarf (knit normal map), bark arms,
  felt hat, coal and carrot. The scarf sits on top of the snow (no clipping). They live in the sample's Textures folder; normal maps are set up automatically.
- `PlayerSize` (on the Player, default 1.8): you, your hands and every snowman are 1.8x bigger, so the map no longer
  dwarfs you. Arm reach and jump speeds scale with it. Change **Size** on the Player to tune it.
- Build Game Scene adds PlayerSize and makes the lobby keyboard bigger to match. Run it again to get this.

## 0.5.2 - 2026-12-16
- Snowman Map v5: the four crystal pictures on the crystal-cave pedestal no longer float. Each one is now set into a stone backing plate that rests on the pedestal top, with a stone strut behind it. Re-import the Snowman Map sample (or run Build Game Scene again) to get it.

## 0.5.1 - 2026-12-16
- Snowman Map v5: closed the gap in the cliff wall next to the mines entrance (the rock around the entrance is now wider, deeper and taller, so it overlaps the cliff blocks on both sides). Same file names, so re-import the Snowman Map sample (or run Build Game Scene again) to get it.

## 0.5.0 - 2026-12-16
- **Tools > Snowman Imprection > Build Game Scene**: one click makes a playable scene with the map, night lighting,
  the VR player (camera + controllers, arm locomotion, snowman with mittens), multiplayer + voice, the lobby computer
  and the monsters at their markers. Imports any missing samples first and adds the scene to Build Settings.
- Lobby computer (`LobbyComputer`, `ComputerKey`, `KeyPresser`): poke keys with your mittens to type a room code,
  JOIN, QUICK join, LEAVE, MIC on/off and mic/voice volume. Quick-joins a public room on start by default.
- `XRFloorOrigin`: asks the headset for floor-level tracking.
- Snowman Map v5 re-exported with lights at 1.5 to 20. Map lights are also scaled on import so the brightest is 20 (they came in at up to 25,000). Right-click the map FBX > Reimport to apply it to an already imported map; Build Game Scene also fixes them in the scene.

## 0.4.0 - 2026-12-16
- Snowman player model with mitten hands and stick arms (sample "Snowman Player").
- `SnowmanAvatar` + `MittenInput`: grip closes the mitten; thumbs on X/A (Quest) and D-pad down/A (Steam Frame).
- Mitten pose syncs over the network (`NetPlayer.avatar`, 4 extra bytes on the pose message; older builds ignore them).
- Setup menu: Tools > Snowman Imprection > Add Snowman To Selected Player / Create Remote Snowman Prefab.
- Now depends on the Input System (com.unity.inputsystem 1.7.0).

## 0.3.0 - 2026-12-16
- Snowman Map v5 (mines entrance moved to the cliff wall).

## 0.2.0 - 2026-12-16
- Snowman Map v4. ShardBorn faster run (21.4 m/s). Targets Unity 2022.3.

## 0.1.0 - 2026-12-16
- First package: arm locomotion, multiplayer + voice chat, Snowman Map v3, ShardBorn (run fix), Singularity.
