// Snowman Imprection - Be the Monster: you (the player on this headset)
// Put on the Player rig (Build Game Scene does). It follows the round state from BtmRound and does what it
// means for you:
//   * moves you to your spawn when a round starts (survivors together, the monster in its den; in
//     Shapeshifter the monster starts with the survivors), back to the lobby when it ends or when you're
//     eliminated. In Infection you get back up as a monster at the monster's spawn instead.
//   * picks your movement: survivors and Hoarclaw use the gorilla arm locomotion (Hoarclaw launches harder
//     and runs faster), Broodpincer uses JoystickLocomotion
//   * as the monster: your snowman is hidden and you ARE the monster (its body follows your head and hands,
//     MonsterAvatarView), no flashlight (you see in the dark: night vision), A uses your ability, and in
//     Shapeshifter the flashlight button switches between monster and snowman
//   * holds the monster in its den during the head start
//   * knock-downs (punches, webs), being held (you go where the monster's hand is), thrown when let go
//   * a torn-off arm can't push or climb any more; with both arms gone you can't move at all
//   * ice patches slow you down
//   * falling out of the world puts you back where you last stood
//   * sends your monster choice and votes to the round's host
//   * a heartbeat that gets louder as the monster gets close (survivors)

using SnowmanImprection.Audio;
using SnowmanImprection.Locomotion;
using SnowmanImprection.Player;
using UnityEngine;

namespace SnowmanImprection.BeTheMonster
{
    [DefaultExecutionOrder(50)] // after NetPlayer (0) has moved the remote monster's hands this frame
    public class BtmLocalPlayer : MonoBehaviour
    {
        public static BtmLocalPlayer Instance { get; private set; }

        public enum Control { Gorilla, Joystick, Knocked, Held, Frozen, Crippled }

        [Tooltip("Head distance above the monster's hand while held (snowman heights).")]
        public float heldHeadAbove = 0.42f;
        [Tooltip("Seconds of black screen when moving between the lobby and a map.")]
        public float teleportFade = 0.35f;
        [Tooltip("Falling this far (snowman heights) below where you last stood, with nothing under you, puts you back.")]
        public float fallRescueDepth = 25f;

        public ArmLocomotion Loco { get; private set; }
        public Control Mode { get; private set; } = Control.Gorilla;
        public BtmRole Role => me != null ? me.Role : BtmRole.None;
        public bool IsMonster => Role == BtmRole.Monster && round && round.State.InRound;
        /// You're the monster in your monster form (not disguised as a snowman).
        public bool IsMonsterForm => IsMonster && !me.Disguised;
        public MonsterDefinition MyMonster => IsMonster ? round.MonsterOf(BtmPlayers.LocalId) : null;
        public bool InArena { get; private set; }
        public SnowmanAvatar Avatar => avatar;

        BtmRound round;
        BtmPlayerEntry me;
        Rigidbody body;
        GorillaLocomotion.Player gorilla;
        JoystickLocomotion joy;
        SnowmanAvatar avatar;
        BtmSnowmanDamage damage;
        BtmHud hud;
        HeadFlashlight flashlight;
        float baseJump, baseJumpMul;
        ushort placedRound; byte placedGen;
        float knockedUntil, releasedAt = -9f, eliminatedAt = -9f, nextPrefs;
        Vector3 pendingPush;
        bool prefsDirty = true, gotBase, wasVoting;
        AudioSource heartbeat;
        MonsterAvatarView myMonster;
        MonsterClaws leftClaw, rightClaw;
        int shownMonster = -1, epoch;
        Transform deadLeft, deadRight, liveLeft, liveRight;
        byte deadArms;
        Vector3 lastSafe; bool haveSafe; float nextSafeCheck;

        void Awake()
        {
            Instance = this;
            Loco = GetComponent<ArmLocomotion>();
            body = GetComponent<Rigidbody>();
            gorilla = GetComponent<GorillaLocomotion.Player>();
            joy = GetComponent<JoystickLocomotion>();
            if (!joy) joy = gameObject.AddComponent<JoystickLocomotion>();
            joy.enabled = false;
            avatar = GetComponentInChildren<SnowmanAvatar>();
            flashlight = GetComponentInChildren<HeadFlashlight>(true);
            if (!GetComponent<BtmPinger>()) gameObject.AddComponent<BtmPinger>();
        }

        void Start()
        {
            round = BtmRound.Instance;
            hud = GetComponent<BtmHud>();
            if (gorilla) { baseJump = gorilla.maxJumpSpeed; baseJumpMul = gorilla.jumpMultiplier; gotBase = true; } // after PlayerSize scaled them
            if (gorilla) { liveLeft = gorilla.leftHandTransform; liveRight = gorilla.rightHandTransform; }
            if (avatar) { damage = avatar.GetComponent<BtmSnowmanDamage>(); if (!damage) damage = avatar.gameObject.AddComponent<BtmSnowmanDamage>(); damage.Init(BtmPlayers.LocalId); }
            if (round)
            {
                round.OnStateChanged += StateChanged;
                round.OnPunched += Punched;
                round.OnWebHit += Webbed;
                round.OnReleased += Released;
                round.OnEliminated += Eliminated;
            }
            heartbeat = GameSounds.AddSource(Loco.head.gameObject, 1f, 2f, true);
            heartbeat.spatialBlend = 0f;
            heartbeat.clip = GameSounds.Get("Btm_Heartbeat");
            heartbeat.volume = 0f;
            lastSafe = transform.position; haveSafe = false;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            LocomotionOverride.DesktopWalkingBlocked = false;
            BtmAtmosphere.NightVision = false;
            IgnoreSurvivorBodies(false);
            BtmWebRope.For(BtmPlayers.LocalId).Hide();
            SetDeadArms(0);
            if (round)
            {
                round.OnStateChanged -= StateChanged;
                round.OnPunched -= Punched;
                round.OnWebHit -= Webbed;
                round.OnReleased -= Released;
                round.OnEliminated -= Eliminated;
            }
        }

        // ================================================================== choices
        /// Call after changing BtmPrefs (monster, map or mode vote) so the host hears about it now.
        public void PrefsChanged() => prefsDirty = true;

        // ================================================================== round events
        void StateChanged(BtmRoundState old, BtmRoundState s)
        {
            me = s.Find(BtmPlayers.LocalId);
            if (old.Phase != s.Phase && s.Phase == BtmPhase.HeadStart) knockedUntil = 0f;
            // a new vote: start with no votes
            bool voting = s.Phase == BtmPhase.VoteMap;
            if (voting && !wasVoting) { BtmPrefs.MapVote = 255; BtmPrefs.ModeVote = 255; prefsDirty = true; }
            wasVoting = voting;
            if (old.RoundId != s.RoundId || (!s.InRound && old.InRound)) { BtmGore.ClearAll(); BtmAbilities.ClearAll(); BtmCarnage.ClearAll(); }
            Place(s);
        }

        void Punched(uint victim, Vector3 point, Vector3 push, int hits, bool elim, uint by)
        {
            if (victim != BtmPlayers.LocalId || elim) return;
            Knock(round ? round.settings.knockdownSeconds : 2.5f, push);
            BtmUi.Buzz(null, 0.9f, 0.25f);
        }

        void Webbed(uint victim, Vector3 point, Vector3 push, int hits, bool elim, uint by)
        {
            if (victim != BtmPlayers.LocalId || elim) return;
            Knock(round ? round.settings.webKnockSeconds : 3f, push);
            BtmUi.Buzz(null, 1f, 0.4f);
        }

        void Knock(float seconds, Vector3 push)
        {
            knockedUntil = Time.time + seconds;
            pendingPush = push;
            SetMode(Control.Knocked, true);
        }

        void Released(uint victim, Vector3 velocity)
        {
            if (victim != BtmPlayers.LocalId) return;
            releasedAt = Time.time;
            // thrown: a short knock-down carrying the monster's hand speed
            knockedUntil = Mathf.Max(knockedUntil, Time.time + 0.6f);
            pendingPush = velocity;
            SetMode(Control.Knocked, true);
        }

        void Eliminated(uint victim, ElimStyle style, Vector3 at, Vector3 dir, uint by)
        {
            if (victim != BtmPlayers.LocalId) return;
            BtmUi.Buzz(null, 1f, 0.5f);
            var s = round.State;
            if (s.Mode == BtmMode.Infection && s.Phase == BtmPhase.Hunt)
            {   // you get back up as a monster (the state moves you to a monster spawn)
                if (hud) hud.Announce("YOU'VE BEEN INFECTED", "You're a monster now. Hunt the rest of them.", new Color(1f, 0.25f, 0.2f), 3.5f);
                return;
            }
            eliminatedAt = Time.time;
            if (hud) hud.Announce("YOU WERE KILLED", "Watch the rest of the round from the lobby", new Color(1f, 0.25f, 0.2f), 3.5f);
            StartCoroutine(GoToLobbyAfter(1.6f));
        }

        System.Collections.IEnumerator GoToLobbyAfter(float seconds)
        {
            yield return new WaitForSeconds(seconds);
            if (!InArena) yield break;
            if (me != null && me.Role == BtmRole.Monster) yield break; // infected after all
            yield return FadeTeleport(round ? round.LobbySpawnFor(BtmPlayers.LocalId) : null);
            InArena = false;
        }

        // ================================================================== placing you
        void Place(BtmRoundState s)
        {
            if (!round) return;
            bool playing = me != null && me.Role != BtmRole.None && !me.Eliminated;
            if (playing && (s.Phase == BtmPhase.HeadStart || s.Phase == BtmPhase.Hunt) && (placedRound != s.RoundId || placedGen != me.SpawnGen))
            {
                bool respawn = placedRound == s.RoundId; // infected mid-round
                placedRound = s.RoundId; placedGen = me.SpawnGen;
                var map = round.RoundMap;
                if (!map) { Debug.LogWarning("[BeTheMonster] Map " + s.Map + " is missing from the scene. Run Build Game Scene again."); return; }
                InArena = true;
                eliminatedAt = -9f;
                bool monsterSpawn = me.Role == BtmRole.Monster && (s.Mode != BtmMode.Shapeshifter || respawn);
                var spot = map.Spawn(monsterSpawn, me.Spawn + (respawn ? me.SpawnGen : 0));
                haveSafe = false;
                StartCoroutine(FadeTeleport(spot));
            }
            else if (InArena && (!s.InRound || me == null || me.Role == BtmRole.None))
            {
                InArena = false;
                haveSafe = false;
                StartCoroutine(FadeTeleport(round.LobbySpawnFor(BtmPlayers.LocalId)));
            }
        }

        bool teleporting;

        System.Collections.IEnumerator FadeTeleport(Transform to)
        {
            if (!to) yield break;
            while (teleporting) yield return null;
            teleporting = true;
            if (hud) yield return hud.FadeTo(1f, teleportFade);
            TeleportHead(to.position, to.eulerAngles.y);
            yield return new WaitForSeconds(0.1f);
            if (hud) yield return hud.FadeTo(0f, teleportFade * 1.5f);
            teleporting = false;
        }

        /// Puts your head over `pos` (you may be standing anywhere in your play space) facing `yaw`.
        public void TeleportHead(Vector3 pos, float yaw)
        {
            var cam = Loco.head;
            Vector3 headOffset = Vector3.ProjectOnPlane(cam.position - transform.position, Vector3.up);
            var fwd = Vector3.ProjectOnPlane(cam.forward, Vector3.up);
            float headYaw = Quaternion.LookRotation(fwd.sqrMagnitude > 0.001f ? fwd : transform.forward).eulerAngles.y;
            var turn = Quaternion.Euler(0, yaw - headYaw, 0);
            var rot = turn * transform.rotation;
            var root = pos - turn * headOffset;
            bool kin = body.isKinematic;
            Loco.Teleport(root, rot);
            body.isKinematic = kin;
            if (joy && joy.enabled) joy.ResetMotion();
            lastSafe = root; haveSafe = true;
        }

        // ================================================================== every frame
        void Update()
        {
            if (!round) return;
            if (round.Epoch != epoch) { epoch = round.Epoch; placedRound = 0; placedGen = 0; }
            var s = round.State;
            me = s.Find(BtmPlayers.LocalId);
            if (damage && damage.PlayerId != BtmPlayers.LocalId) damage.Init(BtmPlayers.LocalId);

            // ---- choices to the host (on change, and every 2 s so a new host knows them)
            if (prefsDirty || Time.unscaledTime > nextPrefs)
            {
                prefsDirty = false;
                nextPrefs = Time.unscaledTime + 2f;
                round.SendPrefs(BtmPrefs.Monster, BtmPrefs.MapVote, BtmPrefs.ModeVote);
            }

            // ---- which movement
            bool alive = me != null && me.Role != BtmRole.None && !me.Eliminated && s.InRound;
            bool monster = alive && me.Role == BtmRole.Monster;
            bool monsterForm = monster && !me.Disguised;
            var def = monster ? round.MonsterOf(BtmPlayers.LocalId) : null;
            bool held = alive && me.HeldBy != 0 && Time.time - releasedAt > 0.5f;
            Control want;
            if (held) want = Control.Held;
            else if (Time.time < knockedUntil || (alive && Time.time < me.KnockedUntil - 0.2f && monster)) want = Control.Knocked;
            else if (Time.time - eliminatedAt < 1.6f) want = Control.Frozen;
            else if (monster && s.Phase == BtmPhase.HeadStart && s.Mode != BtmMode.Shapeshifter) want = Control.Frozen;
            else if (alive && me.Role == BtmRole.Survivor && me.Armless) want = Control.Crippled;
            else if (monsterForm && def != null && def.movement == MonsterMovement.Joystick) want = Control.Joystick;
            else want = Control.Gorilla;
            SetMode(want, false);

            if (Mode == Control.Held) FollowMonsterHand(me);
            if (Mode == Control.Crippled) Settle();
            UpdateMonsterLook(monsterForm ? me.MonsterType : -1, def);
            UpdateFlashlight(monster);
            BtmAtmosphere.NightVision = monster;
            SetDeadArms(alive && me.Role == BtmRole.Survivor ? me.LostArms : (byte)0);
            ApplyGorillaBoost(monsterForm ? def : null, alive && me.Role == BtmRole.Survivor);

            // ---- buttons
            if (monsterForm && s.Phase == BtmPhase.Hunt && def != null && def.ability != BtmAbility.None) AbilityButton(def);
            else { abilityDownAt = -1f; if (joy.Roping) joy.StopRope(); }
            IgnoreSurvivorBodies(monsterForm || Mode == Control.Held);
            UpdateRopeAndCrawl(monsterForm);
            if (monster && s.Mode == BtmMode.Shapeshifter && (s.Phase == BtmPhase.Hunt || s.Phase == BtmPhase.HeadStart) && BtmInput.ShiftPressed) round.ClaimShift();

            UpdateHeartbeat(s, alive && me.Role == BtmRole.Survivor);
            FallRescue(s);
            if (s.InRound) Place(s); // catches a missed state change
        }

        // ================================================================== ability button: tap / hold
        float abilityDownAt = -1f;
        const float HoldSeconds = 0.25f;

        /// Frost: press. Web: a tap (let go within a quarter second) throws the web ball; holding shoots a rope.
        void AbilityButton(MonsterDefinition def)
        {
            if (def.ability != BtmAbility.WebShot || Mode != Control.Joystick)
            {
                if (BtmInput.AbilityPressed) UseAbility(def);
                return;
            }
            if (BtmInput.AbilityPressed) abilityDownAt = Time.time;
            if (abilityDownAt < 0f) return;
            if (BtmInput.AbilityHeld)
            {
                if (!joy.Roping && Time.time - abilityDownAt >= HoldSeconds) { ShootRope(); if (!joy.Roping) abilityDownAt = -1f; }
                return;
            }
            // let go
            if (joy.Roping) joy.StopRope();
            else if (Time.time - abilityDownAt < HoldSeconds) UseAbility(def);
            abilityDownAt = -1f;
        }

        void ShootRope()
        {
            float size = PlayerSize.Current;
            var hand = Loco.rightHandVisual ? Loco.rightHandVisual : Loco.rightController;
            Vector3 dir = Loco.rightController ? Loco.rightController.forward : Loco.head.forward;
            Vector3 from = hand ? hand.position : Loco.head.position;
            if (Physics.SphereCast(from, 0.08f * size, dir, out var hit, 45f * size, Loco.climbableLayers, QueryTriggerInteraction.Ignore))
            {
                joy.StartRope(hit.point);
                BtmWebRope.Splat(hit.point, hit.normal, size);
                GameSounds.PlayAt(GameSounds.Get("Btm_WebShoot"), from, 0.7f, 2f * size, 25f * size);
                BtmUi.Buzz(false, 0.9f, 0.12f);
            }
            else BtmUi.Buzz(false, 0.2f, 0.05f); // nothing in reach to stick to
        }

        /// Rope line + wall-crawl pose for your own monster, and tell everyone when either changes.
        byte sentMove; float nextMoveSend;
        void UpdateRopeAndCrawl(bool monsterForm)
        {
            bool joyOn = monsterForm && joy.enabled;
            byte flags = (byte)((joyOn && joy.Roping ? 1 : 0) | (joyOn && joy.Crawling ? 2 : 0));
            if (flags != sentMove || ((flags & 1) != 0 && Time.time > nextMoveSend))
            {
                sentMove = flags;
                nextMoveSend = Time.time + 1.5f;
                round.ClaimMove(flags, joy.RopeAnchor);
            }
            var hand = Loco.rightHandVisual ? Loco.rightHandVisual : Loco.rightController;
            var rope = BtmWebRope.For(BtmPlayers.LocalId);
            if ((flags & 1) != 0 && hand)
            {
                Vector3 start = hand.position;
                if (myMonster && myMonster.Rig && myMonster.Rig.HandBone(false)) start = myMonster.Rig.HandBone(false).position;
                rope.Show(start, joy.RopeAnchor, PlayerSize.Current);
            }
            else rope.Hide();
            if (myMonster && myMonster.Rig) myMonster.Rig.SurfaceUp = (flags & 2) != 0 ? joy.CrawlNormal : Vector3.zero;
        }

        /// A monster (and a survivor being carried) doesn't touch survivors' solid bodies: they'd fight its hands
        /// and the held survivor in its claw (the shaking when you pick someone up). Survivors still stand on each other.
        bool ignoringBodies; int bodyLayer = -2, savedClimb, savedGorilla;
        void IgnoreSurvivorBodies(bool on)
        {
            if (on == ignoringBodies) return;
            if (bodyLayer == -2) bodyLayer = LayerMask.NameToLayer(SnowmanAvatar.BodyLayerName);
            if (bodyLayer < 0) return;
            ignoringBodies = on;
            int bit = 1 << bodyLayer;
            if (on)
            {
                savedClimb = Loco.climbableLayers; Loco.climbableLayers = Loco.climbableLayers & ~bit;
                if (gorilla) { savedGorilla = gorilla.locomotionEnabledLayers; gorilla.locomotionEnabledLayers = gorilla.locomotionEnabledLayers & ~bit; }
            }
            else
            {
                Loco.climbableLayers = Loco.climbableLayers | (savedClimb & bit);
                if (gorilla) gorilla.locomotionEnabledLayers = gorilla.locomotionEnabledLayers | (savedGorilla & bit);
            }
            int mine = gameObject.layer;
            foreach (var c in GetComponentsInChildren<Collider>(true)) if (c.gameObject.layer != bodyLayer) Physics.IgnoreLayerCollision(c.gameObject.layer, bodyLayer, on);
            if (mine >= 0 && mine != bodyLayer) Physics.IgnoreLayerCollision(mine, bodyLayer, on);
        }

        void UseAbility(MonsterDefinition def)
        {
            if (round.AbilityCooldownLeft > 0f) { BtmUi.Buzz(false, 0.2f, 0.05f); return; }
            if (def.ability == BtmAbility.WebShot)
            {
                var hand = Loco.rightHandVisual ? Loco.rightHandVisual : Loco.rightController;
                Vector3 dir = Loco.rightController ? Loco.rightController.forward : Loco.head.forward;
                round.ClaimAbility(hand.position + dir * 0.15f * PlayerSize.Current, dir);
                BtmUi.Buzz(false, 0.8f, 0.15f);
            }
            else
            {
                round.ClaimAbility(Loco.head.position, Vector3.down);
                BtmUi.Buzz(null, 0.7f, 0.25f);
            }
        }

        void SetMode(Control want, bool force)
        {
            if (want == Mode && !force) return;
            var was = Mode;
            Mode = want;
            switch (want)
            {
                case Control.Gorilla:
                    joy.enabled = false;
                    body.isKinematic = false;
                    SetVelocity(Vector3.zero);
                    Loco.enabled = true; // ArmLocomotion.OnEnable forgets old momentum
                    break;
                case Control.Joystick:
                    Loco.enabled = false;
                    joy.Configure(round ? round.MonsterOf(BtmPlayers.LocalId) : null);
                    joy.enabled = true;
                    break;
                case Control.Knocked:
                case Control.Crippled:
                    Loco.enabled = false;
                    joy.enabled = false;
                    body.isKinematic = false;
                    SetVelocity(want == Control.Knocked ? pendingPush : Vector3.zero);
                    pendingPush = Vector3.zero;
                    break;
                case Control.Held:
                case Control.Frozen:
                    Loco.enabled = false;
                    joy.enabled = false;
                    if (!body.isKinematic) { SetVelocity(Vector3.zero); body.angularVelocity = Vector3.zero; }
                    body.isKinematic = true;
                    break;
            }
            LocomotionOverride.DesktopWalkingBlocked = want != Control.Gorilla;
            if (was == Control.Held && want != Control.Held && hud) hud.Flash(new Color(1f, 1f, 1f, 0.25f));
        }

        /// No arms: you drop to the ground and stay there (gravity only, no sliding off).
        void Settle()
        {
            if (body.isKinematic) return;
#if UNITY_6000_0_OR_NEWER
            var v = body.linearVelocity;
#else
            var v = body.velocity;
#endif
            v.x *= 0.85f; v.z *= 0.85f;
            SetVelocity(v);
        }

        float slow = 1f;
        void ApplyGorillaBoost(MonsterDefinition def, bool survivor)
        {
            if (!gorilla || !gotBase) return;
            float jump = 1f, mul = 1f;
            if (def != null && def.movement == MonsterMovement.GorillaArms)
            {
                jump = Mathf.Max(0.5f, def.jumpBoost);
                mul = Mathf.Sqrt(jump) * Mathf.Max(0.5f, def.speedBoost);
            }
            // ice patches slow survivors
            float want = 1f;
            if (survivor && Mode == Control.Gorilla) want = BtmAbilities.SlowAt(FeetPosition());
            slow = Mathf.MoveTowards(slow, want, Time.deltaTime * (want < slow ? 6f : 1.5f));
            gorilla.maxJumpSpeed = baseJump * jump * slow;
            gorilla.jumpMultiplier = baseJumpMul * mul * Mathf.Lerp(1f, slow, 0.6f);
            if (slow < 0.99f && !body.isKinematic)
            {
#if UNITY_6000_0_OR_NEWER
                var v = body.linearVelocity;
#else
                var v = body.velocity;
#endif
                float k = Mathf.Exp(-(1f - slow) * 3f * Time.deltaTime);
                v.x *= k; v.z *= k;
                SetVelocity(v);
            }
        }

        Vector3 FeetPosition()
        {
            Vector3 h = Loco.head.position;
            if (Physics.Raycast(h, Vector3.down, out var hit, 3.5f * PlayerSize.Current, Loco.climbableLayers, QueryTriggerInteraction.Ignore)) return hit.point;
            return h - Vector3.up * 1.6f * PlayerSize.Current;
        }

        void SetVelocity(Vector3 v)
        {
            if (body.isKinematic) return;
#if UNITY_6000_0_OR_NEWER
            body.linearVelocity = v;
#else
            body.velocity = v;
#endif
        }

        /// Held: your head stays just above the monster's hand, wherever it carries you.
        void FollowMonsterHand(BtmPlayerEntry e)
        {
            if (!BtmPlayers.TryGetPose(e.HeldBy, out _, out var l, out var r)) return;
            Vector3 hand = e.HeldHand == 0 ? l : r;
            Vector3 target = hand + Vector3.up * heldHeadAbove * PlayerSize.Current;
            Vector3 delta = target - Loco.head.position;
            if (delta.sqrMagnitude > 25f * PlayerSize.Current * PlayerSize.Current) delta = delta.normalized * 5f * PlayerSize.Current; // a big jump = lag spike: catch up over a few frames
            // glide after the hand instead of snapping to every network update (no jitter), but stay close
            float k = 1f - Mathf.Exp(-22f * Time.deltaTime);
            if (delta.sqrMagnitude < 0.6f * 0.6f * PlayerSize.Current * PlayerSize.Current) delta *= k;
            transform.position += delta;
            body.position = transform.position;
        }

        // ================================================================== lost arms
        /// A torn-off arm stops being a hand for the arm locomotion: its "hand" is pinned inside your
        /// shoulder, so it can't touch, push or climb anything.
        void SetDeadArms(byte arms)
        {
            if (!gorilla || arms == deadArms) return;
            deadArms = arms;
            if (!deadLeft) deadLeft = DeadAnchor("Dead Hand L", -1f);
            if (!deadRight) deadRight = DeadAnchor("Dead Hand R", 1f);
            if (liveLeft) gorilla.leftHandTransform = (arms & 1) != 0 ? deadLeft : liveLeft;
            if (liveRight) gorilla.rightHandTransform = (arms & 2) != 0 ? deadRight : liveRight;
            if (Loco.enabled) Loco.ResetMomentum();
            gorilla.InitializeValues();
        }

        Transform DeadAnchor(string name, float side)
        {
            var t = new GameObject(name).transform;
            t.SetParent(Loco.head, false);
            float s = 1f / Mathf.Max(1e-4f, Loco.head.lossyScale.x) * PlayerSize.Current;
            t.localPosition = new Vector3(side * 0.08f, -0.18f, -0.02f) * s; // inside the body: never reaches a surface
            return t;
        }

        // ================================================================== falling out of the world
        float stuckFor;
        Vector3 lastHead; bool haveLastHead;
        void FallRescue(BtmRoundState s)
        {
            if (teleporting || Mode == Control.Held) { haveLastHead = false; return; }
            float size = PlayerSize.Current;
            AntiTunnel(size);
            Vector3 head = Loco.head.position;
            if (Time.time >= nextSafeCheck)
            {
                nextSafeCheck = Time.time + 0.25f;
                // standing (or holding on) somewhere solid: remember it
                bool touching = Loco.AnyTouching || (joy.enabled && joy.Grounded);
                if ((touching || Physics.Raycast(head, Vector3.down, 2.4f * size, Loco.climbableLayers, QueryTriggerInteraction.Ignore))
                    && !Physics.CheckSphere(head, 0.05f * size, Loco.climbableLayers, QueryTriggerInteraction.Ignore))
                { lastSafe = transform.position; haveSafe = true; }
            }
            // head stuck inside something solid (a wall, a rock, the ground) for a second: back to the last safe spot
            if (Physics.CheckSphere(head, 0.06f * size, Loco.climbableLayers, QueryTriggerInteraction.Ignore)) stuckFor += Time.deltaTime;
            else stuckFor = 0f;
            if (stuckFor > 1.2f && haveSafe) { stuckFor = 0f; Rescue(lastSafe); return; }
            var map = InArena ? round.RoundMap : null;
            bool below = map ? head.y < map.bounds.min.y - 4f * size : false;
            bool fell = haveSafe && head.y < lastSafe.y - fallRescueDepth * size &&
                        !Physics.Raycast(head, Vector3.down, 200f * size, Loco.climbableLayers, QueryTriggerInteraction.Ignore);
            if (!below && !fell && head.y > -300f * size) return;
            Transform to = null;
            if (haveSafe && !below) { Rescue(lastSafe); return; }
            if (map && me != null && me.InRound) to = map.Spawn(me.Role == BtmRole.Monster && s.Mode != BtmMode.Shapeshifter, me.Spawn);
            else to = round.LobbySpawnFor(BtmPlayers.LocalId);
            if (to) { TeleportHead(to.position, to.eulerAngles.y); SetVelocity(Vector3.zero); }
        }

        /// Fast monsters can move further in one frame than a floor or wall is thick. The head's path since last
        /// frame is swept; if it crossed a surface, you're put back on the near side of it and your speed into it
        /// is taken away. (The arm locomotion checks this too, but not at Hoarclaw's speeds.)
        void AntiTunnel(float size)
        {
            Vector3 head = Loco.head.position;
            if (!haveLastHead) { lastHead = head; haveLastHead = true; return; }
            Vector3 d = head - lastHead;
            float len = d.magnitude;
            Vector3 from = lastHead;
            lastHead = head;
            if (len < 0.12f * size || len > 6f * size) return; // still, or a teleport
            float r = 0.08f * size;
            if (Physics.CheckSphere(from, r * 0.5f, Loco.climbableLayers, QueryTriggerInteraction.Ignore)) return; // started inside: FallRescue handles it
            if (!Physics.SphereCast(from, r, d / len, out var hit, len, Loco.climbableLayers, QueryTriggerInteraction.Ignore)) return;
            Vector3 safe = from + d / len * Mathf.Max(0f, hit.distance - 0.02f * size) + hit.normal * 0.03f * size;
            transform.position += safe - head;
            body.position = transform.position;
            lastHead = safe;
            if (!body.isKinematic)
            {
#if UNITY_6000_0_OR_NEWER
                var v = body.linearVelocity;
#else
                var v = body.velocity;
#endif
                float into = Vector3.Dot(v, hit.normal);
                if (into < 0f) SetVelocity(v - hit.normal * into);
            }
        }

        void Rescue(Vector3 root)
        {
            Debug.Log("[BeTheMonster] Fell out of the map; putting you back where you last stood.");
            bool kin = body.isKinematic;
            Loco.Teleport(root + Vector3.up * 0.3f * PlayerSize.Current, transform.rotation);
            body.isKinematic = kin;
            if (joy && joy.enabled) joy.ResetMotion();
            if (hud) hud.Flash(new Color(0f, 0f, 0f, 0.6f));
        }

        // ================================================================== monster look (yours)
        void UpdateMonsterLook(int type, MonsterDefinition def)
        {
            if (type == shownMonster) return;
            shownMonster = type;
            bool monster = type >= 0 && def != null;
            if (avatar)
            {
                foreach (var rend in avatar.GetComponentsInChildren<Renderer>(true)) rend.enabled = !monster;
                if (!monster) avatar.ApplyLocalVisibility();
            }
            if (myMonster) Destroy(myMonster.gameObject);
            if (leftClaw) Destroy(leftClaw.gameObject);
            if (rightClaw) Destroy(rightClaw.gameObject);
            myMonster = null; leftClaw = rightClaw = null;
            if (!monster) return;
            var lh = Loco.leftHandVisual ? Loco.leftHandVisual : Loco.leftController;
            var rh = Loco.rightHandVisual ? Loco.rightHandVisual : Loco.rightController;
            if (def.model)
            {
                myMonster = MonsterAvatarView.Create(def, BtmPlayers.LocalId, true, Loco.head, lh, rh, () => BtmInput.LeftGrip, () => BtmInput.RightGrip);
                return;
            }
            leftClaw = MonsterClaws.Build(def, lh, true, true);
            rightClaw = MonsterClaws.Build(def, rh, false, true);
        }

        bool flashlightBlocked;
        void UpdateFlashlight(bool monster)
        {
            if (!flashlight || monster == flashlightBlocked) return;
            flashlightBlocked = monster;
            if (monster) { flashlight.On = false; flashlight.enabled = false; } // the button shapeshifts instead
            else flashlight.enabled = true;
        }

        // ================================================================== heartbeat (survivors)
        void UpdateHeartbeat(BtmRoundState s, bool survivor)
        {
            float want = 0f;
            if (survivor && s.Phase == BtmPhase.Hunt)
            {
                float range = 20f * PlayerSize.Current;
                foreach (var p in s.Players)
                {
                    if (p.Role != BtmRole.Monster || p.Disguised || !BtmPlayers.TryGetPose(p.Id, out var mh, out _, out _)) continue;
                    float d = Vector3.Distance(mh, Loco.head.position);
                    want = Mathf.Max(want, Mathf.Clamp01(1f - d / range));
                }
            }
            heartbeat.volume = Mathf.MoveTowards(heartbeat.volume, want * 0.6f, Time.deltaTime);
            heartbeat.pitch = 0.9f + want * 0.5f;
            if (heartbeat.volume > 0.01f && !heartbeat.isPlaying && heartbeat.clip) heartbeat.Play();
            else if (heartbeat.volume <= 0.01f && heartbeat.isPlaying) heartbeat.Stop();
        }
    }
}
