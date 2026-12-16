// Snowman Imprection - multiplayer
// Works out how much of the shared "server" work this headset should carry.
// Base shares (Anthony's numbers): PC VR 33, Steam Frame 24, Quest 3 19, Quest 3S 15, Quest 2 10.
// The base share is then scaled by measured internet quality, so a Quest 3 on fast
// Wi-Fi can carry more than a PC on a weak connection.

using UnityEngine;

namespace SnowmanImprection.Net
{
    public enum HeadsetType : byte { Unknown = 0, Quest2 = 1, Quest3S = 2, Quest3 = 3, SteamFrame = 4, PCVR = 5 }

    public static class PeerCapability
    {
        /// Base weight per device, straight from the design.
        public static float BaseWeight(HeadsetType t) => t switch
        {
            HeadsetType.PCVR       => 33f,
            HeadsetType.SteamFrame => 24f,
            HeadsetType.Quest3     => 19f,
            HeadsetType.Quest3S    => 15f,
            HeadsetType.Quest2     => 10f,
            _                      => 10f, // be conservative with unknown hardware
        };

        /// Best-effort device detection. Set an override in NetSettings if a model string
        /// is not recognised (Steam Frame strings are not confirmed yet).
        public static HeadsetType Detect()
        {
            string model = (SystemInfo.deviceModel + " " + SystemInfo.deviceName).ToLowerInvariant();
#if UNITY_ANDROID && !UNITY_EDITOR
            if (model.Contains("3s"))      return HeadsetType.Quest3S;
            if (model.Contains("quest 3") || model.Contains("eureka")) return HeadsetType.Quest3;
            if (model.Contains("quest 2") || model.Contains("hollywood")) return HeadsetType.Quest2;
            if (model.Contains("frame"))   return HeadsetType.SteamFrame;
            return HeadsetType.Quest2;
#else
            if (model.Contains("frame") || IsArmSteamOS()) return HeadsetType.SteamFrame;
            return HeadsetType.PCVR;
#endif
        }

        static bool IsArmSteamOS()
        {
            // Steam Frame is an ARM standalone running SteamOS.
            return SystemInfo.operatingSystemFamily == OperatingSystemFamily.Linux &&
                   SystemInfo.processorType.ToLowerInvariant().Contains("arm");
        }

        /// Scales the base weight by connection quality.
        /// uploadKbps: measured upload throughput to peers. pingMs: average round trip to peers.
        public static float NetworkFactor(float uploadKbps, float pingMs)
        {
            // 4 Mbps upload is treated as "normal". Range 0.25x .. 2x.
            float bw = Mathf.Clamp(uploadKbps / 4000f, 0.25f, 2f);
            // 60 ms ping is "normal". Range 0.5x .. 1.5x.
            float lat = Mathf.Clamp(60f / Mathf.Max(pingMs, 1f), 0.5f, 1.5f);
            return bw * lat;
        }

        public static float Weight(HeadsetType t, float uploadKbps, float pingMs)
            => BaseWeight(t) * NetworkFactor(uploadKbps, pingMs);

        /// Quantised so every peer computes exactly the same number (floats must match
        /// bit-for-bit across ARM and x86 for the split to agree).
        public static ushort Quantise(float weight) => (ushort)Mathf.Clamp(Mathf.RoundToInt(weight * 10f), 1, ushort.MaxValue);
    }
}
