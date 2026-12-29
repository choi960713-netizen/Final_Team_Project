using System;
using Fusion;
using UnityEngine;
using UnityEngine.Events;
using KTS;

namespace MJS
{
    /// <summary>
    /// [MJS] 서관 6번: 항아리 파손 시스템.
    /// 항아리 오브젝트에 CarryableItem(Small) + 이 스크립트 + NetworkObject 를 함께 붙인다.
    /// 던지거나 떨어뜨려서 CarryableItem 내구도가 0이 되면(= IsBroken) 호스트가 파손 처리한다.
    ///  -> 팀원 코드(CarryableItem)는 수정하지 않고, 내구도만 감시한다.
    /// 파손 시: 온전한 모델 숨김, 파편 표시, 소리, 소음 이벤트, 스토리 이벤트(Vase.Broken)
    /// 외부에서 호출(집사 담당): CleanShards() 파편 치움 / Restore() 복구(재도전용)
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public class VaseBreakable : NetworkBehaviour
    {
        /// <summary>호스트에서만 발생. (위치, 소음 크기) - 귀신 AI가 구독해서 반응하게 할 수 있음.</summary>
        public static event Action<Vector3, float> VaseBroken;

        [Header("모델")]
        [SerializeField] private GameObject intactRoot;     // 온전한 항아리 모델(자식)
        [SerializeField] private GameObject shardsRoot;     // 파편 모음(자식, 기본 비활성)
        [Tooltip("파손 시 꺼 둘 이 오브젝트의 콜라이더들 (운반/충돌 방지). 비우면 자기 자신의 콜라이더")]
        [SerializeField] private Collider[] collidersToDisable;

        [Header("스토리 이벤트")]
        [SerializeField] private string brokenEventId = "Vase.Broken";
        [Tooltip("귀신이 들을 소음 반경(m)")]
        [SerializeField] private float noiseRadius = 20f;

        [Header("소리/효과 (선택)")]
        [SerializeField] private AudioSource breakSfx;
        [SerializeField] private ParticleSystem breakParticles;

        [Header("추가 연결 (선택)")]
        public UnityEvent onBroken;      // 모든 플레이어에서 1회
        public UnityEvent onCleaned;

        [Networked] public NetworkBool Shattered { get; private set; }
        [Networked] public NetworkBool Cleaned { get; private set; }

        private CarryableItem item;
        private TickTimer armTimer;
        private int shownState = -1;   // -1 미적용, 0 온전, 1 파손, 2 치워짐

        public override void Spawned()
        {
            item = GetComponent<CarryableItem>();
            if (HasStateAuthority) armTimer = TickTimer.CreateFromSeconds(Runner, 0.5f);
            if (shardsRoot) shardsRoot.SetActive(false);
            shownState = -1;
        }

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority || Shattered || item == null) return;
            if (!armTimer.Expired(Runner)) return;       // 스폰 직후 내구도 초기화 대기
            if (item.IsBroken) Break();
        }

        /// <summary>호스트 전용. 내구도와 상관없이 강제로 깨뜨림 (귀신 연출 등).</summary>
        public void Break()
        {
            if (!HasStateAuthority || Shattered) return;
            Shattered = true;
            Cleaned = false;
            RPC_BreakFx(transform.position);
            VaseBroken?.Invoke(transform.position, noiseRadius);

            var story = KTS.StoryQuestManager.For(Runner);
            if (story != null && !string.IsNullOrEmpty(brokenEventId)) story.TrySignal(brokenEventId, null);
        }

        /// <summary>호스트 전용. 파편 치우기 (집사 담당 호출).</summary>
        public void CleanShards()
        {
            if (!HasStateAuthority || !Shattered || Cleaned) return;
            Cleaned = true;
            RPC_CleanFx();
        }

        /// <summary>호스트 전용. 다시 온전한 상태로 (재도전/초기화).
        /// 주의: CarryableItem 내구도는 팀원 코드에서 private set 이라 되돌려지지 않으므로,
        /// 재도전은 항아리를 새로 스폰하는 쪽이 더 안전함.</summary>
        public void Restore()
        {
            if (!HasStateAuthority) return;
            Shattered = false; Cleaned = false;
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_BreakFx(Vector3 pos)
        {
            // 일회성 효과 (중간 접속자는 못 봐도 됨, 상태는 Render에서 복원)
            if (breakSfx) { breakSfx.transform.position = pos; breakSfx.Play(); }
            if (breakParticles) breakParticles.Play();
            onBroken?.Invoke();
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_CleanFx() { onCleaned?.Invoke(); }

        // 모든 피어에서 상태 -> 시각 반영 (중간 접속 복원 포함)
        public override void Render()
        {
            int want = !Shattered ? 0 : (Cleaned ? 2 : 1);
            if (want == shownState) return;
            shownState = want;

            if (intactRoot) intactRoot.SetActive(want == 0);
            if (shardsRoot) shardsRoot.SetActive(want == 1);

            Collider[] cols = (collidersToDisable != null && collidersToDisable.Length > 0)
                ? collidersToDisable : GetComponents<Collider>();
            foreach (var c in cols) if (c) c.enabled = (want == 0);
        }

        [ContextMenu("테스트/항아리 깨기 (Host, 플레이 중)")]
        private void TestBreak() { if (Object != null) Break(); }
        [ContextMenu("테스트/파편 치우기 (Host, 플레이 중)")]
        private void TestClean() { if (Object != null) CleanShards(); }
    }
}
