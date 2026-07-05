using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace ESTMap.Wayfinding
{
    /// <summary>
    /// Pilote zakaria sur le Walkway jusqu'a la destination choisie.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class NPCNavigator : MonoBehaviour
    {
        [Header("Vitesses")]
        public float walkSpeed = 1.6f;
        public float runSpeed = 4.5f;
        public float angularSpeed = 300f;
        public float acceleration = 12f;
        public float stoppingDistance = 0.55f;

        [Header("Animation (Mixamo)")]
        public Animator animator;
        public string speedParam = "Speed";
        public float animDamp = 0.12f;

        [Header("Echantillonnage NavMesh")]
        public float sampleRadius = 25f;

        [Header("Rotation sur place")]
        public float turnSpeed = 140f;
        private float _pendingTurn;

        public bool IsRunning { get; private set; }
        public bool HasArrived { get; private set; }
        public bool IsNavigating { get; private set; }

        private NavMeshAgent _agent;
        private readonly Queue<Vector3> _route = new Queue<Vector3>();
        private bool _manualWalk;
        private bool _precalculatedRoute;
        private Vector3 _walkTarget;
        private Vector3 _finalDestination;
        private Vector3 _doorTarget;
        private bool _hasDoorTarget;
        private float _stuckTimer;

        private Vector3 _lastValidPos;
        private bool _hasValidPos;

        public Vector3 MoveDirection
        {
            get
            {
                if (!_manualWalk && _agent.isOnNavMesh && _agent.velocity.sqrMagnitude > 0.02f)
                    return new Vector3(_agent.velocity.x, 0f, _agent.velocity.z);
                if (_manualWalk)
                {
                    Vector3 d = _walkTarget - transform.position;
                    d.y = 0f;
                    if (d.sqrMagnitude > 0.02f) return d;
                }
                Vector3 f = transform.forward;
                f.y = 0f;
                return f;
            }
        }

        public event System.Action OnArrived;

        private void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            _agent.radius = NavAgentSettings.Radius;
            _agent.height = NavAgentSettings.Height;
            _agent.baseOffset = NavAgentSettings.BaseOffset;
            _agent.angularSpeed = angularSpeed;
            _agent.acceleration = acceleration;
            _agent.stoppingDistance = stoppingDistance;
            _agent.speed = walkSpeed;
            _agent.autoBraking = true;
            _agent.autoTraverseOffMeshLink = true;
            _agent.updateRotation = true;
            _agent.updateUpAxis = true;
            _agent.updatePosition = true;
            _agent.enabled = false;

            if (animator == null)
                animator = GetComponentInChildren<Animator>();
        }

        private void Start()
        {
            StartCoroutine(InitOnNavMesh());
        }

        private IEnumerator InitOnNavMesh()
        {
            Vector3 spawnPos = transform.position;
            _agent.enabled = false;

            for (int i = 0; i < 150; i++)
            {
                if (NavMeshBootstrap.EnsureLoaded()) break;
                yield return null;
            }

            Vector3 onWalk = spawnPos;
            bool placed = false;
            for (int attempt = 0; attempt < 50; attempt++)
            {
                float radius = 8f + attempt * 3f;
                if (WalkwayRouter.FindNearestWalkPoint(spawnPos, out Vector3 near, radius) ||
                    TrySnapNear(spawnPos, radius, out near))
                {
                    onWalk = near;
                    placed = TryPlaceAgentOnNavMesh(onWalk);
                    if (placed) break;
                }
                yield return null;
            }

            if (!placed)
            {
                _agent.enabled = false;
                _manualWalk = NavMesh.CalculateTriangulation().vertices.Length == 0;
                if (_manualWalk)
                    Debug.LogWarning("[Wayfinding] NavMesh absente : marche manuelle sur Walkway.");
                else
                    Debug.LogWarning("[Wayfinding] zakaria pas sur NavMesh. Lance Tools > EST map > Reparer NavMesh Walkway.");
                yield break;
            }

            _manualWalk = false;
            RememberPosition();
        }

        bool TryPlaceAgentOnNavMesh(Vector3 worldPos)
        {
            if (!NavMesh.SamplePosition(worldPos, out NavMeshHit hit, 6f, NavMesh.AllAreas))
                return false;

            _agent.enabled = false;
            transform.position = hit.position;

            _agent.enabled = true;
            if (!_agent.isOnNavMesh)
                return false;

            if (!_agent.Warp(hit.position))
                return false;

            transform.position = hit.position;
            return _agent.isOnNavMesh;
        }

        bool TryAgentWarp(Vector3 worldPos)
        {
            return TryPlaceAgentOnNavMesh(worldPos);
        }

        void RememberPosition()
        {
            _lastValidPos = transform.position;
            _hasValidPos = true;
        }

        static bool HasNavMeshData() =>
            NavMesh.CalculateTriangulation().vertices.Length > 0;

        bool TrySnapNear(Vector3 pos, float radius, out Vector3 result)
        {
            if (HasNavMeshData())
            {
                if (WalkwayRouter.SampleNavMeshStrict(pos, out result, 1.4f))
                    return true;
                if (NavMesh.SamplePosition(pos, out NavMeshHit wide, radius, NavMesh.AllAreas))
                {
                    result = wide.position;
                    return true;
                }
            }
            if (WalkwayRouter.SnapRoutePoint(pos, out result))
                return true;
            result = pos;
            return false;
        }

        private bool SnapToWalkway(Vector3 pos, out Vector3 result) =>
            TrySnapNear(pos, Mathf.Max(sampleRadius, 15f), out result);

        public bool WarpTo(Vector3 worldPos)
        {
            if (!TrySnapNear(worldPos, Mathf.Max(sampleRadius, 15f), out Vector3 p))
                return false;

            transform.position = p;
            if (TryAgentWarp(p))
                return true;

            return true;
        }

        public bool GoTo(Vector3 worldPos)
        {
            if (!SnapToWalkway(worldPos, out Vector3 dest))
                return false;
            _hasDoorTarget = false;
            _precalculatedRoute = false;
            _finalDestination = dest;
            IsNavigating = true;
            HasArrived = false;
            _stuckTimer = 0f;
            return BeginMoveTo(dest);
        }

        public bool GoToRoute(IReadOnlyList<Vector3> waypoints, Vector3 doorTarget, bool approachDoor)
        {
            _route.Clear();
            _hasDoorTarget = approachDoor;
            _doorTarget = doorTarget;
            _precalculatedRoute = true;
            _stuckTimer = 0f;
            IsNavigating = true;
            HasArrived = false;

            if (waypoints == null || waypoints.Count == 0)
                return false;

            var chain = new List<Vector3>();
            foreach (Vector3 wp in waypoints)
            {
                if (!SnapToWalkway(wp, out Vector3 p))
                    WalkwayRouter.ProjectOnWalkway(wp, out p);
                if (chain.Count == 0 || Vector3.Distance(chain[chain.Count - 1], p) > 0.1f)
                    chain.Add(p);
            }
            if (chain.Count == 0)
                return false;

            _finalDestination = approachDoor ? doorTarget : chain[chain.Count - 1];

            bool useAgent = EnsureAgentReady();
            if (!useAgent)
                WalkwayRouter.DensifyRouteOnWalkway(chain, 0.45f);

            int startIdx = 0;
            for (int i = 0; i < chain.Count; i++)
            {
                if (DistanceTo(chain[i]) > 0.45f)
                {
                    startIdx = i;
                    break;
                }
                startIdx = i + 1;
            }

            if (startIdx >= chain.Count)
                startIdx = chain.Count - 1;

            for (int i = startIdx + 1; i < chain.Count; i++)
                _route.Enqueue(chain[i]);

            return BeginMoveTo(chain[startIdx]);
        }

        private bool BeginMoveTo(Vector3 dest)
        {
            HasArrived = false;
            _stuckTimer = 0f;
            if (EnsureAgentReady())
                return BeginAgentMove(dest);
            return BeginManualMove(dest);
        }

        private bool EnsureAgentReady()
        {
            if (!HasNavMeshData())
                return false;

            _manualWalk = false;

            if (_agent.isOnNavMesh && _agent.enabled)
                return true;

            if (WalkwayRouter.FindNearestWalkPoint(transform.position, out Vector3 near) ||
                SnapToWalkway(transform.position, out near))
            {
                if (TryPlaceAgentOnNavMesh(near))
                    return true;
            }

            for (int i = 0; i < 8; i++)
            {
                if (WalkwayRouter.SampleNavMeshStrict(transform.position, out Vector3 strict, 1.5f) &&
                    TryPlaceAgentOnNavMesh(strict))
                    return true;
                if (SnapToWalkway(transform.position, out Vector3 start) &&
                    TryPlaceAgentOnNavMesh(start))
                    return true;
            }

            return _agent.isOnNavMesh && _agent.enabled;
        }

        public void SetRunning(bool running)
        {
            IsRunning = running;
            _agent.speed = running ? runSpeed : walkSpeed;
        }

        private bool BeginAgentMove(Vector3 dest)
        {
            _manualWalk = false;
            if (!SnapToWalkway(dest, out Vector3 onMesh))
                onMesh = dest;

            _walkTarget = onMesh;
            _agent.isStopped = false;

            if (!_precalculatedRoute)
            {
                var path = new NavMeshPath();
                if (NavMesh.CalculatePath(transform.position, onMesh, NavMesh.AllAreas, path) &&
                    path.status != NavMeshPathStatus.PathInvalid &&
                    path.corners != null && path.corners.Length > 2)
                {
                    for (int i = 2; i < path.corners.Length; i++)
                        _route.Enqueue(path.corners[i]);
                    onMesh = path.corners[1];
                    _walkTarget = onMesh;
                }
            }

            if (_agent.SetDestination(onMesh))
            {
                RememberPosition();
                return true;
            }

            if (HasNavMeshData())
                return false;
            return BeginManualMove(onMesh);
        }

        private bool BeginManualMove(Vector3 dest)
        {
            if (HasNavMeshData())
                return BeginAgentMove(dest);

            _manualWalk = true;
            _agent.enabled = false;
            if (!WalkwayRouter.ProjectOnWalkway(dest, out _walkTarget))
                _walkTarget = dest;
            return true;
        }

        public void StopNav()
        {
            _route.Clear();
            _manualWalk = false;
            _precalculatedRoute = false;
            _hasDoorTarget = false;
            IsNavigating = false;
            _stuckTimer = 0f;
            if (_agent.isOnNavMesh)
            {
                _agent.isStopped = true;
                _agent.ResetPath();
            }
        }

        public void TurnLeft() => Turn(-90f);
        public void TurnRight() => Turn(90f);

        public void Turn(float degrees)
        {
            _pendingTurn += degrees;
            if (animator != null)
            {
                string trig = degrees < 0f ? "TurnLeft" : "TurnRight";
                if (HasParameter(trig))
                    animator.SetTrigger(trig);
            }
        }

        private bool HasParameter(string paramName)
        {
            if (animator == null) return false;
            foreach (var p in animator.parameters)
                if (p.name == paramName) return true;
            return false;
        }

        private void Update()
        {
            if (!IsNavigating || HasArrived)
                return;

            if (_manualWalk && EnsureAgentReady())
            {
                Vector3 next = _route.Count > 0 ? _route.Peek() : _walkTarget;
                BeginAgentMove(next);
            }

            if (_manualWalk)
                UpdateManual();
            else
                UpdateAgent();

            float speed = _manualWalk
                ? (IsRunning ? runSpeed : walkSpeed)
                : _agent.velocity.magnitude;

            if (animator != null && !string.IsNullOrEmpty(speedParam))
                animator.SetFloat(speedParam, speed, animDamp, Time.deltaTime);

            if (Mathf.Abs(_pendingTurn) > 0.05f && speed < 0.1f)
            {
                float step = Mathf.Clamp(_pendingTurn, -turnSpeed * Time.deltaTime, turnSpeed * Time.deltaTime);
                transform.Rotate(0f, step, 0f, Space.World);
                _pendingTurn -= step;
            }
        }

        private void LateUpdate()
        {
            if (HasArrived || !IsNavigating) return;

            if (_agent.enabled && _agent.isOnNavMesh)
            {
                RememberPosition();
                return;
            }

            if (HasNavMeshData() &&
                WalkwayRouter.SampleNavMeshStrict(transform.position, out Vector3 strict, 1.2f))
            {
                transform.position = strict;
                RememberPosition();
                return;
            }

            if (_hasValidPos && HasNavMeshData())
                transform.position = _lastValidPos;
        }

        void UpdateManual()
        {
            float spd = IsRunning ? runSpeed : walkSpeed;
            if (!WalkwayRouter.TryMoveStep(transform.position, _walkTarget, spd * Time.deltaTime, out Vector3 next))
            {
                _stuckTimer += Time.deltaTime;
                if (_hasValidPos)
                    transform.position = _lastValidPos;
            }
            else
            {
                transform.position = next;
                RememberPosition();
                _stuckTimer = 0f;
            }

            Vector3 flat = _walkTarget - transform.position;
            flat.y = 0f;
            if (flat.sqrMagnitude > 0.05f)
                transform.rotation = Quaternion.Slerp(transform.rotation,
                    Quaternion.LookRotation(flat.normalized), 10f * Time.deltaTime);

            if (DistanceTo(_walkTarget) <= stoppingDistance + 0.1f)
                AdvanceRoute();
            else if (_stuckTimer > 2f)
            {
                _stuckTimer = 0f;
                AdvanceRoute();
            }
        }

        void UpdateAgent()
        {
            if (!_agent.isOnNavMesh)
            {
                if (EnsureAgentReady())
                    BeginAgentMove(_walkTarget);
                return;
            }

            if (_agent.pathPending)
                return;

            float dist = DistanceTo(_walkTarget);
            bool close = dist <= stoppingDistance + 0.25f;
            bool agentDone = _agent.remainingDistance <= _agent.stoppingDistance + 0.15f &&
                             _agent.velocity.sqrMagnitude < 0.04f;

            if (close || agentDone)
            {
                AdvanceRoute();
                return;
            }

            if (_agent.velocity.sqrMagnitude < 0.02f && dist > stoppingDistance + 0.8f)
            {
                _stuckTimer += Time.deltaTime;
                if (_stuckTimer > 2f)
                {
                    _stuckTimer = 0f;
                    AdvanceRoute();
                }
            }
            else
            {
                _stuckTimer = 0f;
            }
        }

        void AdvanceRoute()
        {
            if (_route.Count > 0)
            {
                BeginMoveTo(_route.Dequeue());
                return;
            }

            if (_hasDoorTarget && DistanceTo(_doorTarget) > stoppingDistance + 0.2f)
            {
                Vector3 door = _doorTarget;
                if (SnapToWalkway(door, out Vector3 near))
                    door = near;
                _hasDoorTarget = false;
                BeginMoveTo(door);
                return;
            }

            if (DistanceTo(_finalDestination) > stoppingDistance + 0.5f)
            {
                BeginMoveTo(_finalDestination);
                return;
            }

            HasArrived = true;
            IsNavigating = false;
            _precalculatedRoute = false;
            OnArrived?.Invoke();
        }

        float DistanceTo(Vector3 p)
        {
            if (Mathf.Abs(p.y - transform.position.y) > 0.6f)
                return Vector3.Distance(transform.position, p);
            return Vector3.Distance(
                new Vector3(transform.position.x, 0f, transform.position.z),
                new Vector3(p.x, 0f, p.z));
        }
    }
}
