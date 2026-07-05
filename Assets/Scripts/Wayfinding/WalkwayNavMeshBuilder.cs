using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Unity.AI.Navigation;

namespace ESTMap.Wayfinding
{
    /// <summary>
    /// Bake NavMesh uniquement sur Main_aisle, admin_way, Stairs et Plane_stair
    /// (zakaria reste sur les couloirs — pas sur tout le campus).
    /// </summary>
    public static class WalkwayNavMeshBuilder
    {
        public const string NavMeshHostName = "EST_NavMesh";

        public struct NavMeshPlacement
        {
            public NavMeshData Data;
            public Vector3 Position;
            public Quaternion Rotation;
            public int SourceCount;
        }

        public static bool TryBake(GameObject walkway, float agentRadius, out NavMeshPlacement placement)
        {
            placement = default;
            if (walkway == null) return false;

            var worldSources = BuildWorldSources(walkway.transform);
            placement.SourceCount = worldSources.Count;
            if (placement.SourceCount == 0) return false;

            var surface = walkway.GetComponent<NavMeshSurface>();
            int agentTypeId = surface != null ? surface.agentTypeID : 0;
            var settings = NavMesh.GetSettingsByID(agentTypeId);
            settings.agentHeight = NavAgentSettings.Height;
            settings.agentSlope = NavAgentSettings.Slope;
            settings.agentClimb = NavAgentSettings.Climb;

            Bounds worldBounds = ComputeWorldBounds(walkway.transform);
            worldBounds.Expand(12f);

            float[] radii = { agentRadius, 0.24f, 0.2f, 0.15f };
            foreach (float r in radii)
            {
                settings.agentRadius = Mathf.Clamp(r, 0.15f, 0.35f);
                var data = NavMeshBuilder.BuildNavMeshData(
                    settings, worldSources, worldBounds,
                    Vector3.zero, Quaternion.identity);
                if (data != null && data.sourceBounds.size.sqrMagnitude > 0.01f)
                {
                    placement.Data = data;
                    placement.Position = Vector3.zero;
                    placement.Rotation = Quaternion.identity;
                    return true;
                }
            }

            return false;
        }

        public static bool InstallOnHost(GameObject host, NavMeshPlacement placement)
        {
            if (host == null || placement.Data == null) return false;

            host.transform.position = placement.Position;
            host.transform.rotation = placement.Rotation;

            var surface = host.GetComponent<NavMeshSurface>();
            if (surface == null) surface = host.AddComponent<NavMeshSurface>();
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.RenderMeshes;
            surface.navMeshData = placement.Data;
            surface.RemoveData();
            surface.AddData();
            return NavMesh.CalculateTriangulation().vertices.Length > 0;
        }

        public static bool ApplyRuntime(NavMeshPlacement placement, ref NavMeshDataInstance instance)
        {
            if (placement.Data == null) return false;

            if (instance.valid)
                NavMesh.RemoveNavMeshData(instance);

            instance = NavMesh.AddNavMeshData(
                placement.Data, placement.Position, placement.Rotation);

            return NavMesh.CalculateTriangulation().vertices.Length > 0;
        }

        public static GameObject EnsureNavMeshHost()
        {
            var go = GameObject.Find(NavMeshHostName);
            if (go == null)
                go = new GameObject(NavMeshHostName);
            go.transform.position = Vector3.zero;
            go.transform.rotation = Quaternion.identity;
            if (go.GetComponent<NavMeshSurface>() == null)
                go.AddComponent<NavMeshSurface>();
            return go;
        }

        static int CollectSources(Transform walkway, List<NavMeshBuildSource> sources)
        {
            int count = 0;
            Matrix4x4 toLocal = walkway.worldToLocalMatrix;
            Vector3 lossy = walkway.lossyScale;

            foreach (Transform t in walkway.GetComponentsInChildren<Transform>(true))
            {
                if (!IsWalkwayName(t.name)) continue;
                var renderer = t.GetComponent<Renderer>();
                if (renderer == null || !renderer.enabled) continue;

                var mf = t.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    sources.Add(new NavMeshBuildSource
                    {
                        shape = NavMeshBuildSourceShape.Mesh,
                        sourceObject = mf.sharedMesh,
                        transform = toLocal * t.localToWorldMatrix,
                        area = 0
                    });
                    count++;
                    continue;
                }

                if (IsStairName(t.name) || IsPlaneStairName(t.name))
                    count += AddSteppedBoxes(walkway, t, renderer.bounds, sources, lossy);
                else
                    count += AddBox(walkway, renderer.bounds, sources, lossy);
            }
            return count;
        }

        static int AddSteppedBoxes(Transform walkway, Transform t, Bounds world, List<NavMeshBuildSource> sources, Vector3 lossy)
        {
            int steps = Mathf.Clamp(Mathf.CeilToInt(world.size.y / 0.22f), 6, 24);
            int added = 0;
            for (int s = 0; s < steps; s++)
            {
                float t0 = s / (float)steps;
                float t1 = (s + 1) / (float)steps;
                float yMin = world.min.y + world.size.y * t0;
                float yMax = world.min.y + world.size.y * t1;
                var stepBounds = new Bounds(
                    new Vector3(world.center.x, (yMin + yMax) * 0.5f, world.center.z),
                    new Vector3(
                        Mathf.Max(world.size.x, 0.7f),
                        Mathf.Max(yMax - yMin, 0.18f),
                        Mathf.Max(world.size.z, 0.7f)));

                added += AddBox(walkway, stepBounds, sources, lossy);
            }
            return added > 0 ? added : AddBox(walkway, world, sources, lossy);
        }

        static int AddBox(Transform walkway, Bounds world, List<NavMeshBuildSource> sources, Vector3 lossy)
        {
            if (world.size.sqrMagnitude < 0.0001f) return 0;

            Vector3 size = world.size;
            size.x = Mathf.Max(size.x, 0.55f);
            size.z = Mathf.Max(size.z, 0.55f);
            size.y = Mathf.Max(size.y, 0.15f);

            Vector3 localCenter = walkway.InverseTransformPoint(world.center);
            Vector3 localSize = new Vector3(
                size.x / Mathf.Max(Mathf.Abs(lossy.x), 0.001f),
                size.y / Mathf.Max(Mathf.Abs(lossy.y), 0.001f),
                size.z / Mathf.Max(Mathf.Abs(lossy.z), 0.001f));

            sources.Add(new NavMeshBuildSource
            {
                shape = NavMeshBuildSourceShape.Box,
                size = localSize,
                transform = Matrix4x4.TRS(localCenter, Quaternion.identity, Vector3.one),
                area = 0
            });
            return 1;
        }

        static bool IsWalkwayName(string name) =>
            IsMainAisleName(name) || IsAdminWayName(name) || IsStairName(name) || IsPlaneStairName(name);

        static bool IsMainAisleName(string name) =>
            name.StartsWith("Main_aisle", System.StringComparison.OrdinalIgnoreCase);

        static bool IsAdminWayName(string name) =>
            name.StartsWith("admin_way", System.StringComparison.OrdinalIgnoreCase);

        static bool IsStairName(string name) =>
            name.StartsWith("Stairs", System.StringComparison.OrdinalIgnoreCase);

        static bool IsPlaneStairName(string name) =>
            name.StartsWith("Plane_stair", System.StringComparison.OrdinalIgnoreCase);

        static List<NavMeshBuildSource> BuildWorldSources(Transform walkway)
        {
            var sources = new List<NavMeshBuildSource>();
            CollectSourcesWorld(walkway, sources);
            return sources;
        }

        static void CollectSourcesWorld(Transform walkway, List<NavMeshBuildSource> sources)
        {
            foreach (Transform t in walkway.GetComponentsInChildren<Transform>(true))
            {
                if (!IsWalkwayName(t.name)) continue;
                var renderer = t.GetComponent<Renderer>();
                if (renderer == null || !renderer.enabled) continue;

                var mf = t.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    sources.Add(new NavMeshBuildSource
                    {
                        shape = NavMeshBuildSourceShape.Mesh,
                        sourceObject = mf.sharedMesh,
                        transform = t.localToWorldMatrix,
                        area = 0
                    });
                    continue;
                }

                if (IsStairName(t.name) || IsPlaneStairName(t.name))
                    AddSteppedBoxesWorld(t, renderer.bounds, sources);
                else
                    AddBoxWorld(renderer.bounds, sources);
            }
        }

        static void AddSteppedBoxesWorld(Transform t, Bounds world, List<NavMeshBuildSource> sources)
        {
            int steps = Mathf.Clamp(Mathf.CeilToInt(world.size.y / 0.22f), 6, 24);
            for (int s = 0; s < steps; s++)
            {
                float t0 = s / (float)steps;
                float t1 = (s + 1) / (float)steps;
                float yMin = world.min.y + world.size.y * t0;
                float yMax = world.min.y + world.size.y * t1;
                var stepBounds = new Bounds(
                    new Vector3(world.center.x, (yMin + yMax) * 0.5f, world.center.z),
                    new Vector3(
                        Mathf.Max(world.size.x, 0.7f),
                        Mathf.Max(yMax - yMin, 0.18f),
                        Mathf.Max(world.size.z, 0.7f)));
                AddBoxWorld(stepBounds, sources);
            }
        }

        static void AddBoxWorld(Bounds world, List<NavMeshBuildSource> sources)
        {
            if (world.size.sqrMagnitude < 0.0001f) return;
            Vector3 size = world.size;
            size.x = Mathf.Max(size.x, 0.55f);
            size.z = Mathf.Max(size.z, 0.55f);
            size.y = Mathf.Max(size.y, 0.15f);
            sources.Add(new NavMeshBuildSource
            {
                shape = NavMeshBuildSourceShape.Box,
                size = size,
                transform = Matrix4x4.TRS(world.center, Quaternion.identity, Vector3.one),
                area = 0
            });
        }

        static Bounds ComputeWorldBounds(Transform walkway)
        {
            bool init = false;
            Bounds world = new Bounds();
            foreach (Transform t in walkway.GetComponentsInChildren<Transform>(true))
            {
                if (!IsWalkwayName(t.name)) continue;
                var r = t.GetComponent<Renderer>();
                if (r == null) continue;
                if (!init) { world = r.bounds; init = true; }
                else world.Encapsulate(r.bounds);
            }
            if (!init) world = new Bounds(walkway.position, Vector3.one * 80f);
            return world;
        }
    }
}
