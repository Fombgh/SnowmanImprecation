// Snowman Imprection - stops 3D text showing through walls.
// A TextMesh normally uses its font's own material, whose shader ignores depth, so text was
// visible through any object in front of it. DepthText gives every TextMesh a copy that uses
// Resources/SnowmanImprection/DepthText.shader (same look, depth tested).
// Text in a scene is fixed when the scene loads; scripts that make text later call Apply().

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SnowmanImprection.Lobby
{
    public static class DepthText
    {
        static Shader shader;
        static bool looked;
        static readonly Dictionary<Font, Material> mats = new();

        static Shader GetShader()
        {
            if (!looked)
            {
                looked = true;
                shader = Resources.Load<Shader>("SnowmanImprection/DepthText");
                if (!shader) shader = Shader.Find("SnowmanImprection/Depth Text");
                Font.textureRebuilt += OnTextureRebuilt;
            }
            return shader;
        }

        static void OnTextureRebuilt(Font f)
        {
            if (f && mats.TryGetValue(f, out var m) && m && f.material) m.mainTexture = f.material.mainTexture;
        }

        static Font Builtin()
        {
            Font f = null;
            try { f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
            if (!f) try { f = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { }
            return f;
        }

        /// The depth-tested material for this font (one per font, shared by all its text).
        public static Material For(Font font)
        {
            if (!font || !font.material || !GetShader()) return font ? font.material : null;
            if (mats.TryGetValue(font, out var m) && m) return m;
            m = new Material(shader) { name = font.name + " (Depth Text)", mainTexture = font.material.mainTexture };
            m.renderQueue = 3000;
            mats[font] = m;
            return m;
        }

        /// Make this TextMesh hide behind things in front of it.
        public static void Apply(TextMesh t)
        {
            if (!t) return;
            var mr = t.GetComponent<MeshRenderer>();
            if (!mr) return;
            if (!t.font) t.font = Builtin();
            var m = For(t.font);
            if (m && mr.sharedMaterial != m) mr.sharedMaterial = m;
        }

        /// Fix every TextMesh in the loaded scenes (inactive ones too).
        public static void ApplyAll()
        {
            foreach (var t in Object.FindObjectsOfType<TextMesh>(true)) Apply(t);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            ApplyAll();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        static void OnSceneLoaded(Scene s, LoadSceneMode mode) => ApplyAll();
    }
}
