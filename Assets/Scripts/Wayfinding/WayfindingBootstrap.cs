using System.Collections;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace ESTMap.Wayfinding
{
    /// <summary>
    /// Au Play : charge NavMesh, installe zakaria sur le Walkway, active camera de suivi.
    /// </summary>
    public sealed class WayfindingBootstrap : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            var go = new GameObject("__WayfindingBootstrap");
            go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<WayfindingBootstrap>();
        }

        IEnumerator Start()
        {
            if (!SceneManager.GetActiveScene().name.Contains("MainScene"))
            {
                Destroy(gameObject);
                yield break;
            }

            for (int i = 0; i < 120; i++)
            {
                if (NavMeshBootstrap.EnsureLoaded()) break;
                yield return null;
            }

            GameObject zakaria = GameObject.Find("zakaria");
            if (zakaria != null)
                EnsureZakariaComponents(zakaria);

            FollowCamera cam = null;
#if UNITY_2022_2_OR_NEWER
            cam = FindFirstObjectByType<FollowCamera>();
#else
            cam = FindObjectOfType<FollowCamera>();
#endif
            if (cam != null && zakaria != null)
            {
                cam.SetTarget(zakaria.transform);
                cam.SetActive(true);
                cam.SnapBehind();
            }

            Destroy(gameObject);
        }

        static void EnsureZakariaComponents(GameObject zakaria)
        {
            var agent = zakaria.GetComponent<NavMeshAgent>();
            if (agent == null)
                agent = zakaria.AddComponent<NavMeshAgent>();

            agent.enabled = false;
            agent.radius = NavAgentSettings.Radius;
            agent.height = NavAgentSettings.Height;
            agent.baseOffset = NavAgentSettings.BaseOffset;
            agent.speed = 1.6f;
            agent.angularSpeed = 300f;
            agent.acceleration = 12f;
            agent.stoppingDistance = 0.55f;
            agent.autoTraverseOffMeshLink = true;
            agent.autoRepath = true;
            agent.areaMask = NavMesh.AllAreas;

            if (zakaria.GetComponent<NPCNavigator>() == null)
                zakaria.AddComponent<NPCNavigator>();
        }
    }
}
