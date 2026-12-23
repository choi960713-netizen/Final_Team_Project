using System;
using Fusion;
using UnityEngine;

/// <summary>
/// 씬에 배치된 GridMapGenerator와 같은 오브젝트에서 사용.
/// State Authority만 Seed를 결정하고 각 peer는 같은 정적 맵을 로컬 생성.
/// 기존 KTS.NetworkManager / 지하실 생성기와 독립적이다.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(NetworkObject), typeof(CSW_GridMapGenerator))]
public class CSW_GridMapNetworkSync : NetworkBehaviour
{
    [Header("Host Seed Settings")]
    [SerializeField] private bool useRandomSeed = true;
    [SerializeField] private int fixedSeed = 12345;
    [SerializeField, Range(1, 20)] private int maxSeedAttempts = 5;

    [Header("Local Runtime Status")]
    [SerializeField] private bool localMapReady;
    [SerializeField] private int localAppliedSeed;

    // Seed 0도 유효하다. 별도 준비 플래그로 미수신 상태와 구분한다.
    [Networked] public int MapSeed { get; private set; }
    [Networked] public NetworkBool SeedReady { get; private set; }

    public bool LocalMapReady => localMapReady;
    public int LocalAppliedSeed => localAppliedSeed;

    private CSW_GridMapGenerator generator;
    private bool attemptedSeed;
    private int lastAttemptedSeed;

    private void Awake()
    {
        generator = GetComponent<CSW_GridMapGenerator>();
        if (isActiveAndEnabled && generator)
            generator.SetNetworkControlled(true);
    }

    public override void Spawned()
    {
        if (!generator) generator = GetComponent<CSW_GridMapGenerator>();
        if (!generator)
        {
            Debug.LogError("[GridMapSync] GridMapGenerator가 없습니다.", this);
            return;
        }

        generator.SetNetworkControlled(true);
        localMapReady = false;
        localAppliedSeed = 0;
        attemptedSeed = false;

        // Host와 Single 모두 State Authority. Client는 Seed를 결정하지 않는다.
        if (Object.HasStateAuthority && !SeedReady)
        {
            InitializeAuthoritativeSeed();
        }
        else
        {
            // 늦게 참가한 Client도 Spawned 시점의 Networked 상태로 생성 가능.
            TryApplyReceivedSeed();
        }
    }

    private void InitializeAuthoritativeSeed()
    {
        int attempts = useRandomSeed ? Mathf.Clamp(maxSeedAttempts, 1, 20) : 1;

        for (int i = 0; i < attempts; i++)
        {
            int candidate = useRandomSeed ? Guid.NewGuid().GetHashCode() : fixedSeed;

            // 호스트가 실제 생성에 성공한 Seed만 배포한다.
            if (!generator.TryGenerateWithSeed(candidate)) continue;

            localMapReady = true;
            localAppliedSeed = candidate;
            attemptedSeed = true;
            lastAttemptedSeed = candidate;

            MapSeed = candidate;
            SeedReady = true;

            Debug.Log($"[GridMapSync] Authority 생성/동기화 완료 | Seed: {candidate}", this);
            return;
        }

        // 실패 상태를 클라이언트가 유효한 맵으로 해석하지 않도록 SeedReady는 false 유지.
        Debug.LogError("[GridMapSync] Authority 맵 생성 실패. Seed를 배포하지 않았습니다. 생성 설정을 확인하세요.", this);
    }

    public override void Render()
    {
        // Spawned에서 준비 상태를 못 받았다면 이후 스냅샷에서 확인한다.
        // 물리적인 Instantiate는 예측/재시뮬레이션 루프에서 실행하지 않는다.
        TryApplyReceivedSeed();
    }

    private void TryApplyReceivedSeed()
    {
        if (!generator || !SeedReady) return;

        int currentSeed = MapSeed;
        if (attemptedSeed && lastAttemptedSeed == currentSeed) return;

        attemptedSeed = true;
        lastAttemptedSeed = currentSeed;

        localMapReady = generator.TryGenerateWithSeed(currentSeed);
        if (localMapReady)
        {
            localAppliedSeed = currentSeed;
            Debug.Log($"[GridMapSync] Peer 맵 생성 완료 | Seed: {currentSeed}", this);
        }
        else
        {
            // 동일 Seed를 매 프레임 재시도하지 않는다.
            Debug.LogError($"[GridMapSync] Peer 맵 생성 실패 | Seed: {currentSeed}. 모든 빌드의 그리드 설정과 프리팹을 확인하세요.", this);
        }
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        // 씬 전환 / Runner 종료 시 자기 맵의 생성물만 정리.
        // 네트워크 속성은 이 시점에 읽지 않는다.
        if (generator)
            generator.ClearGeneratedMap();

        localMapReady = false;
        localAppliedSeed = 0;
        attemptedSeed = false;
    }
}
