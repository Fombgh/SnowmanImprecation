// Snowman Imprection - Build Game Scene: the ores in the deep mines
// Turns the map's OreSpawn_L<layer>_* markers (on the walls of deep levels 1-3) into ore spots for OreField,
// each facing out of its wall, and hands it the ore and item models from the Ores sample.

using System.Collections.Generic;
using System.Linq;
using SnowmanImprection.Mining;
using SnowmanImprection.Net;
using UnityEditor;
using UnityEngine;

namespace SnowmanImprection.EditorTools
{
    public static partial class SnowmanSceneBuilder
    {
        static readonly string[] OreKinds = { "Carbon", "Silver", "Gold" };

        static void BuildOres(Transform map)
        {
            if (!map) return;
            var markers = map.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("OreSpawn_L")).OrderBy(t => t.name).ToList();
            if (markers.Count == 0) { Debug.LogWarning("[Snowman] No OreSpawn_* markers in the map: no ores placed."); return; }

            var rooms = map.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("Patrol_Deep")).ToList();
            var spots = new List<OreSpot>();
            foreach (var m in markers)
            {
                int layer = m.name.Length > 10 && char.IsDigit(m.name[10]) ? m.name[10] - '0' : 1;
                // the marker sits on a room wall: "out of the wall" is towards the middle of its room
                var own = rooms.Where(r => r.name.StartsWith("Patrol_Deep" + layer + "_")).ToList();
                if (own.Count == 0) own = rooms;
                Vector3 normal = Vector3.up;
                if (own.Count > 0)
                {
                    var room = own.OrderBy(r => FlatV(r.position - m.position).sqrMagnitude).First();
                    var d = FlatV(room.position - m.position);
                    normal = Mathf.Abs(d.x) >= Mathf.Abs(d.z) ? new Vector3(Mathf.Sign(d.x), 0, 0) : new Vector3(0, 0, Mathf.Sign(d.z));
                }
                float spin = (Mathf.Abs(m.name.GetHashCode()) % 360);
                spots.Add(new OreSpot
                {
                    position = m.position - normal * 0.05f,
                    rotation = Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.AngleAxis(spin, Vector3.up),
                    layer = Mathf.Clamp(layer, 1, 3),
                });
            }

            var go = new GameObject("Ores");
            go.AddComponent<NetEntity>();
            var field = go.AddComponent<OreField>();
            field.spots = spots.ToArray();
            field.oreModels = new GameObject[9];
            field.itemModels = new GameObject[3];
            int missing = 0;
            for (int k = 0; k < 3; k++)
            {
                for (int l = 1; l <= 3; l++)
                {
                    var path = Find($"Ore_{OreKinds[k]}_L{l}_Quest", null);
                    field.oreModels[k * 3 + l - 1] = path != null ? AssetDatabase.LoadAssetAtPath<GameObject>(path) : null;
                    if (!field.oreModels[k * 3 + l - 1]) missing++;
                }
                var ip = Find($"Ore_Item_{OreKinds[k]}", null);
                field.itemModels[k] = ip != null ? AssetDatabase.LoadAssetAtPath<GameObject>(ip) : null;
            }
            if (missing > 0) Debug.LogWarning($"[Snowman] {missing} ore models not found (Ores sample): those ores show as placeholder balls.");
            Debug.Log($"[Snowman] Ores: {spots.Count} spots (layer 1: {spots.Count(s => s.layer == 1)}, 2: {spots.Count(s => s.layer == 2)}, 3: {spots.Count(s => s.layer == 3)}).");
        }

        static Vector3 FlatV(Vector3 v) { v.y = 0; return v; }
    }
}
