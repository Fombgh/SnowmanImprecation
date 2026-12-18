// Snowman Imprection - one-click project setup for VR.
//   Tools > Snowman Imprection > Set Up Project For VR   (Build Game Scene also runs it)
// Changes only what is missing or wrong, and logs every change:
//   * Input System turned on (Active Input Handling = Both). Unity needs a restart after this one.
//   * XR Plug-in Management: OpenXR for PC (Quest Link / Air Link / Steam Link / SteamVR / Steam Frame)
//     and for Android (Quest 2, 3, 3S), loaded when Play starts.
//   * OpenXR controller profiles: Oculus Touch, Meta Quest Touch Pro / Plus, Valve Index, HTC Vive,
//     Khronos Simple, and Steam Frame if Valve's OpenXR package is installed. Meta Quest Support on Android.
//   * Layers Player, Monster, BossOnly and PlayerBody (other players' solid snowmen). BossOnly (the boss-pen bars and invisible walls) blocks
//     players but lets monsters through.
//   * What OpenXR checks before it starts in Play mode: Lock Input to Game View, Linear colour space.
//   * Steam Frame: Play mode goes through SteamVR, and Valve's OpenXR Utilities (Steam Frame
//     controller profile) is offered once (SteamFrameSetup).
//   * Android build settings Quest needs: IL2CPP, ARM64, minimum API 29, internet permission.
// If you already picked another XR plug-in (e.g. Oculus) for a platform, it is left alone.

using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;

namespace SnowmanImprection.EditorTools
{
    public static class SnowmanProjectSetup
    {
        public const string PlayerLayer = "Player";
        public const string MonsterLayer = "Monster";
        public const string BossOnlyLayer = "BossOnly";
        /// Other players' solid snowman heads/bodies (SnowmanAvatar). Climbable, but monster AI ignores it.
        public const string PlayerBodyLayer = "PlayerBody";

        const string OpenXRLoaderType = "UnityEngine.XR.OpenXR.OpenXRLoader";

        static readonly string[] ControllerProfiles =
        {
            "OculusTouchControllerProfile",          // Quest 2 / 3 / 3S (and Steam Frame without Valve's package)
            "MetaQuestTouchProControllerProfile",
            "MetaQuestTouchPlusControllerProfile",   // Quest 3 / 3S controllers
            "ValveIndexControllerProfile",
            "HTCViveControllerProfile",
            "KHRSimpleControllerProfile",
        };

        public class Report
        {
            public readonly List<string> changes = new();
            public readonly List<string> warnings = new();
            public bool needsRestart;
            public void Change(string s) { changes.Add(s); Debug.Log("[Snowman setup] " + s); }
            public void Warn(string s) { warnings.Add(s); Debug.LogWarning("[Snowman setup] " + s); }
        }

        [MenuItem("Tools/Snowman Imprection/Set Up Project For VR", priority = 1)]
        static void Menu()
        {
            var r = Run();
            string msg = r.changes.Count == 0 ? "Everything was already set up." : "Changed:\n- " + string.Join("\n- ", r.changes);
            if (r.warnings.Count > 0) msg += "\n\nCheck:\n- " + string.Join("\n- ", r.warnings);
            if (r.needsRestart)
            {
                if (EditorUtility.DisplayDialog("Snowman Imprection", msg + "\n\nUnity must restart to turn on the Input System.", "Restart now", "Later"))
                    RestartEditor();
            }
            else EditorUtility.DisplayDialog("Snowman Imprection", msg, "OK");
        }

        public static Report Run()
        {
            var r = new Report();
            Safe(r, "Input System", () => EnableInputSystem(r));
            Safe(r, "layers", () => SetUpLayers(r));
            Safe(r, "XR", () => SetUpXR(r));
            Safe(r, "OpenXR Play mode checks", () => PassOpenXRPlayModeChecks(r));
            Safe(r, "Android", () => SetUpAndroid(r));
            Safe(r, "Steam Frame", () => SetUpSteamFrame(r));
            AssetDatabase.SaveAssets();
            return r;
        }

        public static void RestartEditor() => EditorApplication.OpenProject(Directory.GetCurrentDirectory());

        static void Safe(Report r, string what, System.Action a)
        {
            try { a(); }
            catch (System.Exception e) { r.Warn($"Couldn't set up {what} automatically ({e.Message}). Set it up by hand in Project Settings."); Debug.LogException(e); }
        }

        // ------------------------------------------------------------------ Input System
        static void EnableInputSystem(Report r)
        {
            var ps = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset").FirstOrDefault();
            if (!ps) return;
            var so = new SerializedObject(ps);
            var p = so.FindProperty("activeInputHandler"); // 0 = old Input Manager, 1 = Input System, 2 = both
            if (p == null || p.intValue != 0) return;
            p.intValue = 2;
            so.ApplyModifiedPropertiesWithoutUndo();
            r.needsRestart = true;
            r.Change("Active Input Handling set to Both (the head, hands and mittens use the Input System). Restart Unity once.");
        }

        // ------------------------------------------------------------------ layers
        static void SetUpLayers(Report r)
        {
            EnsureLayer(PlayerLayer, r);
            int monster = EnsureLayer(MonsterLayer, r);
            int bossOnly = EnsureLayer(BossOnlyLayer, r);
            EnsureLayer(PlayerBodyLayer, r);
            if (monster > 0 && bossOnly > 0 && !Physics.GetIgnoreLayerCollision(monster, bossOnly))
            {
                Physics.IgnoreLayerCollision(monster, bossOnly, true);
                // also write it into ProjectSettings/DynamicsManager.asset so it is saved
                var dm = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/DynamicsManager.asset").FirstOrDefault();
                var matrix = dm ? new SerializedObject(dm) : null;
                var rows = matrix?.FindProperty("m_LayerCollisionMatrix");
                if (rows != null && rows.isArray && rows.arraySize == 32)
                {
                    var a = rows.GetArrayElementAtIndex(monster); a.longValue &= ~(1L << bossOnly);
                    var b = rows.GetArrayElementAtIndex(bossOnly); b.longValue &= ~(1L << monster);
                    matrix.ApplyModifiedPropertiesWithoutUndo();
                }
                r.Change("Monsters now pass through the BossOnly layer (boss-pen bars and invisible walls); players still can't.");
            }
        }

        /// Returns the layer index, adding the layer to the first free user slot if needed (0 if none is free).
        public static int EnsureLayer(string name, Report r = null)
        {
            int existing = LayerMask.NameToLayer(name);
            if (existing >= 0) return existing;
            var tm = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tm.FindProperty("layers");
            for (int i = 8; i < layers.arraySize; i++)
            {
                var p = layers.GetArrayElementAtIndex(i);
                if (!string.IsNullOrEmpty(p.stringValue)) continue;
                p.stringValue = name;
                tm.ApplyModifiedPropertiesWithoutUndo();
                r?.Change($"Added layer \"{name}\" ({i}).");
                return i;
            }
            var msg = $"No free layer for \"{name}\", using Default. Free one up in Project Settings > Tags and Layers.";
            if (r != null) r.Warn(msg); else Debug.LogWarning("[Snowman] " + msg);
            return 0;
        }

        // ------------------------------------------------------------------ XR
        static void SetUpXR(Report r)
        {
            var all = XRSettingsAsset();
            foreach (var group in new[] { BuildTargetGroup.Standalone, BuildTargetGroup.Android })
            {
                if (!all.HasManagerSettingsForBuildTarget(group)) all.CreateDefaultManagerSettingsForBuildTarget(group);
                var general = all.SettingsForBuildTarget(group);
                var manager = general.Manager;
                string platform = group == BuildTargetGroup.Android ? "Android (Quest)" : "PC";

                if (!general.InitManagerOnStart)
                {
                    general.InitManagerOnStart = true;
                    r.Change($"XR starts with the game on {platform} (Initialize XR on Startup).");
                }

                bool hasOpenXR = manager.activeLoaders.Any(l => l && l.GetType().FullName == OpenXRLoaderType);
                if (!hasOpenXR && manager.activeLoaders.Count == 0)
                {
                    if (XRPackageMetadataStore.AssignLoader(manager, OpenXRLoaderType, group))
                    {
                        hasOpenXR = true;
                        r.Change($"XR Plug-in Management: OpenXR turned on for {platform}.");
                    }
                    else r.Warn($"Couldn't turn on OpenXR for {platform}. Tick it in Project Settings > XR Plug-in Management.");
                }
                else if (!hasOpenXR)
                {
                    var names = string.Join(", ", manager.activeLoaders.Where(l => l).Select(l => l.GetType().Name));
                    Debug.Log($"[Snowman setup] {platform} already uses {names}; leaving it alone.");
                }

                EditorUtility.SetDirty(general);
                EditorUtility.SetDirty(manager);
                if (hasOpenXR) SetUpOpenXRFeatures(group, platform, r);
            }
            EditorUtility.SetDirty(all);
        }

        static XRGeneralSettingsPerBuildTarget XRSettingsAsset()
        {
            if (EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out XRGeneralSettingsPerBuildTarget s) && s) return s;
            var guid = AssetDatabase.FindAssets("t:XRGeneralSettingsPerBuildTarget").FirstOrDefault();
            if (guid != null) s = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(AssetDatabase.GUIDToAssetPath(guid));
            if (!s)
            {
                Directory.CreateDirectory("Assets/XR");
                s = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(s, "Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
                AssetDatabase.SaveAssets();
            }
            EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, s, true);
            return s;
        }

        static void SetUpOpenXRFeatures(BuildTargetGroup group, string platform, Report r)
        {
            FeatureHelpers.RefreshFeatures(group); // creates the OpenXR settings + feature list if they don't exist yet
            var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(group);
            if (!settings) { r.Warn($"OpenXR settings for {platform} aren't ready yet. Run Tools > Snowman Imprection > Set Up Project For VR again."); return; }

            var turnedOn = new List<string>();
            foreach (var f in settings.GetFeatures())
            {
                if (!f) continue;
                string type = f.GetType().Name;
                bool want = ControllerProfiles.Contains(type)
                            || type.Contains("SteamFrame")
                            || (group == BuildTargetGroup.Android && type == "MetaQuestFeature");
                if (!want || f.enabled) continue;
                f.enabled = true;
                EditorUtility.SetDirty(f);
                turnedOn.Add(string.IsNullOrEmpty(f.name) ? type : f.name);
            }
            EditorUtility.SetDirty(settings);
            if (turnedOn.Count > 0) r.Change($"OpenXR on {platform}: turned on {string.Join(", ", turnedOn)}.");
            if (!settings.GetFeatures().Any(f => f && f.enabled && ControllerProfiles.Contains(f.GetType().Name)))
                r.Warn($"No OpenXR controller profile is on for {platform}, so the hands won't track. Add Oculus Touch in Project Settings > XR Plug-in Management > OpenXR.");
        }

        /// OpenXR refuses to start in Play mode if either of these is off (its "errorEnteringPlaymode" rules).
        static void PassOpenXRPlayModeChecks(Report r)
        {
            // 1. Input System > Input Debugger > Options > Lock Input to Game View (else the head and hands don't track).
            var cls = typeof(UnityEngine.InputSystem.InputDevice).Assembly.GetType("UnityEngine.InputSystem.Editor.InputEditorUserSettings");
            var prop = cls?.GetProperty("lockInputToGameView", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public);
            if (prop != null && prop.PropertyType == typeof(bool) && !(bool)prop.GetValue(null))
            {
                prop.SetValue(null, true);
                r.Change("Input System: Lock Input to Game View on (OpenXR needs it for head and hand tracking in Play mode).");
            }

            // 2. OpenXR on Android doesn't allow Gamma colour space with OpenGLES. Linear is the recommended VR setting.
            if (PlayerSettings.colorSpace != ColorSpace.Linear)
            {
                PlayerSettings.colorSpace = ColorSpace.Linear;
                r.Change("Colour space set to Linear (OpenXR on Quest requires it).");
            }
        }

        // ------------------------------------------------------------------ Steam Frame (PC VR through SteamVR)
        static void SetUpSteamFrame(Report r)
        {
            if (SteamFrameSetup.ApplyPlayModeRuntime(quiet: true) != null && !SessionState.GetBool("SnowmanImprection.SaidSteamVR", false))
            {
                SessionState.SetBool("SnowmanImprection.SaidSteamVR", true);
                r.Change("Play mode uses SteamVR, so Steam Frame works (Tools > Snowman Imprection > Play Mode Headset to change).");
            }
            SteamFrameSetup.OfferValvePackage(r);
        }

        // ------------------------------------------------------------------ Android (Quest)
        static void SetUpAndroid(Report r)
        {
            if (PlayerSettings.GetScriptingBackend(BuildTargetGroup.Android) != ScriptingImplementation.IL2CPP)
            {
                PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
                r.Change("Android: scripting backend IL2CPP (Quest needs 64-bit).");
            }
            if (PlayerSettings.Android.targetArchitectures != AndroidArchitecture.ARM64)
            {
                PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
                r.Change("Android: target architecture ARM64.");
            }
            if ((int)PlayerSettings.Android.minSdkVersion < 29)
            {
                PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)29;
                r.Change("Android: minimum API level 29 (Quest).");
            }
            if (!PlayerSettings.Android.forceInternetPermission)
            {
                PlayerSettings.Android.forceInternetPermission = true;
                r.Change("Android: internet permission on (multiplayer).");
            }
        }
    }
}
