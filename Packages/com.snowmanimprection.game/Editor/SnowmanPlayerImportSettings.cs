// Snowman Imprection - import settings for the "Snowman Player" sample: *_Normal textures become
// normal maps and the textures tile (first import only), and the model keeps all its bones (always).
// The meshes stay readable: Be the Monster dents snowmen where they're punched, bulges their eyes when they talk
// and cuts them into pieces (BtmSnowmanMesh, BtmCarnage), which needs the vertices on the CPU.

using UnityEditor;

namespace SnowmanImprection.EditorTools
{
    class SnowmanPlayerImportSettings : AssetPostprocessor
    {
        // a new number makes Unity import the model again with the settings below (readable meshes since 0.33.0)
        public override uint GetVersion() => 2;

        static bool InPlayer(string path) => path.Replace('\\', '/').Contains("/SnowmanPlayer/");

        // Every time (not just the first import): Unity's "Strip Bones" would delete the helper bones
        // (EyeCenter, NoseTip, Wrist_*, *_Closed) because they have no skin weights, and SnowmanAvatar needs them.
        void OnPreprocessModel()
        {
            if (!InPlayer(assetPath)) return;
            var m = (ModelImporter)assetImporter;
            m.optimizeBones = false;
            m.isReadable = true;
            m.optimizeGameObjects = false;
            m.importNormals = ModelImporterNormals.Import;
            m.animationType = ModelImporterAnimationType.Generic;
            m.importAnimation = false;
        }

        void OnPreprocessTexture()
        {
            if (!InPlayer(assetPath) || !assetImporter.importSettingsMissing) return;
            var t = (TextureImporter)assetImporter;
            t.wrapMode = UnityEngine.TextureWrapMode.Repeat;
            t.maxTextureSize = 256;
            if (System.IO.Path.GetFileNameWithoutExtension(assetPath).EndsWith("_Normal"))
                t.textureType = TextureImporterType.NormalMap;
            var android = t.GetPlatformTextureSettings("Android");
            android.overridden = true; android.maxTextureSize = 256; android.format = TextureImporterFormat.ASTC_6x6;
            t.SetPlatformTextureSettings(android);
        }
    }
}
