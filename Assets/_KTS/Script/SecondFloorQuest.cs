using System;
using Fusion;
using UnityEngine;
using UnityEngine.Events;

namespace KTS
{
    public enum FloorItem
    {
        Lockpick, EntryKey, CarvingTool, Toy, LadyRoomKey, UpperHallKey, MasterRoomKey, HallKey
    }

    public enum FloorStage
    {
        Inactive, Entry, SearchQuarters, MeetBoy, FollowBoy, West, Portraits, LastPortrait, FindMasterKey, MasterRoom, HallReady
    }

    public struct FloorSlot : INetworkStruct
    {
        public int State; // 0 미등장, 1 필드, 2 소지, 3 사용 완료
        public NetworkId Holder;
        public Vector3 Position;
        public int Revision;
    }

    public sealed partial class StoryQuestManager
    {
        internal static readonly string[] FloorNames =
        {
            "기본 락픽", "2층 출입 열쇠", "조각용 나이프", "장난감",
            "부인의 침실 열쇠", "2층 중앙홀 열쇠", "주인의 방 열쇠", "1층 중앙홀 열쇠"
        };

        private const int SlotCount = 8;
        [Serializable]
        private class FloorSource
        {
            public FloorItem item;
            [InspectorName("아이템 중심 위치")] public Transform point;
            [InspectorName("등장 가능 단계")] public FloorStage from = FloorStage.SearchQuarters;
        }

        [Header("2층 공통 퀘스트")]
        [SerializeField, InspectorName("추가 의뢰 선행 이벤트 ID (선택)")] private string floorStartEvent = "";
        [SerializeField, InspectorName("개인 아이템 배치")] private FloorSource[] floorSources = Array.Empty<FloorSource>();
        [SerializeField, Range(1, 64)] private int requiredPortraits = 1;
        [SerializeField, Range(1, 64)] private int requiredNotes = 1;
        [SerializeField, Range(1, 3)] private float transferRange = 2f;
        [SerializeField] private UnityEvent<int> onFloorStage = new();

        [Networked] public FloorStage SecondFloorStage { get; private set; }
        [Networked] public ulong FloorPortraits { get; private set; }
        [Networked] public ulong FloorNotes { get; private set; }
        [Networked, Capacity(SlotCount)] private NetworkArray<FloorSlot> FloorItems => default;
        public int PortraitCount => CountBits(FloorPortraits);
        private readonly GameObject[] floorMarkers = new GameObject[SlotCount];
        private readonly Vector3[] lastFloorPosition = new Vector3[SlotCount];
        private readonly NetworkId[] lastHolder = new NetworkId[SlotCount];
        private int shownStage = -1;
        private readonly RaycastHit[] floorHits = new RaycastHit[16];

        internal string FloorProgress => SecondFloorStage switch
        {
            FloorStage.Entry => "2층 출입문 열기",
            FloorStage.West when !DoorOpened(FloorDoor.West) => "강화 락픽으로 2층 서관 문 열기",
            FloorStage.West when FloorItems[(int)FloorItem.UpperHallKey].State == 2 => "서재 열쇠로 2층 중앙홀 문 열기",
            FloorStage.West when FloorItems[(int)FloorItem.UpperHallKey].Revision > 1 => "떨어진 2층 중앙홀 열쇠 회수",
            FloorStage.West => "서재에서 2층 중앙홀 열쇠 찾기",
            FloorStage.SearchQuarters => "하인 숙소 락픽 찾기",
            FloorStage.MeetBoy => BoyStep == 0 ? "동관 화장실 열기" : "도련님에게 다가가기",
            FloorStage.FollowBoy => BoyInLounge ? "도련님 의뢰 수락" : BoyAtDoor ? "여가실 문 열기" : "도련님 따라가기",
            FloorStage.Portraits => $"초상화   {PortraitCount} / {requiredPortraits}",
            FloorStage.LastPortrait when !DoorOpened(FloorDoor.Bedroom) => "부인의 침실 열쇠로 문 열기",
            FloorStage.LastPortrait when PortraitGhostCount == 0 => "침실의 대형 초상화 조사",
            FloorStage.LastPortrait => "대형 초상화 훼손 또는 원본 배송",
            FloorStage.FindMasterKey => FinalLoaded ? "오퍼레이터에게 열쇠 받기" : "훼손된 그림 조사",
            FloorStage.MasterRoom => "저택 주인의 방 수색",
            FloorStage.HallReady => "1층 중앙홀 진입 가능",
            _ => ""
        };

        private bool FloorHost => IsReady && HasStateAuthority;

        private static int CountBits(ulong bits)
        {
            int count = 0;
            while (bits != 0) { bits &= bits - 1; count++; }
            return count;
        }

        [Networked] public NetworkBool BasementClue { get; private set; }
        [Networked] public NetworkBool UpgradedPick { get; private set; }
        [Networked] public ulong DefacedPortraits { get; private set; }
        [Networked] public NetworkBool FinalDefaced { get; private set; }
        [Networked] public NetworkBool FinalLoaded { get; private set; }
        [Networked] public NetworkBool PortraitDamage { get; private set; }
        [Networked] private ulong OpenFloorDoors { get; set; }
        public int DefacedCount => CountBits(DefacedPortraits) + (FinalDefaced ? 1 : 0);
        public bool PristineShipment => FinalLoaded && !PortraitDamage && DefacedCount == 0 && PortraitCount == requiredPortraits;
        public bool AllFloorNotes => CountBits(FloorNotes) >= requiredNotes;
        internal string ItemName(int i) => i == (int)FloorItem.Lockpick && UpgradedPick ? "강화 락픽" : FloorNames[i];

        // 기존 배송 의뢰를 처음 수락한 다음 별도 E 입력으로 추가 의뢰를 받는다.
        internal string FloorOffer(TruckDelivery truck)
        {
            if (SecondFloorStage == FloorStage.Inactive)
            {
                if (truck.QuestActive && truck.CurrentQuest != null && truck.QuestCount >= truck.CurrentQuest.Goal) return null;
                if (!string.IsNullOrWhiteSpace(floorStartEvent) && !IsComplete(floorStartEvent)) return null;
                return truck.QuestActive || truck.QuestIndex > 0 ? "2층 출입 열쇠 수령" : null;
            }
            if (SecondFloorStage == FloorStage.FindMasterKey && FinalLoaded) return "저택 주인의 방 열쇠 수령";
            if (SecondFloorStage >= FloorStage.MasterRoom && AllFloorNotes && !BasementClue) return "지하실 정보 확인";
            return null;
        }

        internal bool SpeakFloorOperator(TruckDelivery truck, NetworkObject actor)
        {
            if (!FloorHost || !Living(actor) || FloorOffer(truck) == null) return false;
            if (SecondFloorStage == FloorStage.Inactive)
            {
                SecondFloorStage = FloorStage.Entry;
                WriteItem((int)FloorItem.EntryKey, 2, actor.transform.position, actor);
            }
            else if (SecondFloorStage == FloorStage.FindMasterKey) AwardMasterKey(actor);
            else BasementClue = true;
            return true;
        }

        public enum FloorDoor { Entry, Bathroom, Lounge, West, UpperHall, InnerRoom, Bedroom, Master, LowerHall }
        [Serializable]
        private class FloorGate
        {
            [Tooltip("문짝 본 또는 FBX의 문 리그 루트")] public Transform root;
            [Tooltip("리그 루트 지정 시 문짝 이름. 양문은 _L, _R을 생략한다.")] public string boneGroup;
            public FloorDoor kind;
        }
        [SerializeField, InspectorName("2층 잠금 문 (문짝 루트)")] private FloorGate[] floorGates = Array.Empty<FloorGate>();

        // 저택 양문은 팀원 문 스크립트와 동일하게 _L / _R을 한 출입구로 취급한다.
        private static string DoorGroup(string bone) =>
            bone.EndsWith("_L", StringComparison.Ordinal) || bone.EndsWith("_R", StringComparison.Ordinal)
                ? bone.Substring(0, bone.Length - 2) : bone;

        private int GateIndex(Collider hit)
        {
            for (int i = 0; i < floorGates.Length && i < 64; i++)
            {
                var root = floorGates[i]?.root;
                if (!root) continue;
                string group = floorGates[i].boneGroup;
                if (!string.IsNullOrEmpty(group))
                {
                    if (hit.transform.IsChildOf(root) && DoorGroup(hit.name) == group) return i;
                    continue;
                }
                if (hit.transform.IsChildOf(root)) return i;
                if (root.name.StartsWith("Door_", StringComparison.Ordinal) &&
                    DoorGroup(root.name) == DoorGroup(hit.name) &&
                    root.GetComponentInParent<MansionDoorInteract>() == hit.GetComponentInParent<MansionDoorInteract>()) return i;
            }
            return -1;
        }

        private static FloorItem Needed(FloorDoor door) => door switch
        {
            FloorDoor.Entry => FloorItem.EntryKey,
            FloorDoor.UpperHall => FloorItem.UpperHallKey,
            FloorDoor.Bedroom => FloorItem.LadyRoomKey,
            FloorDoor.Master => FloorItem.MasterRoomKey,
            FloorDoor.LowerHall => FloorItem.HallKey,
            _ => FloorItem.Lockpick
        };

        private bool CanOpenGate(FloorDoor door, NetworkObject actor)
        {
            if (!OwnsFloorItem(actor, Needed(door))) return false;
            return door switch
            {
                FloorDoor.Entry => SecondFloorStage >= FloorStage.Entry,
                FloorDoor.Bathroom => SecondFloorStage >= FloorStage.MeetBoy,
                FloorDoor.Lounge => SecondFloorStage >= FloorStage.FollowBoy && (!BoyConfigured || BoyAtDoor || BoyInLounge),
                FloorDoor.West => UpgradedPick,
                FloorDoor.InnerRoom => UpgradedPick && SecondFloorStage >= FloorStage.Portraits,
                FloorDoor.UpperHall => !PatrolActive && SecondFloorStage >= FloorStage.West,
                FloorDoor.Bedroom => SecondFloorStage >= FloorStage.LastPortrait,
                FloorDoor.Master => SecondFloorStage >= FloorStage.MasterRoom,
                FloorDoor.LowerHall => SecondFloorStage == FloorStage.HallReady,
                _ => false
            };
        }

        internal string GateHint(Collider hit, NetworkObject actor)
        {
            if (HallHint(hit, actor) is string hint) return hint;
            int i = GateIndex(hit);
            if (i < 0) return null;
            var door = floorGates[i].kind;
            if (door == FloorDoor.UpperHall && PatrolActive) return "감시자 순찰 중 잠김";
            if ((OpenFloorDoors & (1UL << i)) != 0) return null;
            if (CanOpenGate(door, actor)) return "[E] " + ItemName((int)Needed(door)) + " 사용";
            if (door == FloorDoor.Entry && SecondFloorStage == FloorStage.Inactive) return "오퍼레이터에게 2층 출입 열쇠를 받으세요";
            if (door == FloorDoor.Lounge && SecondFloorStage == FloorStage.MeetBoy) return "동관 화장실을 먼저 확인하세요";
            if (door == FloorDoor.Lounge && BoyConfigured && !BoyAtDoor) return "도련님을 따라오세요";
            if (door is FloorDoor.West or FloorDoor.InnerRoom && !UpgradedPick) return "강화 락픽 필요";
            return OwnsFloorItem(actor, Needed(door)) ? "아직 열 수 없습니다" : ItemName((int)Needed(door)) + " 필요";
        }

        // 등록된 잠금 문에만 적용한다. 잠금 해제와 문 열기를 같은 E 입력으로 처리한다.
        internal bool UseFloorGate(RaycastHit hit, PlayerInteraction player, float range)
        {
            if (UseHallGate(hit, player, range)) return true;
            int i = GateIndex(hit.collider);
            NetworkObject actor = player.Object;
            if (i < 0) return false;
            var door = floorGates[i].kind;
            if (door == FloorDoor.UpperHall && PatrolActive) return true;
            if ((OpenFloorDoors & (1UL << i)) != 0) return false;
            if (!FloorHost || hit.distance > range || player.HeldItem || player.Shelter ||
                !Living(actor) || !CanOpenGate(door, actor)) return true;
            var mansion = hit.collider.GetComponentInParent<MansionDoorInteract>();
            if (!mansion || !mansion.TryToggle(player, hit)) return true;
            OpenFloorDoors |= 1UL << i;
            if (door == FloorDoor.Bedroom)
                for (int j = 0; j < floorGates.Length && j < 64; j++)
                    if (floorGates[j]?.kind == FloorDoor.Bedroom) OpenFloorDoors |= 1UL << j;
            if (door == FloorDoor.Entry && SecondFloorStage == FloorStage.Entry) SecondFloorStage = FloorStage.SearchQuarters;
            if (door == FloorDoor.UpperHall && SecondFloorStage == FloorStage.West) SecondFloorStage = FloorStage.Portraits;
            if (door == FloorDoor.Bathroom && !waitForBoyEncounter) BoyEncountered();
            return true;
        }

        [SerializeField, InspectorName("화장실 개방 후 도련님 AI 조우 신호 대기")]
        private bool waitForBoyEncounter;

        // 도련님 조우 및 여가실 의뢰 Host 이벤트에서 호출한다. 강화는 기존 락픽을 따라간다.
        public void BoyEncountered()
        {
            if (FloorHost && SecondFloorStage == FloorStage.MeetBoy && DoorOpened(FloorDoor.Bathroom))
                SecondFloorStage = FloorStage.FollowBoy;
        }

        private bool DoorOpened(FloorDoor kind)
        {
            for (int i = 0; i < floorGates.Length && i < 64; i++)
                if ((OpenFloorDoors & (1UL << i)) != 0 && floorGates[i].kind == kind) return true;
            return false;
        }

        public void AcceptBoyRequest()
        {
            if (!FloorHost || SecondFloorStage != FloorStage.FollowBoy || !DoorOpened(FloorDoor.Lounge)) return;
            if (BoyConfigured && !BoyInLounge) return;
            UpgradedPick = true;
            SecondFloorStage = FloorStage.West;
            BoyThanksTimer = TickTimer.CreateFromSeconds(Runner, 4f);
            onBoyAcceptedHost?.Invoke();
        }

        public bool RecordFloorPortrait(int index, NetworkObject actor, bool defaced)
        {
            if (!FloorHost || !Living(actor) || SecondFloorStage != FloorStage.Portraits ||
                (uint)index >= requiredPortraits || (FloorPortraits & (1UL << index)) != 0 ||
                (defaced && !OwnsFloorItem(actor, FloorItem.CarvingTool))) return false;
            FloorPortraits |= 1UL << index;
            if (defaced) DefacedPortraits |= 1UL << index;
            if (PortraitCount == requiredPortraits)
            {
                SecondFloorStage = FloorStage.LastPortrait;
                WriteItem((int)FloorItem.LadyRoomKey, 2, actor.transform.position, actor);
            }
            return true;
        }

        internal bool DefaceBedroomPortrait(NetworkObject actor, CarryableItem item)
        {
            if (!FloorHost || !Living(actor) || !CanCutBedroom(item) ||
                !OwnsFloorItem(actor, FloorItem.CarvingTool)) return false;
            item.RuinPortrait();
            item.ReservedForStory = true;
            FinalDefaced = true;
            SecondFloorStage = FloorStage.FindMasterKey;
            return true;
        }

        private void InspectRuinedPortrait(GameObject actor)
        {
            if (FloorHost && SecondFloorStage == FloorStage.FindMasterKey && FinalDefaced &&
                actor && actor.TryGetComponent(out NetworkObject player) && Living(player)) AwardMasterKey(player);
        }

        private void AwardMasterKey(NetworkObject actor)
        {
            WriteItem((int)FloorItem.MasterRoomKey, 2, actor.transform.position, actor);
            SecondFloorStage = FloorStage.MasterRoom;
        }

        [SerializeField] private UnityEvent<GameObject> onPortraitCollision = new();
        public void ReportFloorPortraitDamage(GameObject carrier)
        {
            if (!FloorHost || !carrier || !carrier.TryGetComponent(out NetworkObject player) || !Living(player) ||
                SecondFloorStage < FloorStage.Portraits || SecondFloorStage > FloorStage.LastPortrait) return;
            PortraitDamage = true;
            onPortraitCollision.Invoke(carrier);
        }

        public bool ReadFloorNote(int index)
        {
            if (!FloorHost || SecondFloorStage == FloorStage.Inactive || (uint)index >= requiredNotes ||
                (FloorNotes & (1UL << index)) != 0) return false;
            FloorNotes |= 1UL << index;
            return true;
        }

        private bool Living(NetworkObject actor) => actor && actor.IsValid && actor.Runner == Runner &&
            actor.TryGetComponent(out PlayerInteraction player) && !DeathView.Eliminated(player) &&
            Runner.TryGetPlayerObject(actor.InputAuthority, out var mapped) && mapped == actor;

        public bool OwnsFloorItem(NetworkObject actor, FloorItem item)
        {
            if (!IsReady || !actor || !actor.IsValid || actor.Runner != Runner || (uint)item >= SlotCount) return false;
            var slot = FloorItems[(int)item];
            return slot.State == 2 && slot.Holder == actor.Id;
        }

        internal int ItemRevision(int i) => FloorItems[i].Revision;

        private void WriteItem(int i, int state, Vector3 position, NetworkObject holder = null)
        {
            var id = holder ? holder.Id : default;
            if (holder && i == (int)FloorItem.Lockpick && SecondFloorStage == FloorStage.SearchQuarters)
                SecondFloorStage = FloorStage.MeetBoy;
            if (holder && i == (int)FloorItem.HallKey && SecondFloorStage == FloorStage.MasterRoom)
                SecondFloorStage = FloorStage.HallReady;
            lastHolder[i] = id;
            lastFloorPosition[i] = position;
            FloorItems.Set(i, new FloorSlot { State = state, Position = position, Holder = id,
                Revision = FloorItems[i].Revision + 1 });
        }

        private bool SourceReady(FloorItem item) => item switch
        {
            FloorItem.Lockpick => SecondFloorStage >= FloorStage.SearchQuarters,
            FloorItem.Toy or FloorItem.CarvingTool or FloorItem.UpperHallKey => SecondFloorStage >= FloorStage.West,
            FloorItem.HallKey => SecondFloorStage >= FloorStage.MasterRoom && DoorOpened(FloorDoor.Master),
            _ => false
        };

        public bool GrantFloorItem(NetworkObject actor, FloorItem item)
        {
            if (!FloorHost || !SourceReady(item) || !Living(actor) ||
                (uint)item >= SlotCount || FloorItems[(int)item].State != 0) return false;
            WriteItem((int)item, 2, actor.transform.position, actor);
            return true;
        }

        public bool ConsumeFloorItem(NetworkObject actor, FloorItem item)
        {
            if (!FloorHost || item != FloorItem.Toy || !Living(actor) || !OwnsFloorItem(actor, item)) return false;
            WriteItem((int)item, 3, default);
            return true;
        }

        private void DropFloorItem(int i, Vector3 feet)
        {
            // 여러 개를 동시에 잃어도 하나씩 회수할 수 있게 좁은 원에 분산한다.
            var center = feet + Vector3.up * .32f;
            var offset = Quaternion.Euler(0, 45 * i, 0) * Vector3.forward;
            if (!gameObject.scene.GetPhysicsScene().Raycast(center, offset, out _, .42f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) center += offset * .32f;
            var physics = gameObject.scene.GetPhysicsScene();
            int count = physics.Raycast(center, Vector3.down, floorHits, 3f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float closest = float.PositiveInfinity;
            for (int h = 0; h < count; h++)
            {
                var hit = floorHits[h];
                if (hit.distance >= closest || hit.normal.y < .45f ||
                    hit.collider.GetComponentInParent<PlayerInteraction>() ||
                    hit.collider.GetComponentInParent<CarryableItem>()) continue;
                closest = hit.distance;
            }
            if (closest < float.PositiveInfinity) center.y += .07f - closest;
            WriteItem(i, 1, center);
        }

        internal void ReleaseFloorItems(NetworkObject actor)
        {
            if (!FloorHost || !actor || !actor.IsValid) return;
            for (int i = 0; i < SlotCount; i++)
                if (OwnsFloorItem(actor, (FloorItem)i)) DropFloorItem(i, actor.transform.position);
        }

        private void TickFloor()
        {
            TickBedroom();
            if (SecondFloorStage == FloorStage.Inactive) return;
            TickBoy();
            SpawnHallPortraits();
            TickPatrol();
            ApplyHallGates();
            foreach (var src in floorSources)
                if (src != null && src.point && SourceReady(src.item) && SecondFloorStage >= src.from &&
                    FloorItems[(int)src.item].State == 0)
                    WriteItem((int)src.item, 1, src.point.position);
            for (int i = 0; i < SlotCount; i++)
            {
                var slot = FloorItems[i];
                if (slot.State != 2) continue;
                if (Runner.TryFindObject(slot.Holder, out var actor) && Living(actor))
                {
                    lastHolder[i] = slot.Holder;
                    lastFloorPosition[i] = actor.transform.position;
                }
                else DropFloorItem(i, lastHolder[i] == slot.Holder ? lastFloorPosition[i] : slot.Position);
            }
        }

        internal int AimFloorItem(Ray ray, float range)
        {
            int best = -1;
            if (SecondFloorStage == FloorStage.Inactive) return best;
            float score = float.MaxValue;
            for (int i = 0; i < SlotCount; i++)
            {
                var slot = FloorItems[i];
                if (slot.State != 1) continue;
                var delta = slot.Position - ray.origin;
                float along = Vector3.Dot(delta, ray.direction);
                float miss = (delta - ray.direction * along).sqrMagnitude;
                if (along <= 0 || along > range || miss > .035f || miss >= score) continue;
                if (gameObject.scene.GetPhysicsScene().Raycast(ray.origin, delta.normalized, out _,
                    delta.magnitude - .06f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                score = miss;
                best = i;
            }
            return best;
        }

        internal bool PickupFloorItem(NetworkObject actor, Ray ray, float range)
        {
            if (!FloorHost || !Living(actor)) return false;
            int i = AimFloorItem(ray, range);
            if (i < 0) return false;
            WriteItem(i, 2, actor.transform.position, actor);
            return true;
        }

        internal bool CanGiveFloorItem(NetworkObject from, NetworkObject to)
        {
            if (from == to || !Living(from) || !Living(to)) return false;
            var a = from.GetComponent<PlayerInteraction>();
            var b = to.GetComponent<PlayerInteraction>();
            var delta = b.RescueEye - a.RescueEye;
            if (a.Shelter || b.Shelter || delta.magnitude > transferRange) return false;
            int count = gameObject.scene.GetPhysicsScene().Raycast(a.RescueEye, delta.normalized, floorHits,
                delta.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == floorHits.Length) return false;
            for (int i = 0; i < count; i++)
            {
                var player = floorHits[i].collider.GetComponentInParent<PlayerInteraction>();
                if (player != a && player != b) return false;
            }
            return true;
        }

        internal void MoveFloorItem(NetworkObject actor, int i, int revision, NetworkId target)
        {
            if (!FloorHost || !Living(actor) || !OwnsFloorItem(actor, (FloorItem)i) ||
                FloorItems[i].Revision != revision || actor.GetComponent<PlayerInteraction>().Shelter) return;
            if (target == default) DropFloorItem(i, actor.transform.position);
            else if (Runner.TryFindObject(target, out var other) && CanGiveFloorItem(actor, other))
                WriteItem(i, 2, other.transform.position, other);
        }

        private void RenderFloor()
        {
            RenderBedroom();
            RenderHallGates();
            RenderBoy();
            if (presentedPatrol != (bool)PatrolActive)
            {
                presentedPatrol = PatrolActive;
                onPatrolView.Invoke(PatrolActive);
            }
            if (shownStage != (int)SecondFloorStage)
            {
                shownStage = (int)SecondFloorStage;
                onFloorStage?.Invoke(shownStage);
            }
            if (SecondFloorStage == FloorStage.Inactive) return;
            for (int i = 0; i < SlotCount; i++)
            {
                var slot = FloorItems[i];
                var marker = floorMarkers[i];
                if (slot.State != 1)
                {
                    if (marker && marker.activeSelf) marker.SetActive(false);
                    continue;
                }
                if (!marker)
                {
                    marker = floorMarkers[i] = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    marker.GetComponent<Collider>().enabled = false;
                    marker.name = FloorNames[i];
                    marker.transform.SetParent(transform, true);
                    marker.transform.localScale = new Vector3(.17f, .12f, .17f);
                    var material = marker.GetComponent<Renderer>().material;
                    material.color = new Color32(229, 179, 91, 255);
                    if ((i == (int)FloorItem.Lockpick || i == (int)FloorItem.CarvingTool ||
                         i == (int)FloorItem.UpperHallKey) && material.HasProperty("_EmissionColor"))
                    {
                        material.EnableKeyword("_EMISSION");
                        material.SetColor("_EmissionColor", new Color(.72f, .38f, .07f));
                    }
                }
                if (marker.transform.position != slot.Position) marker.transform.position = slot.Position;
                if (!marker.activeSelf) marker.SetActive(true);
            }
        }

        private void ClearFloor()
        {
            presentedPatrol = null;
            spawnedPortraits = 0;
            portraitRetry = default;
            portraitWarning = false;
            ClearBedroom();
            ClearHallGates();
            ClearBoy();
            shownStage = -1;
            foreach (var marker in floorMarkers)
                if (marker)
                {
                    Destroy(marker.GetComponent<Renderer>().sharedMaterial);
                    Destroy(marker);
                }
        }

#if UNITY_EDITOR
        [ContextMenu("2층 테스트 · 출입 열쇠 지급 (Host)")]
        private void TestFloorKey()
        {
            if (!Application.isPlaying || !FloorHost || SecondFloorStage != FloorStage.Inactive ||
                !Runner.TryGetPlayerObject(Runner.LocalPlayer, out var actor) || !Living(actor)) return;
            SecondFloorStage = FloorStage.Entry;
            WriteItem((int)FloorItem.EntryKey, 2, actor.transform.position, actor);
        }
#endif
    }
}
