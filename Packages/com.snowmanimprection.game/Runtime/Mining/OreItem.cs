// Snowman Imprection - a piece of ore dropped by a broken ore rock
// Pops out of the rock and lands on the floor below it (every headset works out the same spot) and slowly turns
// so it catches the light. Then it is a normal item: touch it with a mitten and press grip once to pick it up,
// press again to drop or throw it (Grabbable). Whoever holds it streams where it is (OreField events), so
// everyone sees it in that player's hand, and where it lands after it's dropped; nobody else can take it while
// it's held or flying. It disappears OreField.itemLifetime after it was last let go of (never while held).
// For the shop: OreItem.All, item.Kind, item.Collect(toInventory) removes it for everyone (and, if asked,
// adds it to this player's OreInventory).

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
        /// True while someone (here or on another headset) holds it, or it is flying after a throw.
        public bool InUse => (grab && grab.IsHeld) || remote || streaming;

        static readonly List<OreItem> all = new();
        public static IReadOnlyList<OreItem> All => all;

        OreField field;
        Grabbable grab;
        Rigidbody rb;
        Vector3 from, to; float flight, t, dieAt, lifetime;
        float spin;
        bool landed, everGrabbed;
        // another headset holds it / threw it: follow its stream
        bool remote; float lastNet; Vector3 netPos; Quaternion netRot = Quaternion.identity;
        // we hold it or threw it: send where it is
        bool streaming; float nextSend, restTimer, streamUntil;

        const float SendEvery = 0.1f;

        internal static OreItem Create(OreField field, uint id, OreKind kind, GameObject model, float scale,
                                       Vector3 center, Vector3 outward, System.Random rand, float lifetime)
        {
            GameObject go;
            if (model) go = Instantiate(model);
            else
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.transform.localScale = Vector3.one * 0.08f;
            }
            foreach (var c in go.GetComponentsInChildren<Collider>()) DestroyImmediate(c);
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
            it.lifetime = lifetime;
            it.dieAt = Time.time + lifetime;
            it.MakeGrabbable();
            return it;
        }

        void OnEnable() => all.Add(this);
        void OnDisable() => all.Remove(this);

        // a box around the model, a resting (kinematic) body and a Grabbable that waits until it has landed
        void MakeGrabbable()
        {
            var rot = transform.rotation;
            transform.rotation = Quaternion.identity;
            var rends = GetComponentsInChildren<Renderer>();
            Bounds b = new Bounds(transform.position, Vector3.one * 0.06f);
            if (rends.Length > 0) { b = rends[0].bounds; foreach (var r in rends) b.Encapsulate(r.bounds); }
            var box = gameObject.AddComponent<BoxCollider>();
            Vector3 ls = transform.lossyScale;
            box.center = transform.InverseTransformPoint(b.center);
            box.size = new Vector3(b.size.x / Mathf.Max(ls.x, 1e-4f), b.size.y / Mathf.Max(ls.y, 1e-4f), b.size.z / Mathf.Max(ls.z, 1e-4f));
            transform.rotation = rot;
            // Ignore Raycast: arm locomotion can't climb on a pebble and fling you
            foreach (var tr in GetComponentsInChildren<Transform>(true)) tr.gameObject.layer = 2;

            rb = gameObject.AddComponent<Rigidbody>();
            rb.mass = 0.4f; rb.drag = 0.2f; rb.angularDrag = 0.5f;
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            grab = gameObject.AddComponent<Grabbable>();
            grab.holdRotation = Vector3.zero;
            grab.grabRadius = 0.15f;
            grab.Locked = true; // not while it's popping out of the rock
            grab.OnGrabbed += _ => LocalGrabbed();
            grab.OnReleased += _ => LocalReleased();
        }

        void Update()
        {
            if (!landed)
            {
                t += Time.deltaTime;
                float k = Mathf.Clamp01(t / flight);
                Vector3 p = Vector3.Lerp(from, to, k);
                p.y += Mathf.Sin(k * Mathf.PI) * 0.35f;
                transform.position = p;
                if (k >= 1f) { landed = true; if (!remote) grab.Locked = false; }
            }
            if (!everGrabbed && !remote) transform.Rotate(0f, spin * Time.deltaTime, 0f, Space.World);

            if (remote)
            {
                float k = 1f - Mathf.Exp(-18f * Time.deltaTime);
                transform.SetPositionAndRotation(Vector3.Lerp(transform.position, netPos, k), Quaternion.Slerp(transform.rotation, netRot, k));
                // the holder left or went quiet: leave it where it is so it can be picked up again
                if (Time.time - lastNet > 8f) RemoteRest(netPos, netRot);
            }

            if (streaming) Stream();

            if (!InUse && Time.time > dieAt)
            {
                if (field) field.ItemExpired(this);
                Destroy(gameObject);
            }
        }

        // ------------------------------------------------------------------ holding it here
        void LocalGrabbed()
        {
            everGrabbed = true; remote = false;
            streaming = true; streamUntil = float.MaxValue; nextSend = 0f;
            if (field) field.SendItemGrab(this);
        }

        void LocalReleased()
        {
            // keep telling everyone where it is until it lands and stops
            streamUntil = Time.time + 6f; restTimer = 0f;
            dieAt = Time.time + lifetime;
        }

        void Stream()
        {
            bool held = grab && grab.IsHeld;
            if (!held)
            {
                if (rb && rb.velocity.sqrMagnitude < 0.0025f && rb.angularVelocity.sqrMagnitude < 0.01f) restTimer += Time.deltaTime;
                else restTimer = 0f;
                if (restTimer > 0.4f || Time.time > streamUntil)
                {
                    // landed: rest here (same spot on every headset)
                    streaming = false;
                    if (rb) { rb.velocity = Vector3.zero; rb.angularVelocity = Vector3.zero; rb.isKinematic = true; }
                    if (field) field.SendItemRest(this, transform.position, transform.rotation);
                    return;
                }
            }
            if (Time.time < nextSend) return;
            nextSend = Time.time + SendEvery;
            if (field) field.SendItemPose(this, transform.position, transform.rotation);
        }

        // ------------------------------------------------------------------ another headset has it (OreField events)
        internal void RemoteGrabbed(bool theyWin)
        {
            everGrabbed = true;
            if (grab && grab.IsHeld)
            {
                if (!theyWin) return; // both grabbed at once: the lower player id keeps it
                grab.Release();
            }
            streaming = false;
            remote = true; lastNet = Time.time; netPos = transform.position; netRot = transform.rotation;
            landed = true;
            if (grab) grab.Locked = true;
            if (rb) { rb.isKinematic = true; }
        }

        internal void RemotePose(Vector3 p, Quaternion r)
        {
            if (!remote) return;
            netPos = p; netRot = r; lastNet = Time.time;
        }

        internal void RemoteRest(Vector3 p, Quaternion r)
        {
            remote = false; streaming = false; landed = true; everGrabbed = true;
            if (grab && grab.IsHeld) return;
            transform.SetPositionAndRotation(p, r);
            if (rb) { rb.isKinematic = true; rb.position = p; rb.rotation = r; }
            if (grab) grab.Locked = false;
            dieAt = Time.time + lifetime;
        }

        /// Removes it from the world for everyone (e.g. sold in the shop). toInventory = also add it to this
        /// player's OreInventory and show "+1 Iron ore".
        public void Collect(bool toInventory = true)
        {
            if (field) field.RequestCollect(this, toInventory);
        }

        /// Sold in the shop box: the ore field forgets it (the shop then destroys the object).
        public void ForgetSold()
        {
            // ore pieces aren't NetItems, so remove it on every headset through the ore field
            Collect(false);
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
            tm.color = kind == OreKind.Gold ? new Color(1f, 0.82f, 0.3f) : kind == OreKind.Iron ? new Color(0.85f, 0.62f, 0.48f) : new Color(0.75f, 0.75f, 0.78f);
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
