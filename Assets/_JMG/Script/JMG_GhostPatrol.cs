
using UnityEngine;
using UnityEngine.AI;

public class JMG_GhostPatrol : MonoBehaviour
{
    [Header("Patrol Settings")]
    [SerializeField] private Transform[] waypoints;
    [SerializeField] private float patrolSpeed = 3.5f;
    [SerializeField] private float waitTime = 2f;

    [Header("Player Detection")]
    [SerializeField] private Transform player;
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
    [SerializeField] private GhostAnimationController_HGD animationController;

    private NavMeshAgent agent;

    private int currentIndex = -1;
    private int previousIndex = -1;

    private float waitTimer;
    private float loseTimer;

    private bool isWaiting;
    private bool isChasing;

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();

        if (animationController == null)
            animationController = GetComponent<GhostAnimationController_HGD>();
    }

    private void Start()
    {
        if (agent == null || !agent.isOnNavMesh)
        {
            Debug.LogError("Ghost NavMeshAgent를 확인하세요.");
            enabled = false;
            return;
        }

        if (animationController == null)
        {
            Debug.LogError("Ghost Animation Controller가 없습니다.");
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

        MoveToWaypoint();
    }

    private void Update()
    {
        if (player == null)
        {
            Patrol();
            return;
        }

        float distance = Vector3.Distance(
            transform.position,
            player.position
        );

        // 플레이어 최초 감지
        if (!isChasing &&
            distance <= detectionRange &&
            CanSeePlayer(detectionRange))
        {
            isChasing = true;
            loseTimer = 0f;
            isWaiting = false;

            animationController.SetState(
                GhostAnimationController_HGD.GhostState.Chase
            );

            Debug.Log("플레이어 발견! 추격 시작!");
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

                    animationController.SetState(
                        GhostAnimationController_HGD.GhostState.Attack
                    );
                }
                else
                {
                    // 공격 범위 밖이면 추격
                    agent.isStopped = false;
                    agent.speed = chaseSpeed;
                    agent.SetDestination(player.position);

                    animationController.SetState(
                        GhostAnimationController_HGD.GhostState.Chase
                    );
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

    private bool CanSeePlayer(float maxDistance)
    {
        Vector3 origin =
            transform.position + Vector3.up * eyeHeight;

        Vector3 target =
            player.position + Vector3.up * playerHeight;

        Vector3 direction = target - origin;

        float distance = direction.magnitude;

        if (distance > maxDistance)
            return false;

        if (Physics.Raycast(
            origin,
            direction.normalized,
            out RaycastHit hit,
            maxDistance))
        {
            return hit.transform == player ||
                   hit.transform.IsChildOf(player);
        }

        return false;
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

            animationController.SetState(
                GhostAnimationController_HGD.GhostState.Idle
            );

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

        animationController.SetState(
            GhostAnimationController_HGD.GhostState.Move
        );

        Debug.Log(
            "랜덤 순찰 목적지: " + target.name +
            " / 설정 성공: " + result
        );
    }
}
