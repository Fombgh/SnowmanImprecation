// Snowman Imprection - applies the Quest-friendly import settings from the map README
// automatically, the first time the "Snowman Map" sample is imported into Assets.
// It only touches files inside a folder called SnowmanMap, and only on their first import,
// so any settings you change by hand afterwards are kept.

using UnityEditor;
using UnityEngine;

namespace SnowmanImprection.EditorTools
{
    class SnowmanMapImportSettings : AssetPostprocessor
    {
        static readonly string[] PixelTextures =
            { "T_StoneWall", "T_MineRock", "T_Granite", "T_Dirt", "T_Wood", "T_Crystal", "T_LobbyComputerAtlas", "T_ShopMetal", "T_Hazard", "T_ShopSign" };

        // the lobby computer sample uses the same settings (climbable, pixel textures)
        static bool InMap(string path) { path = path.Replace('\\', '/'); return path.Contains("/SnowmanMap/") || path.Contains("/LobbyComputer/"); }

        void OnPreprocessModel()
        {
            if (!InMap(assetPath) || !assetImporter.importSettingsMissing) return;
            var m = (ModelImporter)assetImporter;
            m.globalScale = 1f;
            m.addCollider = true;          // every surface is climbable with arm locomotion
            m.importLights = true;
            m.importCameras = false;
            m.importAnimation = false;
            m.isReadable = false;
            m.meshCompression = ModelImporterMeshCompression.Off;
            m.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            m.materialLocation = ModelImporterMaterialLocation.External; // editable materials next to the FBX
        }

        /// Blender light power comes in far too bright (thousands). Scale every map light so the
        /// brightest is MaxLightIntensity and the rest keep their brightness relative to it.
        public const float MaxLightIntensity = 20f;

        void OnPostprocessModel(GameObject root)
        {
            if (!InMap(assetPath)) return;
            ClampLights(root);
        }

        public static int ClampLights(GameObject root)
        {
            var lights = root.GetComponentsInChildren<Light>(true);
            float max = 0f;
            foreach (var l in lights) max = Mathf.Max(max, l.intensity);
            if (max <= MaxLightIntensity) return 0;
            float k = MaxLightIntensity / max;
            foreach (var l in lights) l.intensity *= k;
            return lights.Length;
        }

        void OnPreprocessTexture()
        {
            if (!InMap(assetPath) || !assetImporter.importSettingsMissing) return;
            var t = (TextureImporter)assetImporter;
            string name = System.IO.Path.GetFileNameWithoutExtension(assetPath);

            bool pixel = false;
            foreach (var p in PixelTextures) if (name.StartsWith(p)) pixel = true;

            t.wrapMode = TextureWrapMode.Repeat;
            t.filterMode = pixel ? FilterMode.Point : FilterMode.Bilinear;
            t.mipmapEnabled = true;
            t.maxTextureSize = pixel ? 512 : 1024;

            var android = t.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.maxTextureSize = t.maxTextureSize;
            android.format = TextureImporterFormat.ASTC_6x6;
            t.SetPlatformTextureSettings(android);
        }

        [MenuItem("Tools/Snowman Imprection/Mark Selected Map As Static")]
        static void MarkStatic()
        {
            foreach (var go in Selection.gameObjects)
                foreach (var tr in go.GetComponentsInChildren<Transform>(true))
                    GameObjectUtility.SetStaticEditorFlags(tr.gameObject, (StaticEditorFlags)~0);
            Debug.Log("Snowman Imprection: marked the selection as Static. Now bake lighting (Window > Rendering > Lighting).");
        }
    }
}
