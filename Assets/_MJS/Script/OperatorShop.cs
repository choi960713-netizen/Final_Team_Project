using System.Collections.Generic;
using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using KTS;

namespace MJS
{
    // 기획이 인스펙터에서 항목을 추가/수정하는 단위
    [System.Serializable]
    public class ShopItem
    {
        public string itemName = "고기";
        public ItemId itemId = ItemId.Meat;   // 핫바에 들어갈 아이템 종류
        [Min(0)] public int price = 100;

        [Header("Stock (입고될 때마다 min ~ max 중 랜덤)")]
        [Min(0)] public int minStock = 3;
        [Min(0)] public int maxStock = 6;

        [Tooltip("판자 위에 미리 배치해 둔 3D 오브젝트들. 개수는 maxStock 이상이어야 한다. " +
                 "재고 수만큼만 앞에서부터 보이고 나머지는 꺼진다. 각 오브젝트에 Collider가 있어야 조준된다.")]
        public GameObject[] displayObjects;
    }

    // 상점은 "조준/클릭을 감지하는 로컬 부분"과 "재고/구매를 처리하는 호스트 부분"으로 나뉜다.
    //   로컬(내 화면) : 무엇을 보고 있는지, 클릭했는지 확인하고 호스트에 "n번 주세요"라고 요청
    //   호스트        : 재고를 굴리고(입고), 요청이 정당한지 검사해서 핫바에 넣고 재고/돈을 깎음
    //   전원(Render)  : 복제된 재고 수만큼 3D 오브젝트를 켜고 끄고, 남은 시간 표시
    public class OperatorShop : NetworkBehaviour
    {
        // [Networked] 배열 크기 상한. 항목(items)은 이 개수를 넘길 수 없다.
        private const int MaxItems = 8;

        [Header("Shop Items")]
        [SerializeField] private ShopItem[] items;

        [Header("Restock")]
        [SerializeField, Min(1f)] private float restockSeconds = 600f;   // 입고 주기(초). 600 = 10분. 테스트할 땐 15 정도로

        [Header("Aim")]
        [SerializeField] private float aimDistance = 3f;     // 조준해서 오브젝트를 인식하는 최대 거리
        [SerializeField] private LayerMask shopMask;         // 판매 오브젝트(콜라이더) 전용 레이어

        [Header("Purchase")]
        [SerializeField] private float purchaseDistance = 4f; // 호스트가 구매를 허용하는 상점-플레이어 거리
        [SerializeField] private TruckDelivery truck;         // TeamMoney 참조 (팀 공용 돈)

        [Header("UI (모두 없어도 동작)")]
        [SerializeField] private TMP_Text infoText;           // 조준 중인 상품의 이름/가격/재고
        [SerializeField] private TMP_Text restockText;        // "다음 입고 09:32"
        [SerializeField] private TMP_Text feedbackText;       // "돈이 부족합니다" 같은 안내 문구
        [SerializeField, Min(0f)] private float feedbackSeconds = 1.5f;

        // 항목별 현재 재고. 호스트만 바꾸고, 모든 피어가 읽는다.
        // Fusion 2의 NetworkArray 선언 형태. 컴파일 에러가 나면 메시지를 알려주세요.
        [Networked, Capacity(MaxItems)] private NetworkArray<int> Stocks => default;

        // 다음 입고까지 남은 시간. 호스트가 만들고 모두가 읽는다.
        [Networked] private TickTimer RestockTimer { get; set; }

        // 콜라이더 → 항목 번호. 레이가 맞은 콜라이더가 몇 번 상품인지 바로 찾기 위한 표.
        private readonly Dictionary<Collider, int> colliderToIndex = new Dictionary<Collider, int>();

        private float feedbackTimer;

        // 씬이 로드될 때 한 번: 표를 만든다. (디스플레이 오브젝트가 꺼져 있어도 GetComponentsInChildren(true)로 찾는다)
        private void Awake()
        {
            BuildColliderMap();
        }

        private void BuildColliderMap()
        {
            colliderToIndex.Clear();
            if (items == null) return;

            for (int i = 0; i < items.Length; i++)
            {
                if (items[i] == null || items[i].displayObjects == null) continue;

                foreach (GameObject obj in items[i].displayObjects)
                {
                    if (obj == null) continue;

                    foreach (Collider col in obj.GetComponentsInChildren<Collider>(true))
                        colliderToIndex[col] = i;
                }
            }
        }

        // =====================================================================
        // [호스트] 시작할 때 처음 재고를 굴리고 타이머를 시작한다.
        // =====================================================================
        public override void Spawned()
        {
            if (items != null && items.Length > MaxItems)
                Debug.LogError($"[Shop] 항목은 최대 {MaxItems}개까지 지원합니다.", this);

            if (!HasStateAuthority) return;

            RollAllStock();
            RestockTimer = TickTimer.CreateFromSeconds(Runner, restockSeconds);
        }

        // =====================================================================
        // [호스트] 틱마다: 입고 시간이 되면 재고를 다시 굴린다.
        // =====================================================================
        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority) return;

            if (RestockTimer.Expired(Runner))
            {
                RollAllStock();
                RestockTimer = TickTimer.CreateFromSeconds(Runner, restockSeconds);
            }
        }

        // 모든 항목의 재고를 min ~ max 사이 랜덤으로 다시 정한다. (남은 재고는 새 값으로 교체됨)
        private void RollAllStock()
        {
            if (items == null) return;

            int count = Mathf.Min(items.Length, MaxItems);

            for (int i = 0; i < count; i++)
            {
                ShopItem item = items[i];
                if (item == null) continue;

                int min = Mathf.Min(item.minStock, item.maxStock);
                int max = Mathf.Max(item.minStock, item.maxStock);

                // Random.Range(int, int)는 끝값을 포함하지 않으므로 +1
                int stock = UnityEngine.Random.Range(min, max + 1);

                // 판자에 올려둔 3D 오브젝트 수보다 많으면 눈에 안 보이므로 상한을 둔다.
                int shelfCapacity = item.displayObjects != null ? item.displayObjects.Length : 0;
                stock = Mathf.Min(stock, shelfCapacity);

                Stocks.Set(i, stock);
                Debug.Log($"[Shop] 입고: {item.itemName} x{stock}");
            }
        }

        // =====================================================================
        // [전원] 화면 갱신: 재고 수만큼 3D 오브젝트를 켜고, 남은 시간 표시
        // 재고는 [Networked]라서 늦게 접속한 클라이언트도 같은 모습을 본다.
        // =====================================================================
        public override void Render()
        {
            UpdateDisplay();
            UpdateRestockText();
        }

        private void UpdateDisplay()
        {
            if (items == null) return;

            int count = Mathf.Min(items.Length, MaxItems);

            for (int i = 0; i < count; i++)
            {
                ShopItem item = items[i];
                if (item == null || item.displayObjects == null) continue;

                int stock = Stocks[i];

                for (int j = 0; j < item.displayObjects.Length; j++)
                {
                    GameObject obj = item.displayObjects[j];
                    if (obj == null) continue;

                    // j번째 오브젝트는 재고가 j보다 클 때만 보인다. (바뀔 때만 SetActive)
                    bool shouldShow = j < stock;
                    if (obj.activeSelf != shouldShow)
                        obj.SetActive(shouldShow);
                }
            }
        }

        private void UpdateRestockText()
        {
            if (restockText == null) return;

            float? remain = RestockTimer.RemainingTime(Runner);
            if (!remain.HasValue) return;

            int sec = Mathf.CeilToInt(remain.Value);
            restockText.text = $"다음 입고 {sec / 60:00}:{sec % 60:00}";
        }

        // =====================================================================
        // [로컬] 매 프레임: 조준/클릭 감지
        // =====================================================================
        private void Update()
        {
            if (Object == null || !Object.IsValid) return;

            UpdateFeedbackTimer();

            // 1) 지금 어느 상품을 보고 있는지 구한다. (-1이면 없음)
            int aimedIndex = GetAimedIndex();

            // 2) 조준 중인 상품 정보 표시
            UpdateInfoText(aimedIndex);

            if (aimedIndex < 0) return;

            // 3) 왼쪽 클릭이 "이번 프레임에 눌렸는지" 확인한다.
            if (Mouse.current == null || !Mouse.current.leftButton.wasPressedThisFrame) return;

            ShopItem item = items[aimedIndex];

            // 4) 로컬 사전 검사 (빠른 피드백용. 진짜 검사는 호스트가 다시 한다.)
            if (Stocks[aimedIndex] <= 0)
            {
                ShowFeedback("품절입니다");
                return;
            }

            if (truck != null && truck.TeamMoney < item.price)
            {
                ShowFeedback("돈이 부족합니다");
                return;
            }

            // 5) 호스트에 구매 요청. 항목 번호만 보낸다.
            RPC_RequestPurchase(aimedIndex);
        }

        // 화면 정중앙에서 레이를 쏴서, 맞은 3D 오브젝트가 몇 번 상품인지 반환한다.
        // 꺼진(재고 없는) 오브젝트의 콜라이더는 레이에 안 맞으므로 품절 상품은 자동으로 조준되지 않는다.
        private int GetAimedIndex()
        {
            if (!Application.isFocused || Cursor.lockState != CursorLockMode.Locked) return -1;
            if (EmoteMenu.IsOpen || CharacterCabinet.IsOpen || GameOptionManager.IsOpen) return -1;

            Camera cam = Camera.main;
            if (cam == null || items == null) return -1;

            if (!gameObject.scene.GetPhysicsScene().Raycast(
                    cam.transform.position, cam.transform.forward, out RaycastHit hit,
                    aimDistance, shopMask, QueryTriggerInteraction.Collide))
                return -1;

            return colliderToIndex.TryGetValue(hit.collider, out int index) ? index : -1;
        }

        // 조준 중인 상품의 이름/가격/재고를 보여준다. 아무것도 안 보면 숨긴다.
        private void UpdateInfoText(int index)
        {
            if (infoText == null) return;

            bool show = index >= 0;

            if (infoText.gameObject.activeSelf != show)
                infoText.gameObject.SetActive(show);

            if (!show) return;

            ShopItem item = items[index];
            infoText.text = $"{item.itemName}\n{item.price:N0}원  (재고 {Stocks[index]})";
        }

        private void ShowFeedback(string message)
        {
            if (feedbackText != null)
            {
                feedbackText.text = message;
                feedbackText.gameObject.SetActive(true);
            }

            feedbackTimer = feedbackSeconds;
        }

        private void UpdateFeedbackTimer()
        {
            if (feedbackTimer <= 0f) return;

            feedbackTimer -= Time.deltaTime;

            if (feedbackTimer <= 0f && feedbackText != null)
                feedbackText.gameObject.SetActive(false);
        }

        // =====================================================================
        // [RPC] 클라이언트 → 호스트 구매 요청
        // =====================================================================
        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_RequestPurchase(int index, RpcInfo info = default)
        {
            if (!HasStateAuthority) return;

            // info.Source = 요청을 보낸 플레이어
            TryPurchase(info.Source, index);
        }

        // =====================================================================
        // [호스트] 구매 검증과 적용
        // 순서: 요청 검증 → 재고/돈 확인 → 핫바에 넣기 → 성공했을 때만 재고와 돈 차감.
        // 검증 중 하나라도 실패하면 return해서 재고도 돈도 변하지 않는다.
        // =====================================================================
        private void TryPurchase(PlayerRef buyer, int index)
        {
            // 1) 항목 번호가 유효한지
            if (items == null || index < 0 || index >= items.Length || index >= MaxItems || items[index] == null)
                return;

            ShopItem item = items[index];

            // 2) 재고 확인 (두 명이 동시에 마지막 1개를 눌러도 호스트가 순서대로 처리하므로 안전)
            if (Stocks[index] <= 0)
            {
                Debug.Log("[Shop] 거부: 품절");
                return;
            }

            // 3) 요청한 플레이어의 오브젝트
            if (!Runner.TryGetPlayerObject(buyer, out NetworkObject playerObject) || playerObject == null)
                return;

            // 4) 거리 검사
            if (Vector3.Distance(playerObject.transform.position, transform.position) > purchaseDistance)
                return;

            // 5) 돈 확인
            if (truck == null || !truck.HasStateAuthority) return;
            if (truck.TeamMoney < item.price) return;

            // 6) 아이템을 받을 플레이어의 핫바
            PlayerHotbar hotbar = playerObject.GetComponent<PlayerHotbar>();
            if (hotbar == null) return;

            // 7) 핫바에 넣기. 가득 차서 실패하면 재고도 돈도 그대로 둔다.
            if (!hotbar.TryAdd(item.itemId))
            {
                Debug.Log("[Shop] 거부: 핫바가 가득 참");
                return;
            }

            // 8) 성공했을 때만 재고와 돈 차감
            Stocks.Set(index, Stocks[index] - 1);
            truck.TeamMoney -= item.price;

            print($"구매 성공 : {item.itemName} / 남은 재고 : {Stocks[index]} / 남은 돈 : {truck.TeamMoney:N0}원");
        }
    }
}