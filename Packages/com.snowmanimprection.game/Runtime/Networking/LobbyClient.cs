// Snowman Imprection - multiplayer
// Talks to the lobby server over TCP (one JSON message per line).
// Polled from the main thread by SnowmanNetwork, so no threading issues with Unity.

using System;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace SnowmanImprection.Net
{
    [Serializable]
    public class LobbyPeer
    {
        public int id; public string name; public int headset; public int weight;
        public string ip; public int port; public string lip; public int lport;
        public string pid; // public player id (stable between sessions, used for block lists and reports)
    }

    [Serializable] public class LobbyRoom { public string code; public int count; public int max; }

    [Serializable]
    public class LobbyMsg
    {
        public string t;
        public int id; public string pid; public string token; public int udpPort;
        public string code; public bool isPrivate; public int max; public int mode = -1; // -1: server too old to know modes
        public LobbyPeer[] peers; public LobbyPeer peer;
        public int w; public string name;
        public string err; public string msg;
        public int kbps; public LobbyRoom[] rooms; public int online; public double s;
    }

    public class LobbyClient
    {
        TcpClient tcp;
        NetworkStream stream;
        Task connectTask;
        readonly byte[] readBuf = new byte[16384];
        readonly StringBuilder line = new();
        readonly Decoder utf8 = Encoding.UTF8.GetDecoder();
        readonly char[] charBuf = new char[16384];
        float lastPing, lastHeard;
        /// Seconds without any message from the server before the connection counts as dead
        /// (catches Wi-Fi drops and the headset waking from sleep, where TCP never reports an error).
        public float SilenceTimeout = 20f;

        public bool Connected => tcp != null && tcp.Connected && stream != null;
        public bool Connecting => connectTask != null && !connectTask.IsCompleted;
        public event Action<LobbyMsg> OnMessage;
        public event Action<string> OnDisconnected;

        public void Connect(string host, int port)
        {
            Close();
            tcp = new TcpClient { NoDelay = true };
            connectTask = tcp.ConnectAsync(host, port);
        }

        public void Close()
        {
            try { stream?.Close(); tcp?.Close(); } catch { }
            stream = null; tcp = null; connectTask = null; writeTask = null; line.Clear(); outQueue?.Clear();
        }

        public void Poll()
        {
            if (tcp == null) return;
            if (stream == null)
            {
                if (connectTask == null || !connectTask.IsCompleted) return;
                if (connectTask.IsFaulted || !tcp.Connected) { Fail("Could not reach the lobby server"); return; }
                stream = tcp.GetStream();
                lastHeard = Time.unscaledTime;
            }
            Flush();
            try
            {
                while (stream != null && stream.DataAvailable)
                {
                    int n = stream.Read(readBuf, 0, readBuf.Length);
                    if (n <= 0) { Fail("Lobby connection closed"); return; }
                    int chars = utf8.GetChars(readBuf, 0, n, charBuf, 0);
                    for (int i = 0; i < chars; i++)
                    {
                        char ch = charBuf[i];
                        if (ch != '\n') { line.Append(ch); continue; }
                        var text = line.ToString(); line.Clear();
                        if (text.Length == 0) continue;
                        LobbyMsg m = null;
                        try { m = JsonUtility.FromJson<LobbyMsg>(text); } catch (Exception e) { Debug.LogWarning("[Lobby] bad message: " + e.Message); }
                        lastHeard = Time.unscaledTime;
                        if (m != null) OnMessage?.Invoke(m);
                    }
                }
                if (stream == null) return;
                if (Time.unscaledTime - lastPing > 5f) { lastPing = Time.unscaledTime; Send("{\"t\":\"ping\"}"); }
                if (Time.unscaledTime - lastHeard > SilenceTimeout) { Fail("Lost the lobby server (no reply)"); return; }
            }
            catch (Exception e) { Fail("Lobby connection lost: " + e.Message); }
        }

        void Fail(string why) { Close(); OnDisconnected?.Invoke(why); }

        // Writes are queued and sent with WriteAsync so a slow upload never freezes a frame.
        readonly Queue<byte[]> outQueue = new();
        Task writeTask;

        public void Send(string json)
        {
            if (tcp == null) return;
            outQueue.Enqueue(Encoding.UTF8.GetBytes(json + "\n"));
            Flush();
        }

        void Flush()
        {
            while (stream != null)
            {
                if (writeTask != null)
                {
                    if (!writeTask.IsCompleted) return;
                    if (writeTask.IsFaulted) { writeTask = null; Fail("Lobby send failed"); return; }
                    writeTask = null;
                }
                if (outQueue.Count == 0) return;
                var b = outQueue.Dequeue();
                try { writeTask = stream.WriteAsync(b, 0, b.Length); }
                catch (Exception e) { Fail("Lobby send failed: " + e.Message); return; }
            }
        }

        // ---- messages ----
        public static string Esc(string s)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in s ?? "")
            {
                if (c == '"' || c == '\\') sb.Append('\\').Append(c);
                else if (c < 32) sb.Append("\\u").Append(((int)c).ToString("x4"));
                else sb.Append(c);
            }
            return sb.Append('"').ToString();
        }

        /// uid: this install's random id (never shown to other players; the server turns it into "pid").
        /// build: game build number, so the server can turn away old builds after an update.
        public void Hello(string name, HeadsetType headset, ushort weight, string localIp, int localPort, string uid, int build)
            => Send($"{{\"t\":\"hello\",\"protocol\":1,\"build\":{build},\"uid\":{Esc(uid)},\"name\":{Esc(name)},\"headset\":{(int)headset},\"weight\":{weight},\"lip\":{Esc(localIp)},\"lport\":{localPort}}}");
        /// Report a player in your room to the server's moderation log.
        public void Report(uint target, string reason) => Send($"{{\"t\":\"report\",\"target\":{target},\"reason\":{Esc(reason)}}}");
        /// mode: the game mode (0 = Survival). Same code in another mode = another room.
        public void Join(string code, bool isPrivate, bool createIfMissing, int mode = 0)
            => Send($"{{\"t\":\"join\",\"code\":{Esc(code)},\"isPrivate\":{(isPrivate ? "true" : "false")},\"create\":{(createIfMissing ? "true" : "false")},\"mode\":{mode}}}");
        public void QuickJoin(int mode = 0) => Send($"{{\"t\":\"quickjoin\",\"mode\":{mode}}}");
        public void Leave() => Send("{\"t\":\"leave\"}");
        public void Weight(ushort w) => Send($"{{\"t\":\"weight\",\"w\":{w}}}");
        public void Name(string n) => Send($"{{\"t\":\"name\",\"name\":{Esc(n)}}}");
        public void ListRooms(int mode = 0) => Send($"{{\"t\":\"list\",\"mode\":{mode}}}");

        /// Rough upload test: sends ~100 KB and the server reports how fast it arrived.
        public void UploadTest()
        {
            Send("{\"t\":\"uptest_begin\"}");
            Send("{\"t\":\"uptest_data\",\"d\":\"" + new string('x', 100_000) + "\"}");
        }
    }
}
