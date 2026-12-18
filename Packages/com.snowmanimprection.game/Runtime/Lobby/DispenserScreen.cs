// Snowman Imprection - the dispenser's own screen
// A screen on a post right next to the shop box (the dispenser), so you don't have to scroll the lobby
// computer down to its SHOP tab to get a pickaxe. Poke the buttons with a mitten:
//   <  and  >   pick the item (name, price and what it does are on the screen)
//   DISPENSE    the box makes it and opens its door (same as buying on the computer)
// The computer's SHOP tab still works too. Build Game Scene puts the post next to the box; the screen,
// text and buttons are made here when the game starts. Its front is local -Z (turn -Z towards the players).

using UnityEngine;

namespace SnowmanImprection.Lobby
{
    public class DispenserScreen : MonoBehaviour
    {
        [Tooltip("The shop box it sells from. Found in the scene when empty.")]
        public ShopBox box;
        [Tooltip("Unlit material for the screen and buttons (the lobby computer's). Made when empty.")]
        public Material screenMaterial;
        [Tooltip("Material for the post and the housing (the shop box's steel). Made when empty.")]
        public Material bodyMaterial;
        public Font font;

        [Header("Size (metres)")]
        public float postHeight = 1.25f;
        public Vector2 housing = new Vector2(1.45f, 1.55f);
        [Tooltip("The screen leans back this much (degrees) so you look straight at it.")]
        public float tilt = 14f;

        [Header("Colours")]
        public Color screenColor = new Color(0.015f, 0.03f, 0.035f);
        public Color text = new Color(0.82f, 1f, 0.86f);
        public Color accent = new Color(0.25f, 1f, 0.45f);
        public Color warn = new Color(1f, 0.55f, 0.15f);
        public Color buttonColor = new Color(0.12f, 0.16f, 0.18f);
        public Color buyColor = new Color(0.1f, 0.55f, 0.22f);

        int selected;
        TextMesh title, itemName, price, desc, status, page;
        Renderer buyCap;
        string toast; float toastUntil; bool toastWarn;
        MaterialPropertyBlock mpb;
        bool built;
        const int FontSize = 64;

        void Start()
        {
            if (!box) box = ShopBox.Instance ? ShopBox.Instance : FindObjectOfType<ShopBox>();
            if (!font) { var os = FindObjectOfType<SnowmanOS>(); if (os) { font = os.font; if (!screenMaterial) screenMaterial = os.uiMaterial; } }
            if (!screenMaterial) screenMaterial = SnowmanOS.UnlitMaterial();
            if (!bodyMaterial) bodyMaterial = screenMaterial;
            Build();
        }

        // ------------------------------------------------------------------ building
        void Build()
        {
            if (built) return;
            built = true;
            mpb = new MaterialPropertyBlock();

            // post and base plate (solid, so you can lean on it)
            Block("Base", new Vector3(0, 0.03f, 0), new Vector3(0.7f, 0.06f, 0.5f), bodyMaterial, true);
            Block("Post", new Vector3(0, postHeight * 0.5f, -0.05f), new Vector3(0.16f, postHeight, 0.16f), bodyMaterial, true);

            // the leaning housing: everything below is in its space, -Z towards the player
            var head = new GameObject("Housing").transform;
            head.SetParent(transform, false);
            head.localPosition = new Vector3(0, postHeight + housing.y * 0.5f - 0.1f, 0);
            head.localRotation = Quaternion.Euler(tilt, 0, 0);
            var shell = Block("Shell", Vector3.zero, new Vector3(housing.x, housing.y, 0.14f), bodyMaterial, true, head);
            shell.transform.localPosition = new Vector3(0, 0, 0.07f);

            float sw = housing.x - 0.14f, sh = housing.y * 0.62f;
            float sy = housing.y * 0.5f - 0.07f - sh * 0.5f;
            Quad(head, "Screen", new Vector3(0, sy, -0.002f), new Vector2(sw, sh), screenColor);
            Quad(head, "ScreenFrameGlow", new Vector3(0, sy + sh * 0.5f - 0.015f, -0.003f), new Vector2(sw, 0.012f), accent * 0.6f);

            float top = sy + sh * 0.5f;
            title = Label(head, "DISPENSER", new Vector3(0, top - 0.07f, -0.004f), 0.075f, accent);
            itemName = Label(head, "", new Vector3(0, top - 0.24f, -0.004f), 0.12f, text);
            price = Label(head, "", new Vector3(0, top - 0.38f, -0.004f), 0.075f, accent);
            desc = Label(head, "", new Vector3(0, top - 0.5f, -0.004f), 0.055f, text * 0.8f);
            status = Label(head, "", new Vector3(0, top - 0.62f, -0.004f), 0.06f, warn);
            page = Label(head, "", new Vector3(sw * 0.5f - 0.06f, top - 0.07f, -0.004f), 0.05f, text * 0.6f, TextAnchor.MiddleRight);

            // buttons along the bottom
            float by = -housing.y * 0.5f + 0.24f;
            MakeButton(head, "Button_Prev", new Vector3(-0.5f, by, 0), new Vector2(0.3f, 0.3f), buttonColor, "<", DispenserButton.Kind.Previous);
            buyCap = MakeButton(head, "Button_Dispense", new Vector3(0, by, 0), new Vector2(0.56f, 0.3f), buyColor, "DISPENSE", DispenserButton.Kind.Dispense);
            MakeButton(head, "Button_Next", new Vector3(0.5f, by, 0), new Vector2(0.3f, 0.3f), buttonColor, ">", DispenserButton.Kind.Next);
            Refresh();
        }

        GameObject Block(string n, Vector3 pos, Vector3 size, Material m, bool solid, Transform parent = null)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = n;
            go.transform.SetParent(parent ? parent : transform, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = m;
            if (!solid) Destroy(go.GetComponent<Collider>());
            return go;
        }

        Renderer Quad(Transform parent, string n, Vector3 pos, Vector2 size, Color c)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = n;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = new Vector3(size.x, size.y, 1);
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = screenMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            SetColor(r, c);
            return r;
        }

        TextMesh Label(Transform parent, string s, Vector3 pos, float height, Color c, TextAnchor anchor = TextAnchor.MiddleCenter)
        {
            var go = new GameObject("Text");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var t = go.AddComponent<TextMesh>();
            if (font) t.font = font;
            t.fontSize = FontSize;
            t.characterSize = height * 10f / FontSize;
            t.anchor = anchor;
            t.alignment = anchor == TextAnchor.MiddleRight ? TextAlignment.Right : TextAlignment.Center;
            t.color = c;
            t.text = s;
            var mr = go.GetComponent<MeshRenderer>();
            if (t.font) mr.sharedMaterial = t.font.material;
            DepthText.Apply(t);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return t;
        }

        Renderer MakeButton(Transform parent, string n, Vector3 pos, Vector2 size, Color c, string label, DispenserButton.Kind kind)
        {
            var root = new GameObject(n).transform;
            root.SetParent(parent, false);
            root.localPosition = pos;
            Quad(root, "Backing", new Vector3(0, 0, -0.001f), size + Vector2.one * 0.03f, new Color(0.02f, 0.02f, 0.025f));
            var capGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            capGo.name = "Cap";
            Destroy(capGo.GetComponent<Collider>());
            capGo.transform.SetParent(root, false);
            capGo.transform.localPosition = new Vector3(0, 0, -0.03f);
            capGo.transform.localScale = new Vector3(size.x, size.y, 0.05f);
            var cap = capGo.GetComponent<Renderer>();
            cap.sharedMaterial = screenMaterial;
            SetColor(cap, c);
            Label(root, label, new Vector3(0, 0, -0.058f), label.Length > 1 ? size.y * 0.32f : size.y * 0.6f, Color.white);

            var trigger = root.gameObject.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.center = new Vector3(0, 0, -0.07f);
            trigger.size = new Vector3(size.x, size.y, 0.12f);
            root.gameObject.layer = 2; // Ignore Raycast: hands poke it instead of climbing on it
            var b = root.gameObject.AddComponent<DispenserButton>();
            b.screen = this; b.kind = kind; b.cap = capGo.transform;
            return cap;
        }

        void SetColor(Renderer r, Color c)
        {
            if (!r) return;
            mpb ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(mpb);
            mpb.SetColor("_BaseColor", c);
            mpb.SetColor("_Color", c);
            r.SetPropertyBlock(mpb);
        }

        // ------------------------------------------------------------------ using it
        public void Press(DispenserButton.Kind kind)
        {
            int n = box && box.items != null ? box.items.Length : 0;
            if (n == 0) { Toast("NOTHING TO DISPENSE", true); return; }
            switch (kind)
            {
                case DispenserButton.Kind.Previous: selected = (selected + n - 1) % n; break;
                case DispenserButton.Kind.Next: selected = (selected + 1) % n; break;
                case DispenserButton.Kind.Dispense:
                    selected = Mathf.Clamp(selected, 0, n - 1);
                    var item = box.items[selected];
                    if (box.Current != ShopBox.State.Idle) Toast(box.Current == ShopBox.State.Waiting ? "TAKE YOUR LAST ITEM FIRST" : "THE BOX IS BUSY", true);
                    else if (item.price > 0) Toast("YOU CAN'T AFFORD THAT YET", true);
                    else if (box.Buy(selected)) Toast(item.name + " COMING UP!", false);
                    break;
            }
            Refresh();
        }

        void Toast(string s, bool isWarn) { toast = s; toastWarn = isWarn; toastUntil = Time.time + 2.5f; }

        void Update()
        {
            if (built && Time.frameCount % 6 == 0) Refresh();
        }

        void Refresh()
        {
            var items = box ? box.items : null;
            int n = items?.Length ?? 0;
            selected = n == 0 ? 0 : Mathf.Clamp(selected, 0, n - 1);
            itemName.text = n > 0 ? items[selected].name : "EMPTY";
            price.text = n > 0 ? (items[selected].price <= 0 ? "FREE" : items[selected].price + " COINS") : "";
            desc.text = n > 0 ? items[selected].description : (box ? "" : "NO DISPENSER FOUND");
            page.text = n > 1 ? $"{selected + 1}/{n}" : "";
            string st = Time.time < toastUntil ? toast : box ? box.StatusText : "";
            status.text = st;
            status.color = Time.time < toastUntil && !toastWarn ? accent : warn;
            bool ready = box && box.Current == ShopBox.State.Idle;
            SetColor(buyCap, ready ? buyColor : buyColor * 0.35f);
        }
    }
}
