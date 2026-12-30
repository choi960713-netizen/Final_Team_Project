using System.Collections;
using UnityEngine;

namespace MJS
{
    /// <summary>
    /// [MJS] 동관 3차: 긴 복도 연출 (소리/시각만 담당, 일반 MonoBehaviour).
    /// 1) 천장 긁는 소리: 민규의 천장 메이드 Transform 을 따라 3D 소리가 이동.
    ///    - Follow(maidTransform) / StopFollow()
    ///    - 메이드 위치가 모든 화면에 복제되고 있어야 함 (NetworkTransform 등) -> 민규 님과 확인
    /// 2) 포대자루 낙하 비명: 태수 신호를 받아 PlayScream(위치) 재생
    ///    ※ AI용 소음은 태수가 한 번만 전달하므로 여기서는 절대 소음 보고를 하지 않음 (소리만).
    /// 3) 선택: 먼지 파티클(긁을 때), 저주 효과 파티클/조명 깜빡임
    /// </summary>
    public class LongCorridorHorror : MonoBehaviour
    {
        [Header("천장 긁는 소리 (반복 재생용 3D AudioSource)")]
        [SerializeField] private AudioSource scratchSource;
        [SerializeField] private float scratchMaxVolume = 1f;
        [SerializeField] private float volumeFade = 3f;
        [Tooltip("이 속도(m/s) 이상 움직일 때만 긁는 소리")]
        [SerializeField] private float movingThreshold = 0.3f;
        [SerializeField] private bool overrideHeight = false;
        [SerializeField] private float ceilingY = 3f;           // 월드 Y
        [SerializeField] private float followSmooth = 12f;

        [Header("먼지 (선택)")]
        [SerializeField] private ParticleSystem dust;

        [Header("포대자루 비명")]
        [SerializeField] private AudioSource screamSource;      // 3D
        [SerializeField] private AudioClip[] screamClips;
        [SerializeField] private float screamRange = 25f;       // 비명 들리는 범위
        [Range(0f, 1f)][SerializeField] private float screamVolume = 1f;
        [Tooltip("신호에 위치가 없을 때 쓰는 기본 위치 (선택)")]
        [SerializeField] private Transform defaultScreamPoint;

        [Header("저주 효과 (선택)")]
        [SerializeField] private ParticleSystem curseFx;
        [SerializeField] private Light[] flickerLights;
        [SerializeField] private float flickerTime = 1.2f;

        [Header("테스트용")]
        [SerializeField] private Transform testTarget;

        private Transform target;
        private Vector3 lastPos;
        private float speed;

        private void Awake()
        {
            if (scratchSource) { scratchSource.loop = true; scratchSource.volume = 0f; }
        }

        // ───────── 천장 메이드 ─────────
        public void Follow(Transform maid)
        {
            target = maid;
            if (maid)
            {
                Vector3 p = ClampHeight(maid.position);
                if (scratchSource) scratchSource.transform.position = p;
                lastPos = p;
                if (scratchSource && !scratchSource.isPlaying) scratchSource.Play();
            }
        }

        public void StopFollow() { target = null; }

        private Vector3 ClampHeight(Vector3 p) { if (overrideHeight) p.y = ceilingY; return p; }

        private void Update()
        {
            if (scratchSource)
            {
                float targetVol = 0f;
                if (target)
                {
                    Vector3 want = ClampHeight(target.position);
                    Vector3 cur = scratchSource.transform.position;
                    Vector3 next = Vector3.Lerp(cur, want, 1f - Mathf.Exp(-followSmooth * Time.deltaTime));
                    scratchSource.transform.position = next;
                    speed = Time.deltaTime > 0f ? (want - lastPos).magnitude / Time.deltaTime : 0f;
                    lastPos = want;
                    if (speed >= movingThreshold) targetVol = scratchMaxVolume;
                    if (dust)
                    {
                        dust.transform.position = next;
                        var em = dust.emission; em.enabled = speed >= movingThreshold;
                        if (!dust.isPlaying) dust.Play();
                    }
                }
                else if (dust) { var em = dust.emission; em.enabled = false; }

                scratchSource.volume = Mathf.MoveTowards(scratchSource.volume, targetVol, volumeFade * Time.deltaTime);
                if (!target && scratchSource.volume <= 0f && scratchSource.isPlaying) scratchSource.Stop();
            }
        }

        // ───────── 비명 / 저주 ─────────
        /// <summary>이벤트 연결용 (위치 없음): 기본 위치에서 재생</summary>
        public void PlayScream()
        {
            PlayScream(defaultScreamPoint ? defaultScreamPoint.position : transform.position);
        }

        /// <summary>포대자루 낙하 위치에서 비명 재생 (각 화면 로컬)</summary>
        public void PlayScream(Vector3 position)
        {
            if (screamSource && screamClips != null && screamClips.Length > 0)
            {
                screamSource.transform.position = position;
                screamSource.spatialBlend = 1f;
                screamSource.rolloffMode = AudioRolloffMode.Linear;
                screamSource.maxDistance = screamRange;
                screamSource.PlayOneShot(screamClips[UnityEngine.Random.Range(0, screamClips.Length)], screamVolume);
            }
            if (curseFx) { curseFx.transform.position = position; curseFx.Play(); }
            if (flickerLights != null && flickerLights.Length > 0) StartCoroutine(Flicker());
        }

        private IEnumerator Flicker()
        {
            var baseI = new float[flickerLights.Length];
            for (int i = 0; i < baseI.Length; i++) if (flickerLights[i]) baseI[i] = flickerLights[i].intensity;
            float end = Time.time + flickerTime;
            while (Time.time < end)
            {
                for (int i = 0; i < flickerLights.Length; i++)
                    if (flickerLights[i]) flickerLights[i].intensity = baseI[i] * UnityEngine.Random.Range(0.1f, 1f);
                yield return new WaitForSeconds(UnityEngine.Random.Range(0.04f, 0.15f));
            }
            for (int i = 0; i < flickerLights.Length; i++) if (flickerLights[i]) flickerLights[i].intensity = baseI[i];
        }

        [ContextMenu("테스트/긁는 소리 시작 (testTarget 따라감)")] private void TestFollow() => Follow(testTarget);
        [ContextMenu("테스트/긁는 소리 중지")] private void TestStop() => StopFollow();
        [ContextMenu("테스트/비명")] private void TestScream() => PlayScream();
    }
}
