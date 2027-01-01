using UnityEngine;

namespace KTS
{
    [DisallowMultipleComponent, RequireComponent(typeof(Animator))]
    public sealed class ButlerMotionTest : MonoBehaviour
    {
#if UNITY_EDITOR
        private enum Motion { Idle, Walk, Run, Attack, Candle }

        [Header("Play 모드에서 컴포넌트를 켜고 동작을 선택하세요")]
        [SerializeField] private Motion motion;
        [Range(0f, 2f), SerializeField] private float speed = 1f;
        [Tooltip("공격과 촛불 끄기도 반복합니다.")]
        [SerializeField] private bool repeat = true;
        [Tooltip("체크하면 현재 동작을 처음부터 다시 재생합니다.")]
        [SerializeField] private bool restart;

        private Animator animator;
        private Motion previous;
        private float savedSpeed;
        private int savedState;
        private int stateHash;

        private void OnEnable()
        {
            animator = GetComponent<Animator>();
            savedSpeed = animator.speed;
            savedState = animator.GetInteger("GhostState");
            restart = true;
        }

        private void Update()
        {
            if (!animator.isActiveAndEnabled) return;
            animator.speed = speed;
            if (restart || previous != motion)
            {
                restart = false;
                previous = motion;
                stateHash = Animator.StringToHash("Base Layer." + motion);
                animator.ResetTrigger("SnuffCandle");
                animator.SetInteger("GhostState", motion == Motion.Candle ? 0 : (int)motion);
                animator.Play(stateHash, 0, 0f);
                return;
            }

            var state = animator.GetCurrentAnimatorStateInfo(0);
            if (state.fullPathHash != stateHash || state.normalizedTime >= 1f || animator.IsInTransition(0))
            {
                if (!repeat) animator.speed = 0f;
                else if (!state.loop || state.fullPathHash != stateHash || animator.IsInTransition(0))
                    animator.Play(stateHash, 0, 0f);
            }
        }

        private void OnDisable()
        {
            if (!animator) return;
            animator.speed = savedSpeed;
            animator.SetInteger("GhostState", savedState);
            if (animator.isActiveAndEnabled)
                animator.Play("Base Layer.Idle", 0, 0f);
        }
#endif
    }
}
