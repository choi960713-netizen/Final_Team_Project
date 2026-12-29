
using UnityEngine;

namespace KTS
{
    public class JMG_MirrorGazeController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private JMG_GhostHandsController ghostHands;

        [Header("Mirror Positions")]
        [SerializeField] private Transform mirrorLookTarget;
        [SerializeField] private Transform pullStandPoint;

        [Header("Wall Detection")]
        [Tooltip("NavMeshWall Layer를 선택하세요.")]
        [SerializeField] private LayerMask obstructionMask;

        [Tooltip("플레이어의 시야 검사 높이")]
        [SerializeField] private float playerSightHeight = 1f;

        private bool hasTriggered;

        private void TryAttack(Collider other)
        {
            if (hasTriggered)
                return;

            PlayerMovement player =
                other.GetComponentInParent<PlayerMovement>();

            if (player == null || !player.HasInputAuthority)
                return;

            JMG_MirrorGrabController grab =
                player.GetComponent<JMG_MirrorGrabController>();

            if (grab == null)
                return;

            if (grab.IsGrabbed)
                return;

            if (ghostHands == null || !ghostHands.IsReady)
                return;

            if (mirrorLookTarget == null || pullStandPoint == null)
                return;

            if (ghostHands.Object == null)
                return;

            // 벽에 가려져 있으면 공격하지 않음
            if (!CanSeePlayer(player))
                return;

            hasTriggered = true;

            // 해당 거울의 귀신 손 공격
            ghostHands.RequestAttack(player.Object.Id);

            // 해당 거울의 손과 위치를 플레이어에게 전달
            grab.RequestStartGrab(
                ghostHands.Object.Id,
                mirrorLookTarget.position,
                pullStandPoint.position
            );

            Debug.Log("[MirrorGaze] 플레이어 발견! 해당 거울 공격 실행");
        }

        // =================================
        // WALL DETECTION
        // =================================

        private bool CanSeePlayer(PlayerMovement player)
        {
            if (player == null || mirrorLookTarget == null)
                return false;

            // 거울 앞면에서 시야 검사 시작
            Vector3 origin = mirrorLookTarget.position;

            // 플레이어 상체를 목표 지점으로 설정
            Vector3 target =
                player.transform.position +
                Vector3.up * playerSightHeight;

            Vector3 direction = target - origin;
            float distance = direction.magnitude;

            if (distance <= 0.01f)
                return true;

            // NavMeshWall Layer만 검사
            bool blocked = Physics.Raycast(
                origin,
                direction.normalized,
                distance,
                obstructionMask,
                QueryTriggerInteraction.Ignore
            );

            if (blocked)
            {
                return false;
            }

            return true;
        }

        // =================================
        // TRIGGER
        // =================================

        private void OnTriggerEnter(Collider other)
        {
            TryAttack(other);
        }

        private void OnTriggerStay(Collider other)
        {
            TryAttack(other);
        }

        private void OnTriggerExit(Collider other)
        {
            PlayerMovement player =
                other.GetComponentInParent<PlayerMovement>();

            if (player == null || !player.HasInputAuthority)
                return;

            hasTriggered = false;
        }
    }
}
