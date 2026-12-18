// Snowman Imprection - Be the Monster: the lobby menus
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
    public class BtmMainMenu : MonoBehaviour
    {
        public float width = 3.6f, height = 2.6f;

        TextMesh players, status, mine, roster, hint;
        PokeButton play;
        BtmRound round;
        float nextRefresh;

        void Start()
        {
            round = BtmRound.Instance;
            var accent = new Color(1f, 0.2f, 0.12f);
            BtmUi.Shape(PrimitiveType.Cube, transform, "Board", new Vector3(0, height / 2f, -0.03f), new Vector3(width, height, 0.04f), BtmUi.Flat(new Color(0.03f, 0.025f, 0.03f)));
            BtmUi.Shape(PrimitiveType.Cube, transform, "Top Bar", new Vector3(0, height - 0.04f, -0.005f), new Vector3(width, 0.06f, 0.02f), BtmUi.Flat(accent));
            BtmUi.Text(transform, "Title", "BE THE MONSTER", new Vector3(0, height - 0.32f, 0.01f), 0.3f, accent);
            players = BtmUi.Text(transform, "Players", "", new Vector3(0, height - 0.68f, 0.01f), 0.11f, Color.white);
            status = BtmUi.Text(transform, "Status", "", new Vector3(0, height - 0.95f, 0.01f), 0.1f, new Color(1f, 0.85f, 0.45f));
            mine = BtmUi.Text(transform, "Mine", "", new Vector3(0, height - 1.25f, 0.01f), 0.075f, new Color(0.75f, 0.85f, 1f));
            roster = BtmUi.Text(transform, "Roster", "", new Vector3(0, 0.5f, 0.01f), 0.06f, new Color(1f, 1f, 1f, 0.8f), TextAnchor.UpperCenter);
            play = PokeButton.Create(transform, "PLAY", new Vector3(0, height - 1.75f, 0.01f), 1.4f, 0.36f, new Color(0.15f, 0.6f, 0.2f), "PLAY", 0.16f);
            play.cooldown = 0.6f;
            hint = BtmUi.Text(transform, "Hint", "", new Vector3(0, height - 2.03f, 0.01f), 0.05f, new Color(1f, 1f, 1f, 0.7f));
            play.OnPress += () => { var me = BtmLocalPlayer.Instance; if (me) me.ToggleReady(); Refresh(); };
            Refresh();
        }

        void Update()
        {
            if (Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + 0.25f;
            Refresh();
        }

        void Refresh()
        {
            if (!round || !play) return;
            var s = round.State;
            var meP = BtmLocalPlayer.Instance;
            bool ready = meP && meP.Ready;
            play.SetLabel(ready ? "READY!" : "PLAY");
            play.SetColor(ready ? new Color(0.85f, 0.55f, 0.1f) : new Color(0.15f, 0.6f, 0.2f));
            if (hint) hint.text = ready ? "You're in the next round. Press again to sit out." : "Press PLAY to be in the next round.";

            int min = Application.isEditor && round.settings.allowSoloInEditor && s.Players.Count <= 1 ? 1 : Mathf.Max(1, round.settings.minPlayers);
            players.text = $"{s.Players.Count} PLAYER{(s.Players.Count == 1 ? "" : "S")} HERE   {s.ReadyCount} READY";

            string st;
            if (!round.Synced) st = "JOINING THE ROUND...";
            else switch (s.Phase)
            {
                case BtmPhase.Waiting: st = s.ReadyCount < min ? $"WAITING FOR PLAYERS  ({s.ReadyCount}/{min} READY)" : "STARTING..."; break;
                case BtmPhase.Countdown: st = "ROUND STARTS IN " + Mathf.CeilToInt(round.PhaseSecondsLeft); break;
                case BtmPhase.HeadStart: st = "MONSTER RELEASED IN " + Mathf.CeilToInt(round.PhaseSecondsLeft); break;
                case BtmPhase.Hunt: st = "HUNT IN PROGRESS  " + BtmUi.Clock(round.PhaseSecondsLeft); break;
                default: st = s.Winner == BtmWinner.Monster ? "THE MONSTER WON" : "THE SURVIVORS WON"; break;
            }
            status.text = st;

            var roster0 = MonsterRoster.Instance;
            var def = roster0 ? roster0.Get(BtmPrefs.Monster) : null;
            var vote = BtmMap.Get(BtmPrefs.MapVote);
            mine.text = "YOUR MONSTER: " + (def != null ? def.displayName.ToUpperInvariant() : "-") + "     YOUR MAP VOTE: " + (vote ? vote.displayName.ToUpperInvariant() : "ANY");

            if (s.InRound)
            {
                var map = round.RoundMap;
                var sb = new System.Text.StringBuilder();
                sb.Append("MAP: ").Append(map ? map.displayName.ToUpperInvariant() : "?").Append("    MONSTER: ")
                  .Append(BtmPlayers.NameOf(s.MonsterId)).Append(" (").Append(round.RoundMonster != null ? round.RoundMonster.displayName : "?").Append(")\n");
                int shown = 0;
                foreach (var p in s.Players)
                {
                    if (p.Role != BtmRole.Survivor) continue;
                    sb.Append(BtmPlayers.NameOf(p.Id)).Append(p.Eliminated ? "  - CAUGHT" : "  " + BtmHud.Hearts(round.settings.maxHits - p.Hits, round.settings.maxHits));
                    sb.Append(++shown % 2 == 0 ? "\n" : "      ");
                }
                roster.text = sb.ToString();
            }
            else roster.text = "Press PLAY to join the next round.\nThe monster is picked at random, but the longer you go\nwithout being it, the likelier you are to be picked.";
        }
    }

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
