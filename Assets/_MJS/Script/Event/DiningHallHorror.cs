using UnityEngine;
using UnityEngine.Events;

namespace MJS
{
    /// <summary>
    /// [MJS] 서관 5번: 하인 전실(식당) 공포 연출.
    /// StoryQuestManager 이벤트에 연결해서 사용 (네트워크 오브젝트 아님 - 각 클라이언트가 로컬로 연출).
    ///   Dining.Start  : onEveryone -> PlayStart()   / onState(bool) -> StateStarted(bool)
    ///   Dining.Solved : onEveryone -> PlaySolved()  / onState(bool) -> StateSolved(bool)
    /// 시작 후 ~ 해결 전까지: 식탁 불규칙 흔들림 + 식기 달그락 + 조명 깜빡임
    /// 해결 시: 모두 멈춤 + 서랍 열림(일기장 위치)
    /// </summary>
    public class DiningHallHorror : MonoBehaviour
    {
        [Header("식탁 흔들림")]
        [SerializeField] private Transform table;
        [SerializeField] private float tableShakeAmount = 0.015f;   // 위치 흔들림(m)
        [SerializeField] private float tableTiltAmount = 0.6f;      // 기울기(도)
        [SerializeField] private float shakeSpeed = 18f;
        [Tooltip("흔들림이 잠깐 커지는 버스트 간격(초) 최소~최대")]
        [SerializeField] private Vector2 burstInterval = new Vector2(3f, 7f);
        [SerializeField] private float burstDuration = 0.8f;
        [SerializeField] private float burstMultiplier = 3f;

        [Header("식기 (식탁 위 물건들)")]
        [SerializeField] private Transform[] tableware;
        [SerializeField] private float warePosAmount = 0.01f;
        [SerializeField] private float wareTiltAmount = 3f;

        [Header("조명 깜빡임")]
        [SerializeField] private Light[] flickerLights;
        [SerializeField] private Vector2 flickerInterval = new Vector2(0.05f, 0.4f);
        [Range(0f, 1f)][SerializeField] private float flickerMinIntensity = 0.1f;

        [Header("서랍 (해결 시 열림)")]
        [SerializeField] private Transform drawer;
        [SerializeField] private Vector3 drawerOpenOffset = new Vector3(0f, 0f, 0.35f); // 로컬 좌표
        [SerializeField] private float drawerOpenTime = 1.2f;

        [Header("소리 (선택)")]
        [SerializeField] private AudioSource shakeLoop;     // 흔들리는 동안 반복
        [SerializeField] private AudioSource startSfx;
        [SerializeField] private AudioSource solvedSfx;
        [SerializeField] private AudioSource drawerSfx;

        [Header("추가 연결 (선택)")]
        public UnityEvent onStarted;
        public UnityEvent onSolved;

        private bool started, solved;
        private Vector3 tablePos; private Quaternion tableRot;
        private Vector3[] warePos; private Quaternion[] wareRot;
        private float[] lightBase; private float[] lightNext;
        private Vector3 drawerClosed;
        private float drawerT;           // 0~1
        private float nextBurst, burstEnd;
        private bool Shaking => started && !solved;

        private void Awake()
        {
            if (table) { tablePos = table.localPosition; tableRot = table.localRotation; }
            int n = tableware != null ? tableware.Length : 0;
            warePos = new Vector3[n]; wareRot = new Quaternion[n];
            for (int i = 0; i < n; i++)
                if (tableware[i]) { warePos[i] = tableware[i].localPosition; wareRot[i] = tableware[i].localRotation; }
            int l = flickerLights != null ? flickerLights.Length : 0;
            lightBase = new float[l]; lightNext = new float[l];
            for (int i = 0; i < l; i++) if (flickerLights[i]) lightBase[i] = flickerLights[i].intensity;
            if (drawer) drawerClosed = drawer.localPosition;
        }

        // ───────── 이벤트 연결용 ─────────
        /// <summary>Dining.Start onEveryone (한 번만 재생되는 연출)</summary>
        public void PlayStart()
        {
            SetStarted(true);
            if (startSfx) startSfx.Play();
            onStarted?.Invoke();
        }

        /// <summary>Dining.Solved onEveryone</summary>
        public void PlaySolved()
        {
            SetSolved(true);
            if (solvedSfx) solvedSfx.Play();
            if (drawerSfx) drawerSfx.Play();
            onSolved?.Invoke();
        }

        /// <summary>Dining.Start onState(bool) - 중간 접속/초기화 복원용</summary>
        public void StateStarted(bool value) { SetStarted(value); }

        /// <summary>Dining.Solved onState(bool) - 서랍은 애니메이션 없이 바로 최종 상태로</summary>
        public void StateSolved(bool value)
        {
            SetSolved(value);
            drawerT = value ? 1f : 0f;
            ApplyDrawer();
        }

        private void SetStarted(bool v)
        {
            started = v;
            if (v) ScheduleBurst();
            Refresh();
        }

        private void SetSolved(bool v) { solved = v; Refresh(); }

        private void Refresh()
        {
            if (shakeLoop)
            {
                if (Shaking && !shakeLoop.isPlaying) shakeLoop.Play();
                else if (!Shaking && shakeLoop.isPlaying) shakeLoop.Stop();
            }
            if (!Shaking) ResetPose();
        }

        private void ScheduleBurst()
        {
            nextBurst = Time.time + UnityEngine.Random.Range(burstInterval.x, burstInterval.y);
        }

        private void Update()
        {
            if (Shaking)
            {
                if (Time.time >= nextBurst) { burstEnd = Time.time + burstDuration; ScheduleBurst(); }
                float mul = Time.time < burstEnd ? burstMultiplier : 1f;
                float t = Time.time * shakeSpeed;

                if (table)
                {
                    table.localPosition = tablePos + new Vector3(N(t, 0), 0f, N(t, 1)) * tableShakeAmount * mul;
                    table.localRotation = tableRot * Quaternion.Euler(N(t, 2) * tableTiltAmount * mul, 0f, N(t, 3) * tableTiltAmount * mul);
                }
                for (int i = 0; i < tableware.Length; i++)
                {
                    if (!tableware[i]) continue;
                    float tt = t * 1.7f + i * 3.1f;
                    tableware[i].localPosition = warePos[i] + new Vector3(N(tt, 4), 0f, N(tt, 5)) * warePosAmount * mul;
                    tableware[i].localRotation = wareRot[i] * Quaternion.Euler(N(tt, 6) * wareTiltAmount * mul, N(tt, 7) * wareTiltAmount * mul, 0f);
                }
                for (int i = 0; i < flickerLights.Length; i++)
                {
                    if (!flickerLights[i] || Time.time < lightNext[i]) continue;
                    flickerLights[i].intensity = lightBase[i] * UnityEngine.Random.Range(flickerMinIntensity, 1f);
                    lightNext[i] = Time.time + UnityEngine.Random.Range(flickerInterval.x, flickerInterval.y);
                }
            }

            // 서랍 열림 (해결 후)
            if (drawer)
            {
                float target = solved ? 1f : 0f;
                if (!Mathf.Approximately(drawerT, target))
                {
                    drawerT = Mathf.MoveTowards(drawerT, target, Time.deltaTime / Mathf.Max(0.01f, drawerOpenTime));
                    ApplyDrawer();
                }
            }
        }

        // -1~1 불규칙 값 (축마다 시드가 다름)
        private static float N(float t, int seed) => Mathf.PerlinNoise(t, seed * 17.3f) * 2f - 1f;

        private void ApplyDrawer()
        {
            if (drawer) drawer.localPosition = drawerClosed + drawerOpenOffset * Mathf.SmoothStep(0f, 1f, drawerT);
        }

        private void ResetPose()
        {
            if (table) { table.localPosition = tablePos; table.localRotation = tableRot; }
            for (int i = 0; i < tableware.Length; i++)
                if (tableware[i]) { tableware[i].localPosition = warePos[i]; tableware[i].localRotation = wareRot[i]; }
            for (int i = 0; i < flickerLights.Length; i++)
                if (flickerLights[i]) flickerLights[i].intensity = lightBase[i];
        }

        // ───────── 테스트용 ─────────
        [ContextMenu("테스트/1 시작 (흔들림)")] private void TestStart() => PlayStart();
        [ContextMenu("테스트/2 해결 (서랍 열림)")] private void TestSolved() => PlaySolved();
        [ContextMenu("테스트/3 초기화")] private void TestReset() { StateStarted(false); StateSolved(false); }
    }
}
