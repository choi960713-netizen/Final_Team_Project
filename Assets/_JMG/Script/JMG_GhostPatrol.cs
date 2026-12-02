
using UnityEngine;
using UnityEngine.AI;

public class JMG_GhostPatrol : MonoBehaviour
{
    [Header("Waypoints")]
    [SerializeField] private Transform[] waypoints;
    [SerializeField] private float waitTime = 1.5f;

    [Header("Movement")]
    [SerializeField] private float patrolSpeed = 25f;

    private NavMeshAgent agent;
    private int currentWaypointIndex;
    private float waitTimer;
    private bool isWaiting;
    private bool isMoving;

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
    }

    private void Start()
    {
        if (agent == null)
        {
            Debug.LogError("Ghost에 NavMeshAgent가 없습니다.");
            enabled = false;
            return;
        }

        if (!agent.isOnNavMesh)
        {
            Debug.LogError("Ghost가 NavMesh 위에 없습니다.");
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
        agent.isStopped = false;

        currentWaypointIndex = 0;
        TryNextWaypoint();
    }

    private void Update()
    {
        if (!isMoving || agent.pathPending)
            return;

        if (agent.pathStatus != NavMeshPathStatus.PathComplete)
        {
            Debug.LogWarning("현재 이동 경로가 끊겼습니다.");
            TryNextWaypoint();
            return;
        }

        if (agent.remainingDistance > agent.stoppingDistance + 0.2f)
            return;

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
            TryNextWaypoint();
        }
    }

    private void TryNextWaypoint()
    {
        isMoving = false;
        agent.isStopped = true;

        for (int i = 0; i < waypoints.Length; i++)
        {
            Transform target = waypoints[currentWaypointIndex];

            currentWaypointIndex =
                (currentWaypointIndex + 1) % waypoints.Length;

            if (target == null)
                continue;

            NavMeshPath path = new NavMeshPath();

            bool calculated = agent.CalculatePath(
                target.position,
                path
            );

            Vector3 lastCorner = transform.position;

            if (path.corners.Length > 0)
            {
                lastCorner = path.corners[path.corners.Length - 1];
            }

            Debug.Log(
                target.name +
                "\nGhost 위치: " + agent.nextPosition +
                "\nWaypoint 위치: " + target.position +
                "\n경로 마지막 위치: " + lastCorner +
                "\nCalculatePath: " + calculated +
                "\nPathStatus: " + path.status
            );

            if (!calculated ||
                path.status != NavMeshPathStatus.PathComplete)
            {
                Debug.LogWarning(
                    "이동할 수 없는 Waypoint: " + target.name
                );

                continue;
            }

            agent.isStopped = false;
            agent.SetDestination(target.position);

            isMoving = true;

            Debug.Log("Ghost 이동 시작: " + target.name);
            return;
        }

        Debug.LogError(
            "모든 Waypoint로 이동할 수 없습니다. NavMesh 연결을 확인하세요."
        );
    }
}
