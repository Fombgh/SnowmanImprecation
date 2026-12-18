// Snowman Imprection - the shop box next to the lobby computer
// Put this on the ShopBox model's root (Build Game Scene does it). When you buy something on the
// computer's SHOP tab, the box shakes, its warning beacon flashes, the shutter door slides UP and the
// item is waiting inside. Take it out and the door slides down again a few seconds later.
//
// The door is two panels inside the front wall: the lower one (ShopBox_Door) rises, picks up the upper
// one (ShopBox_Door2) and both stop inside the housing above the opening, below the roof.
// Parts are found by name: ShopBox_Door, ShopBox_Door2, ShopBox_ItemSpawn, ShopBox_Lamp, ShopBox_ReadyLight.
// The item is shared with everyone in the room (NetItem on the prefab), so anyone can take it out.

using System.Collections;
using UnityEngine;

namespace SnowmanImprection.Lobby
{
    public class ShopBox : MonoBehaviour
    {
        [System.Serializable]
        public class Item
        {
            public string name = "PICKAXE";
            [Tooltip("0 = free.")] public int price;
            public string description = "BREAKS ICE AND ROCK";
            [Tooltip("What appears in the box.")] public GameObject prefab;
        }

        [Tooltip("What the shop sells, in the order the SHOP tab lists them.")]
        public Item[] items = { new Item() };

        [Header("Parts (found by name when empty)")]
        public Transform door;
        public Transform door2;
        public Renderer readyLight;
        public Transform itemSpawn;
        public Renderer lamp;

        [Header("Feel")]
        public float shakeSeconds = 1.0f;
        [Tooltip("How far the box shakes, in metres.")]
        public float shakeAmount = 0.035f;
        [Tooltip("How far the lower door panel slides up (metres). The model's housing fits 1.18.")]
        public float doorLift = 1.18f;
        [Tooltip("How far the lower panel moves before it picks up the upper panel (panel height minus overlap).")]
        public float panelPickup = 0.54f;
        public float doorSeconds = 1.1f;
        [Tooltip("Seconds after the item is taken out before the door closes.")]
        public float closeDelay = 2.5f;
        public AudioClip shakeSound, openSound;

        public enum State { Idle, Delivering, Waiting }
        public State Current { get; private set; } = State.Idle;
        public static ShopBox Instance { get; private set; }

        Vector3 doorRest, door2Rest;
        GameObject waiting;
        MaterialPropertyBlock mpb;
        AudioSource audioSrc;

        void Awake()
        {
            Instance = this;
            if (!door) door = Find("ShopBox_Door");
            if (!itemSpawn) itemSpawn = Find("ShopBox_ItemSpawn");
            if (!lamp) { var t = Find("ShopBox_Lamp"); if (t) lamp = t.GetComponent<Renderer>(); }
            if (!door2) door2 = Find("ShopBox_Door2");
            if (!readyLight) { var t = Find("ShopBox_ReadyLight"); if (t) readyLight = t.GetComponent<Renderer>(); }
            if (door) doorRest = door.localPosition;
            if (door2) door2Rest = door2.localPosition;
            SetLamp(0f);
            SetReady(true);
            audioSrc = GetComponent<AudioSource>();
            // built-in sounds unless others are assigned: machine whirring while it makes the item, then a ding + shutter
            if (!shakeSound) shakeSound = SnowmanImprection.Audio.GameSounds.Get("Shop_Generate");
            if (!openSound) openSound = SnowmanImprection.Audio.GameSounds.Get("Shop_DoorOpen");
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        Transform Find(string n)
        {
            foreach (var t in GetComponentsInChildren<Transform>(true)) if (t.name == n || t.name.StartsWith(n + ".")) return t;
            return null;
        }

        /// Starts delivering item i. Returns false (and does nothing) if the box is busy.
        public bool Buy(int i)
        {
            if (Current != State.Idle || items == null || i < 0 || i >= items.Length) return false;
            StartCoroutine(Deliver(items[i]));
            return true;
        }

        public string StatusText => Current switch
        {
            State.Delivering => "YOUR ITEM IS ON ITS WAY...",
            State.Waiting => "TAKE YOUR ITEM FROM THE BOX!",
            _ => "",
        };

        IEnumerator Deliver(Item item)
        {
            Current = State.Delivering;
            SetReady(false);
            Play(shakeSound);
            Vector3 rest = transform.localPosition; Quaternion restRot = transform.localRotation;
            for (float t = 0; t < shakeSeconds; t += Time.deltaTime)
            {
                float k = Mathf.Sin(t / shakeSeconds * Mathf.PI); // builds up then settles
                transform.localPosition = rest + new Vector3(Random.Range(-1f, 1f), Random.Range(0f, 0.5f), Random.Range(-1f, 1f)) * shakeAmount * k;
                transform.localRotation = restRot * Quaternion.Euler(Random.Range(-2f, 2f) * k, Random.Range(-3f, 3f) * k, Random.Range(-2f, 2f) * k);
                SetLamp(Mathf.Repeat(t * 6f, 1f) < 0.5f ? 1f : 0.3f);
                yield return null;
            }
            transform.localPosition = rest; transform.localRotation = restRot;
            SetLamp(1f);

            // the item is put inside before the door opens
            if (item.prefab && itemSpawn)
            {
                waiting = Instantiate(item.prefab, itemSpawn.position, itemSpawn.rotation);
                waiting.name = item.name;
                var rb = waiting.GetComponent<Rigidbody>();
                if (rb) rb.isKinematic = true; // stays standing until someone grabs it
            }
            Play(openSound);
            yield return SlideDoor(0f, doorLift);
            Current = State.Waiting;

            // wait until it's taken (grabbed and carried out) or gone
            var grab = waiting ? waiting.GetComponent<Grabbable>() : null;
            while (waiting && !(grab && (grab.IsHeld || grab.Locked) && Vector3.Distance(waiting.transform.position, itemSpawn.position) > 1f))
                yield return null;
            if (waiting && waiting.GetComponent<Rigidbody>() is { } r2 && !grab) r2.isKinematic = false;
            waiting = null;
            yield return new WaitForSeconds(closeDelay);
            yield return SlideDoor(doorLift, 0f);
            SetLamp(0f);
            SetReady(true);
            Current = State.Idle;
        }

        IEnumerator SlideDoor(float from, float to)
        {
            if (!door) yield break;
            for (float t = 0; t < doorSeconds; t += Time.deltaTime)
            {
                SetDoor(Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / doorSeconds)));
                yield return null;
            }
            SetDoor(to);
        }

        /// lift = how far the lower panel is up. The upper panel only moves once the lower one reaches it,
        /// so both end up stacked in the housing and never past the roof.
        void SetDoor(float lift)
        {
            lift = Mathf.Clamp(lift, 0f, doorLift);
            door.localPosition = doorRest + UpLocal(door) * lift;
            if (door2) door2.localPosition = door2Rest + UpLocal(door2) * Mathf.Max(0f, lift - panelPickup);
        }

        static Vector3 UpLocal(Transform t)
        {
            // world up in the panel's parent space, scaled so 1 unit = 1 metre in the world
            if (!t.parent) return Vector3.up;
            return t.parent.InverseTransformVector(Vector3.up); // 1 world metre up, in parent units
        }

        void SetReady(bool on)
        {
            if (!readyLight) return;
            mpb ??= new MaterialPropertyBlock();
            readyLight.GetPropertyBlock(mpb);
            mpb.SetColor("_EmissionColor", on ? new Color(0.3f, 1f, 0.4f) * 3f : new Color(0.3f, 1f, 0.4f) * 0.1f);
            readyLight.SetPropertyBlock(mpb);
        }

        void SetLamp(float k)
        {
            if (!lamp) return;
            mpb ??= new MaterialPropertyBlock();
            lamp.GetPropertyBlock(mpb);
            Color c = new Color(1f, 0.45f, 0.05f) * Mathf.Lerp(0.15f, 4f, k);
            mpb.SetColor("_EmissionColor", c);
            lamp.SetPropertyBlock(mpb);
        }

        void Play(AudioClip c)
        {
            if (!c) return;
            if (!audioSrc) audioSrc = SnowmanImprection.Audio.GameSounds.AddSource(gameObject, 1.5f, 20f);
            audioSrc.PlayOneShot(c);
        }
    }
}
