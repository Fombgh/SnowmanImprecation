// Snowman Imprection - import settings for the "Snowman Player" sample: *_Normal textures become
// normal maps and the textures tile. Only touches files in a SnowmanPlayer folder on first import.

using UnityEditor;

namespace SnowmanImprection.EditorTools
{
    class SnowmanPlayerImportSettings : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.Replace('\\', '/').Contains("/SnowmanPlayer/") || !assetImporter.importSettingsMissing) return;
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
