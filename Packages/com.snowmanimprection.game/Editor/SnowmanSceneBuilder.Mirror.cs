// Snowman Imprection - Build Game Scene: the lobby mirror.
// A tall wood-framed mirror on the lobby's east wall, just to the right of the computer corner (as seen
// by a player facing the computer screen). The glass is a LobbyMirror (Runtime/Lobby/LobbyMirror.cs):
// a real reflection that shows your own snowman, only rendered while you're near it and looking at it.

using SnowmanImprection.Lobby;
using UnityEngine;

namespace SnowmanImprection.EditorTools
{
    public static partial class SnowmanSceneBuilder
    {
        const float MirrorWidth = 2.6f, MirrorHeight = 3.4f, MirrorBottom = 0.25f;

        /// compMarker = the map's Lobby_Computer marker (on the map's monitor, 2.4 m above the lobby floor).
        static void BuildLobbyMirror(Transform compMarker, Vector3 spawnPos)
        {
            Vector3 facing, origin; float floorY;
            if (compMarker)
            {
                facing = ScreenNormal(compMarker) ?? Vector3.ProjectOnPlane(spawnPos - compMarker.position, Vector3.up).normalized;
                facing.y = 0; facing.Normalize();
                floorY = compMarker.position.y - 1.15f - 1.25f; // marker 1.15 m above the desk, desk 1.25 m above the floor
                origin = compMarker.position;
            }
            else
            {
                facing = Vector3.back; floorY = spawnPos.y - 1f; origin = spawnPos + new Vector3(0, 0, 3.5f);
            }
            Vector3 right = -Vector3.Cross(Vector3.up, facing).normalized; // the player's right while facing the screen

            // Map v6: the desk ends 5 m right of the screen and the east wall's wood panelling is 10.15 m right
            // of it. The mirror goes on that wall, 4.4 m out from the desk (clear of the desk, the PC tower and
            // the east window). Find the wall with a ray so it sits flush even if the map moves a little.
            Vector3 from = origin + right * 5.5f + facing * 4.4f; from.y = floorY + 1.8f;
            Vector3 wallPoint = from + right * 4.65f, wallNormal = -right;
            Physics.SyncTransforms();
            if (Physics.Raycast(from, right, out var hit, 14f, ~0, QueryTriggerInteraction.Ignore) && Vector3.Dot(hit.normal, -right) > 0.7f)
            {
                wallPoint = hit.point;
                wallNormal = Vector3.ProjectOnPlane(hit.normal, Vector3.up).normalized;
            }
            else Debug.Log("[Snowman] Lobby mirror: no wall found to the right of the computer; placed it where the map's east wall should be.");

            var root = new GameObject("Lobby Mirror").transform;
            // root +z points into the wall; the glass faces back out along -z
            root.SetPositionAndRotation(new Vector3(wallPoint.x, floorY + MirrorBottom + MirrorHeight * 0.5f, wallPoint.z) + wallNormal * 0.085f,
                Quaternion.LookRotation(-wallNormal, Vector3.up));

            var wood = LitMaterial("Mirror_Frame_Wood", new Color(0.36f, 0.22f, 0.12f), "T_Wood", new Vector2(1, 2));
            var glassMat = MirrorGlassMaterial();

            // backing board (solid, so mittens and bodies stop at the mirror)
            float bw = MirrorWidth + 0.36f, bh = MirrorHeight + 0.36f;
            Block(root, "Backing", new Vector3(0, 0, 0.04f), new Vector3(bw, bh, 0.08f), wood);
            // frame strips around the glass
            float t = 0.18f, d = 0.14f, z = -0.03f;
            Block(root, "Frame_Top", new Vector3(0, (MirrorHeight + t) * 0.5f, z), new Vector3(bw, t, d), wood);
            Block(root, "Frame_Bottom", new Vector3(0, -(MirrorHeight + t) * 0.5f, z), new Vector3(bw, t, d), wood);
            Block(root, "Frame_Left", new Vector3(-(MirrorWidth + t) * 0.5f, 0, z), new Vector3(t, MirrorHeight, d), wood);
            Block(root, "Frame_Right", new Vector3((MirrorWidth + t) * 0.5f, 0, z), new Vector3(t, MirrorHeight, d), wood);
            // a little crown on top
            Block(root, "Frame_Crown", new Vector3(0, MirrorHeight * 0.5f + t + 0.08f, z), new Vector3(bw * 0.55f, 0.16f, d * 0.8f), wood);

            // the glass: a Quad (its visible side is -z, out of the wall), just in front of the backing
            var glass = GameObject.CreatePrimitive(PrimitiveType.Quad);
            glass.name = "Mirror Glass";
            Object.DestroyImmediate(glass.GetComponent<Collider>());
            glass.transform.SetParent(root, false);
            glass.transform.localPosition = new Vector3(0, 0, -0.005f);
            glass.transform.localScale = new Vector3(MirrorWidth, MirrorHeight, 1);
            var mr = glass.GetComponent<MeshRenderer>();
            mr.sharedMaterial = glassMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            glass.AddComponent<LobbyMirror>();
        }

        static Material MirrorGlassMaterial()
        {
            var sh = Shader.Find("SnowmanImprection/Mirror");
            if (!sh) return UnlitMaterial("Mirror_Glass", new Color(0.05f, 0.06f, 0.08f));
            return new Material(sh) { name = "Mirror_Glass" };
        }
    }
}
