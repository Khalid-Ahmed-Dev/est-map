using UnityEngine;
using UnityEngine.SceneManagement;

namespace ESTMap.Wayfinding
{
    /// <summary>Ajoute une etiquette 3D sur chaque NavLocation au Play.</summary>
    public static class NavLocationLabelsBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            SceneManager.sceneLoaded += (_, __) => Apply();
            Apply();
        }

        public static void Apply()
        {
            if (!SceneManager.GetActiveScene().name.Contains("MainScene"))
                return;

            NavLocation[] locs;
#if UNITY_2022_2_OR_NEWER
            locs = Object.FindObjectsByType<NavLocation>(FindObjectsSortMode.None);
#else
            locs = Object.FindObjectsOfType<NavLocation>();
#endif
            foreach (NavLocation loc in locs)
            {
                if (loc == null) continue;
                if (loc.GetComponent<NavLocationLabel>() == null)
                    loc.gameObject.AddComponent<NavLocationLabel>();
            }
        }
    }
}
