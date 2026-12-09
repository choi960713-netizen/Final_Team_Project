using Fusion;
using UnityEngine;
using KTS;

namespace MJS
{
    // 모든 함정의 공통 부모. 자식은 "전조/발동 때 무엇을 할지"만 구현한다.
    [RequireComponent(typeof(BoxCollider))]
    public abstract class Trap : NetworkBehaviour
    {
        public enum TrapState { Idle, Warning, Active }

        [Header("Timing")]
        [SerializeField, Min(0f)] private float warningTime = 2f;
        [SerializeField, Min(0f)] private float activeTime = 1f;

        [Header("Detection")]
        [SerializeField] private LayerMask playerMask = ~0;

        [Networked] public TrapState State { get; private set; }
        [Networked] private TickTimer TrapTimer { get; set; }

        private BoxCollider area;
        private readonly Collider[] hits = new Collider[16];

        // FindPlayersInside()가 채워주는 영역 안 플레이어 목록 (중복 제거됨)
        protected readonly PlayerMovement[] PlayersInside = new PlayerMovement[8];

        // 발동 진행률 0~1 (Active가 아니면 0). 타이머 기반이라 모든 피어가 같은 값을 얻는다.
        protected float ActiveProgress
        {
            get
            {
                if (State != TrapState.Active) return 0f;
                if (activeTime <= 0f) return 1f;

                float? remaining = TrapTimer.RemainingTime(Runner);
                if (remaining == null) return 1f;

                return Mathf.Clamp01(1f - remaining.Value / activeTime);
            }
        }

        protected float ActiveTime => activeTime;

        // 영역 안 플레이어를 찾아 PlayersInside에 채우고 인원 수를 반환
        protected int FindPlayersInside()
        {
            if (area == null) area = GetComponent<BoxCollider>();

            Transform t = area.transform;
            Vector3 center = t.TransformPoint(area.center);

            Vector3 scale = t.lossyScale;
            Vector3 halfExtents = Vector3.Scale(
                area.size,
                new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z))) * 0.5f;

            int count = gameObject.scene.GetPhysicsScene().OverlapBox(
                center, halfExtents, hits, t.rotation, playerMask, QueryTriggerInteraction.Collide);

            int found = 0;

            for (int i = 0; i < count; i++)
            {
                if (hits[i] == null) continue;

                // 콜라이더가 자식(KCCCollider)에 있으므로 부모에서 플레이어를 찾는다
                PlayerMovement player = hits[i].GetComponentInParent<PlayerMovement>();
                if (player == null) continue;

                // 한 명이 여러 콜라이더로 걸릴 수 있으므로 중복 제거
                bool duplicated = false;
                for (int j = 0; j < found; j++)
                {
                    if (PlayersInside[j] == player) { duplicated = true; break; }
                }
                if (duplicated) continue;

                if (found >= PlayersInside.Length) break;

                PlayersInside[found++] = player;
            }

            return found;
        }

        public override void FixedUpdateNetwork()
        {
            // 상태 판단은 호스트만
            if (HasStateAuthority)
                UpdateState();

            // 모든 피어가 매 틱 State를 보고 처리 (벽 이동, 플레이어 밀기 등)
            OnStateTick(State);
        }

        private void UpdateState()
        {
            switch (State)
            {
                case TrapState.Idle:
                    if (FindPlayersInside() > 0)
                    {
                        State = TrapState.Warning;
                        TrapTimer = TickTimer.CreateFromSeconds(Runner, warningTime);
                        Debug.Log($"[{name}] Idle -> Warning");
                        OnWarningStart();
                    }
                    break;

                case TrapState.Warning:
                    if (TrapTimer.Expired(Runner))
                    {
                        State = TrapState.Active;
                        TrapTimer = TickTimer.CreateFromSeconds(Runner, activeTime);
                        Debug.Log($"[{name}] Warning -> Active");
                        OnActivate();
                    }
                    break;

                case TrapState.Active:
                    if (TrapTimer.Expired(Runner))
                    {
                        State = TrapState.Idle;
                        TrapTimer = TickTimer.None;
                        Debug.Log($"[{name}] Active -> Idle");
                        OnFinished();
                    }
                    break;
            }
        }

        // 모든 피어가 매 틱 호출. 자식이 필요할 때만 override
        protected virtual void OnStateTick(TrapState state) { }

        // 호스트에서만 호출되는 훅
        protected abstract void OnWarningStart();
        protected abstract void OnActivate();
        protected abstract void OnFinished();
    }
}