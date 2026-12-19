using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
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
        public Collider buttonCollider;       // 조준 판정용 (캔버스 버튼 위의 얇은 콜라이더)
        public Image buttonImage;             // 하이라이트용 (없어도 동작)
    }

    // 상점은 "클릭을 감지하는 로컬 부분"과 "구매를 처리하는 호스트 부분"으로 나뉜다.
    //   로컬(내 화면) : 어디를 보고 있는지, 클릭했는지 확인하고 호스트에 "n번 주세요"라고 요청
    //   호스트        : 요청이 정당한지 검사하고, 구매자의 핫바에 아이템을 넣고 돈을 깎음
    // 호스트가 최종 결정을 하는 이유: 클라이언트가 값을 마음대로 바꾸면 치트가 되기 때문.
    public class OperatorShop : NetworkBehaviour
    {
        [Header("Shop Items")]
        [SerializeField] private ShopItem[] items;

        [Header("Finish Stage")]
        [SerializeField] private StageProgress stageProgress;
        [SerializeField] private Collider finishButtonCollider;
        [SerializeField] private Image finishButtonImage;
        private const int FinishButtonIndex = -2;

        [Header("Aim")]
        [SerializeField] private float aimDistance = 3f;     // 조준해서 버튼을 인식하는 최대 거리
        [SerializeField] private LayerMask shopMask;         // 버튼 콜라이더 전용 레이어

        [Header("Purchase")]
        [SerializeField] private float purchaseDistance = 4f; // 호스트가 구매를 허용하는 상점-플레이어 거리 (aimDistance보다 여유 있게)
        [SerializeField] private TruckDelivery truck;         // TeamMoney 참조 (팀 공용 돈)

        [Header("Hover Highlight")]
        [SerializeField] private Color normalColor = Color.white;
        [SerializeField] private Color hoverColor = Color.yellow;

        [Header("Feedback")]
        [SerializeField] private TMP_Text feedbackText;       // "돈이 부족합니다" 같은 안내 문구 (없어도 동작)
        [SerializeField, Min(0f)] private float feedbackSeconds = 1.5f;

        private int hoveredIndex = -1;   // 지금 조준 중인 항목 번호 (-1이면 아무것도 조준 안 함)
        private float feedbackTimer;     // 안내 문구가 남아있는 시간

        // =====================================================================
        // [로컬] 매 프레임: 조준/클릭 감지
        // Update는 "내 컴퓨터에서만 의미 있는" 입력 처리에 쓴다. 모든 피어에서 돌아가지만
        // 각자 자기 화면, 자기 마우스 기준으로만 동작한다.
        // =====================================================================
        private void Update()
        {
            // Fusion 오브젝트가 아직 준비되지 않았으면(스폰 전) 아무것도 하지 않는다.
            if (Object == null || !Object.IsValid) return;

            UpdateFeedbackTimer();

            // 1) 지금 어느 버튼을 보고 있는지 구한다. (-1이면 없음)
            int aimedIndex = GetAimedIndex();

            // 2) 조준 대상이 바뀌었으면 하이라이트를 갱신한다.
            SetHovered(aimedIndex);

            // 3) 아무것도 안 보고 있으면 끝. -2는 퇴근 버튼.
            if (aimedIndex == -1) return;

            // 4) 왼쪽 클릭이 "이번 프레임에 눌렸는지" 확인한다. (누르고 있는 것이 아니라 누른 순간)
            if (Mouse.current == null || !Mouse.current.leftButton.wasPressedThisFrame) return;

            // 퇴근 버튼은 구매가 아닌 스테이지 종료 요청
            if (aimedIndex == FinishButtonIndex)
            {
                if (stageProgress != null)
                    stageProgress.RequestStageClear();
                return;
            }

            ShopItem item = items[aimedIndex];

            // 5) 로컬 사전 검사: 돈이 모자라면 호스트에 보내지 않고 바로 안내만 한다.
            //    TeamMoney는 [Networked]라서 클라이언트도 읽을 수 있다.
            //    (진짜 검사는 호스트가 다시 한다. 여기는 빠른 피드백용이다.)
            if (truck != null && truck.TeamMoney < item.price)
            {
                ShowFeedback("돈이 부족합니다");
                return;
            }

            // 6) 호스트에 구매 요청. 항목 번호만 보낸다. (가격이나 아이템 종류는 호스트가 items에서 직접 읽는다)
            RPC_RequestPurchase(aimedIndex);
        }

        // 화면 정중앙에서 레이를 쏴서, 맞은 버튼이 items의 몇 번째인지 반환한다.
        private int GetAimedIndex()
        {
            // 입력이 막힌 상태(앱 포커스 없음, 커서가 풀림, 메뉴 열림)에서는 조준하지 않는다.
            // PlayerInputHandler와 같은 조건이라 메뉴를 클릭했는데 상점이 같이 눌리는 일을 막는다.
            if (!Application.isFocused || Cursor.lockState != CursorLockMode.Locked) return -1;
            if (EmoteMenu.IsOpen || CharacterCabinet.IsOpen || GameOptionManager.IsOpen) return -1;

            Camera cam = Camera.main;
            if (cam == null) return -1;

            // 카메라 위치에서 정면(화면 정중앙)으로 가는 레이
            Vector3 origin = cam.transform.position;
            Vector3 direction = cam.transform.forward;

            // 이 프로젝트의 다른 코드(PlayerInteraction)처럼 오브젝트가 속한 씬의 물리 씬을 쓴다.
            // QueryTriggerInteraction.Collide: 버튼 콜라이더가 Is Trigger여도 맞도록.
            if (!gameObject.scene.GetPhysicsScene().Raycast(
                    origin, direction, out RaycastHit hit, aimDistance, shopMask, QueryTriggerInteraction.Collide))
                return -1;

            // 퇴근 버튼도 구매 버튼과 동일한 레이 및 거리 제한을 사용한다.
            if (finishButtonCollider != null && hit.collider == finishButtonCollider
                && stageProgress != null && stageProgress.Object != null
                && stageProgress.Object.IsValid && !stageProgress.StageCleared)
                return FinishButtonIndex;

            if (items == null) return -1;

            // 맞은 콜라이더가 items 중 어느 버튼의 것인지 찾는다.
            for (int i = 0; i < items.Length; i++)
            {
                if (items[i] != null && items[i].buttonCollider == hit.collider)
                    return i;
            }

            return -1;
        }

        // 조준 대상이 바뀔 때만 색을 갱신한다. (매 프레임 색을 바꾸지 않으려는 최적화)
        private void SetHovered(int newIndex)
        {
            if (hoveredIndex == newIndex) return;

            // 이전에 조준하던 버튼은 원래 색으로
            if (hoveredIndex == FinishButtonIndex)
            {
                if (finishButtonImage != null)
                    finishButtonImage.color = normalColor;
            }
            else if (items != null && hoveredIndex >= 0 && hoveredIndex < items.Length
                && items[hoveredIndex] != null && items[hoveredIndex].buttonImage != null)
                items[hoveredIndex].buttonImage.color = normalColor;

            hoveredIndex = newIndex;

            // 새로 조준한 버튼은 하이라이트 색으로
            if (hoveredIndex == FinishButtonIndex)
            {
                if (finishButtonImage != null)
                    finishButtonImage.color = hoverColor;
            }
            else if (items != null && hoveredIndex >= 0 && hoveredIndex < items.Length
                && items[hoveredIndex] != null && items[hoveredIndex].buttonImage != null)
                items[hoveredIndex].buttonImage.color = hoverColor;
        }

        // 안내 문구를 표시하고 타이머를 시작한다.
        private void ShowFeedback(string message)
        {
            if (feedbackText != null)
            {
                feedbackText.text = message;
                feedbackText.gameObject.SetActive(true);
            }

            feedbackTimer = feedbackSeconds;
        }

        // 시간이 지나면 안내 문구를 숨긴다.
        private void UpdateFeedbackTimer()
        {
            if (feedbackTimer <= 0f) return;

            feedbackTimer -= Time.deltaTime;

            if (feedbackTimer <= 0f && feedbackText != null)
                feedbackText.gameObject.SetActive(false);
        }

        // =====================================================================
        // [RPC] 클라이언트 → 호스트 구매 요청
        // RPC = "다른 컴퓨터에서 이 함수를 대신 실행해 달라"는 네트워크 호출.
        //   RpcSources.All           : 누구나(어느 플레이어든) 이 요청을 보낼 수 있다
        //   RpcTargets.StateAuthority: 실제 실행은 호스트(상태 권한자)에서만 일어난다
        // RpcInfo info = default : Fusion이 "누가 보냈는지" 같은 정보를 자동으로 채워준다.
        // =====================================================================
        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_RequestPurchase(int index, RpcInfo info = default)
        {
            // 안전장치: 호스트가 아니면 실행하지 않는다.
            if (!HasStateAuthority) return;

            // info.Source = 요청을 보낸 플레이어
            TryPurchase(info.Source, index);
        }

        // =====================================================================
        // [호스트] 구매 검증과 적용
        // 순서: 요청 검증 → 핫바에 넣기 → 성공했을 때만 돈 차감.
        // 검증 중 하나라도 실패하면 return해서 돈이 빠지지 않는다.
        // =====================================================================
        private void TryPurchase(PlayerRef buyer, int index)
        {
            // 1) 항목 번호가 유효한지. (조작된 요청으로 배열 밖 번호가 올 수 있다)
            if (items == null || index < 0 || index >= items.Length || items[index] == null)
                return;

            ShopItem item = items[index];

            // 2) 요청한 플레이어의 오브젝트를 찾는다. (NetworkPlayerSpawner가 SetPlayerObject로 등록해둠)
            if (!Runner.TryGetPlayerObject(buyer, out NetworkObject playerObject) || playerObject == null)
                return;

            // 3) 상점과 거리가 너무 멀면 거부한다. (멀리서 몰래 요청하는 것 방지)
            if (Vector3.Distance(playerObject.transform.position, transform.position) > purchaseDistance)
                return;

            // 4) 돈 확인. TeamMoney는 호스트가 쓰는 값이라 truck이 호스트에서 유효해야 한다.
            if (truck == null || !truck.HasStateAuthority) return;
            if (truck.TeamMoney < item.price) return;

            // 5) 아이템을 받을 플레이어의 핫바
            PlayerHotbar hotbar = playerObject.GetComponent<PlayerHotbar>();
            if (hotbar == null) return;

            // 6) 핫바에 넣기. 가득 차서 실패하면 돈을 빼지 않고 거부한다.
            //    (TryAdd가 성공했을 때만 돈이 빠지도록 순서를 지켜야 한다)
            if (!hotbar.TryAdd(item.itemId))
            {
                Debug.Log("[Shop] 거부: 핫바가 가득 참");
                return;
            }

            // 7) 성공했을 때만 돈 차감
            truck.TeamMoney -= item.price;

            print($"구매 성공 : {item.itemName} / 남은 돈 : {truck.TeamMoney:N0}원");
        }
    }
}