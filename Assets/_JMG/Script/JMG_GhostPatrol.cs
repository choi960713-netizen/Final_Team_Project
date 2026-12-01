
using UnityEngine;
using UnityEngine.AI;
using System.Collections.Generic;

public class JMG_GhostPatrol : MonoBehaviour
{
    [Header("Random Waypoints")]
    [SerializeField] private Transform[] waypoints;
    [SerializeField] private float waitTime = 1f;

    [Header("Player Detection")]
    [SerializeField] private Transform player;
    [SerializeField] private float detectionRange = 15f;
    [SerializeField] private float eyeHeight = 1.5f;
    [SerializeField] private float playerHeight = 1f;

    [Header("Movement")]
    [SerializeField] private float patrolSpeed = 7f;
    [SerializeField] private float chaseSpeed = 10f;

    private NavMeshAgent agent;

    private int lastWaypointIndex = -1;
    private float waitTimer;
    private bool isWaiting;
    private bool isChasing;

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
    }

    private void Start()
    {
        if (!agent.isOnNavMesh)
        {
            Debug.LogError("Ghost가 NavMesh 위에 없습니다.");
            return;
        }

        SelectRandomWaypoint();
    }


    private bool previousChasing = false;

    private void Update()
    {
        if (player == null)
            return;

        bool canDetect = CanSeePlayer();

        if (canDetect)
        {
            isChasing = true;
            isWaiting = false;

            agent.speed = chaseSpeed;
            agent.isStopped = false;
            agent.SetDestination(player.position);

            if (!previousChasing)
            {
                Debug.Log("플레이어 발견!");
            }
        }
        else
        {
            if (isChasing)
            {
                Debug.Log("플레이어 감지 범위 이탈");
                isChasing = false;

                // 기존 순찰 목적지를 다시 선택
                SelectRandomWaypoint();
            }

            agent.speed = patrolSpeed;
            agent.isStopped = false;

            Patrol();
        }

        previousChasing = canDetect;
    }


    private void Patrol()
    {
        if (waypoints == null || waypoints.Length == 0)
            return;

        if (agent.pathPending)
            return;

        if (agent.remainingDistance <= agent.stoppingDistance + 0.2f)
        {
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
                SelectRandomWaypoint();
            }
        }
    }

    private void SelectRandomWaypoint()
    {
        if (waypoints.Length == 0)
            return;

        if (waypoints.Length == 1)
        {
            lastWaypointIndex = 0;
        }
        else
        {
            int newIndex;

            do
            {
                newIndex = Random.Range(0, waypoints.Length);
            }
            while (newIndex == lastWaypointIndex);

            lastWaypointIndex = newIndex;
        }

        Transform target = waypoints[lastWaypointIndex];

        if (target == null)
            return;

        NavMeshPath path = new NavMeshPath();

        if (agent.CalculatePath(target.position, path) &&
            path.status == NavMeshPathStatus.PathComplete)
        {
            agent.isStopped = false;
            agent.SetDestination(target.position);

            Debug.Log("다음 순찰 위치: " + target.name);
        }
        else
        {
            Debug.LogWarning(
                "이동할 수 없는 웨이포인트: " + target.name
            );
        }
    }



    private bool CanSeePlayer()
    {
        if (player == null)
            return false;

        Vector3 ghostPos = transform.position;
        Vector3 playerPos = player.position;

        // 높이(Y)를 제외하고 수평 거리만 계산
        ghostPos.y = 0f;
        playerPos.y = 0f;

        float distance = Vector3.Distance(ghostPos, playerPos);

        Debug.Log("플레이어 수평 거리: " + distance);

        return distance <= detectionRange;
    }

}
