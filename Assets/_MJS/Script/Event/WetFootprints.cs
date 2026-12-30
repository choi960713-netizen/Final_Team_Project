using System.Collections;
using UnityEngine;
using UnityEngine.Events;

namespace MJS
{
    /// <summary>
    /// [MJS] 서관 4번: 젖은 발자국 이벤트 (일반 MonoBehaviour, 각 화면 로컬 연출).
    /// prints 배열 순서대로 발자국이 하나씩 나타난다 (욕조 -> 목적지 방향으로 배치).
    /// 시작 시점은 "어떤 이벤트의 onEveryone 에 PlayFootprints 를 연결하느냐"로 결정 (예: Laundry.Drain).
    ///   onEveryone -> PlayFootprints()      onState(bool) -> StateFootprints(bool)
    /// fadeOut 을 켜면 일정 시간 뒤 마르며 사라짐. 끄면 계속 남음(중간 접속자도 전부 보임).
    /// </summary>
    public class WetFootprints : MonoBehaviour
    {
        [Header("발자국 (순서대로, 처음엔 모두 숨김)")]
        [SerializeField] private Transform[] prints;

        [Header("타이밍")]
        [SerializeField] private float startDelay = 1f;
        [SerializeField] private float stepInterval = 0.7f;

        [Header("마르며 사라짐 (선택)")]
        [SerializeField] private bool fadeOut = false;
        [SerializeField] private float holdAfterFinish = 20f;
        [SerializeField] private float fadeDuration = 6f;

        [Header("발소리/물소리 (선택, 3D)")]
        [SerializeField] private AudioSource stepSfx;
        [SerializeField] private AudioClip[] stepClips;

        [Header("추가 연결 (선택)")]
        public UnityEvent onFinished;

        private Renderer[][] rends;
        private Color[][] baseColors;
        private MaterialPropertyBlock mpb;
        private Coroutine routine;
        private bool played;

        private void Awake()
        {
            mpb = new MaterialPropertyBlock();
            int n = prints != null ? prints.Length : 0;
            rends = new Renderer[n][]; baseColors = new Color[n][];
            for (int i = 0; i < n; i++)
            {
                rends[i] = prints[i] ? prints[i].GetComponentsInChildren<Renderer>(true) : new Renderer[0];
                baseColors[i] = new Color[rends[i].Length];
                for (int k = 0; k < rends[i].Length; k++) baseColors[i][k] = BaseColor(rends[i][k]);
            }
            HideAll();
        }

        // ───────── 이벤트 연결용 ─────────
        public void PlayFootprints()
        {
            if (played) return;
            played = true;
            if (routine != null) StopCoroutine(routine);
            routine = StartCoroutine(Run());
        }

        /// <summary>중간 접속/초기화 복원. fadeOut 사용 중이면 최종 상태는 '없음'</summary>
        public void StateFootprints(bool value)
        {
            if (routine != null) { StopCoroutine(routine); routine = null; }
            played = value;
            if (value && !fadeOut) ShowAll(1f); else HideAll();
        }

        private IEnumerator Run()
        {
            yield return new WaitForSeconds(startDelay);
            for (int i = 0; i < prints.Length; i++)
            {
                if (prints[i])
                {
                    SetAlpha(i, 1f);
                    prints[i].gameObject.SetActive(true);
                    if (stepSfx && stepClips != null && stepClips.Length > 0)
                    {
                        stepSfx.transform.position = prints[i].position;
                        stepSfx.PlayOneShot(stepClips[Random.Range(0, stepClips.Length)]);
                    }
                }
                yield return new WaitForSeconds(stepInterval);
            }
            onFinished?.Invoke();

            if (fadeOut)
            {
                yield return new WaitForSeconds(holdAfterFinish);
                float t = 0f;
                while (t < fadeDuration)
                {
                    t += Time.deltaTime;
                    float a = 1f - Mathf.Clamp01(t / Mathf.Max(0.01f, fadeDuration));
                    for (int i = 0; i < prints.Length; i++) SetAlpha(i, a);
                    yield return null;
                }
                HideAll();
            }
            routine = null;
        }

        private void ShowAll(float a)
        {
            for (int i = 0; i < prints.Length; i++)
                if (prints[i]) { SetAlpha(i, a); prints[i].gameObject.SetActive(true); }
        }

        private void HideAll()
        {
            if (prints == null) return;
            foreach (var p in prints) if (p) p.gameObject.SetActive(false);
        }

        private static Color BaseColor(Renderer r)
        {
            if (r is SpriteRenderer sr) return sr.color;
            var m = r.sharedMaterial;
            if (m == null) return Color.white;
            if (m.HasProperty("_BaseColor")) return m.GetColor("_BaseColor");
            if (m.HasProperty("_Color")) return m.GetColor("_Color");
            return Color.white;
        }

        private void SetAlpha(int i, float a)
        {
            for (int k = 0; k < rends[i].Length; k++)
            {
                var r = rends[i][k];
                Color c = baseColors[i][k]; c.a *= a;
                if (r is SpriteRenderer sr) { sr.color = c; continue; }
                r.GetPropertyBlock(mpb);
                mpb.SetColor("_BaseColor", c);
                mpb.SetColor("_Color", c);
                r.SetPropertyBlock(mpb);
            }
        }

        [ContextMenu("테스트/발자국 재생")] private void TestPlay() { played = false; PlayFootprints(); }
        [ContextMenu("테스트/초기화")] private void TestReset() => StateFootprints(false);
    }
}
