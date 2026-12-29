using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Events;

namespace MJS
{
    // 세탁실 욕조 연출 (Transform/머티리얼 기반 임시 연출)
    //
    // 사용법: StoryQuestManager의 이벤트 칸에서 이 컴포넌트의 함수를 연결한다.
    //   Laundry.Tub   → 전체 일회성 연출: PlayTubInspect   / 지속 상태 적용: StateTub (Dynamic bool)
    //   Laundry.Drain → 전체 일회성 연출: PlayDrain        / 지속 상태 적용: StateDrain (Dynamic bool)
    //
    // 흐름
    //   Laundry.Tub   : 물이 붉게 변함 → 배수구에 머리카락 등장
    //   Laundry.Drain : 머리카락 제거 → 핏물이 배수구로 빠짐(수위 하강) → 깨끗한 물이 채워짐(수위 상승)
    //
    // - 이 스크립트는 "연출"만 담당한다. 머리카락을 어떻게 제거하는지(길게 누르기/E 연타 미니게임)와 상관없이
    //   Laundry.Drain 신호가 오면 재생된다.
    // - 모든 접속자에서 각자 로컬로 재생한다. (매니저가 신호를 전달)
    public class LaundryTubHorror : MonoBehaviour
    {
        // ============================================================
        // 물
        // ============================================================
        [Header("물")]
        [Tooltip("물 표면 오브젝트(Plane/Cylinder 등). 현재 위치 = 물이 가득 찬 상태")]
        [SerializeField] private Transform waterSurface;
        [Tooltip("물 표면의 Renderer. 색 변경용 (이 Renderer의 머티리얼 복사본을 사용)")]
        [SerializeField] private Renderer waterRenderer;
        [SerializeField, Min(0.01f)] private float drainDepth = 0.25f;     // 배수할 때 수면이 내려가는 깊이(m)
        [SerializeField] private Color bloodColor = new Color(0.45f, 0.02f, 0.02f, 0.9f);
        [SerializeField] private Color cleanColor = new Color(0.6f, 0.8f, 0.9f, 0.55f);
        [SerializeField, Min(0.1f)] private float bloodFadeTime = 2.5f;    // 물이 붉어지는 시간
        [SerializeField, Min(0.1f)] private float drainTime = 4f;          // 핏물이 빠지는 시간
        [SerializeField, Min(0f)] private float fillDelay = 1f;            // 다 빠진 뒤 깨끗한 물이 차기 시작하기까지
        [SerializeField, Min(0.1f)] private float fillTime = 4f;           // 깨끗한 물이 차는 시간

        // ============================================================
        // 머리카락
        // ============================================================
        [Header("머리카락")]
        [Tooltip("배수구 위에 미리 놓아둔 머리카락 오브젝트들 (평소에는 자동으로 숨김)")]
        [SerializeField] private Transform[] hairs = new Transform[0];
        [Tooltip("머리카락이 빨려 들어갈 위치 (배수구). 비우면 제자리에서 줄어들며 사라짐")]
        [SerializeField] private Transform drainPoint;
        [SerializeField, Min(0.1f)] private float hairGrowTime = 2f;       // 등장하는 시간
        [SerializeField, Min(0.1f)] private float hairRemoveTime = 1.2f;   // 제거되는 시간
        [SerializeField] private float hairWiggleAngle = 25f;              // 제거될 때 꿈틀거리는 각도

        // ============================================================
        // 배수 연출 (선택)
        // ============================================================
        [Header("배수 연출 (선택)")]
        [SerializeField] private ParticleSystem drainParticles;            // 물 빠질 때 재생 (소용돌이/거품 등)
        [SerializeField] private AudioSource audioSource;                  // 3D AudioSource
        [SerializeField] private AudioClip tubClip;                        // 조사했을 때 소리
        [SerializeField] private AudioClip drainClip;                      // 물 빠지는 소리
        [SerializeField] private AudioClip fillClip;                       // 물 차오르는 소리
        [SerializeField] private UnityEvent onTubPlay = new UnityEvent();
        [SerializeField] private UnityEvent onDrainPlay = new UnityEvent();

        // ============================================================
        // 머리카락 당김 (A/D 미니게임 진행도에 따라 뽑혀 올라오며 떤다)
        // ============================================================
        [Header("머리카락 당김 (미니게임)")]
        [SerializeField] private float pullLift = 0.06f;      // 진행도 100%일 때 머리카락이 위로 뽑혀 올라오는 높이(m)
        [SerializeField] private float pullTremor = 0.01f;    // 떨리는 정도(m)

        [Header("중간 접속자 복원")]
        [SerializeField, Min(0.1f)] private float snapDelay = 1f;

        // HairRemovalMinigame이 접근하는 씬의 욕조 (한 개 기준)
        public static LaundryTubHorror Instance { get; private set; }

        private float pullTarget, pullCurrent;
        private bool pullApplied, removing;

        // --- 초기 상태 저장 ---
        private Material waterMat;
        private int colorId;
        private Color normalColor;
        private Vector3 waterPos0;
        private Vector3[] hairPos0, hairScale0;
        private Quaternion[] hairRot0;

        private bool tubPlayed, drainPlayed, drainDone;
        private Coroutine tubCo, hairCo, drainCo;

        private void Awake()
        {
            Instance = this;

            if (hairs == null) hairs = new Transform[0];

            if (waterRenderer != null)
            {
                waterMat = waterRenderer.material;   // 인스턴스 복사본 (원본 머티리얼은 건드리지 않는다)
                colorId = Shader.PropertyToID(waterMat.HasProperty("_BaseColor") ? "_BaseColor" : "_Color");
                normalColor = waterMat.GetColor(colorId);
            }

            if (waterSurface != null)
                waterPos0 = waterSurface.localPosition;

            hairPos0 = new Vector3[hairs.Length];
            hairScale0 = new Vector3[hairs.Length];
            hairRot0 = new Quaternion[hairs.Length];
            for (int i = 0; i < hairs.Length; i++)
            {
                if (hairs[i] == null) continue;
                hairPos0[i] = hairs[i].localPosition;
                hairScale0[i] = hairs[i].localScale;
                hairRot0[i] = hairs[i].localRotation;
            }

            SetHairsVisible(false);
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;

            // Awake에서 만든 머티리얼 복사본 정리
            if (waterMat != null)
                Destroy(waterMat);
        }

        // ============================================================
        // UnityEvent에 연결하는 공개 함수들
        // ============================================================
        public void PlayTubInspect()
        {
            tubPlayed = true;
            Restart(ref tubCo, TubRoutine());
        }

        public void PlayDrain()
        {
            drainPlayed = true;
            drainDone = true;

            // 아직 붉어지는/등장하는 중이었다면 먼저 마무리
            StopSlot(ref tubCo);
            StopSlot(ref hairCo);

            Restart(ref drainCo, DrainRoutine());
        }

        // 지속 상태 적용 (UnityEvent<bool> → Dynamic bool 함수로 연결)
        public void StateTub(bool done)
        {
            if (done)
                StartCoroutine(SnapIfNotPlayed(() => tubPlayed || drainDone, SnapBloody));
        }

        public void StateDrain(bool done)
        {
            if (!done) return;

            drainDone = true;   // 이후의 StateTub 복원이 덮어쓰지 않도록
            StartCoroutine(SnapIfNotPlayed(() => drainPlayed, SnapClean));
        }

        // ============================================================
        // Laundry.Tub : 물이 붉어지고 머리카락이 나타난다
        // ============================================================
        private IEnumerator TubRoutine()
        {
            onTubPlay.Invoke();
            PlaySound(tubClip);

            SetLevel(1f);

            // 물이 붉어지는 동안 머리카락이 천천히 나타난다
            hairCo = StartCoroutine(GrowHairs());
            yield return FadeColor(GetColor(), bloodColor, bloodFadeTime);
        }

        private IEnumerator GrowHairs()
        {
            // 붉어지기 시작하고 잠시 뒤에 나타나도록
            yield return new WaitForSeconds(bloodFadeTime * 0.4f);

            SetHairsVisible(true);

            float t = 0f;
            while (t < hairGrowTime)
            {
                t += Time.deltaTime;
                float e = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / hairGrowTime));

                for (int i = 0; i < hairs.Length; i++)
                {
                    if (hairs[i] == null) continue;
                    hairs[i].localScale = hairScale0[i] * e;
                }

                yield return null;
            }

            RestoreHairPose();
        }

        // ============================================================
        // Laundry.Drain : 머리카락 제거 → 배수 → 깨끗한 물
        // ============================================================
        private IEnumerator DrainRoutine()
        {
            onDrainPlay.Invoke();

            // 붉은 물 상태에서 시작 (조사 연출을 못 봤어도 맞춰준다)
            SetColor(bloodColor);
            SetLevel(1f);
            if (!HairsVisible())
            {
                SetHairsVisible(true);
                RestoreHairPose();
            }

            // (1) 머리카락 제거: 꿈틀거리며 배수구로 빨려 들어가 사라진다
            yield return RemoveHairs();

            // (2) 핏물이 배수구로 빠진다
            if (drainParticles != null) drainParticles.Play();
            PlaySound(drainClip);
            yield return AnimateLevel(1f, 0f, drainTime);
            if (drainParticles != null) drainParticles.Stop();

            // (3) 잠시 뒤 깨끗한 물이 채워진다
            if (fillDelay > 0f)
                yield return new WaitForSeconds(fillDelay);

            SetColor(cleanColor);
            PlaySound(fillClip);
            yield return AnimateLevel(0f, 1f, fillTime);
        }

        private IEnumerator RemoveHairs()
        {
            // 당김 연출을 멈추고, 지금(뽑혀 올라온) 위치에서 이어서 제거한다
            removing = true;
            pullTarget = 0f;
            pullCurrent = 0f;
            pullApplied = false;

            Vector3[] startPos = new Vector3[hairs.Length];
            Vector3[] endPos = new Vector3[hairs.Length];
            for (int i = 0; i < hairs.Length; i++)
            {
                if (hairs[i] == null) continue;
                startPos[i] = hairs[i].localPosition;

                // 배수구 위치를 머리카락의 부모 좌표계로 변환
                endPos[i] = (drainPoint != null && hairs[i].parent != null)
                    ? hairs[i].parent.InverseTransformPoint(drainPoint.position)
                    : startPos[i];
            }

            float t = 0f;
            while (t < hairRemoveTime)
            {
                t += Time.deltaTime;
                float n = Mathf.Clamp01(t / hairRemoveTime);
                float e = n * n;   // 점점 빨라지며 빨려 들어간다

                for (int i = 0; i < hairs.Length; i++)
                {
                    if (hairs[i] == null) continue;

                    hairs[i].localPosition = Vector3.Lerp(startPos[i], endPos[i], e);
                    hairs[i].localScale = hairScale0[i] * (1f - e);

                    float wiggle = Mathf.Sin(t * 25f + i) * hairWiggleAngle * (1f - n);
                    hairs[i].localRotation = hairRot0[i] * Quaternion.Euler(0f, wiggle, 0f);
                }

                yield return null;
            }

            SetHairsVisible(false);
            RestoreHairPose();
            removing = false;
        }

        // ============================================================
        // 머리카락 당김 (HairRemovalMinigame이 진행도를 전달)
        // ============================================================
        // progress01: 0~1. 높을수록 머리카락이 위로 뽑혀 올라오며 떤다.
        public void SetPull(float progress01)
        {
            pullTarget = Mathf.Clamp01(progress01);
        }

        private void LateUpdate()
        {
            pullCurrent = Mathf.Lerp(pullCurrent, pullTarget, 1f - Mathf.Exp(-10f * Time.deltaTime));

            if (removing || hairs.Length == 0)
                return;

            // 당김이 끝났으면 원래 자세로 한 번만 복원
            if (pullCurrent < 0.002f)
            {
                if (pullApplied)
                {
                    RestoreHairPose();
                    pullApplied = false;
                }
                return;
            }

            if (!HairsVisible())
                return;

            pullApplied = true;
            for (int i = 0; i < hairs.Length; i++)
            {
                Transform h = hairs[i];
                if (h == null) continue;

                Vector3 tremor = UnityEngine.Random.insideUnitSphere * (pullTremor * pullCurrent);
                h.localPosition = hairPos0[i] + ToLocal(h, Vector3.up * (pullLift * pullCurrent)) + tremor;
            }
        }

        // ============================================================
        // 물 도우미
        // ============================================================
        // level: 1 = 가득 참(원래 위치), 0 = 완전히 빠짐
        private void SetLevel(float level)
        {
            if (waterSurface == null) return;

            waterSurface.localPosition = waterPos0 + ToLocal(waterSurface, Vector3.down * drainDepth) * (1f - level);

            // 완전히 빠지면 수면이 보이지 않게
            if (waterRenderer != null)
                waterRenderer.enabled = level > 0.02f;
        }

        private IEnumerator AnimateLevel(float from, float to, float duration)
        {
            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                float e = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / duration));
                SetLevel(Mathf.Lerp(from, to, e));
                yield return null;
            }

            SetLevel(to);
        }

        private IEnumerator FadeColor(Color from, Color to, float duration)
        {
            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                SetColor(Color.Lerp(from, to, Mathf.Clamp01(t / duration)));
                yield return null;
            }

            SetColor(to);
        }

        private Color GetColor() => waterMat != null ? waterMat.GetColor(colorId) : Color.white;

        private void SetColor(Color c)
        {
            if (waterMat != null)
                waterMat.SetColor(colorId, c);
        }

        // ============================================================
        // 머리카락 도우미
        // ============================================================
        private void SetHairsVisible(bool visible)
        {
            foreach (Transform h in hairs)
                if (h != null) h.gameObject.SetActive(visible);
        }

        private bool HairsVisible()
        {
            foreach (Transform h in hairs)
                if (h != null && h.gameObject.activeSelf) return true;
            return false;
        }

        private void RestoreHairPose()
        {
            for (int i = 0; i < hairs.Length; i++)
            {
                if (hairs[i] == null) continue;
                hairs[i].localPosition = hairPos0[i];
                hairs[i].localScale = hairScale0[i];
                hairs[i].localRotation = hairRot0[i];
            }
        }

        // ============================================================
        // 중간 접속자 복원
        // ============================================================
        private void SnapBloody()
        {
            SetLevel(1f);
            SetColor(bloodColor);
            SetHairsVisible(true);
            RestoreHairPose();
        }

        private void SnapClean()
        {
            SetLevel(1f);
            SetColor(cleanColor);
            SetHairsVisible(false);
            RestoreHairPose();
        }

        private IEnumerator SnapIfNotPlayed(Func<bool> played, Action snap)
        {
            // 정상 진행이면 이 사이에 연출 신호가 도착해 played가 true가 된다.
            // 신호가 오지 않았다면(중간 접속) 최종 모습으로 바로 맞춘다.
            yield return new WaitForSeconds(snapDelay);

            if (!played())
                snap();
        }

        // ============================================================
        // 공통 도우미
        // ============================================================
        private void Restart(ref Coroutine slot, IEnumerator routine)
        {
            StopSlot(ref slot);
            slot = StartCoroutine(routine);
        }

        private void StopSlot(ref Coroutine slot)
        {
            if (slot != null)
            {
                StopCoroutine(slot);
                slot = null;
            }
        }

        private static Vector3 ToLocal(Transform t, Vector3 worldVector)
        {
            return t.parent != null ? t.parent.InverseTransformVector(worldVector) : worldVector;
        }

        private void PlaySound(AudioClip clip)
        {
            if (audioSource != null && clip != null)
                audioSource.PlayOneShot(clip);
        }

        // ============================================================
        // 에디터 테스트용 (컴포넌트 제목 줄 우클릭)
        // ============================================================
        [ContextMenu("테스트/1 욕조 조사 (붉은 물 + 머리카락)")] private void TestTub() => PlayTubInspect();
        [ContextMenu("테스트/2 배수 (머리카락 제거 → 핏물 빠짐 → 깨끗한 물)")] private void TestDrain() => PlayDrain();

        [ContextMenu("테스트/전체 초기화")]
        private void ResetAll()
        {
            StopAllCoroutines();
            tubCo = hairCo = drainCo = null;
            tubPlayed = drainPlayed = drainDone = false;
            removing = pullApplied = false;
            pullTarget = pullCurrent = 0f;

            if (drainParticles != null) drainParticles.Stop();

            SetColor(normalColor);
            SetLevel(1f);
            SetHairsVisible(false);
            RestoreHairPose();
        }
    }
}