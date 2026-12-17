// Snowman Imprection - Slushcrawler infection (zombies spread by killing players)
// When a Slushcrawler kills a player, every headset plays the infection cutscene where the zombie is
// (Slushcrawler_Infection glb: "KillPlayer" then "PlayerTurns": the dead player melts, a new zombie rises
// and rips off its own arm), then a new, fully working Slushcrawler crawls off from where it rose.
// No limit on how many: kill them (MonsterHealth, 20 health each) to keep the numbers down.
//
// Multiplayer: the victim's headset (the only one that knows who killed them) picks an id for the new
// zombie and tells everyone, so every headset spawns the same zombie with the same NetEntity id and the
// AuthorityBalancer hands it to one headset to run. Players who join later don't see zombies spawned
// before they joined (known limitation for now).

using System.Collections;
using SnowmanImprection.Combat;
using SnowmanImprection.Net;
using UnityEngine;

namespace SnowmanImprection.Monsters
{
    [RequireComponent(typeof(NetEntity))]
    [DisallowMultipleComponent]
    public class SlushcrawlerSpread : MonoBehaviour, INetEntityEvents
    {
        [Header("Cutscene")]
        [Tooltip("The Slushcrawler_Infection model (Build Game Scene sets it).")]
        public GameObject cutscenePrefab;
        [Tooltip("The cutscene's clips (glTFast imports them without a controller, so they're played directly).")]
        public AnimationClip[] cutsceneClips;
        public string killClip = "KillPlayer";
        public string turnClip = "PlayerTurns";
        [Tooltip("Hide this zombie while the cutscene's own copy of it plays in the same spot.")]
        public bool hideDuringCutscene = true;

        [Header("New zombie")]
        [Tooltip("An inactive Slushcrawler in the scene that new zombies are copied from (Build Game Scene makes it).")]
        public GameObject zombieTemplate;
        [Tooltip("Turn infection off without removing the script.")]
        public bool spreadOnKill = true;

        const byte EvInfect = 30;

        NetEntity net;
        PlayerStats hooked;

        void Awake() { net = GetComponent<NetEntity>(); }

        void Update()
        {
            var local = PlayerStats.Local;
            if (local == hooked) return;
            if (hooked) hooked.OnDied -= Died;
            hooked = local;
            if (hooked) hooked.OnDied += Died;
        }

        void OnDisable() { if (hooked) hooked.OnDied -= Died; hooked = null; }

        // Runs on the victim's headset only (OnDied of the local player).
        void Died(PlayerStats s)
        {
            if (!spreadOnKill) return;
            var dealer = s.LastHit.dealer;
            if (!dealer || dealer.GetComponentInParent<SlushcrawlerSpread>() != this) return; // not killed by me
            uint id = NewId(s.PeerId);
            net.SendEventToAll(EvInfect, w => w.U32(id));
        }

        static uint NewId(uint victim)
        {
            uint h = 2166136261;
            void Mix(uint v) { for (int i = 0; i < 4; i++) { h ^= (v >> (8 * i)) & 0xFF; h *= 16777619; } }
            Mix(victim); Mix((uint)System.DateTime.UtcNow.Ticks); Mix((uint)(System.DateTime.UtcNow.Ticks >> 32));
            Mix((uint)Random.Range(int.MinValue, int.MaxValue));
            return h == 0 ? 1 : h;
        }

        public void OnNetEvent(uint fromPeer, byte eventId, NetReader r)
        {
            if (eventId != EvInfect) return;
            StartCoroutine(Infect(r.U32()));
        }

        IEnumerator Infect(uint newId)
        {
            var pos = transform.position;
            var rot = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            var ai = GetComponent<SlushcrawlerAI>();
            Vector3 spawnPos = pos + rot * Vector3.forward * 1.7f;

            if (cutscenePrefab)
            {
                float kill = 3.2f, turn = 6f;
                if (ai) ai.HoldFor(kill + turn + 0.5f);
                var scene = Instantiate(cutscenePrefab, pos, rot);
                scene.name = "Slushcrawler Infection";
                var cp = scene.GetComponent<MonsterClipPlayer>();
                if (!cp) cp = scene.AddComponent<MonsterClipPlayer>();
                if (cutsceneClips != null && cutsceneClips.Length > 0) cp.clips = cutsceneClips;
                cp.startClip = "";
                var legacy = scene.GetComponentInChildren<Animation>();

                ShowSelf(!hideDuringCutscene);
                if (cp.Has(killClip)) kill = cp.Play(killClip, 0f, loop: false, restart: true);
                else if (legacy && legacy[killClip] != null) { legacy.Play(killClip); kill = legacy[killClip].length; }
                if (cp.Has(turnClip)) turn = cp.clips[System.Array.FindIndex(cp.clips, c => c && (c.name == turnClip || c.name.EndsWith("|" + turnClip)))].length;
                if (ai) ai.HoldFor(kill + turn + 0.5f);
                yield return new WaitForSeconds(kill);
                if (cp.Has(turnClip)) turn = cp.Play(turnClip, 0f, loop: false, restart: true);
                else if (legacy && legacy[turnClip] != null) { legacy.Play(turnClip); turn = legacy[turnClip].length; }
                yield return new WaitForSeconds(turn);

                // the new zombie rose here: take its spot from its mesh
                var newborn = FindDeep(scene.transform, "Newborn");
                if (newborn)
                {
                    var rends = newborn.GetComponentsInChildren<Renderer>();
                    if (rends.Length > 0)
                    {
                        var b = rends[0].bounds;
                        foreach (var rr in rends) b.Encapsulate(rr.bounds);
                        spawnPos = new Vector3(b.center.x, pos.y, b.center.z);
                    }
                    else spawnPos = new Vector3(newborn.position.x, pos.y, newborn.position.z);
                }
                Destroy(scene);
                ShowSelf(true);
            }
            else
            {
                if (ai) ai.HoldFor(1.5f);
                yield return new WaitForSeconds(1.5f);
            }

            Spawn(newId, spawnPos, rot);
        }

        void Spawn(uint id, Vector3 pos, Quaternion rot)
        {
            if (!zombieTemplate) { Debug.LogWarning("[Slushcrawler] No zombie template set, so no new zombie spawned.", this); return; }
            bool wasActive = zombieTemplate.activeSelf;
            zombieTemplate.SetActive(false); // the copy must start inactive so its id is set before it wakes
            var go = Instantiate(zombieTemplate, pos, rot, zombieTemplate.transform.parent);
            zombieTemplate.SetActive(wasActive);
            go.name = "Slushcrawler (infected)";
            go.GetComponent<NetEntity>().PresetId(id);
            var health = go.GetComponent<MonsterHealth>();
            if (health) health.destroyWhenRemoved = true;
            go.SetActive(true);
        }

        void ShowSelf(bool show)
        {
            foreach (var r in GetComponentsInChildren<Renderer>(true)) r.enabled = show;
        }

        static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t) { var r = FindDeep(c, name); if (r) return r; }
            return null;
        }
    }
}
