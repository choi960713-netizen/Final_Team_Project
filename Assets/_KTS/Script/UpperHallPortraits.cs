using Fusion;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KTS
{
    public sealed partial class StoryQuestManager
    {
        [Header("중앙홀 목표 초상화 (중형)")]
        [SerializeField] private NetworkObject hallPortraitPrefab;
        [SerializeField, Min(.1f)] private float portraitCutSeconds = 5f;
        internal float CutDuration => Mathf.Max(.1f, portraitCutSeconds);
        private int spawnedPortraits;
        private TickTimer portraitRetry;
        private readonly Collider[] portraitOverlap = new Collider[1];

        private void SpawnHallPortraits()
        {
            if (!upperHallMap || !hallPortraitPrefab || SecondFloorStage != FloorStage.Portraits ||
                spawnedPortraits == 255 || !portraitRetry.ExpiredOrNotRunning(Runner)) return;
            var root = upperHallMap.GeneratedWalls;
            if (!root) return;
            portraitRetry = TickTimer.CreateFromSeconds(Runner, 1f);
            if (!hallPortraitPrefab.TryGetComponent(out CarryableItem sample) || sample.Size != ItemSize.Medium ||
                !hallPortraitPrefab.TryGetComponent(out BoxCollider box))
            {
                Debug.LogError("[2F] 중형 CarryableItem과 BoxCollider가 있는 초상화가 필요합니다.", this);
                return;
            }
            Physics.SyncTransforms();
            var physics = gameObject.scene.GetPhysicsScene();
            Vector3 scale = box.transform.lossyScale;
            Vector3 half = Vector3.Scale(box.size, scale) * .5f;
            for (int room = 1; room <= 8; room++)
            {
                int bit = 1 << (room - 1);
                if ((spawnedPortraits & bit) != 0 || !upperHallMap.TryGetRoomRect(room, out Rect bounds)) continue;
                // 벽에 가까운 자리부터 확인하고 문틀과 기존 소품은 피한다.
                for (int attempt = 0; attempt < 9; attempt++)
                {
                    int side = attempt % 4;
                    Vector2 inward = side == 0 ? Vector2.up : side == 1 ? Vector2.left :
                                     side == 2 ? Vector2.down : Vector2.right;
                    float depth = (side % 2 == 0 ? bounds.height : bounds.width) * .5f;
                    Vector2 p = bounds.center - inward * (attempt == 8 ? 0 : depth - (attempt < 4 ? 1f : 2f));
                    bool doorway = false;
                    foreach (var d in upperHallMap.ReadGeneratedDoors())
                        if (d.room == room && (new Vector2(d.point.x, d.point.z) - p).sqrMagnitude < 10f)
                        { doorway = true; break; }
                    if (doorway) continue;
                    var basePoint = root.TransformPoint(p.x, 0, p.y);
                    if (!physics.Raycast(basePoint + Vector3.up * .45f, Vector3.down, out var floor, .75f,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || floor.normal.y < .8f) continue;
                    Quaternion rotation = root.rotation * Quaternion.LookRotation(new Vector3(-inward.x, 0, -inward.y));
                    var center = floor.point + Vector3.up * (half.y + .025f);
                    if (physics.OverlapBox(center, half, portraitOverlap, rotation, Physics.DefaultRaycastLayers,
                        QueryTriggerInteraction.Ignore) != 0) continue;
                    int number = room;
                    var result = Runner.TrySpawn(hallPortraitPrefab, out _, center - rotation * Vector3.Scale(box.center, scale),
                        rotation, null, (runner, obj) => obj.GetComponent<CarryableItem>().PortraitRoom = number);
                    if (result == NetworkSpawnStatus.Spawned || result == NetworkSpawnStatus.Queued)
                        spawnedPortraits |= bit;
                    break;
                }
                if ((spawnedPortraits & bit) == 0 && !portraitWarning)
                {
                    portraitWarning = true;
                    Debug.LogWarning($"[2F] {room}번 방 초상화 배치 재시도 중. 바닥과 가구 충돌을 확인하세요.", this);
                }
            }
        }
        private bool portraitWarning;

        internal bool PendingPortrait(CarryableItem item) =>
            SecondFloorStage == FloorStage.Portraits && item.PortraitRoom is >= 1 and <= 8 &&
            (FloorPortraits & (1UL << (item.PortraitRoom - 1))) == 0;

        internal void PortraitImpact(CarryableItem item, NetworkObject actor)
        {
            if (!FloorHost || !PendingPortrait(item)) return;
            PortraitDamage = true;
            if (upperHallMap && item.transform.position.y >= upperHallMap.transform.position.y - .1f)
                ReportFloorPortraitDamage(actor.gameObject);
        }

        internal void LoadHallPortrait(CarryableItem item)
        {
            if (!FloorHost || !PendingPortrait(item) || item.IsCarried || item.IsFalling) return;
            NetworkObject actor = item.LastPortraitCarrier;
            if (!Living(actor))
            {
                foreach (var id in Runner.ActivePlayers)
                    if (Runner.TryGetPlayerObject(id, out actor) && Living(actor)) break;
            }
            RecordFloorPortrait(item.PortraitRoom - 1, actor, false);
        }
    }
}
