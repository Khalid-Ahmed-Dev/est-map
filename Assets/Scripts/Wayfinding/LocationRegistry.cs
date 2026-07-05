using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace ESTMap.Wayfinding
{
    /// <summary>
    /// Collecte tous les NavLocation de la scene et offre la recherche par nom.
    /// </summary>
    public class LocationRegistry : MonoBehaviour
    {
        public static LocationRegistry Instance { get; private set; }

        private readonly List<NavLocation> _locations = new List<NavLocation>();

        public IReadOnlyList<NavLocation> All => _locations;

        private void Awake()
        {
            Instance = this;
            Refresh();
        }

        public void Refresh()
        {
            _locations.Clear();
#if UNITY_2022_2_OR_NEWER
            _locations.AddRange(FindObjectsByType<NavLocation>(
                FindObjectsInactive.Include, FindObjectsSortMode.None));
#elif UNITY_2020_1_OR_NEWER
            _locations.AddRange(FindObjectsOfType<NavLocation>(true));
#else
            _locations.AddRange(FindObjectsOfType<NavLocation>());
#endif
            _locations.Sort((a, b) => string.Compare(
                a.displayName, b.displayName, StringComparison.OrdinalIgnoreCase));
        }

        public NavLocation Find(string displayName)
        {
            if (string.IsNullOrEmpty(displayName))
                return null;

            displayName = LocationNaming.ResolveMenuSelection(displayName);

            var exact = _locations.FirstOrDefault(l =>
                string.Equals(l.displayName, displayName, StringComparison.OrdinalIgnoreCase));
            if (exact != null)
                return exact;

            return _locations.FirstOrDefault(l =>
                !string.IsNullOrEmpty(l.displayName) &&
                l.displayName.ToLowerInvariant().Contains(displayName.ToLowerInvariant()));
        }

        public List<NavLocation> Search(string query)
        {
            IEnumerable<NavLocation> list = _locations;

            if (!string.IsNullOrWhiteSpace(query))
            {
                query = query.Trim().ToLowerInvariant();
                list = _locations.Where(l =>
                    !string.IsNullOrEmpty(l.displayName) &&
                    (l.displayName.ToLowerInvariant().Contains(query) ||
                     LocationNaming.MenuLabel(l.displayName).ToLowerInvariant().Contains(query)));
            }

            return list
                .OrderBy(l => LocationNaming.KindSortOrder(LocationNaming.InferKind(l.displayName)))
                .ThenBy(l => l.displayName, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public List<string> SearchNames(string query)
        {
            return Search(query).Select(l => LocationNaming.MenuLabel(l.displayName)).ToList();
        }
    }
}
