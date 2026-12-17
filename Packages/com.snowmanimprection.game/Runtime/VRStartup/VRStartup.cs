// Snowman Imprection - makes the built PC game start in VR whenever it can.
//
// A built game uses the PC's default OpenXR runtime (the editor uses SteamVR because of the
// Play Mode Headset menu, which a build can't see). If that default is Meta Horizon, Virtual Desktop
// or anything else that isn't running your headset, VR fails and the game falls back to desktop
// controls. That's why a Steam Frame could start flat while a friend's headset started in VR.
//
// What this does in a Windows build:
//  1. Before XR starts: if SteamVR is running (Steam Frame streams through it), use SteamVR's OpenXR
//     runtime for this game, whatever the PC's default is.
//  2. If VR still didn't start: try SteamVR's runtime (if installed), then keep retrying for a while,
//     so starting the game before the headset is ready still ends up in VR. Desktop controls turn
//     themselves off when the headset comes up (see DesktopTestControls).
// Launch options: -steamvr always uses SteamVR, -defaultxr always uses the PC's default runtime.
// It writes what it did to the Player.log ("[Snowman] VR: ...").

using System;
using System.Collections;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.XR.Management;

namespace SnowmanImprection.XR
{
    public static class VRStartup
    {
        const string RuntimeEnv = "XR_RUNTIME_JSON"; // standard OpenXR loader override, works in builds
        const float RetrySeconds = 4f, GiveUpAfter = 60f;

        static string steamJson;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void PickRuntime()
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            try
            {
                if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable(RuntimeEnv)))
                { Debug.Log("[Snowman] VR: " + RuntimeEnv + " is already set, using it."); return; }
                if (HasArg("-defaultxr")) { Debug.Log("[Snowman] VR: -defaultxr, using the PC's default OpenXR runtime."); return; }
                steamJson = FindSteamVRJson();
                if (steamJson == null) { Debug.Log("[Snowman] VR: SteamVR not found, using the PC's default OpenXR runtime."); return; }
                if (HasArg("-steamvr") || SteamVRRunning())
                {
                    Environment.SetEnvironmentVariable(RuntimeEnv, steamJson);
                    Debug.Log("[Snowman] VR: SteamVR is running, using its OpenXR runtime: " + steamJson);
                }
                else Debug.Log("[Snowman] VR: SteamVR isn't running yet, trying the PC's default OpenXR runtime first.");
            }
            catch (Exception e) { Debug.LogWarning("[Snowman] VR: couldn't pick a runtime: " + e.Message); }
#endif
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void WatchForFailure()
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            var manager = XRGeneralSettings.Instance ? XRGeneralSettings.Instance.Manager : null;
            if (manager == null || !XRGeneralSettings.Instance.InitManagerOnStart) return; // VR is off in Project Settings
            if (manager.activeLoader != null) { Debug.Log("[Snowman] VR: started (" + manager.activeLoader.name + ")."); return; }
            var go = new GameObject("[Snowman VR Retry]") { hideFlags = HideFlags.HideAndDontSave };
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<Retry>();
#endif
        }

        class Retry : MonoBehaviour
        {
            IEnumerator Start()
            {
                var manager = XRGeneralSettings.Instance.Manager;
                float until = Time.realtimeSinceStartup + GiveUpAfter;
                bool usedSteam = Environment.GetEnvironmentVariable(RuntimeEnv) == steamJson && steamJson != null;
                while (manager.activeLoader == null && Time.realtimeSinceStartup < until)
                {
                    if (!usedSteam && steamJson != null)
                    {
                        Environment.SetEnvironmentVariable(RuntimeEnv, steamJson);
                        usedSteam = true;
                        Debug.Log("[Snowman] VR: the default runtime didn't start, trying SteamVR: " + steamJson);
                    }
                    else Debug.Log("[Snowman] VR: no headset yet, trying again...");
                    manager.InitializeLoaderSync();
                    if (manager.activeLoader != null)
                    {
                        manager.StartSubsystems();
                        Debug.Log("[Snowman] VR: started (" + manager.activeLoader.name + ").");
                        break;
                    }
                    yield return new WaitForSecondsRealtime(RetrySeconds);
                }
                if (manager.activeLoader == null)
                    Debug.LogWarning("[Snowman] VR: no headset after " + GiveUpAfter + " s, staying on desktop controls. " +
                                     "Start SteamVR (or your headset's PC app) and restart the game.");
                Destroy(gameObject);
            }
        }

        static bool HasArg(string a)
        {
            foreach (var s in Environment.GetCommandLineArgs()) if (string.Equals(s, a, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static bool SteamVRRunning()
        {
            try
            {
                foreach (var name in new[] { "vrserver", "vrmonitor", "vrcompositor" })
                    if (System.Diagnostics.Process.GetProcessesByName(name).Length > 0) return true;
            }
            catch (Exception) { }
            return false;
        }

        /// SteamVR's OpenXR runtime file. SteamVR records its folder in %LOCALAPPDATA%\openvr\openvrpaths.vrpath;
        /// the usual Steam folders are the fallback.
        public static string FindSteamVRJson()
        {
            try
            {
                var vrpath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "openvr", "openvrpaths.vrpath");
                if (File.Exists(vrpath))
                {
                    var m = Regex.Match(File.ReadAllText(vrpath), "\"runtime\"\\s*:\\s*\\[\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
                    if (m.Success)
                    {
                        var p = Path.Combine(Regex.Unescape(m.Groups[1].Value), "steamxr_win64.json");
                        if (File.Exists(p)) return p;
                    }
                }
            }
            catch (Exception) { }
            foreach (var root in new[] { @"C:\Program Files (x86)\Steam", @"C:\Program Files\Steam", @"D:\SteamLibrary", @"E:\SteamLibrary", @"D:\Steam", @"E:\Steam" })
            {
                var p = Path.Combine(root, @"steamapps\common\SteamVR\steamxr_win64.json");
                if (File.Exists(p)) return p;
            }
            return null;
        }
    }
}
