
using Fusion;
using UnityEngine;
using UnityEngine.AI;
using System.Collections.Generic;

public class JMG_GhostButlerPatrol : NetworkBehaviour
{
    [Header("Patrol Settings")]
    [SerializeField] private Transform[] waypoints;
    [SerializeField] private float patrolSpeed = 2.5f;
    [SerializeField] private float waitTime = 2f;

    [Header("Player Detection Area")]
    [SerializeField] private BoxCollider chaseArea1;
    [SerializeField] private BoxCollider chaseArea2;

    [SerializeField] private float detectionRange = 12f;
    [SerializeField] private float eyeHeight = 1.5f;
    [SerializeField] private float playerHeight = 1f;
    [SerializeField] private float maxVerticalDifference = 1.5f;

    [Header("Chase Settings")]
    [SerializeField] private float chaseSpeed = 5f;
    [SerializeField] private float destinationUpdateInterval = 0.2f;

    [Header("Maid Area Avoidance")]
    [SerializeField] private BoxCollider maidArea;
    [SerializeField] private float maidAreaDetourPadding = 1.5f;

    [Header("Animation")]
    [SerializeField] private Animator animator;

    private static readonly int GhostStateHash =
        Animator.StringToHash("GhostState");

    private const int IDLE = 0;
    private const int MOVE = 1;
    private const int CHASE = 2;

    private NavMeshAgent agent;
    private Transform player;

    private int currentWaypointIndex;

    private float waitTimer;
    private float destinationTimer;

    private bool isWaiting;
    private bool isChasing;
    private bool isDetouring;

    private Vector3 originalDestination;

    private readonly List<GameObject> taggedPlayers =
        new List<GameObject>();

    public override void Spawned()
    {
        agent = GetComponent<NavMeshAgent>();

        if (agent == null)
        {
            Debug.LogError("[Butler] NavMeshAgent가 없습니다.");
            enabled = false;
            return;
        }

        // Host만 AI 이동 제어
        if (!HasStateAuthority)
        {
            agent.enabled = false;
            return;
        }

        agent.enabled = true;

        if (!agent.isOnNavMesh)
        {
            Debug.LogError("[Butler] NavMesh 위에 배치되어 있지 않습니다.");
            enabled = false;
            return;
        }

        if (waypoints == null || waypoints.Length == 0)
        {
            Debug.LogError("[Butler] Waypoint가 설정되지 않았습니다.");
            enabled = false;
            return;
        }

        if (chaseArea1 == null || chaseArea2 == null)
        {
            Debug.LogError("[Butler] Chase Area 2개를 연결해주세요.");
            enabled = false;
            return;
        }

        if (animator == null)
            animator = GetComponentInChildren<Animator>(true);

        if (animator != null)
            animator.applyRootMotion = false;

        agent.speed = patrolSpeed;
        agent.acceleration = 8f;
        agent.angularSpeed = 180f;
        agent.stoppingDistance = 0.2f;
        agent.isStopped = false;

        currentWaypointIndex = 0;

        MoveToNextWaypoint();
    }

    private void Update()
    {
        if (!HasStateAuthority)
            return;

        if (agent == null || !agent.enabled || !agent.isOnNavMesh)
            return;

        // 추격 중
        if (isChasing)
        {
            UpdateChase();
            return;
        }

        // 플레이어 감지
        Transform detectedPlayer = FindVisiblePlayer();

        if (detectedPlayer != null)
        {
            StartChase(detectedPlayer);
            return;
        }

        // 일반 순찰
        Patrol();
    }

    // =================================
    // PLAYER DETECTION
    // =================================

    private Transform FindVisiblePlayer()
    {
        taggedPlayers.Clear();

        GameObject.FindGameObjectsWithTag("Player", taggedPlayers);

        Transform closestPlayer = null;
        float closestDistance = detectionRange;

        foreach (GameObject obj in taggedPlayers)
        {
            if (obj == null || !obj.activeInHierarchy)
                continue;

            Transform candidate = obj.transform;

            // 두 Box Collider 중 하나라도 안에 있어야 함
            if (!IsInsideChaseArea(candidate.position))
                continue;

            float verticalDifference =
                Mathf.Abs(transform.position.y - candidate.position.y);

            if (verticalDifference > maxVerticalDifference)
                continue;

            float distance =
                Vector3.Distance(transform.position, candidate.position);

            if (distance > closestDistance)
                continue;

            if (!CanSeePlayer(candidate))
                continue;

            closestDistance = distance;
            closestPlayer = candidate;
        }

        return closestPlayer;
    }

    private bool IsInsideChaseArea(Vector3 position)
    {
        return IsInsideBox(chaseArea1, position) ||
               IsInsideBox(chaseArea2, position);
    }

    private bool IsInsideBox(BoxCollider box, Vector3 position)
    {
        if (box == null || !box.enabled)
            return false;

        Vector3 localPosition =
            box.transform.InverseTransformPoint(position);

        Vector3 center = box.center;
        Vector3 halfSize = box.size * 0.5f;

        return
            localPosition.x >= center.x - halfSize.x &&
            localPosition.x <= center.x + halfSize.x &&
            localPosition.y >= center.y - halfSize.y &&
            localPosition.y <= center.y + halfSize.y &&
            localPosition.z >= center.z - halfSize.z &&
            localPosition.z <= center.z + halfSize.z;
    }

    private bool CanSeePlayer(Transform target)
    {
        if (!GhostSight.Available(target))
            return false;

        Vector3 origin =
            transform.position + Vector3.up * eyeHeight;

        Vector3 targetPosition =
            target.position + Vector3.up * playerHeight;

        if (Vector3.Distance(origin, targetPosition) > detectionRange)
            return false;

        return GhostSight.Clear(
            transform,
            target,
            origin,
            targetPosition
        );
    }

    // =================================
    // CHASE
    // =================================

    private void StartChase(Transform target)
    {
        player = target;

        isChasing = true;
        isWaiting = false;
        isDetouring = false;

        destinationTimer = 0f;

        agent.isStopped = false;
        agent.speed = chaseSpeed;
        agent.ResetPath();

        SetGhostState(CHASE);

        Debug.Log("[Butler] 플레이어 발견! 추격 시작!");
    }

    private void UpdateChase()
    {
        if (player == null || !player.gameObject.activeInHierarchy)
        {
            ReturnToPatrol();
            return;
        }

        // 두 추격 영역을 모두 벗어나면 추격 종료
        if (!IsInsideChaseArea(player.position))
        {
            ReturnToPatrol();
            return;
        }

        float verticalDifference =
            Mathf.Abs(transform.position.y - player.position.y);

        if (verticalDifference > maxVerticalDifference)
        {
            ReturnToPatrol();
            return;
        }

        agent.isStopped = false;
        agent.speed = chaseSpeed;

        destinationTimer -= Time.deltaTime;

        if (destinationTimer <= 0f)
        {
            agent.SetDestination(player.position);
            destinationTimer = destinationUpdateInterval;
        }

        SetGhostState(CHASE);
    }

    private void ReturnToPatrol()
    {
        isChasing = false;
        player = null;

        isDetouring = false;
        isWaiting = false;

        destinationTimer = 0f;

        agent.isStopped = false;
        agent.speed = patrolSpeed;
        agent.ResetPath();

        SetGhostState(MOVE);

        MoveToNextWaypoint();

        Debug.Log("[Butler] 추격 종료! 순찰 복귀!");
    }

    // =================================
    // PATROL
    // =================================

    private void Patrol()
    {
        if (agent.pathPending)
            return;

        if (agent.remainingDistance >
            agent.stoppingDistance + 0.2f)
            return;

        // 우회 지점 도착 후 원래 Waypoint로 이동
        if (isDetouring)
        {
            isDetouring = false;
            agent.isStopped = false;

            if (agent.SetDestination(originalDestination))
            {
                SetGhostState(MOVE);
                return;
            }
        }

        if (!isWaiting)
        {
            isWaiting = true;
            waitTimer = waitTime;

            SetGhostState(IDLE);
            return;
        }

        waitTimer -= Time.deltaTime;

        if (waitTimer <= 0f)
        {
            isWaiting = false;
            MoveToNextWaypoint();
        }
    }

    private void MoveToNextWaypoint()
    {
        if (waypoints == null || waypoints.Length == 0)
            return;

        int checkedCount = 0;

        while (checkedCount < waypoints.Length)
        {
            Transform target = waypoints[currentWaypointIndex];

            currentWaypointIndex++;

            if (currentWaypointIndex >= waypoints.Length)
                currentWaypointIndex = 0;

            checkedCount++;

            if (target == null)
                continue;

            if (!NavMesh.SamplePosition(
                target.position,
                out NavMeshHit hit,
                2f,
                agent.areaMask))
                continue;

            originalDestination = hit.position;

            if (maidArea != null &&
                PathCrossesMaidArea(hit.position))
            {
                if (TryFindMaidAreaDetour(
                    hit.position,
                    out Vector3 detour))
                {
                    isDetouring = true;

                    if (agent.SetDestination(detour))
                    {
                        SetGhostState(MOVE);
                        return;
                    }

                    isDetouring = false;
                }

                Debug.LogWarning(
                    "[Butler] 메이드 구역 우회 경로를 찾지 못했습니다."
                );

                continue;
            }

            if (agent.SetDestination(hit.position))
            {
                isDetouring = false;
                SetGhostState(MOVE);
                return;
            }
        }

        Debug.LogWarning("[Butler] 이동 가능한 Waypoint가 없습니다.");
    }

    // =================================
    // MAID AREA AVOIDANCE
    // =================================

    private bool PathCrossesMaidArea(Vector3 destination)
    {
        if (maidArea == null || !maidArea.enabled)
            return false;

        NavMeshPath navPath = new NavMeshPath();

        if (!agent.CalculatePath(destination, navPath))
            return false;

        if (navPath.status != NavMeshPathStatus.PathComplete)
            return false;

        return PathCrossesArea(navPath);
    }

    private bool PathCrossesArea(NavMeshPath navPath)
    {
        Bounds bounds = maidArea.bounds;

        bounds.Expand(new Vector3(
            maidAreaDetourPadding * 2f,
            0f,
            maidAreaDetourPadding * 2f
        ));

        Vector3[] corners = navPath.corners;

        for (int i = 0; i < corners.Length - 1; i++)
        {
            for (int j = 0; j <= 20; j++)
            {
                Vector3 point = Vector3.Lerp(
                    corners[i],
                    corners[i + 1],
                    j / 20f
                );

                if (bounds.Contains(point))
                    return true;
            }
        }

        return false;
    }

    private bool TryFindMaidAreaDetour(
        Vector3 finalDestination,
        out Vector3 bestPoint)
    {
        bestPoint = Vector3.zero;

        Bounds bounds = maidArea.bounds;

        float offset =
            maidAreaDetourPadding + agent.radius + 0.5f;

        float minX = bounds.min.x - offset;
        float maxX = bounds.max.x + offset;
        float minZ = bounds.min.z - offset;
        float maxZ = bounds.max.z + offset;

        Vector3[] candidates =
        {
            new Vector3(minX, transform.position.y, minZ),
            new Vector3(minX, transform.position.y, maxZ),
            new Vector3(maxX, transform.position.y, minZ),
            new Vector3(maxX, transform.position.y, maxZ),

            new Vector3(minX, transform.position.y, bounds.center.z),
            new Vector3(maxX, transform.position.y, bounds.center.z),
            new Vector3(bounds.center.x, transform.position.y, minZ),
            new Vector3(bounds.center.x, transform.position.y, maxZ)
        };

        float shortestDistance = float.PositiveInfinity;
        bool found = false;

        NavMeshPath firstPath = new NavMeshPath();
        NavMeshPath secondPath = new NavMeshPath();

        foreach (Vector3 candidate in candidates)
        {
            if (!NavMesh.SamplePosition(
                candidate,
                out NavMeshHit hit,
                3f,
                agent.areaMask))
                continue;

            Vector3 point = hit.position;

            if (!NavMesh.CalculatePath(
                transform.position,
                point,
                agent.areaMask,
                firstPath))
                continue;

            if (firstPath.status != NavMeshPathStatus.PathComplete ||
                PathCrossesArea(firstPath))
                continue;

            if (!NavMesh.CalculatePath(
                point,
                finalDestination,
                agent.areaMask,
                secondPath))
                continue;

            if (secondPath.status != NavMeshPathStatus.PathComplete ||
                PathCrossesArea(secondPath))
                continue;

            float distance =
                GetPathLength(firstPath) +
                GetPathLength(secondPath);

            if (distance < shortestDistance)
            {
                shortestDistance = distance;
                bestPoint = point;
                found = true;
            }
        }

        return found;
    }

    private float GetPathLength(NavMeshPath navPath)
    {
        float length = 0f;
        Vector3[] corners = navPath.corners;

        for (int i = 1; i < corners.Length; i++)
        {
            length += Vector3.Distance(
                corners[i - 1],
                corners[i]
            );
        }

        return length;
    }

    // =================================
    // ANIMATION
    // =================================

    private void SetGhostState(int state)
    {
        if (animator == null)
            return;

        if (animator.GetInteger(GhostStateHash) != state)
            animator.SetInteger(GhostStateHash, state);
    }
}
