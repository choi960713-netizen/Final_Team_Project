
using UnityEngine;
using UnityEngine.AI;

public class JMG_GhostPatrol_Backup : MonoBehaviour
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

    private float loseTimer;
    private NavMeshAgent agent;
    private int currentIndex = -1;
    private int previousIndex = -1;
    private float waitTimer;
    private bool isWaiting;
    private bool isChasing;

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
    }

    private void Start()
    {
        if (agent == null || !agent.isOnNavMesh)
        {
            Debug.LogError("Ghost NavMeshAgent를 확인하세요.");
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

        // 플레이어 감지
        if (!isChasing && distance <= detectionRange && CanSeePlayer())
        {
            isChasing = true;
            loseTimer = 0f;
            isWaiting = false;

            Debug.Log("플레이어 발견! 추격 시작!");
        }

        // 추격 중
        if (isChasing)
        {
            // 다시 가까워지면 추격 유지
            if (distance <= loseRange && CanSeePlayer())
            {
                loseTimer = 0f;

                agent.speed = chaseSpeed;
                agent.isStopped = false;
                agent.SetDestination(player.position);
            }
            else
            {
                loseTimer += Time.deltaTime;

                if (loseTimer >= loseWaitTime)
                {
                    isChasing = false;
                    loseTimer = 0f;

                    Debug.Log("플레이어 놓침! 순찰 복귀!");

                    MoveToWaypoint();
                }
            }

            return;
        }

        Patrol();
    }

    private bool CanSeePlayer()
    {
        Vector3 origin = transform.position + Vector3.up * eyeHeight;
        Vector3 target = player.position + Vector3.up * playerHeight;

        Vector3 direction = target - origin;
        float distance = direction.magnitude;

        if (distance > detectionRange)
            return false;

        if (Physics.Raycast(
            origin,
            direction.normalized,
            out RaycastHit hit,
            detectionRange))
        {
            return hit.transform == player ||
                   hit.transform.IsChildOf(player);
        }

        return false;
    }

    private void ChasePlayer()
    {
        if (!isChasing)
        {
            isChasing = true;
            isWaiting = false;
            Debug.Log("플레이어 발견! 추격 시작!");
        }

        agent.speed = chaseSpeed;
        agent.isStopped = false;
        agent.SetDestination(player.position);
    }

    private void Patrol()
    {
        if (agent.pathPending)
            return;

        if (agent.remainingDistance > agent.stoppingDistance + 0.2f)
        {
            isWaiting = false;
            return;
        }

        if (!isWaiting)
        {
            isWaiting = true;
            waitTimer = waitTime;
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

        if (waypoints.Length == 1)
        {
            currentIndex = 0;
        }
        else
        {
            int randomIndex;

            do
            {
                randomIndex = Random.Range(0, waypoints.Length);
            }
            while (randomIndex == previousIndex ||
                   waypoints[randomIndex] == null);

            currentIndex = randomIndex;
        }

        Transform target = waypoints[currentIndex];

        if (target == null)
            return;

        previousIndex = currentIndex;

        agent.speed = patrolSpeed;
        agent.isStopped = false;

        bool result = agent.SetDestination(target.position);

        Debug.Log(
            "랜덤 순찰 목적지: " + target.name +
            " / 설정 성공: " + result
        );
    }
}
