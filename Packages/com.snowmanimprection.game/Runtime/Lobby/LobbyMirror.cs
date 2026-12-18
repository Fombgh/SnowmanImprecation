// Snowman Imprection - a real mirror for the lobby wall.
// You see your own snowman in it (your colours, mittens, hat, whatever you hold) and everyone else.
//
// How it works (built-in pipeline and URP, VR and desktop):
//   * Two small cameras, one per eye, sit behind the mirror at the eyes' reflected positions. Each renders
//     the lobby into its own low-res texture, so the reflection has real depth in the headset.
//     The cameras are normal (not mirrored) cameras and the shader flips the picture left-right, so no
//     inverted culling is needed (which URP can't do from a script).
//   * An oblique near plane cuts everything behind the mirror glass out of the reflection.
//   * Cheap for Quest: the cameras only run while a player is within activeDistance, in front of the
//     glass and the mirror is in view. Otherwise the glass shows a dark tint and nothing extra renders.
//     Resolution is a fraction of the headset's eye texture (lower on Android), and the far clip is short.
//   * Your own snowman head is "shadows only" for your own eyes (so it doesn't block your view).
//     Just while a mirror camera renders, it is switched on, so you can see your face in the mirror.

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR;

namespace SnowmanImprection.Lobby
{
    [RequireComponent(typeof(MeshRenderer))]
    public class LobbyMirror : MonoBehaviour
    {
        [Tooltip("The mirror only renders while the player's head is closer than this (m).")]
        public float activeDistance = 16f;
        [Tooltip("Reflection texture size as a fraction of the headset's eye texture (Quest / Android).")]
        [Range(0.15f, 1f)] public float resolutionScaleMobile = 0.4f;
        [Tooltip("Reflection texture size as a fraction of the headset's eye texture (PC VR / Steam Frame / editor).")]
        [Range(0.15f, 1f)] public float resolutionScalePC = 0.7f;
        [Tooltip("MSAA samples on the reflection (1 = off). 2 smooths edges for a small cost.")]
        public int msaa = 2;
        [Tooltip("Things further than this from the mirror's reflection camera aren't drawn in it (m).")]
        public float farClip = 70f;
        [Tooltip("Layers that show up in the mirror.")]
        public LayerMask reflectLayers = ~0;
        [Tooltip("URP only: no real-time shadows in the reflection (much cheaper).")]
        public bool noShadowsInMirror = true;

        MeshRenderer surface;
        Material mat;
        readonly Camera[] eyeCams = new Camera[2];
        readonly RenderTexture[] eyeTex = new RenderTexture[2];
        bool stereo, active;
        Camera head;
        static readonly List<XRDisplaySubsystem> displays = new();
        static readonly Matrix4x4[] eyeView = new Matrix4x4[2], eyeProj = new Matrix4x4[2];
        static readonly List<Renderer> localAvatarRenderers = new();
        static float avatarsFoundAt = -10f;

        static readonly int LeftTexId = Shader.PropertyToID("_LeftTex");
        static readonly int RightTexId = Shader.PropertyToID("_RightTex");
        static readonly int ActiveId = Shader.PropertyToID("_Active");
        static readonly List<LobbyMirror> all = new();

        // renderers switched from ShadowsOnly to On while a mirror camera draws
        readonly List<Renderer> shown = new();

        void OnEnable()
        {
            surface = GetComponent<MeshRenderer>();
            if (!Application.isPlaying) return;
            var sh = Resources.Load<Shader>("SnowmanImprection/Mirror");
            if (!sh) sh = Shader.Find("SnowmanImprection/Mirror");
            if (!sh) { Debug.LogWarning("[Snowman] Mirror shader not found; the mirror stays dark."); enabled = false; return; }
            mat = new Material(sh) { name = "Lobby Mirror (runtime)" };
            if (surface.sharedMaterial && surface.sharedMaterial.HasProperty("_Tint"))
                mat.CopyPropertiesFromMaterial(surface.sharedMaterial);
            surface.sharedMaterial = mat;
            mat.SetFloat(ActiveId, 0);

            all.Add(this);
            if (all.Count == 1)
            {
                Application.onBeforeRender += BeforeRenderAll;
                Camera.onPreCull += BuiltinPreCull;
                Camera.onPostRender += BuiltinPostRender;
                RenderPipelineManager.beginCameraRendering += SrpBegin;
                RenderPipelineManager.endCameraRendering += SrpEnd;
            }
        }

        void OnDisable()
        {
            if (!Application.isPlaying) return;
            if (all.Remove(this) && all.Count == 0)
            {
                Application.onBeforeRender -= BeforeRenderAll;
                Camera.onPreCull -= BuiltinPreCull;
                Camera.onPostRender -= BuiltinPostRender;
                RenderPipelineManager.beginCameraRendering -= SrpBegin;
                RenderPipelineManager.endCameraRendering -= SrpEnd;
            }
            for (int i = 0; i < 2; i++)
            {
                if (eyeCams[i]) Destroy(eyeCams[i].gameObject);
                if (eyeTex[i]) { eyeTex[i].Release(); Destroy(eyeTex[i]); }
                eyeCams[i] = null; eyeTex[i] = null;
            }
            if (mat) Destroy(mat);
        }

        /// The way the glass faces (into the room). The surface is a Unity Quad, whose visible side is its -z.
        public Vector3 Normal => -transform.forward;

        // ------------------------------------------------------------------ per frame
        void LateUpdate() { if (Application.isPlaying) UpdateMirror(); }
        static void BeforeRenderAll() { foreach (var m in all) if (m) m.UpdateMirror(); } // latest head pose

        void UpdateMirror()
        {
            if (!head || !head.isActiveAndEnabled) head = Camera.main;
            bool want = head && ShouldRender();
            SetActive(want);
            if (!want) return;

            stereo = GetEyes(head);
            EnsureTextures();
            for (int i = 0; i < (stereo ? 2 : 1); i++) PlaceEyeCamera(i);
            if (eyeCams[1]) eyeCams[1].enabled = stereo;
            mat.SetTexture(LeftTexId, eyeTex[0]);
            mat.SetTexture(RightTexId, stereo ? eyeTex[1] : eyeTex[0]);
        }

        bool ShouldRender()
        {
            Vector3 n = Normal;
            Vector3 eye = head.transform.position;
            float side = Vector3.Dot(eye - transform.position, n);
            if (side <= 0.01f) return false;                                     // behind the mirror
            if (surface.bounds.SqrDistance(eye) > activeDistance * activeDistance) return false;
            var planes = GeometryUtility.CalculateFrustumPlanes(head.cullingMatrix);
            return GeometryUtility.TestPlanesAABB(planes, surface.bounds);        // not looking at it
        }

        void SetActive(bool on)
        {
            if (on == active && (!on || eyeCams[0])) return;
            active = on;
            if (on) for (int i = 0; i < 2; i++) MakeCamera(i);
            for (int i = 0; i < 2; i++) if (eyeCams[i]) eyeCams[i].enabled = on && (i == 0 || stereo);
            if (mat) mat.SetFloat(ActiveId, on ? 1 : 0);
        }

        void MakeCamera(int i)
        {
            if (eyeCams[i]) return;
            var go = new GameObject("Mirror Eye " + (i == 0 ? "L" : "R")) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(transform, false);
            var c = go.AddComponent<Camera>();
            c.enabled = false;
            c.stereoTargetEye = StereoTargetEyeMask.None;
            c.depth = -50 + i;
            c.allowHDR = false;
            c.allowMSAA = msaa > 1;
            c.useOcclusionCulling = false;
            eyeCams[i] = c;
            if (noShadowsInMirror) TurnOffUrpShadows(c);
        }

        /// URP's per-camera data (UniversalAdditionalCameraData.renderShadows / renderPostProcessing)
        /// without referencing URP, so the package still compiles in the built-in pipeline.
        static void TurnOffUrpShadows(Camera c)
        {
            if (GraphicsSettings.currentRenderPipeline == null) return;
            var t = System.Type.GetType("UnityEngine.Rendering.Universal.UniversalAdditionalCameraData, Unity.RenderPipelines.Universal.Runtime");
            if (t == null) return;
            var data = c.GetComponent(t) ?? c.gameObject.AddComponent(t);
            try
            {
                t.GetProperty("renderShadows")?.SetValue(data, false);
                t.GetProperty("renderPostProcessing")?.SetValue(data, false);
                t.GetProperty("requiresDepthOption")?.SetValue(data, System.Enum.ToObject(t.Assembly.GetType("UnityEngine.Rendering.Universal.CameraOverrideOption"), 0));
                t.GetProperty("requiresColorOption")?.SetValue(data, System.Enum.ToObject(t.Assembly.GetType("UnityEngine.Rendering.Universal.CameraOverrideOption"), 0));
            }
            catch (System.Exception e) { Debug.Log("[Snowman] Mirror: couldn't change URP camera settings (" + e.Message + ")."); }
        }

        void EnsureTextures()
        {
            int w, h;
            if (stereo && XRSettings.eyeTextureWidth > 0) { w = XRSettings.eyeTextureWidth; h = XRSettings.eyeTextureHeight; }
            else { w = head.pixelWidth; h = head.pixelHeight; }
            float s = Application.isMobilePlatform ? resolutionScaleMobile : resolutionScalePC;
            w = Mathf.Clamp(Mathf.RoundToInt(w * s), 64, 2048);
            h = Mathf.Clamp(Mathf.RoundToInt(h * s), 64, 2048);
            int aa = Mathf.ClosestPowerOfTwo(Mathf.Clamp(msaa, 1, 8));
            for (int i = 0; i < (stereo ? 2 : 1); i++)
            {
                var rt = eyeTex[i];
                if (rt && rt.width == w && rt.height == h && rt.antiAliasing == aa) continue;
                if (rt) { if (eyeCams[i]) eyeCams[i].targetTexture = null; rt.Release(); Destroy(rt); }
                rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32)
                    { name = "Mirror Eye " + i, antiAliasing = aa, hideFlags = HideFlags.DontSave };
                rt.Create();
                eyeTex[i] = rt;
                eyeCams[i].targetTexture = rt;
            }
        }

        void PlaceEyeCamera(int i)
        {
            var c = eyeCams[i];
            Matrix4x4 c2w = eyeView[i].inverse;               // view space looks down -z
            Vector3 eyePos = c2w.MultiplyPoint(Vector3.zero);
            Vector3 f = -(Vector3)c2w.GetColumn(2), u = c2w.GetColumn(1);
            Matrix4x4 proj = eyeProj[i];

            // reflect the eye in the mirror plane
            Vector3 n = Normal, p = transform.position;
            Vector3 rPos = eyePos - 2f * Vector3.Dot(eyePos - p, n) * n;
            Vector3 rF = Vector3.Reflect(f, n), rU = Vector3.Reflect(u, n);
            // LookRotation(rF, rU) is a real rotation whose right axis is the reflected right axis flipped,
            // so this camera sees the reflection mirrored left-right; the shader flips it back.
            c.transform.SetPositionAndRotation(rPos, Quaternion.LookRotation(rF, rU));

            // the eye's projection, mirrored left-right (off-axis eyes), with our own near/far
            float near = 0.05f, far = Mathf.Max(near + 1f, farClip);
            proj.m02 = -proj.m02;
            proj.m22 = -(far + near) / (far - near);
            proj.m23 = -2f * far * near / (far - near);
            c.nearClipPlane = near; c.farClipPlane = far;
            c.projectionMatrix = proj;
            c.cullingMatrix = proj * c.worldToCameraMatrix;

            // oblique near plane = the mirror glass, so nothing behind the mirror shows up
            Matrix4x4 w2c = c.worldToCameraMatrix;
            Vector3 cp = w2c.MultiplyPoint(p + n * 0.005f);
            Vector3 cn = w2c.MultiplyVector(n).normalized;
            var plane = new Vector4(cn.x, cn.y, cn.z, -Vector3.Dot(cp, cn));
            c.projectionMatrix = c.CalculateObliqueMatrix(plane);
            c.cullingMask = reflectLayers;
        }

        /// Each eye's view + projection for this frame. Asks the XR display directly (works in the built-in
        /// pipeline and URP, with the head pose of this frame); without a headset it's just the camera.
        /// Returns true when there are two eyes.
        static bool GetEyes(Camera head)
        {
            if (XRSettings.enabled && head.stereoTargetEye != StereoTargetEyeMask.None)
            {
                SubsystemManager.GetSubsystems(displays);
                foreach (var d in displays)
                {
                    if (!d.running) continue;
                    int found = 0;
                    for (int p = 0; p < d.GetRenderPassCount() && found < 2; p++)
                    {
                        d.GetRenderPass(p, out var pass);
                        for (int k = 0; k < pass.GetRenderParameterCount() && found < 2; k++)
                        {
                            pass.GetRenderParameter(head, k, out var param);
                            eyeView[found] = param.view; eyeProj[found] = param.projection; found++;
                        }
                    }
                    if (found == 2) return true;
                }
                if (head.stereoEnabled)
                {
                    eyeView[0] = head.GetStereoViewMatrix(Camera.StereoscopicEye.Left);
                    eyeView[1] = head.GetStereoViewMatrix(Camera.StereoscopicEye.Right);
                    eyeProj[0] = head.GetStereoProjectionMatrix(Camera.StereoscopicEye.Left);
                    eyeProj[1] = head.GetStereoProjectionMatrix(Camera.StereoscopicEye.Right);
                    return true;
                }
            }
            eyeView[0] = head.worldToCameraMatrix; eyeProj[0] = head.projectionMatrix;
            return false;
        }

        // ------------------------------------------------------------------ show your own head + hide the glass while a mirror camera draws
        static LobbyMirror OwnerOf(Camera cam)
        {
            foreach (var m in all) if (m && (m.eyeCams[0] == cam || m.eyeCams[1] == cam)) return m;
            return null;
        }

        static void Begin(Camera cam)
        {
            var m = OwnerOf(cam);
            if (!m) return;
            m.surface.enabled = false; // a mirror never draws itself (no endless mirror-in-mirror)
            m.shown.Clear();
            if (Time.unscaledTime - avatarsFoundAt > 2f) // look for the local snowman now and then, not every frame
            {
                avatarsFoundAt = Time.unscaledTime;
                localAvatarRenderers.Clear();
                foreach (var av in Object.FindObjectsOfType<Player.SnowmanAvatar>())
                    if (av.isLocalPlayer) localAvatarRenderers.AddRange(av.GetComponentsInChildren<Renderer>(true));
            }
            foreach (var r in localAvatarRenderers)
                if (r && r.shadowCastingMode == ShadowCastingMode.ShadowsOnly) { r.shadowCastingMode = ShadowCastingMode.On; m.shown.Add(r); }
        }

        static void End(Camera cam)
        {
            var m = OwnerOf(cam);
            if (!m) return;
            m.surface.enabled = true;
            foreach (var r in m.shown) if (r) r.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            m.shown.Clear();
        }

        static void BuiltinPreCull(Camera c) => Begin(c);
        static void BuiltinPostRender(Camera c) => End(c);
        static void SrpBegin(ScriptableRenderContext ctx, Camera c) => Begin(c);
        static void SrpEnd(ScriptableRenderContext ctx, Camera c) => End(c);
    }
}
