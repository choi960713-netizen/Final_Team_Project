
using Fusion;
using Fusion.Addons.SimpleKCC;
using UnityEngine;
using UnityEngine.AI;
using System.Collections.Generic;
using KTS;

[RequireComponent(typeof(NavMeshAgent))]
public class JMG_GhostSeniorMaidPatrol : NetworkBehaviour
{
    private enum MaidState
    {
        Patrol, NoisePause, Gaze, Investigate,
        SoundChase, Chase, Attack, Recovery
    }

    [Header("Random Patrol")]
    [SerializeField] private Transform[] waypoints;
    [SerializeField] private float patrolSpeed = 2f;
    [SerializeField] private float waypointWaitTime = 3f;
    [SerializeField] private float sampleRadius = 2f;

    [Header("Maid Active Areas")]
    [SerializeField] private BoxCollider[] activeAreas;

    [Header("Maid Forbidden Areas")]
    [SerializeField] private BoxCollider[] forbiddenAreas;
    [SerializeField] private float forbiddenAreaPadding = 1.5f;
    [SerializeField] private float detourSampleRadius = 2.5f;
    [SerializeField] private bool debugArea = true;

    [Header("Shared Noise Gauge")]
    [SerializeField, Range(0f, 100f)] private float noiseGauge;
    [SerializeField] private float gaugeIncreaseWalk = 5f;
    [SerializeField] private float gaugeIncreaseRun = 10f;
    [SerializeField] private float gaugeDecreaseSpeed = 2f;

    [Header("Noise Gauge Lock")]
    [SerializeField] private float rechargeUnlockThreshold = 25f;
    [SerializeField] private float chaseReleaseThreshold = 50f;

    private bool noiseGaugeLocked;
    private bool chaseReleasedByGauge;

    [Header("Sound Detection Range")]
    [SerializeField] private float crouchSoundRange = 0.5f;
    [SerializeField] private float walkSoundRange = 3f;
    [SerializeField] private float runSoundRange = 7f;

    [Header("Gauge Stage Thresholds")]
    [SerializeField] private float stage1Threshold = 25f;
    [SerializeField] private float stage2Threshold = 50f;
    [SerializeField] private float stage3Threshold = 75f;
    [SerializeField] private float stage4Threshold = 100f;

    [Header("Stage 1 - Noise Pause")]
    [SerializeField] private float noisePauseDuration = 1.5f;

    [Header("Stage 2 - Gaze")]
    [SerializeField] private Transform headPivot;
    [SerializeField] private float gazeDuration = 4f;
    [SerializeField] private float gazeTurnSpeed = 180f;

    [Header("Stage 1-2 Retrigger Protection")]
    [SerializeField] private float stageBehaviorResetThreshold = 20f;
    [SerializeField] private float stageBehaviorResetDuration = 3f;
    private bool stage1BehaviorTriggered;
    private bool stage2BehaviorTriggered;
    private float stageBehaviorResetTimer;

    [Header("Stage 3 - Investigation")]
    [SerializeField] private float investigateSpeed = 2.8f;
    [SerializeField] private float soundArrivalDistance = 1.2f;

    [Header("Stage 4 - Expanded Vision")]
    [SerializeField] private float chaseSpeed = 4.5f;
    [SerializeField] private float stage4VisionRange = 10f;
    [SerializeField] private float stage4VisionDuration = 5f;

    [Header("Player Vision")]
    [SerializeField] private float detectionRange = 5f;
    [SerializeField, Range(5f, 180f)]
    private float fieldOfViewAngle = 50f;
    [SerializeField] private float eyeHeight = 1.5f;
    [SerializeField] private float playerHeight = 1f;
    [SerializeField] private float maxVerticalDifference = 3f;
    [SerializeField] private float chaseUpdateInterval = 0.2f;

    [Header("Vision Blocker")]
    // Unity Layer 7: NavMeshWall
    [SerializeField] private LayerMask visionBlockerMask = 1 << 7;

    [Header("Attack")]
    [SerializeField] private float attackRange = 2f;
    [SerializeField] private float attackAnimationDuration = 1f;
    [SerializeField] private float attackHitTime = 0.4f;
    [SerializeField] private float attackRecoveryDuration = 1.2f;
    [SerializeField] private int attackDamage = 1;

    [Header("Animation")]
    [SerializeField] private Animator animator;
    [SerializeField] private string animatorStateParameter = "GhostState";
    [SerializeField] private int idleState = 0;
    [SerializeField] private int moveState = 1;
    [SerializeField] private int gazeState = 0;
    [SerializeField] private int chaseState = 2;
    [SerializeField] private int attackState = 3;
    [SerializeField] private int recoveryState = 0;

    [Header("Debug")]
    [SerializeField] private bool debugMode = true;

    private NavMeshAgent agent;
    private MaidState state = MaidState.Patrol;

    private readonly List<Transform> players = new List<Transform>();

    private float stateTimer;
    private float waitTimer;
    private float destinationTimer;
    private float attackTimer;
    private float stage4VisionTimer;

    private bool waiting;
    private bool hasAppliedDamage;
    private bool isDetouring;
    private bool soundDestinationReached;

    private int currentStage;
    private int previousWaypointIndex = -1;
    private int lastLoggedGauge = -1;

    private Transform targetPlayer;

    private Vector3 lastSoundPosition;
    private Vector3 gazeTargetPosition;
    private Vector3 lastKnownPlayerPosition;
    private Vector3 originalDestination;

    public float CurrentNoiseGauge => noiseGauge;
    public int CurrentStage => currentStage;

    public override void Spawned()
    {
        agent = GetComponent<NavMeshAgent>();

        if (!HasStateAuthority)
        {
            agent.enabled = false;
            return;
        }

        if (!agent.isOnNavMesh)
        {
            Debug.LogError("[Senior Maid] NavMesh 위에 배치되어 있지 않습니다.", this);
            enabled = false;
            return;
        }

        if (waypoints == null || waypoints.Length == 0)
        {
            Debug.LogError("[Senior Maid] Waypoint를 등록해주세요.", this);
            enabled = false;
            return;
        }

        if (activeAreas == null || activeAreas.Length == 0)
        {
            Debug.LogError("[Senior Maid] Active Areas를 등록해주세요.", this);
            enabled = false;
            return;
        }

        // 집사 전용 방은 하나만 등록해도 됨
        if (forbiddenAreas == null || forbiddenAreas.Length < 1)
        {
            Debug.LogError("[Senior Maid] Forbidden Area를 최소 1개 등록해주세요.", this);
            enabled = false;
            return;
        }

        if (animator == null)
            animator = GetComponentInChildren<Animator>(true);

        if (animator != null)
            animator.applyRootMotion = false;

        agent.speed = patrolSpeed;
        agent.acceleration = 8f;
        agent.angularSpeed = 240f;
        agent.stoppingDistance = 0.2f;

        SelectRandomWaypoint();
    }

    private void Update()
    {
        if (!HasStateAuthority || agent == null ||
            !agent.enabled || !agent.isOnNavMesh)
            return;

        UpdatePlayerList();
        UpdateNoiseGauge();

        if (state != MaidState.Attack &&
            state != MaidState.Recovery &&
            state != MaidState.Chase)
        {
            Transform visible = FindVisiblePlayer();

            if (visible != null)
            {
                StartChase(visible);
                return;
            }
        }

        switch (state)
        {
            case MaidState.Patrol:
                UpdatePatrol();
                break;

            case MaidState.NoisePause:
                UpdateNoisePause();
                break;

            case MaidState.Gaze:
                UpdateGaze();
                break;

            case MaidState.Investigate:
                UpdateInvestigate();
                break;

            case MaidState.SoundChase:
                UpdateSoundChase();
                break;

            case MaidState.Chase:
                UpdateChase();
                break;

            case MaidState.Attack:
                UpdateAttack();
                break;

            case MaidState.Recovery:
                UpdateRecovery();
                break;
        }
    }

    // =====================================================
    // PLAYER LIST
    // =====================================================

    private void UpdatePlayerList()
    {
        players.Clear();

        // Player 태그가 자식 오브젝트에만 붙어 있거나 태그 설정이 달라도
        // PlayerMovement가 붙은 실제 플레이어 루트를 직접 수집한다.
        PlayerMovement[] foundPlayers =
            FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None);

        foreach (PlayerMovement movement in foundPlayers)
        {
            if (movement == null || !movement.gameObject.activeInHierarchy)
                continue;

            Transform playerRoot = movement.transform;
            if (!players.Contains(playerRoot))
                players.Add(playerRoot);
        }

        if (debugMode && players.Count == 0)
            Debug.LogWarning("[Senior Maid] 감지 가능한 PlayerMovement를 찾지 못했습니다. 플레이어 오브젝트에 PlayerMovement가 있는지 확인하세요.", this);
    }

    // =====================================================
    // AREA CHECK
    // =====================================================

    private bool IsInsideActiveArea(Vector3 position)
    {
        if (activeAreas == null)
            return false;

        foreach (BoxCollider area in activeAreas)
        {
            if (IsInsideBoxXZ(area, position))
                return true;
        }

        return false;
    }

    private bool IsInsideForbiddenArea(Vector3 position)
    {
        if (forbiddenAreas == null)
            return false;

        foreach (BoxCollider area in forbiddenAreas)
        {
            if (IsInsideBoxXZ(area, position))
                return true;
        }

        return false;
    }

    private bool IsInsideBoxXZ(BoxCollider box, Vector3 position)
    {
        if (box == null || !box.enabled)
            return false;

        Vector3 local =
            box.transform.InverseTransformPoint(position);

        Vector3 center = box.center;
        Vector3 half = box.size * 0.5f;

        return local.x >= center.x - half.x &&
               local.x <= center.x + half.x &&
               local.z >= center.z - half.z &&
               local.z <= center.z + half.z;
    }

    private bool IsValidMaidPosition(Vector3 position)
    {
        return IsInsideActiveArea(position) &&
               !IsInsideForbiddenArea(position);
    }

    // =====================================================
    // NOISE GAUGE
    // =====================================================

    private void UpdateNoiseGauge()
    {
        if (noiseGaugeLocked)
        {
            noiseGauge -= gaugeDecreaseSpeed * Time.deltaTime;
            noiseGauge = Mathf.Clamp(noiseGauge, 0f, 100f);

            if (!chaseReleasedByGauge &&
                noiseGauge <= chaseReleaseThreshold)
            {
                chaseReleasedByGauge = true;

                if (debugMode)
                    Debug.Log("[Senior Maid] 50% 이하: 추격 해제", this);

                ReturnToPatrol();
            }

            if (noiseGauge <= rechargeUnlockThreshold)
            {
                noiseGauge = rechargeUnlockThreshold;
                noiseGaugeLocked = false;
                chaseReleasedByGauge = false;
                currentStage = 1;

                if (debugMode)
                    Debug.Log("[Senior Maid] 25% 이하: 게이지 잠금 해제", this);

                ReturnToPatrol();
            }

            UpdateGaugeDebug();
            return;
        }

        float strongestNoise = 0f;
        Vector3 strongestPosition = lastSoundPosition;

        foreach (Transform player in players)
        {
            if (player == null)
                continue;

            if (!IsValidMaidPosition(player.position))
                continue;

            PlayerMovement movement =
                player.GetComponent<PlayerMovement>();

            SimpleKCC kcc =
                player.GetComponent<SimpleKCC>();

            if (movement == null || kcc == null)
                continue;

            Vector3 velocity =
                Vector3.ProjectOnPlane(kcc.RealVelocity, Vector3.up);

            float speed = velocity.magnitude;

            if (speed < 0.2f)
                continue;

            float range;
            float increase;

            if (movement.IsCrouching)
            {
                range = crouchSoundRange;
                increase = 0f;
            }
            else if (speed >= 4.8f)
            {
                range = runSoundRange;
                increase = gaugeIncreaseRun;
            }
            else
            {
                range = walkSoundRange;
                increase = gaugeIncreaseWalk;
            }

            if (Vector3.Distance(transform.position, player.position) > range)
                continue;

            if (increase > strongestNoise)
            {
                strongestNoise = increase;
                strongestPosition = player.position;
            }
        }

        if (strongestNoise > 0f)
        {
            noiseGauge += strongestNoise * Time.deltaTime;
            lastSoundPosition = strongestPosition;
        }
        else
        {
            noiseGauge -= gaugeDecreaseSpeed * Time.deltaTime;
        }

        noiseGauge = Mathf.Clamp(noiseGauge, 0f, 100f);

        UpdateStageBehaviorReset();

        if (noiseGauge >= 100f)
        {
            noiseGauge = 100f;
            noiseGaugeLocked = true;
            chaseReleasedByGauge = false;

            if (debugMode)
                Debug.Log("[Senior Maid] 100% 도달: 게이지 잠금", this);
        }

        UpdateStage();
        UpdateGaugeDebug();
    }

    private void UpdateStageBehaviorReset()
    {
        // 게이지가 20% 이하로 3초간 유지되어야 1·2단계 재발동 제한을 해제한다.
        // 20%를 초과하면 유지 시간을 처음부터 다시 계산한다.
        if (noiseGauge > stageBehaviorResetThreshold)
        {
            stageBehaviorResetTimer = 0f;
            return;
        }

        // 이미 초기화된 상태에서는 타이머를 반복 실행하지 않는다.
        if (!stage1BehaviorTriggered && !stage2BehaviorTriggered)
        {
            stageBehaviorResetTimer = 0f;
            return;
        }

        stageBehaviorResetTimer += Time.deltaTime;

        if (stageBehaviorResetTimer < stageBehaviorResetDuration)
            return;

        stage1BehaviorTriggered = false;
        stage2BehaviorTriggered = false;
        stageBehaviorResetTimer = 0f;

        if (debugMode)
            Debug.Log("[Senior Maid] 게이지 20% 이하 3초 유지: 1·2단계 재발동 제한 해제", this);
    }

    private void UpdateGaugeDebug()
    {
        if (!debugMode)
            return;

        int value = Mathf.FloorToInt(noiseGauge);

        if (value != lastLoggedGauge)
        {
            Debug.Log(
                $"[Senior Maid] 게이지: {value}% / 단계: {currentStage} / 잠금: {noiseGaugeLocked}",
                this);

            lastLoggedGauge = value;
        }
    }

    // =====================================================
    // STAGE
    // =====================================================

    private void UpdateStage()
    {
        int newStage = 0;

        if (noiseGauge >= stage4Threshold)
            newStage = 4;
        else if (noiseGauge >= stage3Threshold)
            newStage = 3;
        else if (noiseGauge >= stage2Threshold)
            newStage = 2;
        else if (noiseGauge >= stage1Threshold)
            newStage = 1;

        if (newStage == currentStage)
            return;

        int oldStage = currentStage;
        currentStage = newStage;

        // 게이지 하락 시 행동 재실행 금지
        if (newStage <= oldStage)
            return;

        if (state == MaidState.Chase ||
            state == MaidState.Attack ||
            state == MaidState.Recovery)
            return;

        // 1단계와 2단계는 각각 한 번만 발동한다.
        // 게이지가 20% 이하에서 설정 시간 동안 유지되어야 다시 발동할 수 있다.
        if (newStage == 1)
        {
            if (stage1BehaviorTriggered)
                return;

            stage1BehaviorTriggered = true;
        }
        else if (newStage == 2)
        {
            if (stage2BehaviorTriggered)
                return;

            stage2BehaviorTriggered = true;
        }

        ApplyStageBehavior(newStage);
    }

    private void ApplyStageBehavior(int stage)
    {
        if (stage == 1)
        {
            StartNoisePause();
            return;
        }

        if (stage == 2)
        {
            StartGaze();
            return;
        }

        if (stage == 3)
        {
            StartInvestigation();
            return;
        }

        if (stage == 4)
            StartSoundChase();
    }

    // =====================================================
    // STAGE 1
    // =====================================================

    private void StartNoisePause()
    {
        state = MaidState.NoisePause;
        stateTimer = noisePauseDuration;

        agent.isStopped = true;
        agent.ResetPath();

        SetAnimation(idleState);

        if (debugMode)
            Debug.Log("[Senior Maid] 1단계: 소음 감지 후 잠시 정지", this);
    }

    private void UpdateNoisePause()
    {
        stateTimer -= Time.deltaTime;

        if (stateTimer <= 0f)
        {
            if (debugMode)
                Debug.Log("[Senior Maid] 1단계: 순찰 재개", this);

            ReturnToPatrol();
        }
    }

    // =====================================================
    // STAGE 2 - FIXED SOUND POSITION GAZE
    // =====================================================

    private void StartGaze()
    {
        state = MaidState.Gaze;
        stateTimer = gazeDuration;

        // 응시 시작 순간의 소음 위치를 고정
        gazeTargetPosition = lastSoundPosition;

        // 몸과 이동 정지
        agent.isStopped = true;
        agent.ResetPath();

        // 시작하자마자 소음 위치를 바라봄
        RotateHeadToward(gazeTargetPosition);

        SetAnimation(gazeState);

        if (debugMode)
            Debug.Log("[Senior Maid] 2단계: 소음 위치 응시 시작", this);
    }

    private void UpdateGaze()
    {
        // 응시 중 새로운 소음이 발생해도
        // 처음 저장한 위치만 계속 바라봄
        RotateHeadToward(gazeTargetPosition);

        stateTimer -= Time.deltaTime;

        if (stateTimer <= 0f)
        {
            if (debugMode)
                Debug.Log("[Senior Maid] 2단계: 응시 종료, 순찰 재개", this);

            ReturnToPatrol();
        }
    }

    // =====================================================
    // STAGE 3 - INVESTIGATION
    // =====================================================

    private void StartInvestigation()
    {
        state = MaidState.Investigate;

        agent.isStopped = false;
        agent.speed = investigateSpeed;

        if (TrySetSafeDestination(lastSoundPosition))
        {
            SetAnimation(moveState);
        }
        else
        {
            ReturnToPatrol();
        }

        if (debugMode)
            Debug.Log("[Senior Maid] 3단계: 소음 위치 확인", this);
    }

    private void UpdateInvestigate()
    {
        if (agent.pathPending)
            return;

        if (!agent.hasPath ||
            agent.pathStatus != NavMeshPathStatus.PathComplete)
        {
            ReturnToPatrol();
            return;
        }

        if (agent.remainingDistance <=
            Mathf.Max(agent.stoppingDistance, soundArrivalDistance))
        {
            if (debugMode)
                Debug.Log("[Senior Maid] 3단계: 플레이어 미발견, 순찰 재개", this);

            ReturnToPatrol();
        }
    }

    // =====================================================
    // STAGE 4 - EXPANDED VISION
    // =====================================================

    private void StartSoundChase()
    {
        state = MaidState.SoundChase;

        agent.isStopped = false;
        agent.speed = chaseSpeed;

        stage4VisionTimer = stage4VisionDuration;
        soundDestinationReached = false;

        if (TrySetSafeDestination(lastSoundPosition))
        {
            SetAnimation(chaseState);
        }
        else
        {
            ReturnToPatrol();
        }

        if (debugMode)
            Debug.Log("[Senior Maid] 4단계: 확대 시야 탐색 시작", this);
    }

    private void UpdateSoundChase()
    {
        // 확대 시야 시간 관리
        if (stage4VisionTimer > 0f)
        {
            stage4VisionTimer -= Time.deltaTime;

            if (stage4VisionTimer <= 0f)
            {
                stage4VisionTimer = 0f;

                if (debugMode)
                    Debug.Log("[Senior Maid] 확대 시야 종료", this);
            }
        }

        // 확대 시야 또는 기본 시야로 플레이어 확인
        Transform visible = FindVisiblePlayer();

        if (visible != null)
        {
            StartChase(visible);
            return;
        }

        if (!soundDestinationReached)
        {
            if (agent.pathPending)
                return;

            if (!agent.hasPath ||
                agent.pathStatus != NavMeshPathStatus.PathComplete)
            {
                ReturnToPatrol();
                return;
            }

            if (agent.remainingDistance <=
                Mathf.Max(agent.stoppingDistance, soundArrivalDistance))
            {
                soundDestinationReached = true;

                // 소음 위치에 도착하면 그 자리에서 탐색
                agent.isStopped = true;
                agent.ResetPath();

                if (debugMode)
                    Debug.Log("[Senior Maid] 소음 위치 도착: 주변 탐색", this);
            }
        }

        // 확대 시야 시간이 끝난 뒤에도 기본 시야로 확인
        // 기본 시야에서도 플레이어가 없으면 순찰 복귀
        if (soundDestinationReached && stage4VisionTimer <= 0f)
        {
            ReturnToPatrol();
        }
    }

    // =====================================================
    // REAL VISION CHASE
    // =====================================================

    private void StartChase(Transform target)
    {
        if (target == null)
            return;

        targetPlayer = target;
        lastKnownPlayerPosition = target.position;

        state = MaidState.Chase;
        destinationTimer = 0f;
        waiting = false;

        agent.isStopped = false;
        agent.speed = chaseSpeed;
        agent.ResetPath();

        SetAnimation(chaseState);

        if (debugMode)
            Debug.Log("[Senior Maid] 플레이어 발견! 실제 추격 시작", this);
    }

    private void UpdateChase()
    {
        if (targetPlayer == null ||
            !targetPlayer.gameObject.activeInHierarchy ||
            !IsValidMaidPosition(targetPlayer.position))
        {
            BeginLastPositionSearch();
            return;
        }

        if (!CanSeePlayer(targetPlayer))
        {
            BeginLastPositionSearch();
            return;
        }

        lastKnownPlayerPosition = targetPlayer.position;

        if (Vector3.Distance(transform.position, targetPlayer.position)
            <= attackRange)
        {
            StartAttack();
            return;
        }

        destinationTimer -= Time.deltaTime;

        if (destinationTimer <= 0f)
        {
            if (!TrySetSafeDestination(targetPlayer.position))
            {
                BeginLastPositionSearch();
                return;
            }

            destinationTimer = chaseUpdateInterval;
        }

        SetAnimation(chaseState);
    }

    private void BeginLastPositionSearch()
    {
        targetPlayer = null;

        state = MaidState.Investigate;

        agent.isStopped = false;
        agent.speed = investigateSpeed;

        if (!TrySetSafeDestination(lastKnownPlayerPosition))
        {
            ReturnToPatrol();
            return;
        }

        if (debugMode)
            Debug.Log("[Senior Maid] 시야 상실: 마지막 확인 위치 수색", this);

        SetAnimation(moveState);
    }

    // =====================================================
    // PATROL
    // =====================================================

    private void UpdatePatrol()
    {
        if (agent.pathPending)
            return;

        if (agent.hasPath &&
            agent.remainingDistance >
            agent.stoppingDistance + 0.2f)
            return;

        if (isDetouring)
        {
            isDetouring = false;

            if (TrySetSafeDestination(originalDestination))
            {
                SetAnimation(moveState);
                return;
            }
        }

        if (!waiting)
        {
            waiting = true;
            waitTimer = waypointWaitTime;

            agent.isStopped = true;
            SetAnimation(idleState);
            return;
        }

        waitTimer -= Time.deltaTime;

        if (waitTimer <= 0f)
        {
            waiting = false;
            SelectRandomWaypoint();
        }
    }

    private void SelectRandomWaypoint()
    {
        if (waypoints == null || waypoints.Length == 0)
            return;

        List<int> candidates = new List<int>();

        for (int i = 0; i < waypoints.Length; i++)
        {
            if (waypoints[i] == null)
                continue;

            if (waypoints.Length > 1 &&
                i == previousWaypointIndex)
                continue;

            candidates.Add(i);
        }

        while (candidates.Count > 0)
        {
            int index = Random.Range(0, candidates.Count);
            int selected = candidates[index];
            candidates.RemoveAt(index);

            Vector3 destination = waypoints[selected].position;

            if (!IsValidMaidPosition(destination))
                continue;

            if (!TrySetSafeDestination(destination))
                continue;

            previousWaypointIndex = selected;
            state = MaidState.Patrol;

            agent.speed = patrolSpeed;
            agent.isStopped = false;

            SetAnimation(moveState);
            return;
        }

        if (debugArea)
            Debug.LogWarning("[Senior Maid] 안전한 순찰 Waypoint를 찾지 못했습니다.", this);

        agent.isStopped = true;
        SetAnimation(idleState);
    }

    private void ReturnToPatrol()
    {
        state = MaidState.Patrol;

        targetPlayer = null;
        waiting = false;
        isDetouring = false;
        destinationTimer = 0f;
        stage4VisionTimer = 0f;
        soundDestinationReached = false;

        agent.isStopped = false;
        agent.speed = patrolSpeed;
        agent.ResetPath();

        SelectRandomWaypoint();
    }

    // =====================================================
    // FORBIDDEN AREA PATH AVOIDANCE
    // =====================================================

    private bool TrySetSafeDestination(Vector3 destination)
    {
        if (!IsValidMaidPosition(destination))
            return false;

        if (!NavMesh.SamplePosition(
            destination,
            out NavMeshHit hit,
            sampleRadius,
            agent.areaMask))
            return false;

        destination = hit.position;

        if (!IsValidMaidPosition(destination))
            return false;

        if (PathCrossesForbiddenArea(destination))
        {
            if (!TryFindForbiddenAreaDetour(destination, out Vector3 detour))
            {
                if (debugArea)
                    Debug.LogWarning("[Senior Maid] 금지 구역 우회 경로를 찾지 못했습니다.", this);

                return false;
            }

            originalDestination = destination;
            isDetouring = true;

            return agent.SetDestination(detour);
        }

        isDetouring = false;
        return agent.SetDestination(destination);
    }

    private bool PathCrossesForbiddenArea(Vector3 destination)
    {
        NavMeshPath path = new NavMeshPath();

        if (!agent.CalculatePath(destination, path) ||
            path.status != NavMeshPathStatus.PathComplete)
            return true;

        return PathCrossesForbiddenAreas(path);
    }

    private bool PathCrossesForbiddenAreas(NavMeshPath path)
    {
        if (path == null || path.corners == null)
            return true;

        foreach (BoxCollider area in forbiddenAreas)
        {
            if (area == null || !area.enabled)
                continue;

            GetForbiddenRect(
                area,
                out float minX, out float maxX,
                out float minZ, out float maxZ);

            Vector3[] corners = path.corners;

            for (int i = 0; i < corners.Length - 1; i++)
            {
                Vector3 a =
                    area.transform.InverseTransformPoint(corners[i]);

                Vector3 b =
                    area.transform.InverseTransformPoint(corners[i + 1]);

                float length = Vector2.Distance(
                    new Vector2(a.x, a.z),
                    new Vector2(b.x, b.z));

                int steps = Mathf.Max(
                    1,
                    Mathf.CeilToInt(length / 0.15f));

                for (int j = 0; j <= steps; j++)
                {
                    float t = j / (float)steps;

                    float x = Mathf.Lerp(a.x, b.x, t);
                    float z = Mathf.Lerp(a.z, b.z, t);

                    if (x >= minX && x <= maxX &&
                        z >= minZ && z <= maxZ)
                        return true;
                }
            }
        }

        return false;
    }

    private void GetForbiddenRect(
        BoxCollider area,
        out float minX,
        out float maxX,
        out float minZ,
        out float maxZ)
    {
        Vector3 center = area.center;
        Vector3 half = area.size * 0.5f;
        Vector3 scale = area.transform.lossyScale;

        float paddingX =
            forbiddenAreaPadding /
            Mathf.Max(0.001f, Mathf.Abs(scale.x));

        float paddingZ =
            forbiddenAreaPadding /
            Mathf.Max(0.001f, Mathf.Abs(scale.z));

        float agentPadding = agent.radius + 0.35f;

        paddingX += agentPadding /
            Mathf.Max(0.001f, Mathf.Abs(scale.x));

        paddingZ += agentPadding /
            Mathf.Max(0.001f, Mathf.Abs(scale.z));

        minX = center.x - half.x - paddingX;
        maxX = center.x + half.x + paddingX;

        minZ = center.z - half.z - paddingZ;
        maxZ = center.z + half.z + paddingZ;
    }

    private bool TryFindForbiddenAreaDetour(
        Vector3 destination,
        out Vector3 bestPoint)
    {
        bestPoint = Vector3.zero;

        float shortest = float.PositiveInfinity;
        bool found = false;

        foreach (BoxCollider area in forbiddenAreas)
        {
            if (area == null || !area.enabled)
                continue;

            GetForbiddenRect(
                area,
                out float minX, out float maxX,
                out float minZ, out float maxZ);

            float midX = (minX + maxX) * 0.5f;
            float midZ = (minZ + maxZ) * 0.5f;

            Vector3[] candidates =
            {
                new Vector3(minX, 0, minZ),
                new Vector3(minX, 0, maxZ),
                new Vector3(maxX, 0, minZ),
                new Vector3(maxX, 0, maxZ),
                new Vector3(minX, 0, midZ),
                new Vector3(maxX, 0, midZ),
                new Vector3(midX, 0, minZ),
                new Vector3(midX, 0, maxZ)
            };

            foreach (Vector3 local in candidates)
            {
                Vector3 world = area.transform.TransformPoint(local);
                world.y = transform.position.y;

                if (!NavMesh.SamplePosition(
                    world,
                    out NavMeshHit hit,
                    detourSampleRadius,
                    agent.areaMask))
                    continue;

                Vector3 point = hit.position;

                if (!IsValidMaidPosition(point))
                    continue;

                NavMeshPath first = new NavMeshPath();
                NavMeshPath second = new NavMeshPath();

                if (!NavMesh.CalculatePath(
                    transform.position,
                    point,
                    agent.areaMask,
                    first))
                    continue;

                if (first.status != NavMeshPathStatus.PathComplete ||
                    PathCrossesForbiddenAreas(first))
                    continue;

                if (!NavMesh.CalculatePath(
                    point,
                    destination,
                    agent.areaMask,
                    second))
                    continue;

                if (second.status != NavMeshPathStatus.PathComplete ||
                    PathCrossesForbiddenAreas(second))
                    continue;

                float total =
                    GetPathLength(first) + GetPathLength(second);

                if (total < shortest)
                {
                    shortest = total;
                    bestPoint = point;
                    found = true;
                }
            }
        }

        return found;
    }

    private float GetPathLength(NavMeshPath path)
    {
        float length = 0f;
        Vector3[] corners = path.corners;

        for (int i = 1; i < corners.Length; i++)
            length += Vector3.Distance(corners[i - 1], corners[i]);

        return length;
    }

    // =====================================================
    // PLAYER VISION
    // =====================================================

    private Transform FindVisiblePlayer()
    {
        Transform closest = null;

        bool expandedVision =
            state == MaidState.SoundChase && stage4VisionTimer > 0f;

        float currentRange = expandedVision
            ? stage4VisionRange
            : detectionRange;

        float closestDistance = currentRange;

        foreach (Transform player in players)
        {
            if (player == null || !player.gameObject.activeInHierarchy)
                continue;

            // 활동 가능 구역 및 집사 전용 구역 제한은 그대로 유지한다.
            if (!IsValidMaidPosition(player.position))
            {
                if (debugMode)
                    Debug.Log($"[Senior Maid] 플레이어 감지 제외: 활동/금지 구역 판정 실패 ({player.name})", this);
                continue;
            }

            float verticalDifference =
                Mathf.Abs(transform.position.y - player.position.y);

            if (verticalDifference > maxVerticalDifference)
            {
                if (debugMode)
                    Debug.Log($"[Senior Maid] 플레이어 감지 제외: 높이 차이 {verticalDifference:F2}m ({player.name})", this);
                continue;
            }

            float distance = Vector3.Distance(transform.position, player.position);
            if (distance > closestDistance)
                continue;

            if (!CanSeePlayer(player))
                continue;

            closestDistance = distance;
            closest = player;
        }

        return closest;
    }

    private bool CanSeePlayer(Transform target)
    {
        if (target == null || !target.gameObject.activeInHierarchy)
            return false;

        if (!IsValidMaidPosition(target.position))
            return false;

        Vector3 origin = transform.position + Vector3.up * eyeHeight;
        Vector3 targetPoint = target.position + Vector3.up * playerHeight;
        Vector3 direction = targetPoint - origin;
        float distance = direction.magnitude;

        bool expanded =
            state == MaidState.SoundChase && stage4VisionTimer > 0f;

        float currentRange = expanded ? stage4VisionRange : detectionRange;

        if (distance <= 0.001f || distance > currentRange)
            return false;

        // 평상시에는 정면 시야각을 적용한다.
        // 4단계 확대 시야 5초 동안은 각도 검사를 완전히 생략하여 360도 감지한다.
        if (!expanded)
        {
            Vector3 horizontalDirection = target.position - transform.position;
            horizontalDirection.y = 0f;

            Vector3 forward = transform.forward;
            forward.y = 0f;

            if (horizontalDirection.sqrMagnitude < 0.001f ||
                forward.sqrMagnitude < 0.001f)
                return false;

            float angle = Vector3.Angle(
                forward.normalized,
                horizontalDirection.normalized);

            if (angle > fieldOfViewAngle * 0.5f)
                return false;
        }

        // NavMeshWall 레이어만 시야 차단 대상으로 검사한다.
        // 가구, 장식물, 플레이어 등 다른 레이어의 Collider는 무시한다.
        bool blockedByWall = Physics.Raycast(
            origin,
            direction.normalized,
            distance,
            visionBlockerMask,
            QueryTriggerInteraction.Ignore);

        if (blockedByWall)
        {
            if (debugMode)
                Debug.Log($"[Senior Maid] 시야 차단: NavMeshWall / 대상: {target.name}", this);

            return false;
        }

        return true;
    }

    // =====================================================
    // ATTACK
    // =====================================================

    private void StartAttack()
    {
        if (targetPlayer == null)
            return;

        state = MaidState.Attack;
        attackTimer = attackAnimationDuration;
        hasAppliedDamage = false;

        agent.isStopped = true;
        agent.ResetPath();

        SetAnimation(attackState);
    }

    private void UpdateAttack()
    {
        attackTimer -= Time.deltaTime;

        float elapsed =
            attackAnimationDuration - attackTimer;

        if (!hasAppliedDamage && elapsed >= attackHitTime)
            ApplyAttackDamage();

        if (attackTimer <= 0f)
        {
            state = MaidState.Recovery;
            stateTimer = attackRecoveryDuration;

            SetAnimation(recoveryState);
        }
    }

    private void ApplyAttackDamage()
    {
        if (targetPlayer == null ||
            !targetPlayer.gameObject.activeInHierarchy)
            return;

        if (!IsValidMaidPosition(targetPlayer.position) ||
            Vector3.Distance(transform.position, targetPlayer.position)
            > attackRange)
        {
            hasAppliedDamage = true;
            return;
        }

        PlayerStatus status =
            targetPlayer.GetComponentInParent<PlayerStatus>();

        if (status == null)
        {
            hasAppliedDamage = true;
            Debug.LogWarning("[Senior Maid] PlayerStatus를 찾지 못했습니다.", this);
            return;
        }

        hasAppliedDamage = true;
        status.RPC_TakeDamage(attackDamage);
    }

    private void UpdateRecovery()
    {
        stateTimer -= Time.deltaTime;

        if (stateTimer > 0f)
            return;

        Transform visible = FindVisiblePlayer();

        if (visible != null)
        {
            StartChase(visible);
            return;
        }

        BeginLastPositionSearch();
    }

    // =====================================================
    // HEAD ROTATION
    // =====================================================

    private void RotateHeadToward(Vector3 position)
    {
        if (headPivot == null)
            return;

        Vector3 direction = position - headPivot.position;

        if (direction.sqrMagnitude < 0.001f)
            return;

        Quaternion rotation =
            Quaternion.LookRotation(direction.normalized);

        headPivot.rotation = Quaternion.RotateTowards(
            headPivot.rotation,
            rotation,
            gazeTurnSpeed * Time.deltaTime);
    }

    // =====================================================
    // ANIMATION
    // =====================================================

    private void SetAnimation(int value)
    {
        if (animator == null ||
            string.IsNullOrEmpty(animatorStateParameter))
            return;

        int hash = Animator.StringToHash(animatorStateParameter);

        if (animator.GetInteger(hash) != value)
            animator.SetInteger(hash, value);
    }

    // =====================================================
    // DEBUG
    // =====================================================

    private void OnDrawGizmosSelected()
    {
        if (activeAreas != null)
        {
            Gizmos.color = Color.green;

            foreach (BoxCollider area in activeAreas)
            {
                if (area == null)
                    continue;

                Gizmos.matrix = area.transform.localToWorldMatrix;
                Gizmos.DrawWireCube(area.center, area.size);
            }
        }

        if (forbiddenAreas != null)
        {
            Gizmos.color = Color.red;

            foreach (BoxCollider area in forbiddenAreas)
            {
                if (area == null)
                    continue;

                Gizmos.matrix = area.transform.localToWorldMatrix;
                Gizmos.DrawWireCube(area.center, area.size);
            }
        }

        Gizmos.matrix = Matrix4x4.identity;

        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, walkSoundRange);

        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, runSoundRange);

        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, detectionRange);

        Vector3 left = Quaternion.Euler(
            0f, -fieldOfViewAngle * 0.5f, 0f) * transform.forward;

        Vector3 right = Quaternion.Euler(
            0f, fieldOfViewAngle * 0.5f, 0f) * transform.forward;

        Gizmos.DrawRay(transform.position, left * detectionRange);
        Gizmos.DrawRay(transform.position, right * detectionRange);
    }
}
