// Snowman Imprection - Be the Monster: the monster tube (pick which monster you play)
// Each MonoBehaviour lives in its own file named after it: Unity needs that to find the script in builds.
// A big glass containment tube in the lobby. The monster you have picked stands inside it on a lit pad,
// slowly turning and moving (the same rig the monster uses in a round, driven by a puppet head and hands).
// The panel in front shows its name, movement type, ability and description; press < and > with your
// mitten to switch monster. Whatever stands in the tube is your pick (saved for next time).
// Picking the monster you want is not the same as being the monster: the round picks WHO is the monster
// (weighted, see MonsterLottery), then that player plays the monster THEY picked. Adding a monster to the
// MonsterRoster adds it to the tube by itself.

using SnowmanImprection.Audio;
using UnityEngine;

namespace SnowmanImprection.BeTheMonster
{
    public class BtmMonsterSelector : MonoBehaviour
    {
        [Tooltip("Inside radius and height of the glass tube (metres).")]
        public float tubeRadius = 2.3f, tubeHeight = 5.2f;
        [Tooltip("How fast the monster turns (degrees a second).")]
        public float turnSpeed = 22f;

        TextMesh nameText, info, desc, count;
        PokeButton prev, next;
        Transform puppet, puppetHead, puppetLeft, puppetRight;
        MonsterAvatarView shown;
        Renderer padGlow;
        Light tubeLight;
        int showing = -1;
        float yaw;

        void Start()
        {
            var roster = MonsterRoster.Instance;
            float r = tubeRadius, h = tubeHeight;
            var glass = BtmUi.Fade(new Color(0.55f, 0.8f, 1f, 0.12f), 3000);
            var metal = BtmUi.Flat(new Color(0.12f, 0.13f, 0.15f));
            // base, cap, glass, ribs
            BtmUi.Shape(PrimitiveType.Cylinder, transform, "Base", new Vector3(0, 0.15f, 0), new Vector3(r * 2.25f, 0.15f, r * 2.25f), metal);
            padGlow = BtmUi.Shape(PrimitiveType.Cylinder, transform, "Pad Glow", new Vector3(0, 0.31f, 0), new Vector3(r * 1.7f, 0.01f, r * 1.7f), BtmUi.Flat(Color.red)).GetComponent<Renderer>();
            BtmUi.Shape(PrimitiveType.Cylinder, transform, "Cap", new Vector3(0, h + 0.25f, 0), new Vector3(r * 2.25f, 0.25f, r * 2.25f), metal);
            BtmUi.Shape(PrimitiveType.Cylinder, transform, "Glass", new Vector3(0, h * 0.5f + 0.3f, 0), new Vector3(r * 2f, h * 0.5f, r * 2f), glass);
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3f;
                BtmUi.Shape(PrimitiveType.Cube, transform, "Rib", new Vector3(Mathf.Sin(a) * r * 1.03f, h * 0.5f + 0.3f, Mathf.Cos(a) * r * 1.03f), new Vector3(0.08f, h, 0.08f), metal);
            }
            // a solid floor inside (the monster's legs stand on it) and solid glass (players can't walk in)
            var floor = new GameObject("Tube Floor");
            floor.transform.SetParent(transform, false);
            floor.transform.localPosition = new Vector3(0, 0.15f, 0);
            var fc = floor.AddComponent<BoxCollider>(); fc.size = new Vector3(r * 2f, 0.3f, r * 2f);
            var wall = floor.AddComponent<BoxCollider>(); wall.center = new Vector3(0, h * 0.5f, 0); wall.size = new Vector3(r * 1.9f, h, r * 1.9f);
            floor.layer = 0;
            tubeLight = new GameObject("Tube Light").AddComponent<Light>();
            tubeLight.transform.SetParent(transform, false);
            tubeLight.transform.localPosition = new Vector3(0, h - 0.2f, 0);
            tubeLight.transform.localRotation = Quaternion.Euler(90, 0, 0);
            tubeLight.type = LightType.Spot; tubeLight.spotAngle = 70f; tubeLight.range = h * 1.6f; tubeLight.intensity = 6f;

            // the panel in front (+Z)
            var panel = new GameObject("Panel").transform;
            panel.SetParent(transform, false);
            panel.localPosition = new Vector3(0, 0, r + 0.55f);
            BtmUi.Shape(PrimitiveType.Cube, panel, "Panel", new Vector3(0, 1.05f, -0.04f), new Vector3(3.4f, 1.7f, 0.06f), BtmUi.Flat(new Color(0.03f, 0.025f, 0.035f)));
            BtmUi.Shape(PrimitiveType.Cube, panel, "Stand", new Vector3(0, 0.1f, -0.1f), new Vector3(0.3f, 0.4f, 0.3f), metal);
            BtmUi.Text(panel, "Heading", "YOUR MONSTER", new Vector3(0, 2.05f, 0.01f), 0.11f, new Color(1f, 1f, 1f, 0.8f));
            nameText = BtmUi.Text(panel, "Name", "", new Vector3(0, 1.72f, 0.01f), 0.22f, Color.white);
            info = BtmUi.Text(panel, "Info", "", new Vector3(0, 1.42f, 0.01f), 0.06f, new Color(1f, 0.85f, 0.45f));
            desc = BtmUi.Text(panel, "Description", "", new Vector3(0, 1.25f, 0.01f), 0.045f, new Color(0.9f, 0.9f, 0.95f), TextAnchor.UpperCenter);
            count = BtmUi.Text(panel, "Count", "", new Vector3(0, 0.38f, 0.01f), 0.06f, new Color(1f, 1f, 1f, 0.6f));
            prev = PokeButton.Create(panel, "Prev", new Vector3(-1.1f, 0.42f, 0.01f), 0.8f, 0.34f, new Color(0.4f, 0.4f, 0.45f), "<", 0.2f);
            next = PokeButton.Create(panel, "Next", new Vector3(1.1f, 0.42f, 0.01f), 0.8f, 0.34f, new Color(0.4f, 0.4f, 0.45f), ">", 0.2f);
            prev.OnPress += () => Step(-1);
            next.OnPress += () => Step(1);

            // the puppet that moves the monster in the tube
            puppet = new GameObject("Puppet").transform;
            puppet.SetParent(transform, false);
            puppetHead = new GameObject("Puppet Head").transform; puppetHead.SetParent(puppet, false);
            puppetLeft = new GameObject("Puppet Left Hand").transform; puppetLeft.SetParent(puppet, false);
            puppetRight = new GameObject("Puppet Right Hand").transform; puppetRight.SetParent(puppet, false);
            if (roster && roster.Count > 0) Show(BtmPrefs.Monster, false);
        }

        void Step(int d)
        {
            var roster = MonsterRoster.Instance;
            if (!roster || roster.Count == 0) return;
            int i = ((showing + d) % roster.Count + roster.Count) % roster.Count;
            BtmPrefs.Monster = i;
            var me = BtmLocalPlayer.Instance; if (me) me.PrefsChanged();
            Show(i, true);
        }

        void Show(int i, bool roar)
        {
            var roster = MonsterRoster.Instance;
            var def = roster.Get(i);
            if (def == null) return;
            showing = i;
            if (shown) Destroy(shown.gameObject);
            shown = MonsterAvatarView.Create(def, 0, false, puppetHead, puppetLeft, puppetRight, () => 0.5f + 0.5f * Mathf.Sin(Time.time * 1.7f), () => 0.5f + 0.5f * Mathf.Sin(Time.time * 1.9f + 1f), true);
            nameText.text = def.displayName.ToUpperInvariant(); nameText.color = def.accent;
            string ability = def.ability == BtmAbility.FrostPatch ? "ABILITY: FROST PATCH" : def.ability == BtmAbility.WebShot ? "ABILITY: WEB SHOT" : "";
            info.text = MonsterRoster.MovementLabel(def.movement) + (ability != "" ? "    " + ability : "");
            desc.text = BtmUi.Wrap(def.description + (string.IsNullOrEmpty(def.abilityDescription) ? "" : "\n" + def.abilityDescription), 62);
            count.text = (i + 1) + " / " + roster.Count + "   SELECTED";
            padGlow.sharedMaterial = BtmUi.Flat(def.accent * 0.8f);
            tubeLight.color = Color.Lerp(def.accent, Color.white, 0.5f);
            if (roar) GameSounds.PlayAt(GameSounds.Get(def.roar), transform.position + Vector3.up * 2f, 0.4f, 2f, 15f);
        }

        void Update()
        {
            var roster = MonsterRoster.Instance;
            if (roster && roster.Count > 0 && BtmPrefs.Monster != showing) Show(BtmPrefs.Monster, false);
            if (!shown) return;
            // the puppet: stands in the middle, turns slowly, breathes, reaches out now and then
            float t = Time.time, size = Player.PlayerSize.Current;
            var def = shown.Definition;
            float eye = 1.6f * size * (def != null ? def.eyeHeightScale : 1f);
            yaw += turnSpeed * Time.deltaTime;
            var rot = Quaternion.Euler(0, yaw, 0);
            Vector3 c = transform.position + Vector3.up * 0.3f;
            float back = def != null && def.rig == MonsterRigKind.Spider ? 0.5f * size : 0f; // the spider's eyes are at its front
            puppetHead.SetPositionAndRotation(c + rot * new Vector3(0, 0, back) + Vector3.up * (eye * (0.97f + 0.02f * Mathf.Sin(t * 1.3f))), rot * Quaternion.Euler(8f * Mathf.Sin(t * 0.7f), 15f * Mathf.Sin(t * 0.5f), 0));
            float reach = Mathf.Max(0f, Mathf.Sin(t * 0.9f));
            Vector3 l = new Vector3(-0.45f, -0.55f + 0.35f * reach, 0.35f + 0.35f * reach) * size;
            Vector3 r = new Vector3(0.45f, -0.55f + 0.35f * Mathf.Max(0f, Mathf.Sin(t * 0.9f + 2f)), 0.35f + 0.35f * Mathf.Max(0f, Mathf.Sin(t * 0.9f + 2f))) * size;
            puppetLeft.SetPositionAndRotation(puppetHead.position + rot * l, rot * Quaternion.Euler(30f, 0, 0));
            puppetRight.SetPositionAndRotation(puppetHead.position + rot * r, rot * Quaternion.Euler(30f, 0, 0));
        }
    }
}
