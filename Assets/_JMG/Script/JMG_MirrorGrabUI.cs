
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class JMG_MirrorGrabUI : MonoBehaviour
{
    [Header("UI References")]
    [SerializeField] private TMP_Text warningText;
    [SerializeField] private TMP_Text timerText;

    [SerializeField] private Image timerBar;
    [SerializeField] private Image escapeProgressBar;

    private RectTransform timerRect;
    private RectTransform escapeRect;

    private float timerMaxWidth;
    private float escapeMaxWidth;

    private void Awake()
    {
        timerRect = timerBar != null
            ? timerBar.GetComponent<RectTransform>()
            : null;

        escapeRect = escapeProgressBar != null
            ? escapeProgressBar.GetComponent<RectTransform>()
            : null;

        if (timerRect != null)
            timerMaxWidth = timerRect.rect.width;

        if (escapeRect != null)
            escapeMaxWidth = escapeRect.rect.width;
    }

    private void Start()
    {
        Hide();
    }

    public void Show()
    {
        gameObject.SetActive(true);
    }

    public void Hide()
    {
        gameObject.SetActive(false);
    }

    public void UpdateUI(
        float remainingTime,
        float totalTime,
        float escapeProgress)
    {
        remainingTime = Mathf.Clamp(remainingTime, 0f, totalTime);

        if (warningText != null)
            warningText.text = "YOU ARE BEING GRABBED";

        // 초.소수점 두 자리 표시
        if (timerText != null)
            timerText.text = remainingTime.ToString("00.00");

        float timerRatio = totalTime > 0f
            ? remainingTime / totalTime
            : 0f;

        float escapeRatio =
            Mathf.Clamp01(escapeProgress / 100f);

        if (timerRect != null)
        {
            timerRect.SetSizeWithCurrentAnchors(
                RectTransform.Axis.Horizontal,
                timerMaxWidth * timerRatio
            );
        }

        if (escapeRect != null)
        {
            escapeRect.SetSizeWithCurrentAnchors(
                RectTransform.Axis.Horizontal,
                escapeMaxWidth * escapeRatio
            );
        }
    }
}
