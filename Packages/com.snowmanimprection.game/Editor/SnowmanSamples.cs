// Snowman Imprection - keeping the game up to date.
//   Tools > Snowman Imprection > Update Snowman Imprection   downloads the newest package from GitHub.
// Samples (map, player, monsters...) are COPIES in Assets/Samples/Snowman Imprection/<version>/, so an
// update doesn't change the copies you already have. Build Game Scene imports this version's copy and
// always uses it (Rank), so the scene gets the newest map and snowman after an update.

using System.IO;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEngine;

namespace SnowmanImprection.EditorTools
{
    public static class SnowmanSamples
    {
        public const string GitUrl = "https://github.com/Fombgh/SnowmanImprecation.git?path=/Packages/com.snowmanimprection.game";

        /// This package's version, e.g. "0.13.4". Read fresh every time: an update that changes no scripts
        /// doesn't reload the editor, so a cached value would still name the old version.
        public static string Version
        {
            get
            {
                var info = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(SnowmanSamples).Assembly);
                return info != null ? info.version : "";
            }
        }

        /// Higher = better choice: this version's sample copy, then any other copy, then everything else.
        public static int Rank(string assetPath)
        {
            var p = (assetPath ?? "").Replace('\\', '/');
            string v = Version;
            if (v.Length > 0 && p.Contains("/Snowman Imprection/" + v + "/")) return 2;
            if (p.Contains("/Samples/")) return 1;
            return 0;
        }

        [MenuItem("Tools/Snowman Imprection/Update Snowman Imprection", priority = 40)]
        static void Update()
        {
            if (!EditorUtility.DisplayDialog("Update Snowman Imprection",
                    "Download the newest Snowman Imprection from GitHub (you have " + (Version.Length > 0 ? Version : "an unknown version") + ")?\n\n" +
                    "After Unity recompiles, run Tools > Snowman Imprection > Build Game Scene to get the newest map, snowman and monsters.",
                    "Update", "Cancel")) return;
            Client.Add(GitUrl); // re-adding a git package fetches its latest commit
            Debug.Log("[Snowman] Updating Snowman Imprection from GitHub...");
        }

        [MenuItem("Tools/Snowman Imprection/About (version)", priority = 41)]
        static void About() =>
            EditorUtility.DisplayDialog("Snowman Imprection", "Installed version: " + (Version.Length > 0 ? Version : "unknown") +
                "\n\nTools > Snowman Imprection > Update Snowman Imprection gets the newest one.", "OK");
    }
}
