// Snowman Imprection - the ore you have collected (this headset's player)
// Counts of carbon, iron and gold picked up from broken ores, kept between sessions (PlayerPrefs).
// For the shop or anything else: OreInventory.Count(OreKind.Gold), OreInventory.Spend(kind, n), OreInventory.Changed.

using System;
using UnityEngine;

namespace SnowmanImprection.Mining
{
    public static class OreInventory
    {
        static readonly int[] counts = new int[4];
        static bool loaded;

        /// (kind, new count) whenever a count changes.
        public static event Action<OreKind, int> Changed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { loaded = false; Changed = null; }

        static string Key(OreKind k) => "SnowmanImprection.Ore." + k;

        static void Load()
        {
            if (loaded) return;
            loaded = true;
            for (int i = 1; i <= 3; i++) counts[i] = PlayerPrefs.GetInt(Key((OreKind)i), 0);
            // silver ore was renamed to iron: move old silver counts over once
            const string oldSilver = "SnowmanImprection.Ore.Silver";
            if (PlayerPrefs.HasKey(oldSilver))
            {
                counts[(int)OreKind.Iron] += PlayerPrefs.GetInt(oldSilver, 0);
                PlayerPrefs.SetInt(Key(OreKind.Iron), counts[(int)OreKind.Iron]);
                PlayerPrefs.DeleteKey(oldSilver);
                PlayerPrefs.Save();
            }
        }

        public static string Name(OreKind k) => k == OreKind.Carbon ? "Carbon" : k == OreKind.Iron ? "Iron ore" : k == OreKind.Gold ? "Gold ore" : "";

        public static int Count(OreKind k) { Load(); return k == OreKind.None ? 0 : counts[(int)k]; }

        /// Adds n and returns the new count.
        public static int Add(OreKind k, int n)
        {
            Load();
            if (k == OreKind.None || n == 0) return Count(k);
            counts[(int)k] = Mathf.Max(0, counts[(int)k] + n);
            PlayerPrefs.SetInt(Key(k), counts[(int)k]);
            PlayerPrefs.Save();
            Changed?.Invoke(k, counts[(int)k]);
            return counts[(int)k];
        }

        /// Takes n if you have that many.
        public static bool Spend(OreKind k, int n)
        {
            if (Count(k) < n) return false;
            Add(k, -n);
            return true;
        }
    }
}
