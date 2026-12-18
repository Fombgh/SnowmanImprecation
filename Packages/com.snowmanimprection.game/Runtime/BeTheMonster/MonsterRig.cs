// Snowman Imprection - Be the Monster: the monster's body, driven by the player (no canned animations)
// Put on a copy of a monster model by MonsterAvatarView. Every frame it starts from the model's rest pose and
// poses it from the player's head and hands:
//   * the body stands on the ground under your head (or hangs under it while you're in the air) and turns
//     to where you look; the spine bends so the head reaches yours when you crouch or lean
//   * the head turns with your head
//   * each arm reaches for your real hand with two-bone IK (elbows out and back, like the rest pose), the
//     hand / pincer points where your controller points, and your grip closes the fingers / pincer
//   * Spider rigs (Broodpincer): eight legs plant their feet on the ground and step by themselves, in two
//     alternating groups, when the body moves away from them (raycasts, so they climb steps and slopes)
//   * tails, abdomens and palps sway, and a crown bone can spin
// On your own headset you ARE the monster, first person: the parts around your eyes (head, neck, chest, shoulders:
// MonsterDefinition.localCollapseBones) are folded away to a point below you, so only what you'd really see of
// your own body is drawn: your arms reaching out to your hands, and your body and legs when you look down.
// The arms also stretch a little so the monster's hands are always where your real hands are.
// Bone names come from the MonsterDefinition, so a new monster only needs its names filled in.

using System.Collections.Generic;
using UnityEngine;

namespace SnowmanImprection.BeTheMonster
{
    public class MonsterRig : MonoBehaviour
    {
        class Arm
        {
            public Transform upper, lower, end;
            public Vector3 poleModel;      // which way the elbow points, in model space (from the rest pose)
            public Vector3 endAimLocal;    // the hand's "pointing" direction in its own space
            public readonly List<Transform> grip = new();
            public readonly List<Quaternion> gripRest = new();
            public readonly List<Vector3> gripAxis = new(); // local curl axis
        }

        class Leg
        {
            public Transform upper, lower, foot;
            public Vector3 restFootModel;  // ankle position in model space at rest
            public float ankleHeight;      // ankle above the ground at rest (model units)
            public Vector3 poleModel;
            public Vector3 planted, from, to; // world
            public float t = 1f;           // step progress (1 = planted)
            public int group;
            public bool ready;
        }

        MonsterDefinition def;
        Transform model;
        readonly List<Transform> bones = new();
        readonly List<Quaternion> restRot = new();
        readonly List<Vector3> restPos = new();
        Transform eye, head, spine, hips;
        Arm left, right;
        readonly List<Leg> legs = new();
        readonly List<Transform> sway = new();
        readonly List<Quaternion> swayRest = new();
        Transform spin;
        Vector3 eyeModel, restFwdModel;
        float restEyeHeight = 1f, scale = 1f, yaw, legSpan = 1f;
        bool local, grounded;
        int groundMask;
        Vector3 lastRoot;
        public float Scale => scale;
        public float EyeHeightWorld => restEyeHeight * scale;
        public bool Grounded => grounded;
        public Transform Chest => spine ? spine : model;
        public Transform HandBone(bool l) => (l ? left : right)?.end;
        Transform collapse; // your own headset: the folded-away parts all sit on this (scale 0) point
        /// Wall crawl: the body lies flat against this surface (up = the surface's normal). Zero = normal standing.
        public Vector3 SurfaceUp;

        /// Sets the rig up on `modelRoot` (the model copy, with no animation components). local = your own headset.
        public void Setup(MonsterDefinition d, Transform modelRoot, bool isLocal)
        {
            def = d; model = modelRoot; local = isLocal;
            groundMask = ~((1 << 2) | (1 << Mathf.Max(0, LayerMask.NameToLayer("Player"))) | LayerBit("PlayerBody"));
            foreach (var t in model.GetComponentsInChildren<Transform>(true))
            {
                if (t == model) continue;
                bones.Add(t); restRot.Add(t.localRotation); restPos.Add(t.localPosition);
            }
            model.localPosition = Vector3.zero; model.localRotation = Quaternion.identity; model.localScale = Vector3.one;

            eye = Find(def.eyeBone); head = Find(def.headBone); spine = Find(def.spineBone); hips = Find(def.hipsBone);
            if (!eye) eye = head;
            Vector3 eyeW = eye ? eye.position : model.position + Vector3.up;
            eyeModel = model.InverseTransformPoint(eyeW);
            restEyeHeight = Mathf.Max(0.05f, eyeModel.y);
            Vector3 hipsModel = hips ? model.InverseTransformPoint(hips.position) : Vector3.zero;
            restFwdModel = Vector3.ProjectOnPlane(eyeModel - hipsModel, Vector3.up);
            if (restFwdModel.sqrMagnitude < 1e-4f) restFwdModel = Vector3.forward;
            restFwdModel.Normalize();

            left = MakeArm(def.upperArmL, def.foreArmL, def.handL, def.gripBonesL, true);
            right = MakeArm(def.upperArmR, def.foreArmR, def.handR, def.gripBonesR, false);

            if (def.rig == MonsterRigKind.Spider)
                for (int i = 1; i <= def.legCount; i++)
                    for (int s = 0; s < 2; s++)
                    {
                        string side = s == 0 ? "L" : "R";
                        var leg = new Leg
                        {
                            upper = Find(def.legUpper.Replace("{i}", i.ToString()).Replace("{s}", side)),
                            lower = Find(def.legLower.Replace("{i}", i.ToString()).Replace("{s}", side)),
                            foot = Find(def.legFoot.Replace("{i}", i.ToString()).Replace("{s}", side)),
                            group = (i + s) % 2,
                        };
                        if (!leg.upper || !leg.lower || !leg.foot) continue;
                        leg.restFootModel = model.InverseTransformPoint(leg.foot.position);
                        leg.ankleHeight = Mathf.Max(0f, leg.restFootModel.y);
                        Vector3 a = model.InverseTransformPoint(leg.upper.position), k = model.InverseTransformPoint(leg.lower.position);
                        leg.poleModel = PoleFrom(a, k, leg.restFootModel);
                        legSpan = Mathf.Max(legSpan, new Vector2(leg.restFootModel.x, leg.restFootModel.z).magnitude);
                        legs.Add(leg);
                    }

            foreach (var n in Split(def.swayBones)) foreach (var t in FindAll(n)) { sway.Add(t); swayRest.Add(t.localRotation); }
            spin = Find(def.spinBone);
            lastRoot = transform.position;
            if (local) SetupFirstPerson();
        }

        /// Your own headset: every skinned mesh that uses a "collapse" bone gets its own bone list where those bones
        /// are swapped for one scale-0 point below your eyes. Only the mesh is changed, not the skeleton, so the arms
        /// (children of the chest) still move normally. Whole meshes named in localHideMeshes (eyes, skull) are hidden.
        void SetupFirstPerson()
        {
            collapse = new GameObject("First Person Fold Point").transform;
            collapse.SetParent(model, false);
            collapse.localScale = Vector3.zero;
            var fold = new HashSet<Transform>();
            foreach (var n in Split(def.localCollapseBones)) foreach (var t in FindAll(n)) fold.Add(t);
            if (head) fold.Add(head);
            // never fold the arms (or anything under them)
            foreach (var a in new[] { left, right })
                if (a != null) foreach (var t in a.upper.GetComponentsInChildren<Transform>(true)) fold.Remove(t);
            foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                bool hideMesh = false;
                foreach (var n in Split(def.localHideMeshes)) if (smr.name.Contains(n)) hideMesh = true;
                if (hideMesh) { smr.enabled = false; continue; }
                var b = smr.bones;
                bool changed = false;
                for (int i = 0; i < b.Length; i++) if (b[i] && fold.Contains(b[i])) { b[i] = collapse; changed = true; }
                if (changed) { smr.bones = b; smr.updateWhenOffscreen = true; }
                smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; // no own-body shadow popping
            }
        }

        static int LayerBit(string n) { int l = LayerMask.NameToLayer(n); return l >= 0 ? 1 << l : 0; }

        Arm MakeArm(string u, string l, string e, string grips, bool isLeft)
        {
            var a = new Arm { upper = Find(u), lower = Find(l), end = Find(e) };
            if (!a.upper || !a.lower || !a.end) return null;
            Vector3 s = model.InverseTransformPoint(a.upper.position), m = model.InverseTransformPoint(a.lower.position), h = model.InverseTransformPoint(a.end.position);
            a.poleModel = PoleFrom(s, m, h);
            // the hand points from the wrist to the middle of its children (fingers / pincer tip), else along the forearm
            Vector3 tip = Vector3.zero; int n = 0;
            foreach (Transform c in a.end) { tip += c.position; n++; }
            Vector3 aim = n > 0 ? tip / n - a.end.position : a.end.position - a.lower.position;
            if (aim.sqrMagnitude < 1e-8f) aim = a.end.position - a.lower.position;
            a.endAimLocal = Quaternion.Inverse(a.end.rotation) * aim.normalized;
            // grip bones close towards the body's middle
            Vector3 inward = model.TransformDirection(isLeft ? Vector3.right : Vector3.left);
            if (Vector3.Dot(inward, model.position - a.end.position) < 0f) inward = -inward;
            foreach (var name in Split(grips))
                foreach (var t in FindAll(name))
                {
                    if (!t.IsChildOf(a.end)) continue;
                    Vector3 d = t.childCount > 0 ? t.GetChild(0).position - t.position : t.position - t.parent.position;
                    Vector3 axisW = Vector3.Cross(d, inward);
                    if (axisW.sqrMagnitude < 1e-8f) axisW = model.TransformDirection(Vector3.right);
                    a.grip.Add(t); a.gripRest.Add(t.localRotation);
                    a.gripAxis.Add(Quaternion.Inverse(t.rotation) * axisW.normalized);
                }
            return a;
        }

        /// Direction from the shoulder-hand line to the elbow (the bend direction), in model space.
        static Vector3 PoleFrom(Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 line = c - a;
            Vector3 p = b - (a + Vector3.Project(b - a, line));
            return p.sqrMagnitude > 1e-6f ? p.normalized : Vector3.up;
        }

        /// Poses the model. Called every frame (LateUpdate) by MonsterAvatarView.
        public void Drive(Vector3 headPos, Quaternion headRot, Transform leftHand, Transform rightHand,
            float leftGrip, float rightGrip, float size, float dt, float attack)
        {
            if (!model) return;
            for (int i = 0; i < bones.Count; i++) { var b = bones[i]; if (!b) continue; b.localRotation = restRot[i]; b.localPosition = restPos[i]; }

            float eyeH = 1.6f * size * (def.eyeHeightScale > 0f ? def.eyeHeightScale : 1f);
            scale = eyeH / restEyeHeight;
            model.localScale = Vector3.one * scale;

            // ---- facing: where you look (the body turns a little slower than the head)
            Vector3 look = Vector3.ProjectOnPlane(headRot * Vector3.forward, Vector3.up);
            if (look.sqrMagnitude < 1e-4f) look = Vector3.ProjectOnPlane(headRot * Vector3.up, Vector3.up) * -1f;
            if (look.sqrMagnitude > 1e-6f)
            {
                float want = Quaternion.LookRotation(look).eulerAngles.y;
                float rate = def.rig == MonsterRigKind.Spider ? 4f : 7f;
                yaw = Mathf.LerpAngle(yaw, want, 1f - Mathf.Exp(-rate * dt));
                float diff = Mathf.DeltaAngle(yaw, want);
                if (Mathf.Abs(diff) > 70f) yaw += diff - Mathf.Sign(diff) * 70f;
            }
            Quaternion bodyRot = Quaternion.Euler(0, yaw, 0);
            Quaternion modelRot = bodyRot * Quaternion.FromToRotation(restFwdModel, Vector3.forward);
            if (SurfaceUp.sqrMagnitude > 0.5f && Vector3.Angle(SurfaceUp, Vector3.up) > 20f)
            {   // wall crawl: lie flat on the wall, belly to it, facing where you look along it
                Vector3 n = SurfaceUp.normalized;
                Vector3 f = Vector3.ProjectOnPlane(headRot * Vector3.forward, n);
                if (f.sqrMagnitude < 1e-4f) f = Vector3.ProjectOnPlane(Vector3.up, n);
                Quaternion surf = Quaternion.LookRotation(f.normalized, n);
                modelRot = surf * Quaternion.FromToRotation(restFwdModel, Vector3.forward);
                scale = eyeH / restEyeHeight;
                model.localScale = Vector3.one * scale;
                Vector3 rootW = headPos - modelRot * (eyeModel * scale) + n * (restEyeHeight * scale * 0.55f);
                grounded = true;
                transform.SetPositionAndRotation(rootW, Quaternion.identity);
                model.SetPositionAndRotation(rootW, modelRot);
                DriveArm(left, leftHand, leftGrip, modelRot);
                DriveArm(right, rightHand, rightGrip, modelRot);
                Vector3 mv = rootW - lastRoot; lastRoot = rootW;
                DriveLegsOn(modelRot, n, size, dt, mv);
                if (local && collapse) collapse.position = headPos - n * eyeH * 0.4f;
                return;
            }

            // ---- stand on the ground under the eye (or hang under the head in the air)
            Vector3 eyeOffset = modelRot * (eyeModel * scale);
            Vector3 rootXZ = headPos - new Vector3(eyeOffset.x, 0f, eyeOffset.z);
            float ground = float.NegativeInfinity;
            if (Physics.Raycast(new Vector3(headPos.x, headPos.y + 0.2f * size, headPos.z), Vector3.down, out var hit, eyeH * 1.6f, groundMask, QueryTriggerInteraction.Ignore))
                ground = hit.point.y;
            float rootY = headPos.y - eyeH;
            grounded = ground > float.NegativeInfinity && rootY <= ground + 0.25f * size;
            if (grounded) rootY = ground; // crouching: the feet stay down, the spine bends instead
            Vector3 root = new Vector3(rootXZ.x, rootY, rootXZ.z);
            transform.SetPositionAndRotation(root, Quaternion.identity);
            model.SetPositionAndRotation(root, modelRot);

            // ---- spine bends so the eye reaches your head (crouch, lean)
            if (spine && eye)
            {
                Vector3 from = eye.position - spine.position, to = headPos - spine.position;
                var bend = Quaternion.FromToRotation(from, to);
                bend.ToAngleAxis(out float ang, out var axis);
                if (ang > 180f) ang -= 360f;
                spine.rotation = Quaternion.AngleAxis(Mathf.Clamp(ang, -55f, 55f), axis) * spine.rotation;
            }
            // ---- head turns with yours
            if (head)
            {
                var rel = headRot * Quaternion.Inverse(bodyRot);
                rel.ToAngleAxis(out float ang, out var axis);
                if (ang > 180f) ang -= 360f;
                head.rotation = Quaternion.AngleAxis(Mathf.Clamp(ang, -75f, 75f), axis) * head.rotation;
            }

            // ---- arms reach for your hands
            DriveArm(left, leftHand, leftGrip, modelRot);
            DriveArm(right, rightHand, rightGrip, modelRot);

            // ---- legs
            Vector3 moved = root - lastRoot; lastRoot = root;
            if (moved.sqrMagnitude > 25f * size * size) foreach (var l in legs) l.ready = false; // teleported
            DriveLegs(modelRot, size, dt, moved);

            // ---- life: sway, spin, breathing
            float tt = Time.time;
            for (int i = 0; i < sway.Count; i++)
            {
                var t = sway[i]; if (!t) continue;
                float a = Mathf.Sin(tt * (1.3f + i * 0.37f) + i) * (6f + attack * 14f);
                t.localRotation = swayRest[i] * Quaternion.Euler(a * 0.6f, a, a * 0.3f);
            }
            if (spin) spin.localRotation = spin.localRotation * Quaternion.Euler(0f, tt * 40f % 360f, 0f);

            // ---- your own view: no head, neck or chest in your eyes (they fold to a point below you)
            if (local)
            {
                if (collapse) collapse.position = headPos - Vector3.up * eyeH * 0.55f - (bodyRot * Vector3.forward) * 0.15f * size;
                foreach (var n in Split(def.hideLocally)) foreach (var t in FindAll(n)) t.localScale = Vector3.zero;
            }
        }

        void DriveArm(Arm a, Transform target, float grip, Quaternion modelRot)
        {
            if (a == null || !target) return;
            Vector3 pole = modelRot * a.poleModel;
            if (local)
            {   // your hand is further than the arm reaches: the shoulder slides out towards it (a little stretch)
                float reach = ((a.lower.position - a.upper.position).magnitude + (a.end.position - a.lower.position).magnitude) * 0.98f;
                Vector3 to = target.position - a.upper.position;
                float extra = to.magnitude - reach;
                if (extra > 0f) a.upper.position += to.normalized * Mathf.Min(extra, reach * 0.6f);
            }
            TwoBone(a.upper, a.lower, a.end, target.position, pole);
            // the hand points where the controller points
            Vector3 aim = a.end.rotation * a.endAimLocal;
            Vector3 want = target.forward;
            a.end.rotation = Quaternion.FromToRotation(aim, want) * a.end.rotation;
            float g = Mathf.Clamp01(grip);
            for (int i = 0; i < a.grip.Count; i++)
                if (a.grip[i]) a.grip[i].localRotation = a.gripRest[i] * Quaternion.AngleAxis(g * 55f, a.gripAxis[i]);
        }

        /// Two-bone IK: turns `upper` and `lower` so `end` reaches `target`, bending towards `pole`.
        static void TwoBone(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 pole)
        {
            Vector3 a = upper.position, b = lower.position, c = end.position;
            float lab = (b - a).magnitude, lbc = (c - b).magnitude;
            if (lab < 1e-5f || lbc < 1e-5f) return;
            Vector3 toT = target - a;
            float dist = Mathf.Clamp(toT.magnitude, Mathf.Abs(lab - lbc) + 1e-3f, lab + lbc - 1e-3f);
            Vector3 dir = toT.sqrMagnitude > 1e-8f ? toT.normalized : (c - a).normalized;
            Vector3 pn = Vector3.ProjectOnPlane(pole, dir);
            if (pn.sqrMagnitude < 1e-6f) pn = Vector3.ProjectOnPlane(b - a, dir);
            if (pn.sqrMagnitude < 1e-6f) pn = Vector3.ProjectOnPlane(Vector3.up, dir);
            pn.Normalize();
            float cosA = Mathf.Clamp((lab * lab + dist * dist - lbc * lbc) / (2f * lab * dist), -1f, 1f);
            float sinA = Mathf.Sqrt(1f - cosA * cosA);
            Vector3 elbow = a + dir * (lab * cosA) + pn * (lab * sinA);
            upper.rotation = Quaternion.FromToRotation(b - a, elbow - a) * upper.rotation;
            Vector3 end2 = a + dir * dist;
            lower.rotation = Quaternion.FromToRotation(end.position - lower.position, end2 - lower.position) * lower.rotation;
        }

        void DriveLegs(Quaternion modelRot, float size, float dt, Vector3 moved)
        {
            if (legs.Count == 0) return;
            float stepLen = legSpan * scale * 0.42f;
            float speed = moved.magnitude / Mathf.Max(dt, 1e-4f);
            float stepTime = Mathf.Clamp(0.22f - speed * 0.01f / Mathf.Max(0.1f, size), 0.09f, 0.22f);
            Vector3 lead = Vector3.ProjectOnPlane(moved, Vector3.up) / Mathf.Max(dt, 1e-4f) * stepTime * 0.8f;
            bool stepping0 = false, stepping1 = false;
            foreach (var l in legs) if (l.t < 1f) { if (l.group == 0) stepping0 = true; else stepping1 = true; }
            foreach (var l in legs)
            {
                Vector3 home = model.position + modelRot * new Vector3(l.restFootModel.x, 0f, l.restFootModel.z) * scale;
                Vector3 ground = home;
                RaycastHit h = default;
                bool onGround = grounded && Physics.Raycast(home + lead + Vector3.up * 1.5f * EyeHeightWorld * 0.5f, Vector3.down, out h, EyeHeightWorld * 1.6f, groundMask, QueryTriggerInteraction.Ignore);
                if (onGround) ground = h.point;
                if (!grounded || !onGround)
                {   // in the air: legs tuck under the body
                    l.planted = model.position + modelRot * l.restFootModel * scale - Vector3.up * l.ankleHeight * scale * 0.4f;
                    l.t = 1f; l.ready = false;
                    TwoBone(l.upper, l.lower, l.foot, l.planted, modelRot * l.poleModel);
                    continue;
                }
                if (!l.ready) { l.planted = ground; l.t = 1f; l.ready = true; }
                bool groupBusy = l.group == 0 ? stepping1 : stepping0;
                if (l.t >= 1f && !groupBusy && (Vector3.Distance(l.planted, ground) > stepLen || Mathf.Abs(l.planted.y - ground.y) > stepLen))
                {
                    l.from = l.planted; l.to = ground; l.t = 0f;
                    if (l.group == 0) stepping0 = true; else stepping1 = true;
                }
                Vector3 foot = l.planted;
                if (l.t < 1f)
                {
                    l.t = Mathf.Min(1f, l.t + dt / stepTime);
                    float s = l.t * l.t * (3f - 2f * l.t);
                    foot = Vector3.Lerp(l.from, l.to, s) + Vector3.up * Mathf.Sin(l.t * Mathf.PI) * stepLen * 0.45f;
                    if (l.t >= 1f) { l.planted = l.to; foot = l.to; Stepped(l.to, size); }
                }
                TwoBone(l.upper, l.lower, l.foot, foot + Vector3.up * l.ankleHeight * scale, modelRot * l.poleModel);
            }
        }

        /// Wall crawl: the same stepping, but the feet plant on the wall (raycasts along -normal).
        void DriveLegsOn(Quaternion modelRot, Vector3 n, float size, float dt, Vector3 moved)
        {
            if (legs.Count == 0) return;
            float stepLen = legSpan * scale * 0.42f;
            const float stepTime = 0.12f;
            bool stepping0 = false, stepping1 = false;
            foreach (var l in legs) if (l.t < 1f) { if (l.group == 0) stepping0 = true; else stepping1 = true; }
            foreach (var l in legs)
            {
                Vector3 home = model.position + modelRot * new Vector3(l.restFootModel.x, 0f, l.restFootModel.z) * scale;
                Vector3 ground = home;
                if (Physics.Raycast(home + n * EyeHeightWorld * 0.6f, -n, out var h, EyeHeightWorld * 1.4f, groundMask, QueryTriggerInteraction.Ignore)) ground = h.point;
                if (!l.ready) { l.planted = ground; l.t = 1f; l.ready = true; }
                bool groupBusy = l.group == 0 ? stepping1 : stepping0;
                if (l.t >= 1f && !groupBusy && Vector3.Distance(l.planted, ground) > stepLen)
                {
                    l.from = l.planted; l.to = ground; l.t = 0f;
                    if (l.group == 0) stepping0 = true; else stepping1 = true;
                }
                Vector3 foot = l.planted;
                if (l.t < 1f)
                {
                    l.t = Mathf.Min(1f, l.t + dt / stepTime);
                    float s = l.t * l.t * (3f - 2f * l.t);
                    foot = Vector3.Lerp(l.from, l.to, s) + n * Mathf.Sin(l.t * Mathf.PI) * stepLen * 0.45f;
                    if (l.t >= 1f) { l.planted = l.to; foot = l.to; Stepped(l.to, size); }
                }
                TwoBone(l.upper, l.lower, l.foot, foot + n * l.ankleHeight * scale, modelRot * l.poleModel);
            }
        }

        public event System.Action<Vector3> OnFootstep;
        float lastStepSound;
        void Stepped(Vector3 at, float size)
        {
            if (Time.time - lastStepSound < 0.07f) return;
            lastStepSound = Time.time;
            OnFootstep?.Invoke(at);
        }

        Transform Find(string n)
        {
            if (string.IsNullOrEmpty(n)) return null;
            foreach (var b in bones) if (b && b.name == n && !b.GetComponent<Renderer>()) return b;
            return null;
        }

        IEnumerable<Transform> FindAll(string part)
        {
            if (string.IsNullOrEmpty(part)) yield break;
            foreach (var b in bones) if (b && b.name.Contains(part) && !b.GetComponent<Renderer>()) yield return b;
        }

        static string[] Split(string s) => string.IsNullOrEmpty(s) ? System.Array.Empty<string>() : s.Split(new[] { ',', ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
    }
}
