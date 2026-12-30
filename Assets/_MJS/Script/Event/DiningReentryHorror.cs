using System.Collections;
using Fusion;
using UnityEngine;
using UnityEngine.Events;
using KTS;

namespace MJS
{
    /// <summary>
    /// [MJS] 동관 4차: 만찬장 재진입 연출. (씬에 NetworkObject 와 함께 배치)
    /// 태수의 "재진입" 신호(StoryQuestManager 이벤트)에 연결:
    ///   onEveryone -> PlayReentry()   : 의자 파괴 + 식탁 불규칙 흔들림 시작 (+ 호스트가 준비 완료 알림)
    ///   onState(bool) -> StateReentry(bool) : 중간 접속 복원 / 재시작(false)시 원상 복구
    /// 식탁 아래 대기 위치(lurkPoint)와 기습 지점(ambushPoint)은 민규 님과 맞춰 위치를 읽어 가게 함.
    /// 준비 완료는 호스트에서 readyEventId 로 TrySignal (비우면 안 보냄) + onReadyHost UnityEvent.
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public class DiningReentryHorror : NetworkBehaviour
    {
        [Header("귀부인 의자")]
        [SerializeField] private GameObject chairIntact;
        [SerializeField] private GameObject chairBroken;
        [SerializeField] private ParticleSystem chairBreakFx;
        [SerializeField] private AudioSource chairBreakSfx;

        [Header("식탁 불규칙 흔들림")]
        [SerializeField] private Transform table;
        [SerializeField] private float shakeAmount = 0.02f;
        [SerializeField] private float tiltAmount = 0.8f;
        [SerializeField] private float shakeSpeed = 14f;
        [SerializeField] private Vector2 pauseInterval = new Vector2(2f, 5f);   // 가끔 멈췄다 다시 흔들림
        [SerializeField] private Vector2 pauseDuration = new Vector2(0.4f, 1.2f);
        [SerializeField] private AudioSource shakeLoop;

        [Header("기습 위치 (민규 님과 맞출 것)")]
        public Transform lurkPoint;      // 식탁 아래 대기
        public Transform ambushPoint;    // 기습 지점(플레이어 통과 구간 중심)

        [Header("준비 완료 알림 (호스트)")]
        [SerializeField] private float readyDelay = 2f;
        [Tooltip("StoryQuestManager 에 등록한 이벤트 ID. 비우면 TrySignal 안 함")]
        [SerializeField] private string readyEventId = "Dining.AmbushReady";
        public UnityEvent onReadyHost;

        private bool reentered, shaking, readySent;
        private Vector3 tablePos; private Quaternion tableRot;
        private float pauseUntil, nextPause;

        private void Awake()
        {
            if (table) { tablePos = table.localPosition; tableRot = table.localRotation; }
            Apply(false, false);
        }

        // ───────── 이벤트 연결용 ─────────
        public void PlayReentry()
        {
            if (reentered) return;
            Apply(true, true);
            if (Object != null && Object.IsValid && HasStateAuthority) StartCoroutine(ReadyRoutine());
        }

        public void StateReentry(bool value)
        {
            if (!value) { StopAllCoroutines(); readySent = false; }
            else readySent = true;      // 복원에서는 준비 알림을 다시 보내지 않음
            Apply(value, false);
        }

        /// <summary>기습이 끝나면 호출해서 흔들림 정지 (선택)</summary>
        public void StopShake() { shaking = false; ResetTable(); if (shakeLoop) shakeLoop.Stop(); }

        private void Apply(bool v, bool playFx)
        {
            reentered = v;
            if (chairIntact) chairIntact.SetActive(!v);
            if (chairBroken) chairBroken.SetActive(v);
            shaking = v;
            if (v)
            {
                if (playFx)
                {
                    if (chairBreakFx) chairBreakFx.Play();
                    if (chairBreakSfx) chairBreakSfx.Play();
                }
                if (shakeLoop && !shakeLoop.isPlaying) shakeLoop.Play();
                nextPause = Time.time + UnityEngine.Random.Range(pauseInterval.x, pauseInterval.y);
            }
            else
            {
                if (shakeLoop) shakeLoop.Stop();
                ResetTable();
            }
        }

        private IEnumerator ReadyRoutine()
        {
            if (readySent) yield break;
            yield return new WaitForSeconds(readyDelay);
            if (readySent) yield break;
            readySent = true;
            var story = StoryQuestManager.For(Runner);
            if (story != null && !string.IsNullOrEmpty(readyEventId)) story.TrySignal(readyEventId, null);
            onReadyHost?.Invoke();
        }

        private void Update()
        {
            if (!shaking || !table) return;
            if (Time.time >= nextPause)
            {
                pauseUntil = Time.time + UnityEngine.Random.Range(pauseDuration.x, pauseDuration.y);
                nextPause = pauseUntil + UnityEngine.Random.Range(pauseInterval.x, pauseInterval.y);
            }
            if (Time.time < pauseUntil) { ResetTable(); return; }
            float t = Time.time * shakeSpeed;
            table.localPosition = tablePos + new Vector3(N(t, 0), 0f, N(t, 1)) * shakeAmount;
            table.localRotation = tableRot * Quaternion.Euler(N(t, 2) * tiltAmount, 0f, N(t, 3) * tiltAmount);
        }

        private static float N(float t, int seed) => Mathf.PerlinNoise(t, seed * 13.7f) * 2f - 1f;

        private void ResetTable()
        {
            if (table) { table.localPosition = tablePos; table.localRotation = tableRot; }
        }

        private void OnDrawGizmosSelected()
        {
            if (lurkPoint) { Gizmos.color = Color.magenta; Gizmos.DrawWireSphere(lurkPoint.position, 0.3f); }
            if (ambushPoint) { Gizmos.color = Color.red; Gizmos.DrawWireSphere(ambushPoint.position, 0.5f); }
        }

        [ContextMenu("테스트/재진입 연출 (플레이 중)")] private void TestPlay() => PlayReentry();
        [ContextMenu("테스트/초기화")] private void TestReset() => StateReentry(false);
    }
}
