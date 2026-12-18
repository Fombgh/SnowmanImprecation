// Snowman Imprection - monster respawning
// Brings killed monsters back. Each slot is one monster placed by Build Game Scene plus an inactive copy of it
// made at build time (fresh, standing at its spawn). When a monster has been dead for respawnDelay seconds and no
// living player is within safeRadius of its spawn, the headset that runs this object (NetEntity owner) bumps that
// slot's "generation" and every headset swaps the corpse for a new copy of the template.
//
// Multiplayer: the owner decides; the generations go out in the NetEntity state, so every headset (late joiners
// too) spawns the same copy with the same network id (made from the slot number and generation). If the owner
// leaves, the next one carries on from the last generations it heard.
//
// Zombies made by infection (SlushcrawlerSpread) have no slot and don't come back.

using System;
using System.Collections.Generic;
using SnowmanImprection.Combat;
using SnowmanImprection.Net;
using UnityEngine;

namespace SnowmanImprection.Monsters
{
    [RequireComponent(typeof(NetEntity))]
    [DisallowMultipleComponent]
    public class MonsterRespawner : MonoBehaviour, INetEntityState
    {
        [Serializable]
        public class Slot
        {
            [Tooltip("The monster in the scene now (replaced by each new copy).")]
            public GameObject monster;
            [Tooltip("Inactive fresh copy at the spawn point that new monsters are cloned from.")]
            public GameObject template;
            [NonSerialized] public int generation;
            [NonSerialized] public float deadSince = -1f;
        }

        public Slot[] slots = Array.Empty<Slot>();

        [Tooltip("Seconds a monster stays dead before it may come back.")]
        [Min(0f)] public float respawnDelay = 90f;
        [Tooltip("It only comes back while no living player is this close (metres) to its spawn point.")]
        [Min(0f)] public float safeRadius = 40f;
        [Tooltip("How often (seconds) the owner checks.")]
        [Min(0.1f)] public float checkEvery = 2f;

        NetEntity net;
        float nextCheck;

        void Awake() => net = GetComponent<NetEntity>();

        void Update()
        {
            float now = Time.time;
            // every headset tracks how long each monster has been dead (death is sent to all)
            foreach (var s in slots)
            {
                bool dead = IsDead(s.monster);
                if (!dead) s.deadSince = -1f;
                else if (s.deadSince < 0f) s.deadSince = now;
            }

            if (!net.IsOwner || now < nextCheck) return;
            nextCheck = now + checkEvery;
            for (int i = 0; i < slots.Length; i++)
            {
                var s = slots[i];
                if (!s.template || s.deadSince < 0f || now - s.deadSince < respawnDelay) continue;
                if (PlayerNear(s.template.transform.position)) continue;
                Spawn(i, s.generation + 1);
            }
        }

        static bool IsDead(GameObject m)
        {
            if (!m) return true;                 // destroyed
            if (!m.activeSelf) return true;      // hidden after its death
            var h = m.GetComponent<MonsterHealth>();
            return h && h.IsDead;
        }

        bool PlayerNear(Vector3 spawn)
        {
            float r2 = safeRadius * safeRadius;
            foreach (var p in PlayerStats.All)
                if (p && !p.IsDead && (SlushcrawlerAI.PointOf(p) - spawn).sqrMagnitude < r2) return true;
            return false;
        }

        void Spawn(int index, int generation)
        {
            var s = slots[index];
            if (!s.template) return;
            if (s.monster) Destroy(s.monster); // the corpse (or the hidden body) goes
            var t = s.template.transform;
            var parent = s.monster ? s.monster.transform.parent : t.parent ? t.parent.parent : null;
            var go = Instantiate(s.template, t.position, t.rotation, parent); // inactive: the template is
            go.name = s.template.name + " (respawned)";
            var ne = go.GetComponent<NetEntity>();
            if (ne) ne.PresetId(IdFor(index, generation));
            go.SetActive(true);
            s.monster = go;
            s.generation = generation;
            s.deadSince = -1f;
        }

        /// Same on every headset: built from this respawner's id, the slot and the generation.
        uint IdFor(int index, int generation)
        {
            uint h = 2166136261;
            void Mix(uint v) { for (int b = 0; b < 4; b++) { h ^= (v >> (8 * b)) & 0xFF; h *= 16777619; } }
            Mix(net.Id); Mix((uint)index); Mix((uint)generation); Mix(0x52455350); // "RESP"
            return h == 0 ? 1 : h;
        }

        // ---------------- network state: generation of every slot that has respawned ----------------
        public void WriteState(NetWriter w)
        {
            int n = 0;
            foreach (var s in slots) if (s.generation > 0) n++;
            w.U16((ushort)n);
            for (int i = 0; i < slots.Length; i++)
                if (slots[i].generation > 0) { w.U16((ushort)i); w.U16((ushort)slots[i].generation); }
        }

        public void ReadState(NetReader r)
        {
            int n = r.U16();
            for (int k = 0; k < n; k++)
            {
                int i = r.U16(), gen = r.U16();
                if (i < slots.Length && gen > slots[i].generation) Spawn(i, gen);
            }
        }
    }
}
