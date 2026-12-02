
using UnityEngine;
using UnityEngine.AI;

public class JMG_GhostPatrol_Backup : MonoBehaviour
{
    [Header("Random Patrol")]
    [SerializeField] private float patrolRange = 12f;
    [SerializeField] private float waitTime = 2f;

    [Header("Player Detection")]
    [SerializeField] private Transform player;
    [SerializeField] private float detectionRange = 8f;
    [SerializeField] private float eyeHeight = 1.5f;

    [Header("Movement")]
    [SerializeField] private float patrolSpeed = 2.5f;
    [SerializeField] private float chaseSpeed = 4.5f;

    private NavMeshAgent agent;

    private bool isChasing;
    private float waitTimer;

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
    }


    private void Start()
    {
        Debug.Log("Ghost Transform 위치: " + transform.position);
        Debug.Log("Agent 실제 위치: " + agent.nextPosition);
        Debug.Log("NavMesh 연결: " + agent.isOnNavMesh);

        SetRandomDestination();
    }



    private void Update()
    {
        // 플레이어가 연결되어 있을 때만 감지
        isChasing = player != null && CanSeePlayer();

        if (isChasing)
        {
            agent.speed = chaseSpeed;
            agent.isStopped = false;
            agent.SetDestination(player.position);
        }
        else
        {
            agent.speed = patrolSpeed;
            agent.isStopped = false;

            if (agent.pathPending) return;

            if (agent.remainingDistance <= agent.stoppingDistance + 0.1f)
            {
                if (waitTimer < 0f)
                {
                    waitTimer = waitTime;
                }

                waitTimer -= Time.deltaTime;

                if (waitTimer <= 0f)
                {
                    SetRandomDestination();
                }
            }
        }
    }


    private bool CanSeePlayer()
    {
        Vector3 origin =
            transform.position + Vector3.up * eyeHeight;

        Vector3 target =
            player.position + Vector3.up;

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




    private void SetRandomDestination()
    {
        NavMeshQueryFilter filter = new NavMeshQueryFilter();

        filter.agentTypeID = agent.agentTypeID;
        filter.areaMask = agent.areaMask;

        Vector3 startPosition = agent.nextPosition;

        bool found = NavMesh.SamplePosition(
            startPosition,
            out NavMeshHit hit,
            2f,
            filter
        );

        Debug.Log("Agent 위치: " + startPosition);
        Debug.Log("NavMesh 연결: " + agent.isOnNavMesh);
        Debug.Log("현재 위치 주변 NavMesh 검색: " + found);

        if (!found)
        {
            Debug.LogError("Agent 주변 NavMesh를 찾지 못했습니다.");
            return;
        }

        // 랜덤 이동 위치 생성
        Vector2 random = Random.insideUnitCircle * patrolRange;

        Vector3 targetPosition = hit.position +
            new Vector3(random.x, 0f, random.y);

        bool targetFound = NavMesh.SamplePosition(
            targetPosition,
            out NavMeshHit targetHit,
            5f,
            filter
        );

        Debug.Log("랜덤 목적지: " + targetPosition);
        Debug.Log("주변 NavMesh 탐색: " + targetFound);

        if (!targetFound)
        {
            Debug.LogWarning("랜덤 목적지 주변에 NavMesh가 없습니다.");
            return;
        }

        NavMeshPath path = new NavMeshPath();

        bool pathFound = agent.CalculatePath(
            targetHit.position,
            path
        );

        Debug.Log("경로 계산: " + pathFound);
        Debug.Log("경로 상태: " + path.status);
        Debug.Log("찾은 NavMesh 위치: " + targetHit.position);

        if (pathFound && path.status == NavMeshPathStatus.PathComplete)
        {
            agent.isStopped = false;
            agent.speed = patrolSpeed;

            bool result = agent.SetDestination(targetHit.position);

            Debug.Log("최종 목적지 설정: " + result);
            Debug.Log("최종 이동 목적지: " + targetHit.position);
        }
        else
        {
            Debug.LogWarning("주변에서 연결된 이동 경로를 찾지 못했습니다.");
        }
    }
}
