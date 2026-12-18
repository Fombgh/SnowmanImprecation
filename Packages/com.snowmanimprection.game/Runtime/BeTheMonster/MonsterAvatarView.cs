// Snowman Imprection - Be the Monster: the monster as other players see it
// The monster player's head and hands are synced like any player's. This puts the monster model under
// their head (standing on the ground below it, facing where they look) and animates it from how fast they
// move: Idle, walk and run clips (played at the speed that stops the feet sliding), the air clip while
// leaping, and the attack clip when a punch or grab lands. Sounds: a breathing / ice loop, footsteps from
// the distance travelled, random growls, and a roar when the hunt starts.
// The model has no colliders (players can't climb it); hits use the player's real hands (MonsterHands).

using SnowmanImprection.Audio;
using SnowmanImprection.Monsters;
using SnowmanImprection.Net;
using SnowmanImprection.Player;
using UnityEngine;

namespace SnowmanImprection.BeTheMonster
{
    public class MonsterAvatarView : MonoBehaviour
    {
        MonsterDefinition def;
        NetPlayer np;
        uint peer;
        Transform model;
        MonsterClipPlayer clips;
        float scale = 1f, modelHeight = 1f;
        Vector3 lastHead; float speed, yaw, attackUntil, nextGrowl, stepDistance;
        string current = "";
        AudioSource loop;
        int groundMask;
        BtmRound round;
        BtmPhase lastPhase;

        public static MonsterAvatarView Create(MonsterDefinition def, NetPlayer np, uint peer)
        {
            var go = new GameObject(def.displayName + " (monster view)");
            var v = go.AddComponent<MonsterAvatarView>();
            v.def = def; v.np = np; v.peer = peer;
            v.Build();
            return v;
        }

        void Build()
        {
            groundMask = ~((1 << 2) | (1 << Mathf.Max(0, LayerMask.NameToLayer("Player"))) | (1 << Mathf.Max(0, LayerMask.NameToLayer("PlayerBody"))));
            round = BtmRound.Instance;
            if (round) { round.OnPunched += Punched; round.OnGrabbed += Grabbed; round.OnDoorImpact += DoorHit; lastPhase = round.State.Phase; }
            float size = PlayerSize.Current;
            if (def.model)
            {
                // copy under an inactive holder so the clip player gets its clips before it wakes up
                var holder = new GameObject("holder");
                holder.SetActive(false);
                var go = Instantiate(def.model, holder.transform);
                go.name = def.displayName;
                foreach (var c in go.GetComponentsInChildren<Collider>(true)) Destroy(c);
                foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 2;
                foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true)) smr.updateWhenOffscreen = false;
                if (def.clips != null && def.clips.Length > 0)
                {
                    clips = go.GetComponent<MonsterClipPlayer>();
                    if (!clips) clips = go.AddComponent<MonsterClipPlayer>();
                    clips.clips = def.clips;
                    clips.startClip = def.idleClip;
                }
                model = go.transform;
                model.SetParent(transform, false);
                Destroy(holder);
                // size: the model's height becomes heightInSnowmen snowmen (1.75 m each) times the player size
                var b = Bounds(go);
                modelHeight = Mathf.Max(0.01f, b.size.y / Mathf.Max(0.0001f, model.localScale.y));
                scale = def.heightInSnowmen * 1.75f * size / modelHeight;
                model.localScale = Vector3.one * scale;
                model.localPosition = Vector3.zero;
            }
            loop = GameSounds.AddSource(gameObject, 2f * size, 30f * size, true);
            loop.clip = GameSounds.Get(def.idleLoop);
            loop.volume = 0.45f;
            if (loop.clip) loop.Play();
            nextGrowl = Time.time + Random.Range(3f, 7f);
            if (np && np.head) { lastHead = np.head.position; yaw = np.head.eulerAngles.y; }
        }

        static Bounds Bounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        void OnDestroy()
        {
            if (round) { round.OnPunched -= Punched; round.OnGrabbed -= Grabbed; round.OnDoorImpact -= DoorHit; }
        }

        void Punched(uint victim, Vector3 p, Vector3 push, int hits, bool elim, uint by) { if (by == peer) Attack(); }
        void Grabbed(uint victim, uint monster, int hand)
        {
            if (monster != peer) return;
            Attack(def.grabClip);
            GameSounds.PlayAt(GameSounds.Get(def.grabSound), transform.position + Vector3.up, 0.9f, 2f, 25f);
        }
        void DoorHit(int door, Vector3 p, Vector3 d, int result)
        {
            if (round && round.Doors.Count > door && door >= 0 && round.Doors[door] && Vector3.Distance(round.Doors[door].transform.position, transform.position) < 12f * PlayerSize.Current) Attack();
        }

        void Attack(string clip = null)
        {
            if (!clips) return;
            string c = string.IsNullOrEmpty(clip) ? def.attackClip : clip;
            if (!clips.Has(c)) c = def.attackClip;
            float len = clips.Play(c, 0.08f, false, true, 2f);
            if (len > 0f) { attackUntil = Time.time + Mathf.Min(0.9f, len / 2f); current = c; }
        }

        void LateUpdate()
        {
            if (!np || !np.head) return;
            float size = PlayerSize.Current;
            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            Vector3 head = np.head.position;

            // speed of the head over the ground
            Vector3 move = head - lastHead; lastHead = head;
            if (move.sqrMagnitude > 25f * size * size) move = Vector3.zero; // teleported
            Vector3 flat = Vector3.ProjectOnPlane(move, Vector3.up);
            speed = Mathf.Lerp(speed, flat.magnitude / dt, 1f - Mathf.Exp(-6f * dt));
            stepDistance += flat.magnitude;

            // facing: where they look, turning smoothly
            Vector3 look = Vector3.ProjectOnPlane(np.head.forward, Vector3.up);
            if (look.sqrMagnitude > 1e-4f) yaw = Mathf.LerpAngle(yaw, Quaternion.LookRotation(look).eulerAngles.y, 1f - Mathf.Exp(-5f * dt));
            var rot = Quaternion.Euler(0, yaw, 0);

            // stand on the ground below the head (or hang under it in the air)
            float fall = modelHeight * scale * 1.4f;
            bool grounded = Physics.Raycast(head + Vector3.up * 0.1f * size, Vector3.down, out var hit, fall, groundMask, QueryTriggerInteraction.Ignore);
            float baseY = grounded ? hit.point.y : head.y - modelHeight * scale * 0.85f;
            Vector3 back = rot * Vector3.back * def.backOffset * modelHeight * scale;
            transform.SetPositionAndRotation(new Vector3(head.x, baseY, head.z) + back, rot);

            // animation
            float real = speed / size;
            if (clips && Time.time >= attackUntil)
            {
                string want; float clipSpeed = 1f;
                if (!grounded && !string.IsNullOrEmpty(def.airClip) && clips.Has(def.airClip)) want = def.airClip;
                else if (real < 0.35f) want = def.idleClip;
                else if (real < (def.walkClipSpeed + def.runClipSpeed) * 0.5f) { want = def.walkClip; clipSpeed = real / Mathf.Max(0.1f, def.walkClipSpeed); }
                else { want = def.runClip; clipSpeed = real / Mathf.Max(0.1f, def.runClipSpeed); }
                if (!clips.Has(want)) want = def.idleClip;
                clipSpeed = Mathf.Clamp(clipSpeed, 0.5f, 2.2f);
                if (want != current) { clips.Play(want, 0.25f, true); current = want; }
                clips.SetSpeed(want == def.idleClip ? 1f : clipSpeed);
            }

            // sounds
            float stride = (def.movement == MonsterMovement.Joystick ? 0.9f : 1.6f) * size;
            if (stepDistance > stride && grounded)
            {
                stepDistance = 0f;
                GameSounds.PlayAt(GameSounds.Pick(def.stepSet), hit.point, 0.75f, 2f * size, 22f * size, Random.Range(0.9f, 1.1f));
            }
            if (Time.time > nextGrowl)
            {
                nextGrowl = Time.time + Random.Range(6f, 13f);
                GameSounds.PlayAt(GameSounds.Pick(def.growlSet), head, 0.8f, 3f * size, 35f * size, Random.Range(0.9f, 1.05f));
            }
            if (round && round.State.Phase != lastPhase)
            {
                if (round.State.Phase == BtmPhase.Hunt) GameSounds.PlayAt(GameSounds.Get(def.roar), head, 1f, 6f * size, 80f * size);
                lastPhase = round.State.Phase;
            }
        }
    }
}
