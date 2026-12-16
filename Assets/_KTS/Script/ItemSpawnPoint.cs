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

        internal void Roll(NetworkRunner runner)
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
            if (candidates != null)
            {
                foreach (var prefab in candidates)
                {
                    if (!Matches(prefab)) continue;
                    hasCandidate = true;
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
                string reason = hasCandidate ? "공간에 들어가는 가구가 없습니다." : "유효한 이삿짐 프리팹이 없습니다.";
                Debug.LogWarning($"[Spawn] {name} ({size}, {transform.position}): {reason}", this);
                return;
            }

            var chosen = available[Random.Range(0, available.Count)];
            GetPose(chosen, out var position, out var rotation, out _, out _);
            var result = runner.TrySpawn(chosen, out _, position, rotation);
            if (result != NetworkSpawnStatus.Spawned && result != NetworkSpawnStatus.Queued)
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
