
using UnityEngine;
using UnityEngine.AI;

public class JMG_GhostPatrol : MonoBehaviour
{
    [Header("Patrol")]
    [SerializeField] private Transform[] waypoints;

    [Header("Player Detection")]
    [SerializeField] private Transform player;
    [SerializeField] private float detectionRange = 8f;
    [SerializeField] private float eyeHeight = 1.5f;

    [Header("Movement")]
    [SerializeField] private float patrolSpeed = 2.5f;
    [SerializeField] private float chaseSpeed = 4.5f;

    private NavMeshAgent agent;
    private int currentIndex = 0;
    private bool isChasing = false;

    private void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
    }

    private void Start()
    {
        if (waypoints.Length > 0)
            MoveToNextWaypoint();
    }

    private void Update()
    {
        if (player == null) return;

        isChasing = CanSeePlayer();

        if (isChasing)
        {
            agent.speed = chaseSpeed;
            agent.SetDestination(player.position);
        }
        else
        {
            agent.speed = patrolSpeed;

            if (!agent.pathPending &&
                agent.remainingDistance <= agent.stoppingDistance + 0.1f)
            {
                MoveToNextWaypoint();
            }
        }
    }

    private bool CanSeePlayer()
    {
        Vector3 origin = transform.position + Vector3.up * eyeHeight;
        Vector3 target = player.position + Vector3.up * 1f;

        Vector3 direction = target - origin;
        float distance = direction.magnitude;

        if (distance > detectionRange)
            return false;

        if (Physics.Raycast(origin, direction.normalized,
            out RaycastHit hit, detectionRange))
        {
            return hit.transform == player ||
                   hit.transform.IsChildOf(player);
        }

        return false;
    }

    private void MoveToNextWaypoint()
    {
        if (waypoints.Length == 0) return;

        agent.SetDestination(waypoints[currentIndex].position);
        currentIndex = (currentIndex + 1) % waypoints.Length;
    }
}
