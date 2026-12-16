using System.Collections.Generic;
using UnityEngine;
using KTS;

namespace MJS
{
    public class WallPushTrap : Trap
    {
        [Header("Wall")]
        [SerializeField] private Transform wall;
        [SerializeField, Min(0f)] private float pushDistance = 3f;
        [SerializeField, Min(0f), Tooltip("벽이 튀어나오는 속도 (m/s). activeTime은 pushDistance ÷ wallSpeed 이상이어야 끝까지 나옴")]
        private float wallSpeed = 8f;

        [Header("Warning Shake")]
        [SerializeField, Min(0f), Tooltip("전조 때 벽이 떨리는 크기 (m)")]
        private float shakeAmplitude = 0.05f;
        [SerializeField, Min(0f), Tooltip("클수록 빠르게 떨림")]
        private float shakeFrequency = 25f;

        [Header("Knockback")]
        [SerializeField, Min(0f)] private float knockbackMultiplier = 1.5f;
        [SerializeField, Min(0f)] private float upwardForce = 5f;

        [Header("Return")]
        [SerializeField, Min(0f)] private float returnSpeed = 3f;

        private Vector3 wallStartLocalPosition;
        private Vector3 wallBasePosition;   // 흔들림을 뺀 벽의 기준 위치
        private Collider wallCollider;

        // 이번 발동에서 이미 넉백된 플레이어
        private readonly HashSet<PlayerMovement> knockedPlayers = new();

        // GetComponentsInChildren 결과를 재사용 (매 틱 새 배열 할당 방지)
        private readonly List<Collider> playerColliderBuffer = new();
        protected override bool CanTrigger => wall == null || wallBasePosition == transform.TransformPoint(wallStartLocalPosition);
        private void Awake()
        {
            if (wall == null) return;

            wallStartLocalPosition = wall.localPosition;
            wallBasePosition = wall.position;
            wallCollider = wall.GetComponentInChildren<Collider>(true);
        }

        // 벽이 밀려나는 방향 (이 오브젝트의 오른쪽을 XZ 평면에 투영)
        private Vector3 GetPushDirection()
        {
            Vector3 dir = transform.right;
            dir.y = 0f;

            if (dir.sqrMagnitude < 0.0001f)
                return Vector3.zero;

            return dir.normalized;
        }

        // 모든 피어가 매 틱 호출
        protected override void OnStateTick(TrapState state)
        {
            if (wall == null) return;

            Vector3 startWorld = transform.TransformPoint(wallStartLocalPosition);

            if (state == TrapState.Active)
                TickActive(startWorld);
            else
                TickRest(state, startWorld);
        }

        // 발동 중: 벽 전진 + 호스트의 넉백 판정
        private void TickActive(Vector3 startWorld)
        {
            Vector3 dir = GetPushDirection();

            float elapsed = ActiveProgress * ActiveTime;
            float travelled = wallSpeed * elapsed;

            wallBasePosition = startWorld + dir * Mathf.Min(travelled, pushDistance);
            MoveWallTo(wallBasePosition);

            // 넉백 판정은 호스트만
            if (!HasStateAuthority || wallCollider == null) return;

            // 벽이 최대 거리에 도달해 멈췄으면 더 이상 넉백하지 않음
            if (travelled >= pushDistance) return;

            ApplyKnockback(dir);
        }

        // 대기/전조 중: 시작점으로 복귀 + 전조 때는 흔들림
        private void TickRest(TrapState state, Vector3 startWorld)
        {
            // 기준 위치를 시작점으로 복귀
            if (wallBasePosition != startWorld)
            {
                wallBasePosition = Vector3.MoveTowards(
                    wallBasePosition,
                    startWorld,
                    returnSpeed * Runner.DeltaTime
                );
            }

            Vector3 target = wallBasePosition;

            if (state == TrapState.Warning)
                target += GetShakeOffset();

            MoveWallTo(target);
        }

        // 전조 흔들림 (틱 기반이라 모든 피어가 같은 값)
        private Vector3 GetShakeOffset()
        {
            float t = (int)Runner.Tick * Runner.DeltaTime;
            float w = t * shakeFrequency;

            return new Vector3(
                Mathf.Sin(w),
                Mathf.Sin(w * 1.3f + 1f),
                Mathf.Sin(w * 0.7f + 2f)
            ) * shakeAmplitude;
        }

        // 위치가 실제로 바뀔 때만 이동하고 물리 동기화
        private void MoveWallTo(Vector3 position)
        {
            if (wall.position == position) return;

            wall.position = position;
            Physics.SyncTransforms();
        }

        // 영역 안에서 벽에 닿은 플레이어를 설계된 벽 속도 기준으로 넉백
        private void ApplyKnockback(Vector3 dir)
        {
            int count = FindPlayersInside();

            for (int i = 0; i < count; i++)
            {
                PlayerMovement player = PlayersInside[i];

                if (player == null || knockedPlayers.Contains(player))
                    continue;

                if (!IsTouchingWall(player))
                    continue;

                Vector3 knockbackVelocity = dir * wallSpeed * knockbackMultiplier;
                knockbackVelocity.y = upwardForce;

                player.ApplyWallKnockback(knockbackVelocity);

                knockedPlayers.Add(player);
            }
        }

        private bool IsTouchingWall(PlayerMovement player)
        {
            player.GetComponentsInChildren(playerColliderBuffer);

            foreach (Collider col in playerColliderBuffer)
            {
                if (col == null || col.isTrigger)
                    continue;

                if (wallCollider.bounds.Intersects(col.bounds))
                    return true;
            }

            return false;
        }

        protected override void OnWarningStart() { }

        // 호스트에서만 호출: 발동 순간에 들고 있던 상자를 떨어뜨림
        protected override void OnActivate()
        {
            knockedPlayers.Clear();

            int count = FindPlayersInside();

            for (int i = 0; i < count; i++)
            {
                PlayerInteraction interaction =
                    PlayersInside[i].GetComponent<PlayerInteraction>();

                CarryableItem item =
                    interaction != null ? interaction.HeldCarryable : null;

                if (item != null)
                    item.BeginDrop(true);
            }
        }

        protected override void OnFinished()
        {
            knockedPlayers.Clear();
        }
    }
}