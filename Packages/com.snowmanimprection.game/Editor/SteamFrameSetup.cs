// Snowman Imprection - Steam Frame in Play mode.
// Steam Frame plays PC VR through SteamVR (Steam Link), so for Play mode Unity's OpenXR must talk to
// SteamVR, not to whatever OpenXR runtime happens to be the system default (Meta Quest Link often is).
//   Tools > Snowman Imprection > Play Mode Headset > Steam Frame (SteamVR)   (default when SteamVR is installed)
//   Tools > Snowman Imprection > Play Mode Headset > System Default (e.g. Quest Link)
// It does the same as the "Play Mode OpenXR Runtime" drop-down in Project Settings > XR Plug-in
// Management > OpenXR, but remembers the choice between Unity sessions.
//
// It also offers to install Valve's OpenXR Utilities (the Steam Frame controller profile), so the
// Frame's own buttons are used: D-pad down = left thumb, A = right thumb. Without it the Frame
// pretends to be Quest Touch controllers and the X / A buttons are used instead (still works).

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEngine;

namespace SnowmanImprection.EditorTools
{
    [InitializeOnLoad]
    public static class SteamFrameSetup
    {
        public const string ValvePackage = "com.valvesoftware.openxr.utils";
        public const string ValvePackageUrl = "https://github.com/ValveSoftware/Unity.git?path=com.valvesoftware.openxr.utils";

        const string RuntimePref = "SnowmanImprection.PlayModeRuntime"; // "SteamVR" | "Default"
        const string DeclinedPref = "SnowmanImprection.ValveDeclined";
        const string PendingKey = "SnowmanImprection.ValveInstallPending";
        const string SelectedRuntimeEnv = "XR_SELECTED_RUNTIME_JSON"; // read by OpenXR when Play starts
        const string MenuSteam = "Tools/Snowman Imprection/Play Mode Headset/Steam Frame (SteamVR)";
        const string MenuDefault = "Tools/Snowman Imprection/Play Mode Headset/System Default (e.g. Quest Link)";

        static SteamFrameSetup()
        {
            ApplyPlayModeRuntime(quiet: true);
            // Valve's package was just installed: finish the setup (turn on its controller profile).
            if (SessionState.GetBool(PendingKey, false))
                EditorApplication.delayCall += FinishValveInstall;
        }

        // ------------------------------------------------------------------ Play mode runtime
        static bool UseSteamVR => EditorPrefs.GetString(RuntimePref, "SteamVR") == "SteamVR";

        [MenuItem(MenuSteam, priority = 20)]
        static void ChooseSteam() { EditorPrefs.SetString(RuntimePref, "SteamVR"); ApplyPlayModeRuntime(false); }
        [MenuItem(MenuSteam, true)]
        static bool ChooseSteamCheck() { Menu.SetChecked(MenuSteam, UseSteamVR); return true; }

        [MenuItem(MenuDefault, priority = 21)]
        static void ChooseDefault() { EditorPrefs.SetString(RuntimePref, "Default"); ApplyPlayModeRuntime(false); }
        [MenuItem(MenuDefault, true)]
        static bool ChooseDefaultCheck() { Menu.SetChecked(MenuDefault, !UseSteamVR); return true; }

        /// Returns the SteamVR runtime json it selected, or null.
        public static string ApplyPlayModeRuntime(bool quiet)
        {
            if (Application.platform != RuntimePlatform.WindowsEditor) return null;
            if (!UseSteamVR)
            {
                Environment.SetEnvironmentVariable(SelectedRuntimeEnv, null);
                if (!quiet) Debug.Log("[Snowman] Play mode uses the system's default OpenXR runtime.");
                return null;
            }
            var json = FindSteamVRJson();
            if (json == null)
            {
                if (!quiet) Debug.LogWarning("[Snowman] SteamVR isn't installed (or wasn't found), so Play mode uses the default OpenXR runtime. Install SteamVR from Steam for Steam Frame.");
                return null;
            }
            Environment.SetEnvironmentVariable(SelectedRuntimeEnv, json);
            if (!quiet) Debug.Log("[Snowman] Play mode uses SteamVR (Steam Frame): " + json);
            return json;
        }

        /// SteamVR's OpenXR runtime file: from the OpenXR package's own runtime list (it reads the
        /// Windows registry), else the usual Steam folders.
        public static string FindSteamVRJson()
        {
            try
            {
                var t = Type.GetType("UnityEditor.XR.OpenXR.OpenXRRuntimeSelector, Unity.XR.OpenXR.Editor");
                var list = t?.GetProperty("RuntimeDetectors", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)?.GetValue(null) as System.Collections.IEnumerable;
                if (list != null)
                    foreach (var d in list)
                    {
                        var dt = d.GetType();
                        string name = dt.GetProperty("name")?.GetValue(d) as string;
                        string path = dt.GetProperty("jsonPath")?.GetValue(d) as string;
                        if (name != null && name.IndexOf("SteamVR", StringComparison.OrdinalIgnoreCase) >= 0 && !string.IsNullOrEmpty(path) && File.Exists(path))
                            return path;
                    }
            }
            catch (Exception) { /* fall back to the folders below */ }

            var roots = new[] { @"C:\Program Files (x86)\Steam", @"C:\Program Files\Steam" }
                .Concat("CDEFGH".SelectMany(c => new[] { c + @":\SteamLibrary", c + @":\Steam", c + @":\Games\Steam", c + @":\Games\SteamLibrary" }));
            foreach (var root in roots)
            {
                var p = Path.Combine(root, @"steamapps\common\SteamVR\steamxr_win64.json");
                if (File.Exists(p)) return p;
            }
            return null;
        }

        // ------------------------------------------------------------------ Valve OpenXR Utilities
        public static bool ValvePackageInstalled()
        {
            try
            {
                return File.Exists("Packages/packages-lock.json") && File.ReadAllText("Packages/packages-lock.json").Contains("\"" + ValvePackage + "\"")
                       || File.ReadAllText("Packages/manifest.json").Contains("\"" + ValvePackage + "\"");
            }
            catch (Exception) { return false; }
        }

        /// Asks once whether to install Valve's package. Returns true if an install was started.
        public static bool OfferValvePackage(SnowmanProjectSetup.Report r)
        {
            if (ValvePackageInstalled() || Application.isBatchMode || EditorPrefs.GetBool(DeclinedPref, false)) return false;
            bool yes = EditorUtility.DisplayDialog("Steam Frame controllers",
                "Install Valve's OpenXR Utilities from GitHub? It adds the Steam Frame controller profile, so the Frame's own " +
                "buttons work (D-pad down = left thumb, A = right thumb).\n\nWithout it the Frame acts like Quest controllers " +
                "(X = left thumb, A = right thumb), which also works.", "Install", "Not now");
            if (!yes) { EditorPrefs.SetBool(DeclinedPref, true); r.Warn("Valve's OpenXR Utilities not installed: Steam Frame uses Quest-style buttons. Tools > Snowman Imprection > Install Steam Frame Controller Support to add it later."); return false; }
            StartValveInstall(r);
            return true;
        }

        [MenuItem("Tools/Snowman Imprection/Install Steam Frame Controller Support", priority = 22)]
        static void InstallMenu()
        {
            EditorPrefs.DeleteKey(DeclinedPref);
            if (ValvePackageInstalled()) { FinishValveInstall(); return; }
            StartValveInstall(null);
        }

        static void StartValveInstall(SnowmanProjectSetup.Report r)
        {
            SessionState.SetBool(PendingKey, true);
            Client.Add(ValvePackageUrl); // Unity downloads it, recompiles, then FinishValveInstall runs
            const string msg = "Installing Valve's OpenXR Utilities (Steam Frame controllers). Unity will recompile; the Steam Frame profile is turned on after that.";
            if (r != null) r.Change(msg); else Debug.Log("[Snowman] " + msg);
        }

        static void FinishValveInstall()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) { EditorApplication.delayCall += FinishValveInstall; return; }
            if (!ValvePackageInstalled()) return; // still downloading: the next reload tries again
            SessionState.EraseBool(PendingKey);
            var rep = SnowmanProjectSetup.Run(); // turns on the Steam Frame Controller Profile
            Debug.Log("[Snowman] Steam Frame controller support is set up." + (rep.changes.Count > 0 ? " " + string.Join(" ", rep.changes) : ""));
        }
    }
}
