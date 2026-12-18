// Snowman Imprection - Survival map textures, made in code by Build Game Scene
// The map's original textures are small pixel-art tiles. For the mines, caves and the snowy forest this
// makes detailed, seamless 512 x 512 textures with normal maps (so the flashlight, the torch and the moon
// pick out every bump), then lit materials that use them:
//   Rock (mine walls + ceilings), MineFloor (gravel), StoneBlocks (built walls), Granite, Timber (mine beams,
//   scaffold), Snow (the forest floor), CliffRock (cliffs + boulders), Bark + Needles (trees).
// Files: Assets/SnowmanImprection/SurvivalTextures/*.png (made once; delete them to make them again) and
// Assets/SnowmanImprection/Materials/Survival_*.mat. Quest import settings: ASTC 6x6, 512, mipmaps.

using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace SnowmanImprection.EditorTools
{
    public static class SurvivalTextures
    {
        const string Dir = "Assets/SnowmanImprection/SurvivalTextures";
        const string MatDir = "Assets/SnowmanImprection/Materials";
        const int Size = 512;
        const string Version = "v1";

        public class Kind
        {
            public string name;
            public float metres;      // one tile covers this many metres
            public float smoothness;
            public float bump = 1f;
            public Func<float, float, (Color albedo, float height)> sample;
        }

        // ------------------------------------------------------------------ noise (seamless: everything wraps at 1)
        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xffffff) / 16777215f;
            }
        }

        static float Value(float u, float v, int period, int seed)
        {
            float x = u * period, y = v * period;
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            int Wrap(int i) => ((i % period) + period) % period;
            int xa = Wrap(x0), xb = Wrap(x0 + 1), ya = Wrap(y0), yb = Wrap(y0 + 1);
            float a = Hash(xa, ya, seed), b = Hash(xb, ya, seed), c = Hash(xa, yb, seed), d = Hash(xb, yb, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        static float Fbm(float u, float v, int period, int octaves, int seed, float gain = 0.5f)
        {
            float sum = 0, amp = 1, norm = 0;
            for (int o = 0; o < octaves; o++, period *= 2, amp *= gain)
            {
                sum += Value(u, v, period, seed + o * 31) * amp;
                norm += amp;
            }
            return sum / norm;
        }

        static float Ridged(float u, float v, int period, int octaves, int seed)
        {
            float sum = 0, amp = 1, norm = 0;
            for (int o = 0; o < octaves; o++, period *= 2, amp *= 0.5f)
            {
                float n = 1f - Mathf.Abs(Value(u, v, period, seed + o * 17) * 2f - 1f);
                sum += n * n * amp; norm += amp;
            }
            return sum / norm;
        }

        /// Seamless Voronoi: distance to the nearest and second nearest cell point, and the nearest cell's id.
        static (float f1, float f2, float id) Voronoi(float u, float v, int cells, int seed)
        {
            float x = u * cells, y = v * cells;
            int cx = Mathf.FloorToInt(x), cy = Mathf.FloorToInt(y);
            float f1 = 9, f2 = 9, id = 0;
            for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                {
                    int gx = cx + i, gy = cy + j;
                    int wx = ((gx % cells) + cells) % cells, wy = ((gy % cells) + cells) % cells;
                    float px = gx + Hash(wx, wy, seed), py = gy + Hash(wx, wy, seed + 7);
                    float d = Mathf.Sqrt((px - x) * (px - x) + (py - y) * (py - y));
                    if (d < f1) { f2 = f1; f1 = d; id = Hash(wx, wy, seed + 13); }
                    else if (d < f2) f2 = d;
                }
            return (f1, f2, id);
        }

        static Color Ramp(Color a, Color b, float t) => Color.Lerp(a, b, Mathf.Clamp01(t));

        // ------------------------------------------------------------------ the textures
        public static readonly Kind Rock = new Kind
        {
            name = "Rock", metres = 6f, smoothness = 0.22f, bump = 5f,
            sample = (u, v) =>
            {
                float big = Fbm(u, v, 3, 5, 11);
                float cracks = Ridged(u, v, 5, 4, 23);
                float strata = Mathf.Sin((v + big * 0.25f) * Mathf.PI * 2f * 7f) * 0.5f + 0.5f;
                float grain = Fbm(u, v, 64, 2, 37);
                float crack = Mathf.Pow(cracks, 4f);
                float h = big * 0.55f + strata * 0.15f + grain * 0.12f - crack * 0.45f;
                var c = Ramp(new Color(0.15f, 0.13f, 0.11f), new Color(0.5f, 0.45f, 0.38f), (h - 0.12f) * 2.1f);
                float rust = Mathf.Clamp01((Fbm(u, v, 4, 3, 51) - 0.55f) * 4f);
                c = Color.Lerp(c, new Color(0.42f, 0.27f, 0.15f), rust * 0.35f);           // iron stains
                c *= 1f - crack * 0.65f;                                                     // dark cracks
                if (Hash((int)(u * 512), (int)(v * 512), 61) > 0.996f) c = Color.Lerp(c, new Color(0.85f, 0.8f, 0.6f), 0.7f); // glints
                return (c, h);
            },
        };

        public static readonly Kind MineFloor = new Kind
        {
            name = "MineFloor", metres = 4f, smoothness = 0.12f, bump = 4f,
            sample = (u, v) =>
            {
                var (f1, f2, id) = Voronoi(u, v, 22, 71);
                float pebble = Mathf.Clamp01((f2 - f1) * 3f) * (id > 0.35f ? 1f : 0.2f);
                float dirt = Fbm(u, v, 6, 5, 73);
                float h = dirt * 0.5f + pebble * 0.5f;
                var c = Ramp(new Color(0.13f, 0.11f, 0.09f), new Color(0.32f, 0.27f, 0.22f), dirt);
                c = Color.Lerp(c, Ramp(new Color(0.25f, 0.24f, 0.23f), new Color(0.5f, 0.47f, 0.43f), id), pebble * 0.85f);
                return (c, h);
            },
        };

        public static readonly Kind StoneBlocks = new Kind
        {
            name = "StoneBlocks", metres = 4f, smoothness = 0.14f, bump = 5f,
            sample = (u, v) =>
            {
                const int rows = 6, cols = 4;
                float y = v * rows; int row = Mathf.FloorToInt(y);
                float x = u * cols + (row % 2) * 0.5f; int col = Mathf.FloorToInt(x);
                float fx = x - col, fy = y - row;
                float edge = Mathf.Min(Mathf.Min(fx, 1 - fx) * 1.8f, Mathf.Min(fy, 1 - fy) * 1.2f);
                float mortar = Mathf.Clamp01(edge * 14f - 0.3f);
                float tone = Hash(((col % cols) + cols) % cols, ((row % rows) + rows) % rows, 81);
                float surf = Fbm(u, v, 16, 4, 83);
                float h = mortar * (0.6f + surf * 0.4f);
                var stone = Ramp(new Color(0.25f, 0.24f, 0.23f), new Color(0.47f, 0.45f, 0.42f), tone * 0.7f + surf * 0.5f);
                var c = Color.Lerp(new Color(0.11f, 0.1f, 0.09f), stone, mortar);
                return (c, h);
            },
        };

        /// Natural cave wall: irregular rocks of every size bedded in rough rock, no rows or mortar lines.
        public static readonly Kind CaveStone = new Kind
        {
            name = "CaveStone", metres = 5f, smoothness = 0.2f, bump = 7f,
            sample = (u, v) =>
            {
                // lumpy rocks of two sizes, strongly warped so no edge is straight, blended into rough rock
                float wu = u + (Fbm(u, v, 3, 4, 151) - 0.5f) * 0.22f, wv = v + (Fbm(u, v, 3, 4, 153) - 0.5f) * 0.22f;
                var (b1, b2, bid) = Voronoi(wu, wv, 4, 155);
                var (s1, s2, sid) = Voronoi(wu, wv, 9, 157);
                bool useBig = bid > 0.25f;
                float rock = useBig ? Mathf.Clamp01((b2 - b1) * 1.3f) : Mathf.Clamp01((s2 - s1) * 1.5f);
                float id = useBig ? bid : sid;
                float big = Fbm(u, v, 3, 5, 11);
                float surf = Fbm(u, v, 16, 4, 159);
                float crack = Mathf.Pow(Ridged(u, v, 5, 4, 161), 4f);
                float h = Mathf.Sqrt(rock) * 0.45f + big * 0.3f + surf * 0.25f - crack * 0.35f;
                var c = Ramp(new Color(0.15f, 0.13f, 0.11f), new Color(0.5f, 0.45f, 0.38f), (h - 0.1f) * 1.6f + id * 0.15f);
                c *= 0.45f + 0.55f * Mathf.Pow(Mathf.Clamp01(rock * 2.2f), 0.7f);   // shadowed dirt between the rocks
                float rust = Mathf.Clamp01((Fbm(u, v, 3, 3, 163) - 0.58f) * 4f);
                c = Color.Lerp(c, new Color(0.4f, 0.26f, 0.15f), rust * 0.3f);
                c *= 1f - crack * 0.55f;
                return (c, h);
            },
        };

        public static readonly Kind Granite = new Kind
        {
            name = "Granite", metres = 4f, smoothness = 0.35f, bump = 1.5f,
            sample = (u, v) =>
            {
                float n = Fbm(u, v, 8, 4, 91);
                float speck = Hash((int)(u * 512), (int)(v * 512), 93);
                var c = Ramp(new Color(0.3f, 0.28f, 0.28f), new Color(0.55f, 0.5f, 0.48f), n);
                if (speck > 0.93f) c = new Color(0.12f, 0.11f, 0.11f);
                else if (speck < 0.05f) c = new Color(0.7f, 0.62f, 0.58f);
                return (c, n * 0.6f + speck * 0.1f);
            },
        };

        public static readonly Kind Timber = new Kind
        {
            name = "Timber", metres = 3f, smoothness = 0.1f, bump = 3f,
            sample = (u, v) =>
            {
                float plank = Mathf.Repeat(u * 5f, 1f);
                int pid = Mathf.FloorToInt(u * 5f) % 5;
                float seam = Mathf.Clamp01(Mathf.Min(plank, 1 - plank) * 30f);
                float grain = Fbm(u * 0.15f + pid * 0.2f, v, 48, 3, 101 + pid);
                float rings = Mathf.Sin((v * 20f + grain * 6f + pid) * Mathf.PI) * 0.5f + 0.5f;
                float h = seam * (0.7f + rings * 0.3f);
                var c = Ramp(new Color(0.17f, 0.11f, 0.07f), new Color(0.38f, 0.26f, 0.16f), rings * 0.6f + Hash(pid, 0, 103) * 0.4f);
                c *= Mathf.Lerp(0.35f, 1f, seam);
                return (c, h);
            },
        };

        public static readonly Kind Snow = new Kind
        {
            name = "Snow", metres = 8f, smoothness = 0.4f, bump = 2.5f,
            sample = (u, v) =>
            {
                float drift = Fbm(u, v, 3, 5, 111);
                float fine = Fbm(u, v, 48, 3, 113);
                float h = drift * 0.75f + fine * 0.25f;
                var c = Ramp(new Color(0.68f, 0.74f, 0.86f), new Color(0.95f, 0.97f, 1f), h * 1.3f - 0.15f);
                if (Hash((int)(u * 512), (int)(v * 512), 117) > 0.992f) c = Color.white * 1.05f; // sparkle
                return (c, h);
            },
        };

        public static readonly Kind CliffRock = new Kind
        {
            name = "CliffRock", metres = 10f, smoothness = 0.2f, bump = 5f,
            sample = (u, v) =>
            {
                float big = Fbm(u, v, 2, 6, 121);
                float cracks = Ridged(u, v, 4, 4, 123);
                float h = big * 0.7f - Mathf.Pow(cracks, 5f) * 0.4f + Fbm(u, v, 32, 2, 125) * 0.15f;
                var c = Ramp(new Color(0.2f, 0.21f, 0.24f), new Color(0.5f, 0.52f, 0.57f), h * 1.3f);
                float frost = Mathf.Clamp01((Fbm(u, v, 5, 3, 127) - 0.5f) * 5f);
                c = Color.Lerp(c, new Color(0.8f, 0.85f, 0.93f), frost * 0.55f); // frost and snow in the cracks
                c *= 1f - Mathf.Pow(cracks, 5f) * 0.5f;
                return (c, h);
            },
        };

        public static readonly Kind Bark = new Kind
        {
            name = "Bark", metres = 2f, smoothness = 0.05f, bump = 6f,
            sample = (u, v) =>
            {
                float ridges = Ridged(u, v * 0.25f, 12, 3, 131);
                float h = ridges * 0.8f + Fbm(u, v, 32, 2, 133) * 0.2f;
                var c = Ramp(new Color(0.1f, 0.07f, 0.05f), new Color(0.33f, 0.24f, 0.17f), h);
                return (c, h);
            },
        };

        public static readonly Kind Needles = new Kind
        {
            name = "Needles", metres = 4f, smoothness = 0.12f, bump = 4f,
            sample = (u, v) =>
            {
                float clumps = Fbm(u, v, 6, 4, 141);
                float needles = Ridged(u * 1f, v, 40, 2, 143);
                float snow = Mathf.Clamp01((Fbm(u, v, 4, 4, 145) - 0.52f) * 6f);
                float h = clumps * 0.5f + needles * 0.3f + snow * 0.3f;
                var c = Ramp(new Color(0.05f, 0.1f, 0.07f), new Color(0.14f, 0.25f, 0.15f), clumps * 0.6f + needles * 0.5f);
                c = Color.Lerp(c, new Color(0.86f, 0.9f, 0.97f), snow);
                return (c, h);
            },
        };

        public static IEnumerable<Kind> AllKinds => new[] { Rock, MineFloor, CaveStone, StoneBlocks, Granite, Timber, Snow, CliffRock, Bark, Needles };

        // ------------------------------------------------------------------ files + materials
        static readonly Dictionary<string, Material> made = new();

        /// The lit material for a kind; tiling = how many tiles fit in one UV unit of the mesh.
        public static Material Material(Kind k, float tiling, string suffix = "")
        {
            string key = k.name + suffix;
            if (made.TryGetValue(key, out var cached) && cached) return cached;
            var (albedo, normal) = Textures(k);
            Directory.CreateDirectory(MatDir);
            string path = MatDir + "/Survival_" + key + ".mat";
            Shader sh = null;
            if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null) sh = Shader.Find("Universal Render Pipeline/Lit");
            if (!sh) sh = Shader.Find("Standard");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool isNew = !m;
            if (isNew) m = new Material(sh) { name = "Survival_" + key };
            else m.shader = sh;
            m.mainTexture = albedo;
            m.mainTextureScale = Vector2.one * tiling;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
            if (m.HasProperty("_BumpMap") && normal)
            {
                m.SetTexture("_BumpMap", normal);
                m.SetTextureScale("_BumpMap", Vector2.one * tiling);
                if (m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", 1f);
                m.EnableKeyword("_NORMALMAP");
            }
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", k.smoothness);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", k.smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            m.enableInstancing = true;
            if (isNew) AssetDatabase.CreateAsset(m, path);
            else EditorUtility.SetDirty(m);
            made[key] = m;
            return m;
        }

        public static void ForgetCache() => made.Clear();

        static (Texture2D albedo, Texture2D normal) Textures(Kind k)
        {
            Directory.CreateDirectory(Dir);
            string a = $"{Dir}/T_Survival_{k.name}_{Version}.png", n = $"{Dir}/T_Survival_{k.name}_{Version}_N.png";
            if (!File.Exists(a) || !File.Exists(n))
            {
                var col = new Color[Size * Size];
                var h = new float[Size * Size];
                for (int y = 0; y < Size; y++)
                    for (int x = 0; x < Size; x++)
                    {
                        var (c, hh) = k.sample((x + 0.5f) / Size, (y + 0.5f) / Size);
                        c.a = 1f;
                        col[y * Size + x] = c;
                        h[y * Size + x] = hh;
                    }
                var nor = new Color[Size * Size];
                float s = k.bump;
                for (int y = 0; y < Size; y++)
                    for (int x = 0; x < Size; x++)
                    {
                        float l = h[y * Size + (x + Size - 1) % Size], r = h[y * Size + (x + 1) % Size];
                        float d = h[((y + Size - 1) % Size) * Size + x], u = h[((y + 1) % Size) * Size + x];
                        var nv = new Vector3((l - r) * s, (d - u) * s, 1f).normalized;
                        nor[y * Size + x] = new Color(nv.x * 0.5f + 0.5f, nv.y * 0.5f + 0.5f, nv.z * 0.5f + 0.5f, 1f);
                    }
                Write(a, col);
                Write(n, nor);
                AssetDatabase.ImportAsset(a, ImportAssetOptions.ForceUpdate);
                AssetDatabase.ImportAsset(n, ImportAssetOptions.ForceUpdate);
            }
            Setup(a, false);
            Setup(n, true);
            return (AssetDatabase.LoadAssetAtPath<Texture2D>(a), AssetDatabase.LoadAssetAtPath<Texture2D>(n));
        }

        static void Write(string path, Color[] px)
        {
            var t = new Texture2D(Size, Size, TextureFormat.RGBA32, false, true);
            t.SetPixels(px);
            t.Apply();
            File.WriteAllBytes(path, t.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(t);
        }

        static void Setup(string path, bool normalMap)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!ti) return;
            var type = normalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (ti.textureType == type && ti.maxTextureSize == Size && ti.wrapMode == TextureWrapMode.Repeat) return;
            ti.textureType = type;
            ti.sRGBTexture = !normalMap;
            ti.wrapMode = TextureWrapMode.Repeat;
            ti.filterMode = FilterMode.Trilinear;
            ti.anisoLevel = 2;
            ti.mipmapEnabled = true;
            ti.maxTextureSize = Size;
            var android = ti.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.maxTextureSize = Size;
            android.format = TextureImporterFormat.ASTC_6x6;
            ti.SetPlatformTextureSettings(android);
            ti.SaveAndReimport();
        }
    }
}
