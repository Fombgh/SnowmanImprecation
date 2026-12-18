// Snowman Imprection - monster NavMesh
// The walkable area monsters path-find over (the forest, the lobby, the Mines, the boss arena).
// Build Game Scene bakes it once in the editor from the map's colliders and saves it as an asset
// (Assets/SnowmanImprection/MonsterNavMesh.asset), so headsets don't spend time building it.
// If no baked data is assigned it is built at runtime instead (slower to start, same result).
//
// It is made from colliders, not render meshes, so it matches exactly what players can stand on.
// Player, Monster, BossOnly (the boss-pen bars only block players) and Ignore Raycast colliders and
// trigger colliders are left out. Re-bake after changing the map: Tools > Snowman Imprection >
// Bake Monster NavMesh, or run Build Game Scene again.

using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace SnowmanImprection.Monsters
{
    [DefaultExecutionOrder(-60)]
    public class MonsterNavMesh : MonoBehaviour
    {
        [Tooltip("Baked by Build Game Scene. Empty = build at runtime from the colliders in the scene.")]
        public NavMeshData data;

        [Header("Bake settings (the crawling Slushcrawler at 1.8 scale)")]
        [Tooltip("How fat the monster is: keeps paths this far from walls.")]
        [Min(0.05f)] public float agentRadius = 0.5f;
        [Tooltip("Height it needs to fit through (it crawls, so it fits under low beams in the Mines).")]
        [Min(0.1f)] public float agentHeight = 1.2f;
        [Tooltip("Steepest slope it can crawl up (degrees).")]
        [Range(0f, 60f)] public float maxSlope = 45f;
        [Tooltip("Tallest step it can climb (metres).")]
        [Min(0f)] public float stepHeight = 0.5f;
        [Tooltip("Layers that are never walkable (in addition to triggers).")]
        public string[] ignoreLayers = { "Player", "PlayerBody", "Monster", "BossOnly", "Ignore Raycast", "UI" };
        [Tooltip("Area to bake. Zero size = around every collider in the scene.")]
        public Bounds bounds;

        public static MonsterNavMesh Instance { get; private set; }
        /// True once the NavMesh is loaded (baked data) or built (runtime).
        public static bool Ready { get; private set; }

        NavMeshDataInstance instance;
        NavMeshData runtimeData;

        void OnEnable()
        {
            Instance = this;
            if (data) { Load(data); return; }
            StartCoroutine(BuildAtRuntime());
        }

        void OnDisable()
        {
            if (instance.valid) instance.Remove();
            if (Instance == this) { Instance = null; Ready = false; }
        }

        void Load(NavMeshData d)
        {
            if (instance.valid) instance.Remove();
            instance = NavMesh.AddNavMeshData(d, Vector3.zero, Quaternion.identity);
            instance.owner = this;
            Ready = instance.valid;
        }

        IEnumerator BuildAtRuntime()
        {
            yield return null; // let the scene finish loading colliders
            var settings = Settings();
            var sources = CollectSources(out var b);
            if (sources.Count == 0) { Debug.LogWarning("[MonsterNavMesh] No colliders to build a NavMesh from.", this); yield break; }
            runtimeData = new NavMeshData(settings.agentTypeID);
            Load(runtimeData);
            Ready = false;
            var op = NavMeshBuilder.UpdateNavMeshDataAsync(runtimeData, settings, sources, b);
            while (!op.isDone) yield return null;
            Ready = true;
            Debug.Log("[MonsterNavMesh] Built at runtime (bake it in the editor to skip this).", this);
        }

        /// Build NavMesh data right now (the editor bake uses this).
        public NavMeshData BuildNow()
        {
            var sources = CollectSources(out var b);
            return NavMeshBuilder.BuildNavMeshData(Settings(), sources, b, Vector3.zero, Quaternion.identity);
        }

        public NavMeshBuildSettings Settings()
        {
            var s = NavMesh.GetSettingsByID(0); // the default agent type: queries use it
            s.agentRadius = agentRadius;
            s.agentHeight = agentHeight;
            s.agentSlope = maxSlope;
            s.agentClimb = stepHeight;
            s.minRegionArea = 2f; // drop tiny islands on rocks and roofs
            return s;
        }

        List<NavMeshBuildSource> CollectSources(out Bounds b)
        {
            int mask = ~0;
            foreach (var n in ignoreLayers)
            {
                int l = LayerMask.NameToLayer(n);
                if (l >= 0) mask &= ~(1 << l);
            }

            b = bounds;
            if (b.size == Vector3.zero)
            {
                bool any = false;
                foreach (var c in FindObjectsOfType<Collider>())
                {
                    if (c.isTrigger || (mask & (1 << c.gameObject.layer)) == 0) continue;
                    if (!any) { b = c.bounds; any = true; } else b.Encapsulate(c.bounds);
                }
                b.Expand(2f);
            }

            var list = new List<NavMeshBuildSource>();
            NavMeshBuilder.CollectSources(b, mask, NavMeshCollectGeometry.PhysicsColliders, 0, new List<NavMeshBuildMarkup>(), list);
            list.RemoveAll(s => s.component is Collider c && c.isTrigger);
            return list;
        }

        void OnDrawGizmosSelected()
        {
            if (bounds.size == Vector3.zero) return;
            Gizmos.color = new Color(0.3f, 0.8f, 1f, 0.4f);
            Gizmos.DrawWireCube(bounds.center, bounds.size);
        }
    }
}
