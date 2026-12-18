// Snowman Imprection - Be the Monster: the main board (one of the three lobby boards)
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
}
