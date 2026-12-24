using System.Collections.Generic;
using Fusion;
using UnityEngine;
using UnityEngine.AI;

public class CSW_GhostSpawner : MonoBehaviour
{
    [SerializeField] private GameObject ghostPrefab;
    [SerializeField] private int[] ghostCounts = { 1, 1, 1, 2, 2 };
    [SerializeField] private string waypointGroupName = "GhostWaypoints";
    [SerializeField, Min(0.01f)] private float sampleDistance = 0.5f;
    [SerializeField, Min(0f)] private float minSpawnDistance = 8f;
    private GameObject ghostRoot;

    private readonly List<NetworkObject> networkGhosts = new List<NetworkObject>();
    private NetworkRunner ghostRunner;

    public void ClearGhosts()
    {
        // 네트워크 귀신은 로컬 맵의 자식으로 두지 않는다. 호스트만 Despawn한다.
        if (ghostRunner != null && ghostRunner.IsRunning && !ghostRunner.IsShutdown)
        {
            foreach (NetworkObject ghost in networkGhosts)
            {
                if (ghost != null && ghost.IsValid && ghost.HasStateAuthority)
                {
                    try { ghostRunner.Despawn(ghost); }
                    catch (System.Exception e)
                    {
                        Debug.LogWarning($"[BasementGhost] 귀신 정리 실패: {e.Message}", this);
                    }
                }
            }
        }
        networkGhosts.Clear();
        ghostRunner = null;

        if (ghostRoot == null) return;
        ghostRoot.SetActive(false);
        Destroy(ghostRoot);
        ghostRoot = null;
    }

    public void SpawnGhosts(GameObject map, Transform startRoom, int difficulty, int bakedAgentType)
    {
        SpawnInternal(map, startRoom, difficulty, bakedAgentType, null);
    }

    public void SpawnNetworkGhosts(GameObject map, Transform startRoom, int difficulty,
        int bakedAgentType, NetworkRunner runner)
    {
        if (runner == null || !runner.IsRunning || runner.IsShutdown)
        {
            Debug.LogWarning("[BasementGhost] 유효한 Runner가 필요합니다.", this);
            return;
        }
        SpawnInternal(map, startRoom, difficulty, bakedAgentType, runner);
    }

    private void SpawnInternal(GameObject map, Transform startRoom, int difficulty,
        int bakedAgentType, NetworkRunner runner)
    {
        ClearGhosts();
        if (ghostCounts == null || difficulty < 1 || difficulty > ghostCounts.Length)
        {
            Debug.LogWarning($"[BasementGhost] 난이도 {difficulty}의 Ghost Counts 설정을 확인하세요.", this);
            return;
        }
        int count = Mathf.Max(0, ghostCounts[difficulty - 1]);
        if (count == 0)
        {
            Debug.Log($"[BasementGhost] 난이도 {difficulty}: 귀신 수 0으로 설정됨.", this);
            return;
        }
        Debug.Log($"[BasementGhost] Lv.{difficulty} 귀신 {count}마리 생성 시도", this);
        if (map == null || startRoom == null || ghostPrefab == null ||
            !ghostPrefab.TryGetComponent<NavMeshAgent>(out var prefabAgent) ||
            !ghostPrefab.TryGetComponent<CSW_GhostPatrol>(out var prefabPatrol))
        {
            Debug.LogWarning("유령 프리팹의 루트에 NavMeshAgent와 CSW_GhostPatrol을 등록하세요.");
            return;
        }
        NetworkObject networkPrefab = null;
        if (runner != null)
        {
            if (!ghostPrefab.TryGetComponent<NetworkObject>(out networkPrefab) ||
                !ghostPrefab.TryGetComponent<NetworkTransform>(out _) ||
                !ghostPrefab.TryGetComponent<CSW_GhostNetworkSync>(out _))
            {
                Debug.LogError("[BasementGhost] 귀신 프리팹 루트에 NetworkObject, NetworkTransform, CSW_GhostNetworkSync를 추가하세요.", this);
                return;
            }
        }

        if (prefabAgent.agentTypeID != bakedAgentType)
        {
            Debug.LogError("유령 Agent Type과 생성된 NavMesh Agent Type이 다릅니다.");
            return;
        }
        var filter = new NavMeshQueryFilter { agentTypeID = prefabAgent.agentTypeID, areaMask = prefabAgent.areaMask };
        var positions = new List<Vector3>();
        foreach (Transform group in map.GetComponentsInChildren<Transform>(false))
        {
            if (group.name != waypointGroupName || group.IsChildOf(startRoom)) continue;
            foreach (Transform point in group)
            {
                if (!point.gameObject.activeInHierarchy) continue;
                if (!NavMesh.SamplePosition(point.position, out NavMeshHit hit, sampleDistance, filter)) continue;
                if (Mathf.Abs(hit.position.y - point.position.y) > sampleDistance) continue;
                bool duplicate = positions.Exists(p => (p - hit.position).sqrMagnitude < 0.01f);
                if (!duplicate) positions.Add(hit.position);
            }
        }
        // 시작 방 바닥에 가까운 NavMesh를 기준으로 도달 가능한 지점만 사용.
        if (!NavMesh.SamplePosition(startRoom.position, out NavMeshHit origin, 2f, filter))
        {
            Debug.LogWarning("StartRoom 원점 근처 NavMesh를 찾지 못했습니다. 시작 방 루트 높이/위치를 확인하세요.");
            return;
        }
        var reachable = new List<Vector3>();
        var spawnCandidates = new List<int>();
        var path = new NavMeshPath();
        foreach (Vector3 p in positions)
        {
            if (!NavMesh.CalculatePath(origin.position, p, filter, path) || path.status != NavMeshPathStatus.PathComplete) continue;
            int index = reachable.Count;
            reachable.Add(p);
            float length = 0f;
            for (int i = 1; i < path.corners.Length; i++) length += Vector3.Distance(path.corners[i - 1], path.corners[i]);
            if (length >= minSpawnDistance && Vector3.Distance(origin.position, p) >= minSpawnDistance)
                spawnCandidates.Add(index);
        }
        if (reachable.Count < 2 || spawnCandidates.Count == 0)
        {
            Debug.LogWarning($"유령 생성 실패: 유효 Waypoint {reachable.Count}개, 스폰 후보 {spawnCandidates.Count}개. 포인트 위치 또는 Min Spawn Distance 확인.");
            return;
        }
        ghostRoot = new GameObject("GeneratedGhosts");
        ghostRoot.transform.SetParent(map.transform, false);
        ghostRoot.SetActive(false);
        var waypointRoot = new GameObject("ValidatedWaypoints");
        waypointRoot.transform.SetParent(ghostRoot.transform, false);
        var points = new Transform[reachable.Count];
        for (int i = 0; i < reachable.Count; i++)
        {
            var point = new GameObject($"Waypoint_{i:00}");
            point.transform.SetParent(waypointRoot.transform, false);
            point.transform.position = reachable[i];
            points[i] = point.transform;
        }
        // 호스트의 NavMesh 순찰점은 활성 상태로 유지하고, 네트워크 귀신은 독립 스폰한다.
        if (runner != null)
        {
            ghostRunner = runner;
            ghostRoot.SetActive(true);
        }

        int requested = Mathf.Min(count, spawnCandidates.Count);
        int spawned = 0;
        for (int i = 0; i < requested; i++)
        {
            int random = Random.Range(0, spawnCandidates.Count);
            int index = spawnCandidates[random];
            spawnCandidates.RemoveAt(random);
            if (runner == null)
            {
                GameObject ghost = Instantiate(ghostPrefab, reachable[index], Quaternion.identity, ghostRoot.transform);
                var patrol = ghost.GetComponent<CSW_GhostPatrol>();
                patrol.SetWaypoints(points);
                patrol.SetSpawnPosition(reachable[index]);
                ghost.SetActive(true);
                spawned++;
            }
            else
            {
                // Spawned/Start 전에 호스트 AI에 검증된 순찰점을 전달한다.
                NetworkObject ghost;
                try
                {
                    ghost = runner.Spawn(networkPrefab, reachable[index], Quaternion.identity,
                        inputAuthority: null,
                        onBeforeSpawned: (r, obj) =>
                        {
                            var patrol = obj.GetComponent<CSW_GhostPatrol>();
                            patrol.SetWaypoints(points);
                            patrol.SetSpawnPosition(reachable[index]);
                        });
                }
                catch (System.Exception e)
                {
                    Debug.LogError($"[BasementGhost] Runner.Spawn 예외: {e.Message}", this);
                    continue;
                }

                if (ghost == null)
                {
                    Debug.LogError("[BasementGhost] Runner.Spawn 실패. 귀신 프리팹의 Fusion 등록을 확인하세요.", this);
                    continue;
                }

                networkGhosts.Add(ghost);
                spawned++;
            }
        }
        ghostRoot.SetActive(true);
        Debug.Log($"유령 생성: {spawned}/{count}마리, 유효 Waypoint: {points.Length}/{positions.Count}개");
    }
}
