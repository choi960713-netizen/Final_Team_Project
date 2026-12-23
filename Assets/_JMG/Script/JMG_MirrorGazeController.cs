
using UnityEngine;

namespace KTS
{
    public class JMG_MirrorGazeController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private JMG_GhostHandsController ghostHands;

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

            // 이미 붙잡힌 플레이어는 재공격하지 않음
            if (grab.IsGrabbed)
                return;

            if (ghostHands == null || !ghostHands.IsReady)
                return;

            hasTriggered = true;

            ghostHands.RequestAttack(player.Object.Id);

            grab.RequestStartGrab();

            Debug.Log("거울 귀신 출현!");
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
