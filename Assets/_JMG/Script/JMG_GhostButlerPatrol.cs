using Fusion;
using UnityEngine;
using UnityEngine.AI;
using System.Collections.Generic;
using KTS;

public class JMG_GhostButlerPatrol : NetworkBehaviour, IButlerVaseListener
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
    [SerializeField] private bool debugDetection = true;

    [Header("Chase Settings")]
    [SerializeField] private float chaseSpeed = 5f;
    [SerializeField] private float destinationUpdateInterval = 0.2f;

    [Header("Attack Settings")]
    [SerializeField] private float attackRange = 2.5f;
    [SerializeField] private float attackAnimationDuration = 5.42f;
    [SerializeField] private float attackRecoveryDuration = 1.5f;
    [SerializeField] private float attackHitTime = 0.45f;
    [SerializeField] private int attackDamage = 1;

    [Header("Butler Grab / Neck Snap / Throw")]
    [SerializeField] private Transform grabPoint;
    [SerializeField, Min(0f)] private float grabStartTime = 0.25f;
    [Tooltip("잡은 뒤 던지기까지의 시간. 목 꺾기는 이 시점 직전에 재생됩니다.")]
    [SerializeField, Min(0f)] private float killDelayAfterGrab = 4.6f;
    [SerializeField, Min(0f)] private float neckSnapLeadTime = 0.45f;
    [SerializeField, Min(0.1f)] private float throwDuration = 0.65f;
    [SerializeField, Min(0f)] private float throwHorizontalSpeed = 5f;
    [SerializeField, Min(0f)] private float throwUpwardSpeed = 5.5f;
    private float killDelayTimer;
    [SerializeField] private bool debugGrabAttack = true;

    [Header("Maid Area Avoidance")]
    [SerializeField] private BoxCollider maidArea;
    [SerializeField] private float maidAreaDetourPadding = 1.5f;
    [SerializeField] private float detourSampleRadius = 2.5f;
    [SerializeField] private bool debugMaidArea = true;

    [Header("Vase Cleaning")]
    [SerializeField, Min(0.1f)] private float cleaningDuration = 12f;
    [SerializeField, Min(0.1f)] private float vaseArrivalTolerance = 0.35f;
    [SerializeField] private bool debugVaseCleaning = true;

    [Header("Animation")]
    [SerializeField] private Animator animator;

    private static readonly int GhostStateHash = Animator.StringToHash("GhostState");
    private const int IDLE = 0;
    private const int MOVE = 1;
    private const int CHASE = 2;
    private const int ATTACK = 3;
    private const int COMBAT_IDLE = 4;
    private const int CANDLE = 5;

    private NavMeshAgent agent;
    private Transform player;
    private int currentWaypointIndex;
    private float waitTimer;
    private float destinationTimer;
    private float attackTimer;
    private float attackElapsedTimer;
    private float recoveryTimer;
    private bool isWaiting;
    private bool isChasing;
    private bool isDetouring;
    private bool isAttacking;
    private bool isRecovering;
    private bool hasAppliedAttackDamage;
    private bool hasGrabbedPlayer;
    private bool hasNeckSnapped;
    private PlayerMovement grabbedMovement;
    private Vector3 originalDestination;

    // Vase investigation state. All callbacks and movement decisions run on State Authority.
    private ButlerRoomStory vaseQuest;
    private Vector3 vasePosition;
    private int vaseIncident;
    private float cleaningTimer;
    private bool hasPendingVase;
    private bool isInvestigatingVase;
    private bool isCleaningVase;
    private bool isVaseDetouring;
    private Vector3 vaseFinalDestination;

    private readonly List<GameObject> taggedPlayers = new List<GameObject>();

    // Called by the host before Fusion invokes Spawned on the runtime prefab.
    public void BindWestRoute(Transform[] points, BoxCollider first, BoxCollider second, BoxCollider exclusion)
    {
        waypoints = points;
        chaseArea1 = first;
        chaseArea2 = second;
        maidArea = exclusion;
    }

    public override void Spawned()
    {
        agent = GetComponent<NavMeshAgent>();
        if (agent == null)
        {
            Debug.LogError("[Butler] NavMeshAgent가 없습니다.");
            enabled = false;
            return;
        }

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

        if (grabPoint == null && debugGrabAttack)
            Debug.LogWarning("[Butler] GrabPoint가 연결되지 않았습니다. 공격 시 플레이어를 들어 올릴 수 없습니다.", this);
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
        if (!HasStateAuthority || agent == null || !agent.enabled || !agent.isOnNavMesh)
            return;

        // 파손 지점에 도착할 때까지 유인 우선. 청소 중에는 기존 감지 규칙을 적용한다.
        if (hasPendingVase)
        {
            StartPendingVaseInvestigation();
            return;
        }
        if (isInvestigatingVase && !isCleaningVase)
        {
            UpdateVaseInvestigation();
            return;
        }

        if (isAttacking)
        {
            UpdateAttack();
            return;
        }
        if (isRecovering)
        {
            UpdateAttackRecovery();
            return;
        }
        if (isChasing)
        {
            UpdateChase();
            return;
        }

        if (isCleaningVase)
        {
            Transform cleaningInterruptedBy = FindVisiblePlayer();
            if (cleaningInterruptedBy != null)
            {
                StartChase(cleaningInterruptedBy);
                return;
            }

            UpdateVaseCleaning();
            return;
        }

        Transform detected = FindVisiblePlayer();
        if (detected != null)
        {
            StartChase(detected);
            return;
        }

        Patrol();
    }

    // PLAYER DETECTION
    private Transform FindVisiblePlayer()
    {
        taggedPlayers.Clear();
        GameObject.FindGameObjectsWithTag("Player", taggedPlayers);

        if (debugDetection && taggedPlayers.Count == 0)
            Debug.LogWarning("[Butler][감지] Player 태그 오브젝트를 찾지 못했습니다. Host에서 Player 오브젝트의 Tag를 확인하세요.");

        Transform closest = null;
        float closestDistance = detectionRange;

        foreach (GameObject obj in taggedPlayers)
        {
            if (obj == null || !obj.activeInHierarchy)
                continue;

            Transform candidate = obj.transform;
            if (isCleaningVase && vaseQuest && vaseQuest.IsCleaning)
            {
                // A tagged character model and its player root must use the same approach angle.
                var owner = candidate.GetComponentInParent<PlayerInteraction>();
                Vector3 feet = owner ? owner.transform.position : candidate.position;
                if (vaseQuest.InRearCone(feet - transform.position, transform.forward))
                    continue;
            }

            if (!IsInsideChaseArea(candidate.position))
            {
                if (debugDetection) Debug.Log("[Butler][감지 제외] 추격 영역 밖: " + obj.name);
                continue;
            }

            float vertical = Mathf.Abs(transform.position.y - candidate.position.y);
            if (vertical > maxVerticalDifference)
            {
                if (debugDetection) Debug.Log("[Butler][감지 제외] 높이 차이: " + vertical.ToString("F2"));
                continue;
            }

            float distance = Vector3.Distance(transform.position, candidate.position);
            if (distance > closestDistance)
            {
                if (debugDetection) Debug.Log("[Butler][감지 제외] 감지 거리 초과: " + distance.ToString("F2"));
                continue;
            }

            if (!CanSeePlayer(candidate))
            {
                if (debugDetection) Debug.Log("[Butler][감지 제외] 시야가 막혔거나 플레이어 콜라이더를 찾지 못함: " + obj.name);
                continue;
            }

            closestDistance = distance;
            closest = candidate;
        }
        return closest;
    }

    private bool IsInsideChaseArea(Vector3 position)
    {
        return IsInsideBoxXZ(chaseArea1, position) || IsInsideBoxXZ(chaseArea2, position);
    }

    // 추격 구역은 XZ 평면 기준으로 판정한다. 플레이어 루트 피벗 높이 때문에 놓치는 문제 방지.
    private bool IsInsideBoxXZ(BoxCollider box, Vector3 worldPosition)
    {
        if (box == null || !box.enabled) return false;
        Vector3 local = box.transform.InverseTransformPoint(worldPosition);
        Vector3 center = box.center;
        Vector3 half = box.size * 0.5f;
        return local.x >= center.x - half.x && local.x <= center.x + half.x &&
               local.z >= center.z - half.z && local.z <= center.z + half.z;
    }

    // Ghost01 방식의 RaycastAll. 자기 콜라이더는 무시하고 플레이어 콜라이더보다 먼저 맞는 벽은 시야 차단.
    private bool CanSeePlayer(Transform target)
    {
        if (target == null) return false;
        Vector3 origin = transform.position + Vector3.up * eyeHeight;
        Vector3 targetPoint = target.position + Vector3.up * playerHeight;
        Vector3 direction = targetPoint - origin;
        float distance = direction.magnitude;
        if (distance <= 0.001f || distance > detectionRange) return false;

        RaycastHit[] hits = Physics.RaycastAll(origin, direction.normalized, distance + 0.35f, ~0, QueryTriggerInteraction.Ignore);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit hit in hits)
        {
            Transform h = hit.transform;
            if (h == null) continue;
            if (h == transform || h.IsChildOf(transform) || transform.IsChildOf(h))
                continue;

            // 플레이어 태그 오브젝트 자체, 자식 콜라이더 또는 부모에 붙은 플레이어 콜라이더 허용
            if (h == target || h.IsChildOf(target) || target.IsChildOf(h))
                return true;

            return false;
        }
        // 광선에 아무 콜라이더도 걸리지 않았다면 중간 장애물이 없는 것으로 처리한다.
        return true;
    }

    // VASE INVESTIGATION
    public void InvestigateVase(ButlerRoomStory quest, Vector3 position, int incident)
    {
        if (!HasStateAuthority || quest == null || incident <= 0)
            return;

        if (quest == vaseQuest && incident == vaseIncident) return;
        ClearVaseInvestigation();
        vaseQuest = quest;
        vasePosition = position;
        vaseIncident = incident;
        hasPendingVase = true;

        if (debugVaseCleaning)
            Debug.Log("[Butler][항아리] 파손 위치 접수. incident=" + incident + ", position=" + position);

        if (agent != null && agent.enabled && agent.isOnNavMesh)
            StartPendingVaseInvestigation();
    }

    private void StartPendingVaseInvestigation()
    {
        if (!hasPendingVase || vaseQuest == null || vaseIncident <= 0)
        {
            ClearVaseInvestigation();
            return;
        }

        isChasing = isAttacking = isRecovering = false;
        hasAppliedAttackDamage = false;
        attackTimer = attackElapsedTimer = recoveryTimer = destinationTimer = 0f;
        player = null;
        hasPendingVase = false;
        isInvestigatingVase = true;
        isVaseDetouring = false;
        isWaiting = false;
        isDetouring = false;
        agent.isStopped = false;
        agent.speed = patrolSpeed;
        agent.ResetPath();

        if (!SetVaseDestination(vasePosition))
        {
            if (debugVaseCleaning)
                Debug.LogWarning("[Butler][항아리] 파손 위치로 이동 경로를 설정하지 못했습니다.");
            FinishVaseInvestigation(false);
            return;
        }

        if (debugVaseCleaning)
            Debug.Log("[Butler][항아리] 파손 위치로 이동 시작. incident=" + vaseIncident);
        SetGhostState(MOVE);
    }

    private bool SetVaseDestination(Vector3 destination)
    {
        if (!NavMesh.SamplePosition(destination, out NavMeshHit hit, 2f, agent.areaMask))
            return false;

        vaseFinalDestination = hit.position;

        // The vase route also respects the maid-only area restriction.
        if (maidArea != null && maidArea.enabled && PathCrossesMaidArea(vaseFinalDestination))
        {
            if (!TryFindMaidAreaDetour(vaseFinalDestination, out Vector3 detour))
                return false;

            isVaseDetouring = true;
            return agent.SetDestination(detour);
        }

        isVaseDetouring = false;
        return agent.SetDestination(vaseFinalDestination);
    }

    private void UpdateVaseInvestigation()
    {
        if (vaseQuest == null || vaseIncident <= 0)
        {
            FinishVaseInvestigation(false);
            return;
        }

        if (agent.pathPending)
            return;

        if (agent.pathStatus == NavMeshPathStatus.PathInvalid ||
            (!agent.hasPath && agent.remainingDistance > agent.stoppingDistance + vaseArrivalTolerance))
        {
            if (debugVaseCleaning)
                Debug.LogWarning("[Butler][항아리] 이동 경로가 유효하지 않아 조사를 종료합니다.");
            FinishVaseInvestigation(false);
            return;
        }

        if (agent.remainingDistance > agent.stoppingDistance + vaseArrivalTolerance)
            return;

        if (isVaseDetouring)
        {
            isVaseDetouring = false;

            // Re-check the final leg after reaching the detour point.
            if (maidArea != null && maidArea.enabled && PathCrossesMaidArea(vaseFinalDestination))
            {
                if (!TryFindMaidAreaDetour(vaseFinalDestination, out Vector3 secondDetour) ||
                    !agent.SetDestination(secondDetour))
                {
                    if (debugVaseCleaning)
                        Debug.LogWarning("[Butler][항아리] 메이드 구역 우회 후에도 최종 경로를 확보하지 못했습니다.");
                    FinishVaseInvestigation(false);
                    return;
                }

                isVaseDetouring = true;
                return;
            }

            if (!agent.SetDestination(vaseFinalDestination))
            {
                FinishVaseInvestigation(false);
                return;
            }
            return;
        }

        if (!isCleaningVase)
            BeginVaseCleaning();
    }

    private void BeginVaseCleaning()
    {
        if (vaseQuest == null || !vaseQuest.BeginCleaning(Object, vaseIncident, cleaningDuration))
        {
            if (debugVaseCleaning)
                Debug.LogWarning("[Butler][항아리] BeginCleaning 실패. AI가 청소 반경 안에 있는지, incident가 유효한지 확인하세요.");
            FinishVaseInvestigation(false);
            return;
        }

        isCleaningVase = true;
        cleaningTimer = cleaningDuration;
        agent.isStopped = true;
        agent.ResetPath();
        SetGhostState(IDLE);

        if (debugVaseCleaning)
            Debug.Log("[Butler][항아리] 청소 시작. incident=" + vaseIncident);
    }

    private void UpdateVaseCleaning()
    {
        cleaningTimer -= Time.deltaTime;

        if (cleaningTimer <= 0f)
        {
            FinishVaseInvestigation(true);
            return;
        }

        agent.isStopped = true;
        SetGhostState(IDLE);
    }

    private void FinishVaseInvestigation(bool completed)
    {
        if (isCleaningVase && vaseQuest != null && vaseIncident > 0)
            vaseQuest.EndCleaning(vaseIncident);

        isCleaningVase = false;
        isInvestigatingVase = false;
        isVaseDetouring = false;
        cleaningTimer = 0f;
        vaseQuest = null;
        vaseIncident = 0;
        hasPendingVase = false;

        if (agent != null && agent.enabled && agent.isOnNavMesh)
        {
            agent.isStopped = false;
            agent.speed = patrolSpeed;
            agent.ResetPath();
        }

        if (debugVaseCleaning)
            Debug.Log(completed
                ? "[Butler][항아리] 청소 완료. 순찰 복귀."
                : "[Butler][항아리] 항아리 조사 종료.");

        if (!isChasing && !isAttacking && !isRecovering &&
            agent != null && agent.enabled && agent.isOnNavMesh)
        {
            isWaiting = false;
            MoveToNextWaypoint();
        }
    }

    private void CancelVaseForChase()
    {
        if (isCleaningVase)
        {
            // EndCleaning is required when cleaning is interrupted by a chase.
            FinishVaseInvestigation(false);
            return;
        }

        if (isInvestigatingVase)
        {
            // If interrupted while walking to the vase, keep the incident pending and
            // resume the investigation after the chase has ended.
            isInvestigatingVase = false;
            isVaseDetouring = false;
            hasPendingVase = vaseQuest != null && vaseIncident > 0;
            agent.ResetPath();
        }
    }

    private void ClearVaseInvestigation()
    {
        vaseQuest = null;
        vaseIncident = 0;
        hasPendingVase = false;
        isInvestigatingVase = false;
        isCleaningVase = false;
        isVaseDetouring = false;
        cleaningTimer = 0f;
    }

    // CHASE
    private void StartChase(Transform target)
    {
        CancelVaseForChase();
        player = target;
        isChasing = true;
        isWaiting = false;
        isDetouring = false;
        destinationTimer = 0f;
        agent.isStopped = false;
        agent.speed = chaseSpeed;
        agent.ResetPath();
        SetGhostState(CHASE);
        Debug.Log("[Butler] 플레이어 발견! 추격 시작! 대상=" + target.name);
    }

    private void UpdateChase()
    {
        if (player == null || !player.gameObject.activeInHierarchy || !IsInsideChaseArea(player.position))
        {
            ReturnToPatrol();
            return;
        }
        float vertical = Mathf.Abs(transform.position.y - player.position.y);
        if (vertical > maxVerticalDifference)
        {
            ReturnToPatrol();
            return;
        }
        if (Vector3.Distance(transform.position, player.position) <= attackRange)
        {
            StartAttack();
            return;
        }
        agent.isStopped = false;
        agent.speed = chaseSpeed;
        destinationTimer -= Time.deltaTime;
        if (destinationTimer <= 0f)
        {
            bool accepted = agent.SetDestination(player.position);
            if (!accepted) Debug.LogWarning("[Butler] 플레이어 추격 목적지를 설정하지 못했습니다. 플레이어가 NavMesh에서 벗어났는지 확인하세요.");
            destinationTimer = destinationUpdateInterval;
        }
        SetGhostState(CHASE);
    }

    // ATTACK - 플레이어를 손에 붙잡아 들어 올린 뒤 즉사시킨다.
    private void StartAttack()
    {
        if (isAttacking || isRecovering || player == null) return;
        if (grabPoint == null)
        {
            Debug.LogError("[Butler] GrabPoint가 설정되지 않아 공격을 시작할 수 없습니다.", this);
            return;
        }

        isAttacking = true;
        hasAppliedAttackDamage = false;
        hasGrabbedPlayer = false;
        grabbedMovement = null;
        killDelayTimer = 0f;
        attackElapsedTimer = 0f;
        hasNeckSnapped = false;
        attackTimer = Mathf.Max(attackAnimationDuration, grabStartTime + killDelayAfterGrab + throwDuration);
        agent.isStopped = true;
        agent.ResetPath();

        Vector3 lookTarget = player.position - transform.position;
        lookTarget.y = 0f;
        if (lookTarget.sqrMagnitude > 0.001f)
            transform.rotation = Quaternion.LookRotation(lookTarget.normalized);

        SetGhostState(ATTACK);
        if (debugGrabAttack) Debug.Log("[Butler] 즉사 공격 애니메이션 시작", this);
    }

    private void UpdateAttack()
    {
        attackTimer -= Time.deltaTime;
        attackElapsedTimer += Time.deltaTime;
        float elapsed = attackElapsedTimer;

        if (!hasGrabbedPlayer && elapsed >= grabStartTime)
            GrabPlayer();

        // 붙잡은 포즈를 유지하다가 목을 꺾고, 잠시 뒤 던지면서 기존 사망 처리를 시작한다.
        if (hasGrabbedPlayer && !hasAppliedAttackDamage)
        {
            killDelayTimer += Time.deltaTime;
            float neckSnapTime = Mathf.Max(0f, killDelayAfterGrab - neckSnapLeadTime);
            if (!hasNeckSnapped && killDelayTimer >= neckSnapTime && grabbedMovement != null)
                hasNeckSnapped = grabbedMovement.SnapButlerNeck();

            if (hasNeckSnapped && killDelayTimer >= killDelayAfterGrab)
                ThrowGrabbedPlayer();
        }

        if (attackTimer <= 0f)
        {
            ReleaseGrabbedPlayer();
            isAttacking = false;
            isRecovering = true;
            recoveryTimer = attackRecoveryDuration;
            SetGhostState(COMBAT_IDLE);
        }
    }

    private void GrabPlayer()
    {
        if (player == null || !player.gameObject.activeInHierarchy || grabPoint == null)
            return;

        grabbedMovement = player.GetComponentInParent<PlayerMovement>();
        if (grabbedMovement == null)
        {
            Debug.LogWarning("[Butler] 플레이어의 PlayerMovement를 찾지 못해 잡기 동작을 취소합니다.", this);
            return;
        }

        if (!grabbedMovement.BeginButlerGrab(grabPoint))
        {
            grabbedMovement = null;
            return;
        }

        hasGrabbedPlayer = true;
        hasNeckSnapped = false;
        killDelayTimer = 0f;
        if (debugGrabAttack) Debug.Log("[Butler] 플레이어 붙잡기 성공", this);
    }

    private void ThrowGrabbedPlayer()
    {
        if (hasAppliedAttackDamage || grabbedMovement == null)
            return;

        PlayerStatus status = grabbedMovement.GetComponent<PlayerStatus>();
        if (status == null)
            status = grabbedMovement.GetComponentInParent<PlayerStatus>();

        if (status == null)
        {
            Debug.LogWarning("[Butler] 붙잡은 플레이어의 PlayerStatus를 찾지 못했습니다.", this);
            return;
        }

        Vector3 away = grabbedMovement.transform.position - transform.position;
        away.y = 0f;
        if (away.sqrMagnitude < 0.001f)
            away = transform.forward;
        away.Normalize();

        Vector3 throwVelocity = away * throwHorizontalSpeed + Vector3.up * throwUpwardSpeed;
        if (!grabbedMovement.BeginButlerThrow(throwVelocity, throwDuration))
            return;

        hasAppliedAttackDamage = true;
        if (status.HasStateAuthority && !status.IsDead)
        {
            // 기존 PlayerStatus 사망 처리와 DeathView의 사망 클립을 그대로 사용한다.
            status.TakeDamage(status.Health);
            if (debugGrabAttack) Debug.Log("[Butler] 목 꺾기 후 플레이어를 던지고 사망 처리", this);
        }

        grabbedMovement = null;
        hasGrabbedPlayer = false;
    }

    private void ReleaseGrabbedPlayer()
    {
        if (grabbedMovement != null)
            grabbedMovement.EndButlerGrab();

        grabbedMovement = null;
        hasGrabbedPlayer = false;
    }

    private void UpdateAttackRecovery()
    {
        recoveryTimer -= Time.deltaTime;
        if (recoveryTimer > 0f) return;
        isRecovering = false;
        PlayerStatus targetStatus = player != null ? player.GetComponentInParent<PlayerStatus>() : null;
        if (player != null && player.gameObject.activeInHierarchy && targetStatus != null && !targetStatus.IsDead &&
            IsInsideChaseArea(player.position) && Mathf.Abs(transform.position.y - player.position.y) <= maxVerticalDifference)
        {
            destinationTimer = 0f;
            agent.isStopped = false;
            agent.speed = chaseSpeed;
            SetGhostState(CHASE);
        }
        else ReturnToPatrol();
    }

    private void ReturnToPatrol()
    {
        ReleaseGrabbedPlayer();
        isChasing = false;
        isAttacking = false;
        isRecovering = false;
        hasAppliedAttackDamage = false;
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

    // PATROL
    private void Patrol()
    {
        if (agent.pathPending) return;
        if (agent.remainingDistance > agent.stoppingDistance + 0.2f) return;

        if (isDetouring)
        {
            isDetouring = false;
            agent.isStopped = false;
            if (TrySetSafePatrolDestination(originalDestination))
            {
                SetGhostState(MOVE);
                return;
            }
            if (debugMaidArea) Debug.LogWarning("[Butler][메이드 우회] 우회 지점 도착 후 최종 경로가 안전하지 않아 다음 Waypoint를 찾습니다.");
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
        if (waypoints == null || waypoints.Length == 0) return;
        int checkedCount = 0;
        while (checkedCount < waypoints.Length)
        {
            Transform target = waypoints[currentWaypointIndex];
            currentWaypointIndex = (currentWaypointIndex + 1) % waypoints.Length;
            checkedCount++;
            if (target == null) continue;
            if (!NavMesh.SamplePosition(target.position, out NavMeshHit hit, 2f, agent.areaMask)) continue;
            originalDestination = hit.position;

            if (maidArea != null && maidArea.enabled && PathCrossesMaidArea(hit.position))
            {
                if (TryFindMaidAreaDetour(hit.position, out Vector3 detour))
                {
                    isDetouring = true;
                    if (agent.SetDestination(detour))
                    {
                        SetGhostState(MOVE);
                        if (debugMaidArea) Debug.Log("[Butler][메이드 우회] 우회 지점 설정: " + detour);
                        return;
                    }
                }
                isDetouring = false;
                if (debugMaidArea) Debug.LogWarning("[Butler][메이드 우회 실패] 목적지=" + target.name + ". 현재 위치/메이드 BoxCollider/주변 NavMesh를 확인하세요.");
                continue;
            }

            if (agent.SetDestination(hit.position))
            {
                isDetouring = false;
                SetGhostState(MOVE);
                return;
            }
        }
        Debug.LogWarning("[Butler] 이동 가능한 Waypoint가 없습니다. 모든 Waypoint가 메이드 구역 우회 실패 또는 NavMesh 밖일 수 있습니다.");
    }

    // MAID AREA AVOIDANCE: rotated BoxCollider local XZ footprint, Y ignored.
    private void GetMaidRect(out float minX, out float maxX, out float minZ, out float maxZ)
    {
        Vector3 c = maidArea.center;
        Vector3 half = maidArea.size * 0.5f;
        Vector3 scale = maidArea.transform.lossyScale;
        float padX = maidAreaDetourPadding / Mathf.Max(0.001f, Mathf.Abs(scale.x));
        float padZ = maidAreaDetourPadding / Mathf.Max(0.001f, Mathf.Abs(scale.z));
        minX = c.x - half.x - padX;
        maxX = c.x + half.x + padX;
        minZ = c.z - half.z - padZ;
        maxZ = c.z + half.z + padZ;
    }

    private bool PathCrossesMaidArea(Vector3 destination)
    {
        if (maidArea == null || !maidArea.enabled) return false;
        NavMeshPath path = new NavMeshPath();
        if (!agent.CalculatePath(destination, path) || path.status != NavMeshPathStatus.PathComplete) return true;
        return PathCrossesArea(path);
    }

    private bool PathCrossesArea(NavMeshPath path)
    {
        if (maidArea == null || !maidArea.enabled) return false;
        GetMaidRect(out float minX, out float maxX, out float minZ, out float maxZ);
        Vector3[] corners = path.corners;
        if (corners == null || corners.Length == 0) return true;
        if (corners.Length == 1) return IsPointInsideMaidRect(corners[0], minX, maxX, minZ, maxZ);

        for (int i = 0; i < corners.Length - 1; i++)
        {
            Vector3 a = maidArea.transform.InverseTransformPoint(corners[i]);
            Vector3 b = maidArea.transform.InverseTransformPoint(corners[i + 1]);
            float length = Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
            int steps = Mathf.Max(1, Mathf.CeilToInt(length / 0.15f));
            for (int j = 0; j <= steps; j++)
            {
                float t = j / (float)steps;
                float x = Mathf.Lerp(a.x, b.x, t);
                float z = Mathf.Lerp(a.z, b.z, t);
                if (x >= minX && x <= maxX && z >= minZ && z <= maxZ) return true;
            }
        }
        return false;
    }

    private bool IsPointInsideMaidRect(Vector3 worldPoint, float minX, float maxX, float minZ, float maxZ)
    {
        Vector3 p = maidArea.transform.InverseTransformPoint(worldPoint);
        return p.x >= minX && p.x <= maxX && p.z >= minZ && p.z <= maxZ;
    }

    private bool TryFindMaidAreaDetour(Vector3 finalDestination, out Vector3 bestPoint)
    {
        bestPoint = Vector3.zero;
        if (maidArea == null || !maidArea.enabled) return false;
        GetMaidRect(out float minX, out float maxX, out float minZ, out float maxZ);

        float extra = (agent != null ? agent.radius : 0.5f) + 0.35f;
        float sx = extra / Mathf.Max(0.001f, Mathf.Abs(maidArea.transform.lossyScale.x));
        float sz = extra / Mathf.Max(0.001f, Mathf.Abs(maidArea.transform.lossyScale.z));
        minX -= sx; maxX += sx; minZ -= sz; maxZ += sz;
        float midX = (minX + maxX) * 0.5f;
        float midZ = (minZ + maxZ) * 0.5f;

        Vector3[] localCandidates =
        {
            new Vector3(minX, 0f, minZ), new Vector3(minX, 0f, maxZ),
            new Vector3(maxX, 0f, minZ), new Vector3(maxX, 0f, maxZ),
            new Vector3(minX, 0f, midZ), new Vector3(maxX, 0f, midZ),
            new Vector3(midX, 0f, minZ), new Vector3(midX, 0f, maxZ)
        };

        float shortest = float.PositiveInfinity;
        bool found = false;
        NavMeshPath first = new NavMeshPath();
        NavMeshPath second = new NavMeshPath();

        foreach (Vector3 local in localCandidates)
        {
            Vector3 world = maidArea.transform.TransformPoint(local);
            world.y = transform.position.y;
            if (!NavMesh.SamplePosition(world, out NavMeshHit hit, detourSampleRadius, agent.areaMask)) continue;
            Vector3 point = hit.position;
            if (IsPointInsideMaidRect(point, minX, maxX, minZ, maxZ)) continue;

            if (!NavMesh.CalculatePath(transform.position, point, agent.areaMask, first) || first.status != NavMeshPathStatus.PathComplete) continue;
            if (PathCrossesArea(first)) continue;
            if (!NavMesh.CalculatePath(point, finalDestination, agent.areaMask, second) || second.status != NavMeshPathStatus.PathComplete) continue;
            if (PathCrossesArea(second)) continue;

            float total = GetPathLength(first) + GetPathLength(second);
            if (total < shortest)
            {
                shortest = total;
                bestPoint = point;
                found = true;
            }
        }
        return found;
    }

    private bool TrySetSafePatrolDestination(Vector3 destination)
    {
        if (maidArea == null || !maidArea.enabled || !PathCrossesMaidArea(destination))
            return agent.SetDestination(destination);
        if (TryFindMaidAreaDetour(destination, out Vector3 detour))
        {
            isDetouring = true;
            originalDestination = destination;
            return agent.SetDestination(detour);
        }
        return false;
    }

    private float GetPathLength(NavMeshPath path)
    {
        float length = 0f;
        Vector3[] corners = path.corners;
        for (int i = 1; i < corners.Length; i++) length += Vector3.Distance(corners[i - 1], corners[i]);
        return length;
    }

    // Animator 파라미터는 실제 상태가 바뀌는 순간에만 갱신한다.
    // UpdateChase/Patrol 등에서 같은 상태가 반복 요청되어도 클립을 재시작하지 않는다.
    private int lastAppliedGhostState = int.MinValue;

    private void SetGhostState(int state)
    {
        if (animator == null)
            return;

        int currentAnimatorState = animator.GetInteger(GhostStateHash);

        // 캐시와 Animator 값이 모두 같으면 아무 작업도 하지 않는다.
        if (lastAppliedGhostState == state && currentAnimatorState == state)
            return;

        // Animator 값이 이미 목표 상태라면 캐시만 동기화한다.
        if (currentAnimatorState != state)
            animator.SetInteger(GhostStateHash, state);

        lastAppliedGhostState = state;

        if (debugGrabAttack)
            Debug.Log($"[Butler][Animation] GhostState 변경: {state}", this);
    }
}
