using Fusion;
using UnityEngine;

// 맵 파츠의 종류, 위치, 회전, 열린 소켓을 전송하는 데이터.
public struct CSW_MapPartData : INetworkStruct
{
    public int PrefabId;
    public Vector3 Position;
    public Quaternion Rotation;
    public uint OpenMask;
    public int ThemeId;
}

// 지하실 씬의 NetworkObject에 부착합니다.
[RequireComponent(typeof(NetworkObject))]
public class CSW_MapNetworkSync : NetworkBehaviour
{
    public const int MaxParts = 64;
    [SerializeField] private CSW_MapGenerator mapGenerator;

    [Networked, Capacity(MaxParts)]
    public NetworkArray<CSW_MapPartData> Parts => default;
    [Networked] public int PartCount { get; set; }
    [Networked] public int MapVersion { get; set; }
    [Networked] public int MapDifficulty { get; set; }

    private bool ready;
    private int pendingDifficulty;
    private int appliedVersion;

    public override void Spawned()
    {
        ready = true;
        pendingDifficulty = 0;
        appliedVersion = 0;
        ApplyLatestMap();
    }

    // 현재 테스트에서는 호스트 또는 Fusion Single만 버튼으로 생성합니다.
    public void RequestGenerate(int difficulty)
    {
        if (!ready)
        {
            Debug.LogWarning("Fusion 세션 및 씬 로딩이 완료된 후 생성하세요.");
            return;
        }
        if (!Object.HasStateAuthority)
        {
            Debug.LogWarning("맵 생성 버튼은 호스트만 사용할 수 있습니다.");
            return;
        }
        if (difficulty < 1 || difficulty > 5) return;
        pendingDifficulty = difficulty;
    }

    public override void FixedUpdateNetwork()
    {
        if (!Object.HasStateAuthority || pendingDifficulty == 0) return;
        int difficulty = pendingDifficulty;
        pendingDifficulty = 0;
        if (mapGenerator == null)
        {
            Debug.LogError("MapGenerator를 등록하세요.");
            return;
        }
        if (!mapGenerator.TryGenerateLayout(difficulty, out CSW_MapPartData[] data))
        {
            Debug.LogError($"난이도 {difficulty}: 랜덤/예비 맵 생성 실패. 새 MapVersion을 발행하지 않습니다.");
            return;
        }
        if (data.Length > MaxParts) return;

        // 하나의 네트워크 상태로 확정 결과를 저장합니다.
        for (int i = 0; i < data.Length; i++) Parts.Set(i, data[i]);
        PartCount = data.Length;
        MapDifficulty = difficulty;
        MapVersion++;
        // 호스트는 렌더 프레임을 기다리지 않고 충돌체를 생성합니다.
        ApplyLatestMap();
    }

    public override void Render()
    {
        ApplyLatestMap();
    }

    private void ApplyLatestMap()
    {
        if (!ready || MapVersion == 0 || MapVersion == appliedVersion) return;
        if (PartCount <= 0 || PartCount > MaxParts || mapGenerator == null) return;

        CSW_MapPartData[] data = new CSW_MapPartData[PartCount];
        for (int i = 0; i < data.Length; i++) data[i] = Parts[i];
        if (mapGenerator.BuildFromData(data))
        {
            appliedVersion = MapVersion;
            // 클라이언트는 맵만 복원한다. 귀신은 Host/Single의 Runner.Spawn으로 수신.
            if (Object.HasStateAuthority)
                mapGenerator.SpawnNetworkGhosts(Runner, MapDifficulty);

            Debug.Log($"공유 맵 적용 완료: Version {appliedVersion}, 파츠 {data.Length}개");
        }
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        ready = false;
        pendingDifficulty = 0;
        appliedVersion = 0;
        if (mapGenerator != null) mapGenerator.ClearMap();
    }
}
