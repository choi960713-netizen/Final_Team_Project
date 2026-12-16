using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using KTS;

namespace MJS
{
    // 배송으로 번 "누적 수익"에 비례해 진행도를 보여주고, 가득 차면 스테이지 클리어 처리한다.
    // 역할 분담:
    //   판정(클리어 여부)   : 호스트만 결정 → [Networked] StageCleared로 모두에게 복제
    //   표시(바, 숫자, UI)  : 모든 피어가 Render에서 복제된 값을 읽어서 각자 화면에 그림
    // 이 스크립트가 붙은 오브젝트에는 NetworkObject가 있어야 FixedUpdateNetwork가 돈다.
    public class StageProgress : NetworkBehaviour
    {
        [Header("Source")]
        [SerializeField] private TruckDelivery truck;       // TotalEarned를 읽을 트럭

        [Header("Goal")]
        [SerializeField, Min(1)] private int goalMoney = 10000;   // 이 금액에 도달하면 클리어

        [Header("Progress UI (Cube_3 자식 캔버스)")]
        [SerializeField] private Image fillImage;           // Image Type = Filled 로 설정할 것
        [SerializeField] private RectTransform fillRect;    // Fill의 RectTransform
        [SerializeField] private RectTransform boxHandle;   // 게이지 끝을 따라다니는 박스
        [SerializeField] private TMP_Text progressText;     // "3,500 / 10,000" 같은 표시 (없어도 동작)

        [Header("Clear UI")]
        [SerializeField] private GameObject clearPanel;     // 평소엔 꺼둔 "STAGE CLEAR" 패널

        // 호스트가 한 번만 true로 바꾼다. [Networked]라서 나중에 접속한 클라이언트도 같은 값을 본다.
        [Networked] public NetworkBool StageCleared { get; private set; }

        // =====================================================================
        // [호스트] 클리어 판정. 틱마다 한 번씩 검사한다.
        // =====================================================================
        public override void FixedUpdateNetwork()
        {
            // 판정은 호스트만, 이미 클리어했다면 다시 할 필요 없음 → 클리어 이벤트가 두 번 일어나지 않는다.
            if (!HasStateAuthority || StageCleared) return;

            if (truck == null) return;

            // TotalEarned는 쓰면 줄어드는 TeamMoney와 달리 누적만 되므로 진행도가 뒤로 가지 않는다.
            if (truck.TotalEarned >= goalMoney)
            {
                StageCleared = true;
                Debug.Log($"[Stage] 스테이지 클리어! 누적 수익 {truck.TotalEarned:N0} / 목표 {goalMoney:N0}");
            }
        }

        // =====================================================================
        // [전원] 화면 갱신. 모든 피어가 복제된 값(TotalEarned, StageCleared)을 읽어서 그린다.
        // =====================================================================
        public override void Render()
        {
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

            // 클리어 UI는 값에 맞춰 켜고 끈다. (모든 피어에서 같은 결과)
            if (clearPanel != null && clearPanel.activeSelf != StageCleared)
                clearPanel.SetActive(StageCleared);
        }
    }
}