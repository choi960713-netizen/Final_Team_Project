
using Fusion;
using Fusion.Addons.SimpleKCC;
using KTS;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(NavMeshAgent))]
public class JMG_GhostSeniorMaidPatrol : NetworkBehaviour
{
    private enum MaidState
    {
        Patrol,
        SoundWait,
        Investigate,
        Search,
        Return,
        Chase,
        Attack,
        Recovery
    }

    [Header("Patrol")]
    [SerializeField] private Transform[] waypoints;
    [SerializeField] private BoxCollider patrolArea;
    [SerializeField, Min(0.1f)] private float patrolSpeed = 2f;
    [SerializeField, Min(0f)] private float waypointWaitTime = 3f;
    [SerializeField, Min(0.1f)] private float navMeshSampleRadius = 2f;

    [Header("Sound Detection")]
    [SerializeField, Min(0f)] private float crouchSoundRange = 0.5f;
    [SerializeField, Min(0f)] private float walkSoundRange = 3f;
    [SerializeField, Min(0f)] private float runSoundRange = 7f;

    [SerializeField, Min(0.05f)] private float crouchSoundInterval = 1.5f;
    [SerializeField, Min(0.05f)] private float walkSoundInterval = 0.8f;
    [SerializeField, Min(0.05f)] private float runSoundInterval = 0.4f;

    [SerializeField, Min(0f)] private float soundInvestigateTime = 1.5f;
    [SerializeField, Min(0.1f)] private float investigateSpeed = 2.5f;
    [SerializeField, Min(0.1f)] private float soundArrivalDistance = 1f;
    [SerializeField, Min(0f)] private float soundSearchDuration = 3f;

    [Header("Player Detection")]
    [SerializeField, Min(0.1f)] private float detectionRange = 8f;
    [SerializeField, Range(1f, 360f)] private float viewAngle = 100f;
    [SerializeField, Min(0.1f)] private float eyeHeight = 1.5f;
    [SerializeField, Min(0.1f)] private float playerHeight = 1f;
    [SerializeField, Min(0f)] private float maxVerticalDifference = 1.5f;
    [SerializeField] private LayerMask obstacleMask = ~0;

    [Header("Chase")]
    [SerializeField, Min(0.1f)] private float chaseSpeed = 4f;
    [SerializeField, Min(0.01f)] private float chaseUpdateInterval = 0.2f;
    [SerializeField, Min(0f)] private float losePlayerSearchDuration = 5f;

    [Header("Attack")]
    [SerializeField, Min(0.1f)] private float attackRange = 1.5f;
    [SerializeField, Min(0.1f)] private float attackAnimationDuration = 1f;
    [SerializeField, Min(0f)] private float attackHitTime = 0.4f;
    [SerializeField, Min(0f)] private float attackRecoveryDuration = 1.5f;
    [SerializeField, Min(0)] private int attackDamage = 1;

    [Header("Animation")]
    [SerializeField] private Animator animator;
    [SerializeField] private string animatorStateParameter = "GhostState";
    [SerializeField] private int idleState = 0;
    [SerializeField] private int moveState = 1;
    [SerializeField] private int chaseState = 2;
    [SerializeField] private int attackState = 3;
    [SerializeField] private int recoveryState = 0;

    [Header("Debug")]
    [SerializeField] private bool debugLog = true;
    [SerializeField] private bool showSoundRanges = true;

    private NavMeshAgent agent;
    private MaidState state = MaidState.Patrol;

    private readonly List<PlayerMovement> players = new();

    private Transform targetPlayer;

    private Vector3 soundPosition;
    private Vector3 lastKnownPlayerPosition;

    private int waypointIndex;

    private float timer;
    private float waitTimer;
    private float destinationTimer;
    private float attackTimer;
    private float recoveryTimer;

    private bool hasAppliedDamage;
    private bool waitingAtWaypoint;

    private readonly Dictionary<PlayerMovement, float> soundTimers = new();

    public override void Spawned()
    {
        agent = GetComponent<NavMeshAgent>();

        // AI는 Host에서만 실행
        if (!HasStateAuthority)
        {
            agent.enabled = false;
            return;
        }

        if (!agent.isOnNavMesh)
        {
            Debug.LogError("[Maid] NavMesh 위에 배치되지 않았습니다.", this);
            enabled = false;
            return;
        }

        if (waypoints == null || waypoints.Length == 0)
        {
            Debug.LogError("[Maid] Waypoint를 설정해야 합니다.", this);
            enabled = false;
            return;
        }

        if (animator == null)
            animator = GetComponentInChildren<Animator>(true);

        if (animator != null)
            animator.applyRootMotion = false;

        agent.speed = patrolSpeed;
        agent.acceleration = 8f;
        agent.angularSpeed = 240f;
        agent.stoppingDistance = 0.2f;

        MoveToNextWaypoint();
    }

    private void Update()
    {
        if (!HasStateAuthority || agent == null ||
            !agent.enabled || !agent.isOnNavMesh)
            return;

        UpdatePlayerList();

        // 소음 감지와 시야 감지는 추격 중에도 수행
        if (state != MaidState.Attack &&
            state != MaidState.Recovery)
        {
            Transform visible = FindVisiblePlayer();

            if (visible != null && state != MaidState.Chase)
            {
                StartChase(visible);
            }
        }

        switch (state)
        {
            case MaidState.Patrol:
                UpdatePatrol();
                break;

            case MaidState.SoundWait:
                UpdateSoundWait();
                break;

            case MaidState.Investigate:
                UpdateInvestigate();
                break;

            case MaidState.Search:
                UpdateSearch();
                break;

            case MaidState.Return:
                UpdateReturn();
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

        UpdateSoundDetection();
    }

    // =====================================================
    // PLAYER LIST
    // =====================================================

    private void UpdatePlayerList()
    {
        players.Clear();

        GameObject[] objects = GameObject.FindGameObjectsWithTag("Player");

        foreach (GameObject obj in objects)
        {
            if (obj == null || !obj.activeInHierarchy)
                continue;

            PlayerMovement movement =
                obj.GetComponentInParent<PlayerMovement>();

            if (movement != null && !players.Contains(movement))
                players.Add(movement);
        }
    }

    // =====================================================
    // SOUND DETECTION
    // =====================================================

    private void UpdateSoundDetection()
    {
        if (state == MaidState.Chase ||
            state == MaidState.Attack ||
            state == MaidState.Recovery)
            return;

        foreach (PlayerMovement player in players)
        {
            if (player == null)
                continue;

            if (!IsInsidePatrolArea(player.transform.position))
                continue;

            SimpleKCC kcc = player.GetComponent<SimpleKCC>();

            if (kcc == null)
                continue;

            Vector3 velocity = Vector3.ProjectOnPlane(
                kcc.RealVelocity, Vector3.up);

            float speed = velocity.magnitude;

            // 이동하지 않으면 발소리 없음
            if (speed < 0.15f)
            {
                soundTimers.Remove(player);
                continue;
            }

            bool crouching = player.IsCrouching;

            float soundRange;
            float soundInterval;

            if (crouching)
            {
                soundRange = crouchSoundRange;
                soundInterval = crouchSoundInterval;
            }
            else if (speed >= 4.8f)
            {
                soundRange = runSoundRange;
                soundInterval = runSoundInterval;
            }
            else
            {
                soundRange = walkSoundRange;
                soundInterval = walkSoundInterval;
            }

            if (!soundTimers.ContainsKey(player))
                soundTimers[player] = 0f;

            soundTimers[player] += Time.deltaTime;

            if (soundTimers[player] < soundInterval)
                continue;

            soundTimers[player] = 0f;

            float distance = Vector3.Distance(
                transform.position,
                player.transform.position);

            if (distance > soundRange)
                continue;

            // 소리가 발생한 위치 확인
            HearSound(player.transform.position, soundRange, distance);
        }
    }

    private void HearSound(
        Vector3 position,
        float soundRange,
        float distance)
    {
        if (state == MaidState.Chase ||
            state == MaidState.Attack ||
            state == MaidState.Recovery)
            return;

        if (distance > soundRange)
            return;

        if (!TrySampleInsidePatrol(position, out Vector3 point))
            return;

        soundPosition = point;

        state = MaidState.Investigate;
        timer = soundInvestigateTime;

        agent.isStopped = true;
        agent.ResetPath();

        SetAnimation(idleState);

        if (debugLog)
        {
            Debug.Log(
                "[Maid] 발소리 감지! 거리: " +
                distance.ToString("F1") + "m", this);
        }
    }

    // =====================================================
    // PATROL
    // =====================================================

    private void UpdatePatrol()
    {
        if (agent.pathPending)
            return;

        if (agent.remainingDistance <= agent.stoppingDistance + 0.2f)
        {
            state = MaidState.SoundWait;

            waitingAtWaypoint = true;
            waitTimer = waypointWaitTime;

            agent.isStopped = true;
            SetAnimation(idleState);
        }
    }

    private void UpdateSoundWait()
    {
        waitTimer -= Time.deltaTime;

        if (waitTimer <= 0f)
        {
            waitingAtWaypoint = false;
            MoveToNextWaypoint();
        }
    }

    private void MoveToNextWaypoint()
    {
        if (waypoints == null || waypoints.Length == 0)
            return;

        for (int i = 0; i < waypoints.Length; i++)
        {
            Transform point = waypoints[waypointIndex];

            waypointIndex =
                (waypointIndex + 1) % waypoints.Length;

            if (point == null)
                continue;

            if (!TrySampleInsidePatrol(
                point.position, out Vector3 destination))
                continue;

            agent.isStopped = false;
            agent.speed = patrolSpeed;

            if (agent.SetDestination(destination))
            {
                state = MaidState.Patrol;
                SetAnimation(moveState);
                return;
            }
        }

        Debug.LogWarning(
            "[Maid] 이동 가능한 Waypoint가 없습니다.", this);

        agent.isStopped = true;
        state = MaidState.SoundWait;
    }

    // =====================================================
    // INVESTIGATE SOUND
    // =====================================================

    private void UpdateInvestigate()
    {
        timer -= Time.deltaTime;

        if (timer > 0f)
        {
            RotateToward(soundPosition);
            return;
        }

        agent.isStopped = false;
        agent.speed = investigateSpeed;

        if (!TrySetDestination(soundPosition))
        {
            ReturnToPatrol();
            return;
        }

        state = MaidState.Search;
        timer = soundSearchDuration;

        SetAnimation(moveState);
    }

    // =====================================================
    // SEARCH
    // =====================================================

    private void UpdateSearch()
    {
        if (agent.pathPending)
            return;

        if (agent.remainingDistance <= soundArrivalDistance)
        {
            agent.isStopped = true;

            RotateToward(soundPosition);

            timer -= Time.deltaTime;

            if (timer <= 0f)
                ReturnToPatrol();
        }
    }

    // =====================================================
    // RETURN
    // =====================================================

    private void ReturnToPatrol()
    {
        targetPlayer = null;

        state = MaidState.Return;

        waitingAtWaypoint = false;

        agent.isStopped = false;
        agent.speed = patrolSpeed;

        if (!TrySetDestination(GetNearestWaypointPosition()))
        {
            MoveToNextWaypoint();
            return;
        }

        SetAnimation(moveState);

        if (debugLog)
            Debug.Log("[Maid] 순찰 경로로 복귀합니다.", this);
    }

    private void UpdateReturn()
    {
        if (agent.pathPending)
            return;

        if (agent.remainingDistance <= agent.stoppingDistance + 0.2f)
            MoveToNextWaypoint();
    }

    private Vector3 GetNearestWaypointPosition()
    {
        Transform nearest = null;
        float bestDistance = float.PositiveInfinity;

        foreach (Transform point in waypoints)
        {
            if (point == null)
                continue;

            float distance =
                (point.position - transform.position).sqrMagnitude;

            if (distance < bestDistance)
            {
                bestDistance = distance;
                nearest = point;
            }
        }

        return nearest != null
            ? nearest.position
            : transform.position;
    }

    // =====================================================
    // PLAYER VISION
    // =====================================================

    private Transform FindVisiblePlayer()
    {
        Transform closest = null;
        float closestDistance = detectionRange;

        foreach (PlayerMovement player in players)
        {
            if (player == null ||
                !player.gameObject.activeInHierarchy)
                continue;

            Transform candidate = player.transform;

            if (!IsInsidePatrolArea(candidate.position))
                continue;

            if (Mathf.Abs(
                transform.position.y - candidate.position.y)
                > maxVerticalDifference)
                continue;

            float distance = Vector3.Distance(
                transform.position, candidate.position);

            if (distance > closestDistance)
                continue;

            if (!CanSeePlayer(candidate))
                continue;

            closest = candidate;
            closestDistance = distance;
        }

        return closest;
    }

    private bool CanSeePlayer(Transform target)
    {
        Vector3 origin =
            transform.position + Vector3.up * eyeHeight;

        Vector3 targetPosition =
            target.position + Vector3.up * playerHeight;

        Vector3 direction = targetPosition - origin;

        float distance = direction.magnitude;

        if (distance <= 0.001f || distance > detectionRange)
            return false;

        float angle = Vector3.Angle(
            transform.forward,
            direction.normalized);

        if (angle > viewAngle * 0.5f)
            return false;

        if (Physics.Raycast(
            origin,
            direction.normalized,
            out RaycastHit hit,
            distance,
            obstacleMask,
            QueryTriggerInteraction.Ignore))
        {
            Transform hitTransform = hit.transform;

            if (hitTransform == target ||
                hitTransform.IsChildOf(target) ||
                target.IsChildOf(hitTransform))
                return true;

            return false;
        }

        return true;
    }

    // =====================================================
    // CHASE
    // =====================================================

    private void StartChase(Transform target)
    {
        targetPlayer = target;

        lastKnownPlayerPosition = target.position;

        state = MaidState.Chase;

        destinationTimer = 0f;
        waitingAtWaypoint = false;

        agent.isStopped = false;
        agent.speed = chaseSpeed;
        agent.ResetPath();

        SetAnimation(chaseState);

        if (debugLog)
            Debug.Log("[Maid] 플레이어 발견! 추격 시작", this);
    }

    private void UpdateChase()
    {
        if (targetPlayer == null ||
            !targetPlayer.gameObject.activeInHierarchy)
        {
            BeginLastPositionSearch();
            return;
        }

        if (!IsInsidePatrolArea(targetPlayer.position))
        {
            BeginLastPositionSearch();
            return;
        }

        lastKnownPlayerPosition = targetPlayer.position;

        float distance = Vector3.Distance(
            transform.position,
            targetPlayer.position);

        // 공격 거리 도달
        if (distance <= attackRange)
        {
            StartAttack();
            return;
        }

        // 시야에서 놓친 경우 마지막 위치 수색
        if (!CanSeePlayer(targetPlayer))
        {
            BeginLastPositionSearch();
            return;
        }

        destinationTimer -= Time.deltaTime;

        if (destinationTimer <= 0f)
        {
            if (!TrySetDestination(targetPlayer.position))
            {
                BeginLastPositionSearch();
                return;
            }

            destinationTimer = chaseUpdateInterval;
        }

        agent.speed = chaseSpeed;

        SetAnimation(chaseState);
    }

    private void BeginLastPositionSearch()
    {
        targetPlayer = null;

        state = MaidState.Search;

        timer = losePlayerSearchDuration;

        agent.isStopped = false;
        agent.speed = investigateSpeed;

        if (!TrySetDestination(lastKnownPlayerPosition))
        {
            ReturnToPatrol();
            return;
        }

        SetAnimation(moveState);

        if (debugLog)
            Debug.Log("[Maid] 플레이어를 놓쳤습니다. 마지막 위치 수색", this);
    }

    // =====================================================
    // ATTACK
    // =====================================================

    private void StartAttack()
    {
        if (targetPlayer == null)
            return;

        state = MaidState.Attack;

        attackTimer = attackAnimationDuration;
        hasAppliedDamage = false;

        agent.isStopped = true;
        agent.ResetPath();

        RotateToward(targetPlayer.position);

        SetAnimation(attackState);

        if (debugLog)
            Debug.Log("[Maid] 공격 시작!", this);
    }

    private void UpdateAttack()
    {
        attackTimer -= Time.deltaTime;

        float elapsed =
            attackAnimationDuration - attackTimer;

        if (!hasAppliedDamage && elapsed >= attackHitTime)
            ApplyAttackDamage();

        if (attackTimer <= 0f)
        {
            state = MaidState.Recovery;

            recoveryTimer = attackRecoveryDuration;

            SetAnimation(recoveryState);
        }
    }

    private void ApplyAttackDamage()
    {
        hasAppliedDamage = true;

        if (targetPlayer == null ||
            !targetPlayer.gameObject.activeInHierarchy)
            return;

        float distance = Vector3.Distance(
            transform.position,
            targetPlayer.position);

        if (distance > attackRange)
            return;

        KTS.PlayerStatus status =
            targetPlayer.GetComponentInParent<KTS.PlayerStatus>();

        if (status == null)
        {
            Debug.LogWarning(
                "[Maid] PlayerStatus를 찾지 못했습니다.", this);
            return;
        }

        status.RPC_TakeDamage(attackDamage);

        if (debugLog)
            Debug.Log("[Maid] 공격 적중! 데미지: " + attackDamage, this);
    }

    // =====================================================
    // RECOVERY
    // =====================================================

    private void UpdateRecovery()
    {
        recoveryTimer -= Time.deltaTime;

        if (recoveryTimer > 0f)
            return;

        Transform visible = FindVisiblePlayer();

        if (visible != null)
        {
            StartChase(visible);
        }
        else
        {
            BeginLastPositionSearch();
        }
    }

    // =====================================================
    // NAVMESH
    // =====================================================

    private bool TrySetDestination(Vector3 position)
    {
        if (!TrySampleInsidePatrol(position, out Vector3 point))
            return false;

        return agent.SetDestination(point);
    }

    private bool TrySampleInsidePatrol(
        Vector3 position,
        out Vector3 result)
    {
        result = position;

        if (patrolArea != null && patrolArea.enabled)
        {
            result = ClampToPatrolArea(position);
        }

        if (!NavMesh.SamplePosition(
            result,
            out NavMeshHit hit,
            navMeshSampleRadius,
            agent.areaMask))
            return false;

        if (!IsInsidePatrolArea(hit.position))
            return false;

        result = hit.position;

        return true;
    }

    private Vector3 ClampToPatrolArea(Vector3 position)
    {
        if (patrolArea == null || !patrolArea.enabled)
            return position;

        Vector3 local =
            patrolArea.transform.InverseTransformPoint(position);

        Vector3 center = patrolArea.center;
        Vector3 half = patrolArea.size * 0.5f;

        local.x = Mathf.Clamp(
            local.x, center.x - half.x, center.x + half.x);

        local.z = Mathf.Clamp(
            local.z, center.z - half.z, center.z + half.z);

        local.y = center.y;

        return patrolArea.transform.TransformPoint(local);
    }

    private bool IsInsidePatrolArea(Vector3 position)
    {
        if (patrolArea == null || !patrolArea.enabled)
            return true;

        Vector3 local =
            patrolArea.transform.InverseTransformPoint(position);

        Vector3 center = patrolArea.center;
        Vector3 half = patrolArea.size * 0.5f;

        return local.x >= center.x - half.x &&
               local.x <= center.x + half.x &&
               local.z >= center.z - half.z &&
               local.z <= center.z + half.z;
    }

    // =====================================================
    // ROTATION / ANIMATION
    // =====================================================

    private void RotateToward(Vector3 position)
    {
        Vector3 direction = position - transform.position;

        direction.y = 0f;

        if (direction.sqrMagnitude < 0.001f)
            return;

        Quaternion targetRotation =
            Quaternion.LookRotation(direction.normalized);

        transform.rotation = Quaternion.RotateTowards(
            transform.rotation,
            targetRotation,
            360f * Time.deltaTime);
    }

    private void SetAnimation(int value)
    {
        if (animator == null ||
            string.IsNullOrEmpty(animatorStateParameter))
            return;

        int hash = Animator.StringToHash(animatorStateParameter);

        if (animator.GetInteger(hash) != value)
            animator.SetInteger(hash, value);
    }

    // =====================================================
    // DEBUG
    // =====================================================

    private void OnDrawGizmosSelected()
    {
        if (showSoundRanges)
        {
            Gizmos.color = Color.green;
            Gizmos.DrawWireSphere(transform.position, crouchSoundRange);

            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, walkSoundRange);

            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(transform.position, runSoundRange);
        }

        Gizmos.color = Color.cyan;

        if (patrolArea != null)
        {
            Gizmos.matrix = patrolArea.transform.localToWorldMatrix;
            Gizmos.DrawWireCube(
                patrolArea.center,
                patrolArea.size);

            Gizmos.matrix = Matrix4x4.identity;
        }

        Gizmos.color = Color.white;

        Gizmos.DrawWireSphere(
            transform.position,
            detectionRange);

        Gizmos.color = Color.red;

        Gizmos.DrawWireSphere(
            transform.position,
            attackRange);
    }
}
