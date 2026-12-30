using Fusion;
using UnityEngine;
using UnityEngine.AI;

[DisallowMultipleComponent]
[RequireComponent(typeof(NetworkObject), typeof(NetworkTransform), typeof(NavMeshAgent))]
public sealed class GhostNetworkSync : NetworkBehaviour
{
    [SerializeField] private MonoBehaviour patrol;
    [SerializeField] private Animator animator;
    private static readonly int StateId = Animator.StringToHash("GhostState");
    private Renderer[] visuals;
    private NavMeshAgent agent;
    private NetworkTransform movement;
    private Vector3 lastPosition;
    private bool warpPending;
    private Quaternion modelOffset;
    private bool remote;
    [Networked] private Vector2 ChaseHeading { get; set; }

    private void Awake()
    {
        if (animator) modelOffset = animator.transform.localRotation;
    }

    private Vector2 ReadHeading()
    {
        Transform target = null;
        if (patrol is JMG_GhostGirlPatrol first) target = first.FacingTarget;
        else if (patrol is JMG_GhostMainPatrol hall) target = hall.FacingTarget;
        if (!target) return Vector2.zero;
        Vector3 delta = target.position - transform.position;
        return new Vector2(delta.x, delta.z).normalized;
    }

    // Apply absolute world yaw after animation and Fusion interpolation, even
    // when the parent still faces the previous waypoint on a remote client.
    private void LateUpdate()
    {
        if (!animator || !(patrol is JMG_GhostGirlPatrol || patrol is JMG_GhostMainPatrol)) return;
        if (remote && (!Object || !Object.IsValid)) return;
        Vector2 heading = remote ? ChaseHeading : ReadHeading();
        Quaternion offset = patrol is JMG_GhostMainPatrol hall ? hall.ModelOffset : modelOffset;
        AlignModel(animator.transform, heading, offset);
    }

    private static void AlignModel(Transform model, Vector2 heading, Quaternion offset)
    {
        if (heading.sqrMagnitude < 0.001f)
            model.localRotation = offset;
        else
            model.rotation = Quaternion.LookRotation(new Vector3(heading.x, 0f, heading.y)) * offset;
    }

    // A short NavMesh warp must also break interpolation on remote clients.
    internal void MarkWarp() => warpPending = true;

    [Networked] private int AnimationState { get; set; }
    [Networked] private NetworkBool Visible { get; set; }

    // Only the authority runs patrol logic. NetworkTransform replicates this root yaw.
    internal static void FaceTarget(NavMeshAgent agent, Transform target, float maxDegrees)
    {
        if (!target) return;
        agent.updateRotation = false;
        Transform body = agent.transform;
        Vector3 heading = target.position - body.position;
        heading.y = 0f;
        if (heading.sqrMagnitude < 0.001f) return;
        body.rotation = Quaternion.RotateTowards(body.rotation, Quaternion.LookRotation(heading), maxDegrees);
    }

    public override void Spawned()
    {
        agent = GetComponent<NavMeshAgent>();
        remote = !HasStateAuthority;
        movement = GetComponent<NetworkTransform>();
        visuals = animator.GetComponentsInChildren<Renderer>(true);
        if (HasStateAuthority)
        {
            lastPosition = transform.position;
            CaptureState();
            return;
        }

        // The scene may have been running locally before joining the host.
        patrol.StopAllCoroutines();
        patrol.enabled = false;
        agent.enabled = false;
        Render();
    }

    public override void FixedUpdateNetwork()
    {
        if (!HasStateAuthority) return;
        if (warpPending || (transform.position - lastPosition).sqrMagnitude > 4f)
        {
            movement.Teleport(transform.position, transform.rotation);
            warpPending = false;
        }
        lastPosition = transform.position;
        CaptureState();
    }

    private void CaptureState()
    {
        ChaseHeading = ReadHeading();
        AnimationState = animator.GetInteger(StateId);
        Visible = visuals.Length == 0 || visuals[0].enabled;
    }

    public override void Render()
    {
        if (HasStateAuthority) return;
        if (animator.GetInteger(StateId) != AnimationState)
            animator.SetInteger(StateId, AnimationState);
        foreach (var visual in visuals)
            if (visual && visual.enabled != Visible) visual.enabled = Visible;
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        remote = false;
        if (!agent || !patrol || agent.enabled) return;
        agent.enabled = true;
        patrol.enabled = true;
        foreach (var visual in visuals)
            if (visual) visual.enabled = true;
    }
}

// Main-thread, synchronous queries. RaycastNonAlloc returns unordered hits;
// retry a full buffer so a nearby wall cannot be lost to truncation.
internal static class GhostSight
{
    private static RaycastHit[] hits = new RaycastHit[16];

    internal static bool Available(Transform target)
    {
        if (!target || !target.gameObject.activeInHierarchy) return false;
        var status = target.GetComponentInParent<KTS.PlayerStatus>();
        return (!status || !status.IsEliminated) && !KTS.HidingWardrobe.Hidden(target);
    }

    internal static bool Clear(Transform ghost, Transform player, Vector3 from, Vector3 to)
    {
        Vector3 delta = to - from;
        float distance = delta.magnitude;
        if (distance < 0.001f) return true;
        var scene = ghost.gameObject.scene.GetPhysicsScene();
        int count;
        while (true)
        {
            count = scene.Raycast(from, delta / distance, hits, distance, ~0, QueryTriggerInteraction.Ignore);
            if (count < hits.Length) break;
            System.Array.Resize(ref hits, hits.Length * 2);
        }

        var movement = player.GetComponentInParent<KTS.PlayerMovement>();
        Transform root = movement ? movement.transform : player;
        for (int i = 0; i < count; i++)
        {
            Transform obstacle = hits[i].collider.transform;
            if (!obstacle.IsChildOf(ghost) && !obstacle.IsChildOf(root)) return false;
        }
        return true;
    }
}
