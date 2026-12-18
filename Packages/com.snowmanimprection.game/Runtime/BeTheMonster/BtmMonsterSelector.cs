// Snowman Imprection - Be the Monster: the monster selector (one of the three lobby boards)
// Each MonoBehaviour lives in its own file named after it: Unity needs that to find the script in builds.
// Three boards in the lobby, all built in code from the round, the MonsterRoster and the maps, so adding a
// monster or a map adds its card by itself. Press the buttons with your mittens.
//   BtmMainMenu        BE THE MONSTER title, PLAY (you're in the next round; press again to sit out), how
//                      many players are here and ready, the round's status and timer, your monster and map
//                      vote, and who's still standing during a round
//   BtmMonsterSelector a card per monster: a turning preview of the model, its name, movement type and
//                      description, and SELECT (saved for next time). Your pick is lit up.
//   BtmMapSelector     a card per map: a preview picture taken from the map itself, its description,
//                      VOTE, and the votes so far. The map with the most votes (of ready players) is played.
// Picking the monster you want is not the same as being the monster: the round picks WHO is the monster
// (weighted, see MonsterLottery), then that player plays the monster THEY selected.


using SnowmanImprection.Monsters;
using SnowmanImprection.Player;
using UnityEngine;

namespace SnowmanImprection.BeTheMonster
{
    public class BtmMonsterSelector : MonoBehaviour
    {
        public float cardWidth = 1.7f, cardHeight = 2.5f, gap = 0.25f;
        [Tooltip("How tall the turning preview model is (metres).")]
        public float previewHeight = 1.15f;

        PokeButton[] buttons = new PokeButton[0];
        Renderer[] frames = new Renderer[0];
        TextMesh confirm;
        Transform[] figures = new Transform[0];
        float confirmUntil;

        void Start()
        {
            var roster = MonsterRoster.Instance;
            if (!roster) return;
            int n = roster.Count;
            buttons = new PokeButton[n]; frames = new Renderer[n]; figures = new Transform[n];
            float total = n * cardWidth + (n - 1) * gap;
            BtmUi.Text(transform, "Heading", "CHOOSE YOUR MONSTER", new Vector3(0, cardHeight + 0.35f, 0.01f), 0.18f, Color.white);
            confirm = BtmUi.Text(transform, "Confirm", "", new Vector3(0, -0.2f, 0.01f), 0.09f, new Color(0.5f, 1f, 0.6f));
            for (int i = 0; i < n; i++)
            {
                var def = roster.Get(i);
                var card = new GameObject("Card " + def.displayName).transform;
                card.SetParent(transform, false);
                card.localPosition = new Vector3(-total / 2f + cardWidth / 2f + i * (cardWidth + gap), 0, 0);
                frames[i] = BtmUi.Shape(PrimitiveType.Cube, card, "Frame", new Vector3(0, cardHeight / 2f, -0.05f), new Vector3(cardWidth + 0.06f, cardHeight + 0.06f, 0.02f), BtmUi.Flat(def.accent * 0.4f)).GetComponent<Renderer>();
                BtmUi.Shape(PrimitiveType.Cube, card, "Back", new Vector3(0, cardHeight / 2f, -0.03f), new Vector3(cardWidth, cardHeight, 0.02f), BtmUi.Flat(new Color(0.035f, 0.03f, 0.04f)));
                BtmUi.Text(card, "Name", def.displayName.ToUpperInvariant(), new Vector3(0, cardHeight - 0.18f, 0.01f), 0.15f, def.accent);
                BtmUi.Text(card, "Movement", MonsterRoster.MovementLabel(def.movement), new Vector3(0, cardHeight - 0.36f, 0.01f), 0.06f, new Color(1f, 0.85f, 0.45f));
                BtmUi.Text(card, "Description", BtmUi.Wrap(def.description, 34), new Vector3(0, 0.78f, 0.01f), 0.045f, new Color(0.9f, 0.9f, 0.95f), TextAnchor.UpperCenter);
                figures[i] = Preview(def, card, new Vector3(0, cardHeight - 1.6f, 0.25f));
                int index = i;
                buttons[i] = PokeButton.Create(card, "Select", new Vector3(0, 0.18f, 0.01f), cardWidth * 0.7f, 0.24f, def.accent * 0.7f, "SELECT", 0.1f);
                buttons[i].OnPress += () => Select(index);
            }
            Refresh();
        }

        Transform Preview(MonsterDefinition def, Transform card, Vector3 at)
        {
            var spin = new GameObject("Preview").transform;
            spin.SetParent(card, false);
            spin.localPosition = at;
            var pad = BtmUi.Shape(PrimitiveType.Cylinder, spin, "Pad", new Vector3(0, -0.02f, 0), new Vector3(0.9f, 0.02f, 0.9f), BtmUi.Flat(def.accent * 0.5f));
            if (!def.model) return spin;
            var holder = new GameObject("holder"); holder.SetActive(false);
            var go = Instantiate(def.model, holder.transform);
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Destroy(c);
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 2;
            if (def.clips != null && def.clips.Length > 0)
            {
                var cp = go.GetComponent<MonsterClipPlayer>(); if (!cp) cp = go.AddComponent<MonsterClipPlayer>();
                cp.clips = def.clips; cp.startClip = def.idleClip;
            }
            var model = new GameObject("Model").transform;
            model.SetParent(spin, false);
            go.transform.SetParent(model, false);
            Destroy(holder);
            // size it from its bounds, stand it on the pad
            var rs = go.GetComponentsInChildren<Renderer>(true);
            if (rs.Length > 0)
            {
                var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                float s = previewHeight / Mathf.Max(0.01f, b.size.y);
                model.localScale = Vector3.one * s;
                b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                model.position += new Vector3(spin.position.x - b.center.x, spin.position.y - b.min.y, spin.position.z - b.center.z);
            }
            return spin;
        }

        void Select(int i)
        {
            BtmPrefs.Monster = i;
            var me = BtmLocalPlayer.Instance; if (me) me.PrefsChanged();
            var def = MonsterRoster.Instance.Get(i);
            confirm.text = def.displayName.ToUpperInvariant() + " SELECTED";
            confirmUntil = Time.time + 2.5f;
            Audio.GameSounds.PlayAt(Audio.GameSounds.Get(def.roar), transform.position + Vector3.up, 0.5f, 2f, 15f);
            Refresh();
        }

        void Update()
        {
            foreach (var f in figures) if (f) f.Rotate(0f, 25f * Time.deltaTime, 0f, Space.Self);
            if (confirm && confirmUntil > 0f && Time.time > confirmUntil) { confirm.text = ""; confirmUntil = 0f; }
        }

        void Refresh()
        {
            var roster = MonsterRoster.Instance;
            int chosen = BtmPrefs.Monster;
            for (int i = 0; i < buttons.Length; i++)
            {
                var def = roster.Get(i);
                bool on = i == chosen;
                buttons[i].SetLabel(on ? "SELECTED" : "SELECT");
                buttons[i].SetColor(on ? def.accent : def.accent * 0.45f);
                frames[i].sharedMaterial = BtmUi.Flat(on ? def.accent : def.accent * 0.25f);
            }
        }
    }
}
