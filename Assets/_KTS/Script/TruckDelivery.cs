using UnityEngine;
using UnityEngine.SceneManagement;
using Fusion;
using TMPro;
using System.Collections.Generic;

namespace KTS
{
    public class TruckDelivery : NetworkBehaviour
    {
        [SerializeField] private DeliveryExperience experience = new();

        [Header("Operator / Team Quests")]
        [SerializeField] private Transform operatorNpc;
        [SerializeField] private string operatorRootName = "female";
        [SerializeField, InspectorName("퀘스트 목록 (진행 순서)")] private OperatorQuest[] quests = { new OperatorQuest() };
        [Networked] public int QuestIndex { get; private set; }
        [Networked, Capacity(OperatorQuest.MaxRequirements)] private NetworkArray<int> QuestItems => default;
        internal int RequirementCount(int index) => QuestActive ? QuestItems[index] : 0;
        [Networked] public int QuestCount { get; private set; }
        [Networked] public NetworkBool QuestActive { get; private set; }
        [Networked] private TickTimer QuestCooldown { get; set; }

        internal OperatorQuest QuestAt(int i) => quests != null && i >= 0 && i < quests.Length ? quests[i] : null;
        internal OperatorQuest CurrentQuest => QuestAt(QuestIndex);
        internal bool HasOperator => operatorNpc && operatorNpc.gameObject.activeInHierarchy && QuestAt(0) != null;

        // 배송 확정 후 Despawn 전에만 집계한다. 초과 수량은 다른 항목으로 넘어가지 않는다.
        private void CountQuestItem(OperatorQuest quest, ItemSize size, string name)
        {
            if (!quest.TrySlot(size, name, out int slot)) return;
            int before = QuestItems[slot];
            if (before >= quest.requirements[slot].quantity) return;
            QuestItems.Set(slot, before + 1);
            QuestCount++;
        }

        internal bool LoadingSurface(Collider other) =>
            other == rampCollider || other.name == "LoadingFloor" ||
            (rampHinge && other.transform.IsChildOf(rampHinge));

        internal bool AllowsCarriedItem(Collider other) =>
            LoadingSurface(other) || other.name is "LeftWall" or "RightWall" or "FrontWall";

        private void BindOperator()
        {
            if (operatorNpc || string.IsNullOrEmpty(operatorRootName)) return;
            foreach (var root in gameObject.scene.GetRootGameObjects())
            {
                if (root.name != operatorRootName) continue;
                operatorNpc = root.transform;
                break;
            }
        }

        // 모델에 물리 충돌체를 넣지 않고 시선과 앞쪽 장애물 거리를 함께 검사한다.
        internal bool LookingAtOperator(Ray ray, float range, RaycastHit hit)
        {
            if (!HasOperator) return false;
            var bounds = new Bounds(operatorNpc.position + Vector3.up * 0.95f, new Vector3(0.82f, 1.9f, 0.82f));
            if (!bounds.IntersectRay(ray, out float distance) || distance > range) return false;
            return !hit.collider || hit.distance >= distance || hit.collider.transform.IsChildOf(operatorNpc);
        }

        internal void TalkToOperator()
        {
            if (!HasStateAuthority || !HasOperator || !QuestCooldown.ExpiredOrNotRunning(Runner)) return;
            var quest = CurrentQuest;
            if (quest == null || !quest.Configured) return;
            if (!QuestActive)
            {
                QuestCount = 0;
                if (quest.Specific)
                    for (int i = 0; i < quest.requirements.Length; i++) QuestItems.Set(i, 0);
                QuestActive = true;
            }
            else if (QuestCount >= quest.Goal)
            {
                QuestIndex++;
                QuestActive = false;
                QuestCount = 0;
                GrantQuestRewards(quest);
            }
            else return;
            // 같은 틱에 여러 팀원이 보고해도 다음 의뢰가 함께 수락되지 않게 한다.
            QuestCooldown = TickTimer.CreateFromSeconds(Runner, QuestActive ? 0.5f : 4f);
        }

        // 완료 보고를 확정한 Host만 호출한다. 배송 실적과 별개로 팀 지갑에 한 번 지급한다.
        private void GrantQuestRewards(OperatorQuest quest)
        {
            if (!HasStateAuthority) return;
            TeamMoney = (int)System.Math.Min(int.MaxValue, (long)TeamMoney + quest.Money);
            if (quest.XP == 0) return;

            var credited = new HashSet<string>();
            foreach (var player in Runner.ActivePlayers)
            {
                if (!Runner.TryGetPlayerObject(player, out var obj) || !obj || !obj.IsValid ||
                    !obj.TryGetComponent(out PlayerStatus status) || status.ExperienceId == null ||
                    !credited.Add(status.ExperienceId)) continue;

                // 팀 의뢰 XP는 운반 기여도와 구분해 기존 팀 경험치에 합산한다.
                int amount = Mathf.Min(quest.XP, int.MaxValue - status.TotalExperience);
                if (amount > 0) ExperienceStore.Credit(Runner, status.ExperienceId, amount, 0);
            }
            PlayerPrefs.Save();
        }

        [Header("Truck Components")]
        [SerializeField] private GameObject truckVisual;
        [SerializeField] private BoxCollider cargoZone;
        [SerializeField] private Transform dispatchPoint;

        [Header("Truck Animation")]
        [SerializeField] private Transform truckModel;
        [SerializeField] private Transform leftCargoDoor;
        [SerializeField] private Transform rightCargoDoor;
        [SerializeField] private Transform rampHinge;
        [SerializeField] private Collider rampCollider;
        [SerializeField] private Transform[] wheelBones = new Transform[4];
        [SerializeField] private float doorOpenAngle = 106f;
        [SerializeField] private float rampFoldAngle = 75f;
        [SerializeField, Min(0.1f)] private float doorSeconds = 1f;
        [SerializeField, Min(0.1f)] private float rampSeconds = 1f;
        [SerializeField, Min(0.1f)] private float travelSeconds = 3f;
        [SerializeField, Min(0f)] private float travelDistance = 12f;
        [SerializeField, Min(0f), Tooltip("복귀 시작 거리(m). 0이면 출발 거리와 동일하게 사용합니다.")]
        private float returnDistance;
        [SerializeField, Min(0.01f)] private float wheelRadius = 0.4f;

        [Header("Cargo Bonus")]
        [SerializeField, Min(1)] private int firstBonusPoints = 10;
        [SerializeField, Range(3, 5)] private int firstBonusPercent = 3;
        [SerializeField, Min(1)] private int secondBonusPoints = 15;
        [SerializeField, Range(3, 5)] private int secondBonusPercent = 4;
        [SerializeField, Min(1)] private int thirdBonusPoints = 20;
        [SerializeField, Range(3, 5)] private int thirdBonusPercent = 5;

        [Header("Delivery Settings")]
        [SerializeField] private float dispatchDistance = 3f;
        [SerializeField, Tooltip("트럭이 화면 밖에 머무르는 배송 대기 시간")] private float returnSeconds = 5f;
        [SerializeField] private LayerMask cargoLayer = ~0;

        [Header("UI")]
        [SerializeField] private TMP_Text moneyText;
        [SerializeField] private TMP_Text cargoCountText;
        [SerializeField] private TMP_Text cargoValueText;
        [SerializeField] private TMP_Text truckStatusText;

        [Header("Dispatch Interaction UI")]
        [SerializeField] private GameObject dispatchPromptPanel;
        [SerializeField] private TMP_Text dispatchPromptText;

        [SerializeField] private GameObject truckPanel;
        internal bool TruckPanelVisible => truckPanel && truckPanel.activeInHierarchy;
        // 네트워크 배송 정보
        [Networked] public int TeamMoney { get; set; }
        [Networked] public int TotalEarned { get; set; }   // [MJS 추가] 누적 배송 수익 (상점에서 써도 줄지 않음)
        [Networked] public int CargoCount { get; set; }
        [Networked] public int CargoValue { get; set; }
        [Networked] public int DeliveryCount { get; set; }

        [Networked] public NetworkBool IsDelivering { get; set; }
        [Networked] private TickTimer ReturnTimer { get; set; }

        private TickTimer scanTimer;

        private bool visualReady;
        private Vector3 modelRestPosition;
        private Vector3 travelAxis;
        private float ReturnDistance => returnDistance > 0f ? returnDistance : travelDistance;
        private Quaternion leftDoorRest, rightDoorRest, rampRest;
        private Vector3 leftDoorAxis, rightDoorAxis, rampAxis;
        private Quaternion[] wheelRest;
        private Vector3[] wheelAxes;
        private Collider[] modelColliders;
        private bool[] modelColliderEnabled;
        private bool rampColliderEnabled;

        private float DoorTime => Mathf.Max(0.1f, doorSeconds);
        private float RampTime => rampHinge == null ? 0f : Mathf.Max(0.1f, rampSeconds);
        private float TravelTime => Mathf.Max(0.1f, travelSeconds);
        private float WaitTime => Mathf.Max(0.1f, returnSeconds);
        private float TotalTime => truckModel == null ? WaitTime : 2f * (DoorTime + RampTime + TravelTime) + WaitTime;

        private readonly Collider[] cargoHits = new Collider[256];
        private readonly HashSet<CarryableItem> loadedItems = new();
        private readonly HashSet<CarryableItem> heldItems = new();

        // 네트워크 초기화
        private readonly DeliveryScoreboard scoreboard = new();

        // 저장용 식별자는 Host에 남기고 이번 배송의 지급액만 전송한다.
        private void SendReport(DeliveryExperience.Shipment shipment, int money, int count, int points, int percent, int bonus)
        {
            var rows = new List<int>();
            foreach (var player in Runner.ActivePlayers)
            {
                if (!Runner.TryGetPlayerObject(player, out var obj) || obj == null ||
                    !obj.TryGetComponent(out PlayerStatus status) || status.ExperienceId == null) continue;
                shipment.awards.TryGetValue(status.ExperienceId, out var award);
                rows.Add(player.PlayerId);
                rows.Add(award.team);
                rows.Add(award.personal);
            }
            RPC_DeliveryReport(DeliveryCount, money, count, points, percent, bonus, rows.ToArray());
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All, Channel = RpcChannel.Reliable)]
        private void RPC_DeliveryReport(int number, int money, int count, int points, int percent, int bonus, int[] rows)
        {
            scoreboard.Enqueue(number, money, count, points, percent, bonus, rows, Runner.LocalPlayer.PlayerId);
        }

        public override void Despawned(NetworkRunner runner, bool hasState) => scoreboard.Clear();

        public override void Spawned()
        {
            BindOperator();
            if (quests != null)
                foreach (var quest in quests)
                    if (quest != null && !quest.Prepare())
                        Debug.LogWarning($"[퀘스트] {quest.title} 배송 목록 오류. 1~8개 항목, 빈 참조, 중복 종류, 수량, 포장 상자 여부를 확인하세요.", this);
            InitializeVisual();
            UpdateVisual();
        }

        // Host에서 배송 시스템 관리
        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority) return;

            // 트럭 배송 중
            if (IsDelivering)
            {
                if (ReturnTimer.Expired(Runner))
                {
                    IsDelivering = false;
                    ReturnTimer = TickTimer.None;

                    print("빈 트럭 도착");
                }

                UpdateVisual();
                return;
            }

            // 0.2초마다 적재된 이삿짐 확인
            if (!scanTimer.IsRunning || scanTimer.Expired(Runner))
            {
                ScanCargo();
                scanTimer = TickTimer.CreateFromSeconds(Runner, 0.2f);
            }
        }

        // 트럭 적재함 내부 이삿짐 검사
        private bool ScanCargo()
        {
            loadedItems.Clear();
            heldItems.Clear();

            CargoCount = 0;
            CargoValue = 0;

            if (cargoZone == null) return false;

            // 플레이어가 들고 있는 물건 확인
            foreach (PlayerRef player in Runner.ActivePlayers)
            {
                if (!Runner.TryGetPlayerObject(player, out NetworkObject playerObject)) continue;

                PlayerInteraction interaction = playerObject.GetComponent<PlayerInteraction>();

                if (interaction != null && interaction.HeldCarryable != null)
                    heldItems.Add(interaction.HeldCarryable);
            }

            // 변경된 물리 위치 반영
            Physics.SyncTransforms();

            Vector3 center = cargoZone.transform.TransformPoint(cargoZone.center);
            Vector3 scale = cargoZone.transform.lossyScale;

            scale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));

            Vector3 halfExtents = Vector3.Scale(cargoZone.size * 0.5f, scale);

            int count = gameObject.scene.GetPhysicsScene().OverlapBox(
                center,
                halfExtents,
                cargoHits,
                cargoZone.transform.rotation,
                cargoLayer,
                QueryTriggerInteraction.Ignore
            );

            // 검사 배열 초과 시 정산 방지
            if (count >= cargoHits.Length) return false;

            for (int i = 0; i < count; i++)
            {
                Collider hit = cargoHits[i];

                if (hit == null) continue;

                CarryableItem item = hit.GetComponentInParent<CarryableItem>();

                if (item == null || item.Object == null || !item.Object.IsValid) continue;
                if (item.Runner != Runner || !item.HasStateAuthority) continue;

                // 운반 중이거나 협동 운반 대기 중인 물건 제외
                if (item.IsCarried || heldItems.Contains(item)) continue;
                if (item.PortraitRoom > 0 && item.IsFalling) continue;
                if (item.IsBedroomPortrait && (item.ReservedForStory || item.IsFalling || item.Carrier ||
                    item.SecondCarrier || item.IsRhythmActive || !item.CanReceiveCargo)) continue;

                // 콜라이더 중심이 실제 적재 구역 내부인지 확인
                Vector3 localCenter = cargoZone.transform.InverseTransformPoint(hit.bounds.center);
                localCenter -= cargoZone.center;

                Vector3 halfSize = cargoZone.size * 0.5f;

                if (Mathf.Abs(localCenter.x) > halfSize.x ||
                    Mathf.Abs(localCenter.y) > halfSize.y ||
                    Mathf.Abs(localCenter.z) > halfSize.z)
                    continue;

                if (item.Container)
                {
                    var box = item.Container;
                    if (box.Count == 0 || !loadedItems.Add(item)) continue;
                    foreach (var entry in box.contents) entry.progress.loaded = true;
                    CargoCount += box.Count;
                    CargoValue += box.ContentsValue;
                    continue;
                }
                // 동일한 이삿짐 중복 계산 방지
                if (!loadedItems.Add(item)) continue;
                // 첫 실제 적재 이후 꺼내서 다시 운반해도 기여도를 추가하지 않는다.
                if (item.PortraitRoom > 0) StoryQuestManager.For(Runner)?.LoadHallPortrait(item);
                item.Progress.loaded = true;

                CargoCount++;
                CargoValue += Mathf.Max(0, item.DeliveryPrice);
            }

            return true;
        }

        // 플레이어의 트럭 출발 요청
        public bool TryDispatch(Vector3 playerPosition)
        {
            if (!HasStateAuthority || IsDelivering) return false;
            if (dispatchPoint == null) return false;

            // 트럭 출발 위치와 거리 확인
            float distance = Vector3.Distance(playerPosition, dispatchPoint.position);

            if (distance > dispatchDistance) return false;

            // 적재함이나 경사로에 플레이어가 남아 있으면 출발하지 않음
            if (truckModel != null && HasPlayerInLoadingArea())
            {
                print("트럭 또는 경사로에 플레이어가 있습니다.");
                return false;
            }

            // 출발 직전 적재 상태 검사
            if (!ScanCargo()) return false;

            if (CargoCount == 0)
            {
                print("트럭에 적재된 이삿짐이 없습니다.");
                return false;
            }

            // 배송 정보 저장
            int deliveredCount = CargoCount;
            // 출발 직전 중복 제거된 적재 목록에만 최고 보너스 한 번 적용.
            int points = 0;
            int small = 0, medium = 0, large = 0;
            foreach (var cargo in loadedItems)
            {
                if (cargo.Container)
                {
                    small += cargo.Container.Count;
                    points += cargo.Container.Count;
                    continue;
                }
                if (cargo.Size == ItemSize.Small) small++;
                else if (cargo.Size == ItemSize.Medium) medium++;
                else if (cargo.Size == ItemSize.Large) large++;
                points += cargo.Size switch
                {
                    ItemSize.Small => 1,
                    ItemSize.Medium => 2,
                    ItemSize.Large => 3,
                    _ => 0
                };
            }
            int percent = points >= firstBonusPoints ? firstBonusPercent : 0;
            if (points >= secondBonusPoints) percent = Mathf.Max(percent, secondBonusPercent);
            if (points >= thirdBonusPoints) percent = Mathf.Max(percent, thirdBonusPercent);
            int bonus = (int)((long)CargoValue * percent / 100);
            int earnedMoney = CargoValue + bonus;
            int previousMoney = TeamMoney;

            // 중복 배송 방지
            IsDelivering = true;
            var shipment = experience.Capture(Runner, loadedItems);

            // 팀 공용 수익 누적
            TeamMoney = previousMoney + earnedMoney;
            TotalEarned += earnedMoney;   // [MJS 추가] 진행도용 누적값. TeamMoney와 달리 차감하지 않는다.
            DeliveryCount++;
            var quest = CurrentQuest;
            if (QuestActive && quest != null && quest.Configured)
            {
                if (quest.Specific)
                {
                    foreach (var cargo in loadedItems)
                    {
                        if (cargo.Container)
                        {
                            foreach (var entry in cargo.Container.contents)
                                CountQuestItem(quest, ItemSize.Small, entry.name);
                        }
                        else CountQuestItem(quest, cargo.Size, cargo.ItemName);
                    }
                }
                else QuestCount = quest.Advance(QuestCount, deliveredCount, small, medium, large, earnedMoney);
            }
            experience.Commit(Runner, shipment);
            // 적재함 조회가 아닌 실제 정산 성공 후, Despawn 전에만 열쇠 수령을 허용한다.
            foreach (var cargo in loadedItems)
                if (cargo && cargo.IsBedroomPortrait)
                    StoryQuestManager.For(Runner)?.CommitBedroomDelivery(cargo);

            print($"기존 수익 : {previousMoney:N0}원");
            print($"배송 수익 : {earnedMoney:N0}원");
            print($"누적 수익 : {TeamMoney:N0}원");

            // 배송 복귀 시간 설정
            ReturnTimer = TickTimer.CreateFromSeconds(Runner, TotalTime);

            UpdateVisual();

            // 배송된 이삿짐 제거
            foreach (CarryableItem item in loadedItems)
            {
                if (item != null && item.Object != null && item.Object.IsValid)
                    Runner.Despawn(item.Object);
            }

            // 적재 정보 초기화
            loadedItems.Clear();

            CargoCount = 0;
            CargoValue = 0;

            print($"배송 성공 : {deliveredCount}개 / 수익 : {earnedMoney:N0}원");
            print($"현재 팀 수익 : {TeamMoney:N0}원");

            SendReport(shipment, earnedMoney, deliveredCount, points, percent, bonus);
            return true;
        }

        // 주변 트럭 출발 요청
        public static bool DispatchNearby(NetworkRunner runner, Vector3 playerPosition)
        {
            TruckDelivery[] trucks = FindObjectsByType<TruckDelivery>(FindObjectsSortMode.None);

            foreach (TruckDelivery truck in trucks)
            {
                if (truck.Object == null || !truck.Object.IsValid) continue;
                if (truck.Runner != runner || !truck.HasStateAuthority) continue;
                if (truck.dispatchPoint == null) continue;

                // 트럭 단말기와 거리 확인
                float distance = Vector3.Distance(playerPosition, truck.dispatchPoint.position);

                if (distance > truck.dispatchDistance) continue;

                // 트럭 출발 시도
                truck.TryDispatch(playerPosition);

                // 단말기 근처에서는 F키를 트럭 조작에만 사용
                return true;
            }

            // 주변에 트럭 단말기가 없음
            return false;
        }

        // 모든 플레이어에게 UI 및 트럭 상태 표시
        public override void Render()
        {
            scoreboard.ShowNext(truckStatusText != null ? truckStatusText.font : TMP_Settings.defaultFontAsset);
            UpdateVisual();

            // 팀 공용 수익
            if (moneyText != null)
                moneyText.text = $"₩ {TeamMoney:N0}";

            // 적재 수량
            if (cargoCountText != null)
                cargoCountText.text = $"적재 수량 : {CargoCount}개";

            // 예상 배송 수익
            if (cargoValueText != null)
                cargoValueText.text = $"₩ {CargoValue:N0}";

            // 트럭 상태
            if (truckStatusText != null)
            {
                if (IsDelivering)
                {
                    float remaining = ReturnTimer.RemainingTime(Runner) ?? 0f;

                    truckStatusText.text = $"{GetDeliveryStatus()} ({Mathf.CeilToInt(remaining)}초)";
                    truckStatusText.color = new Color32(243, 209, 138, 255);
                }
                else if (CargoCount > 0)
                {
                    truckStatusText.text = "출발 가능";
                    truckStatusText.color = new Color32(141, 206, 160, 255);
                }
                else
                {
                    truckStatusText.text = "적재 대기 중";
                    truckStatusText.color = new Color32(189, 197, 204, 255);
                }
            }
            UpdateDispatchPrompt();
        }

        // 트럭 내부 및 경사로의 플레이어 확인 (플레이어 기준점 + 여유 거리)
        private bool HasPlayerInLoadingArea()
        {
            foreach (PlayerRef member in Runner.ActivePlayers)
            {
                if (!Runner.TryGetPlayerObject(member, out NetworkObject playerObject)) continue;
                Vector3 position = playerObject.transform.position;

                if (cargoZone != null && (cargoZone.ClosestPoint(position) - position).sqrMagnitude <= 0.35f * 0.35f)
                    return true;

                if (rampCollider != null && rampCollider.enabled && rampCollider.gameObject.activeInHierarchy &&
                    (rampCollider.ClosestPoint(position) - position).sqrMagnitude <= 0.35f * 0.35f)
                    return true;
            }

            return false;
        }

        // 문은 닫힌 상태, 경사로는 펼쳐진 상태를 기준 자세로 저장
        private void InitializeVisual()
        {
            if (visualReady || truckModel == null) return;

            modelRestPosition = truckModel.localPosition;
            Vector3 direction = truckModel.forward;
            travelAxis = truckModel.parent != null ? truckModel.parent.InverseTransformVector(direction) : direction;

            if (leftCargoDoor != null)
            {
                leftDoorRest = leftCargoDoor.localRotation;
                leftDoorAxis = leftCargoDoor.InverseTransformDirection(truckModel.up);
            }

            if (rightCargoDoor != null)
            {
                rightDoorRest = rightCargoDoor.localRotation;
                rightDoorAxis = rightCargoDoor.InverseTransformDirection(truckModel.up);
            }

            if (rampHinge != null)
            {
                rampRest = rampHinge.localRotation;
                rampAxis = rampHinge.InverseTransformDirection(truckModel.right);
                if (rampCollider == null) rampCollider = rampHinge.GetComponentInChildren<Collider>(true);
            }

            rampColliderEnabled = rampCollider != null && rampCollider.enabled;

            wheelRest = new Quaternion[wheelBones.Length];
            wheelAxes = new Vector3[wheelBones.Length];

            for (int i = 0; i < wheelBones.Length; i++)
            {
                if (wheelBones[i] == null) continue;
                wheelRest[i] = wheelBones[i].localRotation;
                wheelAxes[i] = wheelBones[i].InverseTransformDirection(truckModel.right);
            }

            modelColliders = truckModel.GetComponentsInChildren<Collider>(true);
            modelColliderEnabled = new bool[modelColliders.Length];

            for (int i = 0; i < modelColliders.Length; i++)
                modelColliderEnabled[i] = modelColliders[i].enabled;

            visualReady = true;
        }

        private float ElapsedTime => Mathf.Clamp(TotalTime - (ReturnTimer.RemainingTime(Runner) ?? 0f), 0f, TotalTime);

        private static float Progress(float elapsed, float duration)
        {
            if (duration <= 0f) return 1f;

            float t = Mathf.Clamp01(elapsed / duration);
            return Mathf.SmoothStep(0f, 1f, t);
        }

        // 동일한 네트워크 타이머로 모든 클라이언트의 연출 계산
        private void UpdateVisual()
        {
            if (truckVisual != null && truckVisual != (truckModel != null ? truckModel.gameObject : null))
                truckVisual.SetActive(!IsDelivering);

            if (!visualReady || truckModel == null) return;

            float doorOpen = 1f;
            float rampFold = 0f;
            float offset = 0f;
            float traveled = 0f;
            bool visible = true;
            bool rampVisible = true;
            bool atDock = true;

            if (IsDelivering)
            {
                float t = ElapsedTime;

                if (t < RampTime)
                {
                    rampFold = Progress(t, RampTime);
                }
                else if ((t -= RampTime) < DoorTime)
                {
                    rampFold = 1f;
                    rampVisible = false;
                    doorOpen = 1f - Progress(t, DoorTime);
                }
                else if ((t -= DoorTime) < TravelTime)
                {
                    doorOpen = 0f;
                    rampVisible = false;
                    atDock = false;
                    offset = travelDistance * Progress(t, TravelTime);
                    traveled = offset;
                }
                else if ((t -= TravelTime) < WaitTime)
                {
                    doorOpen = 0f;
                    rampVisible = false;
                    atDock = false;
                    visible = false;
                    offset = travelDistance;
                    traveled = travelDistance;
                }
                else if ((t -= WaitTime) < TravelTime)
                {
                    doorOpen = 0f;
                    rampVisible = false;
                    atDock = false;
                    float progress = Progress(t, TravelTime);
                    offset = (progress - 1f) * ReturnDistance;
                    traveled = travelDistance + progress * ReturnDistance;
                }
                else if ((t -= TravelTime) < DoorTime)
                {
                    rampVisible = false;
                    doorOpen = Progress(t, DoorTime);
                    traveled = travelDistance + ReturnDistance;
                }
                else
                {
                    t -= DoorTime;
                    rampFold = 1f - Progress(t, RampTime);
                    traveled = travelDistance + ReturnDistance;
                }
            }

            truckModel.localPosition = modelRestPosition + travelAxis * offset;

            if (leftCargoDoor != null)
                leftCargoDoor.localRotation = leftDoorRest * Quaternion.AngleAxis(doorOpenAngle * doorOpen, leftDoorAxis);

            if (rightCargoDoor != null)
                rightCargoDoor.localRotation = rightDoorRest * Quaternion.AngleAxis(-doorOpenAngle * doorOpen, rightDoorAxis);

            // 바퀴는 실제 WheelCollider 대신 이동 거리를 기준으로 회전
            float completedTrips = Mathf.Max(0, DeliveryCount - (IsDelivering ? 1 : 0));
            float distance = completedTrips * (travelDistance + ReturnDistance) + traveled;
            float spin = Mathf.Repeat(distance / Mathf.Max(0.01f, wheelRadius) * Mathf.Rad2Deg, 360f);

            for (int i = 0; i < wheelBones.Length; i++)
            {
                if (wheelBones[i] != null)
                    wheelBones[i].localRotation = wheelRest[i] * Quaternion.AngleAxis(spin, wheelAxes[i]);
            }

            // 이동 중에는 차량 충돌체를 꺼서 플레이어와 물리 충돌하지 않게 함
            for (int i = 0; i < modelColliders.Length; i++)
            {
                if (modelColliders[i] != null)
                {
                    bool enabled = atDock && visible && modelColliderEnabled[i];
                    if (modelColliders[i].enabled != enabled) modelColliders[i].enabled = enabled;
                }
            }

            if (truckModel.gameObject.activeSelf != visible)
                truckModel.gameObject.SetActive(visible);

            if (rampHinge != null)
            {
                rampHinge.localRotation = rampRest * Quaternion.AngleAxis(rampFoldAngle * rampFold, rampAxis);
                if (rampHinge.gameObject.activeSelf != rampVisible)
                    rampHinge.gameObject.SetActive(rampVisible);
            }

            // 경사로는 완전히 펼쳐진 적재 대기 상태에서만 사용
            if (rampCollider != null)
            {
                bool enabled = !IsDelivering && rampColliderEnabled;
                if (rampCollider.enabled != enabled) rampCollider.enabled = enabled;
            }
        }

        // 배송 단계에 맞는 UI 문구
        private string GetDeliveryStatus()
        {
            if (truckModel == null) return "배송 중";

            float t = ElapsedTime;
            if (t < RampTime) return "경사로 접는 중";
            if ((t -= RampTime) < DoorTime) return "뒷문 닫는 중";
            if ((t -= DoorTime) < TravelTime) return "트럭 출발 중";
            if ((t -= TravelTime) < WaitTime) return "배송 중";
            if ((t -= WaitTime) < TravelTime) return "빈 트럭 복귀 중";
            if ((t -= TravelTime) < DoorTime) return "뒷문 여는 중";
            return rampHinge == null ? "적재 준비 중" : "경사로 펼치는 중";
        }

        // 트럭 상호작용 UI 표시
        private void UpdateDispatchPrompt()
        {
            if (dispatchPromptPanel == null || dispatchPromptText == null) return;

            // 로컬 플레이어 확인
            if (!Runner.TryGetPlayerObject(Runner.LocalPlayer, out NetworkObject playerObject) || dispatchPoint == null)
            {
                dispatchPromptPanel.SetActive(false);

                if (truckPanel != null)
                    truckPanel.SetActive(false);

                return;
            }

            // 트럭 단말기와 거리 확인
            float distance = Vector3.Distance(playerObject.transform.position, dispatchPoint.position);
            bool isNearby = distance <= dispatchDistance;
            bool showUI = isNearby && !EmoteMenu.IsOpen && !DeathView.LocalDead;

            // 트럭 정보 및 상호작용 UI 표시
            dispatchPromptPanel.SetActive(showUI);

            if (truckPanel != null)
                truckPanel.SetActive(showUI);

            if (!showUI) return;

            // 배송 상태 확인
            if (IsDelivering)
            {
                float remaining = ReturnTimer.RemainingTime(Runner) ?? 0f;
                dispatchPromptText.text = $"{GetDeliveryStatus()} ({Mathf.CeilToInt(remaining)}초)";
            }
            else if (CargoCount == 0)
            {
                dispatchPromptText.text = "적재된 이삿짐이 없습니다";
            }
            else
            {
                dispatchPromptText.text = $"[{GameKeys.Name(Binding.Action)}] 트럭 보내기";
            }
        }
    }
}