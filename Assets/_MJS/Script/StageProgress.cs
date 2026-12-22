using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using KTS;

namespace MJS
{
    // 배송으로 번 누적 수익에 따라 진행도를 보여주고, 목표 달성 시 퇴근 버튼을 활성화한다.
    // 역할 분담:
    //   판정(클리어 여부)   : 호스트만 결정 → [Networked] StageCleared로 모두에게 복제
    //   표시(바, 숫자, UI)  : 모든 피어가 Render에서 복제된 값을 읽어서 각자 화면에 그림
    // 이 스크립트가 붙은 오브젝트에는 NetworkObject가 있어야 FixedUpdateNetwork가 돈다.
    public class StageProgress : NetworkBehaviour
    {
        [Header("Source")]
        [SerializeField] private TruckDelivery truck;       // TotalEarned를 읽을 트럭

        [Header("Goal")]
        [SerializeField, Min(1)] private int goalMoney = 10000;   // 이 금액에 도달하면 퇴근 버튼 활성화

        [Header("Progress UI (Cube_3 자식 캔버스)")]
        [SerializeField] private Image fillImage;           // Image Type = Filled 로 설정할 것
        [SerializeField] private RectTransform fillRect;    // Fill의 RectTransform
        [SerializeField] private RectTransform boxHandle;   // 게이지 끝을 따라다니는 박스
        [SerializeField] private TMP_Text progressText;     // "3,500 / 10,000" 같은 표시 (없어도 동작)

        [Header("Clear UI")]
        [SerializeField] private GameObject clearPanel;     // 실제 클리어 화면 (GameClearCanvas)
        [SerializeField] private GameObject finishButton;       // 목표 달성 후 표시되는 퇴근 버튼

        // 호스트가 한 번만 true로 바꾼다. [Networked]라서 나중에 접속한 클라이언트도 같은 값을 본다.
        [Networked] public NetworkBool StageCleared { get; private set; }

        private bool clearRequested; // 호스트에서 다음 네트워크 틱에 처리할 요청

        // 목표 달성 자체로는 클리어하지 않는다.
        // 버튼의 On Click()에 연결할 함수. 싱글/멀티 공통.
        public void RequestStageClear()
        {
            if (Object == null || !Object.IsValid || StageCleared)
                return;

            if (truck == null || truck.TotalEarned < goalMoney)
                return;

            if (HasStateAuthority)
                clearRequested = true;
            else
                RPC_RequestStageClear();
        }

        // 클라이언트의 버튼 입력을 상태 권한(호스트)에게 전달한다.
        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void RPC_RequestStageClear()
        {
            if (HasStateAuthority)
                clearRequested = true;
        }

        // 기존과 동일하게 호스트의 네트워크 틱에서만 클리어 상태를 확정한다.
        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority || !clearRequested)
                return;

            clearRequested = false;
            if (StageCleared || truck == null || truck.TotalEarned < goalMoney)
                return;

            StageCleared = true;
            Debug.Log($"[Stage] 퇴근 요청 승인! 누적 수익 {truck.TotalEarned:N0} / 목표 {goalMoney:N0}");
        }

        public override void Spawned()
        {
            clearRequested = false;
            if (finishButton != null)
            {
                finishButton.gameObject.SetActive(false);
            }

            if (clearPanel != null && clearPanel.activeSelf != StageCleared)
                clearPanel.SetActive(StageCleared);
        }

        private void UpdateClearUI()
        {
            bool canFinish = truck != null && truck.TotalEarned >= goalMoney && !StageCleared;

            if (finishButton != null)
            {
                if (finishButton.gameObject.activeSelf != canFinish)
                    finishButton.gameObject.SetActive(canFinish);
            }

            // 실제 클리어가 확정되었을 때 모든 피어에서 결과 화면 표시
            if (clearPanel != null && clearPanel.activeSelf != StageCleared)
                clearPanel.SetActive(StageCleared);
        }

        // =====================================================================
        // [전원] 화면 갱신. 모든 피어가 복제된 값(TotalEarned, StageCleared)을 읽어서 그린다.
        // =====================================================================
        public override void Render()
        {
            UpdateClearUI();
            if (truck == null) return;

            // 목표를 넘겨도 바가 UI 밖으로 나가지 않게 0~1로 제한한다.
            float ratio = Mathf.Clamp01(truck.TotalEarned / (float)goalMoney);

            if (fillImage != null)
                fillImage.fillAmount = ratio;
            // 박스를 게이지가 찬 끝 위치로 옮긴다.
            // fillAmount는 이미지 크기를 줄이지 않고 "그려지는 부분"만 자르므로,
            // 전체 너비 × 비율 = 채워진 끝의 x 좌표가 된다.
            if (fillRect != null && boxHandle != null)
            {
                Vector2 pos = boxHandle.anchoredPosition;
                pos.x = fillRect.rect.width * ratio;
                boxHandle.anchoredPosition = pos;
            }

            if (progressText != null)
            {
                int shown = Mathf.Min(truck.TotalEarned, goalMoney);   // 목표 초과분은 목표값으로 표시
                progressText.text = $"{shown:N0} / {goalMoney:N0}";
            }
        }
    }
}