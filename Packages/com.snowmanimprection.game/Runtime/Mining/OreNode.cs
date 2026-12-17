// Snowman Imprection - one ore rock in the mines (added by OreField to each ore it shows)
// Gives the model convex colliders (so you can climb on it and the pickaxe can find it) and shakes when hit.
// Only PickaxeWeapon calls TestSweep/Hit, so hands, monsters and anything else can't break ores.

using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SnowmanImprection.Mining
{
    public class OreNode : MonoBehaviour
    {
        public static readonly List<OreNode> All = new();

        public OreField Field { get; private set; }
        public int Spot { get; private set; }
        public OreKind Kind { get; private set; }
        public int Level { get; private set; }
        public Vector3 Center => bounds.center;

        Collider[] cols;
        Bounds bounds;
        Vector3 basePos; Vector3 baseScale;
        Coroutine shaking;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => All.Clear();

        internal void Init(OreField field, int spot, OreKind kind, int level)
        {
            Field = field; Spot = spot; Kind = kind; Level = level;
            var list = new List<Collider>(GetComponentsInChildren<Collider>());
            if (list.Count == 0)
                foreach (var mf in GetComponentsInChildren<MeshFilter>())
                {
                    if (!mf.sharedMesh) continue;
                    var mc = mf.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                    mc.convex = true;
                    list.Add(mc);
                }
            cols = list.ToArray();
            bool any = false;
            foreach (var r in GetComponentsInChildren<Renderer>())
            {
                if (!any) { bounds = r.bounds; any = true; } else bounds.Encapsulate(r.bounds);
            }
            if (!any) bounds = new Bounds(transform.position, Vector3.one * 0.5f);
            basePos = transform.localPosition; baseScale = transform.localScale;
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        /// True if any sample point (this frame's or the middle of last frame's move) is within radius of the ore.
        public bool TestSweep(Vector3[] prev, Vector3[] cur, float radius, out Vector3 point)
        {
            point = default;
            var b = bounds; b.Expand(radius * 2f + 0.3f);
            float r2 = radius * radius;
            for (int i = 0; i < cur.Length; i++)
            {
                for (int s = 0; s < 2; s++)
                {
                    Vector3 p = s == 0 ? cur[i] : (prev[i] + cur[i]) * 0.5f;
                    if (!b.Contains(p)) continue;
                    if (cols == null) return false;
                    foreach (var c in cols)
                    {
                        if (!c || !c.enabled) continue;
                        Vector3 q = c.ClosestPoint(p);
                        if ((q - p).sqrMagnitude <= r2) { point = q; return true; }
                    }
                }
            }
            return false;
        }

        /// A pickaxe hit from this headset.
        public void Hit(Vector3 point) { if (Field) Field.LocalHit(this, point); }

        public void Shake()
        {
            if (!isActiveAndEnabled) return;
            if (shaking != null) StopCoroutine(shaking);
            shaking = StartCoroutine(ShakeRoutine());
        }

        IEnumerator ShakeRoutine()
        {
            float t = 0f, len = 0.25f;
            while (t < len)
            {
                t += Time.deltaTime;
                float k = 1f - t / len;
                transform.localPosition = basePos + Random.insideUnitSphere * 0.015f * k;
                transform.localScale = baseScale * (1f + 0.05f * k * Mathf.Sin(t * 60f));
                yield return null;
            }
            transform.localPosition = basePos; transform.localScale = baseScale;
            shaking = null;
        }
    }
}
