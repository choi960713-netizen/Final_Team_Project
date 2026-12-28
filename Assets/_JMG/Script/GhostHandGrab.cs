
using Fusion;
using UnityEngine;

namespace KTS
{
    public class JMG_GhostHandGrab : NetworkBehaviour
    {
        public void TryGrab(Collider other)
        {
            // 손 충돌로 플레이어를 다시 잡지 않음.
            // 최초 붙잡기는 MirrorGazeController에서 처리.
        }

        public void ResetGrab()
        {
            if (!HasStateAuthority)
                return;

            Debug.Log("귀신 손 재공격 준비 완료");
        }
    }
}
