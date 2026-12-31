using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>독립적인 저택 내부 그리드 맵 생성기. 기존 지하실 / Fusion에 의존하지 않는다.</summary>
public class CSW_GridMapGenerator : MonoBehaviour
{
    public enum Side { North, East, South, West }
    public enum WallLengthAxis { X, Z }

    [Header("Grid (generator = 바닥 윗면의 중심)")]
    [SerializeField, Min(5)] private int gridSize = 11;
    [SerializeField, Min(0.1f)] private float cellSize = 5f;
    [Tooltip("모든 벽/문벽/기둥의 높이 보정. 양수면 위로, 음수면 아래로 이동.")]
    [SerializeField] private float wallBaseYOffset = 0f;

    [Header("Rooms (size in cells)")]
    [SerializeField, Min(1)] private int minRoomCount = 4;
    [SerializeField, Min(1)] private int maxRoomCount = 6;
    [SerializeField, Min(1)] private int minRoomSize = 2;
    [SerializeField, Min(1)] private int maxRoomSize = 4;
    [SerializeField, Min(1)] private int minRoomDoors = 1;
    [SerializeField, Min(1)] private int maxRoomDoors = 2;

    [Header("Exterior")]
    [SerializeField] private Side closedSide = Side.South;
    [SerializeField, Min(1)] private int minExteriorDoors = 1;
    [SerializeField, Min(1)] private int maxExteriorDoors = 1;

    [Header("Visibility")]
    [Tooltip("숨길 바닥 오브젝트. 미연결 시 생성기 자체의 Renderer만 사용.")]
    [SerializeField] private GameObject floorObject;
    [Tooltip("맵 생성 성공 시 바닥의 Renderer만 끈다. Collider는 유지.")]
    [SerializeField] private bool hideFloorOnGenerate = true;
    [Tooltip("Closed Side로 지정한 외곽면의 벽을 생성하지 않는다.")]
    [SerializeField] private bool hideClosedSideWalls = true;

    [Header("Prefabs")]
    [SerializeField] private GameObject wallPrefab;
    [SerializeField] private GameObject doorWallPrefab;
    [Tooltip("1 x 10 x 1 기둥. 연결하지 않으면 기둥 생성 생략.")]
    [SerializeField] private GameObject cornerPillarPrefab;
    [Tooltip("기둥의 X/Z 스케일 배율. 기본 1, 이음새 깜빡임이 보이면 1.02 등으로 조정.")]
    [SerializeField, Min(0.01f)] private float pillarHorizontalScale = 1f;
    [SerializeField] private WallLengthAxis wallLengthAxis = WallLengthAxis.X;
    [Tooltip("Mesh의 실제 바닥 중앙을 벽 배치점에 맞춘다. 두 프리팹에 각각 적용.")]
    [SerializeField] private bool autoAlignMeshPivot = true;
    [Tooltip("자동 보정 OFF일 때 배치점에 더할 로컬 피벗 위치. 중심 피벗이면 Y=5.")]
    [SerializeField] private Vector3 manualPivotOffset = Vector3.zero;

    [Header("Generation")]
    [SerializeField] private bool generateOnStart = true;
    [SerializeField] private bool randomSeed = true;
    [SerializeField] private int seed = 12345;
    [SerializeField, Min(1)] private int layoutAttempts = 100;
    [SerializeField, Min(1)] private int roomPlacementAttempts = 150;

    [Header("Runtime Status")]
    [SerializeField] private int usedSeed;
    [SerializeField] private int generatedRoomCount;
    [SerializeField] private int generatedWallCount;
    [SerializeField] private int generatedDoorWallCount;
    [SerializeField] private int generatedPillarCount;

    private Transform generatedRoot;
    // Generated_GridWalls 로컬 좌표. 방은 1부터, 복도는 0, 내부 문은 side가 null.
    public Transform GeneratedWalls => generatedRoot;

    // ReadGeneratedDoors와 같은 방 번호(1부터), GeneratedWalls 로컬 X/Z 경계.
    public bool TryGetRoomRect(int room, out Rect bounds)
    {
        bounds = default;
        if (!generatedRoot || room < 1 || room > rooms.Count) return false;
        var r = rooms[room - 1];
        float half = gridSize * cellSize * .5f;
        bounds = new Rect(r.xMin * cellSize - half, r.yMin * cellSize - half,
            r.width * cellSize, r.height * cellSize);
        return true;
    }

    public IEnumerable<(Vector3 point, bool normalX, Side? side, int room)> ReadGeneratedDoors()
    {
        if (!generatedRoot) yield break;
        float half = gridSize * cellSize * .5f;
        for (int edge = 0; edge <= gridSize; edge++)
        for (int cell = 0; cell < gridSize; cell++)
        {
            float boundary = edge * cellSize - half;
            float center = (cell + .5f) * cellSize - half;
            int lo = Mathf.Max(edge - 1, 0), hi = Mathf.Min(edge, gridSize - 1);
            if (doorsX[edge, cell] && HasWallX(edge, cell))
                yield return (new Vector3(boundary, 0, center), true,
                    edge == 0 ? Side.West : edge == gridSize ? Side.East : (Side?)null,
                    Mathf.Max(cells[lo, cell], cells[hi, cell]));
            if (doorsZ[cell, edge] && HasWallZ(cell, edge))
                yield return (new Vector3(center, 0, boundary), false,
                    edge == 0 ? Side.South : edge == gridSize ? Side.North : (Side?)null,
                    Mathf.Max(cells[cell, lo], cells[cell, hi]));
        }
    }

    private bool networkControlled;

    // 외부 동기화 컴포넌트가 연결되면 로컬 랜덤 생성은 금지한다.
    public void SetNetworkControlled(bool controlled) => networkControlled = controlled;
    private int[,] cells; // 0 = 복도, 1 이상 = 방 ID
    private bool[,] doorsX; // x축에 수직인 경계 [x,z]
    private bool[,] doorsZ; // z축에 수직인 경계 [x,z]
    private readonly List<RectInt> rooms = new List<RectInt>();

    private struct Edge
    {
        public bool normalX;
        public int x, z;
        public Edge(bool normalX, int x, int z)
        {
            this.normalX = normalX;
            this.x = x;
            this.z = z;
        }
    }

    private void Start()
    {
        if (generateOnStart && !networkControlled) Generate();
    }

    private void LateUpdate()
    {
        // Play Mode에서 Inspector 높이값을 바꾸면 재생성 없이 함께 이동한다.
        if (generatedRoot && generatedRoot.localPosition.y != wallBaseYOffset)
        {
            Vector3 p = generatedRoot.localPosition;
            p.y = wallBaseYOffset;
            generatedRoot.localPosition = p;
        }
    }

    [ContextMenu("Generate Grid Map (Play Mode)")]
    public void Generate()
    {
        if (!Application.isPlaying)
        {
            Debug.Log("Play Mode에서 생성해주세요.", this);
            return;
        }
        if (networkControlled)
        {
            Debug.LogWarning("[GridMap] 네트워크 동기화 중에는 로컬 랜덤 생성을 사용할 수 없습니다.", this);
            return;
        }
        GenerateWithSeed(randomSeed ? Guid.NewGuid().GetHashCode() : seed);
    }

    // 기존 호출 호환 유지. 동기화 스크립트는 결과가 필요한 TryGenerateWithSeed를 사용.
    public void GenerateWithSeed(int mapSeed) => TryGenerateWithSeed(mapSeed);

    public bool TryGenerateWithSeed(int mapSeed)
    {
        if (!Application.isPlaying) return false;
        if (!ValidateSettings()) return false;

        var rng = new System.Random(mapSeed);
        int target = rng.Next(minRoomCount, maxRoomCount + 1);

        if (!TryBuildLayout(rng, target))
        {
            Debug.LogError("[GridMap] 설정된 최소 방 개수를 배치하지 못했습니다. 방 크기/개수를 줄여주세요. 기존 맵 유지.", this);
            return false;
        }

        doorsX = new bool[gridSize + 1, gridSize];
        doorsZ = new bool[gridSize, gridSize + 1];

        CreateRoomDoors(rng);
        CreateExteriorDoors(rng);

        if (!IsConnected())
        {
            Debug.LogError("[GridMap] 접근 불가능한 구역이 발생했습니다. 기존 맵 유지.", this);
            return false;
        }

        ClearGeneratedMap();
        usedSeed = mapSeed;
        generatedRoomCount = rooms.Count;
        HideFloorVisuals();

        generatedRoot = new GameObject("Generated_GridWalls").transform;
        generatedRoot.SetParent(transform, false);
        generatedRoot.localPosition = Vector3.up * wallBaseYOffset;

        BuildWalls();
        BuildCornerPillars();

        if (rooms.Count < target)
            Debug.LogWarning($"[GridMap] 목표 {target}개 대신 {rooms.Count}개 방 생성 (최소 개수 충족).", this);

        Debug.Log($"[GridMap] 완료 | Seed: {usedSeed} | Rooms: {generatedRoomCount} | Walls: {generatedWallCount} | DoorWalls: {generatedDoorWallCount} | Pillars: {generatedPillarCount}", this);
        return true;
    }

    private void HideFloorVisuals()
    {
        if (!hideFloorOnGenerate) return;

        if (floorObject)
        {
            // 바닥의 자식 MeshRenderer도 처리. GameObject/Collider는 끄지 않는다.
            foreach (Renderer renderer in floorObject.GetComponentsInChildren<Renderer>(true))
                renderer.enabled = false;
        }
        else if (TryGetComponent<Renderer>(out Renderer floorRenderer))
        {
            floorRenderer.enabled = false;
        }
        else
        {
            Debug.LogWarning("[GridMap] Floor Object에 숨길 바닥을 연결해주세요.", this);
        }
    }

    private bool ValidateSettings()
    {
        if (!wallPrefab || !doorWallPrefab)
        {
            Debug.LogError("[GridMap] Wall Prefab과 Door Wall Prefab을 연결해주세요.", this);
            return false;
        }
        if (gridSize < 5 || gridSize > 100 || cellSize <= 0 ||
            minRoomCount < 1 || maxRoomCount < minRoomCount || maxRoomCount > gridSize * gridSize ||
            minRoomSize < 1 || maxRoomSize < minRoomSize || maxRoomSize > gridSize - 2 ||
            minRoomDoors < 1 || maxRoomDoors < minRoomDoors || minRoomDoors > 4 * minRoomSize ||
            minExteriorDoors < 1 || maxExteriorDoors < minExteriorDoors ||
            minExteriorDoors > gridSize - 2 ||
            layoutAttempts < 1 || roomPlacementAttempts < 1)
        {
            Debug.LogError("[GridMap] Grid / Room / Door 설정 범위를 확인해주세요. 방 크기는 전체 그리드보다 작아야 합니다.", this);
            return false;
        }
        return true;
    }

    private bool TryBuildLayout(System.Random rng, int target)
    {
        List<RectInt> best = new List<RectInt>();

        for (int attempt = 0; attempt < layoutAttempts; attempt++)
        {
            var candidate = new List<RectInt>();
            // 외곽에 방을 붙일 수 있다. 방과 방 사이에는 복도 한 칸을 유지한다.
            for (int i = 0; i < roomPlacementAttempts && candidate.Count < target; i++)
            {
                int w = rng.Next(minRoomSize, maxRoomSize + 1);
                int h = rng.Next(minRoomSize, maxRoomSize + 1);
                int x = rng.Next(0, gridSize - w + 1);
                int z = rng.Next(0, gridSize - h + 1);
                var rect = new RectInt(x, z, w, h);

                // 외벽은 별도 출입구 규칙을 적용하므로 내부 문 후보에서 제외한다.
                int internalEdges = (rect.xMin > 0 ? h : 0)
                    + (rect.xMax < gridSize ? h : 0)
                    + (rect.yMin > 0 ? w : 0)
                    + (rect.yMax < gridSize ? w : 0);
                if (internalEdges < minRoomDoors) continue;

                var padded = new RectInt(x - 1, z - 1, w + 2, h + 2);

                bool blocked = false;
                foreach (RectInt other in candidate)
                {
                    if (padded.Overlaps(other))
                    {
                        blocked = true;
                        break;
                    }
                }
                if (!blocked) candidate.Add(rect);
            }
            if (candidate.Count > best.Count) best = candidate;
            if (best.Count >= target) break;
        }

        if (best.Count < minRoomCount) return false;
        rooms.Clear();
        rooms.AddRange(best);
        cells = new int[gridSize, gridSize];

        for (int i = 0; i < rooms.Count; i++)
        {
            RectInt r = rooms[i];
            for (int z = r.yMin; z < r.yMax; z++)
                for (int x = r.xMin; x < r.xMax; x++)
                    cells[x, z] = i + 1;
        }
        return true;
    }

    private void CreateRoomDoors(System.Random rng)
    {
        foreach (RectInt r in rooms)
        {
            var edges = new List<Edge>();
            for (int x = r.xMin; x < r.xMax; x++)
            {
                if (r.yMin > 0) edges.Add(new Edge(false, x, r.yMin));
                if (r.yMax < gridSize) edges.Add(new Edge(false, x, r.yMax));
            }
            for (int z = r.yMin; z < r.yMax; z++)
            {
                if (r.xMin > 0) edges.Add(new Edge(true, r.xMin, z));
                if (r.xMax < gridSize) edges.Add(new Edge(true, r.xMax, z));
            }
            SelectDoors(edges, minRoomDoors, maxRoomDoors, rng);
        }
    }

    private void CreateExteriorDoors(System.Random rng)
    {
        foreach (Side side in Enum.GetValues(typeof(Side)))
        {
            if (side == closedSide) continue;
            var edges = new List<Edge>();
            // 모서리 제외. 출입구는 복도 또는 외벽에 붙은 방으로 연결될 수 있다.
            for (int i = 1; i < gridSize - 1; i++)
            {
                switch (side)
                {
                    case Side.North: edges.Add(new Edge(false, i, gridSize)); break;
                    case Side.East: edges.Add(new Edge(true, gridSize, i)); break;
                    case Side.South: edges.Add(new Edge(false, i, 0)); break;
                    case Side.West: edges.Add(new Edge(true, 0, i)); break;
                }
            }
            SelectDoors(edges, minExteriorDoors, maxExteriorDoors, rng);
        }
    }

    private void SelectDoors(List<Edge> edges, int min, int max, System.Random rng)
    {
        int count = rng.Next(min, Mathf.Min(max, edges.Count) + 1);
        for (int i = 0; i < count; i++)
        {
            int index = rng.Next(i, edges.Count);
            Edge edge = edges[index];
            edges[index] = edges[i];
            edges[i] = edge;
            if (edge.normalX) doorsX[edge.x, edge.z] = true;
            else doorsZ[edge.x, edge.z] = true;
        }
    }

    private bool IsConnected()
    {
        // (0,0)에서 BFS. 시작 칸이 방이어도 동일 방/복도 또는 문벽을 통해 이동한다.
        var visited = new bool[gridSize, gridSize];
        var queue = new Queue<Vector2Int>();
        queue.Enqueue(Vector2Int.zero);
        visited[0, 0] = true;
        int count = 0;

        while (queue.Count > 0)
        {
            Vector2Int p = queue.Dequeue();
            count++;
            Visit(p.x + 1, p.y, p, doorsX[p.x + 1, p.y], visited, queue);
            Visit(p.x - 1, p.y, p, doorsX[p.x, p.y], visited, queue);
            Visit(p.x, p.y + 1, p, doorsZ[p.x, p.y + 1], visited, queue);
            Visit(p.x, p.y - 1, p, doorsZ[p.x, p.y], visited, queue);
        }
        return count == gridSize * gridSize;
    }

    private void Visit(int x, int z, Vector2Int from, bool hasDoor,
        bool[,] visited, Queue<Vector2Int> queue)
    {
        if (x < 0 || z < 0 || x >= gridSize || z >= gridSize || visited[x, z]) return;
        if (!hasDoor && cells[x, z] != cells[from.x, from.y]) return;
        visited[x, z] = true;
        queue.Enqueue(new Vector2Int(x, z));
    }

    private void BuildWalls()
    {
        float half = gridSize * cellSize * 0.5f;

        // 모든 경계를 한 번씩만 순회: 겹치는 벽 방지.
        // X 방향 경계는 벽의 길이가 Z 축에 놓인다.
        for (int x = 0; x <= gridSize; x++)
        {
            for (int z = 0; z < gridSize; z++)
            {
                if (!HasWallX(x, z)) continue;
                var point = new Vector3(x * cellSize - half, 0f, (z + 0.5f) * cellSize - half);
                SpawnWall(point, true, doorsX[x, z]);
            }
        }

        for (int z = 0; z <= gridSize; z++)
        {
            for (int x = 0; x < gridSize; x++)
            {
                if (!HasWallZ(x, z)) continue;
                var point = new Vector3((x + 0.5f) * cellSize - half, 0f, z * cellSize - half);
                SpawnWall(point, false, doorsZ[x, z]);
            }
        }
    }

    // 일반 벽과 문벽 모두 접합부를 가진 벽으로 취급한다.
    private bool HasWallX(int x, int z)
    {
        if (x < 0 || x > gridSize || z < 0 || z >= gridSize) return false;
        if (hideClosedSideWalls &&
            ((x == 0 && closedSide == Side.West) ||
             (x == gridSize && closedSide == Side.East))) return false;
        return x == 0 || x == gridSize || cells[x - 1, z] != cells[x, z];
    }

    private bool HasWallZ(int x, int z)
    {
        if (x < 0 || x >= gridSize || z < 0 || z > gridSize) return false;
        if (hideClosedSideWalls &&
            ((z == 0 && closedSide == Side.South) ||
             (z == gridSize && closedSide == Side.North))) return false;
        return z == 0 || z == gridSize || cells[x, z - 1] != cells[x, z];
    }

    private void BuildCornerPillars()
    {
        if (!cornerPillarPrefab) return;
        float half = gridSize * cellSize * 0.5f;

        // 그리드 정점당 한 번만 검사. 수직/수평 방향의 벽이 모두 있을 때만 배치.
        for (int x = 0; x <= gridSize; x++)
        {
            for (int z = 0; z <= gridSize; z++)
            {
                bool hasVertical = HasWallX(x, z - 1) || HasWallX(x, z);
                bool hasHorizontal = HasWallZ(x - 1, z) || HasWallZ(x, z);
                if (!hasVertical || !hasHorizontal) continue;

                Transform t = Instantiate(cornerPillarPrefab, generatedRoot, false).transform;
                t.localRotation = Quaternion.identity;
                Vector3 scale = t.localScale;
                float factor = Mathf.Max(0.01f, pillarHorizontalScale);
                t.localScale = new Vector3(scale.x * factor, scale.y, scale.z * factor);
                t.localPosition = new Vector3(x * cellSize - half, 0f, z * cellSize - half);

                // 기둥 피벗은 벽과 별도로 자동 보정. MeshFilter가 없으면 밑면 중앙 피벗 사용.
                if (TryGetMeshBase(t, out Vector3 meshBase))
                    t.localPosition -= Vector3.Scale(t.localScale, meshBase);

                generatedPillarCount++;
            }
        }
    }

    private void SpawnWall(Vector3 point, bool normalX, bool door)
    {
        GameObject instance = Instantiate(door ? doorWallPrefab : wallPrefab, generatedRoot, false);
        Transform t = instance.transform;
        bool rotate = (wallLengthAxis == WallLengthAxis.X) == normalX;
        t.localRotation = Quaternion.Euler(0f, rotate ? 90f : 0f, 0f);
        t.localPosition = point;

        if (autoAlignMeshPivot && TryGetMeshBase(t, out Vector3 meshBase))
        {
            // prefab root 기준 실제 Mesh의 바닥 중앙을 그리드 경계에 맞춘다.
            t.localPosition -= t.localRotation * Vector3.Scale(t.localScale, meshBase);
        }
        else
        {
            t.localPosition += t.localRotation * manualPivotOffset;
        }

        if (door) generatedDoorWallCount++;
        else generatedWallCount++;
    }

    private static bool TryGetMeshBase(Transform root, out Vector3 meshBase)
    {
        bool found = false;
        Bounds combined = new Bounds();
        foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!mf.sharedMesh) continue;
            Bounds b = mf.sharedMesh.bounds;
            Matrix4x4 matrix = root.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                Vector3 p = b.center + Vector3.Scale(b.extents,
                    new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                p = matrix.MultiplyPoint3x4(p);
                if (!found) { combined = new Bounds(p, Vector3.zero); found = true; }
                else combined.Encapsulate(p);
            }
        }
        meshBase = found ? new Vector3(combined.center.x, combined.min.y, combined.center.z) : Vector3.zero;
        return found;
    }

    [ContextMenu("Clear Generated Map (Play Mode)")]
    public void ClearGeneratedMap()
    {
        if (!Application.isPlaying) return;
        if (generatedRoot)
        {
            generatedRoot.gameObject.SetActive(false);
            Destroy(generatedRoot.gameObject);
            generatedRoot = null;
        }
        generatedRoomCount = 0;
        generatedWallCount = 0;
        generatedDoorWallCount = 0;
        generatedPillarCount = 0;
    }

    private void OnDrawGizmosSelected()
    {
        if (gridSize < 1 || gridSize > 100) return;
        Matrix4x4 previous = Gizmos.matrix;
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.55f);
        float half = gridSize * cellSize * .5f;
        for (int i = 0; i <= gridSize; i++)
        {
            float p = i * cellSize - half;
            Gizmos.DrawLine(new Vector3(p, wallBaseYOffset + .03f, -half), new Vector3(p, wallBaseYOffset + .03f, half));
            Gizmos.DrawLine(new Vector3(-half, wallBaseYOffset + .03f, p), new Vector3(half, wallBaseYOffset + .03f, p));
        }
        Gizmos.matrix = previous;
    }
}
