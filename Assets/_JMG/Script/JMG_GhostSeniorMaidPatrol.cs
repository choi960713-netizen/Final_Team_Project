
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
    private bool noiseGaugeLocked;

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
    [SerializeField] private float gazeDuration = 8f;
    [SerializeField] private float gazeTurnSpeed = 40f;
    [SerializeField, Min(0f)] private float gazeTargetHoldDuration = 0.25f;
    [SerializeField] private string gazeHoldAnimatorState = "Base Layer.Holding Walk";
    [Tooltip("모델에서 얼굴 정면을 향하는 Head 본의 로컬 축")]
    [SerializeField] private Vector3 headFaceAxis = Vector3.left;

    [Header("Stage Retrigger Protection")]
    [SerializeField] private float stage1ResetThreshold = 20f;
    [SerializeField] private float stage2ResetThreshold = 40f;
    [SerializeField] private float stage3ResetThreshold = 65f;
    [SerializeField] private float stageBehaviorResetDuration = 3f;

    private bool stage1BehaviorTriggered;
    private bool stage2BehaviorTriggered;
    private bool stage3BehaviorTriggered;

    private float stage1ResetTimer;
    private float stage2ResetTimer;
    private float stage3ResetTimer;

    [Header("Stage 3 - Investigation")]
    [SerializeField] private float investigateSpeed = 2.8f;
    [SerializeField] private float soundArrivalDistance = 1.2f;

    [Header("Stage 4 - Expanded Vision")]
    [SerializeField] private float chaseSpeed = 4.5f;
    [SerializeField] private float stage4VisionRange = 10f;
    [SerializeField] private float stage4VisionDuration = 5f;

    [Header("Player Vision")]
    [Tooltip("순찰 중 정면 시야 감지 거리")]
    [SerializeField] private float detectionRange = 5f;
    [Tooltip("순찰 중 플레이어가 아주 가까이 있을 때 방향과 관계없이 감지하는 인기척 거리")]
    [SerializeField] private float proximity360Range = 2f;
    [Tooltip("실제 추격 중 방향과 관계없이 플레이어를 감지하는 360도 감지 거리")]
    [SerializeField] private float chaseVisionRange = 12f;
    [SerializeField, Range(5f, 180f)]
    private float fieldOfViewAngle = 50f;
    [SerializeField] private float eyeHeight = 1.5f;
    [SerializeField] private float playerHeight = 1f;
    [SerializeField] private float maxVerticalDifference = 3f;
    [SerializeField] private float chaseUpdateInterval = 0.2f;

    [Header("Chase Memory")]
    [Tooltip("플레이어를 시야에서 놓친 뒤 추격을 종료하기까지의 시간")]
    [SerializeField] private float chaseLostSightDuration = 1.5f;

    [Header("Vision Blocker")]
    // Unity Layer 7: NavMeshWall
    [SerializeField] private LayerMask visionBlockerMask = 1 << 7;

    [Header("Attack")]
    [SerializeField] private float attackRange = 2f;
    [SerializeField] private float attackAnimationDuration = 5.133f;
    [SerializeField] private float attackGrabTime = 0.12f;
    [SerializeField] private float attackHitTime = 4.7f;
    [SerializeField] private float attackRecoveryDuration = 1.2f;
    [Tooltip("양손 중앙에 맞출 플레이어 허리 위치의 추가 오프셋 (선임메이드 Animator 기준)")]
    [SerializeField] private Vector3 attackGrabPointLocalOffset;

    [Header("Animation")]
    [SerializeField] private Animator animator;
    [SerializeField] private string animatorStateParameter = "GhostState";
    [SerializeField] private string walkingParameter = "IsWalking";
    [SerializeField] private string chasingParameter = "IsChasing";
    [SerializeField] private string attackTriggerParameter = "Attack";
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
    private float chaseLostSightTimer;
    private bool targetCurrentlyVisible;

    private bool waiting;
    private bool hasAppliedDamage;
    private bool isDetouring;
    private bool soundDestinationReached;
    private float soundPathRetryTimer;

    private int currentStage;
    private int previousWaypointIndex = -1;
    private int lastLoggedGauge = -1;

    private Transform targetPlayer;
    private Transform runtimeGrabPoint;
    private Transform leftHand;
    private Transform rightHand;
    private Transform grabbedPlayerHips;
    private PlayerMovement grabbedPlayer;

    private Transform headLookTarget;
    private Quaternion headRestLocalRotation;
    private Quaternion headGazeBaseWorldRotation;
    private float headGazeYaw;
    private float gazeTargetYaw;
    private float gazeReturnStartTime;
    private float gazeElapsed;
    private bool restoreHeadPose;
    private bool headGazeDebugLogged;
    private bool gazePoseFrozen;
    private float animatorSpeedBeforeGazeHold = 1f;

    [Networked] private NetworkBool IsHeadGazing { get; set; }
    [Networked] private Vector3 NetworkGazeTarget { get; set; }

    private Vector3 lastSoundPosition;
    private Vector3 gazeTargetPosition;
    private Vector3 lastKnownPlayerPosition;
    private Vector3 originalDestination;

    public float CurrentNoiseGauge => noiseGauge;
    public int CurrentStage => currentStage;

    public override void Spawned()
    {
        agent = GetComponent<NavMeshAgent>();

        if (animator == null)
            animator = GetComponentInChildren<Animator>(true);

        if (animator != null)
        {
            animator.applyRootMotion = false;

            if (headPivot == null && animator.avatar != null && animator.avatar.isHuman)
                headPivot = animator.GetBoneTransform(HumanBodyBones.Head);

            if (headPivot == null)
                headPivot = FindHeadPivotByName(animator.transform);

            SetupHeadLookTarget();
        }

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

        if (animator != null && animator.avatar != null && animator.avatar.isHuman)
        {
            leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);

            if (leftHand != null && rightHand != null)
            {
                GameObject grabAnchor = new GameObject("SeniorMaid_GrabAnchor");
                runtimeGrabPoint = grabAnchor.transform;
                runtimeGrabPoint.SetParent(transform, false);
                UpdateAttackGrabAnchor();
            }
            else
            {
                Debug.LogWarning("[Senior Maid] 양손 본을 찾지 못해 플레이어 그랩 포인트를 만들 수 없습니다.", this);
            }
        }

        agent.speed = patrolSpeed;
        agent.acceleration = 8f;
        agent.angularSpeed = 240f;
        agent.stoppingDistance = 0.2f;

        SelectRandomWaypoint();
    }

    private void LateUpdate()
    {
        // Fusion Spawned() 전에는 Networked 프로퍼티를 읽을 수 없다.
        if (Object == null || !Object.IsValid)
            return;

        if (grabbedPlayer != null)
            UpdateAttackGrabAnchor();

        if (animator != null && IsHeadGazing && !gazePoseFrozen)
        {
            int holdStateHash = Animator.StringToHash(gazeHoldAnimatorState);
            if (animator.HasState(0, holdStateHash))
            {
                animatorSpeedBeforeGazeHold = animator.speed;
                animator.Play(holdStateHash, 0, 0f);
                animator.Update(0f);

                if (headLookTarget != null)
                    headLookTarget.position = NetworkGazeTarget;

                if (headPivot != null)
                {
                    headRestLocalRotation = headPivot.localRotation;
                    headGazeBaseWorldRotation = headPivot.rotation;
                    headGazeYaw = 0f;
                    restoreHeadPose = true;

                    Vector3 initialLookDirection =
                        headLookTarget.position - headPivot.position;
                    initialLookDirection.y = 0f;
                    Vector3 initialFaceDirection =
                        headGazeBaseWorldRotation * headFaceAxis.normalized;
                    initialFaceDirection.y = 0f;

                    gazeTargetYaw = initialLookDirection.sqrMagnitude > 0.0001f &&
                                    initialFaceDirection.sqrMagnitude > 0.0001f
                        ? Vector3.SignedAngle(
                            initialFaceDirection.normalized,
                            initialLookDirection.normalized,
                            Vector3.up)
                        : 0f;

                    float oneWayTurnDuration =
                        Mathf.Abs(gazeTargetYaw) / Mathf.Max(1f, gazeTurnSpeed);
                    stateTimer = Mathf.Max(
                        gazeDuration,
                        oneWayTurnDuration * 2f + gazeTargetHoldDuration);
                    gazeReturnStartTime =
                        stateTimer - oneWayTurnDuration;
                    gazeElapsed = 0f;
                }

                animator.speed = 0f;
                gazePoseFrozen = true;
            }
            else
            {
                Debug.LogWarning(
                    $"[Senior Maid] 2단계 홀드 Animator 상태를 찾지 못했습니다: {gazeHoldAnimatorState}",
                    this);
            }
        }
        else if (animator != null && !IsHeadGazing && gazePoseFrozen)
        {
            animator.speed = animatorSpeedBeforeGazeHold;
            gazePoseFrozen = false;
        }

        if (headPivot == null)
            return;

        if (IsHeadGazing && headLookTarget != null)
        {
            headLookTarget.position = NetworkGazeTarget;
            Vector3 toTarget = headLookTarget.position - headPivot.position;
            toTarget.y = 0f;

            Vector3 baseFaceDirection =
                headGazeBaseWorldRotation * headFaceAxis.normalized;
            baseFaceDirection.y = 0f;

            if (toTarget.sqrMagnitude > 0.0001f &&
                baseFaceDirection.sqrMagnitude > 0.0001f)
            {
                if (debugMode && !headGazeDebugLogged)
                {
                    Debug.Log(
                        $"[Senior Maid] Head yaw 확인: 본={headPivot.name}, 타겟={headLookTarget.position}, 기본 얼굴방향={baseFaceDirection.normalized}, 요청각={gazeTargetYaw:F1}도",
                        this);
                    headGazeDebugLogged = true;
                }

                gazeElapsed += Time.deltaTime;
                float rotationTargetYaw =
                    gazeElapsed >= gazeReturnStartTime ? 0f : gazeTargetYaw;

                // Animator가 매 프레임 홀드 포즈를 다시 써도 기본 포즈 기준 누적 회전을 재적용한다.
                headGazeYaw = Mathf.MoveTowardsAngle(
                    headGazeYaw,
                    rotationTargetYaw,
                    gazeTurnSpeed * Time.deltaTime);
                headPivot.rotation =
                    Quaternion.AngleAxis(headGazeYaw, Vector3.up) *
                    headGazeBaseWorldRotation;
            }

            restoreHeadPose = true;
        }
        else if (restoreHeadPose)
        {
            headPivot.localRotation = headRestLocalRotation;
            restoreHeadPose = false;
        }
    }

    private void Update()
    {
        if (!HasStateAuthority || agent == null ||
            !agent.enabled || !agent.isOnNavMesh)
            return;

        UpdatePlayerList();

        // 시야로 플레이어를 먼저 발견하면 같은 프레임부터 소음 게이지를 멈춘다.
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

        UpdateNoiseGauge();

        // 추격, 공격, 회복 상태 전체에서 시야 상실 시간을 계산한다.
        // 공격/회복 애니메이션 중에도 1.5초 타이머가 멈추지 않는다.
        if (state == MaidState.Chase ||
            state == MaidState.Recovery)
        {
            if (!UpdateChaseVisibility())
                return;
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
        // 단계 행동이 시작되면 순찰을 재개할 때까지 게이지를 고정한다.
        // 1단계 정지, 2단계 응시, 3단계 소음 위치 이동,
        // 4단계 소음 위치 이동/탐색, 실제 추격/공격/회복 모두 포함한다.
        // 게이지는 Patrol 상태로 돌아온 뒤 다시 증가하거나 감소한다.
        if (state != MaidState.Patrol)
            return;

        // 100% 도달 후에는 추격 시스템이 종료될 때까지 100%로 잠근다.
        // 잠금 중에는 게이지 감소 및 별도 해제 조건을 적용하지 않는다.
        if (noiseGaugeLocked)
        {
            noiseGauge = 100f;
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

            if (debugMode)
                Debug.Log("[Senior Maid] 100% 도달: 게이지 100% 잠금, 4단계 추격 시작", this);
        }

        UpdateStage();
        UpdateGaugeDebug();
    }

    private void UpdateStageBehaviorReset()
    {
        // 각 단계의 재발동 조건을 독립적으로 관리한다.
        // 기준 이하에서 3초 유지해야 해당 단계만 다시 활성화된다.

        if (stage1BehaviorTriggered)
        {
            if (noiseGauge <= stage1ResetThreshold)
            {
                stage1ResetTimer += Time.deltaTime;

                if (stage1ResetTimer >= stageBehaviorResetDuration)
                {
                    stage1BehaviorTriggered = false;
                    stage1ResetTimer = 0f;

                    if (debugMode)
                        Debug.Log("[Senior Maid] 1단계 재활성화 가능: 게이지 20% 이하 3초 유지", this);
                }
            }
            else
            {
                stage1ResetTimer = 0f;
            }
        }
        else
        {
            stage1ResetTimer = 0f;
        }

        if (stage2BehaviorTriggered)
        {
            if (noiseGauge <= stage2ResetThreshold)
            {
                stage2ResetTimer += Time.deltaTime;

                if (stage2ResetTimer >= stageBehaviorResetDuration)
                {
                    stage2BehaviorTriggered = false;
                    stage2ResetTimer = 0f;

                    if (debugMode)
                        Debug.Log("[Senior Maid] 2단계 재활성화 가능: 게이지 40% 이하 3초 유지", this);
                }
            }
            else
            {
                stage2ResetTimer = 0f;
            }
        }
        else
        {
            stage2ResetTimer = 0f;
        }

        if (stage3BehaviorTriggered)
        {
            if (noiseGauge <= stage3ResetThreshold)
            {
                stage3ResetTimer += Time.deltaTime;

                if (stage3ResetTimer >= stageBehaviorResetDuration)
                {
                    stage3BehaviorTriggered = false;
                    stage3ResetTimer = 0f;

                    if (debugMode)
                        Debug.Log("[Senior Maid] 3단계 재활성화 가능: 게이지 65% 이하 3초 유지", this);
                }
            }
            else
            {
                stage3ResetTimer = 0f;
            }
        }
        else
        {
            stage3ResetTimer = 0f;
        }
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

        // 각 단계는 최초 1회 발동하며, 단계별 재활성화 기준을
        // 3초간 만족한 경우에만 다시 발동할 수 있다.
        if (newStage == 1)
        {
            if (stage1BehaviorTriggered)
                return;

            stage1BehaviorTriggered = true;
            stage1ResetTimer = 0f;
        }
        else if (newStage == 2)
        {
            if (stage2BehaviorTriggered)
                return;

            stage2BehaviorTriggered = true;
            stage2ResetTimer = 0f;
        }
        else if (newStage == 3)
        {
            if (stage3BehaviorTriggered)
                return;

            stage3BehaviorTriggered = true;
            stage3ResetTimer = 0f;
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
        gazeElapsed = 0f;
        gazeTargetYaw = 0f;
        gazeReturnStartTime = 0f;

        // 응시 시작 순간의 소음 위치를 고정
        gazeTargetPosition = lastSoundPosition;
        NetworkGazeTarget = gazeTargetPosition;
        headGazeDebugLogged = false;
        IsHeadGazing = true;

        // 몸과 이동 정지
        agent.isStopped = true;
        agent.ResetPath();

        // 2단계에서만 Walk 상태의 0초 포즈를 홀드해 정지 자세를 만든다.
        SetAnimation(moveState);

        if (debugMode)
            Debug.Log("[Senior Maid] 2단계: 소음 위치 응시 시작", this);
    }

    private void UpdateGaze()
    {
        // 응시 중 새로운 소음이 발생해도 처음 저장한 위치만 계속 바라본다.
        // 실제 Head 회전은 Animator 평가 이후 LateUpdate에서 적용한다.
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
        IsHeadGazing = false;
        state = MaidState.Investigate;

        agent.isStopped = false;
        agent.speed = investigateSpeed;
        soundDestinationReached = false;
        soundPathRetryTimer = 0f;

        if (TrySetSafeDestination(lastSoundPosition))
        {
            // 75% 단계는 소음 위치까지 걷는다.
            SetAnimation(moveState);
        }
        else
        {
            // 경로를 한 번 설정하지 못해도 행동을 취소하지 않는다.
            // UpdateInvestigate에서 목적지 설정을 재시도한다.
            agent.isStopped = true;
            SetAnimation(idleState);
        }

        if (debugMode)
            Debug.Log("[Senior Maid] 3단계: 소음 위치까지 도보 이동 시작 (게이지 고정)", this);
    }

    private void UpdateInvestigate()
    {
        if (agent.pathPending)
            return;

        bool validPath =
            agent.hasPath &&
            agent.pathStatus == NavMeshPathStatus.PathComplete;

        if (!validPath)
        {
            soundPathRetryTimer -= Time.deltaTime;

            if (soundPathRetryTimer <= 0f)
            {
                soundPathRetryTimer = 0.5f;
                agent.isStopped = false;

                if (TrySetSafeDestination(lastSoundPosition))
                {
                    agent.speed = investigateSpeed;
                    SetAnimation(moveState);

                    if (debugMode)
                        Debug.Log("[Senior Maid] 75% 소음 위치 경로 재설정 성공", this);
                }
                else
                {
                    agent.isStopped = true;
                    SetAnimation(idleState);

                    if (debugMode)
                        Debug.LogWarning("[Senior Maid] 75% 소음 위치 경로 재설정 실패: 재시도 대기", this);
                }
            }

            return;
        }

        if (agent.remainingDistance <=
            Mathf.Max(agent.stoppingDistance, soundArrivalDistance))
        {
            agent.isStopped = true;
            agent.ResetPath();

            if (debugMode)
                Debug.Log("[Senior Maid] 75% 소음 위치 도착: 순찰 재개", this);

            // 75% 단계는 실제 플레이어 추격이 아니므로 게이지를 초기화하지 않는다.
            // 순찰 재개 후 게이지 변화 및 단계 재활성화 판정이 다시 시작된다.
            ReturnToPatrol();
        }
    }

    // =====================================================
    // STAGE 4 - EXPANDED VISION
    // =====================================================

    private void StartSoundChase()
    {
        IsHeadGazing = false;
        state = MaidState.SoundChase;

        agent.isStopped = false;
        agent.speed = chaseSpeed;

        // 100% 단계의 탐색 시간은 소음 위치에 도착한 뒤부터 시작한다.
        stage4VisionTimer = 0f;
        soundDestinationReached = false;
        soundPathRetryTimer = 0f;

        if (TrySetSafeDestination(lastSoundPosition))
        {
            // 100% 단계는 소음 위치까지 Chase 애니메이션으로 이동한다.
            SetAnimation(chaseState);
        }
        else
        {
            // 경로 설정 실패만으로 100% 상태를 초기화하거나 순찰로 돌리지 않는다.
            agent.isStopped = true;
            SetAnimation(idleState);
        }

        if (debugMode)
            Debug.Log("[Senior Maid] 100%: 소음 위치까지 추격 이동 시작 (게이지 100% 고정)", this);
    }

    private void UpdateSoundChase()
    {
        // 소음 위치에 도착한 이후에만 확대 시야 탐색 시간을 계산한다.
        if (soundDestinationReached && stage4VisionTimer > 0f)
        {
            stage4VisionTimer -= Time.deltaTime;

            if (stage4VisionTimer <= 0f)
                stage4VisionTimer = 0f;
        }

        // 이동 중에도 플레이어를 발견하면 실제 플레이어 추격으로 전환한다.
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

            bool validPath =
                agent.hasPath &&
                agent.pathStatus == NavMeshPathStatus.PathComplete;

            if (!validPath)
            {
                // 목적지 경로가 없더라도 100% 상태를 유지하고 재시도한다.
                soundPathRetryTimer -= Time.deltaTime;

                if (soundPathRetryTimer <= 0f)
                {
                    soundPathRetryTimer = 0.5f;
                    agent.isStopped = false;

                    if (TrySetSafeDestination(lastSoundPosition))
                    {
                        agent.speed = chaseSpeed;
                        SetAnimation(chaseState);

                        if (debugMode)
                            Debug.Log("[Senior Maid] 100% 소음 위치 경로 재설정 성공", this);
                    }
                    else
                    {
                        agent.isStopped = true;
                        SetAnimation(idleState);

                        if (debugMode)
                            Debug.LogWarning("[Senior Maid] 100% 소음 위치 경로 재설정 실패: 재시도 대기", this);
                    }
                }

                return;
            }

            if (agent.remainingDistance <=
                Mathf.Max(agent.stoppingDistance, soundArrivalDistance))
            {
                soundDestinationReached = true;
                stage4VisionTimer = stage4VisionDuration;

                agent.isStopped = true;
                agent.ResetPath();
                SetAnimation(idleState);

                if (debugMode)
                    Debug.Log("[Senior Maid] 100% 소음 위치 도착: 해당 위치에서 플레이어 탐색 시작", this);
            }

            return;
        }

        // 소음 위치에 도착한 뒤 탐색 시간이 끝났을 때만 100% 행동을 종료한다.
        // 실제 플레이어 추격이 시작된 경우에는 UpdateChaseVisibility가 종료를 담당한다.
        if (stage4VisionTimer <= 0f)
        {
            if (debugMode)
                Debug.Log("[Senior Maid] 100% 소음 위치 탐색 종료: 게이지 초기화 후 순찰 재개", this);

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

        IsHeadGazing = false;
        targetPlayer = target;
        lastKnownPlayerPosition = target.position;

        state = MaidState.Chase;
        destinationTimer = 0f;
        chaseLostSightTimer = 0f;
        targetCurrentlyVisible = true;
        waiting = false;

        agent.isStopped = false;
        agent.speed = chaseSpeed;
        agent.ResetPath();

        SetAnimation(chaseState);

        if (debugMode)
            Debug.Log("[Senior Maid] 플레이어 발견! 실제 추격 시작", this);
    }

    private bool UpdateChaseVisibility()
    {
        if (targetPlayer == null ||
            !targetPlayer.gameObject.activeInHierarchy)
        {
            ReturnToPatrol();
            return false;
        }

        if (!IsValidMaidPosition(targetPlayer.position))
        {
            targetCurrentlyVisible = false;

            if (debugMode)
                Debug.Log(
                    "[Senior Maid] 플레이어가 지정된 활동/금지 구역 경계를 벗어남: 즉시 추격 종료 후 순찰 재개",
                    this);

            ReturnToPatrol();
            return false;
        }

        targetCurrentlyVisible = CanSeePlayer(targetPlayer);

        // 4단계에서 시작된 확장 시야는 실제 추격으로 전환된 뒤에도
        // 남은 시간 동안 유지한다.
        if (currentStage >= 4 && stage4VisionTimer > 0f)
            stage4VisionTimer -= Time.deltaTime;

        if (targetCurrentlyVisible)
        {
            chaseLostSightTimer = 0f;
            lastKnownPlayerPosition = targetPlayer.position;
            return true;
        }

        chaseLostSightTimer += Time.deltaTime;

        if (chaseLostSightTimer >= chaseLostSightDuration)
        {
            if (debugMode)
                Debug.Log("[Senior Maid] 플레이어를 1.5초 동안 시야에서 놓침: 게이지 10% 초기화 후 순찰 재개", this);

            ReturnToPatrol();
            return false;
        }

        return true;
    }

    private void UpdateChase()
    {
        if (targetPlayer == null ||
            !targetPlayer.gameObject.activeInHierarchy)
        {
            ReturnToPatrol();
            return;
        }

        // UpdateChaseVisibility()에서 계산한 실제 시야 판정을 사용한다.
        // 시야를 놓친 동안에는 마지막으로 확인한 위치를 향해 이동한다.
        bool canSeeTarget = targetCurrentlyVisible;

        // 공격은 현재 플레이어가 실제로 보일 때만 시작한다.
        if (canSeeTarget &&
            Vector3.Distance(transform.position, targetPlayer.position) <= attackRange)
        {
            StartAttack();
            return;
        }

        destinationTimer -= Time.deltaTime;

        if (destinationTimer <= 0f)
        {
            // 보일 때는 플레이어의 현재 위치,
            // 보이지 않을 때는 마지막으로 확인한 위치를 추적한다.
            Vector3 chaseDestination = canSeeTarget
                ? targetPlayer.position
                : lastKnownPlayerPosition;

            if (!TrySetChaseDestination(chaseDestination) && debugMode)
                Debug.LogWarning(
                    "[Senior Maid] 추격 경로 갱신 실패: 추격 상태와 시야 판정 유지, 다음 갱신에서 재시도",
                    this);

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
        IsHeadGazing = false;
        ReleaseAttackGrab();

        bool wasChasing =
            state == MaidState.Chase ||
            state == MaidState.Attack ||
            state == MaidState.Recovery ||
            (state == MaidState.SoundChase && noiseGaugeLocked);

        state = MaidState.Patrol;

        // 추격이 끝나면 게이지를 10%로 초기화하고 잠금을 해제한다.
        if (wasChasing)
        {
            noiseGauge = 10f;
            noiseGaugeLocked = false;
            currentStage = 0;

            if (debugMode)
                Debug.Log("[Senior Maid] 추격 종료: 소음 게이지 10% 초기화 및 잠금 해제", this);
        }

        targetPlayer = null;
        waiting = false;
        isDetouring = false;
        destinationTimer = 0f;
        chaseLostSightTimer = 0f;
        stage4VisionTimer = 0f;
        soundDestinationReached = false;
        soundPathRetryTimer = 0f;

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

    private bool TrySetChaseDestination(Vector3 targetPosition)
    {
        // 플레이어 Transform 원점이 NavMesh 위에 없을 수 있으므로
        // 주변 NavMesh 좌표를 여러 반경으로 찾아 추격 목적지를 보정한다.
        float[] sampleRadii = { sampleRadius, 1.5f, 2.5f, 4f };

        for (int i = 0; i < sampleRadii.Length; i++)
        {
            if (!NavMesh.SamplePosition(
                targetPosition,
                out NavMeshHit hit,
                sampleRadii[i],
                agent.areaMask))
                continue;

            Vector3 candidate = hit.position;

            // 선임메이드가 이동할 수 없는 금지 구역은 기존 우회 로직으로 처리한다.
            if (TrySetSafeDestination(candidate))
                return true;
        }

        // 플레이어 바로 아래에서 NavMesh를 찾지 못하면 마지막 위치 주변을
        // 원형으로 탐색해 도달 가능한 가장 가까운 안전 지점을 찾는다.
        const int sampleCount = 12;
        const float ringRadius = 1.5f;

        for (int i = 0; i < sampleCount; i++)
        {
            float angle = i * (360f / sampleCount) * Mathf.Deg2Rad;
            Vector3 offset = new Vector3(
                Mathf.Cos(angle) * ringRadius,
                0f,
                Mathf.Sin(angle) * ringRadius);

            Vector3 probe = targetPosition + offset;

            if (!NavMesh.SamplePosition(
                probe,
                out NavMeshHit hit,
                1f,
                agent.areaMask))
                continue;

            if (TrySetSafeDestination(hit.position))
                return true;
        }

        return false;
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
            : Mathf.Max(detectionRange, proximity360Range);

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

            // 순찰 중에는 정면 시야가 기본이지만, 아주 가까운 거리에서는
            // 뒤나 옆에 있는 플레이어도 인기척으로 감지한다.
            bool closePresence = distance <= proximity360Range;

            if (!CanSeePlayer(player, closePresence))
                continue;

            closestDistance = distance;
            closest = player;
        }

        return closest;
    }

    private bool CanSeePlayer(Transform target, bool closePresence360 = false)
    {
        if (target == null || !target.gameObject.activeInHierarchy)
            return false;

        bool activeChase =
            state == MaidState.Chase ||
            state == MaidState.Attack ||
            state == MaidState.Recovery;

        // 순찰/추격 모두 플레이어가 지정된 활동 구역 안에 있어야 한다.
        // 추격 중에도 구역 밖으로 나간 플레이어는 즉시 추격 종료 대상으로 처리한다.
        if (!IsValidMaidPosition(target.position))
            return false;

        Vector3 origin = transform.position + Vector3.up * eyeHeight;
        Vector3 targetPoint = target.position + Vector3.up * playerHeight;
        Vector3 direction = targetPoint - origin;
        float distance = direction.magnitude;

        bool expanded =
            currentStage >= 4 && stage4VisionTimer > 0f;

        // 실제 추격·공격·회복 중에는 정면 시야각을 사용하지 않는다.
        // 추격 중에는 별도 360도 감지 거리(chaseVisionRange)를 적용한다.
        bool chase360Vision = activeChase;

        // 순찰 중 closePresence360이 true인 경우에만 근거리 360도 인기척 감지.
        float currentRange = chase360Vision
            ? chaseVisionRange
            : expanded
                ? stage4VisionRange
                : closePresence360
                    ? proximity360Range
                    : detectionRange;

        if (distance <= 0.001f || distance > currentRange)
            return false;

        // 추격 중, 4단계 확장 시야, 근거리 인기척 감지일 때는
        // 정면 시야각 제한을 적용하지 않는다.
        if (!expanded && !chase360Vision && !closePresence360)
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

        IsHeadGazing = false;
        state = MaidState.Attack;
        attackTimer = attackAnimationDuration;
        hasAppliedDamage = false;
        grabbedPlayer = null;

        Vector3 faceDirection = targetPlayer.position - transform.position;
        faceDirection.y = 0f;
        if (faceDirection.sqrMagnitude > 0.001f)
            transform.rotation = Quaternion.LookRotation(faceDirection.normalized);

        agent.isStopped = true;
        agent.ResetPath();

        SetAnimation(attackState);
    }

    private void UpdateAttack()
    {
        attackTimer -= Time.deltaTime;

        float elapsed =
            attackAnimationDuration - attackTimer;

        if (!hasAppliedDamage && elapsed >= attackGrabTime)
            TryGrabAttackTarget();

        if (!hasAppliedDamage && elapsed >= attackHitTime)
            ApplyAttackDamage();

        if (attackTimer <= 0f)
        {
            state = MaidState.Recovery;
            stateTimer = attackRecoveryDuration;

            SetAnimation(recoveryState);
        }
    }

    private void TryGrabAttackTarget()
    {
        if (grabbedPlayer != null ||
            targetPlayer == null ||
            !targetPlayer.gameObject.activeInHierarchy)
            return;

        PlayerMovement movement = targetPlayer.GetComponent<PlayerMovement>();
        if (movement == null)
            movement = targetPlayer.GetComponentInParent<PlayerMovement>();

        if (movement == null || runtimeGrabPoint == null)
            return;

        Animator playerAnimator = movement.GetComponentInChildren<Animator>();
        grabbedPlayerHips = playerAnimator != null &&
                            playerAnimator.avatar != null &&
                            playerAnimator.avatar.isHuman
            ? playerAnimator.GetBoneTransform(HumanBodyBones.Hips)
            : null;

        grabbedPlayer = movement;
        UpdateAttackGrabAnchor();

        if (!movement.BeginButlerGrab(runtimeGrabPoint))
        {
            grabbedPlayer = null;
            grabbedPlayerHips = null;
        }
    }

    private void UpdateAttackGrabAnchor()
    {
        if (runtimeGrabPoint == null ||
            leftHand == null ||
            rightHand == null)
            return;

        Vector3 waistTarget = (leftHand.position + rightHand.position) * 0.5f;
        if (animator != null)
            waistTarget += animator.transform.TransformVector(attackGrabPointLocalOffset);

        Vector3 playerWaistOffset = grabbedPlayer != null &&
                                    grabbedPlayerHips != null
            ? grabbedPlayerHips.position - grabbedPlayer.transform.position
            : Vector3.zero;

        runtimeGrabPoint.position = waistTarget - playerWaistOffset;
    }

    private void ReleaseAttackGrab()
    {
        if (grabbedPlayer != null)
        {
            grabbedPlayer.EndButlerGrab();
            grabbedPlayer = null;
        }

        grabbedPlayerHips = null;
    }

    private void ApplyAttackDamage()
    {
        if (targetPlayer == null ||
            !targetPlayer.gameObject.activeInHierarchy)
        {
            hasAppliedDamage = true;
            ReleaseAttackGrab();
            return;
        }

        PlayerStatus status =
            targetPlayer.GetComponentInParent<PlayerStatus>();

        if (status == null)
        {
            hasAppliedDamage = true;
            ReleaseAttackGrab();
            Debug.LogWarning("[Senior Maid] PlayerStatus를 찾지 못했습니다.", this);
            return;
        }

        hasAppliedDamage = true;

        // 이 공격은 한 번 잡히면 체력을 모두 소진시킨다.
        int lethalDamage = Mathf.Max(1, status.Health);
        if (status.HasStateAuthority)
            status.TakeDamage(lethalDamage);
        else
            status.RPC_TakeDamage(lethalDamage);

        ReleaseAttackGrab();
    }

    private void UpdateRecovery()
    {
        stateTimer -= Time.deltaTime;

        if (stateTimer > 0f)
            return;

        // 공격 후에도 시야를 새로 요구하지 않는다.
        // 기존 추격 대상이 살아 있고 활성 상태라면 추격을 이어간다.
        PlayerStatus targetStatus = targetPlayer != null
            ? targetPlayer.GetComponentInParent<PlayerStatus>()
            : null;

        if (targetPlayer != null &&
            targetPlayer.gameObject.activeInHierarchy &&
            (targetStatus == null || !targetStatus.IsDead))
        {
            state = MaidState.Chase;
            agent.isStopped = false;
            agent.speed = chaseSpeed;
            destinationTimer = 0f;
            SetAnimation(chaseState);
            return;
        }

        ReturnToPatrol();
    }

    // =====================================================
    // HEAD ROTATION
    // =====================================================

    private void SetupHeadLookTarget()
    {
        if (animator == null || headPivot == null)
        {
            Debug.LogWarning("[Senior Maid] Animator 또는 Head 본을 찾지 못해 소음 응시를 설정할 수 없습니다.", this);
            return;
        }

        Transform rigRoot = animator.transform;
        headLookTarget = rigRoot.Find("SeniorMaid_HeadLookTarget");
        if (headLookTarget == null)
        {
            GameObject targetObject = new GameObject("SeniorMaid_HeadLookTarget");
            headLookTarget = targetObject.transform;
            headLookTarget.SetParent(rigRoot, false);
        }

        headLookTarget.position = headPivot.position + headPivot.TransformDirection(headFaceAxis);
    }

    private static Transform FindHeadPivotByName(Transform root)
    {
        if (root == null)
            return null;

        foreach (Transform candidate in root.GetComponentsInChildren<Transform>(true))
        {
            if (candidate.name.Equals("Head", System.StringComparison.OrdinalIgnoreCase) ||
                candidate.name.EndsWith(":Head", System.StringComparison.OrdinalIgnoreCase))
                return candidate;
        }

        return null;
    }

    // =====================================================
    // ANIMATION
    // =====================================================

    private void SetAnimation(int value)
    {
        if (animator == null)
            return;

        if (HasAnimatorParameter(
            animatorStateParameter,
            AnimatorControllerParameterType.Int))
        {
            int stateHash = Animator.StringToHash(animatorStateParameter);
            if (animator.GetInteger(stateHash) != value)
                animator.SetInteger(stateHash, value);
        }

        if (HasAnimatorParameter(
            walkingParameter,
            AnimatorControllerParameterType.Bool))
        {
            animator.SetBool(
                Animator.StringToHash(walkingParameter),
                value == moveState);
        }

        if (HasAnimatorParameter(
            chasingParameter,
            AnimatorControllerParameterType.Bool))
        {
            animator.SetBool(
                Animator.StringToHash(chasingParameter),
                value == chaseState);
        }

        if (value == attackState &&
            HasAnimatorParameter(
                attackTriggerParameter,
                AnimatorControllerParameterType.Trigger))
        {
            int attackHash = Animator.StringToHash(attackTriggerParameter);
            animator.ResetTrigger(attackHash);
            animator.SetTrigger(attackHash);
        }
    }

    private bool HasAnimatorParameter(
        string parameterName,
        AnimatorControllerParameterType parameterType)
    {
        if (animator == null || string.IsNullOrEmpty(parameterName))
            return false;

        foreach (AnimatorControllerParameter parameter in animator.parameters)
        {
            if (parameter.name == parameterName &&
                parameter.type == parameterType)
                return true;
        }

        return false;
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

        Gizmos.color = Color.magenta;
        Gizmos.DrawWireSphere(transform.position, proximity360Range);

        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, chaseVisionRange);

        Vector3 left = Quaternion.Euler(
            0f, -fieldOfViewAngle * 0.5f, 0f) * transform.forward;

        Vector3 right = Quaternion.Euler(
            0f, fieldOfViewAngle * 0.5f, 0f) * transform.forward;

        Gizmos.DrawRay(transform.position, left * detectionRange);
        Gizmos.DrawRay(transform.position, right * detectionRange);

        if (headPivot != null && headLookTarget != null)
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(headPivot.position, headLookTarget.position);
            Gizmos.DrawWireSphere(headLookTarget.position, 0.15f);
        }

        Animator previewAnimator = animator;
        if (previewAnimator == null)
            previewAnimator = GetComponentInChildren<Animator>(true);

        Transform previewHead = headPivot;
        if (previewHead == null && previewAnimator != null &&
            previewAnimator.avatar != null && previewAnimator.avatar.isHuman)
            previewHead = previewAnimator.GetBoneTransform(HumanBodyBones.Head);

        if (previewHead != null && headFaceAxis.sqrMagnitude > 0.0001f)
        {
            Vector3 faceDirection =
                previewHead.TransformDirection(headFaceAxis.normalized);
            const float faceAxisGizmoLength = 0.65f;

            Gizmos.color = Color.yellow;
            Gizmos.DrawRay(
                previewHead.position,
                faceDirection * faceAxisGizmoLength);
            Gizmos.DrawSphere(
                previewHead.position + faceDirection * faceAxisGizmoLength,
                0.035f);

#if UNITY_EDITOR
            UnityEditor.Handles.color = Color.yellow;
            UnityEditor.Handles.ArrowHandleCap(
                0,
                previewHead.position,
                Quaternion.LookRotation(faceDirection, Vector3.up),
                faceAxisGizmoLength,
                UnityEngine.EventType.Repaint);
            UnityEditor.Handles.Label(
                previewHead.position + faceDirection * (faceAxisGizmoLength + 0.08f),
                "Head Face Axis (-X)");
#endif
        }

        if (previewAnimator != null &&
            previewAnimator.avatar != null &&
            previewAnimator.avatar.isHuman)
        {
            Transform leftHandBone =
                previewAnimator.GetBoneTransform(HumanBodyBones.LeftHand);
            Transform rightHandBone =
                previewAnimator.GetBoneTransform(HumanBodyBones.RightHand);

            if (leftHandBone != null && rightHandBone != null)
            {
                Vector3 waistTarget =
                    (leftHandBone.position + rightHandBone.position) * 0.5f +
                    previewAnimator.transform.TransformVector(attackGrabPointLocalOffset);

                Gizmos.color = Color.magenta;
                Gizmos.DrawLine(leftHandBone.position, rightHandBone.position);
                Gizmos.DrawWireSphere(waistTarget, 0.10f);
                Gizmos.DrawSphere(waistTarget, 0.035f);

#if UNITY_EDITOR
                UnityEditor.Handles.Label(
                    waistTarget + Vector3.up * 0.12f,
                    "Player Waist Target");
#endif
            }
        }
    }
}
