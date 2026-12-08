using Fusion;
using UnityEngine;
using KTS;
namespace MJS
{
    // 모든 함정의 공통 부모. 자식은 "전조/발동 때 무엇을 할지"만 구현한다.
    public abstract class TrapBase : NetworkBehaviour
    {
        // TODO 1. 상태 enum 정의 (Idle / Warning / Active)

        // TODO 2. 인스펙터 값: 전조 시간, 발동 시간
        //  - [SerializeField]로 빼서 기획이 조절할 수 있게
        //  - 음수가 들어오지 않게 Min 속성을 붙일지도 생각해 보기 (PlayerMovement의 jumpDelay 참고)

        // TODO 3. [Networked] 선언
        //  - 현재 상태 (enum)
        //  - 단계 전환용 TickTimer (PlayerMovement의 JumpTimer 참고)

        // TODO 4. 영역 안 플레이어 수를 세는 일반 변수 (Networked 아님!)
        //  - 이유: 트리거 콜백은 네트워크 틱 밖에서 호출되고, 모든 피어에서 각자 호출됨

        private void OnTriggerEnter(Collider other)
        {
            // TODO: Player 태그가 맞으면 인원수 +1
            //  - 태그가 루트에 있는지, 자식에 있는지 먼저 확인 (자식이면 부모 쪽 확인 필요)
        }

        private void OnTriggerExit(Collider other)
        {
            // TODO: Player 태그가 맞으면 인원수 -1 (0 아래로 내려가지 않게 방어)
        }

        public override void FixedUpdateNetwork()
        {
            // TODO 1. HasStateAuthority가 아니면 바로 return
            // TODO 2. 현재 상태에 따라 분기
            //   Idle    : 인원수 > 0 이면 Warning 전환 + 전조 타이머 시작 + OnWarningStart 호출
            //   Warning : 타이머가 끝났으면 Active 전환 + 발동 타이머 시작 + OnActivate 호출
            //   Active  : (벽은 밀기 유지, 바닥은 즉시 끝) 타이머 끝나면 Idle 복귀 + OnFinished 호출
            // TODO 3. 상태 전환 시마다 Debug 로그를 찍어서 1단계 완료 확인
        }

        // 자식이 구현할 훅 (연출/실제 동작은 여기서)
        protected abstract void OnWarningStart();
        protected abstract void OnActivate();
        protected abstract void OnFinished();
    }
}