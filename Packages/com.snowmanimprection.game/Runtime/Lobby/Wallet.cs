// Snowman Imprection - your coins (this headset's player)
// Earned by selling ores and tools in the shop box (the shop TV's SELL tab), spent on the SHOP tab.
// Kept between sessions (PlayerPrefs), like OreInventory.

using System;
using UnityEngine;

namespace SnowmanImprection.Lobby
{
    public static class Wallet
    {
        const string Key = "SnowmanImprection.Coins";
        static int coins;
        static bool loaded;

        /// New coin count whenever it changes.
        public static event Action<int> Changed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { loaded = false; Changed = null; }

        public static int Coins { get { if (!loaded) { coins = PlayerPrefs.GetInt(Key, 0); loaded = true; } return coins; } }

        public static void Add(int n)
        {
            if (n == 0) return;
            coins = Mathf.Max(0, Coins + n);
            PlayerPrefs.SetInt(Key, coins);
            PlayerPrefs.Save();
            Changed?.Invoke(coins);
        }

        /// Takes n coins if you have that many.
        public static bool Spend(int n)
        {
            if (n <= 0) return true;
            if (Coins < n) return false;
            Add(-n);
            return true;
        }
    }
}
