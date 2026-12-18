// Snowman Imprection - Be the Monster: you (the player on this headset)
// Put on the Player rig (Build Game Scene does). It follows the round state from BtmRound and does what it
// means for you:
//   * moves you to your spawn when a round starts (survivors together, the monster in its den), back to the
//     lobby when it ends or when you're eliminated
//   * picks your movement: survivors and Hoarclaw use the gorilla arm locomotion (Hoarclaw launches harder),
//     Broodpincer uses JoystickLocomotion
//   * holds the monster in its den during the head start
//   * knock-downs: a punch knocks you back and you can't move for a moment
//   * being held: your body goes where the monster's hand is (smoothly, every frame) so you can't slip out
//     through a wall; let go = you're thrown with the monster's hand speed
//   * as the monster your snowman is hidden and you get claws (MonsterClaws); others see the monster model
//   * sends your PLAY / monster / map choices to the round's host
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

        public enum Control { Gorilla, Joystick, Knocked, Held, Frozen }

        [Tooltip("Head distance above the monster's hand while held (snowman heights).")]
        public float heldHeadAbove = 0.42f;
        [Tooltip("Seconds of black screen when moving between the lobby and a map.")]
        public float teleportFade = 0.35f;

        public ArmLocomotion Loco { get; private set; }
        public Control Mode { get; private set; } = Control.Gorilla;
        /// You pressed PLAY: you'll be in the next round.
        public bool Ready { get; private set; }
        public BtmRole Role => me != null ? me.Role : BtmRole.None;
        public bool IsMonster => Role == BtmRole.Monster && round && round.State.InRound;
        public MonsterDefinition MyMonster => IsMonster ? round.RoundMonster : null;
        public bool InArena { get; private set; }

        BtmRound round;
        BtmPlayerEntry me;
        Rigidbody body;
        GorillaLocomotion.Player gorilla;
        JoystickLocomotion joy;
        SnowmanAvatar avatar;
        BtmHud hud;
        float baseJump, baseJumpMul;
        ushort placedRound;
        float knockedUntil, releasedAt = -9f, eliminatedAt = -9f, nextPrefs;
        Vector3 pendingPush;
        bool prefsDirty = true, monsterLook, gotBase;
        AudioSource heartbeat;
        MonsterClaws leftClaw, rightClaw;
        int shownMonster = -1, epoch;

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
        }

        void Start()
        {
            round = BtmRound.Instance;
            hud = GetComponent<BtmHud>();
            if (gorilla) { baseJump = gorilla.maxJumpSpeed; baseJumpMul = gorilla.jumpMultiplier; gotBase = true; } // after PlayerSize scaled them
            if (round)
            {
                round.OnStateChanged += StateChanged;
                round.OnPunched += Punched;
                round.OnReleased += Released;
                round.OnEliminated += Eliminated;
            }
            heartbeat = GameSounds.AddSource(Loco.head.gameObject, 1f, 2f, true);
            heartbeat.spatialBlend = 0f;
            heartbeat.clip = GameSounds.Get("Btm_Heartbeat");
            heartbeat.volume = 0f;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            LocomotionOverride.DesktopWalkingBlocked = false;
            if (round)
            {
                round.OnStateChanged -= StateChanged;
                round.OnPunched -= Punched;
                round.OnReleased -= Released;
                round.OnEliminated -= Eliminated;
            }
        }

        // ================================================================== choices
        public void SetReady(bool ready) { Ready = ready; prefsDirty = true; }
        public void ToggleReady() => SetReady(!Ready);
        /// Call after changing BtmPrefs (monster or map vote) so the host hears about it now.
        public void PrefsChanged() => prefsDirty = true;

        // ================================================================== round events
        void StateChanged(BtmRoundState old, BtmRoundState s)
        {
            me = s.Find(BtmPlayers.LocalId);
            if (old.Phase != s.Phase && s.Phase == BtmPhase.HeadStart) knockedUntil = 0f;
            Place(s);
        }

        void Punched(uint victim, Vector3 point, Vector3 push, int hits, bool elim, uint by)
        {
            if (victim != BtmPlayers.LocalId || elim) return;
            knockedUntil = Time.time + (round ? round.settings.knockdownSeconds : 2.5f);
            pendingPush = push;
            SetMode(Control.Knocked, true);
            BtmUi.Buzz(null, 0.9f, 0.25f);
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
            eliminatedAt = Time.time;
            BtmUi.Buzz(null, 1f, 0.5f);
            if (hud) hud.Announce("YOU WERE CAUGHT", "Watch the rest of the round from the lobby", new Color(1f, 0.25f, 0.2f), 3.5f);
            StartCoroutine(GoToLobbyAfter(1.6f));
        }

        System.Collections.IEnumerator GoToLobbyAfter(float seconds)
        {
            yield return new WaitForSeconds(seconds);
            if (!InArena) yield break;
            yield return FadeTeleport(round ? round.LobbySpawnFor(BtmPlayers.LocalId) : null);
            InArena = false;
        }

        // ================================================================== placing you
        void Place(BtmRoundState s)
        {
            if (!round) return;
            bool playing = me != null && me.Role != BtmRole.None && !me.Eliminated;
            if (playing && (s.Phase == BtmPhase.HeadStart || s.Phase == BtmPhase.Hunt) && placedRound != s.RoundId)
            {
                placedRound = s.RoundId;
                var map = round.RoundMap;
                if (!map) { Debug.LogWarning("[BeTheMonster] Map " + s.Map + " is missing from the scene. Run Build Game Scene again."); return; }
                InArena = true;
                eliminatedAt = -9f;
                StartCoroutine(FadeTeleport(map.Spawn(me.Role == BtmRole.Monster, me.Spawn)));
            }
            else if (InArena && (s.Phase == BtmPhase.Waiting || s.Phase == BtmPhase.Countdown || me == null || me.Role == BtmRole.None))
            {
                InArena = false;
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
        }

        // ================================================================== every frame
        void Update()
        {
            if (!round) return;
            if (round.Epoch != epoch) { epoch = round.Epoch; placedRound = 0; }
            var s = round.State;
            me = s.Find(BtmPlayers.LocalId);

            // ---- preferences to the host (on change, and every 2 s so a new host knows them)
            if (prefsDirty || Time.unscaledTime > nextPrefs)
            {
                prefsDirty = false;
                nextPrefs = Time.unscaledTime + 2f;
                round.SendPrefs(Ready, BtmPrefs.Monster, BtmPrefs.MapVote);
            }

            // ---- which movement
            bool alive = me != null && me.Role != BtmRole.None && !me.Eliminated && s.InRound;
            bool held = alive && me.HeldBy != 0 && Time.time - releasedAt > 0.5f;
            Control want;
            if (held) want = Control.Held;
            else if (Time.time < knockedUntil) want = Control.Knocked;
            else if (Time.time - eliminatedAt < 1.6f) want = Control.Frozen;
            else if (alive && me.Role == BtmRole.Monster && s.Phase == BtmPhase.HeadStart) want = Control.Frozen;
            else if (alive && me.Role == BtmRole.Monster && round.RoundMonster != null && round.RoundMonster.movement == MonsterMovement.Joystick) want = Control.Joystick;
            else want = Control.Gorilla;
            SetMode(want, false);

            if (Mode == Control.Held) FollowMonsterHand(me);
            UpdateMonsterLook(alive && me.Role == BtmRole.Monster);
            UpdateHeartbeat(s, alive && me.Role == BtmRole.Survivor);
            if (s.InRound) Place(s); // catches a missed state change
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
                    joy.Configure(round ? round.RoundMonster : null);
                    joy.enabled = true;
                    break;
                case Control.Knocked:
                    Loco.enabled = false;
                    joy.enabled = false;
                    body.isKinematic = false;
                    SetVelocity(pendingPush);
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
            ApplyGorillaBoost();
            if (was == Control.Held && want != Control.Held && hud) hud.Flash(new Color(1f, 1f, 1f, 0.25f));
        }

        void ApplyGorillaBoost()
        {
            if (!gorilla || !gotBase) return;
            var def = IsMonster ? round.RoundMonster : null;
            float boost = def != null && def.movement == MonsterMovement.GorillaArms ? Mathf.Max(0.5f, def.jumpBoost) : 1f;
            gorilla.maxJumpSpeed = baseJump * boost;
            gorilla.jumpMultiplier = baseJumpMul * Mathf.Sqrt(boost);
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
            transform.position += delta;
            body.position = transform.position;
        }

        // ================================================================== monster look (yours)
        void UpdateMonsterLook(bool monster)
        {
            int type = monster ? round.State.MonsterType : -1;
            if (monster == monsterLook && type == shownMonster) return;
            monsterLook = monster; shownMonster = type;
            if (avatar)
            {
                foreach (var rend in avatar.GetComponentsInChildren<Renderer>(true)) rend.enabled = !monster;
                if (!monster) avatar.ApplyLocalVisibility();
            }
            if (leftClaw) Destroy(leftClaw.gameObject);
            if (rightClaw) Destroy(rightClaw.gameObject);
            leftClaw = rightClaw = null;
            if (!monster) return;
            var def = round.RoundMonster;
            if (def == null) return;
            leftClaw = MonsterClaws.Build(def, Loco.leftHandVisual ? Loco.leftHandVisual : Loco.leftController, true, true);
            rightClaw = MonsterClaws.Build(def, Loco.rightHandVisual ? Loco.rightHandVisual : Loco.rightController, false, true);
        }

        // ================================================================== heartbeat (survivors)
        void UpdateHeartbeat(BtmRoundState s, bool survivor)
        {
            float want = 0f;
            if (survivor && s.Phase == BtmPhase.Hunt && BtmPlayers.TryGetPose(s.MonsterId, out var mh, out _, out _))
            {
                float range = 20f * PlayerSize.Current;
                float d = Vector3.Distance(mh, Loco.head.position);
                want = Mathf.Clamp01(1f - d / range);
            }
            heartbeat.volume = Mathf.MoveTowards(heartbeat.volume, want * 0.8f, Time.deltaTime);
            heartbeat.pitch = 0.9f + want * 0.5f;
            if (heartbeat.volume > 0.01f && !heartbeat.isPlaying && heartbeat.clip) heartbeat.Play();
            else if (heartbeat.volume <= 0.01f && heartbeat.isPlaying) heartbeat.Stop();
        }
    }
}
