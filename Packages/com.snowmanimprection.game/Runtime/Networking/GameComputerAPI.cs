// Snowman Imprection - multiplayer
// Everything the in-game computer needs, in one place. When the computer is built, its
// buttons just call these methods. Nothing here draws UI.
//
// Example (computer keyboard):
//   GameComputerAPI.TypeKey('A');          // adds to the code being typed
//   GameComputerAPI.Backspace();
//   GameComputerAPI.JoinTypedCode();       // join/create room with that code
//   GameComputerAPI.ToggleMic();
//   GameComputerAPI.MicVolume += 0.1f;
//   screen.text = GameComputerAPI.StatusText();

using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace SnowmanImprection.Net
{
    public static class GameComputerAPI
    {
        static SnowmanNetwork Net => SnowmanNetwork.Instance;
        static VoiceChat Voice => VoiceChat.Instance;

        // ---------- room code typing ----------
        public static string TypedCode { get; private set; } = "";
        public static void TypeKey(char c) { if (RoomCodes.IsAllowedChar(c) && TypedCode.Length < RoomCodes.MaxLength) TypedCode += char.ToUpperInvariant(c); }
        public static void Backspace() { if (TypedCode.Length > 0) TypedCode = TypedCode.Substring(0, TypedCode.Length - 1); }
        public static void ClearCode() => TypedCode = "";

        // ---------- rooms ----------
        /// Joins the typed code (creates it if empty). Private rooms never show up in quick join.
        public static void JoinTypedCode(bool isPrivate = true) => Net?.JoinRoom(TypedCode, isPrivate);
        public static void JoinRoom(string code, bool isPrivate = true) => Net?.JoinRoom(code, isPrivate);
        public static void QuickJoin() => Net?.QuickJoin();
        public static void LeaveRoom() => Net?.LeaveRoom();
        public static void RefreshPublicRooms() => Net?.RequestRoomList();
        public static string RandomCode() => RoomCodes.Random();

        public static string CurrentRoom => Net != null ? Net.RoomCode : "";
        /// The game mode you're playing (rooms are per mode: the same code in another mode is another room).
        public static GameMode Mode => Net != null ? Net.Mode : GameMode.Survival;
        public static bool InRoom => Net != null && Net.Status == NetStatus.InRoom;
        public static int PlayerCount => Net != null ? Net.PlayerCount : 0;
        public static int MaxPlayers => Net != null ? Net.MaxPlayers : 20;

        // ---------- name ----------
        public static string PlayerName { get => Net != null ? Net.PlayerName : ""; set => Net?.SetPlayerName(value); }

        /// People connected to the game right now (0 = unknown). Refresh with RefreshPublicRooms().
        public static int OnlineCount => Net != null ? Net.OnlineCount : 0;
        public static NetStatus Status => Net != null ? Net.Status : NetStatus.Offline;
        /// Why we can't play online ("UPDATE THE GAME", "BANNED", "RECONNECTING...", ...). Empty when fine.
        public static string ConnectionProblem => Net != null ? Net.ConnectionProblem : "NO NETWORK";

        // ---------- colour ----------
        /// Your snowman colour (snow, darker mittens, opposite-colour hat). Setting it saves it and sends it to the room.
        public static Color32 PlayerColor { get => Net != null ? Net.PlayerColor : SnowmanNetwork.DefaultColor; set => Net?.SetPlayerColor(value); }

        // ---------- mic / audio ----------
        public static bool MicOn { get => Voice != null && Voice.MicOn; set { if (Voice) Voice.MicOn = value; } }
        public static void ToggleMic() => MicOn = !MicOn;
        public static float MicVolume { get => Voice ? Voice.MicVolume : 1f; set { if (Voice) Voice.MicVolume = value; } }
        public static float VoiceVolume { get => Voice ? Voice.VoiceVolume : 1f; set { if (Voice) Voice.VoiceVolume = value; } }
        public static float NoiseGate { get => Voice ? Voice.NoiseGate : 0f; set { if (Voice) Voice.NoiseGate = value; } }
        public static float MicLevel => Voice ? Voice.MicLevel : 0f;
        public static bool HasMicPermission => Voice && Voice.HasMicPermission;
        public static string[] Microphones => VoiceChat.AvailableMics;
        public static string MicDevice { get => Voice ? Voice.MicDevice : ""; set { if (Voice) Voice.MicDevice = value; } }

        public static void MutePlayer(uint id, bool muted) { if (Voice) Voice.SetPlayerMuted(id, muted); }
        public static bool IsPlayerMuted(uint id) => Voice && Voice.IsPlayerMuted(id);
        public static void SetPlayerVolume(uint id, float v) { if (Voice) Voice.SetPlayerVolume(id, v); }

        // ---------- safety ----------
        /// Hide and silence a player for you, saved for every future session too.
        public static void BlockPlayer(uint id, bool blocked) => Net?.SetBlocked(id, blocked);
        public static bool IsPlayerBlocked(uint id) => Net != null && Net.IsBlocked(id);
        public static void ClearBlockList() => Net?.ClearBlockList();
        public static int BlockedCount => Net != null ? Net.BlockedCount : 0;
        /// Report reasons shown on the computer, in the order Option 3 cycles through them.
        public static readonly string[] ReportReasons = { "BAD LANGUAGE", "BAD NAME", "HARASSMENT", "CHEATING" };
        public static void ReportPlayer(uint id, string reason) => Net?.ReportPlayer(id, reason);

        // ---------- player list ----------
        public struct PlayerRow { public uint Id; public string Name; public HeadsetType Headset; public bool MicOn; public bool Talking; public bool MutedByMe; public bool IsMe; public Color32 Color; public bool Blocked; }

        public static List<PlayerRow> Players()
        {
            var rows = new List<PlayerRow>();
            if (Net == null) return rows;
            rows.Add(new PlayerRow { Id = Net.LocalId, Name = Net.PlayerName, Headset = Net.LocalHeadset, MicOn = MicOn, Talking = Voice && Voice.IsTalking, IsMe = true, Color = Net.PlayerColor });
            foreach (var p in Net.Peers.Values)
                rows.Add(new PlayerRow { Id = p.Id, Name = p.Name, Headset = p.Headset, MicOn = p.MicOn,
                                         Talking = Voice && Voice.IsPlayerTalking(p.Id), MutedByMe = IsPlayerMuted(p.Id), Color = p.Color, Blocked = p.Blocked });
            return rows;
        }

        // ---------- screen text ----------
        public static string StatusText()
        {
            if (Net == null) return "NO NETWORK";
            var sb = new StringBuilder();
            switch (Net.Status)
            {
                case NetStatus.Offline: sb.Append("OFFLINE"); break;
                case NetStatus.Connecting: sb.Append("CONNECTING..."); break;
                case NetStatus.Online: sb.Append("ONLINE - NOT IN ROOM"); break;
                case NetStatus.JoiningRoom: sb.Append("JOINING..."); break;
                case NetStatus.InRoom: sb.Append($"ROOM: {Net.RoomCode}  {Net.PlayerCount}/{Net.MaxPlayers}"); break;
            }
            sb.Append("\nCODE: ").Append(TypedCode.Length > 0 ? TypedCode : "_");
            sb.Append("\nMIC: ").Append(MicOn ? "ON" : "OFF");
            if (!HasMicPermission) sb.Append(" (NO PERMISSION)");
            sb.Append($"   MIC VOL: {MicVolume * 100f:0}%   VOICE VOL: {VoiceVolume * 100f:0}%");
            if (InRoom) sb.Append($"\nTHIS HEADSET RUNS {Net.LocalShare * 100f:0}% OF THE WORLD");
            return sb.ToString();
        }
    }
}
