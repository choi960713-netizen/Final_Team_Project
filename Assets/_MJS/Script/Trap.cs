
using Fusion;
using UnityEngine;
using KTS;

namespace MJS
{
    // 모든 함정의 공통 부모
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

        // 자식이 "아직 발동하면 안 되는 상태"일 때 false를 반환 (예: 복귀 중)
        protected virtual bool CanTrigger => true;
        private BoxCollider area;
        private readonly Collider[] hits = new Collider[16];

        protected readonly PlayerMovement[] PlayersInside = new PlayerMovement[8];

        // 발동 진행률 0~1
        protected float ActiveProgress
        {
            get
            {
                if (State != TrapState.Active)
                    return 0f;

                if (activeTime <= 0f)
                    return 1f;

                float? remaining = TrapTimer.RemainingTime(Runner);

                if (remaining == null)
                    return 1f;

                return Mathf.Clamp01(1f - remaining.Value / activeTime);
            }
        }

        protected float ActiveTime => activeTime;

        // 영역 안 플레이어 검색
        protected int FindPlayersInside()
        {
            if (area == null)
                area = GetComponent<BoxCollider>();

            Transform t = area.transform;
            Vector3 center = t.TransformPoint(area.center);

            Vector3 scale = t.lossyScale;

            Vector3 halfExtents = Vector3.Scale(
                area.size,
                new Vector3(
                    Mathf.Abs(scale.x),
                    Mathf.Abs(scale.y),
                    Mathf.Abs(scale.z)
                )
            ) * 0.5f;

            int count = gameObject.scene.GetPhysicsScene().OverlapBox(
                center,
                halfExtents,
                hits,
                t.rotation,
                playerMask,
                QueryTriggerInteraction.Collide
            );

            int found = 0;

            for (int i = 0; i < count; i++)
            {
                if (hits[i] == null)
                    continue;

                PlayerMovement player =
                    hits[i].GetComponentInParent<PlayerMovement>();

                if (player == null)
                    continue;

                // 중복 플레이어 제거
                bool duplicated = false;

                for (int j = 0; j < found; j++)
                {
                    if (PlayersInside[j] == player)
                    {
                        duplicated = true;
                        break;
                    }
                }

                if (duplicated)
                    continue;

                if (found >= PlayersInside.Length)
                    break;

                PlayersInside[found++] = player;
            }

            return found;
        }

        public override void FixedUpdateNetwork()
        {
            // 상태 판단은 호스트만
            if (HasStateAuthority)
                UpdateState();

            // 모든 피어가 상태를 보고 처리
            OnStateTick(State);
        }

        private void UpdateState()
        {
            switch (State)
            {
                case TrapState.Idle:

                    if (CanTrigger && FindPlayersInside() > 0)
                    {
                        State = TrapState.Warning;

                        TrapTimer = TickTimer.CreateFromSeconds(
                            Runner,
                            warningTime
                        );

                        Debug.Log($"[{name}] Idle -> Warning");

                        OnWarningStart();
                    }

                    break;

                case TrapState.Warning:

                    if (TrapTimer.Expired(Runner))
                    {
                        State = TrapState.Active;

                        TrapTimer = TickTimer.CreateFromSeconds(
                            Runner,
                            activeTime
                        );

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

        // 모든 피어에서 호출
        protected virtual void OnStateTick(TrapState state) { }

        // 호스트에서만 호출
        protected abstract void OnWarningStart();

        protected abstract void OnActivate();

        protected abstract void OnFinished();
    }
}
