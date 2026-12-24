using UnityEngine;

namespace KTS
{
    public class JMG_MirrorGazeController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private JMG_GhostHandsController ghostHands;

        // [MJS 수정] 2초 대기(requiredTime/detectionTimer)를 없애고
        // 콜라이더에 들어오자마자 바로 팔이 나오게 변경
        private bool hasTriggered;

        // [MJS 추가] 진입/머무름 모두 같은 판정을 사용
        // - Enter만 쓰면 팔이 복귀 중(IsReady == false)일 때 들어온 경우 영영 발동하지 않으므로
        //   Stay에서도 계속 재시도한다.
        private void TryAttack(Collider other)
        {
            if (hasTriggered)
                return;

            PlayerMovement player =
                other.GetComponentInParent<PlayerMovement>();

            // 내 로컬 플레이어만 요청 (중복 요청 방지)
            if (player == null || !player.HasInputAuthority)
                return;

            // 팔이 준비된 상태에서만 공격
            if (ghostHands == null || !ghostHands.IsReady)
                return;

            hasTriggered = true;
            ghostHands.RequestAttack();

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