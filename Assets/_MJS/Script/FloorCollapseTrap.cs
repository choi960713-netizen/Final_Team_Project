using UnityEngine;

namespace MJS
{
    public class FloorCollapseTrap : Trap
    {
        [Header("Floor")]
        [SerializeField] private Collider floorCollider;   // 바닥 콜라이더
        [SerializeField] private Transform visual;         // 메쉬 (흔들림, 낙하, 복귀 연출 담당)

        [Header("Warning Shake")]
        [SerializeField, Min(0f), Tooltip("전조 때 메쉬가 떨리는 크기 (m)")]
        private float shakeAmplitude = 0.05f;
        [SerializeField, Min(0f), Tooltip("클수록 빠르게 떨림")]
        private float shakeFrequency = 25f;

        [Header("Collapse")]
        [SerializeField, Min(0f), Tooltip("메쉬가 아래로 떨어지는 거리 (m)")]
        private float fallDistance = 4f;
        [SerializeField, Min(0f), Tooltip("메쉬가 떨어지는 데 걸리는 시간 (초). 무너져 있는 총 시간은 activeTime")]
        private float fallDuration = 0.5f;

        [Header("Return")]
        [SerializeField, Min(0f), Tooltip("무너진 뒤 원위치로 올라오는 속도 (m/s)")]
        private float returnSpeed = 2f;

        private Vector3 visualStartLocalPosition;
        private Vector3 visualBaseLocalPosition;   // 흔들림을 뺀 메쉬의 기준 위치
        protected override bool CanTrigger => visualBaseLocalPosition == visualStartLocalPosition;
        private void Awake()
        {
            if (visual == null) return;

            visualStartLocalPosition = visual.localPosition;
            visualBaseLocalPosition = visualStartLocalPosition;
        }

        // 모든 피어가 매 틱: 메쉬의 기준 위치 계산 + 콜라이더 켜고 끄기
        protected override void OnStateTick(TrapState state)
        {
            if (visual == null || floorCollider == null) return;

            if (state == TrapState.Active)
            {
                // 발동 중: 아래로 낙하
                visualBaseLocalPosition =
                    visualStartLocalPosition + Vector3.down * (fallDistance * GetFallProgress());
            }
            else
            {
                // 그 외: 원위치로 천천히 복귀
                visualBaseLocalPosition = Vector3.MoveTowards(
                    visualBaseLocalPosition,
                    visualStartLocalPosition,
                    returnSpeed * Runner.DeltaTime
                );
            }

            // 완전히 돌아온 뒤에만 바닥 콜라이더를 켬 (올라오는 도중에 플레이어를 밀지 않도록)
            bool returned = visualBaseLocalPosition == visualStartLocalPosition;
            bool shouldBeSolid = state != TrapState.Active && returned;

            if (floorCollider.enabled != shouldBeSolid)
                floorCollider.enabled = shouldBeSolid;
        }

        // 매 프레임: 기준 위치에 전조 흔들림만 더해서 표시
        public override void Render()
        {
            if (visual == null) return;

            Vector3 localPosition = visualBaseLocalPosition;

            if (State == TrapState.Warning)
                localPosition += GetShakeOffset();

            visual.localPosition = localPosition;
        }

        private Vector3 GetShakeOffset()
        {
            float w = Time.time * shakeFrequency;

            return new Vector3(
                Mathf.Sin(w),
                Mathf.Sin(w * 1.3f + 1f),
                Mathf.Sin(w * 0.7f + 2f)
            ) * shakeAmplitude;
        }

        // 발동 후 경과 시간 기준 낙하 진행률 (0~1)
        private float GetFallProgress()
        {
            if (fallDuration <= 0f) return 1f;

            float elapsed = ActiveProgress * ActiveTime;

            return Mathf.Clamp01(elapsed / fallDuration);
        }

        protected override void OnWarningStart() { }
        protected override void OnActivate() { }
        protected override void OnFinished() { }
    }
}