// Snowman Imprection - multiplayer
// A small copy of Server/lobby-server.js (protocol 1) that runs inside the game, so pressing Play
// works without starting the Node server: rooms, room codes, quick join, the player list and the
// UDP address/relay service all work for everyone on this machine.
// LocalLobbyHost starts it automatically when NetSettings points at 127.0.0.1 and no real server
// is running. For players on other devices, run the real server (Server/lobby-server.js).
// Everything runs on the main thread: call Poll() once a frame.

using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using UnityEngine;

namespace SnowmanImprection.Net
{
    public class LocalLobbyServer : IDisposable
    {
        const int Protocol = 1;
        const int MaxPlayers = 20;
        const int MaxLine = 1 << 20;          // same 1 MB line limit as the Node server
        const float ClientTimeout = 30f;      // clients ping every 5 s

        [Serializable]
        class InMsg
        {
            public string t;
            public int protocol;
            public string name; public int headset; public int weight;
            public string lip; public int lport;
            public string code; public bool isPrivate; public bool create = true; public int mode;
            public int w; public string d; public double s;
        }

        class Client
        {
            public int id;
            public string token;
            public TcpClient tcp;
            public NetworkStream stream;
            public Decoder utf8 = Encoding.UTF8.GetDecoder();
            public StringBuilder line = new();
            public string name = "Player";
            public int headset, weight = 100;
            public string lip = ""; public int lport;
            public string room;
            public IPEndPoint udp;
            public float upStart = -1f;
            public float lastHeard;
        }

        class Room { public string key, code; public int mode; public bool isPrivate; public readonly List<int> members = new(); }

        // Game modes share codes but not rooms (same as lobby-server.js): key = code, or "mode:code".
        static int CleanMode(int m) => m >= 0 && m <= 15 ? m : 0;
        static string RoomKey(string code, int mode) => mode > 0 ? mode + ":" + code : code;

        public int TcpPort { get; }
        public int UdpPort { get; }
        public int ClientCount => clients.Count;

        readonly TcpListener listener;
        readonly UdpClient udp;
        readonly Dictionary<int, Client> clients = new();
        readonly Dictionary<string, Client> byToken = new();
        readonly Dictionary<string, Room> rooms = new();
        readonly byte[] readBuf = new byte[16384];
        readonly char[] charBuf = new char[16384];
        readonly System.Random rng = new();
        int nextId = 1;

        LocalLobbyServer(TcpListener l, UdpClient u, int tcpPort, int udpPort)
        {
            listener = l; udp = u; TcpPort = tcpPort; UdpPort = udpPort;
        }

        /// Tries to open the TCP and UDP ports on this machine. Returns false (and no server) if
        /// either port is taken, which usually means the real lobby server is already running.
        public static bool TryStart(int tcpPort, int udpPort, out LocalLobbyServer server)
        {
            server = null;
            TcpListener l = null; UdpClient u = null;
            try
            {
                l = new TcpListener(IPAddress.Loopback, tcpPort);
                l.Server.ExclusiveAddressUse = true;
                l.Start();
                u = new UdpClient(new IPEndPoint(IPAddress.Loopback, udpPort));
                server = new LocalLobbyServer(l, u, tcpPort, udpPort);
                return true;
            }
            catch (SocketException)
            {
                try { l?.Stop(); } catch { }
                try { u?.Close(); } catch { }
                return false;
            }
        }

        public void Dispose()
        {
            foreach (var c in new List<Client>(clients.Values)) Drop(c);
            try { listener.Stop(); } catch { }
            try { udp.Close(); } catch { }
        }

        public void Poll()
        {
            float now = Time.unscaledTime;
            try { while (listener.Pending()) Accept(listener.AcceptTcpClient(), now); }
            catch (Exception e) { Debug.LogWarning("[LocalLobby] accept failed: " + e.Message); }

            foreach (var c in new List<Client>(clients.Values)) ReadClient(c, now);
            PollUdp();
        }

        // ------------------------------------------------------------------ TCP
        void Accept(TcpClient tcp, float now)
        {
            tcp.NoDelay = true;
            var c = new Client
            {
                id = nextId++, tcp = tcp, stream = tcp.GetStream(), lastHeard = now,
                token = Guid.NewGuid().ToString("N"), // 32 hex chars = 16 bytes, like the Node server
            };
            clients[c.id] = c;
            byToken[c.token] = c;
        }

        void ReadClient(Client c, float now)
        {
            try
            {
                if (!c.tcp.Connected) { Drop(c); return; }
                // A closed socket reads as "readable with 0 bytes".
                if (c.tcp.Client.Poll(0, SelectMode.SelectRead) && c.tcp.Available == 0) { Drop(c); return; }
                while (clients.ContainsKey(c.id) && c.stream.DataAvailable)
                {
                    int n = c.stream.Read(readBuf, 0, readBuf.Length);
                    if (n <= 0) { Drop(c); return; }
                    c.lastHeard = now;
                    int chars = c.utf8.GetChars(readBuf, 0, n, charBuf, 0);
                    for (int i = 0; i < chars; i++)
                    {
                        char ch = charBuf[i];
                        if (ch != '\n') { c.line.Append(ch); continue; }
                        var text = c.line.ToString(); c.line.Clear();
                        if (text.Length == 0) continue;
                        InMsg m = null;
                        try { m = JsonUtility.FromJson<InMsg>(text); } catch { /* ignore bad input */ }
                        if (m != null && !string.IsNullOrEmpty(m.t)) Handle(c, m, now);
                        if (!clients.ContainsKey(c.id)) return;
                    }
                    if (c.line.Length > MaxLine) { Drop(c); return; }
                }
                if (now - c.lastHeard > ClientTimeout) Drop(c);
            }
            catch (Exception) { Drop(c); }
        }

        void Send(Client c, string json)
        {
            if (c?.stream == null) return;
            try
            {
                var b = Encoding.UTF8.GetBytes(json + "\n");
                c.stream.Write(b, 0, b.Length); // loopback: never blocks for long
            }
            catch (Exception) { Drop(c); }
        }

        void Drop(Client c)
        {
            if (!clients.Remove(c.id)) return;
            byToken.Remove(c.token);
            LeaveRoom(c);
            try { c.stream?.Close(); c.tcp?.Close(); } catch { }
            c.stream = null;
        }

        // ------------------------------------------------------------------ protocol (same as lobby-server.js)
        static string Q(string s) => LobbyClient.Esc(s);

        string PeerInfo(Client c) =>
            $"{{\"id\":{c.id},\"name\":{Q(c.name)},\"headset\":{c.headset},\"weight\":{c.weight}," +
            $"\"ip\":{Q(c.udp != null ? c.udp.Address.ToString() : "")},\"port\":{(c.udp != null ? c.udp.Port : 0)}," +
            $"\"lip\":{Q(c.lip)},\"lport\":{c.lport}}}";

        void Broadcast(Room room, string json, int exceptId)
        {
            foreach (var id in room.members.ToArray())
                if (id != exceptId && clients.TryGetValue(id, out var c)) Send(c, json);
        }

        Room RoomOf(Client c) => c.room != null && rooms.TryGetValue(c.room, out var r) ? r : null;

        void Handle(Client c, InMsg m, float now)
        {
            switch (m.t)
            {
                case "hello":
                    if (m.protocol != Protocol) { Send(c, "{\"t\":\"error\",\"err\":\"old_version\",\"msg\":\"Update the game\"}"); return; }
                    c.name = Clip(m.name, "Player");
                    c.headset = m.headset;
                    c.weight = Mathf.Clamp(m.weight, 1, 65535);
                    c.lip = m.lip ?? ""; c.lport = m.lport;
                    Send(c, $"{{\"t\":\"welcome\",\"id\":{c.id},\"token\":{Q(c.token)},\"udpPort\":{UdpPort}}}");
                    return;
                case "join": JoinRoom(c, m.code, m.isPrivate, m.create, m.mode); return;
                case "quickjoin": QuickJoin(c, m.mode); return;
                case "leave": LeaveRoom(c); Send(c, "{\"t\":\"left\"}"); return;
                case "weight":
                {
                    c.weight = Mathf.Clamp(m.w, 1, 65535);
                    var room = RoomOf(c);
                    if (room != null) Broadcast(room, $"{{\"t\":\"weight\",\"id\":{c.id},\"w\":{c.weight}}}", c.id);
                    return;
                }
                case "name":
                {
                    c.name = Clip(m.name, "Player");
                    var room = RoomOf(c);
                    if (room != null) Broadcast(room, $"{{\"t\":\"name\",\"id\":{c.id},\"name\":{Q(c.name)}}}", c.id);
                    return;
                }
                case "list":
                {
                    var sb = new StringBuilder("{\"t\":\"rooms\",\"rooms\":[");
                    int n = 0;
                    foreach (var r in rooms.Values)
                    {
                        if (r.isPrivate || r.mode != CleanMode(m.mode) || n >= 50) continue;
                        if (n++ > 0) sb.Append(',');
                        sb.Append($"{{\"code\":{Q(r.code)},\"count\":{r.members.Count},\"max\":{MaxPlayers}}}");
                    }
                    sb.Append("],\"online\":").Append(clients.Count).Append('}');
                    Send(c, sb.ToString());
                    return;
                }
                case "uptest_begin": c.upStart = now; return;
                case "uptest_data":
                {
                    if (c.upStart < 0) return;
                    float secs = Mathf.Max(now - c.upStart, 0.01f);
                    int bytes = m.d != null ? m.d.Length : 0;
                    c.upStart = -1f;
                    Send(c, $"{{\"t\":\"uptest_result\",\"kbps\":{Mathf.RoundToInt(bytes * 8 / 1000f / secs)}}}");
                    return;
                }
                case "ping":
                    Send(c, "{\"t\":\"pong\",\"s\":" + m.s.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}");
                    return;
                // anything newer (e.g. "report") is ignored, like the Node server does
            }
        }

        static string Clip(string s, string fallback)
        {
            if (string.IsNullOrEmpty(s)) s = fallback;
            return s.Length > 24 ? s.Substring(0, 24) : s;
        }

        void JoinRoom(Client c, string code, bool isPrivate, bool createIfMissing, int mode = 0)
        {
            mode = CleanMode(mode);
            code = (code ?? "").Trim().ToUpperInvariant();
            if (!RoomCodes.IsValid(code)) { Send(c, "{\"t\":\"error\",\"err\":\"bad_code\",\"msg\":\"Codes are 3-10 letters or numbers\"}"); return; }
            string key = RoomKey(code, mode);
            if (!rooms.TryGetValue(key, out var room))
            {
                if (!createIfMissing) { Send(c, "{\"t\":\"error\",\"err\":\"no_room\",\"msg\":\"Room not found\"}"); return; }
                room = new Room { key = key, code = code, mode = mode, isPrivate = isPrivate };
                rooms[key] = room;
            }
            if (room.members.Contains(c.id)) return;
            if (room.members.Count >= MaxPlayers) { Send(c, "{\"t\":\"error\",\"err\":\"room_full\",\"msg\":\"Room is full\"}"); return; }
            LeaveRoom(c);
            room.members.Add(c.id);
            c.room = key;

            var sb = new StringBuilder();
            foreach (var id in room.members)
                if (id != c.id && clients.TryGetValue(id, out var p)) { if (sb.Length > 0) sb.Append(','); sb.Append(PeerInfo(p)); }
            Send(c, $"{{\"t\":\"joined\",\"code\":{Q(code)},\"mode\":{mode},\"isPrivate\":{(room.isPrivate ? "true" : "false")},\"max\":{MaxPlayers},\"peers\":[{sb}]}}");
            Broadcast(room, $"{{\"t\":\"peer_join\",\"peer\":{PeerInfo(c)}}}", c.id);
        }

        void QuickJoin(Client c, int mode = 0)
        {
            mode = CleanMode(mode);
            foreach (var room in rooms.Values)
                if (!room.isPrivate && room.mode == mode && room.members.Count < MaxPlayers && !room.members.Contains(c.id))
                { JoinRoom(c, room.code, false, false, mode); return; }
            JoinRoom(c, RandomCode(mode), false, true, mode);
        }

        string RandomCode(int mode = 0)
        {
            const string a = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
            string s;
            do
            {
                var b = new StringBuilder();
                for (int i = 0; i < 5; i++) b.Append(a[rng.Next(a.Length)]);
                s = b.ToString();
            } while (rooms.ContainsKey(RoomKey(s, mode)));
            return s;
        }

        void LeaveRoom(Client c)
        {
            var room = RoomOf(c);
            c.room = null;
            if (room == null) return;
            room.members.Remove(c.id);
            Broadcast(room, $"{{\"t\":\"peer_leave\",\"id\":{c.id}}}", c.id);
            if (room.members.Count == 0) rooms.Remove(room.key);
        }

        // ------------------------------------------------------------------ UDP
        //  0x01 REGISTER [token 16 bytes]         -> learns the address, replies 0x04
        //  0x02 RELAY    [target u32 LE][payload] -> forwarded as 0x03 [from u32 LE][payload]
        void PollUdp()
        {
            try
            {
                while (udp.Available > 0)
                {
                    var ep = new IPEndPoint(IPAddress.Any, 0);
                    byte[] msg = udp.Receive(ref ep);
                    if (msg.Length < 1) continue;
                    if (msg[0] == 0x01 && msg.Length == 17) Register(msg, ep);
                    else if (msg[0] == 0x02 && msg.Length > 5 && msg.Length <= 1400) Relay(msg, ep);
                }
            }
            catch (SocketException) { /* e.g. ICMP port unreachable from a closed peer: ignore */ }
            catch (ObjectDisposedException) { }
        }

        void Register(byte[] msg, IPEndPoint ep)
        {
            var hex = new StringBuilder(32);
            for (int i = 1; i < 17; i++) hex.Append(msg[i].ToString("x2"));
            if (!byToken.TryGetValue(hex.ToString(), out var c)) return;
            bool changed = c.udp == null || !c.udp.Equals(ep);
            c.udp = ep;
            udp.Send(new byte[] { 0x04 }, 1, ep);
            if (changed)
            {
                var room = RoomOf(c);
                if (room != null) Broadcast(room, $"{{\"t\":\"endpoint\",\"peer\":{PeerInfo(c)}}}", c.id);
            }
        }

        void Relay(byte[] msg, IPEndPoint ep)
        {
            Client from = null;
            foreach (var c in clients.Values) if (c.udp != null && c.udp.Equals(ep)) { from = c; break; }
            if (from == null || from.room == null) return;
            int target = BitConverter.ToInt32(msg, 1); // little-endian on every platform Unity ships
            if (!clients.TryGetValue(target, out var to) || to.room != from.room || to.udp == null) return;
            var outMsg = new byte[msg.Length];
            outMsg[0] = 0x03;
            var idBytes = BitConverter.GetBytes(from.id);
            Buffer.BlockCopy(idBytes, 0, outMsg, 1, 4);
            Buffer.BlockCopy(msg, 5, outMsg, 5, msg.Length - 5);
            udp.Send(outMsg, outMsg.Length, to.udp);
        }
    }
}
