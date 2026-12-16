// Snowman Imprection - asks the XR runtime for floor-level tracking, so the rig's origin is
// the real floor and the head camera sits at your real height above it.

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace SnowmanImprection.Player
{
    public class XRFloorOrigin : MonoBehaviour
    {
        readonly List<XRInputSubsystem> subsystems = new();
        float retryUntil;

        void Start() => retryUntil = Time.unscaledTime + 5f;

        void Update()
        {
            if (Time.unscaledTime > retryUntil) { enabled = false; return; }
#pragma warning disable CS0618
            SubsystemManager.GetInstances(subsystems);
#pragma warning restore CS0618
            foreach (var s in subsystems)
                if (s.running && s.TrySetTrackingOriginMode(TrackingOriginModeFlags.Floor)) { enabled = false; return; }
        }
    }
}
