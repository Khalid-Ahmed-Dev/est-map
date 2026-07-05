using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using Unity.AI.Navigation;

namespace ESTMap.Wayfinding
{
    /// <summary>
    /// Charge la NavMesh Walkway (couloirs + escaliers) au demarrage Play.
    /// </summary>
    public static class NavMeshBootstrap
    {
        static bool _loaded;
        static NavMeshDataInstance _runtimeInstance;

        public static float AgentRadius => NavAgentSettings.Radius;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetState()
        {
            _loaded = false;
            if (_runtimeInstance.valid)
            {
                NavMesh.RemoveNavMeshData(_runtimeInstance);
                _runtimeInstance = default;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AfterSceneLoad()
        {
            SceneManager.sceneLoaded += (_, _) => _loaded = false;
            EnsureLoaded();
        }

        public static bool EnsureLoaded()
        {
            if (_loaded && NavMesh.CalculateTriangulation().vertices.Length > 0)
                return true;

            if (NavMesh.CalculateTriangulation().vertices.Length > 0)
            {
                _loaded = true;
                return true;
            }

            foreach (var surface in Object.FindObjectsByType<NavMeshSurface>(FindObjectsSortMode.None))
            {
                if (surface == null || surface.navMeshData == null) continue;
                if (!IsAllowedNavMeshHost(surface.gameObject)) continue;
                surface.RemoveData();
                surface.AddData();
            }

            if (NavMesh.CalculateTriangulation().vertices.Length > 0)
            {
                _loaded = true;
                Debug.Log("[Wayfinding] NavMesh chargee depuis NavMeshSurface.");
                return true;
            }

            var walkway = FindWalkway();
            if (walkway == null)
            {
                Debug.LogWarning("[Wayfinding] Walkway introuvable.");
                return false;
            }

            float[] radii = { AgentRadius, 0.24f, 0.2f };
            foreach (float r in radii)
            {
                if (!WalkwayNavMeshBuilder.TryBake(walkway, r, out WalkwayNavMeshBuilder.NavMeshPlacement placement))
                    continue;
                if (!WalkwayNavMeshBuilder.ApplyRuntime(placement, ref _runtimeInstance))
                    continue;

                _loaded = true;
                var tri = NavMesh.CalculateTriangulation();
                Debug.Log($"[Wayfinding] NavMesh OK : {placement.SourceCount} surfaces, {tri.indices.Length / 3} triangles, rayon {r:0.00}.");
                return true;
            }

            Debug.LogWarning("[Wayfinding] Bake NavMesh echoue. Lance Tools > EST map > Reparer NavMesh Walkway.");
            return false;
        }

        static bool IsAllowedNavMeshHost(GameObject go) =>
            go != null && go.name == WalkwayNavMeshBuilder.NavMeshHostName;

        public static GameObject FindWalkway()
        {
            GameObject best = null;
            int bestAisles = 0;

            foreach (var root in SceneManager.GetActiveScene().GetRootGameObjects())
            {
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (!t.name.Equals("Walkway", System.StringComparison.OrdinalIgnoreCase))
                        continue;
                    int aisles = CountMainAisles(t);
                    if (aisles > bestAisles)
                    {
                        bestAisles = aisles;
                        best = t.gameObject;
                    }
                }
            }

            if (best != null)
                return best;

            return GameObject.Find("Walkway");
        }

        static int CountMainAisles(Transform root)
        {
            int n = 0;
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.StartsWith("Main_aisle", System.StringComparison.OrdinalIgnoreCase))
                    n++;
            }
            return n;
        }
    }
}
