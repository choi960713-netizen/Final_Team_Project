
using Fusion;
using Fusion.Addons.SimpleKCC;
using UnityEngine;

namespace KTS
{
    public class PlayerAnimation : NetworkBehaviour
    {
        [Header("References")]
        [SerializeField] private Animator animator;

        [Header("Animation Settings")]
        [SerializeField] private float dampTime = 0.1f;
        [SerializeField] private float idleThreshold = 0.1f;
        [SerializeField] private PlayerMovement movement;

        [Header("Carry Lower Body")]
        [SerializeField] private float carryLowerBodyBlendSpeed = 12f;

        // 네트워크 애니메이션 상태
        [Networked] private Vector2 AnimDirection { get; set; }
        [Networked] private float AnimSpeed { get; set; }
        [Networked] private float AnimVerticalSpeed { get; set; }
        [Networked] private NetworkBool AnimGrounded { get; set; }
        [Networked] private NetworkBool AnimCarrying { get; set; }

        // ★ 플레이어 이동 스크립트 참조
        private PlayerMovement playerMovement;

        private static readonly int MoveXHash = Animator.StringToHash("MoveX");
        private static readonly int MoveYHash = Animator.StringToHash("MoveY");
        private static readonly int MoveSpeedHash = Animator.StringToHash("MoveSpeed");
        private static readonly int VerticalSpeedHash = Animator.StringToHash("VerticalSpeed");
        private static readonly int GroundedHash = Animator.StringToHash("IsGrounded");
        private static readonly int CarryingHash = Animator.StringToHash("IsCarrying");

        // ★ 점프 준비 파라미터
        private static readonly int JumpPreparingHash = Animator.StringToHash("IsJumpPreparing");

        public override void Spawned()
        {
            // ★ 이동 스크립트 가져오기
            playerMovement = GetComponent<PlayerMovement>();

            if (animator == null) animator = GetComponentInChildren<Animator>(true);

            if (animator != null)
            {
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }
        }

        // 네트워크 애니메이션 상태 저장
        public void UpdateAnimationState(SimpleKCC kcc, bool isSprinting, float targetSpeed, bool isCarrying)
        {
            if (!HasStateAuthority && !HasInputAuthority) return;

            Vector3 velocity = kcc.RealVelocity;
            Vector3 localVelocity = Quaternion.Inverse(kcc.TransformRotation) * velocity;

            Vector2 horizontalVelocity = new Vector2(localVelocity.x, localVelocity.z);

            float horizontalSpeed = horizontalVelocity.magnitude;

            if (horizontalSpeed < idleThreshold)
            {
                AnimDirection = Vector2.zero;
                AnimSpeed = 0f;
            }
            else
            {
                float speedRatio = Mathf.Clamp01(horizontalSpeed / Mathf.Max(targetSpeed, 0.01f));
                float blendSpeed = speedRatio * (isSprinting ? 2f : 1f);

                AnimDirection = horizontalVelocity.normalized * blendSpeed;
                AnimSpeed = blendSpeed;
            }

            AnimVerticalSpeed = velocity.y;
            AnimGrounded = kcc.IsGrounded;
            AnimCarrying = isCarrying;
        }

        // 각 플레이어 화면에서 애니메이션 재생
        public override void Render()
        {
            if (animator == null) return;

            animator.SetFloat(MoveXHash, AnimDirection.x, dampTime, Time.deltaTime);
            animator.SetFloat(MoveYHash, AnimDirection.y, dampTime, Time.deltaTime);
            animator.SetFloat(MoveSpeedHash, AnimSpeed, dampTime, Time.deltaTime);

            animator.SetFloat(VerticalSpeedHash, AnimVerticalSpeed);
            animator.SetBool(GroundedHash, AnimGrounded);
            animator.SetBool(CarryingHash, AnimCarrying);
            animator.SetBool("IsCrouching", movement.IsCrouching);
            // ★ 네트워크 점프 준비 상태 확인
            bool isJumpPreparing = playerMovement != null && playerMovement.IsJumpPreparing;

            // ★ 실제 점프 이전에 점프 애니메이션 재생
            animator.SetBool(JumpPreparingHash, isJumpPreparing);

            UpdateCarryLowerBody();
        }
        // 이삿짐 운반 중 방향별 하체 애니메이션
        private void UpdateCarryLowerBody()
        {
            int layerIndex = animator.GetLayerIndex("CarryLowerBody");

            if (layerIndex < 0) return;

            // 현재 애니메이션 상태 확인
            bool isCarrying = animator.GetBool("IsCarrying");
            bool isGrounded = animator.GetBool("IsGrounded");
            bool isCarryState = animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Carry");

            // 이동 방향 확인
            float moveX = animator.GetFloat("MoveX");
            float moveY = animator.GetFloat("MoveY");

            // 좌우 및 뒤쪽 이동 확인
            bool isMovingSideways = Mathf.Abs(moveX) > 0.1f;
            bool isMovingBackward = moveY < -0.1f;

            // 하체 레이어 활성화 조건
            bool useLowerBody = isCarrying && isGrounded && isCarryState && (isMovingSideways || isMovingBackward);

            // 하체 애니메이션 가중치 조절
            float targetWeight = useLowerBody ? 1f : 0f;
            float currentWeight = animator.GetLayerWeight(layerIndex);
            float weight = Mathf.MoveTowards(currentWeight, targetWeight, Time.deltaTime * carryLowerBodyBlendSpeed);

            animator.SetLayerWeight(layerIndex, weight);
        }
        // 캐릭터 변경 시 Animator 교체
        public void SetCharacterAnimator(Animator newAnimator)
        {
            animator = newAnimator;
        }
    }
}
