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
        if (!agent || !patrol || agent.enabled) return;
        agent.enabled = true;
        patrol.enabled = true;
        foreach (var visual in visuals)
            if (visual) visual.enabled = true;
    }
}
