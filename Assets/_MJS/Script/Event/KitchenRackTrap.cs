using UnityEngine;

namespace MJS
{
    /// <summary>
    /// [MJS] 동관 주방 소음 함정 - 식기 걸이 충돌.
    /// 걸이 주변 영역(BoxCollider, Is Trigger)에 플레이어가 부딪히면(들어오면)
    /// 걸이가 흔들리며 달그락 소리 -> Active 진입 시 팀원 소음 감지가 자동 처리.
    /// 반복 발동 가능 (Active Time = 재발동 대기).
    ///
    /// Inspector 권장값 (부모 Trap): Warning Time = 0, Active Time = 3
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class KitchenRackTrap : Trap
    {
        [Header("흔들리는 걸이 (자식 모델 권장)")]
        [SerializeField] private Transform rack;
        [SerializeField] private Vector3 swingAxis = new Vector3(0f, 0f, 1f);  // 로컬 회전축
        [SerializeField] private float swingAngle = 12f;
        [SerializeField] private float swingFrequency = 6f;       // 초당 왕복 횟수
        [SerializeField] private float swingDuration = 1.5f;      // 점점 잦아드는 시간

        [Header("매달린 식기 (걸이와 함께 흔들며 따로 더 달랑거림, 선택)")]
        [SerializeField] private Transform[] hangingWares;
        [SerializeField] private float wareExtraAngle = 15f;

        [Header("소리 (각 피어에서 로컬 재생)")]
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip[] clips;
        [Range(0f, 1f)][SerializeField] private float volume = 1f;

        private TrapState lastState = TrapState.Idle;
        private float swingStart = -999f;
        private Quaternion rackRot;
        private Quaternion[] wareRot;

        private void Awake()
        {
            var box = GetComponent<BoxCollider>();
            if (!box.isTrigger) Debug.LogWarning($"[{name}] 영역 BoxCollider 는 Is Trigger 를 켜세요.");
            if (rack) rackRot = rack.localRotation;
            int n = hangingWares != null ? hangingWares.Length : 0;
            wareRot = new Quaternion[n];
            for (int i = 0; i < n; i++) if (hangingWares[i]) wareRot[i] = hangingWares[i].localRotation;
        }

        protected override void OnWarningStart() { }
        protected override void OnActivate() { }
        protected override void OnFinished() { }

        public override void Render()
        {
            TrapState s = State;
            if (s == TrapState.Active && lastState != TrapState.Active) PlayLocal();
            lastState = s;
            AnimateSwing();
        }

        private void PlayLocal()
        {
            swingStart = Time.time;
            if (audioSource && clips != null && clips.Length > 0)
                audioSource.PlayOneShot(clips[UnityEngine.Random.Range(0, clips.Length)], volume);
        }

        private void AnimateSwing()
        {
            float t = (Time.time - swingStart) / Mathf.Max(0.01f, swingDuration);
            if (t > 1f)
            {
                if (t < 1.2f)   // 끝나고 원위치 보정 1회
                {
                    if (rack) rack.localRotation = rackRot;
                    for (int i = 0; i < wareRot.Length; i++) if (hangingWares[i]) hangingWares[i].localRotation = wareRot[i];
                }
                return;
            }
            float damp = (1f - t) * (1f - t);
            float wave = Mathf.Sin(t * swingDuration * swingFrequency * Mathf.PI * 2f) * damp;
            if (rack) rack.localRotation = rackRot * Quaternion.AngleAxis(wave * swingAngle, swingAxis.normalized);
            for (int i = 0; i < hangingWares.Length; i++)
            {
                if (!hangingWares[i]) continue;
                float w = Mathf.Sin(t * swingDuration * swingFrequency * Mathf.PI * 2f + 1.3f + i) * damp;
                hangingWares[i].localRotation = wareRot[i] * Quaternion.AngleAxis(w * wareExtraAngle, swingAxis.normalized);
            }
        }

        [ContextMenu("테스트/소리+흔들림만 재생 (로컬)")]
        private void TestLocal() { PlayLocal(); }
    }
}
