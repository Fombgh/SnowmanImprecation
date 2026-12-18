// Snowman Imprection - a piece of ore dropped by a broken ore rock
// Pops out of the rock and lands on the floor below it (every headset works out the same spot), slowly turns so
// it catches the light, and is picked up by touching it with either mitten. The OreField owner decides who got
// it, so two players can't both take the same piece. It disappears after OreField.itemLifetime.

using System.Collections.Generic;
using SnowmanImprection.Lobby;
using SnowmanImprection.Player;
using UnityEngine;

namespace SnowmanImprection.Mining
{
    public class OreItem : MonoBehaviour
    {
        public uint Id { get; private set; }
        public OreKind Kind { get; private set; }

        OreField field;
        Vector3 from, to; float flight, t, dieAt, nextAsk;
        float spin;

        static KeyPresser[] hands;
        static float handsAt = -10f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { hands = null; handsAt = -10f; }

        internal static OreItem Create(OreField field, uint id, OreKind kind, GameObject model, float scale,
                                       Vector3 center, Vector3 outward, System.Random rand, float lifetime)
        {
            GameObject go;
            if (model) go = Instantiate(model);
            else
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(go.GetComponent<Collider>());
                go.transform.localScale = Vector3.one * 0.08f;
            }
            foreach (var c in go.GetComponentsInChildren<Collider>()) Destroy(c);
            go.name = $"Ore item {kind} #{id}";
            go.transform.localScale *= scale;
            var it = go.AddComponent<OreItem>();
            it.field = field; it.Id = id; it.Kind = kind;
            it.from = center;
            // land 0.5-1.1 m out from the wall, spread sideways, on whatever floor is below
            Vector3 side = Vector3.Cross(outward, Vector3.up);
            if (side.sqrMagnitude < 1e-4f) side = Vector3.right;
            side.Normalize();
            float outD = 0.5f + (float)rand.NextDouble() * 0.6f, sideD = ((float)rand.NextDouble() - 0.5f) * 0.9f;
            Vector3 flat = Vector3.ProjectOnPlane(outward, Vector3.up);
            if (flat.sqrMagnitude < 1e-4f) flat = side;
            Vector3 above = center + flat.normalized * outD + side * sideD + Vector3.up * 0.2f;
            it.to = Physics.Raycast(above, Vector3.down, out var hit, 12f, ~(1 << 2), QueryTriggerInteraction.Ignore)
                ? hit.point + Vector3.up * 0.01f
                : above + Vector3.down * 0.2f;
            it.flight = 0.45f + (float)rand.NextDouble() * 0.2f;
            it.spin = 25f + (float)rand.NextDouble() * 30f;
            go.transform.SetPositionAndRotation(center, Quaternion.Euler(0, (float)rand.NextDouble() * 360f, 0));
            it.dieAt = Time.time + lifetime;
            return it;
        }

        void Update()
        {
            if (t < flight)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / flight);
                Vector3 p = Vector3.Lerp(from, to, k);
                p.y += Mathf.Sin(k * Mathf.PI) * 0.35f;
                transform.position = p;
            }
            transform.Rotate(0f, spin * Time.deltaTime, 0f, Space.World);

            if (Time.time > dieAt) { if (field) field.ItemExpired(this); Destroy(gameObject); return; }
            if (t < flight * 0.6f || Time.time < nextAsk || !field) return;

            if (Time.time - handsAt > 1f || hands == null) { hands = FindObjectsOfType<KeyPresser>(); handsAt = Time.time; }
            float reach = 0.14f * Mathf.Max(1f, PlayerSize.Current);
            foreach (var h in hands)
            {
                if (!h) continue;
                if ((h.transform.position - transform.position).sqrMagnitude > reach * reach) continue;
                nextAsk = Time.time + 1f; // ask once; try again in a second if nothing came back
                h.Buzz(0.3f, 0.04f);
                field.RequestCollect(this);
                break;
            }
        }

        /// Sold in the shop box: the ore field forgets it (the shop then destroys the object).
        public void ForgetSold()
        {
            if (field) field.ItemExpired(this);
        }

        // ------------------------------------------------------------------ "+1 Gold ore" text
        static Font font;

        internal static void Popup(Vector3 at, string text, OreKind kind)
        {
            var go = new GameObject("Ore pickup text");
            go.transform.position = at + Vector3.up * 0.25f;
            var tm = go.AddComponent<TextMesh>();
            if (!font)
            {
                try { font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
                if (!font) try { font = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { }
            }
            if (font) { tm.font = font; go.GetComponent<MeshRenderer>().sharedMaterial = font.material; }
            tm.text = text;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.characterSize = 0.012f * Mathf.Max(1f, PlayerSize.Current);
            tm.fontSize = 64;
            tm.color = kind == OreKind.Gold ? new Color(1f, 0.82f, 0.3f) : kind == OreKind.Silver ? new Color(0.88f, 0.92f, 1f) : new Color(0.75f, 0.75f, 0.78f);
            DepthText.Apply(tm);
            go.AddComponent<PopupMotion>();
        }

        class PopupMotion : MonoBehaviour
        {
            float t;
            TextMesh tm;
            void Awake() => tm = GetComponent<TextMesh>();
            void LateUpdate()
            {
                t += Time.deltaTime;
                transform.position += Vector3.up * 0.25f * Time.deltaTime;
                var cam = Camera.main;
                if (cam) transform.rotation = Quaternion.LookRotation(transform.position - cam.transform.position);
                if (tm) { var c = tm.color; c.a = Mathf.Clamp01(2f - t); tm.color = c; }
                if (t > 2f) Destroy(gameObject);
            }
        }
    }
}
