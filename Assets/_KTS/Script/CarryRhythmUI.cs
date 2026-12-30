using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KTS
{
    // 씬의 활성 Canvas에 연결 (RhythmPanel 자체에는 붙이지 않음)
    public class CarryRhythmUI : MonoBehaviour
    {
        [Header("Rhythm UI")]
        [SerializeField] private GameObject rhythmPanel;
        [SerializeField] private Slider timingSlider;
        [SerializeField] private RectTransform successZone;
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text beatText;
        [SerializeField] private TMP_Text myStatusText;
        [SerializeField] private TMP_Text partnerStatusText;
        [SerializeField] private TMP_Text keyText;
        [SerializeField, Min(0f)] private float resultSeconds = 1.2f;

        private PlayerInteraction localPlayer;
        private CarryableItem lastItem;
        private bool wasActive;
        private bool wasRepeatRhythm;
        private float nextSearchTime;
        private float resultUntil;

        private Image zoneImage;
        private Color zoneDefault;
        private void Awake()
        {
            if (successZone && successZone.TryGetComponent(out zoneImage)) zoneDefault=zoneImage.color;
            if (timingSlider != null)
            {
                timingSlider.minValue = 0f;
                timingSlider.maxValue = 1f;
                timingSlider.wholeNumbers = false;
                timingSlider.interactable = false;
                timingSlider.SetValueWithoutNotify(0f);
            }
            if (rhythmPanel != null) rhythmPanel.SetActive(false);
        }

        private void LateUpdate()
        {
            if (rhythmPanel == null) return;
            FindLocalPlayer();
            CarryableItem item = localPlayer != null ? localPlayer.HeldCarryable : null;
            bool active = IsValidItem(item) && item.IsRhythmActive;
            if (active)
            {
                lastItem = item;
                wasActive = true;
                wasRepeatRhythm = item.IsRepeatRhythm;
                resultUntil = 0f;
                ShowRhythm(item);
                return;
            }

            // HeldItem이 실패로 해제되어도 직전 이삿짐에서 판정 결과 읽기
            if (wasActive)
            {
                wasActive = false;
                bool success = IsValidItem(lastItem) && lastItem.RhythmResult == 1;
                ShowResult(success, wasRepeatRhythm);
                resultUntil = Time.unscaledTime + resultSeconds;
                lastItem = null;
            }
            if (Time.unscaledTime >= resultUntil && rhythmPanel.activeSelf) rhythmPanel.SetActive(false);
        }

        private void FindLocalPlayer()
        {
            if (localPlayer != null && localPlayer.Object != null && localPlayer.Object.IsValid && localPlayer.HasInputAuthority) return;
            localPlayer = null;
            if (Time.unscaledTime < nextSearchTime) return;
            nextSearchTime = Time.unscaledTime + 0.25f;

            foreach (PlayerInteraction player in FindObjectsByType<PlayerInteraction>(FindObjectsSortMode.None))
            {
                if (player.Object == null || !player.Object.IsValid || !player.HasInputAuthority) continue;
                // 에디터에서 여러 피어를 한 프로세스에 실행하는 경우 같은 씬을 우선
                if (localPlayer == null || player.gameObject.scene == gameObject.scene) localPlayer = player;
                if (player.gameObject.scene == gameObject.scene) break;
            }
        }

        private static bool IsValidItem(CarryableItem item)
        {
            return item != null && item.Object != null && item.Object.IsValid;
        }

        private void ShowRhythm(CarryableItem item)
        {
            if (zoneImage)
            {
                Color color=GameOptionManager.SuccessColor(zoneDefault);
                color.a=zoneDefault.a;
                zoneImage.color=color;
            }
            if (!rhythmPanel.activeSelf) rhythmPanel.SetActive(true);
            float halfRange = Mathf.Max(0.01f, item.RhythmInterval);
            float timeToBeat = item.RhythmTimeToBeat;
            float marker = Mathf.Clamp01(0.5f - timeToBeat / (2f * halfRange));
            float halfZone = Mathf.Clamp01(item.RhythmWindow / (2f * halfRange));

            if (timingSlider != null) timingSlider.SetValueWithoutNotify(marker);
            // SuccessZone은 Slider의 Handle Slide Area 안에 위치시킴
            if (successZone != null)
            {
                successZone.anchorMin = new Vector2(0.5f - halfZone, 0f);
                successZone.anchorMax = new Vector2(0.5f + halfZone, 1f);
                successZone.offsetMin = Vector2.zero;
                successZone.offsetMax = Vector2.zero;
            }

            bool first = localPlayer.Object == item.Carrier;
            bool myHit = first ? (bool)item.RhythmFirstHit : (bool)item.RhythmSecondHit;
            bool partnerHit = first ? (bool)item.RhythmSecondHit : (bool)item.RhythmFirstHit;
            bool ready = timeToBeat > halfRange;
            bool inWindow = Mathf.Abs(timeToBeat) <= item.RhythmWindow;
            if (titleText != null)
                titleText.text = item.IsRepeatRhythm ? (ready ? "주의! 이삿짐을 놓치지 마세요!" : "힘을 유지하세요!") : (ready ? "잠시 후 시작!" : "팀원과 호흡을 맞춰주세요!");
            if (beatText != null) beatText.text = $"{Mathf.Min(item.RhythmBeatIndex + 1, CarryableItem.RhythmBeatCount)} / {CarryableItem.RhythmBeatCount}";
            SetStatus(myStatusText, "나", myHit);
            SetStatus(partnerStatusText, "팀원", partnerHit);
            if (keyText != null)
            {
                keyText.text = myHit ? "팀원 입력 대기 중" : ready ? "준비" : inWindow ? $"[ {GameKeys.Name(Binding.Rhythm)} ] 지금!" : $"[ {GameKeys.Name(Binding.Rhythm)} ] 타이밍에 맞춰 누르기";
                keyText.color = inWindow && !myHit ? GameOptionManager.Signal(0) : Color.white;
            }
        }

        private static void SetStatus(TMP_Text text, string label, bool hit)
        {
            if (text == null) return;
            text.text = hit ? $"{label} : 성공" : $"{label} : 대기";
            text.color = hit ? GameOptionManager.Signal(0) : Color.white;
        }

        private void ShowResult(bool success, bool repeat)
        {
            if (titleText != null) titleText.text = success ? (repeat ? "운반 유지 성공!" : "협동 운반 성공!") : (repeat ? "운반 유지 실패!" : "협동 운반 실패!");
            if (beatText != null) beatText.text = success ? "3 / 3" : "다시 시도하세요";
            if (myStatusText != null) myStatusText.text = "";
            if (partnerStatusText != null) partnerStatusText.text = "";
            if (keyText != null)
            {
                keyText.text = success ? "함께 이동하세요" : "이삿짐을 놓쳤습니다";
                keyText.color = success ? GameOptionManager.Signal(0) : GameOptionManager.Signal(2);
            }
            if (timingSlider != null) timingSlider.SetValueWithoutNotify(success ? 0.5f : 0f);
        }
    }
}
