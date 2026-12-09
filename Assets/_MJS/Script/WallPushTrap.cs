using UnityEngine;
using KTS;

namespace MJS
{
    public class WallPushTrap : Trap
    {
        [Header("Wall")]
        [SerializeField] private Transform wall;                    // 움직이는 벽 (메쉬 + 단단한 콜라이더, 자식 오브젝트)
        [SerializeField, Min(0f)] private float pushDistance = 3f;  // 벽이 튀어나오는 거리
        [SerializeField, Min(0f)] private float wallSpeed = 8f;     // 속도용 필드

        private Vector3 wallStartLocalPosition;

        private void Awake()
        {
            if (wall != null)
                wallStartLocalPosition = wall.localPosition;
        }

        // 이 오브젝트의 오른쪽 방향을 XZ 평면에 투영한 단위 벡터
        private Vector3 GetPushDirection()
        {
            Vector3 dir = transform.right;
            dir.y = 0f;

            if (dir.sqrMagnitude < 0.0001f) return Vector3.zero;

            return dir.normalized;
        }

        // 모든 피어가 매 틱 호출: 벽 위치를 State/타이머 진행률로 계산
        protected override void OnStateTick(TrapState state)
        {
            float elapsed = ActiveProgress * ActiveTime;                    // 발동 후 경과 시간(초)
            float distance = Mathf.Min(wallSpeed * elapsed, pushDistance);  // 최대 거리까지만
            if (wall == null) return;

            Vector3 startWorld = transform.TransformPoint(wallStartLocalPosition);
            Vector3 targetPosition = startWorld + GetPushDirection() * distance;

            if (wall.position == targetPosition) return;

            wall.position = targetPosition;

            // KCC의 충돌 검사가 벽의 새 위치를 보도록 동기화
            Physics.SyncTransforms();
        }

        // 호스트에서만 호출됨: 발동 순간에 들고 있던 상자를 떨어뜨림
        protected override void OnActivate()
        {
            int count = FindPlayersInside();

            for (int i = 0; i < count; i++)
            {
                PlayerInteraction interaction = PlayersInside[i].GetComponent<PlayerInteraction>();
                CarryableItem item = interaction != null ? interaction.HeldCarryable : null;

                // 놓기 + 내구도 감소 (대형은 양쪽 운반자 모두 해제됨)
                if (item != null)
                    item.BeginDrop(true);
            }
        }

        protected override void OnWarningStart() { }
        protected override void OnFinished() { }
    }
}