
using UnityEngine;
using UnityEngine.AI;
using System.Collections;
using System.Collections.Generic;

public class JMG_GhostBoyPatrol : MonoBehaviour
{
    [Header("Patrol Settings")]
    [SerializeField] private Transform[] waypoints;
    [SerializeField] private float patrolSpeed = 3.5f;
    [SerializeField] private float waitTime = 2f;

    [Header("Teleport Settings")]
    [SerializeField] private bool useTeleport = true;
    [Range(0f, 1f)]
    [SerializeField] private float teleportChance = 0.25f;
    [SerializeField] private float teleportInterval = 25f;
    [SerializeField] private float teleportHideTime = 0.35f;
    [SerializeField] private float teleportAnimationDuration = 1.5f;
    [SerializeField] private float teleportMinPlayerDistance = 8f;


    [Header("Floor Restriction (Boy Ghost: 2F Only)")]
    [SerializeField] private float floorHeightTolerance = 1.25f;
    private float boyFloorHeight;

    [Header("Player Detection")]
    private Transform player;
    [SerializeField] private float detectionRange = 7f;
    [SerializeField] private float eyeHeight = 1.5f;
    [SerializeField] private float playerHeight = 1f;
    [SerializeField] private float maxVerticalDifference = 1f;

    [Header("Chase Settings")]
    [SerializeField] private float chaseSpeed = 6f;
    [SerializeField] private float loseRange = 35f;
    [SerializeField] private float loseWaitTime = 2f;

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

    [Header("Look Away Chase")]
    [SerializeField] private bool useLookAwayChase = false;
    [SerializeField] private float lookDetectionRange = 15f;
    [SerializeField] private float facePlayerTurnSpeed = 540f;
    [SerializeField] private float lookDetectionAngle = 60f;

    [Header("Look Away Teleport Chase")]
    [SerializeField] private bool useTeleportChase = true;
    [SerializeField] private float teleportChaseInterval = 0.8f;
    [SerializeField] private float teleportChaseStepDistance = 2.5f;
    [SerializeField] private float teleportChaseMaintainDistance = 5f;
    [SerializeField] private float teleportChaseSampleRadius = 2f;
    [SerializeField] private float teleportChaseHideTime = 0.15f;


    private static readonly int GhostStateHash =
        Animator.StringToHash("GhostState");

    private const int IDLE = 0;
    private const int MOVE = 1;
    private const int CHASE = 2;
    private const int ATTACK = 3;
    private const int ANGER = 4;
    private const int CRY = 5;
    private const int COMBAT_IDLE = 6;

    private NavMeshAgent agent;
    private Renderer[] ghostRenderers;

    private int currentIndex = -1;
    private int previousIndex = -1;

    private float waitTimer;
    private float loseTimer;
    private float destinationUpdateTimer;
    private float teleportTimer;
    private float attackTimer;
    private float recoveryTimer;
    private float investigationTimer;
    private float teleportChaseTimer;
    private bool isTeleportChaseRunning;
    private float previousLookDistance;
    private bool hasPreviousLookDistance;

    private bool isWaiting;
    private bool isChasing;
    private bool isTeleporting;
    private bool isInvestigating;
    private bool isAttacking;
    private bool isRecovering;
    private bool hasAppliedAttackDamage;

    private Vector3 noisePosition;

    private const float DESTINATION_UPDATE_INTERVAL = 0.2f;

    private readonly List<GameObject> taggedPlayers = new List<GameObject>();
    private NavMeshPath teleportPath;

    private void Awake()
    {
        teleportPath = new NavMeshPath();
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
        // 소년귀신이 배치된 높이를 전용 층(2층)의 기준 높이로 사용한다.
        boyFloorHeight = transform.position.y;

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

    // 같은 층의 대상이 숨으면 문 앞에서 기다린다. 출구는 비워 둔다.
    private KTS.HidingWardrobe watched;
    private float oldStop, nextPath, arrived;
    private Transform peekHead;
    private Quaternion beforePeek, afterPeek;
    private bool posed;
    private bool trackWhileStopped;

    private bool WatchCloset()
    {
        var closet = player && IsPlayerOnBoyFloor() && KTS.HidingWardrobe.Hidden(player)
            ? player.GetComponentInParent<KTS.PlayerInteraction>().Shelter : null;
        if (watched != closet || (oldStop > 0 && !closet))
        {
            if (oldStop > 0)
            {
                agent.stoppingDistance = oldStop;
                oldStop = 0;
                agent.updateRotation = true;
                agent.isStopped = false;
                if (!closet)
                {
                    if (player && IsPlayerOnBoyFloor()) StartNormalChase();
                    else ReturnToPatrolBecausePlayerLeftFloor();
                }
            }
            watched = closet;
            arrived = nextPath = 0;
            if (closet)
            {
                oldStop = agent.stoppingDistance;
                agent.stoppingDistance = .06f;
                isChasing = isAttacking = isRecovering = isInvestigating = false;
                if (animator && animator.isHuman) peekHead = animator.GetBoneTransform(HumanBodyBones.Head);
                if (!peekHead) foreach (var bone in GetComponentsInChildren<Transform>(true))
                    if (bone.name.EndsWith("Head", System.StringComparison.OrdinalIgnoreCase)) { peekHead = bone; break; }
            }
        }
        if (!closet) return false;
        var goal = closet.transform.TransformPoint(0, 0, 1.48f);
        if (NavMesh.SamplePosition(goal, out var hit, .48f, agent.areaMask)) goal = hit.position;
        if (Vector3.Distance(transform.position, goal) < .22f)
        {
            if (arrived == 0) arrived = Time.time;
            StopAndFacePlayer();
        }
        else if (Time.time >= nextPath)
        {
            nextPath = Time.time + .4f;
            agent.updateRotation = true;
            agent.isStopped = false;
            agent.speed = chaseSpeed;
            agent.SetDestination(goal);
            SetGhostState(CHASE);
        }
        return true;
    }

    // 애니메이션 위에만 고개를 기울여 누적 회전을 방지한다.
    private void LateUpdate()
    {
        // Track the final position after Fusion interpolation and animation.
        if (trackWhileStopped && player && isChasing && !isTeleporting && !isAttacking)
            GhostNetworkSync.FaceTarget(agent, player, facePlayerTurnSpeed * Time.deltaTime);

        if (posed && peekHead && Quaternion.Angle(peekHead.localRotation, afterPeek) < .01f)
            peekHead.localRotation = beforePeek;
        posed = false;
        if (!watched || !peekHead || arrived == 0 || !watched.CanExit) return;
        float t = Time.time - arrived;
        float blend = Mathf.SmoothStep(0, 1, (t - .35f) / .65f);
        beforePeek = peekHead.localRotation;
        var tilt = Quaternion.AngleAxis(blend * (21f + 3 * Mathf.Sin(t * 1.7f)), transform.forward);
        var lean = Quaternion.AngleAxis(8 * blend, transform.right);
        peekHead.rotation = tilt * lean * peekHead.rotation;
        afterPeek = peekHead.localRotation;
        posed = true;
    }


    private void Update()
    {
        trackWhileStopped = false;
        if (isTeleporting || isTeleportChaseRunning)
            return;

        if (player == null)
            FindPlayer();

        if (agent.isOnNavMesh && WatchCloset()) return;
        if (player != null &&
            !IsPlayerOnBoyFloor() &&
            (isChasing || isAttacking || isRecovering || isInvestigating))
        {
            ReturnToPatrolBecausePlayerLeftFloor();
            return;
        }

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

        // 플레이어 시야 확인
        if (player != null)
        {
            float distance = Vector3.Distance(
                transform.position,
                player.position
            );

            float verticalDifference = Mathf.Abs(
                transform.position.y - player.position.y
            );

            bool canSee =
                IsPlayerOnBoyFloor() &&
                verticalDifference <= maxVerticalDifference &&
                distance <= detectionRange &&
                CanSeePlayer(detectionRange);

            // 일반 플레이어 감지
            if (!isChasing &&
                !isInvestigating &&
                canSee)
            {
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

    private bool IsPlayerLookingAtGhost()
    {
        if (player == null)
            return false;

        KTS.PlayerMovement playerMovement =
            player.GetComponentInParent<KTS.PlayerMovement>();

        if (playerMovement == null)
            return false;

        float distance = Vector3.Distance(
            player.position,
            transform.position
        );

        if (distance > lookDetectionRange)
            return false;

        Vector2 look = playerMovement.NetworkLookRotation;

        Quaternion cameraRotation = Quaternion.Euler(
            look.x,
            look.y,
            0f
        );

        Vector3 cameraForward = cameraRotation * Vector3.forward;

        Vector3 directionToGhost =
            (transform.position + Vector3.up * eyeHeight -
            (player.position + Vector3.up * playerHeight)).normalized;

        float angle = Vector3.Angle(
            cameraForward,
            directionToGhost
        );

        // 카메라가 귀신 방향을 향하고 있어도 장애물에 가려져 있으면
        // 플레이어가 귀신을 보고 있는 것으로 판정하지 않는다.
        if (angle > lookDetectionAngle * 0.5f)
            return false;

        return CanPlayerSeeGhost();
    }

    // 플레이어의 시점에서 소년귀신 방향까지 장애물이 있는지 확인한다.
    // 귀신 콜라이더가 레이캐스트에 반드시 맞아야 하는 방식은 사용하지 않는다.
    private bool CanPlayerSeeGhost()
    {
        if (player == null)
            return false;

        KTS.PlayerMovement playerMovement =
            player.GetComponentInParent<KTS.PlayerMovement>();

        if (playerMovement == null)
            return false;

        // Player 태그가 붙은 오브젝트가 자식일 수 있으므로
        // 실제 PlayerMovement가 붙은 루트를 기준으로 플레이어 콜라이더를 제외한다.
        Transform playerRoot = playerMovement.transform;

        Vector3 origin =
            player.position + Vector3.up * playerHeight;

        Vector3 target =
            transform.position + Vector3.up * eyeHeight;

        Vector3 direction = target - origin;
        float distance = direction.magnitude;

        if (distance <= 0.01f)
            return true;

        RaycastHit[] hits = Physics.RaycastAll(
            origin,
            direction.normalized,
            distance,
            ~0,
            QueryTriggerInteraction.Ignore
        );

        // 가까운 장애물부터 검사한다.
        System.Array.Sort(
            hits,
            (a, b) => a.distance.CompareTo(b.distance)
        );

        foreach (RaycastHit hit in hits)
        {
            Transform hitTransform = hit.collider.transform;

            // 플레이어 자신의 콜라이더는 무시한다.
            if (hitTransform == playerRoot ||
                hitTransform.IsChildOf(playerRoot) ||
                hitTransform == player ||
                hitTransform.IsChildOf(player))
            {
                continue;
            }

            // 소년귀신 본체 또는 자식 콜라이더는 장애물로 취급하지 않는다.
            if (hitTransform == transform ||
                hitTransform.IsChildOf(transform))
            {
                continue;
            }

            // 플레이어와 귀신 사이에 다른 콜라이더가 있으면 시야가 차단된 상태다.
            return false;
        }

        // 귀신 콜라이더가 없어도 중간에 장애물이 없다면 보이는 것으로 판정한다.
        return true;
    }

    // 플레이어가 귀신을 바라보면 이동을 멈추고 플레이어 쪽으로 몸을 돌린다.
    private void StopAndFacePlayer()
    {
        if (player == null)
            return;

        agent.isStopped = true;
        agent.updateRotation = false;

        if (agent.hasPath)
            agent.ResetPath();

        if (isChasing && !watched)
            trackWhileStopped = true;
        else
            GhostNetworkSync.FaceTarget(agent, player, facePlayerTurnSpeed * Time.deltaTime);

        SetGhostState(IDLE);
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

        loseTimer = 0f;
        destinationUpdateTimer = 0f;
        teleportChaseTimer = 0f;

        GhostNetworkSync.FaceTarget(agent, player, facePlayerTurnSpeed * Time.deltaTime);
        agent.isStopped = false;
        agent.speed = chaseSpeed;

        SetGhostState(CHASE);

        Debug.Log("일반 추격 시작!");
    }

    // =================================
    // ANGER
    // =================================

    // =================================
    // CRY
    // =================================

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

        bool canSeePlayer = false;

        if (player != null && IsPlayerOnBoyFloor())
        {
            // 추격 중에는 거리 범위가 아니라 실제 시야 확보 여부만 확인한다.
            canSeePlayer = CanSeePlayer(float.PositiveInfinity);
        }

        if (isChasing && canSeePlayer)
        {
            destinationUpdateTimer = 0f;

            // 공격 후에도 플레이어가 귀신을 보고 있으면 플레이어를 바라보며 정지.
            // 추격/분노 상태는 유지하므로 시선을 돌리면 기존 속도로 재추격한다.
            if (useLookAwayChase && IsPlayerLookingAtGhost())
            {
                StopAndFacePlayer();
                Debug.Log("경직 종료! 플레이어를 바라보며 정지!");
                return;
            }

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
        if (player != null && !IsPlayerOnBoyFloor())
        {
            ReturnToPatrolBecausePlayerLeftFloor();
            return;
        }

        if (player == null)
        {
            LosePlayer();
            return;
        }

        float distance = Vector3.Distance(
            transform.position,
            player.position
        );

        // A clear player-to-ghost sightline is enough to hold the stare.
        bool observed = useLookAwayChase && !KTS.HidingWardrobe.Hidden(player) && IsPlayerLookingAtGhost();
        bool canDetect = observed || CanSeePlayer(float.PositiveInfinity);

        if (canDetect)
        {
            // 다시 감지하면 추격 종료 타이머를 초기화한다.
            loseTimer = 0f;

            // 플레이어가 귀신을 바라보는 동안에는 기본적으로 정지한다.
            // 단, 플레이어가 계속 바라보면서 뒤로 물러나 거리가 벌어지면
            // 귀신은 일정 간격으로 짧게 순간이동해 유지 거리를 좁힌다.
            if (observed)
            {
                destinationUpdateTimer = 0f;

                bool movingAway = hasPreviousLookDistance &&
                                  distance > previousLookDistance + 0.5f * Time.deltaTime;
                previousLookDistance = distance;
                hasPreviousLookDistance = true;

                if (useTeleportChase && movingAway &&
                    distance > teleportChaseMaintainDistance + 0.25f)
                {
                    teleportChaseTimer -= Time.deltaTime;
                    if (teleportChaseTimer <= 0f && !isTeleportChaseRunning)
                    {
                        teleportChaseTimer = Mathf.Max(0.1f, teleportChaseInterval);
                        StartCoroutine(TeleportChaseStepRoutine());
                    }
                }
                else if (!movingAway)
                {
                    // 가만히 바라보고 있으면 순간이동 타이머를 진행하지 않는다.
                    teleportChaseTimer = Mathf.Max(0f, teleportChaseTimer);
                }

                StopAndFacePlayer();
                return;
            }

            // 시선을 돌리면 기존처럼 걸어서 추격한다.
            hasPreviousLookDistance = false;
            teleportChaseTimer = 0f;
            GhostNetworkSync.FaceTarget(agent, player, facePlayerTurnSpeed * Time.deltaTime);

            if (distance <= attackRange)
            {
                StartAttack();
                return;
            }

            // 플레이어가 귀신을 바라보지 않으면 기존처럼 걸어서 추격한다.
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
        else
        {
            // 시야에서 사라져도 즉시 순찰하지 않고 2초 동안 추격을 계속한다.
            // 이 시간 안에는 플레이어의 현재 위치를 향해 계속 이동한다.
            loseTimer += Time.deltaTime;

            GhostNetworkSync.FaceTarget(agent, player, facePlayerTurnSpeed * Time.deltaTime);
            agent.isStopped = false;
            agent.speed = chaseSpeed;

            destinationUpdateTimer -= Time.deltaTime;

            if (destinationUpdateTimer <= 0f)
            {
                agent.SetDestination(player.position);
                destinationUpdateTimer = DESTINATION_UPDATE_INTERVAL;
            }

            SetGhostState(CHASE);

            // 설정된 시간(기본 2초) 동안 재감지하지 못했을 때만 추격을 종료한다.
            if (loseTimer >= loseWaitTime)
                LosePlayer();
        }
    }

    // 플레이어가 귀신을 보고 있지 않을 때, 목표 거리를 유지하며 조금씩 순간이동한다.
    private IEnumerator TeleportChaseStepRoutine()
    {
        if (isTeleportChaseRunning || isTeleporting || player == null ||
            !agent.isOnNavMesh)
            yield break;

        isTeleportChaseRunning = true;

        // 순간이동은 플레이어가 계속 귀신을 바라보며 물러날 때만 허용한다.
        if (!IsPlayerLookingAtGhost())
        {
            isTeleportChaseRunning = false;
            yield break;
        }

        Transform chaseTarget = player;
        Vector3 currentPosition = transform.position;
        Vector3 toPlayer = player.position - currentPosition;
        toPlayer.y = 0f;

        float currentDistance = toPlayer.magnitude;

        // 이미 유지 거리 안쪽이면 더 가까이 이동하지 않는다.
        if (currentDistance <= teleportChaseMaintainDistance + 0.25f)
        {
            isTeleportChaseRunning = false;
            yield break;
        }

        Vector3 direction = toPlayer.normalized;
        float nextDistance = Mathf.Max(
            teleportChaseMaintainDistance,
            currentDistance - teleportChaseStepDistance);

        Vector3 desiredPosition = player.position - direction * nextDistance;

        if (!NavMesh.SamplePosition(
            desiredPosition,
            out NavMeshHit hit,
            teleportChaseSampleRadius,
            agent.areaMask))
        {
            isTeleportChaseRunning = false;
            yield break;
        }

        // 다른 층으로 잘못 이동하는 것을 방지한다.
        if (Mathf.Abs(hit.position.y - boyFloorHeight) > floorHeightTolerance ||
            Mathf.Abs(hit.position.y - currentPosition.y) > floorHeightTolerance)
        {
            isTeleportChaseRunning = false;
            yield break;
        }

        // 끊긴 NavMesh나 도달 불가능한 위치로 순간이동하지 않도록 확인한다.
        if (!agent.CalculatePath(hit.position, teleportPath) ||
            teleportPath.status != NavMeshPathStatus.PathComplete)
        {
            isTeleportChaseRunning = false;
            yield break;
        }

        // 계산된 위치가 실제로 플레이어와의 거리를 좁히는지 확인한다.
        float resultingDistance = Vector3.Distance(hit.position, player.position);
        if (resultingDistance >= currentDistance - 0.25f ||
            resultingDistance < teleportChaseMaintainDistance - 0.5f)
        {
            isTeleportChaseRunning = false;
            yield break;
        }

        agent.isStopped = true;
        if (agent.hasPath)
            agent.ResetPath();

        SetGhostState(IDLE);
        SetGhostVisible(false);

        yield return new WaitForSeconds(teleportChaseHideTime);

        // The target may have moved, hidden or changed floors during the blink.
        bool stillWatching = player && player == chaseTarget && isChasing && !isAttacking &&
            agent.isOnNavMesh && IsPlayerOnBoyFloor() && !KTS.HidingWardrobe.Hidden(player) &&
            IsPlayerLookingAtGhost();
        if (stillWatching)
        {
            Vector3 before = Vector3.ProjectOnPlane(player.position - transform.position, Vector3.up);
            Vector3 after = Vector3.ProjectOnPlane(player.position - hit.position, Vector3.up);
            // Never cross the player, overshoot the stand-off or jump backwards.
            if (CanAdvance(before, after) && agent.Warp(hit.position))
            {
                agent.isStopped = true;
                agent.ResetPath();
                GhostNetworkSync.FaceTarget(agent, player, 180f);
                if (TryGetComponent<GhostNetworkSync>(out var sync)) sync.MarkWarp();
            }
            previousLookDistance = Vector3.Distance(transform.position, player.position);
            StopAndFacePlayer();
        }
        else
        {
            hasPreviousLookDistance = false;
        }
        SetGhostVisible(true);
        isTeleportChaseRunning = false;
    }

    private bool CanAdvance(Vector3 before, Vector3 after)
    {
        return after.magnitude >= teleportChaseMaintainDistance - 0.05f &&
               after.magnitude < before.magnitude - 0.25f && Vector3.Dot(before, after) > 0f;
    }

    private void LosePlayer()
    {
        isChasing = false;
        loseTimer = 0f;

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
        if (!useTeleport)
            return;

        teleportTimer -= Time.deltaTime;

        if (teleportTimer > 0f)
            return;

        teleportTimer = teleportInterval;

        if (Random.value <= teleportChance)
            StartCoroutine(TeleportRoutine());
    }

    private IEnumerator TeleportRoutine()
    {
        if (isTeleporting)
            yield break;

        Transform target = GetTeleportWaypoint();

        if (target == null)
            yield break;

        if (!NavMesh.SamplePosition(
            target.position,
            out NavMeshHit hit,
            1f,
            agent.areaMask))
        {
            yield break;
        }

        isTeleporting = true;
        agent.isStopped = true;

        // 순간이동 전에 분노 애니메이션을 재생한다.
        SetGhostState(ANGER);

        // 분노 애니메이션이 끝날 때까지 대기한다.
        yield return new WaitForSeconds(teleportAnimationDuration);

        // 애니메이션이 끝난 뒤 잠깐 사라지고 위치를 이동한다.
        SetGhostVisible(false);
        yield return new WaitForSeconds(teleportHideTime);

        bool warped = agent.Warp(hit.position);
        if (warped && isChasing) GhostNetworkSync.FaceTarget(agent, player, 180f);

        if (warped)
        {
            currentIndex = System.Array.IndexOf(waypoints, target);
            previousIndex = currentIndex;

            agent.ResetPath();

            // 순간이동한 위치에서 대기
            isWaiting = true;
            waitTimer = 1.5f;

            SetGhostState(CRY);

            Debug.Log("소년 귀신 순간이동 성공: " + target.name);
        }
        else
        {
            Debug.LogWarning("소년 귀신 NavMesh Warp 실패!");

            agent.isStopped = false;
            MoveToWaypoint();
        }

        SetGhostVisible(true);
        isTeleporting = false;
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

    // 소년귀신이 시작된 높이를 2층 기준으로 사용한다.
    private bool IsPlayerOnBoyFloor()
    {
        return player != null &&
               IsPositionOnBoyFloor(player.position);
    }

    private bool IsPositionOnBoyFloor(Vector3 position)
    {
        return Mathf.Abs(position.y - boyFloorHeight) <= floorHeightTolerance;
    }

    // 플레이어가 2층을 벗어나면 추격을 즉시 포기하고 순찰한다.
    private void ReturnToPatrolBecausePlayerLeftFloor()
    {
        isChasing = false;
        isAttacking = false;
        isRecovering = false;
        isInvestigating = false;

        loseTimer = 0f;
        attackTimer = 0f;
        recoveryTimer = 0f;
        destinationUpdateTimer = 0f;

        agent.updateRotation = true;
        agent.isStopped = false;
        agent.speed = patrolSpeed;

        MoveToWaypoint();

        Debug.Log("플레이어가 소년귀신의 층(2층)을 벗어났습니다. 순찰로 복귀합니다.");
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

        if (!IsPositionOnBoyFloor(position))
            return;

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

            if (IsPlayerOnBoyFloor() &&
                verticalDifference <= maxVerticalDifference &&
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
        if (KTS.HidingWardrobe.Hidden(player)) return false;
        if (player == null)
            return false;

        Vector3 origin =
            transform.position + Vector3.up * eyeHeight;

        Vector3 target =
            player.position + Vector3.up * playerHeight;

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

            if (hitTransform == player ||
                hitTransform.IsChildOf(player))
                return true;

            return false;
        }

        return true;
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

        if (!isWaiting)
        {
            isWaiting = true;
            waitTimer = waitTime;

            SetGhostState(CRY);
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

        int validCount = 0;

        foreach (Transform waypoint in waypoints)
        {
            if (waypoint != null)
                validCount++;
        }

        if (validCount == 0)
            return;

        for (int attempt = 0; attempt < 30; attempt++)
        {
            int randomIndex = Random.Range(0, waypoints.Length);
            Transform target = waypoints[randomIndex];

            if (target == null)
                continue;

            if (validCount > 1 && randomIndex == previousIndex)
                continue;

            // 웨이포인트 주변 NavMesh 탐색
            if (!NavMesh.SamplePosition(
                target.position,
                out NavMeshHit hit,
                1f,
                agent.areaMask))
            {
                continue;
            }

            // 다른 층의 NavMesh가 선택되는 것 방지
            if (Mathf.Abs(hit.position.y - target.position.y) > 1f)
            {
                continue;
            }

            currentIndex = randomIndex;
            previousIndex = randomIndex;

            agent.speed = patrolSpeed;
            agent.updateRotation = true;
            agent.isStopped = false;

            bool result = agent.SetDestination(hit.position);

            SetGhostState(CRY);

            Debug.Log(
                "랜덤 순찰 목적지: " + target.name +
                " / 원본 Y: " + target.position.y +
                " / NavMesh Y: " + hit.position.y +
                " / 설정 성공: " + result
            );

            return;
        }

        Debug.LogWarning("이동 가능한 웨이포인트를 찾지 못했습니다.");
    }


    // =================================
    // PLAYER SEARCH
    // =================================

    private void FindPlayer()
    {
        taggedPlayers.Clear();
        GameObject.FindGameObjectsWithTag("Player", taggedPlayers);

        foreach (GameObject obj in taggedPlayers)
        {
            if (!obj.activeInHierarchy)
                continue;

            player = obj.transform;
            return;
        }

        player = null;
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
