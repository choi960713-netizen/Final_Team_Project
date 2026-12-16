using System.Collections.Generic;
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

    public void ClearGhosts()
    {
        if (ghostRoot == null) return;
        ghostRoot.SetActive(false);
        Destroy(ghostRoot);
        ghostRoot = null;
    }

    public void SpawnGhosts(GameObject map, Transform startRoom, int difficulty, int bakedAgentType)
    {
        ClearGhosts();
        if (ghostCounts == null || difficulty < 1 || difficulty > ghostCounts.Length) return;
        int count = Mathf.Max(0, ghostCounts[difficulty - 1]);
        if (count == 0) return;
        if (map == null || startRoom == null || ghostPrefab == null ||
            !ghostPrefab.TryGetComponent<NavMeshAgent>(out var prefabAgent) ||
            !ghostPrefab.TryGetComponent<CSW_GhostPatrol>(out var prefabPatrol))
        {
            Debug.LogWarning("유령 프리팹의 루트에 NavMeshAgent와 JMG_GhostPatrol을 등록하세요.");
            return;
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
        int spawned = Mathf.Min(count, spawnCandidates.Count);
        for (int i = 0; i < spawned; i++)
        {
            int random = Random.Range(0, spawnCandidates.Count);
            int index = spawnCandidates[random];
            spawnCandidates.RemoveAt(random);
            GameObject ghost = Instantiate(ghostPrefab, reachable[index], Quaternion.identity, ghostRoot.transform);
            ghost.GetComponent<CSW_GhostPatrol>().SetWaypoints(points);
            ghost.SetActive(true);
        }
        ghostRoot.SetActive(true);
        Debug.Log($"유령 생성: {spawned}/{count}마리, 유효 Waypoint: {points.Length}/{positions.Count}개");
    }
}
