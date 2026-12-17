// Snowman Imprection - Broodpincer surface map
// The spider doesn't use the NavMesh (a NavMesh only covers floors). Instead each spider builds its own
// map of ONE deep mine level when the game starts: a web of points stuck to the floor, the walls and the
// ceiling of every room and tunnel on that level, with links between points it can crawl between.
//
// How it is built (all from raycasts against the map's colliders, so it follows whatever the map is):
//   * Rooms are the level's "Patrol_Deep<level>_<i><j>" markers (one in the middle of every room).
//     Each room gets a 3x3 grid of floor points, a 3x3 grid of ceiling points, and points low and high
//     on all 4 walls. Floor and ceiling points over a drop-shaft hole are left out, and so are links that
//     cross a hole or go through a ladder, crate or post, so the spider can never fall down a shaft or
//     climb up one into another level.
//   * Tunnels are found by looking out of each room's wall openings for the next room of the SAME level.
//     Each tunnel gets a row of floor points and a row of ceiling points. Its ceiling joins the room's
//     ceiling over the lip above the tunnel mouth.
//   * Nothing outside these rooms and tunnels is ever added, so the spider's whole world is its level.
//
// Pathfinding: Dijkstra over the points (a few hundred per level) with per-surface costs, so a plan can
// prefer the ceiling or the floor. Route planning on the room level finds the shortest or the LONGEST
// room-to-room route (no room visited twice) for the slow roundabout hunt.

using System.Collections.Generic;
using UnityEngine;

namespace SnowmanImprection.Monsters
{
    public class SpiderSurfaceGraph
    {
        public enum Surface : byte { Floor, Wall, Ceiling }

        public class Node
        {
            public int id;
            public Vector3 pos;      // on the surface (where the spider's feet go)
            public Vector3 normal;   // away from the surface (the spider's "up" here)
            public Surface surface;
            public int area;         // index into areas (a room or a tunnel)
            public readonly List<int> links = new();
        }

        public class Area
        {
            public int id;
            public bool isRoom;
            public string name;
            public Vector3 center;   // rooms: middle of the floor
            public Bounds box;       // anything inside this is "in" the area
            public int roomA = -1, roomB = -1; // tunnels: the rooms at each end
            public float floorY, ceilY;
        }

        public readonly List<Node> nodes = new();
        public readonly List<Area> areas = new();
        public readonly List<List<int>> roomLinks = new();          // room index -> neighbouring room indices
        public readonly Dictionary<long, int> tunnelBetween = new(); // (roomA, roomB) -> tunnel area index
        public int RoomCount { get; private set; }
        public bool IsValid => RoomCount > 0 && nodes.Count > 0;
        public Bounds LevelBounds { get; private set; }

        // ---- build settings ----
        public LayerMask mask;
        public float wallProbeAbove = 9.5f;   // rooms are measured this high above the marker (above tunnel openings)
        public float edgeMargin = 3f;         // grid points sit this far in from the walls
        public float wallLow = 3f, wallHigh = 3f; // wall points: above the floor / below the ceiling
        public float tunnelStep = 6f;

        static readonly Vector3[] Sides = { Vector3.right, Vector3.left, Vector3.forward, Vector3.back };

        class RoomProbe
        {
            public Vector3 c; public float floorY, ceilY; public float[] half = new float[4]; // per side
            public float a; // grid offset
            public int[,] floorGrid = new int[3, 3], ceilGrid = new int[3, 3];
            public int[,,] wall = new int[4, 3, 2]; // side, lateral (-a,0,+a), low/high
        }

        static long Key(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;

        // ================================================================== build

        public static SpiderSurfaceGraph Build(IList<Transform> roomMarkers, LayerMask mask)
        {
            var g = new SpiderSurfaceGraph { mask = mask };
            g.BuildNow(roomMarkers);
            return g;
        }

        void BuildNow(IList<Transform> markers)
        {
            var rooms = new List<RoomProbe>();
            foreach (var m in markers)
            {
                if (!m) continue;
                var r = ProbeRoom(m.position);
                if (r == null) { Debug.LogWarning("[Broodpincer] Couldn't measure room " + m.name + " (no walls found around it). Skipped."); continue; }
                var area = new Area
                {
                    id = areas.Count, isRoom = true, name = m.name, center = new Vector3(r.c.x, r.floorY, r.c.z),
                    floorY = r.floorY, ceilY = r.ceilY,
                };
                float minX = r.c.x - r.half[1], maxX = r.c.x + r.half[0], minZ = r.c.z - r.half[3], maxZ = r.c.z + r.half[2];
                area.box = new Bounds(new Vector3((minX + maxX) * 0.5f, (r.floorY + r.ceilY) * 0.5f, (minZ + maxZ) * 0.5f),
                                      new Vector3(maxX - minX + 0.4f, r.ceilY - r.floorY + 2f, maxZ - minZ + 0.4f));
                areas.Add(area);
                roomLinks.Add(new List<int>());
                rooms.Add(r);
            }
            RoomCount = areas.Count;
            for (int i = 0; i < rooms.Count; i++) AddRoomNodes(i, rooms[i]);
            for (int i = 0; i < rooms.Count; i++) AddTunnels(i, rooms);

            if (areas.Count > 0)
            {
                var b = areas[0].box;
                foreach (var a in areas) b.Encapsulate(a.box);
                LevelBounds = b;
            }
        }

        RoomProbe ProbeRoom(Vector3 marker)
        {
            var r = new RoomProbe();
            // walls: measured high up, above the tunnel openings, so every side has wall there. Several rays per
            // side and the furthest hit wins, so a ladder, a web strand or a lamp in the way doesn't shrink the room.
            for (int s = 0; s < 4; s++)
            {
                var lat = Lateral(s);
                float far = -1f;
                foreach (float up in new[] { wallProbeAbove - 1f, wallProbeAbove })
                foreach (float side in new[] { -3f, 0f, 3f })
                    if (Physics.Raycast(marker + Vector3.up * up + lat * side, Sides[s], out var hit, 60f, mask, QueryTriggerInteraction.Ignore))
                        far = Mathf.Max(far, hit.distance);
                if (far < 0f) return null;
                r.half[s] = far;
            }
            // true centre between the walls
            var c = marker;
            c.x += (r.half[0] - r.half[1]) * 0.5f; c.z += (r.half[2] - r.half[3]) * 0.5f;
            float hx = (r.half[0] + r.half[1]) * 0.5f, hz = (r.half[2] + r.half[3]) * 0.5f;
            r.half[0] = r.half[1] = hx; r.half[2] = r.half[3] = hz;
            r.c = c;
            r.a = Mathf.Max(1f, Mathf.Min(hx, hz) - edgeMargin);

            // floor and ceiling: measured away from the middle (the middle may be a drop-shaft hole)
            var floors = new List<float>(); var ceils = new List<float>();
            foreach (var o in new[] { new Vector3(hx * 0.5f, 0, hz * 0.5f), new Vector3(-hx * 0.5f, 0, hz * 0.5f), new Vector3(hx * 0.5f, 0, -hz * 0.5f), new Vector3(-hx * 0.5f, 0, -hz * 0.5f) })
            {
                if (Physics.Raycast(c + o + Vector3.up * 0.5f, Vector3.down, out var f, 6f, mask, QueryTriggerInteraction.Ignore)) floors.Add(f.point.y);
                if (Physics.Raycast(c + o + Vector3.up * 0.5f, Vector3.up, out var u, 40f, mask, QueryTriggerInteraction.Ignore)) ceils.Add(u.point.y);
            }
            r.floorY = floors.Count > 0 ? Median(floors) : marker.y - 1f;
            r.ceilY = ceils.Count > 0 ? Median(ceils) : r.floorY + 14f;
            if (r.ceilY - r.floorY < 4f) return null;
            return r;
        }

        static float Median(List<float> v) { v.Sort(); return v[v.Count / 2]; }

        int AddNode(Vector3 pos, Vector3 normal, Surface s, int area)
        {
            var n = new Node { id = nodes.Count, pos = pos, normal = normal.normalized, surface = s, area = area };
            nodes.Add(n);
            return n.id;
        }

        void AddRoomNodes(int ri, RoomProbe r)
        {
            float a = r.a;
            for (int i = 0; i < 3; i++)
            for (int j = 0; j < 3; j++)
            {
                r.floorGrid[i, j] = r.ceilGrid[i, j] = -1;
                var p = new Vector3(r.c.x + (i - 1) * a, 0, r.c.z + (j - 1) * a);
                // floor point (missing over a hole: the ray finds nothing near the floor height)
                p.y = r.floorY + 2f;
                if (Physics.Raycast(p, Vector3.down, out var f, 4f, mask, QueryTriggerInteraction.Ignore) && f.normal.y > 0.6f)
                    r.floorGrid[i, j] = AddNode(f.point, Vector3.up, Surface.Floor, ri);
                p.y = r.ceilY - 2f;
                if (Physics.Raycast(p, Vector3.up, out var u, 4f, mask, QueryTriggerInteraction.Ignore) && u.normal.y < -0.6f)
                    r.ceilGrid[i, j] = AddNode(u.point, Vector3.down, Surface.Ceiling, ri);
            }
            // wall points: 3 columns (left, middle, right) x 2 heights on each wall.
            // The middle low point is missing where a tunnel opens; the middle high one sits on the lip above it.
            for (int s = 0; s < 4; s++)
            {
                var lat = Lateral(s);
                for (int l = 0; l < 3; l++)
                for (int h = 0; h < 2; h++)
                {
                    r.wall[s, l, h] = -1;
                    float y = h == 0 ? r.floorY + wallLow : r.ceilY - wallHigh;
                    var from = new Vector3(r.c.x, y, r.c.z) + lat * ((l - 1) * a);
                    if (Physics.Raycast(from, Sides[s], out var w, r.half[s] + 1.5f, mask, QueryTriggerInteraction.Ignore)
                        && Vector3.Dot(w.normal, -Sides[s]) > 0.7f && w.distance > r.half[s] - 1.5f)
                        r.wall[s, l, h] = AddNode(w.point, -Sides[s], Surface.Wall, ri);
                }
            }

            // ---- links inside the room
            for (int i = 0; i < 3; i++)
            for (int j = 0; j < 3; j++)
            for (int di = -1; di <= 1; di++)
            for (int dj = 0; dj <= 1; dj++)
            {
                if (dj == 0 && di <= 0) continue; // each pair once
                int i2 = i + di, j2 = j + dj;
                if (i2 < 0 || i2 > 2 || j2 > 2) continue;
                TryLink(r.floorGrid[i, j], r.floorGrid[i2, j2]);
                TryLink(r.ceilGrid[i, j], r.ceilGrid[i2, j2]);
            }
            for (int s = 0; s < 4; s++)
            {
                for (int l = 0; l < 3; l++)
                {
                    TryLink(r.wall[s, l, 0], r.wall[s, l, 1]);                 // up the wall
                    if (l < 2) { TryLink(r.wall[s, l, 0], r.wall[s, l + 1, 0]); TryLink(r.wall[s, l, 1], r.wall[s, l + 1, 1]); } // along it
                    GridEdge(s, l, out int gi, out int gj);
                    TryLink(r.floorGrid[gi, gj], r.wall[s, l, 0]);              // floor -> bottom of the wall
                    TryLink(r.ceilGrid[gi, gj], r.wall[s, l, 1]);               // top of the wall -> ceiling
                }
            }
            // round the vertical corners (wall to the wall beside it)
            for (int s = 0; s < 4; s++)
            for (int t = 0; t < 4; t++)
            {
                if (s >= t || Mathf.Abs(Vector3.Dot(Sides[s], Sides[t])) > 0.5f) continue;
                for (int l = 0; l < 3; l += 2)
                for (int l2 = 0; l2 < 3; l2 += 2)
                for (int h = 0; h < 2; h++)
                {
                    int x = r.wall[s, l, h], y = r.wall[t, l2, h];
                    if (x >= 0 && y >= 0 && Vector3.Distance(nodes[x].pos, nodes[y].pos) < 2.2f * edgeMargin) TryLink(x, y);
                }
            }
        }

        static Vector3 Lateral(int side) => side < 2 ? Vector3.forward : Vector3.right;

        /// The floor/ceiling grid cell next to wall column l of side s.
        static void GridEdge(int s, int l, out int gi, out int gj)
        {
            switch (s)
            {
                case 0: gi = 2; gj = l; break;  // +x wall, lateral = z
                case 1: gi = 0; gj = l; break;  // -x
                case 2: gi = l; gj = 2; break;  // +z wall, lateral = x
                default: gi = l; gj = 0; break; // -z
            }
        }

        void AddTunnels(int ri, List<RoomProbe> rooms)
        {
            var r = rooms[ri];
            for (int s = 0; s < 4; s++)
            {
                var d = Sides[s];
                // an opening if any of 3 low rays gets through the wall (a ladder in the room can block one of them)
                bool open = false;
                foreach (float side in new[] { -2.5f, 0f, 2.5f })
                    if (!Physics.Raycast(new Vector3(r.c.x, r.floorY + 3f, r.c.z) + Lateral(s) * side, d, r.half[s] + 1.5f, mask, QueryTriggerInteraction.Ignore)) open = true;
                if (!open) continue; // solid wall: no tunnel this way
                // the next room of THIS level straight through the opening
                int best = -1; float bestAlong = float.MaxValue;
                for (int q = 0; q < rooms.Count; q++)
                {
                    if (q == ri) continue;
                    var to = rooms[q].c - r.c;
                    float along = Vector3.Dot(to, d);
                    var side = to - d * along; side.y = 0f;
                    if (along <= r.half[s] || along > 120f || side.magnitude > 4f || Mathf.Abs(rooms[q].floorY - r.floorY) > 6f) continue;
                    if (along < bestAlong) { bestAlong = along; best = q; }
                }
                if (best < 0 || tunnelBetween.ContainsKey(Key(ri, best))) continue;
                // check it really is one open tunnel: clear air from this mouth to the other room's mouth
                var other = rooms[best];
                var mouthA = new Vector3(r.c.x, r.floorY + 3f, r.c.z) + d * (r.half[s] + 1f);
                var mouthB = new Vector3(other.c.x, other.floorY + 3f, other.c.z) - d * (other.half[s ^ 1] + 1f);
                if (Physics.Linecast(mouthA, mouthB, mask, QueryTriggerInteraction.Ignore)) continue;
                BuildTunnel(ri, r, s, best, other);
            }
        }

        void BuildTunnel(int ri, RoomProbe r, int s, int qi, RoomProbe q)
        {
            var d = Sides[s];
            int qs = s ^ 1; // the opposite side index (0<->1, 2<->3)
            var start = new Vector3(r.c.x, 0, r.c.z) + d * (r.half[s] + 1f);
            var end = new Vector3(q.c.x, 0, q.c.z) - d * (q.half[qs] + 1f);
            // keep the tunnel's line straight from this room's middle
            var lat = Lateral(s);
            end -= lat * Vector3.Dot(end - start, lat);
            float len = Vector3.Distance(start, end);
            int steps = Mathf.Max(1, Mathf.CeilToInt(len / tunnelStep));

            var area = new Area { id = areas.Count, isRoom = false, name = areas[ri].name + " <-> " + areas[qi].name, roomA = ri, roomB = qi };
            int ai = area.id;
            areas.Add(area);
            var floorRow = new List<int>(); var ceilRow = new List<int>();
            float minY = float.MaxValue, maxY = float.MinValue;
            for (int k = 0; k <= steps; k++)
            {
                float t = (float)k / steps;
                var p = Vector3.Lerp(start, end, t);
                float fy = Mathf.Lerp(r.floorY, q.floorY, t);
                int fn = -1, cn = -1;
                if (Physics.Raycast(new Vector3(p.x, fy + 3f, p.z), Vector3.down, out var f, 6f, mask, QueryTriggerInteraction.Ignore) && f.normal.y > 0.6f)
                { fn = AddNode(f.point, Vector3.up, Surface.Floor, ai); minY = Mathf.Min(minY, f.point.y); }
                if (Physics.Raycast(new Vector3(p.x, fy + 3f, p.z), Vector3.up, out var u, 20f, mask, QueryTriggerInteraction.Ignore) && u.normal.y < -0.6f)
                { cn = AddNode(u.point, Vector3.down, Surface.Ceiling, ai); maxY = Mathf.Max(maxY, u.point.y); }
                floorRow.Add(fn); ceilRow.Add(cn);
                if (k > 0) { TryLink(floorRow[k - 1], fn); TryLink(ceilRow[k - 1], cn); }
            }
            if (minY == float.MaxValue) minY = Mathf.Min(r.floorY, q.floorY);
            if (maxY == float.MinValue) maxY = minY + 9f;
            area.floorY = minY; area.ceilY = maxY;

            // tunnel width, measured at the mouth
            var mid = new Vector3(start.x, minY + 3f, start.z);
            float wl = Physics.Raycast(mid, lat, out var wa, 15f, mask, QueryTriggerInteraction.Ignore) ? wa.distance : 6f;
            float wr = Physics.Raycast(mid, -lat, out var wb, 15f, mask, QueryTriggerInteraction.Ignore) ? wb.distance : 6f;
            var c = (start + end) * 0.5f;
            var size = d * (len + 2f) + lat * (wl + wr + 0.4f);
            area.box = new Bounds(new Vector3(c.x, (minY + maxY) * 0.5f, c.z), new Vector3(Mathf.Abs(size.x), maxY - minY + 2f, Mathf.Abs(size.z)));
            area.center = new Vector3(c.x, minY, c.z);

            // join the tunnel to both rooms
            JoinMouth(r, s, floorRow[0], ceilRow[0], ai);
            JoinMouth(q, qs, floorRow[steps], ceilRow[steps], ai);

            tunnelBetween[Key(ri, qi)] = ai;
            roomLinks[ri].Add(qi); roomLinks[qi].Add(ri);
        }

        void JoinMouth(RoomProbe r, int s, int tunnelFloor, int tunnelCeil, int tunnelArea)
        {
            // floor: the tunnel floor runs straight onto the room floor
            for (int l = 0; l < 3; l++)
            {
                GridEdge(s, l, out int gi, out int gj);
                TryLink(tunnelFloor, r.floorGrid[gi, gj]);
            }
            // ceiling: round the lip of the mouth (tunnel ceiling -> lip corner -> room wall above the mouth -> room ceiling)
            int lip = r.wall[s, 1, 1];
            if (tunnelCeil < 0 || lip < 0) return;
            var d = Sides[s];
            var tc = nodes[tunnelCeil];
            var wallPlane = new Vector3(r.c.x, 0, r.c.z) + d * r.half[s];
            var cornerNormal = (Vector3.down - d).normalized;
            var cornerPos = new Vector3(wallPlane.x, tc.pos.y, wallPlane.z);
            cornerPos += Lateral(s) * Vector3.Dot(tc.pos - cornerPos, Lateral(s)); // in line with the tunnel
            int corner = AddNode(cornerPos + cornerNormal * 0.15f, cornerNormal, Surface.Wall, tunnelArea);
            Link(tunnelCeil, corner);
            Link(corner, lip);
        }

        // ---- links (checked so a link never crosses a hole or goes through something solid)

        void TryLink(int a, int b)
        {
            if (a < 0 || b < 0 || a == b) return;
            var na = nodes[a]; var nb = nodes[b];
            if (Vector3.Dot(na.normal, nb.normal) > 0.9f)
            {
                // same surface: solid under every part of the link, and nothing in the way just above it
                var n = na.normal;
                for (int k = 1; k <= 3; k++)
                {
                    var p = Vector3.Lerp(na.pos, nb.pos, k / 4f);
                    if (!Physics.Raycast(p + n * 1.2f, -n, out var h, 2.6f, mask, QueryTriggerInteraction.Ignore) || Vector3.Dot(h.normal, n) < 0.6f) return;
                }
                if (Physics.Linecast(na.pos + n * 1.0f, nb.pos + n * 1.0f, mask, QueryTriggerInteraction.Ignore)) return;
            }
            else
            {
                // inside corner (floor to wall, wall to ceiling): clear air between them
                if (Physics.Linecast(na.pos + na.normal * 0.5f, nb.pos + nb.normal * 0.5f, mask, QueryTriggerInteraction.Ignore)) return;
            }
            Link(a, b);
        }

        void Link(int a, int b)
        {
            if (!nodes[a].links.Contains(b)) nodes[a].links.Add(b);
            if (!nodes[b].links.Contains(a)) nodes[b].links.Add(a);
        }

        // ================================================================== queries

        /// Which room or tunnel a point is in (-1 = not on this level).
        public int AreaOf(Vector3 p)
        {
            for (int i = 0; i < areas.Count; i++) if (areas[i].box.Contains(p)) return i;
            return -1;
        }

        public bool OnLevel(Vector3 p) => AreaOf(p) >= 0;

        /// The room an area belongs to (a tunnel counts as the end room nearer to p).
        public int RoomOf(int area, Vector3 p)
        {
            if (area < 0) return -1;
            var a = areas[area];
            if (a.isRoom) return area;
            return (Flat(p - areas[a.roomA].center).sqrMagnitude <= Flat(p - areas[a.roomB].center).sqrMagnitude) ? a.roomA : a.roomB;
        }

        public int NearestNode(Vector3 p, System.Func<Node, bool> filter = null)
        {
            int best = -1; float bd = float.MaxValue;
            foreach (var n in nodes)
            {
                if (filter != null && !filter(n)) continue;
                float d = (n.pos - p).sqrMagnitude;
                if (d < bd) { bd = d; best = n.id; }
            }
            return best;
        }

        // ---- rooms: shortest and longest routes

        public List<int> ShortestRoomRoute(int from, int to)
        {
            if (from < 0 || to < 0) return null;
            var prev = new int[RoomCount]; for (int i = 0; i < prev.Length; i++) prev[i] = -2;
            var q = new Queue<int>(); q.Enqueue(from); prev[from] = -1;
            while (q.Count > 0)
            {
                int c = q.Dequeue();
                if (c == to) break;
                foreach (var n in roomLinks[c]) if (prev[n] == -2) { prev[n] = c; q.Enqueue(n); }
            }
            if (prev[to] == -2) return null;
            var route = new List<int>();
            for (int c = to; c != -1; c = prev[c]) route.Add(c);
            route.Reverse();
            return route;
        }

        public int RoomHops(int from, int to) { var r = ShortestRoomRoute(from, to); return r == null ? int.MaxValue : r.Count - 1; }

        /// The longest way from one room to another without entering any room twice (searches every
        /// route; a level has 16 rooms so this is quick, and the search stops early if it gets too big).
        public List<int> LongestRoomRoute(int from, int to, int budget = 200000)
        {
            if (from < 0 || to < 0) return null;
            if (from == to) return new List<int> { from };
            var best = new List<int>(); var cur = new List<int>(); var used = new bool[RoomCount];
            int steps = 0;
            void Dfs(int c)
            {
                if (++steps > budget) return;
                cur.Add(c); used[c] = true;
                if (c == to) { if (cur.Count > best.Count) { best.Clear(); best.AddRange(cur); } }
                else
                    foreach (var n in roomLinks[c])
                        if (!used[n]) Dfs(n);
                cur.RemoveAt(cur.Count - 1); used[c] = false;
            }
            Dfs(from);
            return best.Count > 0 ? best : ShortestRoomRoute(from, to);
        }

        public int TunnelBetween(int roomA, int roomB) => tunnelBetween.TryGetValue(Key(roomA, roomB), out var t) ? t : -1;

        /// The areas a room route passes through: its rooms and the tunnels between them.
        public bool[] AreasOfRoute(List<int> route)
        {
            var allowed = new bool[areas.Count];
            if (route == null) return allowed;
            for (int i = 0; i < route.Count; i++)
            {
                allowed[route[i]] = true;
                if (i > 0) { int t = TunnelBetween(route[i - 1], route[i]); if (t >= 0) allowed[t] = true; }
            }
            return allowed;
        }

        // ---- points: Dijkstra

        public struct Costs
        {
            public float floor, wall, ceiling;
            public static Costs Even => new Costs { floor = 1f, wall = 1f, ceiling = 1f };
            public float Of(Surface s) => s == Surface.Floor ? floor : s == Surface.Ceiling ? ceiling : wall;
        }

        float[] dist; int[] prev;

        /// Distances from a set of start points (with their starting costs) to every point. allowed = areas
        /// it may pass through (null = all of the level).
        public void Run(List<(int node, float cost)> starts, Costs costs, bool[] allowed)
        {
            int n = nodes.Count;
            if (dist == null || dist.Length != n) { dist = new float[n]; prev = new int[n]; }
            for (int i = 0; i < n; i++) { dist[i] = float.MaxValue; prev[i] = -1; }
            var heap = new MinHeap();
            foreach (var (node, cost) in starts)
                if (cost < dist[node]) { dist[node] = cost; heap.Push(node, cost); }
            while (heap.Count > 0)
            {
                heap.Pop(out int c, out float dc);
                if (dc > dist[c]) continue;
                var nc = nodes[c];
                foreach (var m in nc.links)
                {
                    var nm = nodes[m];
                    if (allowed != null && !allowed[nm.area]) continue;
                    float w = Vector3.Distance(nc.pos, nm.pos) * Mathf.Max(0.05f, (costs.Of(nc.surface) + costs.Of(nm.surface)) * 0.5f);
                    float nd = dc + w;
                    if (nd < dist[m]) { dist[m] = nd; prev[m] = c; heap.Push(m, nd); }
                }
            }
        }

        public float DistanceTo(int node) => dist != null && node >= 0 && node < dist.Length ? dist[node] : float.MaxValue;

        public List<int> PathTo(int node)
        {
            if (DistanceTo(node) == float.MaxValue) return null;
            var path = new List<int>();
            for (int c = node; c != -1; c = prev[c]) path.Add(c);
            path.Reverse();
            return path;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        class MinHeap
        {
            readonly List<(int n, float k)> h = new();
            public int Count => h.Count;
            public void Push(int n, float k)
            {
                h.Add((n, k));
                int i = h.Count - 1;
                while (i > 0) { int p = (i - 1) / 2; if (h[p].k <= h[i].k) break; (h[p], h[i]) = (h[i], h[p]); i = p; }
            }
            public void Pop(out int n, out float k)
            {
                (n, k) = h[0];
                h[0] = h[h.Count - 1]; h.RemoveAt(h.Count - 1);
                int i = 0;
                while (true)
                {
                    int l = i * 2 + 1, r = l + 1, m = i;
                    if (l < h.Count && h[l].k < h[m].k) m = l;
                    if (r < h.Count && h[r].k < h[m].k) m = r;
                    if (m == i) break;
                    (h[m], h[i]) = (h[i], h[m]); i = m;
                }
            }
        }
    }
}
