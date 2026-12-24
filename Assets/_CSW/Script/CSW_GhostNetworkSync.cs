using Fusion;
using UnityEngine;

/// <summary>
/// Host/Single에서만 기존 귀신 AI를 실행한다.
/// NetworkTransform으로 이동/회전, Networked 상태로 애니메이션 및 순간이동 숨김을 전달한다.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(NetworkObject), typeof(NetworkTransform), typeof(CSW_GhostPatrol))]
public class CSW_GhostNetworkSync : NetworkBehaviour
{
    [Networked] public int AnimationState { get; set; }
    [Networked] public NetworkBool GhostVisible { get; set; }

    private CSW_GhostPatrol patrol;
    private NetworkTransform networkTransform;
    private bool attached;

    public override void Spawned()
    {
        patrol = GetComponent<CSW_GhostPatrol>();
        networkTransform = GetComponent<NetworkTransform>();
        attached = true;

        if (Object.HasStateAuthority)
        {
            patrol.SetNetworkSimulation(true);
            AnimationState = patrol.CurrentGhostState;
            GhostVisible = patrol.CurrentGhostVisible;
        }
        else
        {
            // 순찰점이 없는 클라이언트에서 AI, Agent, 공격 이벤트를 차단.
            patrol.SetNetworkSimulation(false);
            patrol.ApplyNetworkPresentation(AnimationState, GhostVisible);
        }
    }

    public override void FixedUpdateNetwork()
    {
        if (!attached || !Object.HasStateAuthority || patrol == null) return;
        AnimationState = patrol.CurrentGhostState;
        GhostVisible = patrol.CurrentGhostVisible;
    }

    public override void Render()
    {
        if (!attached || Object.HasStateAuthority || patrol == null) return;
        patrol.ApplyNetworkPresentation(AnimationState, GhostVisible);
    }

    public void NotifyTeleport(Vector3 position, Quaternion rotation)
    {
        if (!attached || Object == null || !Object.IsValid ||
            !Object.HasStateAuthority || networkTransform == null) return;

        // 원래 NavMeshAgent.Warp 위치를 보간하지 않고 즉시 동기화.
        networkTransform.Teleport(position, rotation);
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        attached = false;
        if (patrol != null) patrol.SetNetworkSimulation(false);
    }
}
