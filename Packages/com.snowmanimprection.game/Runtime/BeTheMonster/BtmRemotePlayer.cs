// Snowman Imprection - Be the Monster: another player, as this headset shows them
// Added by BtmRound to every remote snowman while you're in the Be the Monster scene (and taken off again
// when you leave it). From the round state it:
//   * turns the monster player into their monster: snowman hidden, the monster model (MonsterAvatarView)
//     under their head, claws on their real hands
//   * keeps a grabbed survivor in the monster's hand (so on every headset they sit exactly in the claw,
//     not ~0.1 s behind it)
//   * shows a knock-down (they slump over with circling stars) and their hits left above their name
//   * hides them for a moment when they're eliminated (the effect plays where they were)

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
        bool hidden;
        float hideUntil;
        TextMesh pips;
        Transform stars;
        BtmRound round;

        public void Init(uint peer)
        {
            PeerId = peer;
            np = GetComponent<NetPlayer>();
            avatar = np ? np.avatar : GetComponentInChildren<SnowmanAvatar>();
            round = BtmRound.Instance;
            if (round) round.OnEliminated += Eliminated;
        }

        void OnDestroy()
        {
            if (round) round.OnEliminated -= Eliminated;
            ShowMonster(-1);
            SetSnowmanVisible(true);
            if (pips) Destroy(pips.gameObject);
            if (stars) Destroy(stars.gameObject);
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
            if (e == null || e.Role != BtmRole.Monster || !s.InRound) return false;
            def = round.RoundMonster;
            return def != null;
        }

        void LateUpdate()
        {
            if (!np || !round) return;
            var s = round.State;
            var e = s.Find(PeerId);
            float size = PlayerSize.Current;

            // ---- monster look
            int type = IsMonsterNow(out var def) ? s.MonsterType : -1;
            if (type != shownMonster) ShowMonster(type);

            // ---- held: sit in the monster's hand
            if (e != null && e.HeldBy != 0 && e.AliveSurvivor && np.head &&
                BtmPlayers.TryGetPose(e.HeldBy, out _, out var l, out var r))
            {
                Vector3 hand = e.HeldHand == 0 ? l : r;
                Vector3 delta = hand + Vector3.up * 0.42f * size - np.head.position;
                foreach (var t in new[] { np.body, np.head, np.leftHand, np.rightHand }) if (t) t.position += delta;
            }

            // ---- knocked down: slump over, stars over the head
            bool knocked = e != null && e.AliveSurvivor && Time.time < e.KnockedUntil;
            if (knocked && np.head)
            {
                float k = Mathf.Clamp01((e.KnockedUntil - Time.time) * 3f);
                np.head.position += Vector3.down * 0.45f * size * k;
                np.head.rotation = Quaternion.AngleAxis(55f * k, np.head.forward) * np.head.rotation;
            }
            UpdateStars(knocked, size);

            // ---- hidden after being eliminated (until they're moved back to the lobby)
            bool hide = Time.time < hideUntil || type >= 0;
            if (hide != hidden) SetSnowmanVisible(!hide);

            // ---- hits left over their name (survivors in a round)
            UpdatePips(e, s, size);
        }

        void SetSnowmanVisible(bool visible)
        {
            hidden = !visible;
            if (!avatar) return;
            if (SnowmanNetwork.Instance && SnowmanNetwork.Instance.IsBlocked(PeerId)) visible = false; // blocked stays hidden
            foreach (var rend in avatar.GetComponentsInChildren<Renderer>(true)) rend.enabled = visible;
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
            monsterView = MonsterAvatarView.Create(def, np, PeerId);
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

        void UpdatePips(BtmPlayerEntry e, BtmRoundState s, float size)
        {
            bool show = e != null && e.Role == BtmRole.Survivor && !e.Eliminated && s.InRound && np.head && !hidden;
            if (!show) { if (pips && pips.gameObject.activeSelf) pips.gameObject.SetActive(false); return; }
            if (!pips)
            {
                var holder = new GameObject("Hits Left").transform;
                pips = BtmUi.Text(holder, "Pips", "", Vector3.zero, 0.09f, new Color(1f, 0.35f, 0.35f));
            }
            if (!pips.gameObject.activeSelf) pips.gameObject.SetActive(true);
            int max = round.settings.maxHits;
            pips.text = BtmHud.Hearts(max - e.Hits, max);
            var holderT = pips.transform.parent;
            holderT.localScale = Vector3.one * size;
            holderT.position = np.head.position + Vector3.up * 0.55f * size;
            var cam = Camera.main;
            if (cam) holderT.rotation = Quaternion.LookRotation(cam.transform.position - holderT.position); // +Z towards you (BtmUi.Text reads from +Z)
        }
    }
}
