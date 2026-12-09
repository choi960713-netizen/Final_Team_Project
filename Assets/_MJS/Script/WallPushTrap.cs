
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
        [SerializeField, Min(0f)] private float wallSpeed = 8f;

        [Header("Knockback")]
        [SerializeField, Min(0f)] private float knockbackMultiplier = 1.5f;
        [SerializeField, Min(0f)] private float upwardForce = 5f;
        [Header("Return")]
        [SerializeField, Min(0f)] private float returnSpeed = 3f;

        private bool isReturning;
        private Vector3 wallStartLocalPosition;
        private Collider wallCollider;

        // 이번 발동에서 이미 넉백된 플레이어
        private readonly HashSet<PlayerMovement> knockedPlayers = new();

        private void Awake()
        {
            if (wall != null)
            {
                wallStartLocalPosition = wall.localPosition;

                wallCollider = wall.GetComponentInChildren<Collider>(true);
            }
        }

        // 벽이 밀려나는 방향
        private Vector3 GetPushDirection()
        {
            Vector3 dir = transform.right;
            dir.y = 0f;

            if (dir.sqrMagnitude < 0.0001f)
                return Vector3.zero;

            return dir.normalized;
        }

        protected override void OnStateTick(TrapState state)
        {
            if (wall == null)
                return;

            Vector3 startWorld =
                transform.TransformPoint(wallStartLocalPosition);

            // 발동 중 벽 이동
            if (state == TrapState.Active)
            {
                isReturning = false;

                float elapsed = ActiveProgress * ActiveTime;

                float distance = Mathf.Min(
                    wallSpeed * elapsed,
                    pushDistance
                );

                Vector3 targetPosition =
                    startWorld + GetPushDirection() * distance;

                Vector3 previousPosition = wall.position;
                Vector3 movement = targetPosition - previousPosition;

                wall.position = targetPosition;

                Physics.SyncTransforms();

                // 호스트만 넉백 판정
                if (!HasStateAuthority || wallCollider == null)
                    return;

                if (Runner.DeltaTime <= 0f)
                    return;

                Vector3 wallVelocity = movement / Runner.DeltaTime;

                if (wallVelocity.sqrMagnitude < 0.01f)
                    return;

                int count = FindPlayersInside();

                for (int i = 0; i < count; i++)
                {
                    PlayerMovement player = PlayersInside[i];

                    if (player == null || knockedPlayers.Contains(player))
                        continue;

                    Collider[] playerColliders =
                        player.GetComponentsInChildren<Collider>();

                    bool isHit = false;

                    foreach (Collider col in playerColliders)
                    {
                        if (col == null || col.isTrigger)
                            continue;

                        if (wallCollider.bounds.Intersects(col.bounds))
                        {
                            isHit = true;
                            break;
                        }
                    }

                    if (!isHit)
                        continue;

                    Vector3 knockbackVelocity =
                        wallVelocity * knockbackMultiplier;

                    knockbackVelocity.y = upwardForce;

                    player.ApplyWallKnockback(knockbackVelocity);

                    knockedPlayers.Add(player);
                }
            }
            // 발동이 끝난 뒤 원래 위치로 복귀
            else
            {
                isReturning = true;

                wall.position = Vector3.MoveTowards(
                    wall.position,
                    startWorld,
                    returnSpeed * Runner.DeltaTime
                );

                Physics.SyncTransforms();

                if (Vector3.Distance(wall.position, startWorld) < 0.001f)
                {
                    wall.position = startWorld;
                    isReturning = false;
                }
            }
        }

        // 발동 전조 시작
        protected override void OnWarningStart()
        {
        }

        // 발동 순간
        protected override void OnActivate()
        {
            // 이전 발동 기록 초기화
            knockedPlayers.Clear();

            int count = FindPlayersInside();

            for (int i = 0; i < count; i++)
            {
                PlayerInteraction interaction =
                    PlayersInside[i].GetComponent<PlayerInteraction>();

                CarryableItem item =
                    interaction != null ? interaction.HeldCarryable : null;

                // 상자 놓기 + 내구도 감소
                if (item != null)
                    item.BeginDrop(true);
            }
        }

        // 발동 종료
        protected override void OnFinished()
        {
            knockedPlayers.Clear();
        }
    }
}
