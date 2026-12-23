using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Events;

namespace MJS
{
    // 메이드 숙소 공포 연출 (Transform 기반 임시 연출)
    //
    // 사용법: StoryQuestManager의 이벤트 칸에서 이 컴포넌트의 함수를 연결한다.
    //   Maid.Enter   → 전체 일회성 연출: PlayBlanket
    //   Maid.Note    → 전체 일회성 연출: PlayWardrobe      / 지속 상태 적용: StateWardrobe (Dynamic bool)
    //   Maid.Uniform 또는 Maid.Return → PlayLockRelease    / 지속 상태 적용: StateLockRelease (Dynamic bool)
    //   Maid.Return  → 전체 일회성 연출: PlayMattress      / 지속 상태 적용: StateMattress (Dynamic bool)
    //
    // - 연출은 "보이는 것"만 다룬다. 실제 문 잠금, 판정은 다른 기능이 담당한다.
    // - 모든 접속자에서 각자 로컬로 재생한다. (네트워크 동기화 필요 없음, 매니저가 신호를 전달)
    // - Transform 칸을 비워두면 움직임 없이 UnityEvent만 호출한다.
    //   → 나중에 Animator가 생기면 UnityEvent에 Animator.SetTrigger를 연결하고 Transform 칸을 비우면 된다.
    // - 이불과 매트리스는 여러 개를 넣을 수 있다. (침대가 2개면 각각 2개씩)
    public class MaidRoomHorror : MonoBehaviour
    {
        // ============================================================
        // 1) 이불 (Maid.Enter)
        // ============================================================
        [Header("1) 이불 - Maid.Enter (숙소 최초 진입)")]
        [Tooltip("움직일 이불들. 여러 개를 넣으면 약간씩 어긋나게 꿈틀거린다")]
        [SerializeField] private Transform[] blankets = new Transform[0];
        [SerializeField, Min(0.5f)] private float blanketDuration = 5f;     // 전체 연출 시간
        [SerializeField] private float blanketLift = 0.08f;                 // 위로 들썩이는 높이(m)
        [SerializeField] private float blanketSlide = 0.05f;                // 옆으로 밀리는 거리(m, 이불 로컬 X)
        [SerializeField] private float blanketTilt = 4f;                    // 기울어지는 각도(도)
        [SerializeField, Min(1)] private int blanketWaves = 3;              // 출렁이는 횟수
        [SerializeField] private UnityEvent onBlanketPlay = new UnityEvent();

        // ============================================================
        // 2) 옷장 문 (Maid.Note)
        // ============================================================
        [Header("2) 옷장 문 - Maid.Note (메모 조사)")]
        [SerializeField] private Transform wardrobeDoor;
        [Tooltip("문 경첩 위치에 놓은 빈 오브젝트. 초록(Y)축이 경첩 방향이어야 한다. 비우면 문 자신의 피벗 기준으로 회전")]
        [SerializeField] private Transform wardrobeHinge;
        [SerializeField] private float wardrobeOpenAngle = 100f;            // 열리는 각도. 반대로 열리면 부호를 바꾼다
        [SerializeField, Min(0f)] private float wardrobeDelay = 3f;         // 메모를 본 뒤 문이 열리기까지 대기(뒤에서 "끼익")
        [SerializeField, Min(0.1f)] private float wardrobeDuration = 2.5f;  // 열리는 데 걸리는 시간
        [SerializeField] private AudioSource wardrobeAudio;                 // (선택) 3D AudioSource
        [SerializeField] private AudioClip wardrobeCreak;                   // (선택) 삐걱 소리
        [SerializeField] private UnityEvent onWardrobePlay = new UnityEvent();

        // ============================================================
        // 3) 매트리스 (Maid.Return)
        // ============================================================
        [Header("3) 매트리스 - Maid.Return (유니폼 반납)")]
        [Tooltip("내려앉을 매트리스들. 한 침대만 내려앉게 하려면 그 매트리스만 넣는다")]
        [SerializeField] private Transform[] mattresses = new Transform[0];
        [SerializeField] private float mattressSink = 0.07f;                // 내려앉는 깊이(m, 월드 아래 방향)
        [SerializeField] private float mattressTilt = 3f;                   // 걸터앉은 쪽으로 기우는 각도(도)
        [SerializeField] private Vector3 mattressTiltAxis = Vector3.forward; // 기우는 축 (로컬)
        [SerializeField, Min(0.1f)] private float mattressDuration = 1.2f;
        [Tooltip("0이면 내려앉은 채로 유지. 0보다 크면 그 시간 뒤 천천히 원래대로 복귀")]
        [SerializeField, Min(0f)] private float mattressHold = 0f;
        [SerializeField] private UnityEvent onMattressPlay = new UnityEvent();

        // ============================================================
        // 4) 잠금장치 해제
        // ============================================================
        [Header("4) 잠금장치 해제 - Maid.Uniform 또는 Maid.Return")]
        [SerializeField] private Transform lockBolt;                        // 움직일 빗장/걸쇠
        [SerializeField] private Vector3 lockSlideLocal = new Vector3(0.12f, 0f, 0f); // 열릴 때 로컬 이동량
        [SerializeField, Min(0f)] private float lockDelay = 0f;             // 신호를 받은 뒤 시작까지 대기
        [SerializeField, Min(0f)] private float lockShakeTime = 0.6f;       // 해제 직전 덜컹거림 시간
        [SerializeField] private float lockShakeAngle = 6f;                 // 덜컹거림 각도(도)
        [SerializeField, Min(0.05f)] private float lockSlideTime = 0.5f;    // 빗장이 빠지는 시간
        [SerializeField] private Light lockLight;                           // (선택) 해제 순간 번쩍이는 불빛. 평소엔 꺼둔다
        [SerializeField] private float lockLightPeak = 2f;
        [SerializeField] private AudioSource lockAudio;                     // (선택)
        [SerializeField] private AudioClip lockClip;                        // (선택) 철컥 소리
        [SerializeField] private UnityEvent onLockPlay = new UnityEvent();

        // 중간 접속자용: 연출이 재생된 적 없을 때만 최종 모습으로 바로 맞춘다
        [Header("중간 접속자 복원")]
        [SerializeField, Min(0.1f)] private float snapDelay = 1f;

        // --- 초기 상태 저장 ---
        private Vector3[] blanketPos0;
        private Quaternion[] blanketRot0;
        private Vector3 doorPos0, doorPivot, doorAxis;
        private Quaternion doorRot0;
        private Vector3[] mattressPos0;
        private Quaternion[] mattressRot0;
        private Vector3 lockPos0;

        private bool wardrobePlayed, mattressPlayed, lockPlayed;
        private Coroutine blanketCo, wardrobeCo, mattressCo, lockCo;

        private void Awake()
        {
            if (blankets == null) blankets = new Transform[0];
            if (mattresses == null) mattresses = new Transform[0];

            blanketPos0 = new Vector3[blankets.Length];
            blanketRot0 = new Quaternion[blankets.Length];
            for (int i = 0; i < blankets.Length; i++)
            {
                if (blankets[i] == null) continue;
                blanketPos0[i] = blankets[i].localPosition;
                blanketRot0[i] = blankets[i].localRotation;
            }

            mattressPos0 = new Vector3[mattresses.Length];
            mattressRot0 = new Quaternion[mattresses.Length];
            for (int i = 0; i < mattresses.Length; i++)
            {
                if (mattresses[i] == null) continue;
                mattressPos0[i] = mattresses[i].localPosition;
                mattressRot0[i] = mattresses[i].localRotation;
            }

            if (wardrobeDoor != null)
            {
                doorPos0 = wardrobeDoor.position;
                doorRot0 = wardrobeDoor.rotation;
                doorPivot = wardrobeHinge != null ? wardrobeHinge.position : doorPos0;
                doorAxis = wardrobeHinge != null ? wardrobeHinge.up : wardrobeDoor.up;
            }

            if (lockBolt != null)
                lockPos0 = lockBolt.localPosition;

            if (lockLight != null)
                lockLight.enabled = false;
        }

        // ============================================================
        // UnityEvent에 연결하는 공개 함수들
        // ============================================================
        public void PlayBlanket()
        {
            Restart(ref blanketCo, BlanketRoutine());
        }

        public void PlayWardrobe()
        {
            wardrobePlayed = true;
            Restart(ref wardrobeCo, WardrobeRoutine());
        }

        public void PlayMattress()
        {
            mattressPlayed = true;
            Restart(ref mattressCo, MattressRoutine());
        }

        public void PlayLockRelease()
        {
            lockPlayed = true;
            Restart(ref lockCo, LockRoutine());
        }

        // 지속 상태 적용 (UnityEvent<bool> → Dynamic bool 함수로 연결)
        // true일 때만 처리: 연출이 안 재생된 상태(중간 접속)면 최종 모습으로 맞춘다.
        public void StateWardrobe(bool done)
        {
            if (done) StartCoroutine(SnapIfNotPlayed(() => wardrobePlayed, () => SetDoorAngle(wardrobeOpenAngle)));
        }

        public void StateMattress(bool done)
        {
            // 일정 시간 뒤 복귀하는 설정이면 복원할 상태가 없다
            if (done && mattressHold <= 0f)
                StartCoroutine(SnapIfNotPlayed(() => mattressPlayed, () => ApplyMattress(1f)));
        }

        public void StateLockRelease(bool done)
        {
            if (done) StartCoroutine(SnapIfNotPlayed(() => lockPlayed, SnapLockReleased));
        }

        // ============================================================
        // 1) 이불
        // ============================================================
        private IEnumerator BlanketRoutine()
        {
            onBlanketPlay.Invoke();
            ResetBlankets();                       // 재실행되어도 항상 원래 위치에서 시작

            float t = 0f;
            while (t < blanketDuration)
            {
                t += Time.deltaTime;
                float n = Mathf.Clamp01(t / blanketDuration);

                // envelope: 0 → 1 → 0 (천천히 시작해서 커졌다가 잦아든다)
                float envelope = Mathf.Sin(n * Mathf.PI);

                for (int i = 0; i < blankets.Length; i++)
                {
                    Transform b = blankets[i];
                    if (b == null) continue;

                    // 이불마다 위상을 달리해서 똑같이 움직이지 않게 한다
                    float wave = Mathf.Sin(n * Mathf.PI * 2f * blanketWaves + i * 1.3f);
                    float up = envelope * (0.5f + 0.5f * wave);   // 위로만 들썩이도록 0~1

                    b.localPosition = blanketPos0[i]
                        + ToLocal(b, Vector3.up * (blanketLift * up))
                        + Vector3.right * (blanketSlide * envelope * wave);
                    b.localRotation = blanketRot0[i] * Quaternion.Euler(0f, 0f, blanketTilt * envelope * wave);
                }

                yield return null;
            }

            ResetBlankets();
        }

        private void ResetBlankets()
        {
            for (int i = 0; i < blankets.Length; i++)
            {
                if (blankets[i] == null) continue;
                blankets[i].localPosition = blanketPos0[i];
                blankets[i].localRotation = blanketRot0[i];
            }
        }

        // ============================================================
        // 2) 옷장 문
        // ============================================================
        private IEnumerator WardrobeRoutine()
        {
            if (wardrobeDelay > 0f)
                yield return new WaitForSeconds(wardrobeDelay);

            onWardrobePlay.Invoke();
            PlaySound(wardrobeAudio, wardrobeCreak);

            if (wardrobeDoor == null) yield break;

            float t = 0f;
            while (t < wardrobeDuration)
            {
                t += Time.deltaTime;
                float e = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / wardrobeDuration));
                SetDoorAngle(wardrobeOpenAngle * e);
                yield return null;
            }

            SetDoorAngle(wardrobeOpenAngle);
        }

        // 경첩(pivot)을 중심으로 문을 angle만큼 회전. 문의 부모가 움직이지 않는다고 가정한다.
        private void SetDoorAngle(float angle)
        {
            if (wardrobeDoor == null) return;

            Quaternion q = Quaternion.AngleAxis(angle, doorAxis);
            wardrobeDoor.position = doorPivot + q * (doorPos0 - doorPivot);
            wardrobeDoor.rotation = q * doorRot0;
        }

        // ============================================================
        // 3) 매트리스
        // ============================================================
        private IEnumerator MattressRoutine()
        {
            onMattressPlay.Invoke();

            float t = 0f;
            while (t < mattressDuration)
            {
                t += Time.deltaTime;
                float n = Mathf.Clamp01(t / mattressDuration);

                // ease-out + 살짝 출렁임 (앉을 때 푹 꺼졌다가 되튀는 느낌)
                float e = 1f - Mathf.Pow(1f - n, 3f);
                e += Mathf.Sin(n * Mathf.PI * 2.5f) * (1f - n) * 0.12f;

                ApplyMattress(e);
                yield return null;
            }

            ApplyMattress(1f);

            if (mattressHold > 0f)
            {
                yield return new WaitForSeconds(mattressHold);

                const float backTime = 2f;
                t = 0f;
                while (t < backTime)
                {
                    t += Time.deltaTime;
                    ApplyMattress(1f - Mathf.SmoothStep(0f, 1f, t / backTime));
                    yield return null;
                }

                ApplyMattress(0f);
            }
        }

        // e: 0 = 원래 상태, 1 = 완전히 내려앉은 상태 (모든 매트리스에 적용)
        private void ApplyMattress(float e)
        {
            for (int i = 0; i < mattresses.Length; i++)
            {
                Transform m = mattresses[i];
                if (m == null) continue;

                m.localPosition = mattressPos0[i] + ToLocal(m, Vector3.down * mattressSink) * e;
                m.localRotation = mattressRot0[i] * Quaternion.AngleAxis(mattressTilt * e, mattressTiltAxis);
            }
        }

        // ============================================================
        // 4) 잠금장치 해제
        // ============================================================
        private IEnumerator LockRoutine()
        {
            if (lockDelay > 0f)
                yield return new WaitForSeconds(lockDelay);

            onLockPlay.Invoke();
            PlaySound(lockAudio, lockClip);

            if (lockLight != null)
                StartCoroutine(LightFlash());

            if (lockBolt == null) yield break;

            // (1) 덜컹: 풀리기 직전에 걸쇠가 떨린다
            Quaternion r0 = lockBolt.localRotation;
            float t = 0f;
            while (t < lockShakeTime)
            {
                t += Time.deltaTime;
                float decay = 1f - Mathf.Clamp01(t / lockShakeTime);
                float s = Mathf.Sin(t * 60f) * decay;
                lockBolt.localRotation = r0 * Quaternion.Euler(0f, 0f, s * lockShakeAngle);
                yield return null;
            }
            lockBolt.localRotation = r0;

            // (2) 빗장이 빠진다
            t = 0f;
            while (t < lockSlideTime)
            {
                t += Time.deltaTime;
                float e = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / lockSlideTime));
                lockBolt.localPosition = Vector3.Lerp(lockPos0, lockPos0 + lockSlideLocal, e);
                yield return null;
            }

            lockBolt.localPosition = lockPos0 + lockSlideLocal;
        }

        private IEnumerator LightFlash()
        {
            const float duration = 0.6f;
            lockLight.enabled = true;

            float t = 0f;
            while (t < duration)
            {
                t += Time.deltaTime;
                lockLight.intensity = lockLightPeak * Mathf.Sin(Mathf.Clamp01(t / duration) * Mathf.PI);
                yield return null;
            }

            lockLight.enabled = false;
        }

        private void SnapLockReleased()
        {
            if (lockBolt != null)
                lockBolt.localPosition = lockPos0 + lockSlideLocal;
        }

        // ============================================================
        // 공통 도우미
        // ============================================================
        private void Restart(ref Coroutine slot, IEnumerator routine)
        {
            if (slot != null)
                StopCoroutine(slot);

            slot = StartCoroutine(routine);
        }

        // 월드 방향 벡터를 부모(local) 공간으로 변환 (모델이 회전/스케일된 경우도 올바르게)
        private static Vector3 ToLocal(Transform t, Vector3 worldVector)
        {
            return t.parent != null ? t.parent.InverseTransformVector(worldVector) : worldVector;
        }

        private static void PlaySound(AudioSource source, AudioClip clip)
        {
            if (source != null && clip != null)
                source.PlayOneShot(clip);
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
        // 에디터 테스트용 (컴포넌트 제목 줄 우클릭). 퀘스트 없이 연출만 확인할 때 사용
        // ============================================================
        [ContextMenu("테스트/1 이불")] private void TestBlanket() => PlayBlanket();
        [ContextMenu("테스트/2 옷장")] private void TestWardrobe() => PlayWardrobe();
        [ContextMenu("테스트/3 매트리스")] private void TestMattress() => PlayMattress();
        [ContextMenu("테스트/4 잠금 해제")] private void TestLock() => PlayLockRelease();

        [ContextMenu("테스트/전체 초기화")]
        private void ResetAll()
        {
            StopAllCoroutines();
            blanketCo = wardrobeCo = mattressCo = lockCo = null;
            wardrobePlayed = mattressPlayed = lockPlayed = false;

            ResetBlankets();
            SetDoorAngle(0f);
            ApplyMattress(0f);

            if (lockBolt != null)
                lockBolt.localPosition = lockPos0;

            if (lockLight != null)
                lockLight.enabled = false;
        }
    }
}