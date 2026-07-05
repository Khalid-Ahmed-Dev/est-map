using TMPro;
using UnityEngine;

namespace ESTMap.Wayfinding
{
    /// <summary>
    /// Position reelle de la porte depuis Doors + TMP (pas le marqueur NavLocation qui peut etre decale).
    /// </summary>
    public static class DoorPositionResolver
    {
        static Transform _doorsRoot;

        public static Vector3 Resolve(string displayName, Vector3 fallback)
        {
            if (string.IsNullOrWhiteSpace(displayName))
                return fallback;

            if (!TryFindDoors(out Transform doors))
                return fallback;

            string target = Normalize(displayName);

            // 1) Etiquette TMP exacte (ex: "Salle 44").
            foreach (TMP_Text tmp in doors.GetComponentsInChildren<TMP_Text>(true))
            {
                string label = Normalize(CleanTmp(tmp.text));
                if (label == target)
                    return tmp.transform.position;
            }

            // 2) Cube salle (N) dans Doors.
            foreach (Transform t in doors.GetComponentsInChildren<Transform>(true))
            {
                if (!IsSalleCubeName(t.name)) continue;
                string fromName = LabelFromSalleObjectName(t.name);
                if (Normalize(fromName) != target) continue;

                TMP_Text near = FindTmpNear(t, doors);
                if (near != null)
                    return near.transform.position;

                var rend = t.GetComponent<Renderer>();
                if (rend != null)
                    return rend.bounds.center;
                return t.position;
            }

            // 3) Security (TMP "Campus security" ou objet security).
            if (target.Contains("security"))
            {
                foreach (TMP_Text tmp in doors.GetComponentsInChildren<TMP_Text>(true))
                {
                    string label = Normalize(CleanTmp(tmp.text));
                    if (label.Contains("security"))
                        return tmp.transform.position;
                }
                var sec = GameObject.Find("security");
                if (sec != null) return sec.transform.position;
            }

            return fallback;
        }

        static bool TryFindDoors(out Transform doors)
        {
            if (_doorsRoot != null)
            {
                doors = _doorsRoot;
                return true;
            }
            var go = GameObject.Find("Doors");
            if (go == null)
            {
                doors = null;
                return false;
            }
            _doorsRoot = go.transform;
            doors = _doorsRoot;
            return true;
        }

        static TMP_Text FindTmpNear(Transform salle, Transform doorsRoot)
        {
            TMP_Text best = null;
            float bestDist = 15f;
            if (salle.parent != null)
            {
                foreach (TMP_Text tmp in salle.parent.GetComponentsInChildren<TMP_Text>(true))
                {
                    string text = CleanTmp(tmp.text);
                    if (string.IsNullOrWhiteSpace(text)) continue;
                    float d = Vector3.Distance(salle.position, tmp.transform.position);
                    if (d < bestDist) { bestDist = d; best = tmp; }
                }
            }
            if (best != null) return best;
            foreach (TMP_Text tmp in doorsRoot.GetComponentsInChildren<TMP_Text>(true))
            {
                float d = Vector3.Distance(salle.position, tmp.transform.position);
                if (d < bestDist) { bestDist = d; best = tmp; }
            }
            return best;
        }

        static bool IsSalleCubeName(string name) =>
            name.StartsWith("salle", System.StringComparison.OrdinalIgnoreCase);

        static string LabelFromSalleObjectName(string objectName)
        {
            int i = objectName.IndexOf('(');
            int j = objectName.IndexOf(')');
            if (i >= 0 && j > i)
                return "Salle " + objectName.Substring(i + 1, j - i - 1).Trim();
            return objectName;
        }

        static string CleanTmp(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            foreach (string line in raw.Split('\n'))
            {
                string s = line.Trim().Trim('\'', '"').Trim();
                if (!string.IsNullOrWhiteSpace(s))
                    return s;
            }
            return null;
        }

        static string Normalize(string s) =>
            string.IsNullOrWhiteSpace(s) ? "" : s.Trim().ToLowerInvariant();
    }
}
