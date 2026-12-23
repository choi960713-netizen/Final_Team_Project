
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

            if (ghostHands == null || !ghostHands.IsReady)
                return;

            hasTriggered = true;

            // 공격 요청과 동시에 플레이어 ID 전달
            ghostHands.RequestAttack(player.Object.Id);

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
