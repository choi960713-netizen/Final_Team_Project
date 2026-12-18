using UnityEngine;
using UnityEngine.AI;
using System.Collections.Generic;

public class JMG_Ghost02Patrol : MonoBehaviour
{
    [Header("Main Hall")]
    [SerializeField] private BoxCollider mainHallArea;
    [SerializeField] private float playerPositionHeightOffset = 0f;

    [Header("Chase Settings")]
    [SerializeField] private float chaseSpeed = 6f;
    [SerializeField] private float destinationUpdateInterval = 0.2f;
    [SerializeField] private float stoppingDistance = 1.5f;
    [SerializeField] private float maxVerticalDifference = 2f;
    [Tooltip("플레이어 위치 주변에서 목적지로 사용할 NavMesh를 찾는 최대 거리입니다.")]
    [SerializeField] private float destinationSampleDistance = 1.25f;
    [Tooltip("플레이어가 조금 움직였을 때 불필요하게 경로를 다시 계산하지 않도록 하는 거리입니다.")]
    [SerializeField] private float destinationChangeThreshold = 0.35f;

    [Header("Attack Settings")]
    [SerializeField] private float attackRange = 2f;
    [SerializeField] private float attackAnimationDuration = 1f;
    [SerializeField] private float attackRecoveryDuration = 1.5f;
    [SerializeField] private float attackHitTime = 0.45f;
    [SerializeField] private int attackDamage = 1;

    [Header("Model Facing")]
    [Tooltip("NavMeshAgent가 붙은 오브젝트의 자식 중 실제 귀신 모델(Animator가 붙은 오브젝트)을 지정하세요.")]
    [SerializeField] private Transform visualRoot;
    [Tooltip("추가 회전 보정값입니다. Visual Root의 Inspector Y 회전을 0도로 설정했다면 0으로 두세요.")]
    [SerializeField] private float modelYawOffset = 0f;

    [Header("Animation")]
    [SerializeField] private Animator animator;

    private static readonly int GhostStateHash = Animator.StringToHash("GhostState");

    private const int IDLE = 0;
    private const int CHASE = 2;
    private const int ATTACK = 3;
    private const int COMBAT_IDLE = 6;

    private NavMeshAgent agent;
    private Vector3 startPosition;
    private Transform targetPlayer;
    private Quaternion visualRootBaseLocalRotation;
    private Quaternion startRotation;

    private float destinationTimer;
    private Vector3 lastRequestedDestination;
    private bool hasRequestedDestination;
    private NavMeshPath chasePath;
    private float attackTimer;
    private float recoveryTimer;

    private bool isMainHallActive;
    private bool isAttacking;
    private bool isRecovering;
    private bool hasAppliedAttackDamage;
    private bool isReturningHome;

    private void Awake()
    {
        chasePath = new NavMeshPath();
        agent = GetComponent<NavMeshAgent>();

        if (animator == null)
            animator = GetComponentInChildren<Animator>(true);

        if (visualRoot == null && animator != null && animator.transform != transform)
            visualRoot = animator.transform;

        if (visualRoot != null && visualRoot != transform && visualRoot.IsChildOf(transform))
        {
            // Inspector에서 설정한 모델의 로컬 회전(Y=0도)을 기준값으로 보존한다.
            visualRootBaseLocalRotation = visualRoot.localRotation;
        }
        else
        {
            visualRoot = null;
            if (animator != null && animator.transform == transform)
            {
                Debug.LogWarning(
                    "JMG_Ghost02Patrol: Animator가 NavMeshAgent 루트에 있습니다. " +
                    "모델을 자식 오브젝트로 분리하고 Visual Root에 지정해야 모델 방향을 따로 보정할 수 있습니다."
                );
            }
        }
    }

    private void Start()
    {
        startPosition = transform.position;

        // 게임 시작 시 제단을 바라보는 방향 저장
        startRotation = transform.rotation;

        if (agent == null)
        {
            Debug.LogError("JMG_Ghost02Patrol: NavMeshAgent가 없습니다.");
            enabled = false;
            return;
        }

        if (mainHallArea == null)
        {
            Debug.LogError("JMG_Ghost02Patrol: Main Hall Area에 BoxCollider를 연결하세요.");
            enabled = false;
            return;
        }

        if (!agent.isOnNavMesh)
        {
            Debug.LogError("JMG_Ghost02Patrol: 귀신이 NavMesh 위에 있는지 확인하세요.");
            enabled = false;
            return;
        }

        agent.speed = chaseSpeed;
        agent.stoppingDistance = stoppingDistance;

        agent.isStopped = true;
        agent.ResetPath();

        agent.updateRotation = false;
        transform.rotation = startRotation;

        SetGhostState(IDLE);
    }

    private void LateUpdate()
    {
        // NavMeshAgent가 회전시키는 루트와 실제 모델의 회전을 분리한다.
        // 모델의 Inspector 로컬 회전(기본 Y=0도)은 기준값으로 유지하고,
        // modelYawOffset에 입력한 추가 보정만 덧붙인다.
        if (visualRoot != null)
        {
            visualRoot.localRotation = visualRootBaseLocalRotation *
                Quaternion.Euler(0f, modelYawOffset, 0f);
        }
    }

    private void Update()
    {
        if (agent == null || !agent.isOnNavMesh)
            return;

        List<Transform> playersInMainHall = GetPlayersInMainHall();
        isMainHallActive = playersInMainHall.Count > 0;

        if (!isMainHallActive)
        {
            targetPlayer = null;
            ReturnToStartPosition();
            return;
        }

        // 메인홀 안에 남아 있는 플레이어 중 귀신과 가장 가까운 플레이어를 추격한다.
        targetPlayer = GetClosestPlayer(playersInMainHall);

        if (isReturningHome)
            hasRequestedDestination = false;

        isReturningHome = false;

        // 플레이어가 메인홀에 들어오면 추격 회전 활성화
        agent.updateRotation = true;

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

        if (targetPlayer == null)
            return;

        float distance = Vector3.Distance(transform.position, targetPlayer.position);

        if (distance <= attackRange)
        {
            StartAttack();
            return;
        }

        MoveTowardTarget();
    }

    private List<Transform> GetPlayersInMainHall()
    {
        List<Transform> result = new List<Transform>();
        GameObject[] players;

        try
        {
            players = GameObject.FindGameObjectsWithTag("Player");
        }
        catch (UnityException)
        {
            Debug.LogError("Tag 'Player'가 프로젝트에 없습니다.");
            return result;
        }

        if (mainHallArea == null || !mainHallArea.enabled)
            return result;

        Transform areaTransform = mainHallArea.transform;
        Vector3 areaCenter = mainHallArea.center;
        Vector3 halfSize = mainHallArea.size * 0.5f;

        foreach (GameObject playerObject in players)
        {
            if (playerObject == null || !playerObject.activeInHierarchy || KTS.HidingWardrobe.Hidden(playerObject.transform))
                continue;

            // 플레이어의 모든 활성 Collider를 메인홀 로컬 좌표로 투영한다.
            // Y축은 검사하지 않아 점프 중에도 메인홀의 수평 영역 안이면 계속 감지한다.
            Collider[] playerColliders =
                playerObject.GetComponentsInChildren<Collider>(true);

            bool overlapsMainHallOnPlane = false;

            foreach (Collider playerCollider in playerColliders)
            {
                if (playerCollider == null ||
                    !playerCollider.enabled ||
                    !playerCollider.gameObject.activeInHierarchy)
                    continue;

                Bounds playerBounds = playerCollider.bounds;
                Vector3 min = playerBounds.min;
                Vector3 max = playerBounds.max;

                Vector3[] worldCorners =
                {
                    new Vector3(min.x, min.y, min.z),
                    new Vector3(min.x, min.y, max.z),
                    new Vector3(min.x, max.y, min.z),
                    new Vector3(min.x, max.y, max.z),
                    new Vector3(max.x, min.y, min.z),
                    new Vector3(max.x, min.y, max.z),
                    new Vector3(max.x, max.y, min.z),
                    new Vector3(max.x, max.y, max.z)
                };

                float playerMinX = float.PositiveInfinity;
                float playerMaxX = float.NegativeInfinity;
                float playerMinZ = float.PositiveInfinity;
                float playerMaxZ = float.NegativeInfinity;

                for (int i = 0; i < worldCorners.Length; i++)
                {
                    Vector3 localCorner =
                        areaTransform.InverseTransformPoint(worldCorners[i]);

                    playerMinX = Mathf.Min(playerMinX, localCorner.x);
                    playerMaxX = Mathf.Max(playerMaxX, localCorner.x);
                    playerMinZ = Mathf.Min(playerMinZ, localCorner.z);
                    playerMaxZ = Mathf.Max(playerMaxZ, localCorner.z);
                }

                bool overlapsX =
                    playerMaxX >= areaCenter.x - halfSize.x &&
                    playerMinX <= areaCenter.x + halfSize.x;

                bool overlapsZ =
                    playerMaxZ >= areaCenter.z - halfSize.z &&
                    playerMinZ <= areaCenter.z + halfSize.z;

                if (overlapsX && overlapsZ)
                {
                    overlapsMainHallOnPlane = true;
                    break;
                }
            }

            if (overlapsMainHallOnPlane)
                result.Add(playerObject.transform);
        }

        return result;
    }

    private Transform GetClosestPlayer(List<Transform> players)
    {
        Transform closest = null;
        float closestDistance = float.MaxValue;

        foreach (Transform player in players)
        {
            if (player == null)
                continue;

            float distance = (player.position - transform.position).sqrMagnitude;
            if (distance < closestDistance)
            {
                closestDistance = distance;
                closest = player;
            }
        }

        return closest;
    }

    private void MoveTowardTarget()
    {
        if (targetPlayer == null)
            return;

        agent.speed = chaseSpeed;
        agent.updateRotation = true;
        destinationTimer -= Time.deltaTime;

        bool needsNewDestination =
            !hasRequestedDestination ||
            (targetPlayer.position - lastRequestedDestination).sqrMagnitude >=
            destinationChangeThreshold * destinationChangeThreshold;

        if (destinationTimer <= 0f && needsNewDestination)
        {
            if (!TrySetChaseDestination(targetPlayer.position))
            {
                StopChasing();
                destinationTimer = destinationUpdateInterval;
                return;
            }
        }

        // 완전한 경로가 확인된 경우에만 추격 애니메이션을 재생한다.
        if (agent.hasPath && agent.pathStatus == NavMeshPathStatus.PathComplete && !agent.pathPending)
        {
            agent.isStopped = false;
            SetGhostState(CHASE);
        }
        else
        {
            StopChasing();
        }

        if (destinationTimer <= 0f)
            destinationTimer = destinationUpdateInterval;
    }

    private bool TrySetChaseDestination(Vector3 playerPosition)
    {
        // 플레이어의 Transform 위치가 NavMesh 밖일 수 있으므로 가까운 NavMesh 지점을 찾는다.
        if (!NavMesh.SamplePosition(playerPosition, out NavMeshHit hit,
                destinationSampleDistance, agent.areaMask))
        {
            hasRequestedDestination = false;
            return false;
        }

        // 플레이어 피벗 높이가 아니라, 실제 이동 가능한 NavMesh 바닥 높이를 기준으로 층을 구분한다.
        if (Mathf.Abs(hit.position.y - transform.position.y) > maxVerticalDifference)
        {
            hasRequestedDestination = false;
            return false;
        }

        // 목적지까지 완전히 연결된 경로가 있을 때만 이동시킨다.
        if (!agent.CalculatePath(hit.position, chasePath) ||
            chasePath.status != NavMeshPathStatus.PathComplete)
        {
            hasRequestedDestination = false;
            return false;
        }

        agent.isStopped = false;
        if (!agent.SetPath(chasePath))
        {
            hasRequestedDestination = false;
            return false;
        }

        lastRequestedDestination = playerPosition;
        hasRequestedDestination = true;
        return true;
    }

    private void StopChasing()
    {
        if (agent != null && agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.ResetPath();
        }

        hasRequestedDestination = false;
        if (!isAttacking && !isRecovering)
            SetGhostState(IDLE);
    }


    private void StartAttack()
    {
        if (isAttacking || isRecovering || targetPlayer == null)
            return;

        isAttacking = true;
        hasAppliedAttackDamage = false;
        attackTimer = attackAnimationDuration;

        // 추격 경로와 이동을 완전히 정지
        agent.isStopped = true;
        agent.ResetPath();
        agent.velocity = Vector3.zero;

        // 공격 중 NavMeshAgent가 회전시키지 않도록 설정
        agent.updateRotation = false;

        // 플레이어 방향을 바라보도록 회전
        Vector3 direction = targetPlayer.position - transform.position;
        direction.y = 0f;

        if (direction.sqrMagnitude > 0.001f)
        {
            Quaternion targetRotation = Quaternion.LookRotation(direction);

            if (visualRoot != null)
            {
                // 실제 귀신 모델의 방향을 플레이어에게 맞춤
                visualRoot.rotation = targetRotation;
            }
            else
            {
                transform.rotation = targetRotation;
            }
        }

        SetGhostState(ATTACK);

        Debug.Log("메인 귀신 제자리 공격 시작!");
    }



    private void UpdateAttack()
    {
        // 공격 중 이동과 자동 회전 방지
        agent.isStopped = true;
        agent.updateRotation = false;

        attackTimer -= Time.deltaTime;
        float elapsedTime = attackAnimationDuration - attackTimer;

        if (!hasAppliedAttackDamage && elapsedTime >= attackHitTime)
            ApplyAttackDamage();

        if (attackTimer <= 0f)
        {
            isAttacking = false;
            isRecovering = true;
            recoveryTimer = attackRecoveryDuration;

            SetGhostState(COMBAT_IDLE);
        }
    }


    private void ApplyAttackDamage()
    {
        if (targetPlayer == null)
            return;

        float distance = Vector3.Distance(transform.position, targetPlayer.position);
        float verticalDifference = Mathf.Abs(transform.position.y - targetPlayer.position.y);

        // 공격 판정 시점에도 대상이 메인홀 안에 있고 공격 범위 안에 있어야 한다.
        if (!mainHallArea.bounds.Contains(targetPlayer.position + Vector3.up * playerPositionHeightOffset) ||
            distance > attackRange || verticalDifference > maxVerticalDifference)
            return;

        KTS.PlayerStatus playerStatus = targetPlayer.GetComponentInParent<KTS.PlayerStatus>();
        if (playerStatus == null)
        {
            Debug.LogWarning("메인 귀신: 플레이어의 KTS.PlayerStatus를 찾지 못했습니다.");
            return;
        }

        hasAppliedAttackDamage = true;
        if (!KTS.HidingWardrobe.Hidden(playerStatus.transform)) playerStatus.RPC_TakeDamage(attackDamage);
        Debug.Log("메인 귀신 공격 적중! 데미지: " + attackDamage);
    }

    private void UpdateAttackRecovery()
    {
        recoveryTimer -= Time.deltaTime;
        if (recoveryTimer > 0f)
            return;

        isRecovering = false;
        destinationTimer = 0f;
        hasRequestedDestination = false;

        if (targetPlayer != null)
        {
            agent.isStopped = false;
            SetGhostState(CHASE);
        }
        else
        {
            SetGhostState(IDLE);
        }
    }

    private void ReturnToStartPosition()
    {
        if (isAttacking || isRecovering)
        {
            isAttacking = false;
            isRecovering = false;
            hasAppliedAttackDamage = false;
        }

        float distance = Vector3.Distance(transform.position, startPosition);
        if (distance <= stoppingDistance + 0.15f)
        {
            isReturningHome = false;
            agent.isStopped = true;
            agent.ResetPath();

            // 제단 도착 시 시작 방향으로 복원
            agent.updateRotation = false;
            transform.rotation = startRotation;

            SetGhostState(IDLE);
            return;
        }

        if (!isReturningHome)
        {
            isReturningHome = true;
            destinationTimer = 0f;
            hasRequestedDestination = false;
        }

        agent.isStopped = false;
        agent.speed = chaseSpeed;
        agent.updateRotation = true;

        destinationTimer -= Time.deltaTime;
        if (destinationTimer <= 0f)
        {
            if (NavMesh.SamplePosition(startPosition, out NavMeshHit hit, 2f, agent.areaMask))
                agent.SetDestination(hit.position);
            else
                Debug.LogWarning("메인 귀신의 시작 위치가 NavMesh 위에 없습니다.");

            destinationTimer = destinationUpdateInterval;
        }

        SetGhostState(CHASE);
    }

    private void SetGhostState(int state)
    {
        if (animator == null)
            return;

        if (animator.GetInteger(GhostStateHash) != state)
            animator.SetInteger(GhostStateHash, state);
    }
}
