// Snowman Imprection - the shop TV
// A big TV on a stand to the left of the shop box (the dispenser), with two tabs you poke with a mitten:
//   SHOP   <  and  >  pick the item, DISPENSE: the box makes it and opens its door (costs coins if it has a price)
//   SELL   OPEN DOOR: the box opens. Put ores and tools inside, then SELL & CLOSE: the door shuts and you get
//          coins for everything inside (live total on the screen). SELL POCKET ORE sells ore you already collected.
// The computer's SHOP tab still works too. Build Game Scene places it; the TV, text and buttons are made here
// when the game starts. Its front is local -Z (turn -Z towards the players).

using SnowmanImprection.Mining;
using UnityEngine;

namespace SnowmanImprection.Lobby
{
    public class DispenserScreen : MonoBehaviour
    {
        [Tooltip("The shop box it sells from and buys into. Found in the scene when empty.")]
        public ShopBox box;
        [Tooltip("Unlit material for the screen and buttons (the lobby computer's). Made when empty.")]
        public Material screenMaterial;
        [Tooltip("Material for the stand and the TV's frame (the shop box's steel). Made when empty.")]
        public Material bodyMaterial;
        public Font font;

        [Header("Size (metres)")]
        [Tooltip("Height of the TV's bottom edge above the floor.")]
        public float standHeight = 0.95f;
        [Tooltip("Outside size of the TV (16:10).")]
        public Vector2 tv = new Vector2(2.6f, 1.62f);

        [Header("Colours")]
        public Color screenColor = new Color(0.015f, 0.03f, 0.035f);
        public Color text = new Color(0.82f, 1f, 0.86f);
        public Color accent = new Color(0.25f, 1f, 0.45f);
        public Color warn = new Color(1f, 0.55f, 0.15f);
        public Color gold = new Color(1f, 0.82f, 0.3f);
        public Color buttonColor = new Color(0.12f, 0.16f, 0.18f);
        public Color buyColor = new Color(0.1f, 0.55f, 0.22f);
        public Color sellColor = new Color(0.65f, 0.45f, 0.08f);

        public enum Page { Shop, Sell }
        public Page Current { get; private set; } = Page.Shop;

        int selected;
        Transform shopPage, sellPage;
        TextMesh coins, status;
        TextMesh itemName, price, desc, pageNo;
        TextMesh priceList, insideText, pocketText, openLabel;
        Renderer buyCap, openCap, pocketCap, tabShopCap, tabSellCap;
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
            if (box) box.Sold += OnSold;
            Build();
        }

        void OnDestroy() { if (box) box.Sold -= OnSold; }

        // ------------------------------------------------------------------ building
        void Build()
        {
            if (built) return;
            built = true;
            mpb = new MaterialPropertyBlock();
            float cy = standHeight + tv.y * 0.5f;

            // stand: two feet, a pole up the back (solid, so you can lean on it)
            Block("Foot", new Vector3(0, 0.03f, 0.1f), new Vector3(1.1f, 0.06f, 0.6f), bodyMaterial, true);
            Block("Pole", new Vector3(0, cy * 0.5f, 0.16f), new Vector3(0.14f, cy, 0.12f), bodyMaterial, true);

            // the TV itself, upright: everything below is in its space, -Z towards the player
            var head = new GameObject("TV").transform;
            head.SetParent(transform, false);
            head.localPosition = new Vector3(0, cy, 0);
            Block("Frame", new Vector3(0, 0, 0.05f), new Vector3(tv.x, tv.y, 0.1f), bodyMaterial, true, head);

            float sw = tv.x - 0.12f, sh = tv.y - 0.12f;
            Quad(head, "Screen", new Vector3(0, 0, -0.002f), new Vector2(sw, sh), screenColor);
            float top = sh * 0.5f, left = -sw * 0.5f, right = sw * 0.5f;

            // tabs along the top and your coins on the right
            tabShopCap = MakeButton(head, "Tab_Shop", new Vector3(left + 0.34f, top - 0.16f, 0), new Vector2(0.56f, 0.22f), buttonColor, "SHOP", DispenserButton.Kind.TabShop, out _);
            tabSellCap = MakeButton(head, "Tab_Sell", new Vector3(left + 0.96f, top - 0.16f, 0), new Vector2(0.56f, 0.22f), buttonColor, "SELL", DispenserButton.Kind.TabSell, out _);
            coins = Label(head, "", new Vector3(right - 0.08f, top - 0.16f, -0.004f), 0.09f, gold, TextAnchor.MiddleRight);
            Quad(head, "TabLine", new Vector3(0, top - 0.3f, -0.003f), new Vector2(sw - 0.1f, 0.01f), accent * 0.6f);
            status = Label(head, "", new Vector3(0, -sh * 0.5f + 0.48f, -0.004f), 0.065f, warn);
            float by = -sh * 0.5f + 0.2f;

            // SHOP page
            shopPage = new GameObject("ShopPage").transform; shopPage.SetParent(head, false);
            itemName = Label(shopPage, "", new Vector3(0, top - 0.5f, -0.004f), 0.14f, text);
            price = Label(shopPage, "", new Vector3(0, top - 0.68f, -0.004f), 0.085f, accent);
            desc = Label(shopPage, "", new Vector3(0, top - 0.82f, -0.004f), 0.06f, text * 0.8f);
            pageNo = Label(shopPage, "", new Vector3(right - 0.08f, top - 0.42f, -0.004f), 0.05f, text * 0.6f, TextAnchor.MiddleRight);
            MakeButton(shopPage, "Button_Prev", new Vector3(-0.62f, by, 0), new Vector2(0.34f, 0.28f), buttonColor, "<", DispenserButton.Kind.Previous, out _);
            buyCap = MakeButton(shopPage, "Button_Dispense", new Vector3(0, by, 0), new Vector2(0.7f, 0.28f), buyColor, "DISPENSE", DispenserButton.Kind.Dispense, out _);
            MakeButton(shopPage, "Button_Next", new Vector3(0.62f, by, 0), new Vector2(0.34f, 0.28f), buttonColor, ">", DispenserButton.Kind.Next, out _);

            // SELL page
            sellPage = new GameObject("SellPage").transform; sellPage.SetParent(head, false);
            priceList = Label(sellPage, "", new Vector3(0, top - 0.46f, -0.004f), 0.065f, text);
            insideText = Label(sellPage, "", new Vector3(0, top - 0.68f, -0.004f), 0.08f, gold);
            pocketText = Label(sellPage, "", new Vector3(0, top - 0.85f, -0.004f), 0.055f, text * 0.8f);
            openCap = MakeButton(sellPage, "Button_OpenSell", new Vector3(-0.42f, by, 0), new Vector2(0.78f, 0.28f), sellColor, "OPEN DOOR", DispenserButton.Kind.OpenSell, out openLabel);
            pocketCap = MakeButton(sellPage, "Button_SellPocket", new Vector3(0.5f, by, 0), new Vector2(0.86f, 0.28f), buttonColor, "SELL POCKET ORE", DispenserButton.Kind.SellPocket, out _);

            ShowPage(Page.Shop);
        }

        GameObject Block(string n, Vector3 pos, Vector3 size, Material m, bool solid, Transform parent = null)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = n;
            go.transform.SetParent(parent ? parent : transform, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            go.GetComponent<Renderer>().sharedMaterial = m;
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

        Renderer MakeButton(Transform parent, string n, Vector3 pos, Vector2 size, Color c, string label, DispenserButton.Kind kind, out TextMesh labelMesh)
        {
            var root = new GameObject(n).transform;
            root.SetParent(parent, false);
            root.localPosition = pos;
            Quad(root, "Backing", new Vector3(0, 0, -0.003f), size + Vector2.one * 0.03f, new Color(0.02f, 0.02f, 0.025f));
            var capGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            capGo.name = "Cap";
            Destroy(capGo.GetComponent<Collider>());
            capGo.transform.SetParent(root, false);
            capGo.transform.localPosition = new Vector3(0, 0, -0.03f);
            capGo.transform.localScale = new Vector3(size.x, size.y, 0.05f);
            var cap = capGo.GetComponent<Renderer>();
            cap.sharedMaterial = screenMaterial;
            SetColor(cap, c);
            labelMesh = Label(root, label, new Vector3(0, 0, -0.058f), label.Length > 1 ? size.y * 0.36f : size.y * 0.6f, Color.white);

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

        void ShowPage(Page p)
        {
            Current = p;
            if (shopPage) shopPage.gameObject.SetActive(p == Page.Shop);
            if (sellPage) sellPage.gameObject.SetActive(p == Page.Sell);
            Refresh();
        }

        // ------------------------------------------------------------------ using it
        public void Press(DispenserButton.Kind kind)
        {
            switch (kind)
            {
                case DispenserButton.Kind.TabShop: ShowPage(Page.Shop); return;
                case DispenserButton.Kind.TabSell: ShowPage(Page.Sell); return;
                case DispenserButton.Kind.OpenSell: OpenOrSell(); break;
                case DispenserButton.Kind.SellPocket: SellPocket(); break;
                default: ShopPress(kind); break;
            }
            Refresh();
        }

        void ShopPress(DispenserButton.Kind kind)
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
                    if (box.Current != ShopBox.State.Idle) Toast(BusyText(), true);
                    else if (item.price > Wallet.Coins) Toast($"YOU NEED {item.price} COINS", true);
                    else if (box.Buy(selected)) Toast(item.name + " COMING UP!", false);
                    break;
            }
        }

        string BusyText() => box.Current switch
        {
            ShopBox.State.Waiting => "TAKE YOUR LAST ITEM FIRST",
            ShopBox.State.Selling => "THE DOOR IS OPEN FOR SELLING",
            _ => "THE BOX IS BUSY",
        };

        void OpenOrSell()
        {
            if (!box) { Toast("NO SHOP BOX FOUND", true); return; }
            if (box.Current == ShopBox.State.Selling) box.SellAndClose();
            else if (box.Current != ShopBox.State.Idle) Toast(BusyText(), true);
            else if (box.OpenForSelling()) Toast("PUT YOUR ORES AND TOOLS INSIDE", false);
        }

        void SellPocket()
        {
            if (!box) { Toast("NO SHOP BOX FOUND", true); return; }
            int total = 0, pieces = 0;
            for (int i = 1; i <= 3; i++)
            {
                var k = (OreKind)i;
                int c = OreInventory.Count(k);
                if (c <= 0 || !OreInventory.Spend(k, c)) continue;
                total += c * box.OrePrice(k); pieces += c;
            }
            if (pieces == 0) { Toast("NO ORE IN YOUR POCKETS", true); return; }
            Wallet.Add(total);
            Toast($"SOLD {pieces} ORE FOR {total} COINS", false);
        }

        void OnSold(int coinsEarned, int pieces)
        {
            Toast(pieces == 0 ? "THE BOX WAS EMPTY" : $"SOLD {pieces} ITEM{(pieces == 1 ? "" : "S")} FOR {coinsEarned} COINS", pieces == 0);
        }

        void Toast(string s, bool isWarn) { toast = s; toastWarn = isWarn; toastUntil = Time.time + 3f; }

        void Update()
        {
            if (built && Time.frameCount % 6 == 0) Refresh();
        }

        void Refresh()
        {
            if (!built) return;
            coins.text = Wallet.Coins + " COINS";
            SetColor(tabShopCap, Current == Page.Shop ? accent * 0.55f : buttonColor);
            SetColor(tabSellCap, Current == Page.Sell ? accent * 0.55f : buttonColor);
            bool toasting = Time.time < toastUntil;
            status.text = toasting ? toast : box ? box.StatusText : "";
            status.color = toasting && !toastWarn ? accent : warn;
            if (Current == Page.Shop) RefreshShop(); else RefreshSell();
        }

        void RefreshShop()
        {
            var items = box ? box.items : null;
            int n = items?.Length ?? 0;
            selected = n == 0 ? 0 : Mathf.Clamp(selected, 0, n - 1);
            itemName.text = n > 0 ? items[selected].name : "EMPTY";
            price.text = n > 0 ? (items[selected].price <= 0 ? "FREE" : items[selected].price + " COINS") : "";
            desc.text = n > 0 ? items[selected].description : (box ? "" : "NO DISPENSER FOUND");
            pageNo.text = n > 1 ? $"{selected + 1}/{n}" : "";
            bool ready = box && box.Current == ShopBox.State.Idle;
            SetColor(buyCap, ready ? buyColor : buyColor * 0.35f);
        }

        void RefreshSell()
        {
            if (!box) { priceList.text = "NO SHOP BOX FOUND"; insideText.text = pocketText.text = ""; return; }
            var sb = new System.Text.StringBuilder();
            for (int i = 1; i <= 3; i++)
            {
                var k = (OreKind)i;
                if (sb.Length > 0) sb.Append("     ");
                sb.Append(OreInventory.Name(k).Replace(" ore", "").ToUpperInvariant()).Append(' ').Append(box.OrePrice(k));
            }
            string tools = "";
            if (box.items != null)
                foreach (var it in box.items) tools += $"     {it.name} {it.SellValue}";
            priceList.text = "COINS EACH:  " + sb + "\n" + (tools.Length > 0 ? "TOOLS:" + tools : "");

            bool open = box.Current == ShopBox.State.Selling;
            if (open)
            {
                int v = 0, c = 0;
                foreach (var (_, value) in box.ItemsInside()) { v += value; c++; }
                insideText.text = c == 0 ? "THE BOX IS EMPTY" : $"IN THE BOX: {c} ITEM{(c == 1 ? "" : "S")} = {v} COINS";
            }
            else insideText.text = box.Current == ShopBox.State.Idle ? "PRESS OPEN DOOR TO SELL" : "";

            int pocket = 0;
            for (int i = 1; i <= 3; i++) pocket += OreInventory.Count((OreKind)i);
            pocketText.text = pocket > 0 ? $"ORE IN YOUR POCKETS: {pocket}" : "";

            openLabel.text = open ? "SELL & CLOSE" : "OPEN DOOR";
            bool usable = open || box.Current == ShopBox.State.Idle;
            SetColor(openCap, open ? buyColor : usable ? sellColor : sellColor * 0.35f);
            SetColor(pocketCap, pocket > 0 ? buttonColor : buttonColor * 0.5f);
        }
    }
}
