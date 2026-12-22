
using Fusion;
using UnityEngine;

namespace KTS
{
    public class JMG_GhostHandGrab : NetworkBehaviour
    {
        private bool hasGrabbed;

        public void TryGrab(Collider other)
        {
            if (!HasStateAuthority)
                return;

            if (hasGrabbed)
                return;

            PlayerMovement player =
                other.GetComponentInParent<PlayerMovement>();

            if (player == null)
                return;

            JMG_MirrorGrabController grab =
                player.GetComponent<JMG_MirrorGrabController>();

            if (grab == null)
                return;

            if (grab.IsGrabbed)
                return;

            hasGrabbed = true;

            grab.RequestStartGrab();

            Debug.Log("거울 귀신이 플레이어를 붙잡았습니다!");
        }

        public void ResetGrab()
        {
            if (!HasStateAuthority)
                return;

            hasGrabbed = false;

            Debug.Log("귀신 손 재공격 준비 완료");
        }
    }
}
