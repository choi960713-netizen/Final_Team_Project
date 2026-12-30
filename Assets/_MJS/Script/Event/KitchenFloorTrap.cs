using Fusion;
using UnityEngine;

namespace MJS
{
    /// <summary>
    /// [MJS] 동관 주방 소음 함정 - 바닥 유리조각 / 바닥 식기 (같은 스크립트, 프리셋만 다르게 사용).
    /// Trap(부모)을 상속: 영역(BoxCollider, Is Trigger) 안에 플레이어가 들어오면
    /// Idle -> Warning -> Active 로 바뀌고, Active 진입 시 팀원(정선)의 소음 감지가 자동으로 잡는다.
    /// 그래서 ReportKitchenTrap 을 따로 호출하지 않는다. (중복 보고 방지)
    ///
    /// Inspector 권장값 (부모 Trap 필드):
    ///   Warning Time = 0   (밟자마자 소리)
    ///   Active Time  = 2   (발동 후 재발동 대기. 소음이 연속으로 터지는 것 방지)
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class KitchenFloorTrap : Trap
    {
        [Header("한 번만 발동?")]
        [Tooltip("유리조각은 밟으면 부서져서 1회용, 식기는 다시 건드려도 소리가 나게 하려면 끄기")]
        [SerializeField] private bool consumeOnTrigger = true;

        [Header("소리 (각 피어에서 로컬 재생, 3D 소리 권장)")]
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip[] clips;
        [Range(0f, 1f)][SerializeField] private float volume = 1f;

        [Header("소모 후 시각 (선택)")]
        [Tooltip("소모되면 숨길 것 (온전한 유리조각/식기)")]
        [SerializeField] private GameObject[] hideWhenSpent;
        [Tooltip("소모되면 보일 것 (부서진 조각/흩어진 식기)")]
        [SerializeField] private GameObject[] showWhenSpent;

        [Header("발동 시 식기 튕김 (선택)")]
        [SerializeField] private Transform[] kickTargets;
        [SerializeField] private float kickDistance = 0.15f;
        [SerializeField] private float kickAngle = 25f;
        [SerializeField] private float kickDuration = 0.25f;

        [Networked] private NetworkBool Spent { get; set; }

        // 소모됐으면 더 이상 발동하지 않음
        protected override bool CanTrigger => !Spent;

        private TrapState lastState = TrapState.Idle;
        private int shownSpent = -1;
        private float kickStart = -999f;
        private Vector3[] kickPos; private Quaternion[] kickRot; private Vector3[] kickDir;

        private void Awake()
        {
            var box = GetComponent<BoxCollider>();
            if (!box.isTrigger) Debug.LogWarning($"[{name}] 영역 BoxCollider 는 Is Trigger 를 켜야 플레이어 이동을 막지 않습니다.");

            int n = kickTargets != null ? kickTargets.Length : 0;
            kickPos = new Vector3[n]; kickRot = new Quaternion[n]; kickDir = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                if (!kickTargets[i]) continue;
                kickPos[i] = kickTargets[i].localPosition;
                kickRot[i] = kickTargets[i].localRotation;
                Vector2 r = UnityEngine.Random.insideUnitCircle.normalized;
                kickDir[i] = new Vector3(r.x, 0f, r.y);
            }
        }

        // 호스트 전용 콜백들
        protected override void OnWarningStart() { }
        protected override void OnActivate() { }
        protected override void OnFinished()
        {
            if (consumeOnTrigger) Spent = true;
        }

        // 시각/소리는 FUN(재시뮬레이션 있음)이 아니라 Render 에서, 상태가 바뀐 순간 한 번만
        public override void Render()
        {
            TrapState s = State;
            if (s == TrapState.Active && lastState != TrapState.Active) OnActiveLocal();
            lastState = s;

            int want = Spent ? 1 : 0;
            if (want != shownSpent)
            {
                shownSpent = want;
                foreach (var g in hideWhenSpent) if (g) g.SetActive(want == 0);
                foreach (var g in showWhenSpent) if (g) g.SetActive(want == 1);
            }

            AnimateKick();
        }

        private void OnActiveLocal()
        {
            if (audioSource && clips != null && clips.Length > 0)
                audioSource.PlayOneShot(clips[UnityEngine.Random.Range(0, clips.Length)], volume);
            kickStart = Time.time;
        }

        private void AnimateKick()
        {
            if (kickTargets == null || kickTargets.Length == 0) return;
            float t = (Time.time - kickStart) / Mathf.Max(0.01f, kickDuration);
            if (t > 1.05f) return;
            float k = Mathf.Clamp01(t);
            float ease = 1f - (1f - k) * (1f - k);   // 빠르게 튕기고 멈춤
            for (int i = 0; i < kickTargets.Length; i++)
            {
                if (!kickTargets[i]) continue;
                kickTargets[i].localPosition = kickPos[i] + kickDir[i] * kickDistance * ease;
                kickTargets[i].localRotation = kickRot[i] * Quaternion.Euler(0f, kickAngle * ease * (i % 2 == 0 ? 1 : -1), 0f);
            }
        }

        [ContextMenu("테스트/소리+연출만 재생 (로컬)")]
        private void TestLocal() { OnActiveLocal(); }
    }
}
