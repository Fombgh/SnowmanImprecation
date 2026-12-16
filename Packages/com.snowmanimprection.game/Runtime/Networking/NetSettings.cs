// Snowman Imprection - multiplayer
// Create via Assets > Create > Snowman > Net Settings and drag into SnowmanNetwork.

using UnityEngine;

namespace SnowmanImprection.Net
{
    [CreateAssetMenu(menuName = "Snowman/Net Settings", fileName = "NetSettings")]
    public class NetSettings : ScriptableObject
    {
        [Header("Lobby server (matchmaking only, the game runs on headsets)")]
        public string serverHost = "127.0.0.1";
        public int serverTcpPort = 7777;

        [Header("Rooms")]
        public int maxPlayers = 20;

        [Header("Send rates (per second)")]
        public float playerSendRate = 20f;
        public float monsterSendRate = 10f;

        [Header("Connection")]
        [Tooltip("Seconds to try a direct headset-to-headset link before using the relay.")]
        public float directLinkTimeout = 4f;
        [Tooltip("Seconds without hearing from a peer before treating them as gone.")]
        public float peerTimeout = 10f;

        [Header("Testing")]
        [Tooltip("Force a device type (e.g. to test Steam Frame shares in the editor).")]
        public bool overrideHeadset;
        public HeadsetType headsetOverride = HeadsetType.PCVR;
    }
}
