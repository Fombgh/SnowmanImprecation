// Snowman Imprection - the shop box next to the lobby computer
// Put this on the ShopBox model's root (Build Game Scene does it). When you buy something on the
// computer's SHOP tab, the box shakes, its lamp lights up, the door swings open and the item is
// waiting inside. Take it out and the door closes again a few seconds later.
//
// Parts are found by name: ShopBox_Door (pivot on the hinge), ShopBox_ItemSpawn, ShopBox_Lamp.
// Each player gets their own item (it isn't shared over the network yet).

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
        public Transform itemSpawn;
        public Renderer lamp;

        [Header("Feel")]
        public float shakeSeconds = 1.0f;
        [Tooltip("How far the box shakes, in metres.")]
        public float shakeAmount = 0.035f;
        public float doorOpenAngle = 110f;
        public float doorSeconds = 0.6f;
        [Tooltip("Seconds after the item is taken out before the door closes.")]
        public float closeDelay = 2.5f;
        public AudioClip shakeSound, openSound;

        public enum State { Idle, Delivering, Waiting }
        public State Current { get; private set; } = State.Idle;
        public static ShopBox Instance { get; private set; }

        Quaternion doorClosed; float openSign = 1f;
        GameObject waiting;
        MaterialPropertyBlock mpb;
        AudioSource audioSrc;

        void Awake()
        {
            Instance = this;
            if (!door) door = Find("ShopBox_Door");
            if (!itemSpawn) itemSpawn = Find("ShopBox_ItemSpawn");
            if (!lamp) { var t = Find("ShopBox_Lamp"); if (t) lamp = t.GetComponent<Renderer>(); }
            if (door)
            {
                doorClosed = door.localRotation;
                // open towards the front of the box (away from its middle), whichever way the FBX came in
                var r = door.GetComponent<Renderer>();
                var body = Find("ShopBox_Body")?.GetComponent<Renderer>();
                if (r && body)
                {
                    Vector3 front = Vector3.ProjectOnPlane(r.bounds.center - body.bounds.center, Vector3.up);
                    Vector3 hingeToDoor = Vector3.ProjectOnPlane(r.bounds.center - door.position, Vector3.up);
                    Vector3 opened = Quaternion.AngleAxis(90f, Vector3.up) * hingeToDoor;
                    openSign = Vector3.Dot(opened, front) > 0 ? 1f : -1f;
                }
            }
            SetLamp(0f);
            audioSrc = GetComponent<AudioSource>();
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
            yield return SwingDoor(0f, doorOpenAngle);
            Current = State.Waiting;

            // wait until it's taken (grabbed and carried out) or gone
            var grab = waiting ? waiting.GetComponent<Grabbable>() : null;
            while (waiting && !(grab && grab.IsHeld && Vector3.Distance(waiting.transform.position, itemSpawn.position) > 1f))
                yield return null;
            if (waiting && waiting.GetComponent<Rigidbody>() is { } r2 && !grab) r2.isKinematic = false;
            waiting = null;
            yield return new WaitForSeconds(closeDelay);
            yield return SwingDoor(doorOpenAngle, 0f);
            SetLamp(0f);
            Current = State.Idle;
        }

        IEnumerator SwingDoor(float from, float to)
        {
            if (!door) yield break;
            for (float t = 0; t < doorSeconds; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / doorSeconds);
                SetDoor(Mathf.Lerp(from, to, k));
                yield return null;
            }
            SetDoor(to);
        }

        void SetDoor(float angle)
        {
            // turn about world up through the hinge (the door's pivot)
            Vector3 upLocal = door.parent ? door.parent.InverseTransformDirection(Vector3.up) : Vector3.up;
            door.localRotation = Quaternion.AngleAxis(angle * openSign, upLocal) * doorClosed;
        }

        void SetLamp(float k)
        {
            if (!lamp) return;
            mpb ??= new MaterialPropertyBlock();
            lamp.GetPropertyBlock(mpb);
            Color c = new Color(1f, 0.72f, 0.25f) * Mathf.Lerp(0.15f, 4f, k);
            mpb.SetColor("_EmissionColor", c);
            lamp.SetPropertyBlock(mpb);
        }

        void Play(AudioClip c)
        {
            if (!c) return;
            if (!audioSrc) { audioSrc = gameObject.AddComponent<AudioSource>(); audioSrc.spatialBlend = 1f; }
            audioSrc.PlayOneShot(c);
        }
    }
}
