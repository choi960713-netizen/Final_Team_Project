using Fusion;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace KTS
{
    public enum PantryKind { None, VintageWine, NoblePorcelain, SilverService, GoldCandle, OakBarrel, CursedSack }

    public sealed partial class StoryQuestManager
    {
        [Header("동관 6 · 욕심쟁이 우후훗")]
        [SerializeField] private bool spawnPantryLoot = true;
        [SerializeField, Min(1f)] private float sackSlowSeconds = 25f;
        [SerializeField, Range(.1f, 1f)] private float sackMinSpeed = .4f;
        [SerializeField, Min(1)] private float screamRadius = 24f;
        [SerializeField, Min(.1f)] private float screamStrength = 1.5f;
        [SerializeField, Range(0,1)] private float screamVolume = .8f;
        [SerializeField] private AudioClip screamClip;
        [SerializeField] private MJS.LongCorridorHorror corridorHorror;
        private bool pantrySpawned;
        internal float SackDuration => Mathf.Max(1, sackSlowSeconds);
        internal float SackSpeed(float remaining) => Mathf.Lerp(sackMinSpeed, 1f, remaining / SackDuration);

        private void SpawnPantry()
        {
            pantrySpawned = true;
            if (!spawnPantryLoot) return;
            var physics = gameObject.scene.GetPhysicsScene();
            var reserved = new List<Bounds>();
            var hits = new Collider[1];
            Physics.SyncTransforms();

            void Place(PantryKind kind, float x, float z)
            {
                var asset = Resources.Load<GameObject>("EastPantry/" + kind);
                if (!asset || !asset.TryGetComponent(out NetworkObject prefab) ||
                    !asset.TryGetComponent(out BoxCollider box))
                {
                    Debug.LogError($"[Pantry] {kind} 프리팹 누락", this);
                    return;
                }

                var room = east.pantry;
                Vector3 scale = asset.transform.localScale;
                Vector3 half = Vector3.Scale(box.size, scale) * .5f;
                var padding = new Vector3(.16f, 0, .16f);
                // 우선 위치 주변부터 빈 바닥을 검사하고 출입구 앞 통로는 비워 둔다.
                for (int ring = 0; ring <= 16; ring++)
                for (int i = -ring; i <= ring; i++)
                for (int j = -ring; j <= ring; j++)
                {
                    if (Mathf.Max(Mathf.Abs(i), Mathf.Abs(j)) != ring) continue;
                    float dx = x + i * .5f, dz = z + j * .5f;
                    if (Mathf.Abs(dx) + half.x > room.extents.x - .65f ||
                        Mathf.Abs(dz) + half.z > room.extents.z - .8f ||
                        (dz > 1 && Mathf.Abs(dx - 2.2f) < 1 + half.x)) continue;
                    var from = room.center + new Vector3(dx, -1.1f, dz);
                    if (!physics.Raycast(from, Vector3.down, out var ground, .7f,
                        Physics.AllLayers, QueryTriggerInteraction.Ignore) || ground.normal.y < .9f ||
                        Mathf.Abs(ground.point.y - room.center.y + 1.5f) > .15f ||
                        ground.collider.GetComponentInParent<CarryableItem>()) continue;
                    var center = ground.point + Vector3.up * (half.y + .015f);
                    var bounds = new Bounds(center, (half + padding) * 2);
                    if (physics.OverlapBox(center, bounds.extents, hits, Quaternion.identity,
                        Physics.AllLayers, QueryTriggerInteraction.Ignore) != 0 ||
                        reserved.Exists(b => b.Intersects(bounds))) continue;

                    var status = Runner.TrySpawn(prefab, out _, center - Vector3.Scale(box.center, scale), Quaternion.identity);
                    if (status == NetworkSpawnStatus.Spawned || status == NetworkSpawnStatus.Queued)
                        reserved.Add(bounds);
                    else Debug.LogWarning($"[Pantry] {kind} 생성 실패 {status}", this);
                    return;
                }
                Debug.LogWarning($"[Pantry] {kind} 배치 공간 부족", this);
            }

            Place(PantryKind.CursedSack, -1.2f, .5f);
            Place(PantryKind.OakBarrel, -2, -2.5f);
            Place(PantryKind.VintageWine, 1, -2.5f);
            Place(PantryKind.NoblePorcelain, -2, 3);
            Place(PantryKind.SilverService, 2, -.5f);
            Place(PantryKind.GoldCandle, 0, 2.5f);
        }

        internal void Scream(Vector3 point, GameObject actor)
        {
            if (!IsReady || !HasStateAuthority) return;
            RPC_PantryScream(point);
            ReportNoise(MansionNoiseKind.Curse, point, screamStrength, screamRadius, actor);
            AlertNearby<JMG_GhostGirlPatrol>(point, g => g.ReportNoise(point, screamRadius));
            AlertNearby<JMG_GhostBoyPatrol>(point, g => g.ReportNoise(point, screamRadius));
            AlertNearby<JMG_GhostPatrol>(point, g => g.ReportNoise(point, screamRadius));
        }

        private void AlertNearby<T>(Vector3 point, System.Action<T> hear) where T : MonoBehaviour
        {
            foreach (var ghost in FindObjectsByType<T>(FindObjectsSortMode.None))
            {
                if (!ghost.isActiveAndEnabled || ghost.gameObject.scene != gameObject.scene ||
                    (ghost.transform.position - point).sqrMagnitude > screamRadius * screamRadius ||
                    !ghost.TryGetComponent(out NavMeshAgent agent) || !agent.isOnNavMesh) continue;
                hear(ghost);
            }
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_PantryScream(Vector3 point)
        {
            // 복도 조명 연출만 추가하고 비명과 AI 소음은 기존 경로에서 한 번씩 처리한다.
            if (corridorHorror) corridorHorror.PlayScream(point);
            var clip = screamClip ? screamClip : Resources.Load<AudioClip>("EastPantry/CurseScream");
            if (!clip || Application.isBatchMode) return;
            var emitter = new GameObject("Pantry Scream");
            SceneManager.MoveGameObjectToScene(emitter, gameObject.scene);
            emitter.transform.position = point;
            var source = emitter.AddComponent<AudioSource>();
            source.clip = clip;
            source.volume = screamVolume;
            source.spatialBlend = 1;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = Mathf.Min(3, screamRadius * .5f);
            source.maxDistance = screamRadius;
            GameOptionManager.RegisterScream(source);
            source.Play();
            Destroy(emitter, clip.length + .2f);
        }
    }
}
