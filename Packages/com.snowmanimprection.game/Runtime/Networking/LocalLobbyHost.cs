// Snowman Imprection - multiplayer
// Put next to SnowmanNetwork (Build Game Scene does). When NetSettings' Server Host is this
// machine (127.0.0.1 / localhost) and no lobby server is running, this starts a small one
// inside the game (LocalLobbyServer), so Play works straight away with no Node server:
// the Snowman OS computer can join rooms, quick join, show players and so on.
// If the real server (Server/lobby-server.js) is running, or Server Host is another address,
// it does nothing.

using UnityEngine;

namespace SnowmanImprection.Net
{
    [DefaultExecutionOrder(-200)] // before SnowmanNetwork (-100) connects
    public class LocalLobbyHost : MonoBehaviour
    {
        [Tooltip("Host a lobby inside the game when Server Host is 127.0.0.1/localhost and no server is running.")]
        public bool hostWhenNoServer = true;
        [Tooltip("Leave empty to use the SnowmanNetwork settings on this object.")]
        public NetSettings settings;

        LocalLobbyServer server;
        public static bool IsHosting { get; private set; }

        void Awake()
        {
            if (!hostWhenNoServer || IsHosting) return;
            var s = settings;
            if (!s) { var net = GetComponent<SnowmanNetwork>(); if (net) s = net.Settings; }
            string host = s ? HostOf(s) : "127.0.0.1";
            int port = s ? s.serverTcpPort : 7777;
            if (!IsThisMachine(host)) return;

            if (LocalLobbyServer.TryStart(port, port + 1, out server))
            {
                IsHosting = true;
                Debug.Log($"[Net] No lobby server was running, so the game is hosting one itself on 127.0.0.1:{port}. " +
                          "Rooms work for this computer. For other headsets run Server/lobby-server.js and put its address in NetSettings.");
            }
        }

        void Update() => server?.Poll();

        void OnDestroy() => Stop();
        void OnApplicationQuit() => Stop();

        void Stop()
        {
            if (server == null) return;
            server.Dispose();
            server = null;
            IsHosting = false;
        }

        /// The address SnowmanNetwork will connect to. Newer NetSettings have ActiveHost (a separate
        /// release server for builds); older ones only serverHost.
        static string HostOf(NetSettings s)
        {
            var active = typeof(NetSettings).GetProperty("ActiveHost");
            if (active != null && active.PropertyType == typeof(string)) return (string)active.GetValue(s);
            return s.serverHost;
        }

        static bool IsThisMachine(string host)
        {
            host = (host ?? "").Trim().ToLowerInvariant();
            return host == "" || host == "127.0.0.1" || host == "localhost" || host == "::1";
        }
    }
}
