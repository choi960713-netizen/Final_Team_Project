
using UnityEngine;

namespace KTS
{
    public class JMG_MirrorGazeController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private JMG_GhostHandsController ghostHands;

        [Header("Detection Settings")]
        [SerializeField] private float requiredTime = 2f;

        private float detectionTimer;
        private bool hasTriggered;

        private void OnTriggerEnter(Collider other)
        {
            PlayerMovement player =
                other.GetComponentInParent<PlayerMovement>();

            if (player == null || !player.HasInputAuthority)
                return;

            detectionTimer = 0f;
        }

        private void OnTriggerStay(Collider other)
        {
            if (hasTriggered)
                return;

            PlayerMovement player =
                other.GetComponentInParent<PlayerMovement>();

            if (player == null || !player.HasInputAuthority)
                return;

            detectionTimer += Time.deltaTime;

            if (detectionTimer >= requiredTime)
            {
                hasTriggered = true;

                if (ghostHands != null)
                    ghostHands.RequestAttack();

                Debug.Log("거울 귀신 출현!");

            }

            if (!ghostHands.IsReady)
                return;
        }

        private void OnTriggerExit(Collider other)
        {
            PlayerMovement player =
                other.GetComponentInParent<PlayerMovement>();

            if (player == null || !player.HasInputAuthority)
                return;

            detectionTimer = 0f;
            hasTriggered = false;
        }
    }
}
