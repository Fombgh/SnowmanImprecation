// Snowman Imprection - Be the Monster: another player, as this headset shows them
// Added by BtmRound to every remote snowman while you're in the Be the Monster scene (and taken off again
// when you leave it). From the round state it:
//   * turns a monster player into their monster: snowman hidden, the monster model (MonsterAvatarView), posed
//     from their head and hands. A shapeshifter in disguise stays a snowman.
//   * keeps a grabbed survivor in the monster's hand (so on every headset they sit exactly in the claw,
//     not ~0.1 s behind it)
//   * shows a knock-down (they slump over with circling stars); a web hit knocks them flat
//   * hides them for a moment when they're eliminated (the gore plays where they were)
//   * wounds, lost arms and blood on them: BtmSnowmanDamage
// Other survivors' hearts are NOT shown: you only know your own.

using SnowmanImprection.Net;
using SnowmanImprection.Player;
using UnityEngine;

namespace SnowmanImprection.BeTheMonster
{
    [DefaultExecutionOrder(-100)] // LateUpdate before SnowmanAvatar (200) poses the snowman from the moved sources
    public class BtmRemotePlayer : MonoBehaviour
    {
        public uint PeerId { get; private set; }

        NetPlayer np;
        SnowmanAvatar avatar;
        MonsterAvatarView monsterView;
        MonsterClaws leftClaw, rightClaw;
        int shownMonster = -1;
        bool hidden, bodySolid = true;
        float hideUntil;
        Transform stars;
        BtmRound round;

        public void Init(uint peer)
        {
            PeerId = peer;
            np = GetComponent<NetPlayer>();
            avatar = np ? np.avatar : GetComponentInChildren<SnowmanAvatar>();
            round = BtmRound.Instance;
            if (round) { round.OnEliminated += Eliminated; round.OnWebHit += Webbed; }
            if (avatar && !avatar.GetComponent<BtmSnowmanDamage>()) avatar.gameObject.AddComponent<BtmSnowmanDamage>().Init(peer);
        }

        Vector3 webPush; float webUntil, webStart;
        void Webbed(uint victim, Vector3 point, Vector3 push, int hits, bool elim, uint by)
        {
            if (victim != PeerId || elim) return;
            webPush = push; webStart = Time.time; webUntil = Time.time + (round ? round.settings.webKnockSeconds : 3f);
        }

        void OnDestroy()
        {
            if (round) { round.OnEliminated -= Eliminated; round.OnWebHit -= Webbed; }
            ShowMonster(-1);
            SetSnowmanVisible(true);
            if (avatar) { var d = avatar.GetComponent<BtmSnowmanDamage>(); if (d) Destroy(d); }
            if (stars) Destroy(stars.gameObject);
            if (ropeShown) BtmWebRope.For(PeerId).Hide();
        }

        void Eliminated(uint victim, ElimStyle style, Vector3 at, Vector3 dir, uint by)
        {
            if (victim == PeerId) hideUntil = Time.time + 2.5f; // the silhouette pieces stand in for them
        }

        public bool IsMonsterNow(out MonsterDefinition def)
        {
            def = null;
            if (!round) return false;
            var s = round.State;
            var e = s.Find(PeerId);
            if (e == null || e.Role != BtmRole.Monster || !s.InRound || e.Disguised) return false;
            def = round.MonsterOf(PeerId);
            return def != null;
        }

        void LateUpdate()
        {
            if (!np || !round) return;
            var s = round.State;
            var e = s.Find(PeerId);
            float size = PlayerSize.Current;

            // ---- monster look
            int type = IsMonsterNow(out _) ? e.MonsterType : -1;
            if (type != shownMonster) ShowMonster(type);

            // ---- web rope and wall crawl (Broodpincer)
            byte moveFlags = 0; Vector3 anchor = default;
            if (type >= 0 && round.MonsterMoves.TryGetValue(PeerId, out var mv)) { moveFlags = mv.flags; anchor = mv.anchor; }
            var rope = (moveFlags & 1) != 0 || ropeShown ? BtmWebRope.For(PeerId) : null;
            if ((moveFlags & 1) != 0 && np.rightHand)
            {
                Vector3 start = monsterView && monsterView.Rig && monsterView.Rig.HandBone(false) ? monsterView.Rig.HandBone(false).position : np.rightHand.position;
                rope.Show(start, anchor, size);
                ropeShown = true;
            }
            else if (ropeShown) { rope.Hide(); ropeShown = false; }
            if (monsterView && monsterView.Rig)
            {
                if ((moveFlags & 2) != 0 && np.head)
                {   // crawling: lie on the nearest surface to their head
                    if (Time.time >= nextSurfaceProbe) { nextSurfaceProbe = Time.time + 0.1f; surfaceUp = NearestSurface(np.head.position, 1.6f * size); }
                    monsterView.Rig.SurfaceUp = surfaceUp;
                }
                else monsterView.Rig.SurfaceUp = Vector3.zero;
            }

            // ---- held: sit in the monster's hand
            if (e != null && e.HeldBy != 0 && e.AliveSurvivor && np.head &&
                BtmPlayers.TryGetPose(e.HeldBy, out _, out var l, out var r))
            {
                Vector3 hand = e.HeldHand == 0 ? l : r;
                Vector3 delta = hand + Vector3.up * 0.42f * size - np.head.position;
                foreach (var t in new[] { np.body, np.head, np.leftHand, np.rightHand }) if (t) t.position += delta;
            }

            // ---- knocked down: slump over, stars over the head (a web hit: knocked flat, see below)
            bool knocked = e != null && e.AliveSurvivor && Time.time < e.KnockedUntil;
            bool webbed = knocked && Time.time < webUntil;
            if (webbed && np.head)
            {   // flat on the ground: the head goes down to the floor and tips over the way the web pushed
                float k = Mathf.Clamp01((Time.time - webStart) * 4f) * Mathf.Clamp01((webUntil - Time.time) * 2f);
                Vector3 dir = Vector3.ProjectOnPlane(webPush, Vector3.up);
                if (dir.sqrMagnitude < 1e-4f) dir = np.head.forward;
                Vector3 axis = Vector3.Cross(Vector3.up, dir.normalized);
                float bounce = Mathf.Sin((Time.time - webStart) * 14f) * Mathf.Exp(-(Time.time - webStart) * 5f) * 12f;
                np.head.position += Vector3.down * 0.75f * size * k;
                np.head.rotation = Quaternion.AngleAxis((80f + bounce) * k, axis) * np.head.rotation;
            }
            else if (knocked && np.head)
            {
                float k = Mathf.Clamp01((e.KnockedUntil - Time.time) * 3f);
                np.head.position += Vector3.down * 0.45f * size * k;
                np.head.rotation = Quaternion.AngleAxis(55f * k, np.head.forward) * np.head.rotation;
            }
            UpdateStars(knocked, size);

            // ---- hidden after being eliminated (until they're moved back to the lobby)
            bool hide = Time.time < hideUntil || type >= 0;
            if (hide != hidden) SetSnowmanVisible(!hide);

            // ---- a held, knocked or webbed snowman isn't solid: its body sits in the monster's claw, and solid
            // spheres there fight the monster's own hands and body (the "spazzing" when you pick someone up)
            bool solid = !hidden && (e == null || (e.HeldBy == 0 && !knocked));
            if (solid != bodySolid) { bodySolid = solid; if (avatar) avatar.SetBodyCollision(solid); }

        }

        bool ropeShown;
        float nextSurfaceProbe;
        Vector3 surfaceUp;
        static readonly Vector3[] probes = { Vector3.down, Vector3.up, Vector3.forward, Vector3.back, Vector3.left, Vector3.right };
        static int surfaceMask;

        static Vector3 NearestSurface(Vector3 from, float reach)
        {
            if (surfaceMask == 0)
            {
                surfaceMask = ~(1 << 2);
                foreach (var n in new[] { "Player", "PlayerBody", "Monster" }) { int l = LayerMask.NameToLayer(n); if (l >= 0) surfaceMask &= ~(1 << l); }
            }
            float best = float.MaxValue; Vector3 normal = Vector3.zero;
            foreach (var d in probes)
                if (Physics.Raycast(from, d, out var h, reach, surfaceMask, QueryTriggerInteraction.Ignore) && h.distance < best) { best = h.distance; normal = h.normal; }
            return normal;
        }

        void SetSnowmanVisible(bool visible)
        {
            hidden = !visible;
            if (!avatar) return;
            if (SnowmanNetwork.Instance && SnowmanNetwork.Instance.IsBlocked(PeerId)) visible = false; // blocked stays hidden
            foreach (var rend in avatar.GetComponentsInChildren<Renderer>(true)) rend.enabled = visible;
            bodySolid = visible;
            avatar.SetBodyCollision(visible); // a hidden snowman (monster, eliminated, blocked) can't be bumped or stood on
        }

        void ShowMonster(int type)
        {
            shownMonster = type;
            if (monsterView) Destroy(monsterView.gameObject);
            if (leftClaw) Destroy(leftClaw.gameObject);
            if (rightClaw) Destroy(rightClaw.gameObject);
            monsterView = null; leftClaw = rightClaw = null;
            if (type < 0 || !np) { SetSnowmanVisible(Time.time >= hideUntil); return; }
            var def = MonsterRoster.Instance ? MonsterRoster.Instance.Get(type) : null;
            if (def == null) return;
            SetSnowmanVisible(false);
            var av = avatar;
            monsterView = MonsterAvatarView.Create(def, PeerId, false, np.head, np.leftHand, np.rightHand,
                () => av ? av.LeftFingers : 0f, () => av ? av.RightFingers : 0f);
            if (def.model) return; // the model's own arms follow their hands
            if (np.leftHand) leftClaw = MonsterClaws.Build(def, np.leftHand, true, false);
            if (np.rightHand) rightClaw = MonsterClaws.Build(def, np.rightHand, false, false);
            if (leftClaw && avatar) leftClaw.grip = () => avatar.LeftFingers;
            if (rightClaw && avatar) rightClaw.grip = () => avatar.RightFingers;
        }

        void UpdateStars(bool on, float size)
        {
            if (!on) { if (stars && stars.gameObject.activeSelf) stars.gameObject.SetActive(false); return; }
            if (!stars)
            {
                stars = new GameObject("Knocked Stars").transform;
                var mat = BtmUi.Flat(new Color(1f, 0.9f, 0.3f));
                for (int i = 0; i < 5; i++)
                {
                    float a = i * Mathf.PI * 2f / 5f;
                    BtmUi.Shape(PrimitiveType.Sphere, stars, "Star", new Vector3(Mathf.Cos(a) * 0.22f, 0, Mathf.Sin(a) * 0.22f), Vector3.one * 0.05f, mat);
                }
            }
            if (!stars.gameObject.activeSelf) stars.gameObject.SetActive(true);
            stars.localScale = Vector3.one * size;
            stars.position = np.head.position + Vector3.up * 0.3f * size;
            stars.rotation = Quaternion.Euler(0, Time.time * 240f, 0);
        }
    }
}
