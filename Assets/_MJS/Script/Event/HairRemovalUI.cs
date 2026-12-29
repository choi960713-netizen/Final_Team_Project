using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MJS
{
    // 머리카락 제거 미니게임 HUD
    //
    // 주의: 이 컴포넌트는 "항상 켜져 있는" 오브젝트(예: HUD 캔버스의 빈 자식 HairUIRoot)에 붙인다.
    //       미니게임 UI(panel)와 귀신 얼굴(jumpScareRoot)은 이 오브젝트의 자식으로 두고 아래 칸에 연결한다.
    //       (스스로를 끄는 오브젝트에 붙이면 FindFirstObjectByType으로 찾지 못하고, 귀신 얼굴 코루틴도 멈춘다)
    public class HairRemovalUI : MonoBehaviour
    {
        [Header("게이지 UI")]
        [SerializeField] private GameObject panel;                 // 게이지 패널 전체 (평소 꺼둠)
        [SerializeField] private Image progressFill;               // Image Type = Filled, Fill Method = Horizontal
        [SerializeField] private TMP_Text promptText;              // "A / D 를 번갈아 연타!"
        [SerializeField] private TMP_Text timerText;               // 남은 시간

        [Header("실패 연출 (귀신 얼굴)")]
        [SerializeField] private GameObject jumpScareRoot;         // 화면 전체를 덮는 Image (귀신 얼굴 스프라이트). 평소 꺼둠
        [SerializeField, Min(0.1f)] private float jumpScareSeconds = 0.8f;
        [SerializeField] private AudioSource audioSource;          // (선택) 2D AudioSource
        [SerializeField] private AudioClip jumpScareClip;          // (선택) 비명/충격음

        private Coroutine jumpScareCo;

        private void Awake()
        {
            if (panel != null) panel.SetActive(false);
            if (jumpScareRoot != null) jumpScareRoot.SetActive(false);

            if (promptText != null)
                promptText.text = "A / D 를 번갈아 연타!";
        }

        public void Show()
        {
            if (panel != null && !panel.activeSelf)
                panel.SetActive(true);
        }

        public void Hide()
        {
            if (panel != null && panel.activeSelf)
                panel.SetActive(false);
        }

        // progress01: 0~1, timeRemaining: 남은 시간(초), timeLimit: 전체 제한 시간(초)
        public void UpdateUI(float progress01, float timeRemaining, float timeLimit)
        {
            if (progressFill != null)
                progressFill.fillAmount = Mathf.Clamp01(progress01);

            if (timerText != null)
                timerText.text = Mathf.Max(0f, timeRemaining).ToString("0.0");
        }

        public void ShowJumpScare()
        {
            if (jumpScareRoot == null) return;

            if (jumpScareCo != null)
                StopCoroutine(jumpScareCo);

            jumpScareCo = StartCoroutine(JumpScareRoutine());
        }

        private IEnumerator JumpScareRoutine()
        {
            jumpScareRoot.SetActive(true);

            if (audioSource != null && jumpScareClip != null)
                audioSource.PlayOneShot(jumpScareClip);

            // 갑자기 나타났다가 짧게 떨리며 사라진다
            RectTransform rect = jumpScareRoot.transform as RectTransform;
            Vector2 basePos = rect != null ? rect.anchoredPosition : Vector2.zero;

            float t = 0f;
            while (t < jumpScareSeconds)
            {
                t += Time.unscaledDeltaTime;
                if (rect != null)
                    rect.anchoredPosition = basePos + Random.insideUnitCircle * 12f;
                yield return null;
            }

            if (rect != null) rect.anchoredPosition = basePos;
            jumpScareRoot.SetActive(false);
            jumpScareCo = null;
        }
    }
}