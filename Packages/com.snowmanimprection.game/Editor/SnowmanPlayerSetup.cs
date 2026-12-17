// Snowman Imprection - one-click setup for the snowman player model.
// Import the "Snowman Player" sample first (Package Manager > Snowman Imprection > Samples).
//   Tools > Snowman Imprection > Add Snowman To Selected Player   (select the object with ArmLocomotion)
//   Tools > Snowman Imprection > Create Remote Snowman Prefab     (for SnowmanNetwork's Remote Player Prefab)

using System.IO;
using System.Linq;
using SnowmanImprection.Locomotion;
using SnowmanImprection.Net;
using SnowmanImprection.Player;
using UnityEditor;
using UnityEngine;

namespace SnowmanImprection.EditorTools
{
    public static class SnowmanPlayerSetup
    {
        const string Menu = "Tools/Snowman Imprection/";

        public static GameObject FindModelQuiet()
        {
            var path = AssetDatabase.FindAssets("SnowmanPlayer t:Model")
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => Path.GetFileNameWithoutExtension(p) == "SnowmanPlayer")
                .OrderByDescending(SnowmanSamples.Rank)
                .FirstOrDefault();
            return path != null ? AssetDatabase.LoadAssetAtPath<GameObject>(path) : null;
        }

        public static GameObject FindModel()
        {
            var found = FindModelQuiet();
            if (found) return found;
            EditorUtility.DisplayDialog("Snowman Player",
                "SnowmanPlayer.fbx not found. Import the \"Snowman Player\" sample from Window > Package Manager > Snowman Imprection > Samples first.", "OK");
            return null;
        }

        [MenuItem(Menu + "Add Snowman To Selected Player")]
        static void AddToPlayer()
        {
            var sel = Selection.activeGameObject;
            var loco = sel ? sel.GetComponentInParent<ArmLocomotion>() : null;
            if (!loco)
            {
                EditorUtility.DisplayDialog("Snowman Player", "Select your Player object (the one with ArmLocomotion).", "OK");
                return;
            }
            var av = AddSnowman(loco);
            if (av) Selection.activeGameObject = av.gameObject;
        }

        /// Adds the snowman model, SnowmanAvatar and MittenInput to an ArmLocomotion player. Returns null if the model is missing.
        public static SnowmanAvatar AddSnowman(ArmLocomotion loco)
        {
            var model = FindModel();
            if (!model) return null;

            Undo.SetCurrentGroupName("Add Snowman To Player");
            var player = loco.transform;

            // ArmLocomotion moves these so the mittens stay on what you are holding.
            loco.leftHandVisual = EnsureVisual(loco, player, loco.leftHandVisual, "LeftHandVisual");
            loco.rightHandVisual = EnsureVisual(loco, player, loco.rightHandVisual, "RightHandVisual");

            var go = (GameObject)PrefabUtility.InstantiatePrefab(model, player);
            Undo.RegisterCreatedObjectUndo(go, "Add Snowman");
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            SetLayer(go, player.gameObject.layer);

            var av = Undo.AddComponent<SnowmanAvatar>(go);
            av.isLocalPlayer = true;
            av.headSource = loco.head;
            av.leftHandSource = loco.leftHandVisual;
            av.rightHandSource = loco.rightHandVisual;
            Undo.AddComponent<MittenInput>(go);

            var np = player.GetComponentInChildren<NetPlayer>();
            if (np) { Undo.RecordObject(np, "Link avatar"); np.avatar = av; }
            EditorUtility.SetDirty(loco);
            Debug.Log("[Snowman] Snowman added. Keep the Player layer out of ArmLocomotion's Climbable Layers.");
            return av;
        }

        static Transform EnsureVisual(ArmLocomotion loco, Transform player, Transform current, string name)
        {
            if (current) return current;
            var t = new GameObject(name).transform;
            Undo.RegisterCreatedObjectUndo(t.gameObject, "Hand visual");
            t.SetParent(player, false);
            Undo.RecordObject(loco, "Hand visual");
            return t;
        }

        [MenuItem(Menu + "Create Remote Snowman Prefab")]
        static void CreateRemotePrefabMenu()
        {
            var prefab = CreateRemotePrefab();
            if (!prefab) return;
            EditorGUIUtility.PingObject(prefab);
            Selection.activeObject = prefab;
        }

        /// Saves Assets/SnowmanImprection/RemoteSnowman.prefab (a new name if it exists). Returns its NetPlayer.
        public static NetPlayer CreateRemotePrefab() => CreateRemotePrefab(false);

        /// replace = overwrite RemoteSnowman.prefab (Build Game Scene does, so other players use the newest snowman).
        public static NetPlayer CreateRemotePrefab(bool replace)
        {
            var model = FindModel();
            if (!model) return null;

            var root = new GameObject("RemoteSnowman");
            var np = root.AddComponent<NetPlayer>();
            root.AddComponent<SnowmanImprection.Combat.PlayerStats>(); // shows their health; hits on them go to their headset
            Transform Child(string n) { var t = new GameObject(n).transform; t.SetParent(root.transform, false); return t; }
            np.body = Child("Body");
            np.head = Child("Head");
            np.leftHand = Child("LeftHand");
            np.rightHand = Child("RightHand");

            var voice = np.head.gameObject.AddComponent<AudioSource>();
            voice.spatialBlend = 1f; voice.playOnAwake = false; voice.rolloffMode = AudioRolloffMode.Linear;
            voice.minDistance = 1f; voice.maxDistance = 25f;
            np.voiceSource = voice;
            np.flashlight = np.head.gameObject.AddComponent<HeadFlashlight>(); // their flashlight, switched by what they send

            var tag = Child("NameTag").gameObject.AddComponent<TextMesh>();
            tag.anchor = TextAnchor.MiddleCenter; tag.characterSize = 0.03f; tag.fontSize = 48;
            var font = SnowmanImprection.Lobby.LobbyComputer.DefaultFont();
            if (font) { tag.font = font; tag.GetComponent<MeshRenderer>().sharedMaterial = font.material; }
            np.nameTag = tag;

            var go = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
            var av = go.AddComponent<SnowmanAvatar>();
            av.isLocalPlayer = false;
            av.headSource = np.head; av.leftHandSource = np.leftHand; av.rightHandSource = np.rightHand;
            np.avatar = av;

            var so = new SerializedObject(np);
            so.FindProperty("mode").enumValueIndex = (int)NetPlayer.Mode.Remote;
            so.ApplyModifiedPropertiesWithoutUndo();

            Directory.CreateDirectory("Assets/SnowmanImprection");
            const string defaultPath = "Assets/SnowmanImprection/RemoteSnowman.prefab";
            var path = replace ? defaultPath : AssetDatabase.GenerateUniqueAssetPath(defaultPath);
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            Debug.Log($"[Snowman] Saved {path}. Drag it into SnowmanNetwork's Remote Player Prefab.");
            return prefab.GetComponent<NetPlayer>();
        }

        static void SetLayer(GameObject go, int layer)
        {
            go.layer = layer;
            foreach (Transform c in go.transform) SetLayer(c.gameObject, layer);
        }
    }
}
