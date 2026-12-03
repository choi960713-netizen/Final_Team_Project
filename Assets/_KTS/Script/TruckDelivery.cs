using UnityEngine;
using UnityEngine.SceneManagement;
using Fusion;
using TMPro;
using System.Collections.Generic;

namespace KTS
{
    public class TruckDelivery : NetworkBehaviour
    {
        [Header("Truck Components")]
        [SerializeField] private GameObject truckVisual;
        [SerializeField] private BoxCollider cargoZone;
        [SerializeField] private Transform dispatchPoint;

        [Header("Delivery Settings")]
        [SerializeField] private float dispatchDistance = 3f;
        [SerializeField] private float returnSeconds = 5f;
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
        // 네트워크 배송 정보
        [Networked] public int TeamMoney { get; set; }
        [Networked] public int CargoCount { get; set; }
        [Networked] public int CargoValue { get; set; }
        [Networked] public int DeliveryCount { get; set; }

        [Networked] public NetworkBool IsDelivering { get; set; }
        [Networked] private TickTimer ReturnTimer { get; set; }

        private TickTimer scanTimer;

        private readonly Collider[] cargoHits = new Collider[256];
        private readonly HashSet<CarryableItem> loadedItems = new();
        private readonly HashSet<CarryableItem> heldItems = new();

        // 네트워크 초기화
        public override void Spawned()
        {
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

                // 콜라이더 중심이 실제 적재 구역 내부인지 확인
                Vector3 localCenter = cargoZone.transform.InverseTransformPoint(hit.bounds.center);
                localCenter -= cargoZone.center;

                Vector3 halfSize = cargoZone.size * 0.5f;

                if (Mathf.Abs(localCenter.x) > halfSize.x ||
                    Mathf.Abs(localCenter.y) > halfSize.y ||
                    Mathf.Abs(localCenter.z) > halfSize.z)
                    continue;

                // 동일한 이삿짐 중복 계산 방지
                if (!loadedItems.Add(item)) continue;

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

            // 출발 직전 적재 상태 검사
            if (!ScanCargo()) return false;

            if (CargoCount == 0)
            {
                print("트럭에 적재된 이삿짐이 없습니다.");
                return false;
            }

            // 배송 정보 저장
            int deliveredCount = CargoCount;
            int earnedMoney = CargoValue;
            int previousMoney = TeamMoney;

            // 중복 배송 방지
            IsDelivering = true;

            // 팀 공용 수익 누적
            TeamMoney = previousMoney + earnedMoney;
            DeliveryCount++;

            print($"기존 수익 : {previousMoney:N0}원");
            print($"배송 수익 : {earnedMoney:N0}원");
            print($"누적 수익 : {TeamMoney:N0}원");

            // 배송 복귀 시간 설정
            ReturnTimer = TickTimer.CreateFromSeconds(Runner, Mathf.Max(0.1f, returnSeconds));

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

                    truckStatusText.text = $"배송 중 ({Mathf.CeilToInt(remaining)}초)";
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

        // 트럭 외형 표시 및 숨기기
        private void UpdateVisual()
        {
            if (truckVisual != null)
                truckVisual.SetActive(!IsDelivering);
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
            bool showUI = isNearby && !EmoteMenu.IsOpen;

            // 트럭 정보 및 상호작용 UI 표시
            dispatchPromptPanel.SetActive(showUI);

            if (truckPanel != null)
                truckPanel.SetActive(showUI);

            if (!showUI) return;

            // 배송 상태 확인
            if (IsDelivering)
            {
                float remaining = ReturnTimer.RemainingTime(Runner) ?? 0f;
                dispatchPromptText.text = $"트럭 배송 중 ({Mathf.CeilToInt(remaining)}초)";
            }
            else if (CargoCount == 0)
            {
                dispatchPromptText.text = "적재된 이삿짐이 없습니다";
            }
            else
            {
                dispatchPromptText.text = "[F] 트럭 보내기";
            }
        }
    }
}