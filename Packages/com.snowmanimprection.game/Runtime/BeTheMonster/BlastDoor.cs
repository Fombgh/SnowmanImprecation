// Snowman Imprection - Be the Monster: a blast door
// A heavy steel slab that drops from the ceiling to close a corridor. Its state comes from the round
// (BtmRound): open, closed or destroyed, plus how damaged it is, so it's the same on every headset.
//   * Survivors press a BlastDoorButton next to it to close it, and again to open it.
//   * The monster punches it (MonsterHands): each hit shakes it and dents it (it tilts and its warning
//     lights flicker more as its health drops). At 0 the slab is torn out of the frame and falls flat,
//     and the doorway stays open for the rest of the round.
//   * It never closes on a player: if your body is inside the slab's space you're pushed out to the side
//     you came from.
// Built by Build Game Scene (Foundation). Its slab is a kinematic rigidbody moved with MovePosition, so it
// costs nothing when it isn't moving.

using SnowmanImprection.Audio;
using SnowmanImprection.Player;
using UnityEngine;

namespace SnowmanImprection.BeTheMonster
{
    public class BlastDoor : MonoBehaviour
    {
        [Tooltip("0, 1, 2... unique, the same on every headset (Build Game Scene numbers them).")]
        public int doorIndex;
        [Tooltip("The moving slab (with its BoxCollider).")]
        public Transform slab;
        [Tooltip("Lights on the frame and buttons: green open, red closed, flickering when damaged.")]
        public Renderer[] statusLights = new Renderer[0];
        [Tooltip("How far up the slab goes when open (metres, world).")]
        public float openLift = 7f;
        [Tooltip("Seconds to open or close.")]
        public float moveSeconds = 1.3f;

        Vector3 closedLocal;
        Quaternion closedRot;
        BoxCollider slabCollider;
        Rigidbody slabBody;
        float shown;          // 0 closed .. 1 open
        float shake;          // impact wobble
        Vector3 shakeDir;
        float fallT = -1f;    // destroyed: 0..1 fall animation
        Vector3 fallAxisPoint, fallAxis;
        int lastState = -1;
        AudioSource motor;
        BtmRound round;
        Material green, red, dark;

        public DoorState State => round ? round.DoorStateOf(doorIndex) : DoorState.Open;

        /// The slab's box in the world (for punches and the "don't close on players" check).
        public Bounds SlabBounds => slabCollider ? slabCollider.bounds : new Bounds(slab ? slab.position : transform.position, Vector3.one);

        void Awake()
        {
            if (!slab) slab = transform.Find("Slab");
            closedLocal = slab.localPosition;
            closedRot = slab.localRotation;
            slabCollider = slab.GetComponent<BoxCollider>();
            slabBody = slab.GetComponent<Rigidbody>();
            if (!slabBody) slabBody = slab.gameObject.AddComponent<Rigidbody>();
            slabBody.isKinematic = true;
            slabBody.interpolation = RigidbodyInterpolation.Interpolate;
            shown = 1f; // doors start open
            green = BtmUi.Flat(new Color(0.2f, 1f, 0.35f));
            red = BtmUi.Flat(new Color(1f, 0.12f, 0.08f));
            dark = BtmUi.Flat(new Color(0.15f, 0.05f, 0.04f));
            motor = GameSounds.AddSource(slab.gameObject, 3f, 40f);
        }

        void Start()
        {
            round = BtmRound.Instance;
            if (round) { round.OnDoorImpact += Impact; round.OnDoorMoved += Moved; }
            Apply();
        }

        void OnDestroy() { if (round) { round.OnDoorImpact -= Impact; round.OnDoorMoved -= Moved; } }

        void Moved(int door, DoorState st)
        {
            if (door != doorIndex) return;
            motor.clip = GameSounds.Get("Btm_DoorMove");
            motor.pitch = st == DoorState.Closed ? 0.92f : 1.05f;
            if (motor.clip) motor.Play();
        }

        void Impact(int door, Vector3 point, Vector3 dir, int result)
        {
            if (door != doorIndex) return;
            float size = PlayerSize.Current;
            shake = result == 2 ? 0f : 1f;
            shakeDir = Vector3.Project(dir, slab.forward).normalized;
            if (shakeDir.sqrMagnitude < 0.01f) shakeDir = slab.forward;
            if (result == 2)
            {
                GameSounds.PlayAt(GameSounds.Get("Btm_DoorBreak"), point, 1f, 6f * size, 90f * size);
                BtmFx.DoorBurst(point, dir, size);
                BeginFall(dir);
            }
            else
            {
                GameSounds.PlayAt(GameSounds.Pick("Btm_DoorHit"), point, 1f, 4f * size, 60f * size, Random.Range(0.92f, 1.06f));
                BtmFx.Sparks(point, -dir, size);
            }
        }

        void BeginFall(Vector3 dir)
        {
            if (fallT >= 0f) return;
            fallT = 0f;
            // tips over away from the monster, around the bottom edge on that side
            Vector3 f = slab.forward;
            float side = Vector3.Dot(dir, f) >= 0f ? 1f : -1f;
            var b = SlabBounds;
            fallAxisPoint = new Vector3(b.center.x, b.min.y, b.center.z) + f * side * b.extents.magnitude * 0.05f;
            fallAxis = Vector3.Cross(Vector3.up, f * side).normalized;
        }

        void FixedUpdate()
        {
            if (!round) return;
            var st = State;
            if ((int)st != lastState)
            {
                if (st != DoorState.Destroyed) { fallT = -1f; fallen = false; slab.localRotation = closedRot; dentChanged = true; }
                else if (fallT < 0f) { BeginFall(slab.forward); fallT = 1f; } // joined late: already down
                lastState = (int)st;
                ApplyLights();
            }
            if (st == DoorState.Destroyed) { Fall(); return; }

            float target = st == DoorState.Open ? 1f : 0f;
            bool moving = !Mathf.Approximately(shown, target);
            shown = Mathf.MoveTowards(shown, target, Time.fixedDeltaTime / Mathf.Max(0.05f, moveSeconds));
            shake = Mathf.MoveTowards(shake, 0f, Time.fixedDeltaTime * 3f);
            if (moving || shake > 0f || dentChanged) Apply();
            if (st == DoorState.Closed || moving) KeepPlayerOut();
        }

        bool dentChanged = true;
        float lastDent = -1f;

        void Apply()
        {
            float ease = shown * shown * (3f - 2f * shown);
            float health = round ? round.DoorHealth01(doorIndex) : 1f;
            float dent = 1f - health;
            dentChanged = !Mathf.Approximately(dent, lastDent);
            lastDent = dent;
            float wobble = Mathf.Sin(Time.time * 45f) * shake * 0.06f * PlayerSize.Current;
            Vector3 pos = slab.parent.TransformPoint(closedLocal) + Vector3.up * openLift * ease + shakeDir * wobble;
            // a battered door sags in its frame
            var rot = slab.parent.rotation * closedRot * Quaternion.Euler(dent * 4f, 0, dent * 3f);
            slabBody.MovePosition(pos);
            slabBody.MoveRotation(rot);
        }

        bool fallen;

        void Fall()
        {
            if (fallen) return;
            bool lateJoin = fallT >= 1f;
            fallT = Mathf.Min(1f, fallT + Time.fixedDeltaTime / 0.7f);
            float k = fallT * fallT; // speeds up like something falling
            var start = slab.parent.TransformPoint(closedLocal);
            var startRot = slab.parent.rotation * closedRot;
            var q = Quaternion.AngleAxis(88f * k, fallAxis);
            slabBody.MovePosition(fallAxisPoint + q * (start - fallAxisPoint));
            slabBody.MoveRotation(q * startRot);
            if (fallT < 1f) return;
            fallen = true;
            if (!lateJoin) BtmFx.Dust(SlabBounds.center, PlayerSize.Current);
        }

        void Update()
        {
            // damaged doors flicker their red light
            if (!round || State != DoorState.Closed || statusLights.Length == 0) return;
            float health = round.DoorHealth01(doorIndex);
            if (health > 0.6f) return;
            bool on = Mathf.PerlinNoise(Time.time * (4f + (1f - health) * 14f), doorIndex) > 0.35f;
            foreach (var l in statusLights) if (l) l.sharedMaterial = on ? red : dark;
        }

        void ApplyLights()
        {
            var m = State == DoorState.Closed ? red : State == DoorState.Destroyed ? dark : green;
            foreach (var l in statusLights) if (l) l.sharedMaterial = m;
            foreach (var b in buttons) if (b) b.SetLight(m);
        }

        readonly System.Collections.Generic.List<BlastDoorButton> buttons = new();
        public void Register(BlastDoorButton b) { if (!buttons.Contains(b)) buttons.Add(b); b.SetLight(State == DoorState.Closed ? red : green); }

        /// Your body inside the closing / closed slab? Step out to the side you're on.
        void KeepPlayerOut()
        {
            var me = BtmLocalPlayer.Instance;
            if (!me || !me.Loco) return;
            var b = SlabBounds;
            float size = PlayerSize.Current;
            b.Expand(new Vector3(0.3f, 0f, 0.3f) * size);
            Vector3 head = me.Loco.head.position;
            Vector3 mid = head - Vector3.up * 0.6f * size;
            if (!b.Contains(head) && !b.Contains(mid)) return;
            Vector3 f = slab.forward;
            float side = Vector3.Dot(head - b.center, f) >= 0f ? 1f : -1f;
            float depth = Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(f.x), Mathf.Abs(f.y), Mathf.Abs(f.z))));
            float along = Vector3.Dot(head - b.center, f) * side;
            Vector3 push = f * side * Mathf.Max(0f, depth - along + 0.05f * size);
            me.transform.position += push;
            var rb = me.GetComponent<Rigidbody>();
            if (rb) rb.position = me.transform.position;
        }
    }
}
