using Fusion;
using UnityEngine.SceneManagement;
using UnityEngine;

namespace KTS
{
    // Transform은 바닥 기준이다. 생성 여부와 후보 선택은 Host에서 한 번만 결정한다.
    public sealed class ItemSpawnPoint : MonoBehaviour
    {
        [SerializeField] private ItemSize size;
        [Range(0, 100)] [SerializeField] private int spawnChance = 50;
        [SerializeField] private NetworkObject[] prefabs;
        private NetworkRunner rolledFor;

        private NetworkObject[] GetCandidates()
        {
            var room = GetComponentInParent<RoomItemPool>();
            return room && room.isActiveAndEnabled ? room.Resolve(size, prefabs) : prefabs;
        }

        // 씬을 불러올 때 한 번만 만든다. 생성 대기 중인 짐도 즉시 예약한다.
        internal sealed class ModelLayout
        {
            readonly System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<Vector3>> used = new();
            readonly System.Collections.Generic.Dictionary<CarryableItem, string> ids = new();
            readonly System.Collections.Generic.Dictionary<CarryableItem, Mesh> meshes = new();
            readonly System.Collections.Generic.Dictionary<Mesh, System.Collections.Generic.List<Vector3>> meshPositions = new();

            Mesh Model(CarryableItem item)
            {
                if (!meshes.TryGetValue(item, out var mesh))
                {
                    // 외곽선과 부속 장식은 제외하고 본체의 공유 메시를 비교한다.
                    foreach (var filter in item.GetComponentsInChildren<MeshFilter>())
                    {
                        if (filter.name == "Outline" || !filter.sharedMesh || filter.transform == item.transform) continue;
                        mesh = filter.sharedMesh;
                        if (filter.name == "Visual") break;
                    }
                    meshes[item] = mesh;
                }
                return mesh;
            }
            static string Key(CarryableItem item)
            {
                // 고정 짐과 생성용 프리팹은 이름의 공백과 밑줄이 다르다.
                var name = item.ItemName.Replace("_", "").Replace(" ", "").ToLowerInvariant();
                if (name.StartsWith("loosecodex") || name == "loosefolio" ||
                    name == "openleatherjournal" || name == "bookencyclopediaset") return "";
                return name == "box" ? name + item.Size : name;
            }

            string Id(CarryableItem item)
            {
                if (!ids.TryGetValue(item, out string key)) ids[item] = key = Key(item);
                return key;
            }

            internal void Reserve(CarryableItem item, Vector3 point)
            {
                var key = Id(item);
                if (key.Length == 0) return;
                if (!used.TryGetValue(key, out var list)) used[key] = list = new();
                list.Add(point);
                var mesh = Model(item);
                if (!mesh) return;
                if (!meshPositions.TryGetValue(mesh, out var matches)) meshPositions[mesh] = matches = new();
                matches.Add(point);
            }

            internal bool Nearby(CarryableItem item, Vector3 point)
            {
                var key = Id(item);
                if (key.Length == 0) return false;
                if (used.TryGetValue(key, out var same) && InRange(same, point)) return true;
                var mesh = Model(item);
                return mesh && meshPositions.TryGetValue(mesh, out var matches) && InRange(matches, point);
            }

            static bool InRange(System.Collections.Generic.List<Vector3> positions, Vector3 point)
            {
                foreach (var p in positions)
                {
                    var delta = p - point;
                    if (Mathf.Abs(delta.y) > 4f) continue;
                    delta.y = 0f;
                    if (delta.sqrMagnitude <= 18f * 18f) return true;
                }
                return false;
            }
        }

        internal static void RollScene(NetworkRunner runner)
        {
            var layouts = new System.Collections.Generic.Dictionary<Scene, ModelLayout>();
            foreach (var point in FindObjectsByType<ItemSpawnPoint>(FindObjectsSortMode.None))
            {
                var scene = point.gameObject.scene;
                if (!layouts.TryGetValue(scene, out var layout))
                {
                    layouts[scene] = layout = new ModelLayout();
                    foreach (var root in scene.GetRootGameObjects())
                    foreach (var item in root.GetComponentsInChildren<CarryableItem>())
                    {
                        var bounds = item.GetComponent<BoxCollider>().bounds;
                        layout.Reserve(item, bounds.center - Vector3.up * bounds.extents.y);
                    }
                }
                point.Roll(runner, layout);
            }
        }

        void Roll(NetworkRunner runner, ModelLayout layout)
        {
            if (!runner.IsServer || !isActiveAndEnabled || rolledFor == runner) return;
            rolledFor = runner;
            if (Random.Range(0, 100) >= spawnChance) return;

            var candidates = GetCandidates();
            if (candidates != null && candidates.Length == 0) return;

            // 먼저 생성된 이삿짐의 위치까지 반영하고, 배치 가능한 후보만 추첨한다.
            Physics.SyncTransforms();
            var scene = gameObject.scene.GetPhysicsScene();
            var hits = new Collider[1];
            var available = new System.Collections.Generic.List<NetworkObject>();
            bool hasCandidate = false;
            bool filtered = false;
            if (candidates != null)
            {
                foreach (var prefab in candidates)
                {
                    if (!Matches(prefab)) continue;
                    hasCandidate = true;
                    if (layout.Nearby(prefab.GetComponent<CarryableItem>(), transform.position))
                    {
                        filtered = true;
                        continue;
                    }
                    GetPose(prefab, out _, out var yaw, out var center, out var half);
                    // 바닥 접촉 오차만 허용하고 폭과 깊이는 그대로 검사한다.
                    float lift = Mathf.Min(0.001f, half.y * 0.5f);
                    center.y += lift;
                    half.y -= lift;
                    if (scene.OverlapBox(center, half, hits, yaw, Physics.AllLayers,
                            QueryTriggerInteraction.Ignore) == 0 && !available.Contains(prefab))
                        available.Add(prefab);
                }
            }
            if (available.Count == 0)
            {
                if (filtered) return; // 같은 모델만 남은 지점은 비워 둔다.
                string reason = hasCandidate ? "공간에 들어가는 가구가 없습니다." : "유효한 이삿짐 프리팹이 없습니다.";
                Debug.LogWarning($"[Spawn] {name} ({size}, {transform.position}): {reason}", this);
                return;
            }

            var chosen = available[Random.Range(0, available.Count)];
            GetPose(chosen, out var position, out var rotation, out _, out _);
            var result = runner.TrySpawn(chosen, out _, position, rotation);
            if (result == NetworkSpawnStatus.Spawned || result == NetworkSpawnStatus.Queued)
                layout.Reserve(chosen.GetComponent<CarryableItem>(), transform.position);
            else
                Debug.LogWarning($"[Spawn] {name}: {chosen.name} 생성 실패 ({result})", this);
        }

        private bool Matches(NetworkObject prefab)
        {
            return prefab != null && !prefab.gameObject.scene.IsValid() &&
                prefab.TryGetComponent(out CarryableItem item) && item.Size == size &&
                prefab.TryGetComponent<BoxCollider>(out _);
        }

        private void GetPose(NetworkObject prefab, out Vector3 position, out Quaternion rotation,
            out Vector3 center, out Vector3 half)
        {
            var box = prefab.GetComponent<BoxCollider>();
            var scale = prefab.transform.localScale;
            rotation = Quaternion.Euler(0, transform.eulerAngles.y, 0);
            half = Vector3.Scale(box.size, new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z))) * 0.5f;
            center = transform.position + Vector3.up * half.y;
            position = center - rotation * Vector3.Scale(box.center, scale);
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = size == ItemSize.Small ? Color.green : size == ItemSize.Medium ? Color.cyan : Color.magenta;
            Gizmos.DrawSphere(transform.position, 0.08f);
            var candidates = GetCandidates();
            if (candidates == null) return;
            var matrix = Gizmos.matrix;
            foreach (var prefab in candidates)
            {
                if (!Matches(prefab)) continue;
                GetPose(prefab, out _, out var rotation, out var center, out var half);
                Gizmos.matrix = Matrix4x4.TRS(center, rotation, Vector3.one);
                Gizmos.DrawWireCube(Vector3.zero, half * 2f);
                Gizmos.DrawRay(Vector3.zero, Vector3.forward * (half.z + 0.3f));
            }
            Gizmos.matrix = matrix;
        }
    }
}
