using UnityEngine;

namespace ESTMap.Wayfinding
{
    /// <summary>
    /// Camera GPS : derriere zakaria, regarde la direction du trajet.
    /// </summary>
    public class FollowCamera : MonoBehaviour
    {
        public Transform target;
        [Tooltip("Distance derriere le personnage (m).")]
        public float behindDistance = 5.5f;
        [Tooltip("Hauteur de la camera (m).")]
        public float height = 2.8f;
        [Tooltip("Hauteur du point regarde sur zakaria (m).")]
        public float lookHeight = 1.35f;
        public float positionSmooth = 6f;
        public float rotationSmooth = 8f;
        public bool active = true;
        [Tooltip("Active le suivi automatiquement au Play.")]
        public bool followOnPlay = true;

        NPCNavigator _navigator;
        Vector3 _savedPos;
        Quaternion _savedRot;
        bool _saved;

        void Awake()
        {
            EnsureTarget();
        }

        void Start()
        {
            EnsureTarget();
            if (followOnPlay)
            {
                active = true;
                SnapBehind();
            }
        }

        void EnsureTarget()
        {
            if (target != null)
            {
                if (_navigator == null)
                    _navigator = target.GetComponent<NPCNavigator>();
                return;
            }

            GameObject zakaria = GameObject.Find("zakaria");
            if (zakaria != null)
            {
                SetTarget(zakaria.transform);
                return;
            }

#if UNITY_2023_1_OR_NEWER
            var nav = FindFirstObjectByType<NPCNavigator>(FindObjectsInactive.Include);
#elif UNITY_2022_2_OR_NEWER
            var nav = FindFirstObjectByType<NPCNavigator>();
#else
            var nav = FindObjectOfType<NPCNavigator>();
#endif
            if (nav != null)
                SetTarget(nav.transform);
        }

        public void SetTarget(Transform t)
        {
            target = t;
            _navigator = t != null ? t.GetComponent<NPCNavigator>() : null;
        }

        public void SetActive(bool value)
        {
            if (value && !_saved)
            {
                _savedPos = transform.position;
                _savedRot = transform.rotation;
                _saved = true;
            }
            active = value;
            if (value)
                SnapBehind();
            if (!value && _saved)
            {
                transform.position = _savedPos;
                transform.rotation = _savedRot;
                _saved = false;
            }
        }

        /// <summary>Place la camera derriere zakaria immediatement.</summary>
        public void SnapBehind()
        {
            if (target == null) return;
            Vector3 fwd = GetFlatForward();
            transform.position = target.position - fwd * behindDistance + Vector3.up * height;
            Vector3 look = target.position + Vector3.up * lookHeight;
            if ((look - transform.position).sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.LookRotation(look - transform.position);
        }

        Vector3 GetFlatForward()
        {
            if (_navigator != null)
            {
                Vector3 vel = _navigator.MoveDirection;
                if (vel.sqrMagnitude > 0.04f)
                    return vel.normalized;
            }
            Vector3 f = target.forward;
            f.y = 0f;
            return f.sqrMagnitude > 0.01f ? f.normalized : Vector3.forward;
        }

        void LateUpdate()
        {
            if (target == null)
                EnsureTarget();
            if (!active || target == null) return;

            Vector3 fwd = GetFlatForward();
            Vector3 desiredPos = target.position - fwd * behindDistance + Vector3.up * height;
            transform.position = Vector3.Lerp(
                transform.position, desiredPos, positionSmooth * Time.deltaTime);

            Vector3 lookTarget = target.position + Vector3.up * lookHeight;
            Vector3 dir = lookTarget - transform.position;
            if (dir.sqrMagnitude < 0.01f) return;
            Quaternion desiredRot = Quaternion.LookRotation(dir);
            transform.rotation = Quaternion.Slerp(
                transform.rotation, desiredRot, rotationSmooth * Time.deltaTime);
        }
    }
}
