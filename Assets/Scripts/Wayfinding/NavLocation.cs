using UnityEngine;

namespace ESTMap.Wayfinding
{
    /// <summary>
    /// Marque un lieu navigable de l'ecole (ex: "Salle 1", "Security", "Service 1").
    /// Sert de point de depart ou de destination pour le NPC.
    /// </summary>
    public class NavLocation : MonoBehaviour
    {
        [Tooltip("Nom affiche dans le menu de recherche (ex: Salle 1, Security).")]
        public string displayName;

        public Vector3 Position => DoorPosition;

        /// <summary>Position devant la porte (TMP Doors — position exacte).</summary>
        public Vector3 DoorPosition =>
            DoorPositionResolver.Resolve(displayName, transform.position);

        /// <summary>Position sur le NavMesh au bon etage (couloir / escalier).</summary>
        public Vector3 NavPosition
        {
            get
            {
                Vector3 door = DoorPosition;
                if (WalkwayRouter.SnapRoutePoint(door, out Vector3 p))
                    return p;
                return door;
            }
        }

        private void Reset()
        {
            if (string.IsNullOrEmpty(displayName))
                displayName = name;
        }

        private void OnDrawGizmos()
        {
            var kind = LocationNaming.InferKind(displayName);
            Gizmos.color = LocationNaming.ColorForKind(kind);
            Gizmos.DrawWireSphere(transform.position, 0.45f);
            Gizmos.DrawLine(transform.position, transform.position + Vector3.up * 1.8f);
        }
    }
}
