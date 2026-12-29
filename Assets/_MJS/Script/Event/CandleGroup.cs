using UnityEngine;
using UnityEngine.Events;

namespace MJS
{
    /// <summary>
    /// [MJS] 서관 7번: 촛불 구역 관리. 켜진 촛불 수에 따라 구역 분위기 조명/안개를 조절하고,
    /// 전부 꺼지면 호스트가 스토리 이벤트(allOutEventId)를 발생시킨다.
    /// 일반 MonoBehaviour (빈 오브젝트에 부착, 네트워크 오브젝트 불필요).
    /// </summary>
    public class CandleGroup : MonoBehaviour
    {
        [SerializeField] private Candle[] candles;

        [Header("분위기 조명 (켜진 비율에 따라 밝기)")]
        [SerializeField] private Light ambientLight;       // 구역 보조광 (선택)
        [SerializeField] private float ambientMax = 0.6f;
        [SerializeField] private float ambientMin = 0f;
        [SerializeField] private float fadeSpeed = 1.5f;

        [Header("전부 꺼짐 스토리 이벤트")]
        [Tooltip("비우면 이벤트 안 보냄. StoryQuestManager 에 이 ID 를 추가하고 '반복 허용' 체크!")]
        [SerializeField] private string allOutEventId = "Candle.Out";

        [Header("추가 연결 (선택)")]
        public UnityEvent onAllOut;      // 모든 피어에서 로컬 호출
        public UnityEvent onRelit;       // 전부 꺼진 상태에서 하나라도 다시 켜짐

        public int LitCount { get; private set; }
        public int Total => candles != null ? candles.Length : 0;

        private bool wasAllOut;
        private bool inited;

        private void Update()
        {
            if (candles == null || candles.Length == 0) return;
            int lit = 0; Candle host = null;
            foreach (var c in candles)
            {
                if (!c) continue;
                if (c.IsLit) lit++;
                if (host == null && c.Object != null && c.Object.IsValid) host = c;
            }
            LitCount = lit;

            if (ambientLight)
            {
                float ratio = (float)lit / candles.Length;
                float target = Mathf.Lerp(ambientMin, ambientMax, ratio);
                ambientLight.intensity = Mathf.MoveTowards(ambientLight.intensity, target, fadeSpeed * Time.deltaTime);
            }

            if (host == null) return;                 // 아직 네트워크 스폰 전
            bool allOut = lit == 0;
            if (!inited) { inited = true; wasAllOut = allOut; return; }   // 최초 상태는 이벤트 없이 기록

            if (allOut && !wasAllOut)
            {
                onAllOut?.Invoke();
                if (host.HasStateAuthority && !string.IsNullOrEmpty(allOutEventId))
                {
                    var story = KTS.StoryQuestManager.For(host.Runner);
                    if (story != null) story.TrySignal(allOutEventId, null);
                }
            }
            else if (!allOut && wasAllOut) onRelit?.Invoke();
            wasAllOut = allOut;
        }
    }
}
