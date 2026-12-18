// Snowman Imprection - Be the Monster: the monster's body (yours and other players')
// Puts a copy of the monster model in the world and hands it to MonsterRig, which poses it every frame from
// the player's head and hands: no canned animations, the monster moves exactly as the player does. Used for
// other players (their synced head and hands) and for you (your own head and hands, with the head hidden, so
// you look down at your own claws, pincers and legs).
// Sounds: a breathing / ice loop, footsteps (the legs' steps, or the distance travelled), random growls,
// a roar when the hunt starts and a hiss when it attacks.
// The model has no colliders (players can't climb it); hits use the player's real hands (MonsterHands).

using System;
using SnowmanImprection.Audio;
using SnowmanImprection.Player;
using UnityEngine;

namespace SnowmanImprection.BeTheMonster
{
    public class MonsterAvatarView : MonoBehaviour
    {
        MonsterDefinition def;
        uint peer;
        bool local, preview;
        Transform head, leftHand, rightHand;
        Func<float> leftGrip, rightGrip;
        MonsterRig rig;
        Vector3 lastHead; float stepDistance, nextGrowl, attack;
        AudioSource loop;
        BtmRound round;
        BtmPhase lastPhase;
        public MonsterRig Rig => rig;
        public MonsterDefinition Definition => def;

        /// A monster body following `head` and the two hands. grips: 0..1 (null = open).
        public static MonsterAvatarView Create(MonsterDefinition def, uint peer, bool local, Transform head, Transform leftHand, Transform rightHand,
            Func<float> leftGrip, Func<float> rightGrip, bool preview = false)
        {
            var go = new GameObject(def.displayName + (local ? " (you)" : " (monster)"));
            var v = go.AddComponent<MonsterAvatarView>();
            v.def = def; v.peer = peer; v.local = local; v.preview = preview;
            v.head = head; v.leftHand = leftHand; v.rightHand = rightHand; v.leftGrip = leftGrip; v.rightGrip = rightGrip;
            v.Build();
            return v;
        }

        void Build()
        {
            round = preview ? null : BtmRound.Instance;
            if (round)
            {
                round.OnPunched += Punched; round.OnGrabbed += Grabbed; round.OnDoorImpact += DoorHit; round.OnAbility += Ability;
                lastPhase = round.State.Phase;
            }
            float size = PlayerSize.Current;
            if (def.model)
            {
                // copy under an inactive holder so nothing on it wakes up before it's cleaned
                var holder = new GameObject("holder");
                holder.SetActive(false);
                var go = Instantiate(def.model, holder.transform);
                go.name = def.displayName;
                foreach (var c in go.GetComponentsInChildren<Collider>(true)) Destroy(c);
                foreach (var a in go.GetComponentsInChildren<Animator>(true)) Destroy(a);
                foreach (var a in go.GetComponentsInChildren<Animation>(true)) Destroy(a);
                foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true)) Destroy(mb); // clip players etc.: the rig drives it
                foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 2;
                foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    smr.updateWhenOffscreen = local; // your own body is always right under you
                    if (local) smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                }
                go.transform.SetParent(transform, false);
                Destroy(holder);
                rig = gameObject.AddComponent<MonsterRig>();
                rig.Setup(def, go.transform, local);
                rig.OnFootstep += Footstep;
            }
            if (preview) return;
            loop = GameSounds.AddSource(gameObject, 2f * size, 30f * size, true);
            loop.clip = GameSounds.Get(def.idleLoop);
            loop.volume = local ? 0.12f : 0.35f;
            if (loop.clip) loop.Play();
            nextGrowl = Time.time + UnityEngine.Random.Range(3f, 7f);
            if (head) lastHead = head.position;
            BtmSnowmanDamage.Track(this);
        }

        void OnDestroy()
        {
            BtmSnowmanDamage.Untrack(this);
            if (round) { round.OnPunched -= Punched; round.OnGrabbed -= Grabbed; round.OnDoorImpact -= DoorHit; round.OnAbility -= Ability; }
        }

        void Punched(uint victim, Vector3 p, Vector3 push, int hits, bool elim, uint by) { if (by == peer) Attack(); }
        void Ability(uint by, BtmAbility ab, Vector3 at, Vector3 dir) { if (by == peer) Attack(); }
        void Grabbed(uint victim, uint monster, int hand)
        {
            if (monster != peer) return;
            Attack();
            GameSounds.PlayAt(GameSounds.Get(def.grabSound), transform.position + Vector3.up, 0.7f, 2f, 25f);
        }
        void DoorHit(int door, Vector3 p, Vector3 d, int result)
        {
            if (round && round.Doors.Count > door && door >= 0 && round.Doors[door] && Vector3.Distance(round.Doors[door].transform.position, transform.position) < 12f * PlayerSize.Current) Attack();
        }

        void Attack()
        {
            attack = 1f;
            if (!local && Time.time > nextGrowl - 4f)
                GameSounds.PlayAt(GameSounds.Pick(def.growlSet), head ? head.position : transform.position, 0.6f, 3f * PlayerSize.Current, 30f * PlayerSize.Current, UnityEngine.Random.Range(1.05f, 1.2f));
        }

        void Footstep(Vector3 at)
        {
            if (preview) return;
            float size = PlayerSize.Current;
            GameSounds.PlayAt(GameSounds.Pick(def.stepSet), at, local ? 0.25f : 0.5f, 2f * size, 20f * size, UnityEngine.Random.Range(0.9f, 1.15f));
        }

        void LateUpdate()
        {
            if (!head) return;
            float size = PlayerSize.Current;
            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            attack = Mathf.MoveTowards(attack, 0f, dt * 2.5f);
            if (rig) rig.Drive(head.position, head.rotation, leftHand, rightHand, leftGrip != null ? leftGrip() : 0f, rightGrip != null ? rightGrip() : 0f, size, dt, attack);

            // footsteps for rigs without legs: from the distance travelled while on the ground
            Vector3 move = head.position - lastHead; lastHead = head.position;
            if (move.sqrMagnitude > 25f * size * size) move = Vector3.zero; // teleported
            if (def.rig != MonsterRigKind.Spider && rig && rig.Grounded)
            {
                stepDistance += Vector3.ProjectOnPlane(move, Vector3.up).magnitude;
                if (stepDistance > 1.4f * size) { stepDistance = 0f; Footstep(head.position - Vector3.up * rig.EyeHeightWorld); }
            }

            if (!local && !preview && Time.time > nextGrowl)
            {
                nextGrowl = Time.time + UnityEngine.Random.Range(7f, 14f);
                GameSounds.PlayAt(GameSounds.Pick(def.growlSet), head.position, 0.6f, 3f * size, 30f * size, UnityEngine.Random.Range(0.9f, 1.05f));
            }
            if (round && round.State.Phase != lastPhase)
            {
                if (round.State.Phase == BtmPhase.Hunt) GameSounds.PlayAt(GameSounds.Get(def.roar), head.position, local ? 0.5f : 0.8f, 6f * size, 70f * size);
                lastPhase = round.State.Phase;
            }
        }

        /// Blood on the monster (gore splashes it): stuck to the nearest bone.
        public void Stain(Vector3 at, Vector3 from, float size)
        {
            if (!rig) return;
            Transform best = rig.Chest; float bd = float.MaxValue;
            foreach (var l in new[] { true, false })
            {
                var h = rig.HandBone(l);
                if (h && (h.position - at).sqrMagnitude < bd) { bd = (h.position - at).sqrMagnitude; best = h; }
            }
            if (rig.Chest && (rig.Chest.position - at).sqrMagnitude < bd) best = rig.Chest;
            BtmGore.StainOn(best, at, from, size * 1.3f);
        }
    }
}
