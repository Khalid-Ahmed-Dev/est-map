using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace ESTMap.Wayfinding
{
    /// <summary>
    /// Calcule le plus court chemin sur le NavMesh (Walkway) entre deux points,
    /// en passant si besoin par les lieux (salles, Security...) pour eviter
    /// les detours sur une navmesh trop large.
    /// </summary>
    public static class WalkwayRouter
    {
        private const int MaxNodes = 64;
        private const float MaxEdgeMeters = 400f;

        public static bool TryBuildRoute(
            Vector3 startWorld,
            Vector3 endWorld,
            IReadOnlyList<NavLocation> locations,
            out List<Vector3> route,
            out float lengthMeters)
        {
            route = new List<Vector3>();
            lengthMeters = 0f;

            if (!SnapRoutePoint(startWorld, out Vector3 start) || !SnapRoutePoint(endWorld, out Vector3 end))
                return false;

            if (!HasNavMesh())
                return false;

            if (TryDirectPath(start, end, out route, out lengthMeters))
                return true;

            if (locations == null || locations.Count == 0)
                return false;

            var nodes = new List<Vector3> { start };
            foreach (var loc in locations)
            {
                if (loc == null) continue;
                if (!SnapRoutePoint(loc.DoorPosition, out Vector3 p))
                    continue;
                if (!IsNearAny(nodes, p, 1.5f))
                    nodes.Add(p);
            }

            int endIdx;
            if (!IsNearAny(nodes, end, 1.5f))
            {
                nodes.Add(end);
                endIdx = nodes.Count - 1;
            }
            else
            {
                endIdx = FindNearestIndex(nodes, end);
            }

            if (nodes.Count > MaxNodes)
                return false;

            int n = nodes.Count;
            const int startIdx = 0;

            var dist = new float[n, n];
            var nextHop = new int[n, n];
            for (int i = 0; i < n; i++)
            {
                for (int j = 0; j < n; j++)
                {
                    if (i == j)
                    {
                        dist[i, j] = 0f;
                        nextHop[i, j] = j;
                        continue;
                    }

                    float d = Vector3.Distance(nodes[i], nodes[j]);
                    if (d > MaxEdgeMeters || !TryPathLength(nodes[i], nodes[j], out float len))
                    {
                        dist[i, j] = float.PositiveInfinity;
                        nextHop[i, j] = -1;
                    }
                    else
                    {
                        dist[i, j] = len;
                        nextHop[i, j] = j;
                    }
                }
            }

            for (int k = 0; k < n; k++)
            for (int i = 0; i < n; i++)
            {
                if (float.IsPositiveInfinity(dist[i, k])) continue;
                for (int j = 0; j < n; j++)
                {
                    if (float.IsPositiveInfinity(dist[k, j])) continue;
                    float alt = dist[i, k] + dist[k, j];
                    if (alt < dist[i, j])
                    {
                        dist[i, j] = alt;
                        nextHop[i, j] = nextHop[i, k];
                    }
                }
            }

            if (float.IsPositiveInfinity(dist[startIdx, endIdx]))
                return false;

            var chain = new List<int> { startIdx };
            int cur = startIdx;
            while (cur != endIdx)
            {
                cur = nextHop[cur, endIdx];
                if (cur < 0) return false;
                chain.Add(cur);
            }

            var merged = new List<Vector3>();
            for (int s = 0; s < chain.Count - 1; s++)
            {
                if (!TryGetCorners(nodes[chain[s]], nodes[chain[s + 1]], out var corners))
                    return false;

                int from = s == 0 ? 0 : 1;
                for (int c = from; c < corners.Count; c++)
                    AppendCorner(merged, corners[c]);
            }

            if (merged.Count == 0)
                return false;

            route = merged;
            lengthMeters = dist[startIdx, endIdx];
            return true;
        }

        /// <summary>Point le plus proche sur le Walkway (meme si zakaria spawn dans un mur).</summary>
        public static bool FindNearestWalkPoint(Vector3 from, out Vector3 point, float maxSearchMeters = 120f)
        {
            point = from;
            if (SnapRoutePoint(from, out point))
                return true;

            float[] radii = { 8f, 15f, 30f, 60f, maxSearchMeters };
            if (NavMesh.CalculateTriangulation().vertices.Length > 0)
            {
                foreach (float r in radii)
                {
                    if (r > maxSearchMeters) break;
                    if (!NavMesh.SamplePosition(from, out NavMeshHit hit, r, NavMesh.AllAreas))
                        continue;
                    point = hit.position;
                    return true;
                }
            }

            var walkway = NavMeshBootstrap.FindWalkway();
            if (walkway == null) return false;

            float best = float.MaxValue;
            bool found = false;
            foreach (Transform t in walkway.GetComponentsInChildren<Transform>(true))
            {
                if (!IsMainAisleName(t.name) && !IsAdminWayName(t.name) &&
                    !IsStairName(t.name) && !IsPlaneStairName(t.name))
                    continue;
                var rend = t.GetComponent<Renderer>();
                if (rend == null || !rend.enabled) continue;

                Bounds b = rend.bounds;
                float x = Mathf.Clamp(from.x, b.min.x, b.max.x);
                float z = Mathf.Clamp(from.z, b.min.z, b.max.z);
                float y = b.ClosestPoint(from).y;
                var candidate = new Vector3(x, y, z);
                float d = (from.x - x) * (from.x - x) + (from.z - z) * (from.z - z);
                if (d < best)
                {
                    best = d;
                    point = candidate;
                    found = true;
                }
            }
            return found;
        }

        /// <summary>Point de depart/arrivee sur le Walkway (NavMesh ou projection couloir).</summary>
        public static bool SnapRoutePoint(Vector3 worldPos, out Vector3 snapped)
        {
            if (HasNavMesh() && SnapOnNavMesh(worldPos, out snapped))
                return true;
            if (SnapOnSameFloor(worldPos, out snapped))
                return true;
            if (ProjectOnWalkway(worldPos, out snapped))
                return true;
            snapped = worldPos;
            return false;
        }

        /// <summary>Route complete vers une porte (toutes salles, tous etages).</summary>
        public static bool TryBuildRouteToDoor(
            Vector3 depDoor,
            Vector3 destDoor,
            IReadOnlyList<NavLocation> locations,
            out List<Vector3> route,
            out float lengthMeters)
        {
            route = new List<Vector3>();
            lengthMeters = 0f;

            if (!SnapRoutePoint(depDoor, out Vector3 depNav))
                depNav = depDoor;
            if (!SnapRoutePoint(destDoor, out Vector3 destNav))
                destNav = destDoor;

            float floorDiff = Mathf.Abs(depDoor.y - destDoor.y);

            if (HasNavMesh() && floorDiff < 2f &&
                TryBuildRoute(depNav, destNav, locations, out route, out lengthMeters) &&
                route.Count >= 2)
            {
                AppendDoorIfNeeded(route, destDoor);
                return true;
            }

            if (TryBuildFloorAwareRoute(depDoor, destDoor, locations, out route, out lengthMeters) &&
                route.Count >= 2)
                return true;

            route.Add(depNav);
            route.Add(destNav);
            AppendDoorIfNeeded(route, destDoor);
            DensifyRouteOnWalkway(route, 0.8f);
            lengthMeters = PathLength(route);
            return route.Count >= 2;
        }

        public static bool HasNavMesh()
        {
            return NavMeshBootstrap.EnsureLoaded();
        }

        private static bool TryGetCorners(Vector3 from, Vector3 to, out List<Vector3> corners)
        {
            corners = new List<Vector3>();
            var path = new NavMeshPath();
            if (!NavMesh.CalculatePath(from, to, NavMesh.AllAreas, path))
                return false;

            if (path.status == NavMeshPathStatus.PathInvalid || path.corners == null || path.corners.Length < 2)
                return false;

            corners.Add(from);
            for (int i = 0; i < path.corners.Length; i++)
                AppendCorner(corners, path.corners[i]);
            return corners.Count >= 2;
        }

        private static bool TryDirectPath(Vector3 start, Vector3 end, out List<Vector3> route, out float length)
        {
            route = new List<Vector3>();
            length = 0f;
            if (!TryGetCorners(start, end, out var corners) || corners.Count < 2)
                return false;
            route = corners;
            length = PathLength(corners);
            return true;
        }

        private static bool TryPathLength(Vector3 from, Vector3 to, out float length)
        {
            if (!TryGetCorners(from, to, out var corners) || corners.Count < 2)
            {
                length = 0f;
                return false;
            }
            length = PathLength(corners);
            return length > 0.01f;
        }

        private static float PathLength(IReadOnlyList<Vector3> pts)
        {
            float sum = 0f;
            for (int i = 1; i < pts.Count; i++)
                sum += Vector3.Distance(pts[i - 1], pts[i]);
            return sum;
        }

        private static void AppendCorner(List<Vector3> list, Vector3 p)
        {
            if (list.Count == 0 || Vector3.Distance(list[list.Count - 1], p) > 0.25f)
                list.Add(p);
        }

        private static int FindNearestIndex(List<Vector3> pts, Vector3 p)
        {
            int best = 0;
            float bestD = float.MaxValue;
            for (int i = 0; i < pts.Count; i++)
            {
                float d = Vector3.Distance(pts[i], p);
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        private static bool IsNearAny(List<Vector3> pts, Vector3 p, float minDist)
        {
            foreach (var v in pts)
                if (Vector3.Distance(v, p) < minDist)
                    return true;
            return false;
        }

        /// <summary>
        /// Accroche au Walkway le plus proche du point (porte/salle).
        /// Priorite : Main_aisle (couloirs) puis admin_way (administration seulement).
        /// Evite de tout envoyer vers admin_way (1) au centre du campus.
        /// </summary>
        public static bool SnapOnNavMesh(Vector3 worldPos, out Vector3 snapped)
        {
            snapped = worldPos;
            var walkway = GameObject.Find("Walkway");

            if (NavMesh.CalculateTriangulation().vertices.Length > 0 &&
                SampleNavMeshNear(worldPos, worldPos, 100f, out Vector3 onMesh))
            {
                snapped = onMesh;
                return true;
            }

            if (walkway != null)
            {
                if (SnapToWalkway(worldPos, walkway.transform, WalkwayLayer.Main, out Vector3 onMain))
                {
                    snapped = RefineOnLocalNavMesh(worldPos, onMain);
                    return true;
                }
                if (SnapToWalkway(worldPos, walkway.transform, WalkwayLayer.Admin, out Vector3 onAdmin))
                {
                    snapped = RefineOnLocalNavMesh(worldPos, onAdmin);
                    return true;
                }
                if (SnapToWalkway(worldPos, walkway.transform, WalkwayLayer.Stairs, out Vector3 onStairs))
                {
                    snapped = RefineOnLocalNavMesh(worldPos, onStairs);
                    return true;
                }
            }

            return SampleNavMeshNear(worldPos, worldPos, 200f, out snapped);
        }

        /// <summary>Point marchable devant la porte, meme etage que la porte (evite RDC pour Salle 44).</summary>
        public static bool SnapNearDoor(Vector3 doorPos, out Vector3 snapped)
        {
            if (SnapOnSameFloor(doorPos, out snapped))
                return true;
            snapped = doorPos;
            return false;
        }

        /// <summary>Accroche au couloir/NavMesh du meme etage que la porte.</summary>
        public static bool SnapOnSameFloor(Vector3 doorPos, out Vector3 snapped)
        {
            snapped = doorPos;
            const float floorTol = 3.5f;

            if (NavMesh.CalculateTriangulation().vertices.Length > 0)
            {
                float best = float.MaxValue;
                bool found = false;
                float[] radii = { 5f, 10f, 20f, 40f, 80f };
                foreach (float r in radii)
                {
                    if (!NavMesh.SamplePosition(doorPos, out NavMeshHit hit, r, NavMesh.AllAreas))
                        continue;
                    if (Mathf.Abs(hit.position.y - doorPos.y) > floorTol)
                        continue;
                    float d = (doorPos.x - hit.position.x) * (doorPos.x - hit.position.x) +
                              (doorPos.z - hit.position.z) * (doorPos.z - hit.position.z);
                    if (d < best)
                    {
                        best = d;
                        snapped = hit.position;
                        found = true;
                    }
                }
                if (found) return true;
            }

            var walkway = NavMeshBootstrap.FindWalkway();
            if (walkway != null && TrySnapWalkwaySameFloor(doorPos, walkway.transform, out Vector3 onWalk))
            {
                snapped = onWalk;
                return true;
            }

            return false;
        }

        /// <summary>Route multi-etages sur Walkway (sans voler dans le ciel).</summary>
        public static bool TryBuildFloorAwareRoute(
            Vector3 depDoor,
            Vector3 destDoor,
            IReadOnlyList<NavLocation> locations,
            out List<Vector3> route,
            out float lengthMeters)
        {
            route = new List<Vector3>();
            lengthMeters = 0f;

            if (!SnapOnSameFloor(depDoor, out Vector3 depNav))
                depNav = depDoor;
            if (!SnapOnSameFloor(destDoor, out Vector3 destNav))
                destNav = destDoor;

            if (HasNavMesh() && TryBuildRoute(depNav, destNav, locations, out route, out lengthMeters))
            {
                AppendDoorIfNeeded(route, destDoor);
                return true;
            }

            float floorDiff = destDoor.y - depDoor.y;

            if (Mathf.Abs(floorDiff) > 1.8f)
            {
                route.Add(depNav);
                if (TryGetStairWaypoints(depDoor, destDoor, out Vector3 low, out Vector3 high))
                {
                    Vector3 stairEntry = floorDiff > 0f ? low : high;
                    Vector3 stairExit = floorDiff > 0f ? high : low;

                    AppendWalkwayLeg(depNav, stairEntry, route);
                    DensifyStairSegment(stairEntry, stairExit, route);

                    if (!SnapOnSameFloor(destDoor, out Vector3 destOnFloor))
                        destOnFloor = destNav;
                    AppendWalkwayLeg(stairExit, destOnFloor, route);
                }

                if (!SnapOnSameFloor(destDoor, out Vector3 destFinal))
                    destFinal = destNav;
                if (route.Count == 0 || Vector3.Distance(route[route.Count - 1], destFinal) > 0.35f)
                    AppendCorner(route, destFinal);
                AppendDoorIfNeeded(route, destDoor);

                DensifyRouteOnWalkway(route);
                lengthMeters = PathLength(route);
                return route.Count >= 2;
            }

            if (TryBuildRoute(depNav, destNav, locations, out route, out lengthMeters))
            {
                AppendDoorIfNeeded(route, destDoor);
                return true;
            }

            route.Add(depNav);
            AppendWalkwayLeg(depNav, destNav, route);
            AppendDoorIfNeeded(route, destDoor);
            DensifyRouteOnWalkway(route);
            lengthMeters = PathLength(route);
            return route.Count >= 2;
        }

        /// <summary>Subdivise le trajet pour rester colle au Walkway (couloirs + escaliers).</summary>
        public static void DensifyRouteOnWalkway(List<Vector3> route, float stepMeters = 0.55f)
        {
            if (route == null || route.Count < 2) return;
            var dense = new List<Vector3> { route[0] };
            for (int i = 0; i < route.Count - 1; i++)
                DensifySegment(route[i], route[i + 1], dense, stepMeters);
            route.Clear();
            route.AddRange(dense);
        }

        public static bool SampleNavMeshStrict(Vector3 near, out Vector3 onMesh, float maxRadius = 1.25f)
        {
            onMesh = near;
            if (NavMesh.CalculateTriangulation().vertices.Length == 0)
                return false;

            float[] radii = { 0.35f, 0.6f, 0.9f, maxRadius };
            foreach (float r in radii)
            {
                if (NavMesh.SamplePosition(near, out NavMeshHit hit, r, NavMesh.AllAreas))
                {
                    onMesh = hit.position;
                    return true;
                }
            }
            return false;
        }

        public static bool TryMoveStep(Vector3 from, Vector3 toward, float stepMeters, out Vector3 next)
        {
            next = from;
            Vector3 delta = toward - from;
            bool stair = Mathf.Abs(delta.y) > 0.35f;

            if (!stair)
            {
                delta.y = 0f;
                if (delta.sqrMagnitude < 0.0001f) return false;
                delta = delta.normalized * Mathf.Min(stepMeters, delta.magnitude);
            }
            else if (delta.magnitude > stepMeters)
            {
                delta = delta.normalized * stepMeters;
            }

            if (NavMesh.CalculateTriangulation().vertices.Length > 0)
            {
                for (int i = 4; i >= 1; i--)
                {
                    Vector3 c = from + delta * (i / 4f);
                    if (!SampleNavMeshStrict(c, out Vector3 onStep, 0.9f))
                        continue;
                    if (!stair && Mathf.Abs(onStep.y - from.y) > 1.8f)
                        continue;
                    next = onStep;
                    return true;
                }
                return false;
            }

            Vector3 candidate = from + delta;
            if (stair && ProjectOnWalkway(candidate, out Vector3 onStair, preferStairs: true))
            {
                next = onStair;
                return true;
            }
            if (SnapOnSameFloor(candidate, out Vector3 onFloor))
            {
                next = onFloor;
                return true;
            }
            if (ProjectOnWalkway(candidate, out Vector3 on))
            {
                next = on;
                return true;
            }
            return false;
        }

        /// <summary>Projette un point sur le sol du Walkway (couloir ou escalier).</summary>
        public static bool ProjectOnWalkway(Vector3 worldPos, out Vector3 snapped, bool preferStairs = false)
        {
            snapped = worldPos;
            var walkway = NavMeshBootstrap.FindWalkway();
            if (walkway == null) return false;

            WalkwayLayer[] order = preferStairs
                ? new[] { WalkwayLayer.Stairs, WalkwayLayer.Main, WalkwayLayer.Admin }
                : new[] { WalkwayLayer.Main, WalkwayLayer.Admin, WalkwayLayer.Stairs };

            float best = float.MaxValue;
            bool found = false;
            foreach (WalkwayLayer layer in order)
            {
                if (!SnapToWalkway(worldPos, walkway.transform, layer, out Vector3 c))
                    continue;
                float d = ScoreSnap(worldPos, c);
                if (d < best)
                {
                    best = d;
                    snapped = c;
                    found = true;
                }
            }
            return found;
        }

        public static bool IsOnStairs(Vector3 pos)
        {
            if (!ProjectOnWalkway(pos, out Vector3 on, preferStairs: true))
                return false;
            return Mathf.Abs(pos.y - on.y) < 2.5f &&
                   Vector3.Distance(new Vector3(pos.x, 0f, pos.z), new Vector3(on.x, 0f, on.z)) < 1.8f;
        }

        static void AppendDoorIfNeeded(List<Vector3> route, Vector3 destDoor)
        {
            if (route.Count == 0) return;
            if (Vector3.Distance(route[route.Count - 1], destDoor) > 0.35f)
                AppendCorner(route, destDoor);
        }

        static void DensifySegment(Vector3 a, Vector3 b, List<Vector3> outPts, float step)
        {
            bool stairSeg = Mathf.Abs(a.y - b.y) > 1f;
            float len = stairSeg
                ? Vector3.Distance(a, b)
                : Vector3.Distance(new Vector3(a.x, 0f, a.z), new Vector3(b.x, 0f, b.z));
            int n = Mathf.Max(1, Mathf.CeilToInt(len / step));
            for (int i = 1; i <= n; i++)
            {
                float t = i / (float)n;
                Vector3 p = Vector3.Lerp(a, b, t);
                if (stairSeg)
                {
                    if (ProjectOnWalkway(p, out Vector3 on, preferStairs: true))
                        AppendCorner(outPts, on);
                }
                else
                {
                    p.y = Mathf.Lerp(a.y, b.y, t);
                    if (SnapOnSameFloor(p, out Vector3 onFloor))
                        AppendCorner(outPts, onFloor);
                    else if (ProjectOnWalkway(p, out Vector3 on))
                        AppendCorner(outPts, on);
                }
            }
        }

        static void DensifyStairSegment(Vector3 entry, Vector3 exit, List<Vector3> route)
        {
            AppendCorner(route, entry);
            DensifySegment(entry, exit, route, 0.45f);
            AppendCorner(route, exit);
        }

        static void AppendWalkwayLeg(Vector3 from, Vector3 to, List<Vector3> route)
        {
            if (Vector3.Distance(from, to) < 0.4f) return;
            var leg = new List<Vector3> { from };
            DensifySegment(from, to, leg, 1.1f);
            for (int i = 1; i < leg.Count; i++)
                AppendCorner(route, leg[i]);
        }

        public static bool TryGetStairWaypoints(Vector3 fromDoor, Vector3 toDoor, out Vector3 low, out Vector3 high)
        {
            low = high = Vector3.zero;
            var walkway = NavMeshBootstrap.FindWalkway();
            if (walkway == null) return false;

            bool goingUp = toDoor.y > fromDoor.y;
            Transform best = null;
            float bestScore = float.MaxValue;

            foreach (Transform t in walkway.GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.StartsWith("Stairs", System.StringComparison.OrdinalIgnoreCase) &&
                    !t.name.StartsWith("Plane_stair", System.StringComparison.OrdinalIgnoreCase))
                    continue;
                var rend = t.GetComponent<Renderer>();
                if (rend == null) continue;
                Bounds b = rend.bounds;
                if (b.size.y < 1.2f) continue;

                if (goingUp && b.max.y < toDoor.y - 1f) continue;
                if (!goingUp && b.min.y > toDoor.y + 1f) continue;

                float dFrom = Vector3.Distance(
                    new Vector3(fromDoor.x, 0f, fromDoor.z),
                    new Vector3(b.center.x, 0f, b.center.z));
                float dTo = Vector3.Distance(
                    new Vector3(toDoor.x, 0f, toDoor.z),
                    new Vector3(b.center.x, 0f, b.center.z));
                float score = dFrom + dTo * 0.6f;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = t;
                }
            }

            if (best == null) return false;
            Bounds sb = best.GetComponent<Renderer>().bounds;
            low = new Vector3(sb.center.x, sb.min.y + 0.35f, sb.center.z);
            high = new Vector3(sb.center.x, sb.max.y - 0.35f, sb.center.z);
            return true;
        }

        static bool TrySnapWalkwaySameFloor(Vector3 door, Transform walkway, out Vector3 to)
        {
            to = door;
            float best = float.MaxValue;
            bool found = false;
            const float floorTol = 3.5f;

            foreach (Transform t in walkway.GetComponentsInChildren<Transform>(true))
            {
                if (!IsMainAisleName(t.name) && !IsAdminWayName(t.name)) continue;
                var rend = t.GetComponent<Renderer>();
                if (rend == null || !rend.enabled) continue;
                Bounds b = rend.bounds;
                if (door.y < b.min.y - floorTol || door.y > b.max.y + floorTol)
                    continue;

                float x = Mathf.Clamp(door.x, b.min.x, b.max.x);
                float z = Mathf.Clamp(door.z, b.min.z, b.max.z);
                float y = Mathf.Clamp(door.y, b.min.y + 0.05f, b.max.y);
                var candidate = new Vector3(x, y, z);
                float d = (door.x - x) * (door.x - x) + (door.z - z) * (door.z - z);
                if (d < best)
                {
                    best = d;
                    to = candidate;
                    found = true;
                }
            }
            return found;
        }

        private static Vector3 RefineOnLocalNavMesh(Vector3 reference, Vector3 near)
        {
            if (NavMesh.CalculateTriangulation().vertices.Length == 0)
                return near;

            if (NavMesh.SamplePosition(near, out NavMeshHit hit, 15f, NavMesh.AllAreas))
            {
                if (Mathf.Abs(hit.position.y - reference.y) <= 4.5f)
                    return hit.position;
            }
            if (SampleNavMeshNear(reference, near, 25f, out Vector3 better))
                return better;
            return near;
        }

        private enum WalkwayLayer { Main, Admin, Stairs }

        private static float ScoreSnap(Vector3 target, Vector3 candidate)
        {
            float dx = target.x - candidate.x;
            float dy = target.y - candidate.y;
            float dz = target.z - candidate.z;
            return dx * dx + dz * dz + dy * dy * 25f;
        }

        private static bool SampleNavMeshNear(Vector3 door, Vector3 origin, float maxRadius, out Vector3 snapped)
        {
            snapped = origin;
            float best = float.MaxValue;
            bool found = false;
            float[] radii = { 3f, 6f, 12f, 25f, 50f, maxRadius };
            foreach (float r in radii)
            {
                if (r > maxRadius) break;
                if (!NavMesh.SamplePosition(origin, out NavMeshHit hit, r, NavMesh.AllAreas))
                    continue;
                float d = ScoreSnap(door, hit.position);
                if (d < best)
                {
                    best = d;
                    snapped = hit.position;
                    found = true;
                }
            }
            return found;
        }

        private static bool SnapToWalkway(Vector3 from, Transform walkway, WalkwayLayer layer, out Vector3 to)
        {
            to = from;
            float best = float.MaxValue;
            bool found = false;

            foreach (Transform t in walkway.GetComponentsInChildren<Transform>(true))
            {
                if (!MatchesWalkwayLayer(t.name, layer)) continue;

                var rend = t.GetComponent<Renderer>();
                if (rend == null || !rend.enabled) continue;

                Bounds b = rend.bounds;
                float x = Mathf.Clamp(from.x, b.min.x, b.max.x);
                float z = Mathf.Clamp(from.z, b.min.z, b.max.z);
                float y = Mathf.Clamp(from.y, b.min.y, b.max.y);
                if (y < b.min.y + 0.05f) y = b.center.y;
                var candidate = new Vector3(x, y, z);

                float d = ScoreSnap(from, candidate);
                if (d < best)
                {
                    best = d;
                    to = candidate;
                    found = true;
                }
            }
            return found;
        }

        private static bool MatchesWalkwayLayer(string name, WalkwayLayer layer)
        {
            switch (layer)
            {
                case WalkwayLayer.Main:
                    return IsMainAisleName(name);
                case WalkwayLayer.Admin:
                    return IsAdminWayName(name);
                case WalkwayLayer.Stairs:
                    return IsStairName(name) || IsPlaneStairName(name);
                default:
                    return false;
            }
        }

        private static bool IsMainAisleName(string name) =>
            name.StartsWith("Main_aisle", System.StringComparison.OrdinalIgnoreCase);

        private static bool IsAdminWayName(string name) =>
            name.StartsWith("admin_way", System.StringComparison.OrdinalIgnoreCase);

        static bool IsStairName(string name) =>
            name.StartsWith("Stairs", System.StringComparison.OrdinalIgnoreCase);

        static bool IsPlaneStairName(string name) =>
            name.StartsWith("Plane_stair", System.StringComparison.OrdinalIgnoreCase);
    }
}
