// Snowman Imprection - multiplayer
// Create via Assets > Create > Snowman > Net Settings and drag into SnowmanNetwork.

using UnityEngine;

namespace SnowmanImprection.Net
{
    [CreateAssetMenu(menuName = "Snowman/Net Settings", fileName = "NetSettings")]
    public class NetSettings : ScriptableObject
    {
        [Header("Lobby server (matchmaking only, the game runs on headsets)")]
        [Tooltip("Server used in the Unity editor (and in builds when Release Server Host is empty).")]
        public string serverHost = "127.0.0.1";
        [Tooltip("Your public lobby server (e.g. lobby.yourgame.com) used by real builds on headsets. Empty = use Server Host.")]
        public string releaseServerHost = "";
        public int serverTcpPort = 7777;

        /// The host this run should connect to: the release server in builds, Server Host in the editor.
        public string ActiveHost =>
#if UNITY_EDITOR
            serverHost;
#else
            string.IsNullOrWhiteSpace(releaseServerHost) ? serverHost : releaseServerHost.Trim();
#endif

        [Header("Release")]
        [Tooltip("Raise this by 1 for every release. Set MIN_BUILD on the server to turn away older builds after a breaking update.")]
        public int buildNumber = 1;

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
