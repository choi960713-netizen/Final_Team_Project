using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.AI.Navigation;
using UnityEngine.AI;

public class CSW_MapGenerator : MonoBehaviour
{
    [Header("맵 파츠 프리팹")]
    public CSW_MapModule bigSizeRoom;
    [Header("시작 방 (큰 방 1개 대체)")]
    public CSW_MapModule startRoom;
    private const int StartRoomId = 7;
    private const int TreasureRoomId = 8;
    [Header("보물방 (난이도마다 1개)")]
    public CSW_MapModule treasureRoom;
    public CSW_MapModule CurrentTreasureRoom { get; private set; }
    private int activeTreasureDistance = 2;
    public CSW_StartRoom CurrentStartRoom { get; private set; }
    [Header("나머지 맵 파츠")]
    public CSW_MapModule middleSizeRoom;
    public CSW_MapModule smallSizeRoom;

    public CSW_MapModule normalHallway;
    public CSW_MapModule narrowHallway;

    public CSW_MapModule crossHallway4Dir;
    public CSW_MapModule crossHallway3Dir;

    [System.Serializable]
    public class DifficultySetting
    {
        [Min(2)] public int minTreasureDistance = 2;
        [Min(0)] public int bigRoomCount;
        [Min(0)] public int middleRoomCount;
        [Min(0)] public int smallRoomCount;

        [Min(0)] public int normalHallwayCount;
        [Min(0)] public int narrowHallwayCount;

        [Min(0)] public int cross4DirCount;
        [Min(0)] public int cross3DirCount;

        public int[] GetCounts()
        {
            return new int[]
            {
                bigRoomCount,
                middleRoomCount,
                smallRoomCount,
                normalHallwayCount,
                narrowHallwayCount,
                cross4DirCount,
                cross3DirCount
            };
        }
    }

    [Header("난이도별 생성 설정 (1~5)")]
    public DifficultySetting[] difficulties =
        new DifficultySetting[5]
        {
            new DifficultySetting { minTreasureDistance = 3 },
            new DifficultySetting { minTreasureDistance = 4 },
            new DifficultySetting { minTreasureDistance = 5 },
            new DifficultySetting { minTreasureDistance = 6 },
            new DifficultySetting { minTreasureDistance = 7 }
        };

    [Header("생성 옵션")]
    [Min(1)] public int maxGenerationAttempts = 10;
    [Min(1)] public int maxSearchSteps = 3000;

    [Header("연결 및 중첩 허용 오차")]
    public float socketTolerance = 0.01f;
    public float overlapTolerance = 0.001f;

    [Header("문지방 자동 생성")]
    public GameObject thresholdPrefab;
    public float thresholdHeightOffset = 0f;

    [Header("Photon Fusion (선택)")]
    public bool useNetwork;
    public CSW_MapNetworkSync networkSync;

    [Header("자동 생성 테스트 (난이도 5 고정)")]
    [Tooltip("체크하면 난이도 선택 UI 없이 씬 시작 시 5단계 지하실을 1회 자동 생성합니다.")]
    public bool autoGenerateLevel5 = true;

    private IEnumerator Start()
    {
        if (!autoGenerateLevel5) yield break;

        // 기존 로컬 테스트 기능도 유지한다.
        if (!useNetwork)
        {
            Debug.Log("[BasementTest] 로컬 난이도 5 자동 생성", this);
            GenerateMap(5);
            yield break;
        }

        if (networkSync == null)
        {
            Debug.LogError("[BasementTest] Network Sync를 연결하세요.", this);
            yield break;
        }

        Debug.Log("[BasementTest] Fusion 등록 대기 중...", this);

        // Play 진입 후 F1/F3을 누르기 전에는 Runner가 없으므로 대기.
        // 씬 네트워크 오브젝트가 등록되기 전에는 RPC를 호출하지 않는다.
        while (autoGenerateLevel5 && networkSync != null &&
               (networkSync.Object == null || !networkSync.Object.IsValid))
        {
            yield return null;
        }

        // NetworkSync의 Spawned 초기화가 완료된 다음 프레임에 실행한다.
        yield return null;

        if (!autoGenerateLevel5 || !useNetwork || networkSync == null ||
            networkSync.Object == null || !networkSync.Object.IsValid)
            yield break;

        // Host/Single만 생성 요청. Client는 기존 MapNetworkSync를 통해 데이터를 수신.
        if (!networkSync.Object.HasStateAuthority) yield break;

        if (generatedMap != null) yield break;

        Debug.Log("[BasementTest] Authority 난이도 5 자동 생성 요청", this);
        GenerateMap(5);
    }

    private CSW_MapModule[] prefabs;

    private void RefreshPrefabs()
    {
        prefabs = new CSW_MapModule[]
        {
            bigSizeRoom, middleSizeRoom, smallSizeRoom,
            normalHallway, narrowHallway,
            crossHallway4Dir, crossHallway3Dir, startRoom, treasureRoom
        };
    }

    [Header("유령 생성 (로컬 / 네트워크)")]
    public CSW_GhostSpawner ghostSpawner;
    private int localDifficulty = 1;

    [Header("예비 맵 설정")]
    public CSW_FallbackMapLibrary fallbackLibrary;
    public bool forceFallback;
    public bool randomizeFallbackThemes = false;
    [Range(1, 5)] public int fallbackTestDifficulty = 1;
    public int[] fallbackTargetCounts = { 3, 3, 5, 5, 5 };
    [Min(1)] public int fallbackGenerationCallsPerLevel = 30;
    private CSW_MapPartData[] lastLocalMap;
    private int lastLocalMapDifficulty;

    private GameObject generatedMap;

    private int searchSteps;
    private int overlapRejects, rotationRejects, socketRejects;
    private int finalRejects, capacityRejects, deepestPlacement;
    private string lastUnmetConnections;
    private bool stepLimitReached;

    [Header("탐색 진단")]
    public bool logIndividualOverlaps = false;

    private readonly List<Placement> placements =
        new List<Placement>();

    // 생성 예정 파츠의 데이터
    private class Placement
    {
        public CSW_MapModule prefab;

        public Vector3 position;
        public Quaternion rotation;

        public Bounds[] bounds;

        public bool[] connected;
        public readonly HashSet<Placement> neighbors = new HashSet<Placement>();

        public int ConnectionCount
        {
            get
            {
                int count = 0;

                foreach (bool value in connected)
                {
                    if (value)
                        count++;
                }

                return count;
            }
        }

        public Vector3 SocketPosition(int index)
        {
            Transform socket = prefab.sockets[index].transform;

            Vector3 localPosition = prefab.transform.InverseTransformPoint(prefab.sockets[index].ConnectionPosition);
            return position + rotation * localPosition;
        }

        public Quaternion SocketRotation(int index)
        {
            Transform socket = prefab.sockets[index].transform;

            Quaternion localRotation = Quaternion.Inverse(prefab.transform.rotation) * socket.rotation;

            return rotation * localRotation;
        }
    }

    private class SocketTarget
    {
        public Placement module;
        public int socketIndex;
    }

    private class Connection
    {
        public Placement existingModule;
        public int existingSocket;
        public int newSocket;
    }

    // UI 버튼에서 호출하는 함수 (1~5)
    public void GenerateMap(int difficulty)
    {
        if (useNetwork)
        {
            if (networkSync == null)
            {
                Debug.LogError("MapNetworkSync를 등록하세요.");
                return;
            }
            networkSync.RequestGenerate(difficulty);
            return;
        }

        if (TryGenerateLayout(difficulty, out CSW_MapPartData[] data))
        {
            localDifficulty = difficulty;
            if (BuildFromData(data))
            {
                lastLocalMap = (CSW_MapPartData[])data.Clone();
                lastLocalMapDifficulty = difficulty;
            }
        }
    }

    // 프리팹 생성 없이 맵 배치 데이터만 계산
    public bool TryGenerateLayout(int difficulty, out CSW_MapPartData[] data)
    {
        return TryGenerateLayoutInternal(difficulty, true, out data);
    }

    private bool TryGenerateLayoutInternal(int difficulty, bool allowFallback, out CSW_MapPartData[] data)
    {
        data = null;
        if (difficulties == null || difficulty < 1 || difficulty > 5 ||
            difficulty > difficulties.Length)
        {
            Debug.LogError("잘못된 난이도입니다.");
            return false;
        }

        RefreshPrefabs();

        DifficultySetting setting =
            difficulties[difficulty - 1];

        if (setting == null)
            return false;

        int[] counts = setting.GetCounts();
        if (counts[0] < 1)
        {
            Debug.LogError("시작 방을 포함하여 큰 방 개수를 1개 이상 설정하세요.");
            return false;
        }
        int[] requestedCounts = new int[prefabs.Length];
        System.Array.Copy(counts, requestedCounts, counts.Length);
        requestedCounts[0]--;
        requestedCounts[StartRoomId] = 1;
        // 시작 방을 제외한 큰 방을 우선 대체. 없으면 작은 방, 중간 방 순.
        int replaceType = requestedCounts[0] > 0 ? 0 :
            requestedCounts[2] > 0 ? 2 : requestedCounts[1] > 0 ? 1 : -1;
        if (replaceType >= 0) requestedCounts[replaceType]--;
        // 대체할 일반 방이 없으면 보물방 1개를 추가.
        requestedCounts[TreasureRoomId] = 1;
        activeTreasureDistance = Mathf.Max(2, setting.minTreasureDistance);
        if (treasureRoom == null || treasureRoom.sockets == null ||
            treasureRoom.sockets.Length != 1 || RequiredConnections(treasureRoom) != 1)
        {
            Debug.LogError("TreasureRoom: 프리팹, 소켓 1개, 필수 연결 1개를 확인하세요.");
            return false;
        }
        for (int i = 0; i < TreasureRoomId; i++)
            if (prefabs[i] == treasureRoom)
            {
                Debug.LogError("TreasureRoom은 다른 파츠와 별도의 프리팹이어야 합니다.");
                return false;
            }
        if (startRoom == null || !startRoom.TryGetComponent<CSW_StartRoom>(out var startInfo) || !startInfo.HasValidSpawnPoints())
        {
            Debug.LogError("StartRoom 프리팹과 스폰 포인트 4개를 확인하세요.");
            return false;
        }

        int totalCount = 0;

        for (int i = 0; i < requestedCounts.Length; i++)
        {
            if (requestedCounts[i] < 0)
            {
                Debug.LogError("생성 개수가 잘못되었습니다.");
                return false;
            }

            totalCount += requestedCounts[i];

            if (requestedCounts[i] == 0)
                continue;

            if (prefabs[i] == null ||
                prefabs[i].sockets == null ||
                prefabs[i].sockets.Length < (i == TreasureRoomId ? 1 : 2))
            {
                Debug.LogError(
                    $"파츠 {i}의 프리팹 또는 소켓을 확인하세요."
                );

                return false;
            }

            int required = RequiredConnections(prefabs[i]);
            if (required < 1 || required > prefabs[i].sockets.Length)
            {
                Debug.LogError($"{prefabs[i].name}: 필수 연결 수 {required}가 올바르지 않습니다.");
                return false;
            }

            foreach (CSW_DoorSocket socket in prefabs[i].sockets)
            {
                if (socket == null)
                {
                    Debug.LogError("등록되지 않은 소켓이 있습니다.");
                    return false;
                }
            }

            if (prefabs[i].sockets.Length > 32 ||
                new HashSet<CSW_DoorSocket>(prefabs[i].sockets).Count != prefabs[i].sockets.Length ||
                prefabs[i].boundsList == null || prefabs[i].boundsList.Length == 0 ||
                (prefabs[i].transform.localScale - Vector3.one).sqrMagnitude > 0.000001f)
            {
                Debug.LogError($"파츠 {i}: 소켓(최대 32개), Bounds List, Scale을 확인하세요.");
                return false;
            }

            foreach (var area in prefabs[i].boundsList)
            {
                if (area == null || area.size.x <= 0 || area.size.y <= 0 || area.size.z <= 0)
                {
                    Debug.LogError($"파츠 {i}: 점유 영역이 잘못되었습니다.");
                    return false;
                }
            }
        }

        if (totalCount < 3 || totalCount > CSW_MapNetworkSync.MaxParts)
        {
            Debug.LogWarning(
                "전체 파츠 수는 3~64개로 설정하세요."
            );

            return false;
        }

        if (activeTreasureDistance >= totalCount)
        {
            Debug.LogError($"보물방 최소 연결 거리 {activeTreasureDistance}는 전체 파츠 수 {totalCount} 미만이어야 합니다.");
            return false;
        }

        if (allowFallback && forceFallback)
            return TryUseFallback(difficulty, requestedCounts, out data);

        var timer = System.Diagnostics.Stopwatch.StartNew();
        for (int attempt = 0;
             attempt < maxGenerationAttempts;
             attempt++)
        {
            placements.Clear();
            searchSteps = 0;
            overlapRejects = rotationRejects = socketRejects = 0;
            finalRejects = capacityRejects = deepestPlacement = 0;
            lastUnmetConnections = "없음";
            stepLimitReached = false;
            long attemptStart = timer.ElapsedMilliseconds;

            int[] remainingCounts =
                (int[])requestedCounts.Clone();

            int startType = StartRoomId;

            Placement start = CreatePlacement(
                prefabs[startType],
                transform.position,
                Quaternion.identity
            );

            placements.Add(start);
            remainingCounts[startType]--;

            if (SearchLayout(remainingCounts, totalCount - 1))
            {
                data = new CSW_MapPartData[placements.Count];
                for (int i = 0; i < placements.Count; i++)
                {
                    Placement p = placements[i];
                    uint mask = 0;
                    for (int j = 0; j < p.connected.Length; j++)
                        if (p.connected[j]) mask |= 1u << j;

                    data[i] = new CSW_MapPartData
                    {
                        PrefabId = System.Array.IndexOf(prefabs, p.prefab),
                        Position = p.position,
                        Rotation = p.rotation,
                        OpenMask = mask,
                        ThemeId = p.prefab.TryGetComponent<CSW_RoomTheme>(out var theme)
                            ? theme.SelectRandomTheme() : -1
                    };
                }

                Debug.Log(
                    $"난이도 {difficulty} 맵 생성 완료! " +
                    $"파츠 수: {placements.Count}, " +
                    $"시도 횟수: {attempt + 1}, 탐색: {searchSteps}, " +
                    $"총 소요: {timer.ElapsedMilliseconds}ms"
                );

                return true;
            }

            Debug.LogWarning(
                $"[맵 탐색 {attempt + 1}/{maxGenerationAttempts}] " +
                $"{(stepLimitReached ? "탐색 한도 도달" : "후보 소진")}, " +
                $"최대 배치 {deepestPlacement}/{totalCount}, 탐색 {searchSteps}/{maxSearchSteps}, " +
                $"중첩 {overlapRejects}, 회전 {rotationRejects}, 소켓 {socketRejects}, " +
                $"최종 조건 실패 {finalRejects}, 연결 용량 부족 {capacityRejects}, " +
                $"최근 최종 조건 미충족: {lastUnmetConnections}, " +
                $"소요 {timer.ElapsedMilliseconds - attemptStart}ms");
        }

        Debug.LogWarning(
            "조건에 맞는 맵 생성에 실패했습니다. " +
            "파츠 크기, 소켓 위치, 생성 개수를 확인하세요."
        );
        if (allowFallback)
            return TryUseFallback(difficulty, requestedCounts, out data);
        return false;
    }

    private bool TryUseFallback(int difficulty, int[] requestedCounts, out CSW_MapPartData[] data)
    {
        data = null;
        var candidates = new List<CSW_FallbackMapLibrary.Entry>();
        if (fallbackLibrary != null && fallbackLibrary.maps != null)
            foreach (var entry in fallbackLibrary.maps)
                if (entry != null && entry.difficulty == difficulty) candidates.Add(entry);
        Shuffle(candidates);
        foreach (var entry in candidates)
        {
            var candidate = entry.ToWorldData(transform.position);
            if (!ValidateFallback(candidate, requestedCounts)) continue;
            if (randomizeFallbackThemes)
                for (int i = 0; i < candidate.Length; i++)
                    candidate[i].ThemeId = prefabs[candidate[i].PrefabId].TryGetComponent<CSW_RoomTheme>(out var theme)
                        ? theme.SelectRandomTheme() : -1;
            data = candidate;
            Debug.Log($"[Fallback] 난이도 {difficulty} 예비 맵 사용: {entry.label}");
            return true;
        }
        Debug.LogError($"[Fallback] 난이도 {difficulty}: 유효한 예비 맵 없음. 게임 시작을 중단하세요.");
        return false;
    }

    // 현재 프리팹/난이도 기준으로 중첩, 소켓 연결, 연결 마스크를 재검사.
    private bool ValidateFallback(CSW_MapPartData[] data, int[] requestedCounts)
    {
        if (data == null || data.Length < 3 || data.Length > CSW_MapNetworkSync.MaxParts ||
            data[0].PrefabId != StartRoomId || Vector3.Distance(data[0].Position, transform.position) > socketTolerance ||
            Quaternion.Angle(data[0].Rotation, Quaternion.identity) > 0.1f) return false;
        var counts = new int[prefabs.Length];
        placements.Clear();
        try
        {
            foreach (var part in data)
            {
                int id = part.PrefabId;
                if (id < 0 || id >= prefabs.Length || ++counts[id] > requestedCounts[id]) return false;
                if (Quaternion.Angle(part.Rotation, Quaternion.Euler(0, Mathf.Round(part.Rotation.eulerAngles.y / 90f) * 90f, 0)) > 0.1f) return false;
                var candidate = CreatePlacement(prefabs[id], part.Position, part.Rotation);
                if (IsOverlapping(candidate)) return false;
                var links = FindConnections(candidate);
                if (placements.Count > 0 && links.Count == 0) return false;
                ApplyConnections(candidate, links, true);
                placements.Add(candidate);
            }
            for (int i = 0; i < counts.Length; i++) if (counts[i] != requestedCounts[i]) return false;
            for (int i = 0; i < data.Length; i++)
            {
                uint mask = 0;
                for (int j = 0; j < placements[i].connected.Length; j++)
                    if (placements[i].connected[j]) mask |= 1u << j;
                if (mask != data[i].OpenMask) return false;
            }
            return ValidateLayout();
        }
        finally { placements.Clear(); }
    }

#if UNITY_EDITOR
    [ContextMenu("Fallback/Generate Fallback Maps")]
    private void GenerateFallbackMaps()
    {
        if (Application.isPlaying || fallbackLibrary == null)
        { Debug.LogWarning("편집 모드에서 예비 맵 에셋을 먼저 등록하세요."); return; }
        foreach (var entry in fallbackLibrary.maps)
        {
            if (entry == null || entry.parts == null) continue;
            int goalCount = 0;
            foreach (var part in entry.parts)
                if (part.prefabId == TreasureRoomId) goalCount++;
            if (goalCount != 1)
            {
                Debug.LogWarning("기존 보물방 없는 예비 맵이 있습니다. 새 에셋을 등록하거나 Clear Fallback Maps 실행 후 다시 생성하세요.");
                return;
            }
        }
        UnityEditor.Undo.RecordObject(fallbackLibrary, "Generate Fallback Maps");
        try
        {
            for (int level = 1; level <= 5; level++)
            {
                int target = fallbackTargetCounts != null && fallbackTargetCounts.Length >= level ? Mathf.Max(0, fallbackTargetCounts[level - 1]) : 0;
                for (int call = 0; call < Mathf.Max(1, fallbackGenerationCallsPerLevel) && fallbackLibrary.Count(level) < target; call++)
                {
                    if (UnityEditor.EditorUtility.DisplayCancelableProgressBar("예비 맵 생성", $"Lv.{level}: {fallbackLibrary.Count(level)}/{target}", (level - 1 + (float)call / Mathf.Max(1, fallbackGenerationCallsPerLevel)) / 5f)) return;
                    if (TryGenerateLayoutInternal(level, false, out var data))
                        fallbackLibrary.Add(level, data, transform.position);
                }
                Debug.Log($"[Fallback] Lv.{level}: {fallbackLibrary.Count(level)}/{target} 저장");
            }
        }
        finally
        {
            UnityEditor.EditorUtility.ClearProgressBar();
            SaveFallbackAsset();
        }
    }

    [ContextMenu("Fallback/Save Current Map")]
    private void SaveCurrentFallback()
    {
        if (!Application.isPlaying || useNetwork || fallbackLibrary == null || generatedMap == null || lastLocalMap == null)
        { Debug.LogWarning("예비 맵 에셋 등록 후 로컬 플레이 모드에서 맵을 생성하세요."); return; }
        UnityEditor.Undo.RecordObject(fallbackLibrary, "Save Current Map");
        bool added = fallbackLibrary.Add(lastLocalMapDifficulty, lastLocalMap, lastLocalMap[0].Position);
        SaveFallbackAsset();
        Debug.Log(added ? "현재 맵 예비 데이터 저장 완료" : "동일한 배치가 이미 저장되어 있습니다.");
    }

    [ContextMenu("Fallback/Test Fallback Map")]
    private void TestFallbackMap()
    {
        if (!Application.isPlaying || useNetwork)
        { Debug.LogWarning("로컬 플레이 모드에서 테스트하세요."); return; }
        bool previous = forceFallback;
        try { forceFallback = true; GenerateMap(fallbackTestDifficulty); }
        finally { forceFallback = previous; }
    }

    [ContextMenu("Fallback/Clear Fallback Maps")]
    private void ClearFallbackMaps()
    {
        if (Application.isPlaying || fallbackLibrary == null) return;
        if (!UnityEditor.EditorUtility.DisplayDialog("예비 맵 삭제", "등록된 에셋의 모든 난이도 예비 맵을 삭제할까요?", "삭제", "취소")) return;
        UnityEditor.Undo.RecordObject(fallbackLibrary, "Clear Fallback Maps");
        fallbackLibrary.maps.Clear();
        SaveFallbackAsset();
    }

    private void SaveFallbackAsset()
    {
        UnityEditor.EditorUtility.SetDirty(fallbackLibrary);
        UnityEditor.AssetDatabase.SaveAssets();
    }
#endif

    // 배치 가능한 조합을 재귀적으로 탐색
    private bool SearchLayout(
        int[] remainingCounts,
        int remainingTotal)
    {
        deepestPlacement = Mathf.Max(deepestPlacement, placements.Count);
        if (remainingTotal == 0)
        {
            if (ValidateLayout()) return true;
            finalRejects++;
            return false;
        }

        if (searchSteps >= maxSearchSteps)
        {
            stepLimitReached = true;
            return false;
        }

        if (!HasEnoughSocketCapacity(remainingCounts))
        {
            capacityRejects++;
            return false;
        }

        List<SocketTarget> targets =
            new List<SocketTarget>();

        foreach (Placement module in placements)
        {
            for (int i = 0; i < module.connected.Length; i++)
            {
                if (!module.connected[i])
                {
                    targets.Add(new SocketTarget
                    {
                        module = module,
                        socketIndex = i
                    });
                }
            }
        }

        // 먼저 섞은 뒤 안정 정렬: 같은 등급 내 랜덤 순서 유지.
        Shuffle(targets);
        StableSortByPriority(targets, target => TargetPriority(target.module));

        List<int> availableTypes = new List<int>();

        for (int i = 0; i < remainingCounts.Length; i++)
        {
            if (remainingCounts[i] > 0)
                availableTypes.Add(i);
        }

        foreach (SocketTarget target in targets)
        {
            // 대상 종류에 따라 다음 파츠의 우선순위를 다르게 적용.
            List<int> orderedTypes = new List<int>(availableTypes);
            Shuffle(orderedTypes);
            StableSortByPriority(orderedTypes, type => CandidatePriority(target.module, type));

            foreach (int type in orderedTypes)
            {
                // 보물방은 시작 방에 직접 연결하지 않으며, 현재 최단 거리도 검사.
                // 이후 새 연결로 지름길이 생길 수 있으므로 최종 검사도 수행.
                if (type == TreasureRoomId &&
                    DistanceFromStart(target.module) < activeTreasureDistance - 1)
                    continue;

                CSW_MapModule prefab = prefabs[type];

                List<int> socketIndices = new List<int>();

                for (int i = 0; i < prefab.sockets.Length; i++)
                {
                    socketIndices.Add(i);
                }

                Shuffle(socketIndices);

                foreach (int socketIndex in socketIndices)
                {
                    if (searchSteps >= maxSearchSteps)
                    {
                        stepLimitReached = true;
                        return false;
                    }

                    searchSteps++;

                    Placement candidate = AlignModule(
                        prefab,
                        socketIndex,
                        target
                    );

                    if (Quaternion.Angle(candidate.rotation, Quaternion.Euler(0, Mathf.Round(candidate.rotation.eulerAngles.y / 90f) * 90f, 0)) > 0.1f)
                    {
                        rotationRejects++;
                        continue;
                    }

                    if (IsOverlapping(candidate))
                    {
                        overlapRejects++;
                        continue;
                    }

                    List<Connection> links =
                        FindConnections(candidate);

                    if (links.Count == 0)
                    {
                        socketRejects++;
                        continue;
                    }

                    // 연결 대상 소켓이 실제로 연결되는지 확인
                    bool targetFound = false;

                    foreach (Connection link in links)
                    {
                        if (link.existingModule == target.module &&
                            link.existingSocket == target.socketIndex &&
                            link.newSocket == socketIndex)
                        {
                            targetFound = true;
                            break;
                        }
                    }

                    if (!targetFound)
                    {
                        socketRejects++;
                        continue;
                    }

                    // 배치 및 연결 확정
                    ApplyConnections(candidate, links, true);

                    placements.Add(candidate);

                    remainingCounts[type]--;

                    if (SearchLayout(
                        remainingCounts,
                        remainingTotal - 1))
                    {
                        return true;
                    }

                    // 실패 시 이전 배치로 돌아감
                    remainingCounts[type]++;

                    placements.RemoveAt(
                        placements.Count - 1
                    );

                    ApplyConnections(candidate, links, false);
                }
            }
        }

        return false;
    }

    private static int RequiredConnections(CSW_MapModule prefab)
    {
        return prefab.requireAllConnections ? prefab.sockets.Length : prefab.minConnections;
    }

    private int TargetPriority(Placement module)
    {
        int missing = RequiredConnections(module.prefab) - module.ConnectionCount;
        if (missing <= 0) return 100;
        // 부족한 연결 수가 많은 파츠 우선. 동률이면 갈림길/복도 우선.
        int type = System.Array.IndexOf(prefabs, module.prefab);
        int tie = type == StartRoomId || type < 3 ? 2 : type >= 5 ? 0 : 1;
        return -missing * 4 + tie;
    }

    private int CandidatePriority(Placement target, int candidateType)
    {
        if (candidateType == TreasureRoomId) return 3;
        int targetType = System.Array.IndexOf(prefabs, target.prefab);
        bool room = candidateType < 3;
        bool hallway = candidateType == 3 || candidateType == 4;
        if (targetType < 3 || targetType == StartRoomId) return room ? 2 : hallway ? 1 : 0;
        if (targetType < 5) return room ? 0 : hallway ? 2 : 1;
        return hallway ? 0 : room ? 1 : 2;
    }

    // List.Sort의 불안정 정렬을 피하고 셔플한 동순위 순서를 보존.
    private static void StableSortByPriority<T>(List<T> list, System.Func<T, int> priority)
    {
        // 등급별 버킷: 소켓 수가 많아도 삽입 정렬의 제곱 비용을 피함.
        var buckets = new SortedDictionary<int, List<T>>();
        foreach (T item in list)
        {
            int rank = priority(item);
            if (!buckets.TryGetValue(rank, out List<T> bucket))
            {
                bucket = new List<T>();
                buckets.Add(rank, bucket);
            }
            bucket.Add(item);
        }
        list.Clear();
        foreach (var bucket in buckets.Values) list.AddRange(bucket);
    }

    // 이미 배치된 파츠끼리는 이후 새 연결이 추가되지 않는 현재 구조 기준.
    // 남은 소켓 수가 부족한 경우만 탈락시키는 보수적 검사.
    private bool HasEnoughSocketCapacity(int[] remainingCounts)
    {
        int existingDeficit = 0;
        int existingFree = 0;
        foreach (Placement module in placements)
        {
            int connected = module.ConnectionCount;
            existingDeficit += Mathf.Max(0, RequiredConnections(module.prefab) - connected);
            existingFree += module.connected.Length - connected;
        }

        int futureSockets = 0;
        int futureRequired = 0;
        int futureParts = 0;
        for (int i = 0; i < remainingCounts.Length; i++)
        {
            int count = remainingCounts[i];
            if (count <= 0) continue;
            futureParts += count;
            futureSockets += count * prefabs[i].sockets.Length;
            futureRequired += count * RequiredConnections(prefabs[i]);
        }

        if (existingDeficit > futureSockets) return false;
        // 앞으로 추가될 간선은 적어도 하나의 새 파츠 소켓을 소비.
        int maxNewEdges = Mathf.Min(futureSockets, (existingFree + futureSockets) / 2);
        int minNewEdges = Mathf.Max(futureParts, (existingDeficit + futureRequired + 1) / 2);
        return maxNewEdges >= minNewEdges;
    }

    // 새로운 파츠의 소켓을 기존 소켓에 정렬
    private Placement AlignModule(CSW_MapModule prefab, int newSocketIndex, SocketTarget target)
    {
        Vector3 targetPosition = target.module.SocketPosition(target.socketIndex);

        Quaternion targetRotation = target.module.SocketRotation(target.socketIndex);

        Transform newSocket =
            prefab.sockets[newSocketIndex].transform;

        Quaternion localSocketRotation =
            Quaternion.Inverse(prefab.transform.rotation)
            * newSocket.rotation;

        // 서로의 Z축이 반대 방향을 바라보게 설정
        Quaternion desiredRotation =
            targetRotation * Quaternion.Euler(0, 180, 0);

        Quaternion moduleRotation =
            desiredRotation *
            Quaternion.Inverse(localSocketRotation);

        Vector3 localSocketPosition = prefab.transform.InverseTransformPoint(prefab.sockets[newSocketIndex].ConnectionPosition);
        Vector3 modulePosition =
            targetPosition -
            moduleRotation * localSocketPosition;

        return CreatePlacement(
            prefab,
            modulePosition,
            moduleRotation
        );
    }

    private Placement CreatePlacement(
        CSW_MapModule prefab,
        Vector3 position,
        Quaternion rotation)
    {
        Placement result = new Placement();

        result.prefab = prefab;
        result.position = position;
        result.rotation = rotation;

        result.connected =
            new bool[prefab.sockets.Length];

        result.bounds = CalculateBounds(
            prefab,
            position,
            rotation
        );

        return result;
    }

    // 회전된 파츠의 월드 공간 점유 영역 계산
    private Bounds[] CalculateBounds(
        CSW_MapModule prefab, Vector3 position, Quaternion rotation)
    {
        Bounds[] result = new Bounds[prefab.boundsList.Length];
        for (int i = 0; i < result.Length; i++)
        {
            var area = prefab.boundsList[i];
            Vector3 center = position + rotation * area.center;
            Vector3 half = area.size * 0.5f;
            Vector3 x = rotation * new Vector3(half.x, 0, 0);
            Vector3 y = rotation * new Vector3(0, half.y, 0);
            Vector3 z = rotation * new Vector3(0, 0, half.z);
            Vector3 extents = new Vector3(
                Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x),
                Mathf.Abs(x.y) + Mathf.Abs(y.y) + Mathf.Abs(z.y),
                Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z));
            result[i] = new Bounds(center, extents * 2f);
        }
        return result;
    }

    private bool IsOverlapping(Placement candidate)
    {
        foreach (Placement existing in placements)
            foreach (Bounds a in candidate.bounds)
                foreach (Bounds b in existing.bounds)
                {
                    float overlapX = Mathf.Min(a.max.x, b.max.x) - Mathf.Max(a.min.x, b.min.x);
                    float overlapY = Mathf.Min(a.max.y, b.max.y) - Mathf.Max(a.min.y, b.min.y);
                    float overlapZ = Mathf.Min(a.max.z, b.max.z) - Mathf.Max(a.min.z, b.min.z);
                    if (overlapX > overlapTolerance && overlapY > overlapTolerance && overlapZ > overlapTolerance)
                    {
                        if (logIndividualOverlaps)
                            Debug.LogWarning($"중첩 발생 | {candidate.prefab.name} / {existing.prefab.name} | X: {overlapX:F4} Y: {overlapY:F4} Z: {overlapZ:F4}");
                        return true;
                    }
                }
        return false;
    }

    // 새 파츠와 마주 보는 모든 소켓 탐색
    private List<Connection> FindConnections(
        Placement candidate)
    {
        List<Connection> result =
            new List<Connection>();

        bool[] used =
            new bool[candidate.connected.Length];

        foreach (Placement existing in placements)
        {
            for (int i = 0; i < existing.connected.Length; i++)
            {
                if (existing.connected[i])
                    continue;

                for (int j = 0; j < candidate.connected.Length; j++)
                {
                    if (used[j])
                        continue;

                    Vector3 a = existing.SocketPosition(i);
                    Vector3 b = candidate.SocketPosition(j);

                    if (Vector3.Distance(a, b) > socketTolerance)
                        continue;

                    Vector3 forwardA =
                        existing.SocketRotation(i)
                        * Vector3.forward;

                    Vector3 forwardB =
                        candidate.SocketRotation(j)
                        * Vector3.forward;

                    // 소켓 방향이 서로 반대인지 검사
                    if (Vector3.Dot(forwardA, forwardB) > -0.999f ||
                        Vector3.Dot(existing.SocketRotation(i) * Vector3.up,
                            candidate.SocketRotation(j) * Vector3.up) < 0.999f)
                        continue;

                    result.Add(new Connection
                    {
                        existingModule = existing,
                        existingSocket = i,
                        newSocket = j
                    });

                    used[j] = true;
                    break;
                }
            }
        }

        return result;
    }

    private void ApplyConnections(
        Placement candidate,
        List<Connection> links,
        bool connected)
    {
        foreach (Connection link in links)
        {
            link.existingModule.connected[
                link.existingSocket
            ] = connected;

            candidate.connected[
                link.newSocket
            ] = connected;

            if (connected)
            {
                candidate.neighbors.Add(link.existingModule);
                link.existingModule.neighbors.Add(candidate);
            }
            else
            {
                candidate.neighbors.Remove(link.existingModule);
                link.existingModule.neighbors.Remove(candidate);
            }
        }
    }

    // 실제 연결 그래프의 최단 거리 (간선 수). 시작 방 = 0.
    private int DistanceFromStart(Placement target)
    {
        if (placements.Count == 0) return -1;
        var queue = new Queue<Placement>();
        var distances = new Dictionary<Placement, int>();
        queue.Enqueue(placements[0]);
        distances.Add(placements[0], 0);
        while (queue.Count > 0)
        {
            Placement current = queue.Dequeue();
            int distance = distances[current];
            if (current == target) return distance;
            foreach (Placement next in current.neighbors)
            {
                if (distances.ContainsKey(next)) continue;
                distances.Add(next, distance + 1);
                queue.Enqueue(next);
            }
        }
        return -1;
    }

    // 각 파츠의 Inspector 필수 연결 조건 검사
    private bool ValidateLayout()
    {
        var unmet = new List<string>();
        foreach (Placement module in placements)
        {
            int requiredConnections = RequiredConnections(module.prefab);
            if (module.ConnectionCount < requiredConnections)
                unmet.Add($"{module.prefab.name}({module.ConnectionCount}/{requiredConnections})");
        }
        Placement goal = null;
        int goalCount = 0;
        foreach (Placement module in placements)
            if (module.prefab == treasureRoom)
            {
                goal = module;
                goalCount++;
            }
        if (goalCount != 1)
            unmet.Add($"TreasureRoom 개수 {goalCount}/1");
        else
        {
            int distance = DistanceFromStart(goal);
            if (goal.ConnectionCount != 1 || distance < activeTreasureDistance)
                unmet.Add($"TreasureRoom 연결 {goal.ConnectionCount}/1, 거리 {distance}/{activeTreasureDistance}");
        }
        if (unmet.Count == 0) return true;
        lastUnmetConnections = string.Join(", ", unmet);
        return false;
    }
    // 호스트와 클라이언트 모두 동일한 배치 데이터로 실제 맵 생성
    public bool BuildFromData(CSW_MapPartData[] data)
    {
        RefreshPrefabs();
        if (data == null || data.Length == 0 || data.Length > CSW_MapNetworkSync.MaxParts)
            return false;

        foreach (CSW_MapPartData part in data)
        {
            if (part.PrefabId < 0 || part.PrefabId >= prefabs.Length ||
                prefabs[part.PrefabId] == null || prefabs[part.PrefabId].sockets == null ||
                prefabs[part.PrefabId].sockets.Length > 32)
            {
                Debug.LogError("맵 데이터와 프리팹 등록 상태를 확인하세요.");
                return false;
            }
            foreach (var socket in prefabs[part.PrefabId].sockets)
                if (socket == null) return false;
        }

        int startCount = 0;
        int treasureCount = 0;
        foreach (CSW_MapPartData part in data)
        {
            if (part.PrefabId == StartRoomId) startCount++;
            if (part.PrefabId == TreasureRoomId)
            {
                treasureCount++;
                if (treasureRoom.sockets.Length != 1 || part.OpenMask != 1u)
                {
                    Debug.LogError("TreasureRoom의 열린 출입구는 정확히 1개여야 합니다.");
                    return false;
                }
            }
        }
        if (treasureCount != 1)
        {
            Debug.LogError("맵에는 TreasureRoom이 정확히 1개 필요합니다.");
            return false;
        }
        if (startCount != 1 || !startRoom.TryGetComponent<CSW_StartRoom>(out var startInfo) || !startInfo.HasValidSpawnPoints())
        {
            Debug.LogError("맵에는 유효한 StartRoom이 정확히 1개 필요합니다.");
            return false;
        }

        ClearMap();
        generatedMap = new GameObject("GeneratedMap");
        SceneManager.MoveGameObjectToScene(generatedMap, gameObject.scene);
        generatedMap.SetActive(false);

        var instances = new List<CSW_MapModule>(data.Length);
        foreach (CSW_MapPartData part in data)
        {
            CSW_MapModule instance = Instantiate(prefabs[part.PrefabId],
                part.Position, part.Rotation, generatedMap.transform);
            instances.Add(instance);
            if (part.PrefabId == StartRoomId)
                CurrentStartRoom = instance.GetComponent<CSW_StartRoom>();
            if (part.PrefabId == TreasureRoomId)
                CurrentTreasureRoom = instance;
            for (int i = 0; i < instance.sockets.Length; i++)
                instance.sockets[i].SetConnected((part.OpenMask & (1u << i)) != 0);
            if (instance.TryGetComponent<CSW_RoomTheme>(out var theme))
                theme.ApplyTheme(part.ThemeId);
        }
        BuildThresholds(instances, data);
        generatedMap.SetActive(true);
        // NavMesh 자동 생성
        NavMeshSurface surface = generatedMap.AddComponent<NavMeshSurface>();

        surface.collectObjects = CollectObjects.Children;
        surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;

        Physics.SyncTransforms();

        surface.BuildNavMesh();

        Debug.Log("지하실 NavMesh 생성 완료");
        // 로컬 테스트만 여기서 생성. 네트워크 귀신은 MapNetworkSync가 권한 확인 후 생성.
        if (!useNetwork && ghostSpawner != null && CurrentStartRoom != null)
            ghostSpawner.SpawnGhosts(generatedMap, CurrentStartRoom.transform, localDifficulty, surface.agentTypeID);
        return true;
    }

    // BuildFromData 성공 및 NavMesh Bake 이후에 네트워크 권한자가 한 번 호출.
    public void SpawnNetworkGhosts(Fusion.NetworkRunner runner, int difficulty)
    {
        if (!useNetwork || networkSync == null || networkSync.Object == null ||
            !networkSync.Object.IsValid || !networkSync.Object.HasStateAuthority ||
            runner == null || networkSync.Runner != runner)
            return;

        if (ghostSpawner == null || generatedMap == null || CurrentStartRoom == null)
        {
            Debug.LogWarning("[BasementGhost] GhostSpawner 또는 생성된 맵/시작 방을 확인하세요.", this);
            return;
        }

        NavMeshSurface surface = generatedMap.GetComponent<NavMeshSurface>();
        if (surface == null || surface.navMeshData == null)
        {
            Debug.LogWarning("[BasementGhost] 생성된 NavMesh가 없습니다.", this);
            return;
        }

        ghostSpawner.SpawnNetworkGhosts(generatedMap, CurrentStartRoom.transform,
            difficulty, surface.agentTypeID, runner);
    }

    // 확정된 열린 소켓을 서로 짝지어 연결부마다 문지방 하나를 생성합니다.
    private void BuildThresholds(List<CSW_MapModule> instances, CSW_MapPartData[] data)
    {
        if (thresholdPrefab == null) return;

        var root = new GameObject("Thresholds");
        root.transform.SetParent(generatedMap.transform, false);
        var used = new bool[instances.Count][];
        for (int i = 0; i < instances.Count; i++)
            used[i] = new bool[instances[i].sockets.Length];

        int count = 0;
        float toleranceSquared = socketTolerance * socketTolerance;
        // 기존 탐색과 같은 순서: 새 파츠와 이전 파츠를 비교합니다.
        for (int b = 1; b < instances.Count; b++)
        {
            for (int a = 0; a < b; a++)
            {
                for (int i = 0; i < used[a].Length; i++)
                {
                    if (used[a][i] || (data[a].OpenMask & (1u << i)) == 0) continue;
                    var socketA = instances[a].sockets[i];
                    for (int j = 0; j < used[b].Length; j++)
                    {
                        if (used[b][j] || (data[b].OpenMask & (1u << j)) == 0) continue;
                        var socketB = instances[b].sockets[j];
                        Vector3 pa = socketA.ConnectionPosition;
                        Vector3 pb = socketB.ConnectionPosition;
                        if ((pa - pb).sqrMagnitude > toleranceSquared) continue;
                        if (Vector3.Dot(socketA.transform.forward, socketB.transform.forward) > -0.999f ||
                            Vector3.Dot(socketA.transform.up, socketB.transform.up) < 0.999f) continue;

                        Vector3 position = (pa + pb) * 0.5f + Vector3.up * thresholdHeightOffset;
                        Instantiate(thresholdPrefab, position, socketA.transform.rotation, root.transform);
                        used[a][i] = true;
                        used[b][j] = true;
                        count++;
                        break;
                    }
                }
            }
        }

        int unmatched = 0;
        for (int i = 0; i < instances.Count; i++)
            for (int j = 0; j < used[i].Length; j++)
                if (!used[i][j] && (data[i].OpenMask & (1u << j)) != 0) unmatched++;

        Debug.Log($"문지방 생성: {count}개, 짝 없는 열린 소켓: {unmatched}개");
        if (unmatched > 0)
            Debug.LogWarning("일부 열린 소켓에 문지방을 생성하지 못했습니다. 소켓 좌표와 방향을 확인하세요.");
    }

    public void ClearMap()
    {
        if (ghostSpawner != null) ghostSpawner.ClearGhosts();
        lastLocalMap = null;
        CurrentStartRoom = null;
        CurrentTreasureRoom = null;
        if (generatedMap != null)
        {
            generatedMap.SetActive(false);

            Destroy(generatedMap);

            generatedMap = null;
        }
    }

    private void Shuffle<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);

            T temp = list[i];
            list[i] = list[j];
            list[j] = temp;
        }
    }
}