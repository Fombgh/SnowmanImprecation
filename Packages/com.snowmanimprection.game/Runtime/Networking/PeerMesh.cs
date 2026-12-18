// Snowman Imprection - multiplayer
// Direct UDP links between every headset in the room (a "mesh").
// 1. Registers with the lobby server over UDP so the server learns our public address.
// 2. "Punches" through home routers by sending to each peer's public and local address.
// 3. If no direct link within a few seconds, falls back to the lobby server's relay.
//    A link only counts as direct once a punch has gone BOTH ways (we got an ack back), and it
//    drops back to the relay if direct packets stop, so one-way router blocks can't hide a player.
// 4. A peer that goes silent is never dropped here: the link resets and reconnects. Only the
//    lobby server decides when someone has left the room.
// Supports unreliable messages (poses, voice) and reliable ones (events, mic state).

using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using UnityEngine;

namespace SnowmanImprection.Net
{
    public class PeerLink
    {
        public uint Id;
        public IPEndPoint PublicEP, LocalEP, DirectEP;
        public IPEndPoint PunchEP;   // where their punches actually came from (router may rewrite the port)
        public bool Direct;          // linked headset-to-headset
        public bool Relayed;         // going through the lobby server
        public bool Ready => Direct || Relayed;
        public float LinkStarted, LastHeard, LastPunch, LastPing, LastDirectHeard;
        public float RttMs = 100f;
        // reliable channel
        public ushort NextSeq;
        public readonly Dictionary<ushort, PendingReliable> Pending = new();
        public readonly HashSet<ushort> SeenRecent = new();
        public readonly Queue<ushort> SeenOrder = new();
    }

    public class PendingReliable { public byte[] Data; public float LastSend, Created; public int Tries; }

    public class PeerMesh
    {
        // packet kinds (first byte)
        const byte K_REGISTER = 0x01, K_RELAY = 0x02, K_RELAYED = 0x03, K_REG_ACK = 0x04;
        const byte K_PUNCH = 0x10, K_PUNCH_ACK = 0x11, K_PING = 0x12, K_PONG = 0x13;
        const byte K_UNREL = 0x20, K_REL = 0x21, K_ACK = 0x22;

        Socket sock;
        IPEndPoint serverEP;
        byte[] token;
        float lastRegister; bool registered;
        readonly byte[] recvBuf = new byte[2048];
        readonly byte[] sendBuf = new byte[2048];
        readonly NetReader reader = new();
        readonly Dictionary<uint, PeerLink> links = new();
        public uint LocalId;
        public float DirectTimeout = 4f, PeerTimeout = 10f;
        /// Seconds without a direct packet before a direct link is treated as broken (pings run every second).
        public float DirectLostTimeout = 3f;
        /// Seconds a reliable message keeps being resent before it is given up.
        public float ReliableGiveUp = 15f;

        public IReadOnlyDictionary<uint, PeerLink> Links => links;
        public int LocalPort => sock != null ? ((IPEndPoint)sock.LocalEndPoint).Port : 0;
        public long BytesSent { get; private set; }

        /// (fromPeer, reader positioned at the message payload)
        public event Action<uint, NetReader> OnData;
        public event Action<uint> OnPeerLinked;
        /// The peer went silent. The link is NOT removed: it resets and keeps trying to reconnect.
        public event Action<uint> OnPeerTimedOut;

        public void Open()
        {
            Close();
            sock = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { Blocking = false };
            sock.Bind(new IPEndPoint(IPAddress.Any, 0));
        }

        public void Close()
        {
            try { sock?.Close(); } catch { }
            sock = null; links.Clear(); registered = false;
        }

        public void SetServer(string host, int udpPort, string tokenHex, uint localId)
        {
            var addrs = Dns.GetHostAddresses(host);
            IPAddress ip = Array.Find(addrs, a => a.AddressFamily == AddressFamily.InterNetwork) ?? addrs[0];
            serverEP = new IPEndPoint(ip, udpPort);
            token = new byte[16];
            for (int i = 0; i < 16; i++) token[i] = Convert.ToByte(tokenHex.Substring(i * 2, 2), 16);
            LocalId = localId; registered = false; lastRegister = -99f;
        }

        public static string GetLocalIPv4()
        {
            try
            {
                using var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                s.Connect("8.8.8.8", 65530); // no packet is sent, just picks the LAN interface
                return ((IPEndPoint)s.LocalEndPoint).Address.ToString();
            }
            catch { return "127.0.0.1"; }
        }

        // ---------- peers ----------
        public void AddOrUpdatePeer(uint id, string ip, int port, string lip, int lport)
        {
            if (id == LocalId) return;
            if (!links.TryGetValue(id, out var l))
            {
                l = new PeerLink { Id = id, LinkStarted = Time.unscaledTime, LastHeard = Time.unscaledTime };
                links[id] = l;
            }
            if (!string.IsNullOrEmpty(ip) && port > 0 && IPAddress.TryParse(ip, out var a)) l.PublicEP = new IPEndPoint(a, port);
            if (!string.IsNullOrEmpty(lip) && lport > 0 && IPAddress.TryParse(lip, out var b)) l.LocalEP = new IPEndPoint(b, lport);
            // New address: punch again, but keep using the relay meanwhile so the player doesn't vanish.
            if (!l.Direct && !l.Relayed) l.LinkStarted = Time.unscaledTime;
        }

        public void RemovePeer(uint id) => links.Remove(id);

        // ---------- sending ----------
        public void SendUnreliable(uint to, byte[] data, int len)
        {
            if (!links.TryGetValue(to, out var l) || !l.Ready) return;
            sendBuf[0] = K_UNREL; WriteU32(sendBuf, 1, LocalId);
            Buffer.BlockCopy(data, 0, sendBuf, 5, len);
            Raw(l, sendBuf, 5 + len);
        }

        public void SendReliable(uint to, byte[] data, int len)
        {
            if (!links.TryGetValue(to, out var l)) return;
            ushort seq = l.NextSeq++;
            var pkt = new byte[7 + len];
            pkt[0] = K_REL; WriteU32(pkt, 1, LocalId); pkt[5] = (byte)seq; pkt[6] = (byte)(seq >> 8);
            Buffer.BlockCopy(data, 0, pkt, 7, len);
            var p = new PendingReliable { Data = pkt, LastSend = -99f, Created = Time.unscaledTime };
            l.Pending[seq] = p;
            if (l.Ready) { Raw(l, pkt, pkt.Length); p.LastSend = Time.unscaledTime; p.Tries = 1; }
        }

        void Raw(PeerLink l, byte[] data, int len)
        {
            if (sock == null) return;
            try
            {
                if (l.Direct) { sock.SendTo(data, 0, len, SocketFlags.None, l.DirectEP); BytesSent += len; }
                else if (l.Relayed && serverEP != null)
                {
                    var r = new byte[len + 5];
                    r[0] = K_RELAY; WriteU32(r, 1, l.Id); Buffer.BlockCopy(data, 0, r, 5, len);
                    sock.SendTo(r, 0, r.Length, SocketFlags.None, serverEP); BytesSent += r.Length;
                }
            }
            catch (SocketException) { }
        }

        void Small(EndPoint ep, byte kind, uint extra = 0, bool withExtra = false)
        {
            if (sock == null || ep == null) return;
            var b = new byte[withExtra ? 9 : 5];
            b[0] = kind; WriteU32(b, 1, LocalId); if (withExtra) WriteU32(b, 5, extra);
            try { sock.SendTo(b, 0, b.Length, SocketFlags.None, ep); } catch (SocketException) { }
        }

        void SmallTo(PeerLink l, byte kind, uint extra = 0, bool withExtra = false)
        {
            var b = new byte[withExtra ? 9 : 5];
            b[0] = kind; WriteU32(b, 1, LocalId); if (withExtra) WriteU32(b, 5, extra);
            Raw(l, b, b.Length);
        }

        // ---------- update ----------
        public void Poll()
        {
            if (sock == null) return;
            float now = Time.unscaledTime;

            if (serverEP != null && now - lastRegister > (registered ? 15f : 1f))
            {
                lastRegister = now;
                var b = new byte[17]; b[0] = K_REGISTER; Buffer.BlockCopy(token, 0, b, 1, 16);
                try { sock.SendTo(b, serverEP); } catch (SocketException) { }
            }

            Receive(now);

            var dead = (List<uint>)null;
            foreach (var l in links.Values)
            {
                if (l.Direct && now - l.LastDirectHeard > DirectLostTimeout)
                {
                    // Our direct packets may still leave, but nothing comes back directly: the path is
                    // one-way or dead. Use the relay (both ways work through the server) and re-punch.
                    l.Direct = false; l.DirectEP = null; l.LinkStarted = now;
                    l.Relayed = serverEP != null;
                    Debug.Log($"[Mesh] peer {l.Id}: direct link lost, " + (l.Relayed ? "using relay" : "re-punching"));
                }
                if (!l.Direct)
                {
                    if (now - l.LastPunch > (l.Relayed ? 2f : 0.2f))
                    {
                        l.LastPunch = now;
                        Small(l.PublicEP, K_PUNCH); Small(l.LocalEP, K_PUNCH);
                        if (l.PunchEP != null && !l.PunchEP.Equals(l.PublicEP) && !l.PunchEP.Equals(l.LocalEP)) Small(l.PunchEP, K_PUNCH);
                    }
                    if (!l.Relayed && now - l.LinkStarted > DirectTimeout && serverEP != null)
                    {
                        l.Relayed = true; l.LastHeard = now;
                        Debug.Log($"[Mesh] peer {l.Id}: no direct link, using relay");
                        OnPeerLinked?.Invoke(l.Id);
                    }
                }
                if (l.Ready && now - l.LastPing > 1f) { l.LastPing = now; SmallTo(l, K_PING, (uint)(now * 1000f), true); }

                if (l.Ready)
                {
                    float resend = Mathf.Max(0.1f, l.RttMs * 1.5f / 1000f);
                    List<ushort> drop = null;
                    foreach (var kv in l.Pending)
                    {
                        var p = kv.Value;
                        if (now - p.LastSend < resend) continue;
                        if (now - p.Created > ReliableGiveUp) { (drop ??= new()).Add(kv.Key); continue; }
                        Raw(l, p.Data, p.Data.Length); p.LastSend = now; p.Tries++;
                    }
                    if (drop != null) foreach (var s in drop) l.Pending.Remove(s);
                }

                if (l.Ready && now - l.LastHeard > PeerTimeout)
                {
                    // Don't forget the peer (that used to hide them for good while others still saw them).
                    // Start the link over; the lobby server says when someone really left.
                    l.Direct = false; l.Relayed = false; l.DirectEP = null;
                    l.LinkStarted = now; l.LastHeard = now;
                    (dead ??= new()).Add(l.Id);
                }
            }
            if (dead != null) foreach (var id in dead) { Debug.LogWarning($"[Mesh] peer {id}: silent, reconnecting"); OnPeerTimedOut?.Invoke(id); }
        }

        void Receive(float now)
        {
            EndPoint from = new IPEndPoint(IPAddress.Any, 0);
            for (int guard = 0; guard < 512; guard++)
            {
                int n;
                try { if (sock.Available <= 0) return; n = sock.ReceiveFrom(recvBuf, ref from); }
                catch (SocketException) { return; }
                if (n < 1) continue;
                var ep = (IPEndPoint)from;

                if (recvBuf[0] == K_REG_ACK) { registered = true; continue; }
                if (recvBuf[0] == K_RELAYED)
                {
                    if (serverEP == null || !ep.Equals(serverEP) || n < 10) continue;
                    uint relFrom = ReadU32(recvBuf, 1);
                    if (!links.TryGetValue(relFrom, out var rl)) continue;
                    // trust the server's "from" over the inner one
                    Handle(rl, recvBuf, 5, n - 5, now, null);
                    continue;
                }
                if (n < 5) continue;
                uint pid = ReadU32(recvBuf, 1);
                if (!links.TryGetValue(pid, out var l)) continue;
                // direct packets only from addresses we know for this peer
                bool known = (l.DirectEP != null && ep.Equals(l.DirectEP)) ||
                             (l.PublicEP != null && ep.Equals(l.PublicEP)) ||
                             (l.LocalEP != null && ep.Equals(l.LocalEP)) ||
                             recvBuf[0] == K_PUNCH || recvBuf[0] == K_PUNCH_ACK; // NAT may rewrite the port
                if (!known) continue;
                Handle(l, recvBuf, 0, n, now, ep);
            }
        }

        void Handle(PeerLink l, byte[] b, int off, int n, float now, IPEndPoint directFrom)
        {
            if (n < 5) return;
            byte kind = b[off];
            l.LastHeard = now;
            if (directFrom != null && l.Direct && directFrom.Equals(l.DirectEP)) l.LastDirectHeard = now;
            switch (kind)
            {
                case K_PUNCH:
                    // Their packets reach us. That alone doesn't prove ours reach them, so only answer
                    // (and punch back at the address they came from); the link goes direct on the ack.
                    if (directFrom != null)
                    {
                        Small(directFrom, K_PUNCH_ACK);
                        if (!l.Direct) l.PunchEP = directFrom;
                    }
                    break;
                case K_PUNCH_ACK:
                    // Our punch reached them and their answer reached us: both directions work.
                    if (directFrom != null && !l.Direct)
                    {
                        bool wasReady = l.Ready;
                        l.Direct = true; l.Relayed = false; l.DirectEP = directFrom; l.LastDirectHeard = now;
                        Debug.Log($"[Mesh] peer {l.Id}: direct link {directFrom}");
                        if (!wasReady) OnPeerLinked?.Invoke(l.Id);
                    }
                    break;
                case K_PING:
                    if (n >= 9) SmallTo(l, K_PONG, ReadU32(b, off + 5), true);
                    break;
                case K_PONG:
                    if (n >= 9)
                    {
                        float sent = ReadU32(b, off + 5) / 1000f;
                        float rtt = Mathf.Max(0f, (now - sent) * 1000f);
                        l.RttMs = Mathf.Lerp(l.RttMs, rtt, 0.2f);
                    }
                    break;
                case K_UNREL:
                    OnData?.Invoke(l.Id, reader.Set(b, off + 5, n - 5));
                    break;
                case K_REL:
                    if (n < 7) return;
                    ushort seq = (ushort)(b[off + 5] | (b[off + 6] << 8));
                    var ack = new byte[7]; ack[0] = K_ACK; WriteU32(ack, 1, LocalId); ack[5] = (byte)seq; ack[6] = (byte)(seq >> 8);
                    Raw(l, ack, 7);
                    if (l.SeenRecent.Contains(seq)) return; // duplicate
                    l.SeenRecent.Add(seq); l.SeenOrder.Enqueue(seq);
                    if (l.SeenOrder.Count > 1024) l.SeenRecent.Remove(l.SeenOrder.Dequeue());
                    OnData?.Invoke(l.Id, reader.Set(b, off + 7, n - 7));
                    break;
                case K_ACK:
                    if (n >= 7) l.Pending.Remove((ushort)(b[off + 5] | (b[off + 6] << 8)));
                    break;
            }
        }

        public float AveragePingMs()
        {
            if (links.Count == 0) return 60f;
            float sum = 0; int c = 0;
            foreach (var l in links.Values) if (l.Ready) { sum += l.RttMs; c++; }
            return c > 0 ? sum / c : 60f;
        }

        static void WriteU32(byte[] b, int o, uint v) { b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); b[o + 2] = (byte)(v >> 16); b[o + 3] = (byte)(v >> 24); }
        static uint ReadU32(byte[] b, int o) => (uint)(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24));
    }
}
