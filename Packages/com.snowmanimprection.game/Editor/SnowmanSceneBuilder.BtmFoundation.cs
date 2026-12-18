// Snowman Imprection - Build Game Scene: Be the Monster map 1, FOUNDATION
// A secret underground containment facility, built from a 19 x 16 grid of 6 m cells (114 x 96 m). It's
// made of big open rooms around a huge central ATRIUM (42 x 30 m, 16 m tall, catwalk ring, stairs), joined
// by short passages, most of them with a blast door, so a chase goes room to room instead of down long
// corridors:
//   north: an open-plan LAB, the GENERATORS, the SPECIMEN CELL (the monster starts here)
//   west: STORAGE (tall racks, crates: hiding); east: CONTAINMENT (glass cells), watched from OBSERVATION
//   through a glass wall; south: a second LAB and the BREAK ROOM with its security checkpoint (survivors
//   start here)
//   Low MAINTENANCE tunnels (5 m, pipes) run down both sides as shortcuts, plus a dead end off the break
//   room. 7 blast doors, each with a big button on both sides.
// Grid letters (see Layout): c corridor, d doorway (joins anything), D blast door, m maintenance,
// A atrium, G generators, S storage, L lab, Z specimen cell, O observation, K containment, B break room,
// . solid rock. Two different letters next to each other get a wall; d and D join anything.

using System.Collections.Generic;
using SnowmanImprection.BeTheMonster;
using UnityEngine;

namespace SnowmanImprection.EditorTools
{
    public static partial class SnowmanSceneBuilder
    {
        const float FndCell = 6f;
        const int FndW = 19, FndH = 16;
        static char[,] fnd;
        static Transform fndRoot;

        static readonly string[] FoundationRows =
        {
            "...................",
            ".LLLL.GGGGGGG.ZZZZ.",
            "dLLLLdGGGGGGGDZZZZd",
            "mLLLL.GGGGGGG.ZZZZm",
            "mLLLL.GGGGGGG.ZZZZm",
            "m.d......D......D.m",
            "mSSSS.AAAAAAA.KKKKm",
            "mSSSSdAAAAAAADKKKKm",
            "mSSSS.AAAAAAA.KKKKm",
            "mSSSSDAAAAAAAdKKKKm",
            "mSSSS.AAAAAAA.KKKKm",
            "m.D....d...D..KKKKm",
            "mLLLL.BBBBBBB.OOOOm",
            "dLLLLdBBBBBBBdOOOOd",
            ".LLLL.BBBBBBB.OOOO.",
            "........dmmmm......",
        };

        static char[,] FoundationLayout()
        {
            var g = new char[FndW, FndH];
            for (int y = 0; y < FndH; y++) for (int x = 0; x < FndW; x++) g[x, y] = FoundationRows[y][x];
            return g;
        }

        static char FAt(int x, int y) => x >= 0 && y >= 0 && x < FndW && y < FndH ? fnd[x, y] : '.';
        static bool FLink(char a, char b) => a != '.' && b != '.' && (a == 'd' || a == 'D' || b == 'd' || b == 'D' || a == b);
        static Vector3 FPos(float x, float y) => new Vector3((x - (FndW - 1) / 2f) * FndCell, 0f, ((FndH - 1) / 2f - y) * FndCell);

        static float FHeight(char c) => c switch
        {
            'm' => 5f, 'A' => 16f, 'S' => 12f, 'G' => 13f, 'L' => 10f, 'Z' => 10f, 'K' => 13f, 'B' => 9f, 'O' => 9f, _ => 8f,
        };

        static string FName(char c) => c switch
        {
            'A' => "ATRIUM", 'G' => "GENERATORS", 'S' => "STORAGE", 'L' => "LABORATORY", 'Z' => "SPECIMEN CELL",
            'O' => "OBSERVATION", 'K' => "CONTAINMENT", 'B' => "BREAK ROOM", 'm' => "MAINTENANCE", _ => null,
        };

        struct FSeg { public bool alongX; public float line, a0, a1, y0, y1; public Material mat; public string name; }

        static void BuildFoundation(Vector3 origin, List<Light> beacons)
        {
            fnd = FoundationLayout();
            var map = NewMap(0, "FOUNDATION",
                "A buried containment facility. A huge atrium, open labs and storage, blast doors you can slam shut, and maintenance tunnels nobody should know about.",
                new Color(1f, 0.25f, 0.15f), origin);
            fndRoot = map.transform;
            var shell = new GameObject("Shell").transform; shell.SetParent(fndRoot, false);
            var props = new GameObject("Props").transform; props.SetParent(fndRoot, false);
            var lights = new GameObject("Lights").transform; lights.SetParent(fndRoot, false);

            // ---- materials
            var metalFloor = BtmMat("Fnd_Floor_Metal", new Color(0.55f, 0.56f, 0.58f), BtmTexture("BTM_MetalPlate"), new Vector2(1, 1), 0.35f, 0.4f);
            var concreteFloor = BtmMat("Fnd_Floor_Concrete", new Color(0.45f, 0.44f, 0.42f), BtmTexture("BTM_Concrete"), new Vector2(1, 1));
            var labFloor = BtmMat("Fnd_Floor_Lab", new Color(0.9f, 0.92f, 0.92f), BtmTexture("BTM_Tile"), new Vector2(1, 1), 0.45f);
            var concreteWall = BtmMat("Fnd_Wall_Concrete", new Color(0.52f, 0.51f, 0.5f), BtmTexture("BTM_Concrete"), new Vector2(1, 1));
            var panelWall = BtmMat("Fnd_Wall_Panel", new Color(0.68f, 0.7f, 0.72f), BtmTexture("BTM_Panel"), new Vector2(1, 1), 0.3f, 0.2f);
            var darkWall = BtmMat("Fnd_Wall_Maintenance", new Color(0.3f, 0.29f, 0.28f), BtmTexture("BTM_Concrete"), new Vector2(1, 1));
            var ceiling = BtmMat("Fnd_Ceiling", new Color(0.25f, 0.25f, 0.27f), BtmTexture("BTM_Panel"), new Vector2(1, 1));
            var hazard = BtmMat("Fnd_Hazard", Color.white, BtmTexture("BTM_Hazard"), new Vector2(1, 1));
            var glass = BtmGlass("Fnd_Glass", new Color(0.6f, 0.8f, 0.85f), 0.22f);
            var lampMat = BtmGlow("Fnd_Lamp", new Color(0.85f, 0.93f, 1f));
            var redLamp = BtmGlow("Fnd_RedLamp", new Color(1f, 0.1f, 0.05f));

            Material FloorMat(char c) => c is 'S' or 'G' or 'm' or 'K' ? concreteFloor : c == 'L' ? labFloor : metalFloor;
            Material WallMat(char c) => c is 'L' or 'O' or 'B' ? panelWall : c == 'm' ? darkWall : concreteWall;

            // ---- floors and ceilings: one block per run of same-letter cells in a row
            for (int y = 0; y < FndH; y++)
            {
                int x = 0;
                while (x < FndW)
                {
                    char c = fnd[x, y];
                    if (c == '.') { x++; continue; }
                    int x1 = x;
                    while (x1 + 1 < FndW && fnd[x1 + 1, y] == c) x1++;
                    var a = FPos(x, y); var b = FPos(x1, y);
                    float len = (x1 - x + 1) * FndCell;
                    var mid = (a + b) / 2f;
                    var fl = BtmBlock(shell, "Metal Floor " + c, mid + Vector3.down * 0.75f, new Vector3(len, 1.5f, FndCell), FloorMat(c)); // thick: nothing falls through
                    if (FloorMat(c) == concreteFloor) fl.name = "Concrete Floor " + c;
                    float h = FHeight(c);
                    BtmBlock(shell, "Ceiling " + c, mid + Vector3.up * (h + 0.25f), new Vector3(len, 0.5f, FndCell), ceiling);
                    x = x1 + 1;
                }
            }

            // ---- walls, glass and headers between cells (each boundary once), then merged into long blocks
            var segs = new List<FSeg>();
            const float T = 0.6f;
            for (int y = 0; y < FndH; y++)
                for (int x = 0; x < FndW; x++)
                {
                    char c = fnd[x, y];
                    if (c == '.') continue;
                    foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                    {
                        char n = FAt(x + dx, y + dy);
                        if (n != '.' && (dx < 0 || dy < 0)) continue; // floor-floor boundaries are done from the other cell
                        var p = (FPos(x, y) + FPos(x + dx, y + dy)) / 2f;
                        bool alongX = dy != 0; // boundary between rows runs along x
                        float line = alongX ? p.z : p.x;
                        float a0 = (alongX ? p.x : p.z) - FndCell / 2f, a1 = a0 + FndCell;
                        float hc = FHeight(c), hn = n == '.' ? hc : FHeight(n);
                        var mat = WallMat(c is 'c' or 'd' or 'D' ? n : c);
                        if (n == '.') { segs.Add(new FSeg { alongX = alongX, line = line, a0 = a0, a1 = a1, y0 = 0, y1 = hc, mat = WallMat(c), name = "Concrete Wall" }); continue; }
                        if (FLink(c, n))
                        {
                            if (!Mathf.Approximately(hc, hn))
                                segs.Add(new FSeg { alongX = alongX, line = line, a0 = a0, a1 = a1, y0 = Mathf.Min(hc, hn), y1 = Mathf.Max(hc, hn), mat = concreteWall, name = "Concrete Header" });
                            continue;
                        }
                        float top = Mathf.Max(hc, hn);
                        if ((c == 'O' && n == 'K') || (c == 'K' && n == 'O'))
                        {   // the observation window: low wall, glass, wall above
                            segs.Add(new FSeg { alongX = alongX, line = line, a0 = a0, a1 = a1, y0 = 0, y1 = 2.2f, mat = panelWall, name = "Metal Wall" });
                            segs.Add(new FSeg { alongX = alongX, line = line, a0 = a0, a1 = a1, y0 = 2.2f, y1 = 7.2f, mat = glass, name = "Observation Glass" });
                            segs.Add(new FSeg { alongX = alongX, line = line, a0 = a0, a1 = a1, y0 = 7.2f, y1 = top, mat = concreteWall, name = "Concrete Wall" });
                        }
                        else segs.Add(new FSeg { alongX = alongX, line = line, a0 = a0, a1 = a1, y0 = 0, y1 = top, mat = mat, name = "Concrete Wall" });
                    }
                }
            // merge runs on the same line with the same height and material
            segs.Sort((p, q) =>
            {
                int k = p.alongX.CompareTo(q.alongX); if (k != 0) return k;
                k = p.line.CompareTo(q.line); if (k != 0) return k;
                k = p.y0.CompareTo(q.y0); if (k != 0) return k;
                k = p.y1.CompareTo(q.y1); if (k != 0) return k;
                k = string.CompareOrdinal(p.mat.name, q.mat.name); if (k != 0) return k;
                return p.a0.CompareTo(q.a0);
            });
            for (int i = 0; i < segs.Count;)
            {
                var s = segs[i];
                int j = i + 1;
                while (j < segs.Count && segs[j].alongX == s.alongX && Mathf.Approximately(segs[j].line, s.line) && Mathf.Approximately(segs[j].y0, s.y0)
                       && Mathf.Approximately(segs[j].y1, s.y1) && segs[j].mat == s.mat && Mathf.Abs(segs[j].a0 - s.a1) < 0.01f)
                { s.a1 = segs[j].a1; j++; }
                float len = s.a1 - s.a0 + T, mid = (s.a0 + s.a1) / 2f, hgt = s.y1 - s.y0;
                if (hgt > 0.01f)
                {
                    var pos = s.alongX ? new Vector3(mid, (s.y0 + s.y1) / 2f, s.line) : new Vector3(s.line, (s.y0 + s.y1) / 2f, mid);
                    var size = s.alongX ? new Vector3(len, hgt, T) : new Vector3(T, hgt, len);
                    var w = BtmBlock(shell, s.name, pos, size, s.mat);
                    if (s.mat == glass) w.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                i = j;
            }

            // ---- doorways and blast doors
            int doorIndex = 0;
            for (int y = 0; y < FndH; y++)
                for (int x = 0; x < FndW; x++)
                {
                    char c = fnd[x, y];
                    if (c != 'd' && c != 'D') continue;
                    bool ew = FLink(c, FAt(x + 1, y)) && FLink(c, FAt(x - 1, y));
                    bool ns = FLink(c, FAt(x, y + 1)) && FLink(c, FAt(x, y - 1));
                    int links = 0;
                    foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) if (FLink(c, FAt(x + dx, y + dy))) links++;
                    if (links != 2 || ew == ns) continue; // junctions stay open
                    // passage direction (local): ew = along x, else along z
                    var along = ew ? Vector3.right : Vector3.forward;
                    var side = ew ? Vector3.forward : Vector3.right;
                    var center = FPos(x, y);
                    float opening = 4f, openH = c == 'D' ? 6.6f : 6.4f;
                    var frameMat = c == 'D' ? hazard : concreteWall;
                    foreach (var sgn in new[] { -1f, 1f })
                    {
                        var pillarPos = center + side * sgn * (opening / 2f + 0.5f) + Vector3.up * 4f;
                        BtmBlock(shell, c == 'D' ? "Metal Door Frame" : "Concrete Pillar", pillarPos, ew ? new Vector3(FndCell, 8f, 1f) : new Vector3(1f, 8f, FndCell), c == 'D' ? panelWall : concreteWall);
                    }
                    BtmBlock(shell, "Concrete Lintel", center + Vector3.up * ((openH + 8f) / 2f), ew ? new Vector3(FndCell, 8f - openH, opening) : new Vector3(opening, 8f - openH, FndCell), frameMat);
                    // name signs over the opening on each side, naming the room you walk into through it
                    foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                    {
                        if (!FLink(c, FAt(x + dx, y + dy))) continue;
                        string label = FName(FAt(x - dx, y - dy));
                        if (label == null) continue;
                        var dirOut = new Vector3(dx, 0, -dy); // grid y grows southwards (-z)
                        BtmSign(shell, "Sign " + label, label, center + dirOut * (FndCell / 2f + 0.03f) + Vector3.up * 7.2f, Quaternion.LookRotation(dirOut), 0.5f, new Color(0.95f, 0.85f, 0.6f));
                    }
                    if (c == 'D') BuildBlastDoor(props, center, ew ? Quaternion.LookRotation(Vector3.right) : Quaternion.LookRotation(Vector3.forward), doorIndex++, opening, openH, hazard, panelWall, redLamp);
                }

            // ---- lights: ceiling panels everywhere, real lights spaced out (Quest: few realtime lights)
            int k2 = 0;
            for (int y = 0; y < FndH; y++)
                for (int x = 0; x < FndW; x++)
                {
                    char c = fnd[x, y];
                    if (c == '.') continue;
                    var p = FPos(x, y);
                    float h = FHeight(c);
                    if (c is 'c' or 'd')
                    {
                        Deco(PrimitiveType.Cube, props, "Ceiling Lamp", p + Vector3.up * (h - 0.06f), new Vector3(c == 'd' ? 1.5f : 3f, 0.1f, 0.5f), lampMat,
                            FLink(c, FAt(x + 1, y)) && FLink(c, FAt(x - 1, y)) ? Quaternion.identity : Quaternion.Euler(0, 90, 0));
                        if ((x * 7 + y * 3) % 6 == 0) BtmLight(lights, "Corridor Light", p + Vector3.up * (h - 1f), new Color(0.85f, 0.92f, 1f), 4f, 15f);
                    }
                    else if (c == 'm')
                    {
                        if (k2++ % 5 == 0)
                        {
                            Deco(PrimitiveType.Sphere, props, "Red Bulb", p + Vector3.up * (h - 0.4f), Vector3.one * 0.35f, redLamp);
                            BtmLight(lights, "Maintenance Light", p + Vector3.up * (h - 0.8f), new Color(1f, 0.25f, 0.12f), 2.5f, 11f);
                        }
                    }
                    else if (x % 2 == 0 && y % 2 == 0)
                        Deco(PrimitiveType.Cube, props, "Ceiling Lamp", p + Vector3.up * (h - 0.06f), new Vector3(3f, 0.1f, 0.8f), lampMat);
                }
            void RoomLights(int x0, int y0, int x1, int y1, Color col, float intensity)
            {
                for (int y = y0 + 1; y <= y1; y += 3)
                    for (int x = x0 + 1; x <= x1; x += 3)
                        BtmLight(lights, "Room Light", FPos(Mathf.Min(x, x1), Mathf.Min(y, y1)) + Vector3.up * (FHeight(fnd[x0, y0]) - 1.5f), col, intensity, 22f);
            }
            var fluo = new Color(0.9f, 0.95f, 1f);
            RoomLights(6, 6, 12, 10, fluo, 6f);
            RoomLights(1, 6, 4, 10, new Color(1f, 0.9f, 0.75f), 5f);
            RoomLights(6, 1, 12, 4, new Color(1f, 0.6f, 0.3f), 5f);
            RoomLights(1, 1, 4, 4, fluo, 6f);
            RoomLights(1, 12, 4, 14, fluo, 6f);
            RoomLights(14, 12, 17, 14, new Color(0.6f, 0.8f, 1f), 4f);
            RoomLights(14, 6, 17, 11, new Color(0.7f, 1f, 0.85f), 5f);
            RoomLights(6, 12, 12, 14, new Color(1f, 0.85f, 0.7f), 6f);
            BtmLight(lights, "Specimen Cell Light", FPos(15.5f, 2.5f) + Vector3.up * 8.5f, new Color(1f, 0.15f, 0.08f), 7f, 22f);

            // ---- red emergency beacons (BtmAtmosphere spins them, faster when the hunt starts or a door falls)
            foreach (var (bx, by) in new[] { (9, 8), (2, 8), (16, 8), (9, 2), (2, 2), (15, 2), (2, 13), (9, 13), (16, 13), (0, 8), (18, 8) })
            {
                char c = fnd[bx, by];
                var p = FPos(bx, by) + Vector3.up * (FHeight(c) - 0.6f);
                Deco(PrimitiveType.Cylinder, props, "Beacon Housing", p + Vector3.up * 0.2f, new Vector3(0.5f, 0.2f, 0.5f), redLamp);
                beacons.Add(BtmSpot(lights, "Emergency Beacon", p, Quaternion.Euler(35f, by * 40f, 0f), new Color(1f, 0.08f, 0.04f), 2f, 24f, 55f));
            }

            // ---- rooms
            FoundationProps(props, lights, hazard, panelWall, concreteWall, glass, lampMat, redLamp);

            // ---- spawns: survivors in the break room, the monster in the specimen cell on the far side
            var sp = new List<Transform>();
            for (int i = 0; i < 10; i++)
                sp.Add(BtmSpawn(fndRoot, "Survivor Spawn " + i, FPos(9.2f + (i % 5) * 0.65f, i < 5 ? 12.9f : 13.8f) + Vector3.up * 0.6f, Vector3.forward));
            map.survivorSpawns = sp.ToArray();
            var ms = new List<Transform>();
            for (int i = 0; i < 4; i++)
                ms.Add(BtmSpawn(fndRoot, "Monster Spawn " + i, FPos(15f + (i % 2) * 1.2f, 2f + (i / 2) * 1.2f) + Vector3.up * 0.6f, Vector3.back));
            map.monsterSpawns = ms.ToArray();
            var prev = new GameObject("Preview Point").transform;
            prev.SetParent(fndRoot, false);
            prev.localPosition = FPos(6.2f, 10.2f) + Vector3.up * 9f;
            prev.LookAt(fndRoot.TransformPoint(FPos(10.5f, 6.5f) + Vector3.up * 3f));
            map.previewPoint = prev;

            map.ambientLight = new Color(0.12f, 0.115f, 0.12f);
            map.ambientSky = new Color(0.16f, 0.17f, 0.2f); map.ambientGround = new Color(0.06f, 0.055f, 0.055f);
            map.fog = true; map.fogColor = new Color(0.035f, 0.035f, 0.04f); map.fogDensity = 0.009f;
            map.viewDistance = 120f;
            map.ambienceLoop = "Foundation_Ambience"; map.ambienceVolume = 0.45f;
            map.randomSoundSets = new[] { "Fnd_Clank" }; map.randomSoundGap = new Vector2(6f, 14f);
            FinishMap(map, AudioReverbPreset.Hallway);
        }

        /// A wall/floor block named so hand taps sound right (Metal / Concrete -> stone).
        /// Its texture keeps a real-world size however long the block is (a box mesh per size, UVs in metres).
        static GameObject BtmBlock(Transform parent, string name, Vector3 localPos, Vector3 size, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.AddComponent<MeshFilter>().sharedMesh = BoxMeshFor(size);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.AddComponent<BoxCollider>().size = size;
            return go;
        }

        static readonly Dictionary<string, Mesh> boxMeshes = new();

        static Mesh BoxMeshFor(Vector3 size)
        {
            string key = "Box_" + size.x.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "x"
                         + size.y.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "x"
                         + size.z.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
            if (boxMeshes.TryGetValue(key, out var m) && m) return m;
            m = BtmMesh(BtmMeshGen.Box(size, 3f), key);
            boxMeshes[key] = m;
            return m;
        }

        static void BuildBlastDoor(Transform parent, Vector3 center, Quaternion rot, int index, float opening, float openH, Material hazard, Material metal, Material redLamp)
        {
            var root = new GameObject("Blast Door " + index).transform;
            root.SetParent(parent, false);
            root.localPosition = center;
            root.localRotation = rot; // forward = along the corridor
            var slabMat = BtmMat("Fnd_BlastDoor", new Color(0.42f, 0.44f, 0.47f), BtmTexture("BTM_Panel"), new Vector2(2, 3), 0.45f, 0.6f);
            var slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            slab.name = "Slab";
            slab.transform.SetParent(root, false);
            slab.transform.localPosition = new Vector3(0, openH / 2f, 0);
            slab.transform.localScale = new Vector3(opening + 0.3f, openH, 0.6f);
            slab.GetComponent<Renderer>().sharedMaterial = slabMat;
            foreach (var z in new[] { -0.31f, 0.31f })
            {   // hazard bands and a number on both faces (children of the slab: they move with it)
                Deco(PrimitiveType.Cube, slab.transform, "Hazard Band", new Vector3(0, -0.42f, z), new Vector3(1f, 0.1f, 0.02f), hazard);
                Deco(PrimitiveType.Cube, slab.transform, "Hazard Band", new Vector3(0, 0.44f, z), new Vector3(1f, 0.06f, 0.02f), hazard);
            }
            var num = BtmSign(root, "Door Number", "B-" + (index + 1), new Vector3(0, openH * 0.6f, 0.32f), Quaternion.identity, 0.7f, new Color(0.95f, 0.8f, 0.2f));
            num.transform.parent.SetParent(slab.transform, true);
            var num2 = BtmSign(root, "Door Number", "B-" + (index + 1), new Vector3(0, openH * 0.6f, -0.32f), Quaternion.Euler(0, 180, 0), 0.7f, new Color(0.95f, 0.8f, 0.2f));
            num2.transform.parent.SetParent(slab.transform, true);

            var door = root.gameObject.AddComponent<BlastDoor>();
            door.doorIndex = index;
            door.slab = slab.transform;
            door.openLift = 7f;
            door.moveSeconds = 1.3f;
            var status = new List<Renderer>();
            foreach (var z in new[] { -1f, 1f })
            {
                // status lamps on the ends of the lintel
                status.Add(Deco(PrimitiveType.Sphere, root, "Status Lamp", new Vector3(-opening / 2f + 0.4f, openH + 0.45f, z * (FndCell / 2f + 0.1f)), Vector3.one * 0.35f, redLamp).GetComponent<Renderer>());
                status.Add(Deco(PrimitiveType.Sphere, root, "Status Lamp", new Vector3(opening / 2f - 0.4f, openH + 0.45f, z * (FndCell / 2f + 0.1f)), Vector3.one * 0.35f, redLamp).GetComponent<Renderer>());
                // the button panel on the end of the pillar, facing people walking up to the door
                var b = new GameObject("Door Button").transform;
                b.SetParent(root, false);
                b.localPosition = new Vector3(z * (opening / 2f + 0.5f), 2.6f, z * (FndCell / 2f + 0.03f));
                b.localRotation = Quaternion.LookRotation(new Vector3(0, 0, z));
                Deco(PrimitiveType.Cube, b, "Hazard Plate", new Vector3(0, 0, -0.01f), new Vector3(0.85f, 1.25f, 0.03f), hazard);
                Deco(PrimitiveType.Cube, b, "Panel", new Vector3(0, -0.05f, 0.005f), new Vector3(0.65f, 0.95f, 0.03f), BtmMat("Fnd_ButtonPanel", new Color(0.12f, 0.12f, 0.13f), null, Vector2.one));
                var cap = Deco(PrimitiveType.Cylinder, b, "Button Cap", new Vector3(0, 0f, 0.06f), new Vector3(0.36f, 0.05f, 0.36f), BtmGlow("Fnd_ButtonRed", new Color(0.85f, 0.08f, 0.05f)), Quaternion.Euler(90, 0, 0));
                var light = Deco(PrimitiveType.Sphere, b, "State Light", new Vector3(0, 0.38f, 0.05f), Vector3.one * 0.14f, redLamp);
                var col = b.gameObject.AddComponent<BoxCollider>();
                col.isTrigger = true;
                col.center = new Vector3(0, 0, 0.1f);
                col.size = new Vector3(0.5f, 0.5f, 0.2f);
                var poke = b.gameObject.AddComponent<PokeButton>();
                poke.cap = cap.transform;
                poke.pressDepth = 0.04f;
                var label = Label(b, "Label", "DOOR B-" + (index + 1), new Vector3(0, -0.36f, 0.03f), 0.08f, Color.white);
                var db = b.gameObject.AddComponent<BlastDoorButton>();
                db.door = door;
                db.stateLight = light.GetComponent<Renderer>();
                db.label = label;
            }
            door.statusLights = status.ToArray();
        }

        // ------------------------------------------------------------------ room furniture
        static void FoundationProps(Transform props, Transform lights, Material hazard, Material panel, Material concrete, Material glass, Material lamp, Material redLamp)
        {
            var steel = BtmMat("Fnd_Steel", new Color(0.4f, 0.42f, 0.45f), null, Vector2.one, 0.5f, 0.7f);
            var darkSteel = BtmMat("Fnd_DarkSteel", new Color(0.16f, 0.17f, 0.18f), null, Vector2.one, 0.4f, 0.6f);
            var white = BtmMat("Fnd_LabWhite", new Color(0.85f, 0.87f, 0.88f), null, Vector2.one, 0.5f);
            var wood = BtmMatSample("Fnd_Wood_Crate", new Color(0.6f, 0.48f, 0.34f), "T_Wood", new Vector2(1, 1));
            var screen = BtmGlow("Fnd_Screen", new Color(0.2f, 0.75f, 0.55f));
            var screenBlue = BtmGlow("Fnd_ScreenBlue", new Color(0.3f, 0.55f, 1f));
            var pipeMat = BtmMat("Fnd_Pipe", new Color(0.35f, 0.3f, 0.22f), null, Vector2.one, 0.4f, 0.5f);
            var liquid = BtmGlow("Fnd_Liquid", new Color(0.15f, 0.9f, 0.6f));
            var rnd = new System.Random(1234);
            float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);

            Vector3 RoomMid(int x0, int y0, int x1, int y1) => (FPos(x0, y0) + FPos(x1, y1)) / 2f;

            // ATRIUM: a catwalk ring at 7 m with stairs, a glass specimen column in the middle, crates and
            // consoles to break up the floor (something to run around and hide behind)
            {
                var mid = RoomMid(6, 6, 12, 10);
                float w = 7 * FndCell, d = 5 * FndCell;
                const float deck = 7f, wide = 2.6f;
                BtmBlock(props, "Metal Catwalk N", mid + new Vector3(0, deck, d / 2f - wide / 2f), new Vector3(w, 0.3f, wide), steel);
                BtmBlock(props, "Metal Catwalk S", mid + new Vector3(0, deck, -d / 2f + wide / 2f), new Vector3(w, 0.3f, wide), steel);
                BtmBlock(props, "Metal Catwalk E", mid + new Vector3(w / 2f - wide / 2f, deck, 0), new Vector3(wide, 0.3f, d - wide * 2), steel);
                BtmBlock(props, "Metal Catwalk W", mid + new Vector3(-w / 2f + wide / 2f, deck, 0), new Vector3(wide, 0.3f, d - wide * 2), steel);
                BtmBlock(props, "Metal Railing", mid + new Vector3(0, deck + 0.6f, d / 2f - wide), new Vector3(w - wide * 2, 1.2f, 0.12f), darkSteel);
                BtmBlock(props, "Metal Railing", mid + new Vector3(0, deck + 0.6f, -d / 2f + wide), new Vector3(w - wide * 2, 1.2f, 0.12f), darkSteel);
                // stairs up the west side (0.5 m steps: the joystick monster can climb them)
                for (int i = 0; i < 14; i++)
                    BtmBlock(props, "Metal Stair", mid + new Vector3(-w / 2f + wide + 0.9f, (i + 1) * 0.5f - 0.25f, -d / 2f + wide + 1.2f + i * 1.15f), new Vector3(1.8f, 0.5f, 1.15f), steel);
                // and down the east side
                for (int i = 0; i < 14; i++)
                    BtmBlock(props, "Metal Stair", mid + new Vector3(w / 2f - wide - 0.9f, (i + 1) * 0.5f - 0.25f, d / 2f - wide - 1.2f - i * 1.15f), new Vector3(1.8f, 0.5f, 1.15f), steel);
                Solid(PrimitiveType.Cylinder, props, "Metal Column Base", mid + new Vector3(0, 0.6f, 0), new Vector3(6f, 0.6f, 6f), darkSteel);
                var tube = Solid(PrimitiveType.Cylinder, props, "Specimen Glass", mid + new Vector3(0, 6f, 0), new Vector3(4.6f, 4.8f, 4.6f), glass);
                Object.DestroyImmediate(tube.GetComponent<Collider>());
                var tc = tube.AddComponent<CapsuleCollider>(); tc.radius = 0.5f; tc.height = 2f;
                Deco(PrimitiveType.Cylinder, props, "Specimen Liquid", mid + new Vector3(0, 5.5f, 0), new Vector3(4.3f, 4.2f, 4.3f), BtmGlass("Fnd_LiquidGlass", new Color(0.1f, 0.8f, 0.5f), 0.3f));
                Deco(PrimitiveType.Capsule, props, "Specimen Silhouette", mid + new Vector3(0, 5.6f, 0), new Vector3(1.6f, 2.6f, 1.2f), BtmMat("Fnd_Silhouette", new Color(0.02f, 0.03f, 0.03f), null, Vector2.one));
                Solid(PrimitiveType.Cylinder, props, "Metal Column Cap", mid + new Vector3(0, 11.2f, 0), new Vector3(5.2f, 0.4f, 5.2f), darkSteel);
                Deco(PrimitiveType.Cylinder, props, "Hazard Ring", mid + new Vector3(0, 0.02f, 0), new Vector3(9f, 0.01f, 9f), hazard);
                BtmLight(lights, "Specimen Glow", mid + new Vector3(0, 4f, 0), new Color(0.2f, 1f, 0.6f), 5f, 16f);
                // cover on the floor: crate stacks and two control consoles
                foreach (var (ox, oz) in new[] { (-11f, 6f), (11f, -6f), (-12f, -7f), (12f, 7f) })
                {
                    Solid(PrimitiveType.Cube, props, "Wood Crate", mid + new Vector3(ox, 1f, oz), Vector3.one * 2f, wood, Quaternion.Euler(0, R(-20, 20), 0));
                    Solid(PrimitiveType.Cube, props, "Wood Crate", mid + new Vector3(ox + 1.6f, 0.75f, oz + 0.5f), Vector3.one * 1.5f, wood, Quaternion.Euler(0, R(-30, 30), 0));
                }
                foreach (var ox in new[] { -6f, 6f })
                {
                    BtmBlock(props, "Metal Console", mid + new Vector3(ox, 0.9f, 0), new Vector3(3.2f, 1.8f, 1.2f), darkSteel);
                    Deco(PrimitiveType.Cube, props, "Console Screen", mid + new Vector3(ox, 1.95f, 0), new Vector3(2.8f, 0.05f, 0.9f), ox < 0 ? screen : screenBlue);
                }
            }

            // STORAGE: tall racks in rows (aisles to hide in), stacked crates
            for (int row = 0; row < 3; row++)
            {
                var p0 = FPos(1.2f, 6.6f + row * 1.6f); var p1 = FPos(3.8f, 6.6f + row * 1.6f);
                var m = (p0 + p1) / 2f;
                float len = (p1 - p0).magnitude;
                for (int sh = 0; sh < 5; sh++)
                    BtmBlock(props, "Metal Shelf", m + new Vector3(0, 0.6f + sh * 2.2f, 0), new Vector3(len, 0.15f, 2.2f), steel);
                foreach (var e in new[] { -0.5f, 0.5f })
                    BtmBlock(props, "Metal Rack Post", m + new Vector3(e * len, 5f, 0), new Vector3(0.2f, 10f, 2.2f), darkSteel);
                for (int cbox = 0; cbox < 6; cbox++)
                {
                    float sz = R(0.9f, 1.6f);
                    Solid(PrimitiveType.Cube, props, "Wood Crate", m + new Vector3(R(-len / 2f + 1, len / 2f - 1), 0.68f + (cbox % 3) * 2.2f + sz / 2f, 0), Vector3.one * sz, wood, Quaternion.Euler(0, R(-10, 10), 0));
                }
            }
            for (int i = 0; i < 8; i++)
            {
                float sz = R(1.2f, 2f);
                var p = FPos(R(1.2f, 3.8f), R(10.1f, 10.4f));
                Solid(PrimitiveType.Cube, props, "Wood Crate", p + Vector3.up * (sz / 2f + (i % 3 == 2 ? sz : 0f)), Vector3.one * sz, wood, Quaternion.Euler(0, R(0, 90), 0));
            }

            // GENERATORS: three big turbines with glowing bands, pipes along the ceiling, a walkway between
            for (int i = 0; i < 3; i++)
            {
                var p = FPos(7.2f + i * 2.3f, 2.2f);
                Solid(PrimitiveType.Cylinder, props, "Metal Generator", p + Vector3.up * 3.5f, new Vector3(5f, 3.5f, 5f), steel);
                Deco(PrimitiveType.Cylinder, props, "Generator Band", p + Vector3.up * 4.5f, new Vector3(5.1f, 0.15f, 5.1f), BtmGlow("Fnd_GenGlow", new Color(1f, 0.55f, 0.15f)));
                Deco(PrimitiveType.Cylinder, props, "Generator Band", p + Vector3.up * 2.2f, new Vector3(5.1f, 0.15f, 5.1f), BtmGlow("Fnd_GenGlow", new Color(1f, 0.55f, 0.15f)));
                Solid(PrimitiveType.Cylinder, props, "Metal Pipe", p + Vector3.up * 9.5f, new Vector3(1f, 3.5f, 1f), pipeMat);
                BtmLight(lights, "Generator Glow", p + Vector3.up * 3f + Vector3.back * 3.2f, new Color(1f, 0.5f, 0.15f), 3f, 9f);
            }
            Solid(PrimitiveType.Cylinder, props, "Metal Pipe", FPos(9f, 1.2f) + Vector3.up * 11.5f, new Vector3(1.2f, 20f, 1.2f), pipeMat, Quaternion.Euler(0, 0, 90));
            for (int i = 0; i < 4; i++)
                BtmBlock(props, "Metal Control Cabinet", FPos(6.4f + i * 2f, 4.35f) + Vector3.up * 1.5f, new Vector3(2.2f, 3f, 1f), darkSteel);

            // LABS: open plan, islands of benches with gaps to run through, specimen tanks, cabinets
            void Lab(int x0, int y0, int x1, int y1)
            {
                for (int y = y0; y < y1; y += 2)
                    for (int x = x0; x < x1; x += 2)
                    {
                        var p = FPos(x + 0.5f, y + 0.5f);
                        BtmBlock(props, "Metal Lab Bench", p + Vector3.up * 1.7f, new Vector3(5f, 0.15f, 2f), white);
                        foreach (var e in new[] { -2.2f, 2.2f }) BtmBlock(props, "Metal Bench Leg", p + new Vector3(e, 0.82f, 0), new Vector3(0.2f, 1.6f, 1.8f), darkSteel);
                        Deco(PrimitiveType.Cube, props, "Monitor", p + new Vector3(R(-1.5f, 1.5f), 2.35f, 0.3f), new Vector3(1.1f, 0.7f, 0.06f), (x + y) % 4 == 0 ? screen : screenBlue);
                        Deco(PrimitiveType.Cylinder, props, "Flask", p + new Vector3(R(-2f, 2f), 2.05f, R(-0.6f, 0.6f)), new Vector3(0.25f, 0.3f, 0.25f), liquid);
                        Deco(PrimitiveType.Cylinder, props, "Flask", p + new Vector3(R(-2f, 2f), 2.05f, R(-0.6f, 0.6f)), new Vector3(0.2f, 0.25f, 0.2f), liquid);
                    }
                // specimen tanks in two corners, cabinets along a wall
                foreach (var t in new[] { FPos(x1, y0), FPos(x0, y1) })
                {
                    Solid(PrimitiveType.Cylinder, props, "Metal Tank Base", t + Vector3.up * 0.3f, new Vector3(3f, 0.3f, 3f), darkSteel);
                    Deco(PrimitiveType.Cylinder, props, "Tank Liquid", t + Vector3.up * 3f, new Vector3(2.6f, 2.4f, 2.6f), BtmGlass("Fnd_LiquidGlass", new Color(0.1f, 0.8f, 0.5f), 0.3f));
                    Solid(PrimitiveType.Cylinder, props, "Tank Glass", t + Vector3.up * 3f, new Vector3(2.8f, 2.6f, 2.8f), glass);
                    Deco(PrimitiveType.Sphere, props, "Specimen Shape", t + Vector3.up * 3.2f, new Vector3(0.9f, 1.4f, 0.8f), BtmMat("Fnd_Silhouette", new Color(0.02f, 0.03f, 0.03f), null, Vector2.one));
                    BtmLight(lights, "Tank Glow", t + Vector3.up * 4f, new Color(0.2f, 1f, 0.6f), 2.5f, 8f);
                }
                for (int i = 0; i < 5; i++)
                    BtmBlock(props, "Metal Cabinet", FPos(x0 + 1.2f + i * 0.5f, y0) + new Vector3(0, 1.6f, FndCell / 2f - 0.55f), new Vector3(2.6f, 3.2f, 0.9f), i % 2 == 0 ? steel : white);
            }
            Lab(1, 1, 4, 4);
            Lab(1, 12, 4, 14);

            // CONTAINMENT: a row of glass cells along the east wall (one smashed open), numbered
            for (int i = 0; i < 5; i++)
            {
                var p = FPos(17, 6 + i) + new Vector3(0.5f, 0, 0);
                bool broken = i == 2;
                BtmBlock(props, "Concrete Cell Wall", p + new Vector3(0, 3.5f, 2.9f), new Vector3(5f, 7f, 0.3f), concrete);
                if (!broken) BtmBlock(props, "Containment Glass", p + new Vector3(-2.5f, 3.5f, 0), new Vector3(0.15f, 7f, 5.6f), glass);
                else
                {
                    BtmBlock(props, "Containment Glass", p + new Vector3(-2.5f, 3.5f, -2f), new Vector3(0.15f, 7f, 1.5f), glass);
                    BtmBlock(props, "Containment Glass", p + new Vector3(-2.5f, 5.5f, 1.8f), new Vector3(0.15f, 3f, 2f), glass);
                    for (int sh = 0; sh < 6; sh++) Deco(PrimitiveType.Cube, props, "Glass Shard", p + new Vector3(R(-4.5f, -2.6f), 0.05f, R(-2, 2)), new Vector3(R(0.2f, 0.6f), 0.04f, R(0.2f, 0.5f)), glass, Quaternion.Euler(0, R(0, 180), 0));
                }
                BtmBlock(props, "Concrete Cell Header", p + new Vector3(0, 7.4f, 0), new Vector3(5f, 0.8f, 6f), concrete);
                BtmSign(props, "Cell Number", "CELL 0" + (i + 1), p + new Vector3(-2.52f, 7.4f, 0), Quaternion.LookRotation(Vector3.left), 0.4f, new Color(1f, 0.85f, 0.3f));
                Deco(PrimitiveType.Cube, props, "Cell Lamp", p + new Vector3(0, 6.95f, 0), new Vector3(0.4f, 0.08f, 2f), broken ? redLamp : lamp);
            }
            BtmBlock(props, "Concrete Cell Wall", FPos(17, 6) + new Vector3(0.5f, 3.5f, -2.9f + FndCell), new Vector3(5f, 7f, 0.3f), concrete);

            // OBSERVATION: desks with screens facing the glass (north), chairs
            for (int i = 0; i < 3; i++)
            {
                var p = FPos(14.6f + i * 1.4f, 12) + new Vector3(0, 0, 1.2f);
                BtmBlock(props, "Metal Desk", p + Vector3.up * 1.5f, new Vector3(4f, 0.12f, 1.4f), darkSteel);
                BtmBlock(props, "Metal Desk Base", p + Vector3.up * 0.72f, new Vector3(3.6f, 1.45f, 0.2f), darkSteel);
                Deco(PrimitiveType.Cube, props, "Monitor", p + new Vector3(-0.8f, 2.1f, 0.2f), new Vector3(1.1f, 0.65f, 0.06f), screenBlue);
                Deco(PrimitiveType.Cube, props, "Monitor", p + new Vector3(0.8f, 2.1f, 0.2f), new Vector3(1.1f, 0.65f, 0.06f), screen);
                Solid(PrimitiveType.Cylinder, props, "Metal Chair", p + new Vector3(0, 0.5f, -1.6f), new Vector3(0.9f, 0.5f, 0.9f), steel);
            }

            // BREAK ROOM (survivors start here): a security checkpoint at the west end (booth, scanner arches),
            // tables, benches, lockers to hide behind, a vending machine
            {
                var cp = FPos(7, 13);
                BtmBlock(props, "Metal Booth Wall", cp + new Vector3(-1.6f, 1.2f, -5.2f), new Vector3(4f, 2.4f, 0.2f), steel);
                BtmBlock(props, "Booth Glass", cp + new Vector3(-1.6f, 3.6f, -5.2f), new Vector3(4f, 2.4f, 0.12f), glass);
                BtmBlock(props, "Metal Booth Roof", cp + new Vector3(-1.6f, 4.9f, -6.4f), new Vector3(4.4f, 0.2f, 2.6f), darkSteel);
                Deco(PrimitiveType.Cube, props, "Monitor", cp + new Vector3(-1.6f, 2.3f, -6.3f), new Vector3(1f, 0.6f, 0.06f), screen);
                foreach (var x in new[] { -1.6f, 1.8f })
                {
                    var at = FPos(7, 12) + new Vector3(x, 0, 1.2f);
                    BtmBlock(props, "Metal Scanner", at + new Vector3(-1.1f, 2.5f, 0), new Vector3(0.4f, 5f, 0.8f), darkSteel);
                    BtmBlock(props, "Metal Scanner", at + new Vector3(1.1f, 2.5f, 0), new Vector3(0.4f, 5f, 0.8f), darkSteel);
                    BtmBlock(props, "Metal Scanner", at + new Vector3(0, 5.1f, 0), new Vector3(2.6f, 0.4f, 0.8f), darkSteel);
                    Deco(PrimitiveType.Cube, props, "Scanner Light", at + new Vector3(0, 4.85f, -0.41f), new Vector3(2f, 0.08f, 0.02f), redLamp);
                }
                Deco(PrimitiveType.Cube, props, "Hazard Floor", FPos(7, 12) + new Vector3(0, 0.015f, 2.6f), new Vector3(10f, 0.02f, 0.8f), hazard);
                BtmSign(props, "Checkpoint Sign", "SECURITY CHECKPOINT", FPos(7, 12) + new Vector3(0, 7.6f, FndCell / 2f - 0.05f), Quaternion.LookRotation(Vector3.back), 0.35f, new Color(1f, 0.3f, 0.2f));
            }
            for (int i = 0; i < 3; i++)
            {
                var p = FPos(9.5f + i * 1.1f, 13.6f);
                BtmBlock(props, "Wood Table", p + Vector3.up * 1.4f, new Vector3(2.4f, 0.12f, 4f), wood);
                BtmBlock(props, "Metal Table Leg", p + Vector3.up * 0.7f, new Vector3(0.3f, 1.4f, 0.3f), darkSteel);
                foreach (var x in new[] { -1.8f, 1.8f }) BtmBlock(props, "Wood Bench", p + new Vector3(x, 0.8f, 0), new Vector3(0.7f, 0.12f, 4f), wood);
            }
            for (int i = 0; i < 8; i++) // lockers along the south wall
                BtmBlock(props, "Metal Locker", FPos(8.6f + i * 0.27f, 14) + new Vector3(0, 2.3f, -FndCell / 2f + 0.8f), new Vector3(1.55f, 4.6f, 1.2f), i % 2 == 0 ? steel : darkSteel);
            BtmBlock(props, "Metal Vending Machine", FPos(12.4f, 12.3f) + Vector3.up * 2.2f, new Vector3(1.6f, 4.4f, 2f), darkSteel);
            Deco(PrimitiveType.Cube, props, "Vending Glow", FPos(12.4f, 12.3f) + new Vector3(-0.81f, 2.6f, 0), new Vector3(0.02f, 2.6f, 1.5f), screenBlue);
            BtmSign(props, "Break Room Sign", "STAFF BREAK ROOM\nshelter here", FPos(10, 12) + new Vector3(0, 7.2f, FndCell / 2f - 0.05f), Quaternion.LookRotation(Vector3.back), 0.35f, new Color(0.9f, 0.95f, 1f));

            // SPECIMEN CELL (the monster starts here): claw gouges, a torn restraint frame, warning text
            {
                var mid = RoomMid(14, 1, 17, 4);
                for (int i = 0; i < 9; i++)
                    Deco(PrimitiveType.Cube, props, "Claw Gouge", mid + new Vector3(-11.65f, R(2f, 7f), R(-9f, 9f)), new Vector3(0.05f, R(1.2f, 2.5f), 0.12f), BtmMat("Fnd_Gouge", new Color(0.05f, 0.04f, 0.04f), null, Vector2.one), Quaternion.Euler(R(-30, 30), 0, 0));
                BtmBlock(props, "Metal Restraint Frame", mid + new Vector3(0, 3.5f, 9.5f), new Vector3(5f, 7f, 0.4f), darkSteel);
                Solid(PrimitiveType.Cylinder, props, "Metal Chain", mid + new Vector3(-1.6f, 5f, 8.6f), new Vector3(0.2f, 1.6f, 0.2f), steel, Quaternion.Euler(25, 0, 10));
                Solid(PrimitiveType.Cylinder, props, "Metal Chain", mid + new Vector3(1.6f, 5f, 8.6f), new Vector3(0.2f, 1.6f, 0.2f), steel, Quaternion.Euler(25, 0, -10));
                BtmSign(props, "Specimen Sign", "SPECIMEN 07\nDO NOT OPEN", mid + new Vector3(0, 8.4f, 11.65f), Quaternion.LookRotation(Vector3.back), 0.5f, new Color(1f, 0.2f, 0.1f));
            }

            // MAINTENANCE: pipes along both walls make the tunnels tight, grates underfoot
            for (int y = 0; y < FndH; y++)
                for (int x = 0; x < FndW; x++)
                {
                    if (fnd[x, y] != 'm') continue;
                    var p = FPos(x, y);
                    bool ew = FAt(x + 1, y) == 'm' || FAt(x - 1, y) == 'm' || FAt(x + 1, y) == 'd' || FAt(x - 1, y) == 'd';
                    var rot = ew ? Quaternion.Euler(0, 0, 90) : Quaternion.Euler(90, 0, 0);
                    var side = ew ? Vector3.forward : Vector3.right;
                    foreach (var s in new[] { -1f, 1f })
                    {
                        Solid(PrimitiveType.Cylinder, props, "Metal Pipe", p + side * s * 2.3f + Vector3.up * 1.2f, new Vector3(1f, FndCell / 2f, 1f), pipeMat, rot);
                        Solid(PrimitiveType.Cylinder, props, "Metal Pipe", p + side * s * 2.5f + Vector3.up * 3.6f, new Vector3(0.6f, FndCell / 2f, 0.6f), steel, rot);
                    }
                    Deco(PrimitiveType.Cube, props, "Floor Grate", p + Vector3.up * 0.02f, new Vector3(2.5f, 0.03f, 2.5f), darkSteel);
                }
        }
    }
}
