using System.Collections.Generic;
using Fusion;
using UnityEngine;

namespace KTS
{
    public sealed partial class StoryQuestManager
    {
        [Header("2층 중앙홀 · 랜덤 맵")]
        [SerializeField] private CSW_GridMapGenerator upperHallMap;
        [SerializeField] private Material hallDoorWood;
        [Tooltip("0번 요소가 방 1. 외부 입구와 바로 연결된 방은 통행을 위해 제외합니다.")]
        [SerializeField] private bool[] roomNeedsPick = { false, true, false, true, false, true, false, true };

        // 0~3은 생성기의 Side, 4~11은 방 번호. 같은 방의 모든 개구부가 상태를 공유한다.
        [Networked] private int HallAccess { get; set; }
        private Transform hallRoot;
        private readonly Dictionary<Collider, int> hallDoors = new();
        private int pickMask;
        private int appliedAccess = -1;

        private void RenderHallGates()
        {
            if (!upperHallMap) return;
            var root = upperHallMap.GeneratedWalls;
            if (!root || !root.gameObject.activeInHierarchy) return;
            if (root != hallRoot)
            {
                ClearHallGates();
                hallRoot = root;
                // ProBuilder 벽의 메시가 아직 복원되지 않은 경우에도 옆칸으로 우회하지 못하게 한다.
                foreach (Transform wall in root)
                {
                    if (!wall.TryGetComponent<MeshCollider>(out var mesh) || mesh.sharedMesh ||
                        wall.GetComponent<BoxCollider>()) continue;
                    if (wall.name == "Wall(Clone)") wall.gameObject.AddComponent<BoxCollider>().size = Vector3.one;
                }
                int entrances = 0, rooms = 0;
                for (int i = 0; i < Mathf.Min(8, roomNeedsPick.Length); i++)
                    if (roomNeedsPick[i]) pickMask |= 1 << (4 + i);

                // DoorWall은 문틀 메시만 있다. 기존 벽의 피벗과 무관하게 격자 경계에 배치한다.
                foreach (var door in upperHallMap.ReadGeneratedDoors())
                {
                    int roomBit = door.room > 0 ? 1 << (3 + door.room) : 0;
                    int bit;
                    if (door.side.HasValue)
                    {
                        bit = 1 << (int)door.side.Value;
                        entrances |= bit;
                        pickMask &= ~roomBit;
                    }
                    else
                    {
                        if (door.room < 1 || door.room > 8) continue;
                        rooms |= roomBit;
                        bit = roomBit;
                    }
                    var frame = new GameObject(door.side.HasValue ? "Hall Entry " + door.side.Value : "Hall Room " + door.room).transform;
                    frame.SetParent(root, false);
                    frame.localPosition = door.point;
                    frame.localRotation = Quaternion.Euler(0, door.normalX ? 90 : 0, 0);
                    // 5m 문벽, 폭 3.75m, 높이 3.539m. 문틀 자체에는 Collider가 없다.
                    Box(frame, 0f, 6.77f, 5, 6.46f);
                    Box(frame, -2.1875f, 1.77f, .625f, 3.54f);
                    Box(frame, 2.1875f, 1.77f, .625f, 3.54f);

                    var leaf = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    leaf.name = "Sliding Panel";
                    leaf.transform.SetParent(frame, false);
                    leaf.transform.localPosition = Vector3.up * 1.77f;
                    leaf.transform.localScale = new Vector3(3.75f, 3.54f, .22f);
                    if (hallDoorWood) leaf.GetComponent<Renderer>().sharedMaterial = hallDoorWood;
                    hallDoors.Add(leaf.GetComponent<BoxCollider>(), bit);
                }
                if (CountBits((ulong)entrances) != 3 || rooms != 0xff0)
                    Debug.LogError($"[2F] 중앙홀 생성 확인 필요. 입구 {CountBits((ulong)entrances)}, 방 {CountBits((ulong)rooms)}", this);
            }
            ApplyHallGates();
        }

        private static void Box(Transform frame, float x, float y, float width, float height)
        {
            var box = frame.gameObject.AddComponent<BoxCollider>();
            box.center = new Vector3(x, y, 0);
            box.size = new Vector3(width, height, 1);
        }

        private void ApplyHallGates()
        {
            if (!hallRoot) return;
            int open = PatrolActive ? HallAccess & ~15 : HallAccess;
            if (open == appliedAccess) return;
            appliedAccess = open;
            foreach (var pair in hallDoors)
                if (pair.Key) pair.Key.gameObject.SetActive((open & pair.Value) == 0);
        }

        private string HallHint(Collider hit, NetworkObject actor)
        {
            if (!hit || !hallDoors.TryGetValue(hit, out int bit)) return null;
            if (bit < 16)
            {
                if (PatrolActive) return "감시자 순찰 중 잠김";
                return CanOpenGate(FloorDoor.UpperHall, actor) ? "[E] 2층 중앙홀 열쇠 사용" : "서재의 2층 중앙홀 열쇠 필요";
            }
            if (SecondFloorStage < FloorStage.Portraits) return "중앙홀 입구를 먼저 여세요";
            if ((pickMask & bit) == 0) return "[E] 문 열기";
            return CanOpenGate(FloorDoor.InnerRoom, actor) ? "[E] 강화 락픽 사용" : "강화 락픽 필요";
        }

        private bool UseHallGate(RaycastHit hit, PlayerInteraction player, float range)
        {
            if (!hit.collider || !hallDoors.TryGetValue(hit.collider, out int bit)) return false;
            if (!FloorHost || player.Shelter || player.HeldItem || hit.distance > range ||
                !Living(player.Object) || (HallAccess & bit) != 0) return true;
            if (bit < 16)
            {
                if (!CanOpenGate(FloorDoor.UpperHall, player.Object)) return true;
                if (SecondFloorStage == FloorStage.West) SecondFloorStage = FloorStage.Portraits;
            }
            else if (SecondFloorStage < FloorStage.Portraits ||
                     ((pickMask & bit) != 0 && !CanOpenGate(FloorDoor.InnerRoom, player.Object))) return true;
            HallAccess |= bit;
            ApplyHallGates();
            return true;
        }

        private void ClearHallGates()
        {
            foreach (var pair in hallDoors)
                if (pair.Key) Destroy(pair.Key.transform.parent.gameObject);
            hallDoors.Clear();
            hallRoot = null;
            appliedAccess = -1;
            pickMask = 0;
        }
    }
}
