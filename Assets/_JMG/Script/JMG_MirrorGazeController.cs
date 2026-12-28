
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

            hasTriggered = true;

            // 해당 거울의 귀신 손 공격
            ghostHands.RequestAttack(player.Object.Id);

            // 해당 거울의 손과 위치를 플레이어에게 전달
            grab.RequestStartGrab(
                ghostHands.Object.Id,
                mirrorLookTarget.position,
                pullStandPoint.position
            );

            Debug.Log("[MirrorGaze] 해당 거울 공격 실행");
        }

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
