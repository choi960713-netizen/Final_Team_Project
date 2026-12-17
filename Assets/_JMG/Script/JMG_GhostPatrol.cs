
using UnityEngine;
using UnityEngine.AI;
using System.Collections;

public class JMG_GhostPatrol : MonoBehaviour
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
    [SerializeField] private float teleportMinPlayerDistance = 8f;

    [Header("Cry Settings")]
    [SerializeField] private bool useRandomCry = true;
    [SerializeField] private float cryCheckInterval = 25f;
    [Range(0f, 1f)]
    [SerializeField] private float cryChance = 0.3f;
    [SerializeField] private float maxCryDuration = 10f;

    [Header("Player Detection")]
    private Transform player;
    [SerializeField] private float detectionRange = 12f;
    [SerializeField] private float eyeHeight = 1.5f;
    [SerializeField] private float playerHeight = 1f;
    [SerializeField] private float maxVerticalDifference = 1f;

    [Header("Chase Settings")]
    [SerializeField] private float chaseSpeed = 6f;
    [SerializeField] private float angryChaseSpeed = 9f;
    [SerializeField] private float loseRange = 14f;
    [SerializeField] private float loseWaitTime = 1.5f;
    [SerializeField] private float angerDuration = 1.5f;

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
    private float cryCheckTimer;
    private float cryTimer;
    private float teleportTimer;
    private float angerTimer;
    private float attackTimer;
    private float recoveryTimer;
    private float investigationTimer;

    private bool isWaiting;
    private bool isChasing;
    private bool isAngry;
    private bool isEnragedChase;
    private bool isCrying;
    private bool isTeleporting;
    private bool isInvestigating;
    private bool isAttacking;
    private bool isRecovering;
    private bool hasAppliedAttackDamage;

    private Vector3 noisePosition;

    private const float DESTINATION_UPDATE_INTERVAL = 0.2f;

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();

        if (animator == null)
            animator = GetComponentInChildren<Animator>(true);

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

        cryCheckTimer = cryCheckInterval;
        teleportTimer = teleportInterval;

        FindPlayer();
        MoveToWaypoint();
    }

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

        // 분노 애니메이션
        if (isAngry)
        {
            UpdateAnger();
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
                verticalDifference <= maxVerticalDifference &&
                distance <= detectionRange &&
                CanSeePlayer(detectionRange);

            // Cry 중 플레이어 발견
            if (isCrying && canSee)
            {
                StartAnger();
                return;
            }

            // 일반 순찰 중 플레이어 발견
            if (!isChasing &&
                !isCrying &&
                !isInvestigating &&
                canSee)
            {
                StartNormalChase();
                return;
            }
        }

        // 울음 상태
        if (isCrying)
        {
            cryTimer -= Time.deltaTime;

            if (cryTimer <= 0f)
                EndCry();

            return;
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

        UpdateCryEvent();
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

        return angle <= lookDetectionAngle * 0.5f;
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

        Vector3 direction = player.position - transform.position;
        direction.y = 0f;

        if (direction.sqrMagnitude > 0.001f)
        {
            Quaternion targetRotation = Quaternion.LookRotation(direction);
            transform.rotation = Quaternion.RotateTowards(
                transform.rotation,
                targetRotation,
                facePlayerTurnSpeed * Time.deltaTime
            );
        }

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
        isEnragedChase = false;
        isInvestigating = false;

        loseTimer = 0f;
        destinationUpdateTimer = 0f;

        agent.updateRotation = true;
        agent.isStopped = false;
        agent.speed = chaseSpeed;

        SetGhostState(CHASE);

        Debug.Log("일반 추격 시작!");
    }

    // =================================
    // ANGER
    // =================================

    private void StartAnger()
    {
        if (isAngry || isChasing)
            return;

        isCrying = false;
        isInvestigating = false;
        isWaiting = false;

        isAngry = true;
        isEnragedChase = true;

        angerTimer = angerDuration;

        agent.isStopped = true;

        SetGhostState(ANGER);

        Debug.Log("귀신 분노 상태!");
    }

    private void UpdateAnger()
    {
        angerTimer -= Time.deltaTime;

        if (angerTimer <= 0f)
        {
            isAngry = false;
            isChasing = true;

            loseTimer = 0f;
            destinationUpdateTimer = 0f;

            agent.updateRotation = true;
            agent.isStopped = false;
            agent.speed = angryChaseSpeed;

            SetGhostState(CHASE);

            Debug.Log("분노 추격 시작!");
        }
    }

    // =================================
    // CRY
    // =================================

    private void UpdateCryEvent()
    {
        if (!useRandomCry)
            return;

        cryCheckTimer -= Time.deltaTime;

        if (cryCheckTimer > 0f)
            return;

        cryCheckTimer = cryCheckInterval;

        if (Random.value <= cryChance)
            StartCry();
    }

    private void StartCry()
    {
        isCrying = true;
        cryTimer = maxCryDuration;

        agent.isStopped = true;

        SetGhostState(CRY);

        Debug.Log("귀신이 울기 시작했습니다.");
    }

    private void EndCry()
    {
        isCrying = false;

        agent.isStopped = false;

        agent.speed = patrolSpeed;

        MoveToWaypoint();

        Debug.Log("귀신 울음 종료!");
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

        agent.updateRotation = true;
        agent.isStopped = true;

        SetGhostState(ATTACK);

        Debug.Log("귀신 공격 시작!");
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
            agent.speed = isEnragedChase
                ? angryChaseSpeed
                : chaseSpeed;

            SetGhostState(CHASE);

            Debug.Log("경직 종료! 추격 재개!");
        }
        else
        {
            isChasing = false;
            isEnragedChase = false;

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

        float verticalDifference = Mathf.Abs(
            transform.position.y - player.position.y
        );

        bool canDetect =
            verticalDifference <= maxVerticalDifference &&
            distance <= loseRange &&
            CanSeePlayer(loseRange);

        if (canDetect)
        {
            loseTimer = 0f;

            // 플레이어가 귀신을 바라보면 멈추고 플레이어 쪽으로 회전한다.
            if (useLookAwayChase && IsPlayerLookingAtGhost())
            {
                destinationUpdateTimer = 0f;
                StopAndFacePlayer();
                return;
            }

            // 시선을 돌리면 NavMeshAgent 회전과 이동을 다시 활성화한다.
            agent.updateRotation = true;

            if (distance <= attackRange)
            {
                StartAttack();
                return;
            }

            agent.isStopped = false;
            agent.speed = isEnragedChase
                ? angryChaseSpeed
                : chaseSpeed;

            destinationUpdateTimer -= Time.deltaTime;

            if (destinationUpdateTimer <= 0f)
            {
                // ResetPath로 경로가 지워진 경우에도 새 목적지를 즉시 지정한다.
                agent.SetDestination(player.position);
                destinationUpdateTimer = DESTINATION_UPDATE_INTERVAL;
            }

            SetGhostState(CHASE);
        }
        else
        {
            loseTimer += Time.deltaTime;

            if (loseTimer >= loseWaitTime)
                LosePlayer();
        }
    }

    private void LosePlayer()
    {
        isChasing = false;
        isEnragedChase = false;
        isAngry = false;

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

        SetGhostState(IDLE);
        SetGhostVisible(false);

        yield return new WaitForSeconds(teleportHideTime);

        bool warped = agent.Warp(hit.position);

        if (warped)
        {
            currentIndex = System.Array.IndexOf(waypoints, target);
            previousIndex = currentIndex;

            agent.ResetPath();

            // 순간이동한 위치에서 대기
            isWaiting = true;
            waitTimer = 1.5f;

            SetGhostState(IDLE);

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
        if (isChasing || isAngry || isAttacking ||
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

        if (isCrying)
        {
            StartAnger();
            return;
        }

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

            SetGhostState(MOVE);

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
        GameObject[] players =
            GameObject.FindGameObjectsWithTag("Player");

        foreach (GameObject obj in players)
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
        if (!KTS.HidingWardrobe.Hidden(playerStatus.transform)) playerStatus.RPC_TakeDamage(attackDamage);

        Debug.Log("귀신 공격 적중 ! 데미지 : " + attackDamage);
    }
}
