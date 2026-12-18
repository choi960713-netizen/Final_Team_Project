
using UnityEngine;
using UnityEngine.AI;
using System.Collections;
using System.Collections.Generic;

public class JMG_Ghost01Patrol : MonoBehaviour
{
    [Header("Patrol Settings")]
    [SerializeField] private Transform[] waypoints;
    [SerializeField] private float patrolSpeed = 3.5f;
    [SerializeField] private float waitTime = 2f;

    [Header("Main Hall Avoidance (Patrol Only)")]
    [Tooltip("메인홀을 감싸는 BoxCollider를 연결하세요. 여자 귀신의 순찰 경로만 우회시킵니다.")]
    [SerializeField] private BoxCollider mainHallArea;
    [Tooltip("메인홀 콜라이더 바깥으로 우회할 추가 여유 거리입니다.")]
    [SerializeField] private float mainHallDetourPadding = 1.0f;

    [Header("Teleport Settings")]
    [SerializeField] private bool useTeleport = true;
    [Range(0f, 1f)]
    [SerializeField] private float teleportChance = 0.25f;
    [SerializeField] private float teleportInterval = 25f;
    [SerializeField] private float teleportHideTime = 0.35f;
    [SerializeField] private float teleportAnimationDuration = 1.5f;
    [SerializeField] private float teleportMinPlayerDistance = 8f;
    [SerializeField] private bool useAttackTeleport = true;

    [Header("Player Detection")]
    private Transform player;
    [SerializeField] private float detectionRange = 12f;
    [SerializeField] private float eyeHeight = 1.5f;
    [SerializeField] private float playerHeight = 1f;
    [SerializeField] private float maxVerticalDifference = 1f;

    [Header("Chase Settings")]
    [SerializeField] private float chaseSpeed = 6f;
    [SerializeField] private float loseRange = 14f;

    [Header("Attack Settings")]
    [SerializeField] private float attackRange = 2.5f;
    [SerializeField] private float attackAnimationDuration = 1f;
    [SerializeField] private float attackRecoveryDuration = 1.5f;

    [Header("Sound Detection")]
    [SerializeField] private float hearingRange = 15f;
    [SerializeField] private float noiseVerticalRange = 3f;
    [SerializeField] private float investigationSpeed = 4f;
    [SerializeField] private float investigationTime = 5f;

    [Header("Attack Damage")]
    [SerializeField] private int attackDamage = 1;
    [SerializeField] private float attackHitTime = 0.45f;

    [Header("Animation")]
    [SerializeField] private Animator animator;

    private static readonly int GhostStateHash =
        Animator.StringToHash("GhostState");

    private const int IDLE = 0;
    private const int MOVE = 1;
    private const int CHASE = 2;
    private const int ATTACK = 3;
    private const int ANGER = 4;
    private const int COMBAT_IDLE = 6;

    private NavMeshAgent agent;
    private Renderer[] ghostRenderers;

    private int currentIndex = -1;
    private int previousIndex = -1;

    private float waitTimer;
    private float destinationUpdateTimer;
    private float teleportTimer;
    private float attackTimer;
    private float recoveryTimer;
    private float investigationTimer;

    private bool isWaiting;
    private bool isChasing;
    private bool isTeleporting;
    private bool isInvestigating;
    private bool isAttacking;
    private bool isRecovering;
    private bool hasAppliedAttackDamage;

    private Vector3 noisePosition;

    // 메인홀을 우회할 때 첫 번째 우회 지점에 도착한 뒤 원래 웨이포인트로 이어서 이동하기 위한 상태
    private bool isPatrolDetouring;
    private Vector3 patrolFinalDestination;

    private const float DESTINATION_UPDATE_INTERVAL = 0.2f;

    private readonly List<GameObject> taggedPlayers = new List<GameObject>();
    private readonly List<int> patrolCandidates = new List<int>();
    private NavMeshPath directPath;
    private NavMeshPath firstLeg;
    private NavMeshPath secondLeg;

    private void Awake()
    {
        directPath = new NavMeshPath();
        firstLeg = new NavMeshPath();
        secondLeg = new NavMeshPath();
        agent = GetComponent<NavMeshAgent>();

        if (animator == null)
            animator = GetComponentInChildren<Animator>(true);

        // The NavMeshAgent and network root own movement, including on remote clients.
        if (animator != null) animator.applyRootMotion = false;

        if (animator != null)
            ghostRenderers = animator.GetComponentsInChildren<Renderer>(true);
    }

    private void Start()
    {
        if (agent == null || !agent.isOnNavMesh)
        {
            Debug.LogError("Ghost NavMeshAgent를 확인하세요.");
            enabled = false;
            return;
        }

        if (animator == null || !animator.runtimeAnimatorController)
        {
            Debug.LogError("Ghost Animator 또는 Controller가 없습니다.");
            enabled = false;
            return;
        }

        bool hasGhostState = false;

        foreach (AnimatorControllerParameter parameter in animator.parameters)
        {
            if (parameter.nameHash == GhostStateHash &&
                parameter.type == AnimatorControllerParameterType.Int)
            {
                hasGhostState = true;
                break;
            }
        }

        if (!hasGhostState)
        {
            Debug.LogError("Animator에 GhostState Int 파라미터가 없습니다.");
            enabled = false;
            return;
        }

        if (waypoints == null || waypoints.Length == 0)
        {
            Debug.LogError("Waypoints가 연결되지 않았습니다.");
            enabled = false;
            return;
        }

        agent.speed = patrolSpeed;
        agent.stoppingDistance = 2f;
        agent.isStopped = false;

        teleportTimer = teleportInterval;

        FindPlayer();
        MoveToWaypoint();
    }

    internal Transform FacingTarget =>
        !isTeleporting && (isChasing || isAttacking) ? player : null;

    private void Update()
    {
        if (isTeleporting)
            return;

        if (player == null)
            FindPlayer();

        // 공격 애니메이션 재생
        if (isAttacking)
        {
            UpdateAttack();
            return;
        }

        // 공격 후 경직
        if (isRecovering)
        {
            UpdateAttackRecovery();
            return;
        }

        // 순찰 중에는 특정 플레이어 한 명만 찾지 않고,
        // 현재 감지 범위와 시야 안에 들어온 모든 플레이어 중 가장 가까운 대상을 선택한다.
        // 공격 후 강제 순간이동을 마치면 player를 초기화하므로 다른 플레이어도 새로 감지할 수 있다.
        if (!isChasing && !isInvestigating)
        {
            Transform visiblePlayer = FindVisiblePlayer();

            if (visiblePlayer != null)
            {
                player = visiblePlayer;
                StartNormalChase();
                return;
            }
        }

        // 추격
        if (isChasing)
        {
            UpdateChase();
            return;
        }

        // 소음 조사
        if (isInvestigating)
        {
            UpdateInvestigation();
            return;
        }

        // 일반 순찰
        Patrol();

        UpdateTeleportEvent();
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

    // =================================
    // NORMAL CHASE
    // =================================

    private void StartNormalChase()
    {
        isChasing = true;
        isInvestigating = false;

        destinationUpdateTimer = 0f;

        GhostNetworkSync.FaceTarget(agent, player, 540f * Time.deltaTime);
        agent.isStopped = false;
        agent.speed = chaseSpeed;

        SetGhostState(CHASE);

        Debug.Log("일반 추격 시작!");
    }

    // =================================
    // ATTACK
    // =================================

    private void StartAttack()
    {
        if (isAttacking || isRecovering)
            return;

        isAttacking = true;
        hasAppliedAttackDamage = false;

        attackTimer = attackAnimationDuration;

        // 추격 이동 완전 정지
        agent.isStopped = true;
        agent.ResetPath();
        agent.velocity = Vector3.zero;

        // 공격 중 NavMeshAgent 회전 제어 해제
        agent.updateRotation = false;

        // 플레이어를 바라보도록 방향 정렬
        if (player != null)
        {
            Vector3 direction = player.position - transform.position;
            direction.y = 0f;

            if (direction.sqrMagnitude > 0.001f)
            {
                transform.rotation = Quaternion.LookRotation(direction);
            }
        }

        SetGhostState(ATTACK);

        Debug.Log("귀신 제자리 공격 시작!");
    }

    private void UpdateAttack()
    {
        attackTimer -= Time.deltaTime;

        float elapsedTime = attackAnimationDuration - attackTimer;
        if (!hasAppliedAttackDamage && elapsedTime >= attackHitTime)
        {
            ApplyAttackDamage();
        }

        if (attackTimer <= 0f)
        {
            isAttacking = false;
            isRecovering = true;

            recoveryTimer = attackRecoveryDuration;

            SetGhostState(COMBAT_IDLE);

            Debug.Log("공격 종료! 경직 시작!");
        }
    }

    private void UpdateAttackRecovery()
    {
        recoveryTimer -= Time.deltaTime;

        if (recoveryTimer > 0f)
            return;

        isRecovering = false;

        // 공격 후에는 즉시 재공격하지 않고 분노 애니메이션과 순간이동을 실행한다.
        // 공격 후 순간이동은 일반 랜덤 순간이동과 별도로 동작한다.
        if (isChasing && useAttackTeleport)
        {
            StartCoroutine(TeleportRoutine(true));
            Debug.Log("공격 경직 종료! 분노 후 공격 전용 순간이동 시작!");
            return;
        }

        bool canSeePlayer = false;

        if (player != null)
        {
            float distance = Vector3.Distance(
                transform.position,
                player.position
            );

            float verticalDifference = Mathf.Abs(
                transform.position.y - player.position.y
            );

            canSeePlayer =
                distance <= loseRange &&
                verticalDifference <= maxVerticalDifference &&
                CanSeePlayer(loseRange);
        }

        if (isChasing && canSeePlayer)
        {
            destinationUpdateTimer = 0f;

            agent.updateRotation = true;
            agent.isStopped = false;
            agent.speed = chaseSpeed;

            SetGhostState(CHASE);

            Debug.Log("경직 종료! 추격 재개!");
        }
        else
        {
            isChasing = false;

            agent.updateRotation = true;
            agent.isStopped = false;
            agent.speed = patrolSpeed;

            MoveToWaypoint();

            Debug.Log("경직 종료! 순찰 복귀!");
        }
    }

    // =================================
    // CHASE
    // =================================

    private void UpdateChase()
    {
        if (player == null)
        {
            LosePlayer();
            return;
        }

        float distance = Vector3.Distance(
            transform.position,
            player.position
        );

        // 추격 시작 후에는 시야 차단 여부, 거리, 층간 높이 차이와 관계없이 계속 추격한다.
        GhostNetworkSync.FaceTarget(agent, player, 540f * Time.deltaTime);

        if (distance <= attackRange)
        {
            StartAttack();
            return;
        }

        agent.isStopped = false;
        agent.speed = chaseSpeed;

        destinationUpdateTimer -= Time.deltaTime;

        if (destinationUpdateTimer <= 0f)
        {
            agent.SetDestination(player.position);
            destinationUpdateTimer = DESTINATION_UPDATE_INTERVAL;
        }

        SetGhostState(CHASE);
    }

    private void LosePlayer()
    {
        isChasing = false;


        agent.updateRotation = true;
        agent.isStopped = false;
        agent.speed = patrolSpeed;

        MoveToWaypoint();

        Debug.Log("플레이어 놓침! 순찰 복귀!");
    }

    // =================================
    // TELEPORT
    // =================================

    private void UpdateTeleportEvent()
    {
        // 일반 랜덤 순간이동은 순찰 중에만 허용한다.
        // 추격/공격/경직/소음 조사 중에는 실행하지 않는다.
        if (!useTeleport || isChasing || isAttacking ||
            isRecovering || isInvestigating || isTeleporting)
            return;

        teleportTimer -= Time.deltaTime;

        if (teleportTimer > 0f)
            return;

        teleportTimer = teleportInterval;

        if (Random.value <= teleportChance)
            StartCoroutine(TeleportRoutine());
    }

    private IEnumerator TeleportRoutine(bool afterAttack = false)
    {
        // 일반 랜덤 순간이동은 순찰 중에만 허용한다.
        // 공격 후 순간이동만 afterAttack=true로 추격 중 실행할 수 있다.
        if (isTeleporting ||
            (!afterAttack && (isChasing || isAttacking || isRecovering || isInvestigating)))
            yield break;

        Transform target = GetTeleportWaypoint();

        if (target == null)
        {
            HandleTeleportFailure(afterAttack);
            yield break;
        }

        if (!NavMesh.SamplePosition(
            target.position,
            out NavMeshHit hit,
            1f,
            agent.areaMask))
        {
            HandleTeleportFailure(afterAttack);
            yield break;
        }

        isTeleporting = true;
        agent.isStopped = true;

        // 순간이동 전에 분노 애니메이션을 먼저 재생한다.
        SetGhostState(ANGER);

        // 분노 애니메이션이 끝날 때까지 기다린다.
        yield return new WaitForSeconds(teleportAnimationDuration);

        // 애니메이션이 끝난 뒤 잠깐 사라지고 위치를 이동한다.
        SetGhostVisible(false);
        yield return new WaitForSeconds(teleportHideTime);

        bool warped = agent.Warp(hit.position);

        if (warped)
        {
            currentIndex = System.Array.IndexOf(waypoints, target);
            previousIndex = currentIndex;

            agent.ResetPath();

            if (afterAttack)
            {
                // 공격 후 강제 순간이동은 추격을 종료하고 순찰 상태로 전환한다.
                // 기존 추격 대상은 초기화하여 순간이동 후 모든 플레이어를 다시 탐색한다.
                SetGhostState(IDLE);
            }
            else
            {
                // 일반 랜덤 순간이동은 기존처럼 해당 위치에서 대기한다.
                isWaiting = true;
                waitTimer = 1.5f;
                SetGhostState(IDLE);
            }

            Debug.Log("순간이동 성공: " + target.name);
        }
        else
        {
            Debug.LogWarning("NavMesh Warp 실패!");

            agent.isStopped = false;
            MoveToWaypoint();
        }

        SetGhostVisible(true);
        isTeleporting = false;

        if (afterAttack)
        {
            // 성공/실패와 관계없이 공격 후 순간이동 단계가 끝나면 순찰로 전환한다.
            ReturnToPatrolAfterAttackTeleport();
        }
    }

    private void HandleTeleportFailure(bool afterAttack)
    {
        if (afterAttack)
        {
            Debug.LogWarning("공격 후 순간이동 위치를 찾지 못했습니다. 현재 위치에서 순찰을 재개합니다.");
            ReturnToPatrolAfterAttackTeleport();
        }
    }

    private void ReturnToPatrolAfterAttackTeleport()
    {
        isChasing = false;
        isAttacking = false;
        isRecovering = false;
        isInvestigating = false;
        isWaiting = false;

        // 이전 플레이어를 고정하지 않고 다음 Update에서 모든 플레이어를 다시 탐색한다.
        player = null;

        attackTimer = 0f;
        recoveryTimer = 0f;
        destinationUpdateTimer = 0f;

        agent.updateRotation = true;
        agent.isStopped = false;
        agent.speed = patrolSpeed;

        MoveToWaypoint();
        SetGhostState(MOVE);

        Debug.Log("공격 후 순간이동 완료! 추격을 종료하고 순찰로 복귀합니다.");
    }

    private Transform GetTeleportWaypoint()
    {
        for (int i = 0; i < 50; i++)
        {
            int index = Random.Range(0, waypoints.Length);
            Transform candidate = waypoints[index];

            if (candidate == null || index == currentIndex)
                continue;

            // 플레이어와 너무 가까운 위치 제외
            if (player != null &&
                Vector3.Distance(candidate.position, player.position)
                < teleportMinPlayerDistance)
                continue;

            // 실제 NavMesh 위에 있는지 확인
            if (!NavMesh.SamplePosition(
                candidate.position,
                out NavMeshHit hit,
                1f,
                agent.areaMask))
            {
                continue;
            }

            // Waypoint와 NavMesh 위치가 너무 다르면 제외
            if (Vector3.Distance(candidate.position, hit.position) > 0.5f)
                continue;

            return candidate;
        }

        Debug.LogWarning("순간이동 가능한 Waypoint가 없습니다.");
        return null;
    }

    private void SetGhostVisible(bool visible)
    {
        if (ghostRenderers == null)
            return;

        foreach (Renderer ghostRenderer in ghostRenderers)
        {
            if (ghostRenderer != null)
                ghostRenderer.enabled = visible;
        }
    }

    // =================================
    // SOUND DETECTION
    // =================================

    // 플레이어가 달리는 동안 외부에서 호출
    public void ReportNoise(Vector3 position, float noiseRadius)
    {
        if (isChasing || isAttacking ||
            isRecovering || isTeleporting)
            return;

        float distance = Vector3.Distance(
            transform.position,
            position
        );

        float verticalDifference = Mathf.Abs(
            transform.position.y - position.y
        );

        if (distance > Mathf.Min(noiseRadius, hearingRange))
            return;

        if (verticalDifference > noiseVerticalRange)
            return;

        noisePosition = position;

        isInvestigating = true;
        investigationTimer = investigationTime;

        agent.speed = investigationSpeed;
        agent.isStopped = false;

        agent.SetDestination(noisePosition);

        SetGhostState(MOVE);

        Debug.Log("귀신이 소음을 감지했습니다!");
    }

    private void UpdateInvestigation()
    {
        investigationTimer -= Time.deltaTime;

        if (player != null)
        {
            float distance = Vector3.Distance(
                transform.position,
                player.position
            );

            float verticalDifference = Mathf.Abs(
                transform.position.y - player.position.y
            );

            if (verticalDifference <= maxVerticalDifference &&
                distance <= detectionRange &&
                CanSeePlayer(detectionRange))
            {
                isInvestigating = false;
                StartNormalChase();
                return;
            }
        }

        if (!agent.pathPending &&
            agent.remainingDistance <= agent.stoppingDistance + 0.2f)
        {
            agent.isStopped = true;
            SetGhostState(IDLE);
        }

        if (investigationTimer <= 0f)
        {
            isInvestigating = false;

            agent.isStopped = false;
            agent.speed = patrolSpeed;

            MoveToWaypoint();
        }
    }

    // =================================
    // PLAYER DETECTION
    // =================================

    private bool CanSeePlayer(float maxDistance)
    {
        return CanSeePlayer(player, maxDistance);
    }

    private bool CanSeePlayer(Transform targetPlayer, float maxDistance)
    {
        if (KTS.HidingWardrobe.Hidden(targetPlayer)) return false;
        if (targetPlayer == null)
            return false;

        Vector3 origin =
            transform.position + Vector3.up * eyeHeight;

        Vector3 target =
            targetPlayer.position + Vector3.up * playerHeight;

        Vector3 direction = target - origin;
        float distance = direction.magnitude;

        if (distance > maxDistance)
            return false;

        RaycastHit[] hits = Physics.RaycastAll(
            origin,
            direction.normalized,
            distance,
            ~0,
            QueryTriggerInteraction.Ignore
        );

        System.Array.Sort(
            hits,
            (a, b) => a.distance.CompareTo(b.distance)
        );

        foreach (RaycastHit hit in hits)
        {
            Transform hitTransform = hit.transform;

            if (hitTransform == transform ||
                hitTransform.IsChildOf(transform))
                continue;

            if (hitTransform == targetPlayer ||
                hitTransform.IsChildOf(targetPlayer))
                return true;

            return false;
        }

        return true;
    }

    // 멀티플레이용: 활성화된 모든 Player 태그 오브젝트를 검사하고,
    // 거리/높이/장애물 시야 조건을 만족하는 가장 가까운 플레이어를 반환한다.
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
            float verticalDifference = Mathf.Abs(
                transform.position.y - candidate.position.y
            );

            if (verticalDifference > maxVerticalDifference)
                continue;

            float distance = Vector3.Distance(
                transform.position,
                candidate.position
            );

            if (distance > closestDistance)
                continue;

            if (!CanSeePlayer(candidate, detectionRange))
                continue;

            closestDistance = distance;
            closestPlayer = candidate;
        }

        return closestPlayer;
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
        {
            isWaiting = false;
            return;
        }

        // 메인홀 우회 지점에 도착했다면 순찰을 끝내지 않고 원래 웨이포인트까지 이동한다.
        if (isPatrolDetouring)
        {
            isPatrolDetouring = false;
            agent.isStopped = false;
            bool continued = agent.SetDestination(patrolFinalDestination);

            if (continued)
            {
                SetGhostState(MOVE);
                return;
            }

            Debug.LogWarning("메인홀 우회 후 원래 웨이포인트로 이동하지 못했습니다. 다음 웨이포인트를 선택합니다.");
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
            MoveToWaypoint();
        }
    }

    private void MoveToWaypoint()
    {
        if (waypoints == null || waypoints.Length == 0)
            return;

        if (!agent.isOnNavMesh) return;
        // Shuffle without replacement. Keep the previous destination as a last
        // resort when a chase ended in a corridor with only one way out.
        patrolCandidates.Clear();
        for (int i = 0; i < waypoints.Length; i++)
        {
            if (!waypoints[i] || i == previousIndex) continue;
            int j = Random.Range(0, patrolCandidates.Count + 1);
            patrolCandidates.Add(i);
            patrolCandidates[patrolCandidates.Count - 1] = patrolCandidates[j];
            patrolCandidates[j] = i;
        }
        if (previousIndex >= 0 && previousIndex < waypoints.Length && waypoints[previousIndex])
            patrolCandidates.Add(previousIndex);

        agent.speed = patrolSpeed;
        agent.updateRotation = true;
        agent.isStopped = false;
        isPatrolDetouring = false;
        foreach (int randomIndex in patrolCandidates)
        {
            Transform target = waypoints[randomIndex];
            if (!NavMesh.SamplePosition(target.position, out NavMeshHit hit, 1f, agent.areaMask))
                continue;

            if (Mathf.Abs(hit.position.y - target.position.y) > 1f)
                continue;

            if (Vector3.Distance(agent.nextPosition, hit.position) <= agent.stoppingDistance + 0.2f)
                continue;

            // 먼저 원래 웨이포인트까지의 경로를 검사한다. 메인홀을 지나지 않으면 그대로 이동한다.
            bool hasDirectPath = agent.CalculatePath(hit.position, directPath) &&
                                 directPath.status == NavMeshPathStatus.PathComplete;

            if (hasDirectPath && !PathCrossesMainHall(directPath))
            {
                bool result = agent.SetPath(directPath);
                if (!result)
                    continue;

                currentIndex = previousIndex = randomIndex;
                SetGhostState(MOVE);
                Debug.Log("랜덤 순찰 목적지(직접 경로): " + target.name);
                return;
            }

            // 직접 경로가 메인홀을 통과하면 웨이포인트를 버리지 않고 우회 경로를 찾는다.
            if (mainHallArea != null && TryFindMainHallDetour(hit.position, out Vector3 detourPoint))
            {
                patrolFinalDestination = hit.position;
                isPatrolDetouring = true;

                if (agent.SetDestination(detourPoint))
                {
                    currentIndex = previousIndex = randomIndex;
                    SetGhostState(MOVE);
                    Debug.Log("메인홀 우회 순찰: " + target.name + " / 우회 지점: " + detourPoint);
                    return;
                }

                isPatrolDetouring = false;
            }

            // 해당 웨이포인트까지 우회 가능한 길이 없을 때만 다음 후보를 확인한다.
        }

        Debug.LogWarning("이동 가능한 순찰 웨이포인트 또는 메인홀 우회 경로를 찾지 못했습니다.");
    }

    private bool TryFindMainHallDetour(Vector3 finalDestination, out Vector3 bestDetourPoint)
    {
        bestDetourPoint = Vector3.zero;
        if (mainHallArea == null || !mainHallArea.enabled)
            return false;

        Transform hallTransform = mainHallArea.transform;
        Vector3 center = mainHallArea.center;
        Vector3 half = mainHallArea.size * 0.5f;
        float scaleX = Mathf.Abs(hallTransform.lossyScale.x);
        float scaleZ = Mathf.Abs(hallTransform.lossyScale.z);
        float localPadding = mainHallDetourPadding / Mathf.Max(0.01f, Mathf.Min(scaleX, scaleZ));
        float agentPadding = agent.radius / Mathf.Max(0.01f, Mathf.Min(scaleX, scaleZ));
        float offset = localPadding + agentPadding + 0.25f / Mathf.Max(0.01f, Mathf.Min(scaleX, scaleZ));

        // 사각형의 네 변 중앙과 네 모서리 바깥쪽에 후보를 만든다.
        Vector2[] candidates = new Vector2[]
        {
            new Vector2(center.x - half.x - offset, center.z),
            new Vector2(center.x + half.x + offset, center.z),
            new Vector2(center.x, center.z - half.z - offset),
            new Vector2(center.x, center.z + half.z + offset),
            new Vector2(center.x - half.x - offset, center.z - half.z - offset),
            new Vector2(center.x - half.x - offset, center.z + half.z + offset),
            new Vector2(center.x + half.x + offset, center.z - half.z - offset),
            new Vector2(center.x + half.x + offset, center.z + half.z + offset)
        };

        float localY = hallTransform.InverseTransformPoint(transform.position).y;
        float bestLength = float.PositiveInfinity;

        foreach (Vector2 candidate in candidates)
        {
            Vector3 candidateWorld = hallTransform.TransformPoint(new Vector3(candidate.x, localY, candidate.y));
            if (!NavMesh.SamplePosition(candidateWorld, out NavMeshHit detourHit, 3f, agent.areaMask))
                continue;

            if (IsInsideMainHall(detourHit.position))
                continue;

            bool firstComplete = NavMesh.CalculatePath(transform.position, detourHit.position, agent.areaMask, firstLeg) &&
                                 firstLeg.status == NavMeshPathStatus.PathComplete;
            if (!firstComplete || PathCrossesMainHall(firstLeg))
                continue;

            bool secondComplete = NavMesh.CalculatePath(detourHit.position, finalDestination, agent.areaMask, secondLeg) &&
                                  secondLeg.status == NavMeshPathStatus.PathComplete;
            if (!secondComplete || PathCrossesMainHall(secondLeg))
                continue;

            float totalLength = GetPathLength(firstLeg) + GetPathLength(secondLeg);
            if (totalLength < bestLength)
            {
                bestLength = totalLength;
                bestDetourPoint = detourHit.position;
            }
        }

        return bestLength < float.PositiveInfinity;
    }

    private float GetPathLength(NavMeshPath path)
    {
        float length = 0f;
        Vector3[] corners = path.corners;
        for (int i = 1; i < corners.Length; i++)
            length += Vector3.Distance(corners[i - 1], corners[i]);
        return length;
    }

    private bool IsInsideMainHall(Vector3 worldPosition)
    {
        if (mainHallArea == null)
            return false;

        Vector3 local = mainHallArea.transform.InverseTransformPoint(worldPosition);
        Vector3 center = mainHallArea.center;
        Vector3 half = mainHallArea.size * 0.5f;
        return local.x >= center.x - half.x && local.x <= center.x + half.x &&
               local.z >= center.z - half.z && local.z <= center.z + half.z;
    }

    private bool PathCrossesMainHall(NavMeshPath path)
    {
        if (mainHallArea == null || !mainHallArea.enabled)
            return false;

        Vector3[] corners = path.corners;
        if (corners == null || corners.Length < 2)
            return IsInsideMainHall(transform.position);

        Transform hallTransform = mainHallArea.transform;
        Vector3 center = mainHallArea.center;
        Vector3 half = mainHallArea.size * 0.5f;
        float minScale = Mathf.Max(0.01f, Mathf.Min(Mathf.Abs(hallTransform.lossyScale.x), Mathf.Abs(hallTransform.lossyScale.z)));
        float padding = (mainHallDetourPadding + agent.radius) / minScale;
        float minX = center.x - half.x - padding;
        float maxX = center.x + half.x + padding;
        float minZ = center.z - half.z - padding;
        float maxZ = center.z + half.z + padding;

        // NavMesh corners mark the feet, including the slight bake offset at floor level.
        float minY = center.y - half.y - agent.height / Mathf.Max(0.01f, Mathf.Abs(hallTransform.lossyScale.y));
        float maxY = center.y + half.y;
        Bounds blocked = new Bounds();
        blocked.SetMinMax(new Vector3(minX, minY, minZ), new Vector3(maxX, maxY, maxZ));
        Vector3 a = hallTransform.InverseTransformPoint(corners[0]);
        bool exiting = blocked.Contains(a);
        for (int i = 1; i < corners.Length; i++)
        {
            Vector3 b = hallTransform.InverseTransformPoint(corners[i]);
            // A chase can end inside the hall. Allow one exit, never a re-entry.
            if (exiting)
                exiting = blocked.Contains(b);
            else
            {
                float start = 0f, end = 1f;
                Vector3 delta = b - a;
                if (ClipSegmentAxis(a.x, delta.x, minX, maxX, ref start, ref end) &&
                    ClipSegmentAxis(a.z, delta.z, minZ, maxZ, ref start, ref end) &&
                    ClipSegmentAxis(a.y, delta.y, minY, maxY, ref start, ref end))
                    return true;
            }
            a = b;
        }
        return exiting;
    }

    private bool ClipSegmentAxis(float start, float delta, float min, float max, ref float tMin, ref float tMax)
    {
        if (Mathf.Abs(delta) < 0.0001f)
            return start >= min && start <= max;

        float t1 = (min - start) / delta;
        float t2 = (max - start) / delta;
        if (t1 > t2)
        {
            float temp = t1;
            t1 = t2;
            t2 = temp;
        }

        tMin = Mathf.Max(tMin, t1);
        tMax = Mathf.Min(tMax, t2);
        return tMax >= tMin;
    }

    // =================================
    // PLAYER SEARCH
    // =================================

    private void FindPlayer()
    {
        taggedPlayers.Clear();
        GameObject.FindGameObjectsWithTag("Player", taggedPlayers);

        Transform closestPlayer = null;
        float closestDistance = float.PositiveInfinity;

        foreach (GameObject obj in taggedPlayers)
        {
            if (obj == null || !obj.activeInHierarchy)
                continue;

            float distance = Vector3.Distance(
                transform.position,
                obj.transform.position
            );

            if (distance < closestDistance)
            {
                closestDistance = distance;
                closestPlayer = obj.transform;
            }
        }

        player = closestPlayer;
    }

    public void SetPlayer(Transform newPlayer)
    {
        player = newPlayer;
    }

    // 지하실 생성기로부터 순찰 지점 전달받기
    public void SetWaypoints(Transform[] newWaypoints)
    {
        waypoints = newWaypoints;
    }

    public void OnAttackAnimationHit()
    {
        if (!isAttacking || hasAppliedAttackDamage)
            return;

        if (player == null)
            return;

        KTS.PlayerStatus playerStatus =
            player.GetComponentInParent<KTS.PlayerStatus>();

        if (playerStatus == null)
        {
            Debug.LogWarning("플레이어 PlayerStatus를 찾지 못했습니다.");
            return;
        }

        hasAppliedAttackDamage = true;

        if (!KTS.HidingWardrobe.Hidden(playerStatus.transform)) playerStatus.TakeDamage(1);

        Debug.Log("귀신 공격 적중 ! 플레이어 체력 1 감소");
    }

    private void ApplyAttackDamage()
    {
        if (player == null)
            return;

        KTS.PlayerStatus playerStatus =
            player.GetComponent<KTS.PlayerStatus>();

        if (playerStatus == null)
        {
            Debug.LogWarning("PlayerStatus를 찾을 수 없습니다.");
            return;
        }

        hasAppliedAttackDamage = true;
        if (!KTS.HidingWardrobe.Hidden(playerStatus.transform)) playerStatus.TakeDamage(attackDamage);

        Debug.Log("귀신 공격 적중 ! 데미지 : " + attackDamage);
    }
}
