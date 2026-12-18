// Snowman Imprection - multiplayer tools
// Made by itself when the game starts (nothing to set up). Listens for other players' items (NetItem):
// spawns the ones they buy, moves them, and hands items over when players join or leave the room.
// Also finds your own snowman and player rig for NetItem (back stash anchor, hands).

using SnowmanImprection.Player;
using UnityEngine;

namespace SnowmanImprection.Net
{
    [AddComponentMenu("")]
    public class NetItemHub : MonoBehaviour
    {
        static NetItemHub instance;
        SnowmanNetwork hooked;

        static SnowmanAvatar localAvatar; static NetPlayer localNetPlayer; static float nextLookup;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        public static void Ensure()
        {
            if (instance) return;
            var go = new GameObject("NetItems") { hideFlags = HideFlags.HideInHierarchy };
            DontDestroyOnLoad(go);
            instance = go.AddComponent<NetItemHub>();
        }

        void Update()
        {
            var net = SnowmanNetwork.Instance;
            if (net == hooked) return;
            Unhook();
            hooked = net;
            if (!net) return;
            net.RegisterHandler(NetMsg.Item, NetItem.Receive);
            net.Mesh.OnPeerLinked += PeerLinked;
            net.OnPeerLeft += PeerLeft;
            net.OnLeftRoom += LeftRoom;
            // already in a room (hub made late): send our items to everyone
            if (net.Status == NetStatus.InRoom) foreach (var id in net.Peers.Keys) NetItem.PeerLinked(net, id);
        }

        void OnDestroy() => Unhook();

        void Unhook()
        {
            if (!hooked) { hooked = null; return; }
            hooked.UnregisterHandler(NetMsg.Item);
            hooked.Mesh.OnPeerLinked -= PeerLinked;
            hooked.OnPeerLeft -= PeerLeft;
            hooked.OnLeftRoom -= LeftRoom;
            hooked = null;
        }

        void PeerLinked(uint id) { if (hooked) NetItem.PeerLinked(hooked, id); }
        void PeerLeft(RoomPeer p) { if (hooked) NetItem.PeerLeft(hooked, p.Id); }
        void LeftRoom() => NetItem.LeftRoom();

        // ------------------------------------------------------------------ your own player
        static void Lookup()
        {
            if ((localAvatar && localNetPlayer) || Time.unscaledTime < nextLookup) return;
            nextLookup = Time.unscaledTime + 1f;
            if (!localAvatar)
                foreach (var a in FindObjectsOfType<SnowmanAvatar>()) if (a.isLocalPlayer) { localAvatar = a; break; }
            if (!localNetPlayer)
                foreach (var n in FindObjectsOfType<NetPlayer>()) if (n.IsLocal) { localNetPlayer = n; break; }
        }

        /// The middle of your own snowman's back (null when there's no snowman).
        public static Transform LocalBackAnchor() { Lookup(); return localAvatar ? localAvatar.BackAnchor : null; }

        /// Your own rig's NetPlayer (its hands are what other headsets see your hands as).
        public static NetPlayer LocalNetPlayer() { Lookup(); return localNetPlayer; }
    }
}
