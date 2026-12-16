// Sets up everything after import: texture and model settings, materials, animator and two ready prefabs.
// Runs once by itself. Run it again any time from Tools > Singularity > Set Up.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Rendering;

namespace SingularityMonster
{
    public static class SingularitySetup
    {
        const string RanKey = "SingularitySetup.Ran";
        static readonly string[] KeepBones = { "Hips", "UpperChest", "Head", "LeftHand", "RightHand", "LeftFoot", "RightFoot" };

        [InitializeOnLoadMethod]
        static void Auto()
        {
            EditorApplication.delayCall += AutoRun;
        }

        static void AutoRun()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || SessionState.GetBool(RanKey, false)) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += AutoRun;
                return;
            }
            string root = FindRoot();
            if (root == null || File.Exists(root + "/Singularity_PC.prefab")) return;
            SessionState.SetBool(RanKey, true);
            Run();
        }

        [MenuItem("Tools/Singularity/Set Up")]
        public static void Run()
        {
            string root = FindRoot();
            if (root == null)
            {
                Debug.LogError("Singularity: could not find the Singularity folder.");
                return;
            }
            try
            {
                foreach (string kind in new[] { "PC", "Quest" }) Build(root, kind);
                AssetDatabase.SaveAssets();
                Debug.Log("Singularity is ready. Drag Singularity_PC or Singularity_Quest from " + root + " into your scene.");
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Debug.LogError("Singularity: setup stopped. Fix the error above, then run Tools > Singularity > Set Up.");
            }
        }

        static string FindRoot()
        {
            foreach (string guid in AssetDatabase.FindAssets("SingularitySetup"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.EndsWith("/Editor/SingularitySetup.cs"))
                    return path.Substring(0, path.Length - "/Editor/SingularitySetup.cs".Length);
            }
            return null;
        }

        static void Build(string root, string kind)
        {
            bool quest = kind == "Quest";
            int size = quest ? 1024 : 2048;
            string tex = root + "/Textures/Singularity_" + kind + "_";
            string palettePath = root + "/Textures/Singularity_Palette.png";

            Texture2D baseMap = Tex(tex + "BaseColor.png", size, true, false);
            Texture2D normal = Tex(tex + "Normal.png", size, false, true);
            Texture2D mask = Tex(tex + "Mask.png", size, false, false);
            Texture2D emission = Tex(tex + "Emission.png", size, true, false);
            Texture2D energy = Tex(tex + "Energy.png", quest ? 256 : 512, true, false);
            Texture2D palette = Palette(palettePath);

            string model = root + "/Models/Singularity_" + kind + ".fbx";
            Model(model);

            if (!AssetDatabase.IsValidFolder(root + "/Materials")) AssetDatabase.CreateFolder(root, "Materials");
            string mat = root + "/Materials/Singularity_" + kind + "_";
            Material body = BodyMaterial(mat + "Body.mat", baseMap, normal, mask, emission);
            Material outline = Mat(mat + "Outline.mat", Need("Singularity/Outline"));
            outline.SetTexture("_MainTex", palette);
            Material glow = Mat(mat + "Energy.mat", Need("Singularity/Energy"));
            glow.SetTexture("_MainTex", energy);
            EditorUtility.SetDirty(outline);
            EditorUtility.SetDirty(glow);

            AnimatorController controller = Controller(root + "/Singularity_" + kind + ".controller", model);
            Prefab(model, root + "/Singularity_" + kind + ".prefab", controller, body, outline, glow);
        }

        static T Importer<T>(string path) where T : AssetImporter
        {
            T importer = AssetImporter.GetAtPath(path) as T;
            if (importer == null) throw new FileNotFoundException("Missing or not imported: " + path);
            return importer;
        }

        static Texture2D Tex(string path, int size, bool srgb, bool normal)
        {
            TextureImporter t = Importer<TextureImporter>(path);
            t.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (!normal) t.sRGBTexture = srgb;
            t.alphaIsTransparency = false;
            t.mipmapEnabled = true;
            t.streamingMipmaps = true;
            t.anisoLevel = 4;
            t.maxTextureSize = size;
            t.textureCompression = normal ? TextureImporterCompression.CompressedHQ : TextureImporterCompression.Compressed;
            t.SetPlatformTextureSettings(new TextureImporterPlatformSettings
            {
                name = "Android",
                overridden = true,
                maxTextureSize = size,
                format = normal ? TextureImporterFormat.ASTC_5x5 : TextureImporterFormat.ASTC_6x6
            });
            t.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static Texture2D Palette(string path)
        {
            TextureImporter t = Importer<TextureImporter>(path);
            t.textureType = TextureImporterType.Default;
            t.sRGBTexture = true;
            t.mipmapEnabled = false;
            t.filterMode = FilterMode.Point;
            t.wrapMode = TextureWrapMode.Clamp;
            t.textureCompression = TextureImporterCompression.Uncompressed;
            t.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static void Model(string path)
        {
            ModelImporter m = Importer<ModelImporter>(path);
            m.globalScale = 1f;
            m.useFileScale = true;
            m.importCameras = false;
            m.importLights = false;
            m.importVisibility = false;
            m.importBlendShapes = false;
            m.isReadable = false;
            m.meshCompression = ModelImporterMeshCompression.Off;
            m.optimizeMeshPolygons = true;
            m.optimizeMeshVertices = true;
            m.importNormals = ModelImporterNormals.Import;
            m.importTangents = ModelImporterTangents.CalculateMikk;
            m.materialImportMode = ModelImporterMaterialImportMode.None;
            m.animationType = ModelImporterAnimationType.Generic;
            m.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            m.importAnimation = true;
            // He is 9.2 m tall, so Unity's default tolerance would make his feet and claws visibly wobble.
            m.animationCompression = ModelImporterAnimationCompression.Optimal;
            m.animationRotationError = 0.05f;
            m.animationPositionError = 0.05f;
            m.animationScaleError = 0.2f;

            ModelImporterClipAnimation[] clips = m.defaultClipAnimations;
            foreach (ModelImporterClipAnimation c in clips)
            {
                c.name = c.takeName.Substring(c.takeName.LastIndexOf('|') + 1);
                c.loopTime = c.name != "Kick";
            }
            if (clips.Length > 0) m.clipAnimations = clips;

            // Hide the 70 bone objects for speed, but keep the useful ones for colliders, sounds and effects.
            m.optimizeGameObjects = true;
            m.extraExposedTransformPaths = m.transformPaths
                .Where(p => KeepBones.Contains(p.Substring(p.LastIndexOf('/') + 1))).ToArray();
            m.SaveAndReimport();
        }

        static Shader Need(string name)
        {
            Shader s = Shader.Find(name);
            if (s == null) throw new InvalidOperationException("Shader not found: " + name);
            return s;
        }

        static Material Mat(string path, Shader shader)
        {
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            else m.shader = shader;
            return m;
        }

        static Material BodyMaterial(string path, Texture2D baseMap, Texture2D normal, Texture2D mask, Texture2D emission)
        {
            bool urp = GraphicsSettings.currentRenderPipeline != null;
            Material m = Mat(path, Need(urp ? "Universal Render Pipeline/Lit" : "Standard"));
            m.SetTexture(urp ? "_BaseMap" : "_MainTex", baseMap);
            m.SetTexture("_BumpMap", normal);
            m.SetTexture("_MetallicGlossMap", mask);
            m.SetTexture("_OcclusionMap", mask);
            m.SetTexture("_EmissionMap", emission);
            m.SetColor("_EmissionColor", new Color(1.5f, 1.5f, 1.5f, 1f));
            m.SetFloat("_OcclusionStrength", 1f);
            m.SetFloat(urp ? "_Smoothness" : "_GlossMapScale", 1f);
            m.EnableKeyword("_NORMALMAP");
            m.EnableKeyword("_EMISSION");
            m.EnableKeyword(urp ? "_METALLICSPECGLOSSMAP" : "_METALLICGLOSSMAP");
            if (urp) m.EnableKeyword("_OCCLUSIONMAP");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;
            EditorUtility.SetDirty(m);
            return m;
        }

        static AnimatorController Controller(string path, string model)
        {
            // Never overwrite a controller you may have edited.
            AnimatorController existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (existing != null) return existing;

            Dictionary<string, AnimationClip> clips = AssetDatabase.LoadAllAssetsAtPath(model).OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__")).ToDictionary(c => c.name);

            AnimatorController a = AnimatorController.CreateAnimatorControllerAtPath(path);
            a.AddParameter("Speed", AnimatorControllerParameterType.Float);
            a.AddParameter("Kick", AnimatorControllerParameterType.Trigger);
            AnimatorStateMachine sm = a.layers[0].stateMachine;
            AnimatorState idle = State(sm, clips, "Idle"), walk = State(sm, clips, "Walk");
            AnimatorState run = State(sm, clips, "Run"), kick = State(sm, clips, "Kick");
            sm.defaultState = idle;

            Link(idle, walk, AnimatorConditionMode.Greater, 0.1f);
            Link(walk, idle, AnimatorConditionMode.Less, 0.1f);
            Link(walk, run, AnimatorConditionMode.Greater, 5f);
            Link(run, walk, AnimatorConditionMode.Less, 5f);
            foreach (AnimatorState s in new[] { idle, walk, run })
            {
                AnimatorStateTransition t = s.AddTransition(kick);
                t.hasExitTime = false;
                t.hasFixedDuration = true;
                t.duration = 0.12f;
                t.AddCondition(AnimatorConditionMode.If, 0f, "Kick");
            }
            AnimatorStateTransition back = kick.AddTransition(idle);
            back.hasExitTime = true;
            back.exitTime = 0.92f;
            back.hasFixedDuration = true;
            back.duration = 0.18f;
            EditorUtility.SetDirty(a);
            return a;
        }

        static AnimatorState State(AnimatorStateMachine sm, Dictionary<string, AnimationClip> clips, string name)
        {
            AnimationClip clip;
            if (!clips.TryGetValue(name, out clip)) throw new InvalidOperationException("Animation not found in the model: " + name);
            AnimatorState s = sm.AddState(name);
            s.motion = clip;
            return s;
        }

        static void Link(AnimatorState from, AnimatorState to, AnimatorConditionMode mode, float speed)
        {
            AnimatorStateTransition t = from.AddTransition(to);
            t.hasExitTime = false;
            t.hasFixedDuration = true;
            t.duration = 0.3f;
            t.AddCondition(mode, speed, "Speed");
        }

        static void Prefab(string model, string path, RuntimeAnimatorController controller, Material body, Material outline, Material energy)
        {
            // An existing prefab may carry your own scripts and colliders, so leave it alone.
            if (File.Exists(path)) return;

            GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(model));
            try
            {
                Animator animator = go.GetComponent<Animator>();
                if (animator == null) animator = go.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;

                foreach (SkinnedMeshRenderer r in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    bool isBody = r.name == "Body";
                    r.sharedMaterial = isBody ? body : r.name == "Outline" ? outline : energy;
                    r.shadowCastingMode = isBody ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    r.receiveShadows = isBody;
                    r.skinnedMotionVectors = false;
                    r.updateWhenOffscreen = false;
                    if (!isBody)
                    {
                        r.lightProbeUsage = LightProbeUsage.Off;
                        r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                    }
                }
                PrefabUtility.SaveAsPrefabAsset(go, path);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }
    }
}
