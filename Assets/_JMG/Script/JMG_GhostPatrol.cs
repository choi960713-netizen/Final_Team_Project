
using UnityEngine;
using UnityEngine.AI;

public class JMG_GhostPatrol : MonoBehaviour
{
    [Header("Patrol Settings")]
    [SerializeField] private Transform[] waypoints;
    [SerializeField] private float patrolSpeed = 3.5f;
    [SerializeField] private float waitTime = 2f;

    [Header("Player Detection")]
    private Transform player;
    [SerializeField] private float detectionRange = 15f;
    [SerializeField] private float eyeHeight = 1.5f;
    [SerializeField] private float playerHeight = 1f;

    [Header("Chase Settings")]
    [SerializeField] private float chaseSpeed = 6f;
    [SerializeField] private float loseRange = 20f;
    [SerializeField] private float loseWaitTime = 3f;

    [Header("Attack Settings")]
    [SerializeField] private float attackRange = 2.5f;

    [Header("Animation")]
    [SerializeField] private Animator animator;

    private static readonly int GhostStateHash =
        Animator.StringToHash("GhostState");

    private const int IDLE = 0;
    private const int MOVE = 1;
    private const int CHASE = 2;
    private const int ATTACK = 3;
    private const int ANGER = 4;

    private NavMeshAgent agent;

    private int currentIndex = -1;
    private int previousIndex = -1;

    private float waitTimer;
    private float loseTimer;
    private float destinationUpdateTimer;

    [SerializeField] private float destinationUpdateInterval = 0.2f;

    private bool isWaiting;
    private bool isChasing;

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();

        // 자식 오브젝트의 Animator 자동 탐색
        if (animator == null)
            animator = GetComponentInChildren<Animator>(true);
    }

    private void Start()
    {
        if (agent == null || !agent.isOnNavMesh)
        {
            Debug.LogError("Ghost NavMeshAgent를 확인하세요.");
            enabled = false;
            return;
        }

        if (animator == null)
        {
            Debug.LogError("Ghost Animator를 찾을 수 없습니다.");
            enabled = false;
            return;
        }

        if (!animator.runtimeAnimatorController)
        {
            Debug.LogError("Ghost Animator Controller가 연결되지 않았습니다.");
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

        FindPlayer();

        MoveToWaypoint();

        SetGhostState(MOVE);
    }

    private void Update()
    {
        if (player == null)
        {
            FindPlayer();

            if (player == null)
            {
                Patrol();
                return;
            }
        }

        float distance = Vector3.Distance(
            transform.position,
            player.position
        );

        // 플레이어 최초 감지
        if (!isChasing && distance <= detectionRange)
        {
            bool canSee = CanSeePlayer(detectionRange);

            Debug.Log(
                $"[감지 검사] 거리: {distance:F2} / " +
                $"시야 확보: {canSee}"
            );

            if (canSee)
            {
                isChasing = true;
                loseTimer = 0f;
                isWaiting = false;

                SetGhostState(CHASE);

                Debug.Log("플레이어 감지 성공! 추격 시작!");
            }
        }

        // 추격 상태
        if (isChasing)
        {
            if (distance <= loseRange && CanSeePlayer(loseRange))
            {
                loseTimer = 0f;

                // 공격 범위에 들어온 경우
                if (distance <= attackRange)
                {
                    agent.isStopped = true;

                    SetGhostState(ATTACK);
                }
                else
                {
                    // 공격 범위 밖이면 추격
                    agent.isStopped = false;
                    agent.speed = chaseSpeed;

                    destinationUpdateTimer -= Time.deltaTime;

                    if (destinationUpdateTimer <= 0f)
                    {
                        agent.SetDestination(player.position);
                        destinationUpdateTimer = destinationUpdateInterval;
                    }

                    SetGhostState(CHASE);
                }
            }
            else
            {
                // 플레이어를 놓친 시간 계산
                loseTimer += Time.deltaTime;

                if (loseTimer >= loseWaitTime)
                {
                    isChasing = false;
                    loseTimer = 0f;

                    agent.isStopped = false;

                    Debug.Log("플레이어 놓침! 순찰 복귀!");

                    MoveToWaypoint();
                }
            }

            return;
        }

        Patrol();
    }

    // Animator 상태 변경
    private void SetGhostState(int state)
    {
        if (animator == null)
            return;

        if (animator.GetInteger(GhostStateHash) != state)
        {
            animator.SetInteger(GhostStateHash, state);
        }
    }

    private bool CanSeePlayer(float maxDistance)
    {
        Vector3 origin = transform.position + Vector3.up * eyeHeight;
        Vector3 target = player.position + Vector3.up * playerHeight;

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

        foreach (RaycastHit hit in hits)
        {
            Transform hitTransform = hit.transform;

            // 귀신 자신의 Collider는 무시
            if (hitTransform == transform ||
                hitTransform.IsChildOf(transform))
                continue;

            // 플레이어 자체 또는 자식이면 감지 성공
            if (hitTransform == player ||
                hitTransform.IsChildOf(player))
                return true;

            // 플레이어 앞에 장애물이 있음
            Debug.Log("[시야 차단] " + hitTransform.name);
            return false;
        }

        // 플레이어에 Collider가 없어도 앞에 장애물이 없다면 감지 성공
        return true;
    }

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

        // Waypoint 도착
        if (!isWaiting)
        {
            isWaiting = true;
            waitTimer = waitTime;

            SetGhostState(IDLE);

            return;
        }

        // 대기 시간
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

        // 유효한 Waypoint 개수 확인
        int validCount = 0;

        foreach (Transform waypoint in waypoints)
        {
            if (waypoint != null)
                validCount++;
        }

        if (validCount == 0)
        {
            Debug.LogError("사용 가능한 Waypoint가 없습니다.");
            return;
        }

        // 랜덤 목적지 선택
        int randomIndex = -1;

        for (int attempt = 0; attempt < 30; attempt++)
        {
            int candidate = Random.Range(0, waypoints.Length);

            if (waypoints[candidate] == null)
                continue;

            if (validCount > 1 && candidate == previousIndex)
                continue;

            randomIndex = candidate;
            break;
        }

        // 랜덤 선택 실패 시 첫 번째 유효 지점 사용
        if (randomIndex == -1)
        {
            for (int i = 0; i < waypoints.Length; i++)
            {
                if (waypoints[i] != null)
                {
                    randomIndex = i;
                    break;
                }
            }
        }

        currentIndex = randomIndex;

        Transform target = waypoints[currentIndex];

        previousIndex = currentIndex;

        agent.speed = patrolSpeed;
        agent.isStopped = false;

        bool result = agent.SetDestination(target.position);

        SetGhostState(MOVE);

        Debug.Log(
            "랜덤 순찰 목적지: " + target.name +
            " / 설정 성공: " + result
        );
    }

    private void FindPlayer()
    {
        GameObject[] players =
            GameObject.FindGameObjectsWithTag("Player");

        if (players.Length == 0)
        {
            player = null;
            return;
        }

        foreach (GameObject obj in players)
        {
            if (!obj.activeInHierarchy)
                continue;

            player = obj.transform;

            Debug.Log(
                $"Ghost가 플레이어 추적 시작: {player.name} / {player.position}"
            );

            return;
        }

        player = null;
    }

    public void SetPlayer(Transform newPlayer)
    {
        player = newPlayer;

        if (player != null)
        {
            Debug.Log(
                "Ghost 플레이어 연결 완료: " +
                player.name +
                " / 위치: " + player.position
            );
        }
    }
}
