// Snowman Imprection - Be the Monster: the map vote board (one of the three lobby boards)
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
    public class BtmMapSelector : MonoBehaviour
    {
        public float cardWidth = 1.5f, cardHeight = 2.2f, gap = 0.22f;
        public Vector2Int previewSize = new Vector2Int(384, 216);

        PokeButton[] buttons = new PokeButton[0];
        TextMesh[] votes = new TextMesh[0];
        Renderer[] frames = new Renderer[0];
        BtmMap[] maps = new BtmMap[0];
        float nextRefresh;

        void Start()
        {
            var all = BtmMap.All;
            int n = all.Count;
            maps = new BtmMap[n]; buttons = new PokeButton[n]; votes = new TextMesh[n]; frames = new Renderer[n];
            float total = n * cardWidth + Mathf.Max(0, n - 1) * gap;
            BtmUi.Text(transform, "Heading", "VOTE FOR A MAP", new Vector3(0, cardHeight + 0.35f, 0.01f), 0.18f, Color.white);
            BtmUi.Text(transform, "Hint", "Most votes from ready players wins. A tie is decided at random.", new Vector3(0, -0.18f, 0.01f), 0.05f, new Color(1f, 1f, 1f, 0.7f));
            var previews = new RenderTexture[n];
            for (int i = 0; i < n; i++)
            {
                var map = all[i]; maps[i] = map;
                var card = new GameObject("Card " + map.displayName).transform;
                card.SetParent(transform, false);
                card.localPosition = new Vector3(-total / 2f + cardWidth / 2f + i * (cardWidth + gap), 0, 0);
                frames[i] = BtmUi.Shape(PrimitiveType.Cube, card, "Frame", new Vector3(0, cardHeight / 2f, -0.05f), new Vector3(cardWidth + 0.06f, cardHeight + 0.06f, 0.02f), BtmUi.Flat(map.accent * 0.3f)).GetComponent<Renderer>();
                BtmUi.Shape(PrimitiveType.Cube, card, "Back", new Vector3(0, cardHeight / 2f, -0.03f), new Vector3(cardWidth, cardHeight, 0.02f), BtmUi.Flat(new Color(0.035f, 0.03f, 0.04f)));
                BtmUi.Text(card, "Name", map.displayName.ToUpperInvariant(), new Vector3(0, cardHeight - 0.16f, 0.01f), 0.14f, map.accent);
                // the preview picture
                var rt = new RenderTexture(previewSize.x, previewSize.y, 16) { name = "Preview " + map.displayName };
                previews[i] = rt;
                var quad = BtmUi.Shape(PrimitiveType.Quad, card, "Preview", new Vector3(0, cardHeight - 0.72f, -0.015f), new Vector3(cardWidth - 0.12f, (cardWidth - 0.12f) * previewSize.y / previewSize.x, 1f), PreviewMaterial(rt));
                quad.transform.localRotation = Quaternion.Euler(0, 180f, 0); // quads face -Z; the card faces +Z
                BtmUi.Text(card, "Description", BtmUi.Wrap(map.description, 32), new Vector3(0, 0.95f, 0.01f), 0.045f, new Color(0.9f, 0.9f, 0.95f), TextAnchor.UpperCenter);
                votes[i] = BtmUi.Text(card, "Votes", "", new Vector3(0, 0.5f, 0.01f), 0.07f, new Color(1f, 0.85f, 0.45f));
                int index = i;
                buttons[i] = PokeButton.Create(card, "Vote", new Vector3(0, 0.2f, 0.01f), cardWidth * 0.7f, 0.24f, map.accent * 0.6f, "VOTE", 0.1f);
                buttons[i].OnPress += () => Vote(index);
            }
            StartCoroutine(TakePictures(previews));
            Refresh();
        }

        static Material PreviewMaterial(Texture tex)
        {
            Shader sh = null;
            if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null) sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (!sh) sh = Shader.Find("Unlit/Texture");
            var m = new Material(sh) { name = "Map Preview" };
            m.mainTexture = tex;
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            return m;
        }

        /// One picture per map from its preview point, one per frame, while the screen is still faded in.
        System.Collections.IEnumerator TakePictures(RenderTexture[] rts)
        {
            yield return null;
            var go = new GameObject("Map Preview Camera");
            var c = go.AddComponent<Camera>();
            c.enabled = false;
            c.stereoTargetEye = StereoTargetEyeMask.None; // to the texture, not the headset
            c.depth = -10f;
            c.fieldOfView = 70f;
            c.nearClipPlane = 0.1f;
            c.clearFlags = CameraClearFlags.SolidColor;
            var atmo = FindObjectOfType<BtmAtmosphere>();
            for (int i = 0; i < maps.Length; i++)
            {
                var map = maps[i];
                if (!map) continue;
                var p = map.previewPoint ? map.previewPoint : map.transform;
                go.transform.SetPositionAndRotation(p.position, p.rotation);
                BtmAtmosphere.ApplyLook(map, c);
                c.targetTexture = rts[i];
                c.enabled = true;  // rendered with the rest of this frame (works in the built-in pipeline and URP)
                yield return null;
            }
            c.enabled = false;
            c.targetTexture = null;
            Destroy(go);
            if (atmo) atmo.Reapply();
        }

        void Vote(int i)
        {
            var map = maps[i];
            BtmPrefs.MapVote = BtmPrefs.MapVote == map.index ? (byte)255 : (byte)map.index; // press again to take your vote back
            var me = BtmLocalPlayer.Instance; if (me) me.PrefsChanged();
            Refresh();
        }

        void Update()
        {
            if (Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + 0.3f;
            Refresh();
        }

        void Refresh()
        {
            var round = BtmRound.Instance;
            int mine = BtmPrefs.MapVote;
            for (int i = 0; i < maps.Length; i++)
            {
                if (!maps[i]) continue;
                bool on = maps[i].index == mine;
                int n = round ? round.State.VotesFor((byte)maps[i].index) : 0;
                votes[i].text = n == 1 ? "1 VOTE" : n + " VOTES";
                buttons[i].SetLabel(on ? "VOTED" : "VOTE");
                buttons[i].SetColor(on ? maps[i].accent : maps[i].accent * 0.4f);
                frames[i].sharedMaterial = BtmUi.Flat(on ? maps[i].accent : maps[i].accent * 0.2f);
            }
        }
    }
}
