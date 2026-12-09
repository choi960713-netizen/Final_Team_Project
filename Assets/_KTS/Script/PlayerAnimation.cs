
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
        private PlayerInteraction interaction;
        private Animator checkedAnimator;
        private RuntimeAnimatorController checkedController;
        private bool hasCarryMode;
        private int pickupLayer = -1;
        private bool playingPickup;
        private static readonly int PickupActiveHash = Animator.StringToHash("PickupActive");
        private static readonly int PickupPhaseHash = Animator.StringToHash("PickupPhase");
        private static readonly int PickupStateHash = Animator.StringToHash("Base Layer.Pickup");

        private static readonly int CarryModeHash = Animator.StringToHash("CarryMode");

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
            playerMovement = movement != null ? movement : GetComponent<PlayerMovement>();
            interaction = GetComponent<PlayerInteraction>();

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

            // 운반 중 모델만 짐 쪽을 향하므로 하체 Blend Tree의 이동 방향도 모델 기준으로 변환한다.
            Vector2 direction = AnimDirection;
            if (animator.TryGetComponent<LargeCarryHandIK>(out var handIK) && handIK.IsPosing)
            {
                Vector3 world = transform.rotation * new Vector3(direction.x, 0f, direction.y);
                Vector3 local = Quaternion.Inverse(animator.transform.rotation) * world;
                direction = new Vector2(local.x, local.z);
            }

            animator.SetFloat(MoveXHash, direction.x, dampTime, Time.deltaTime);
            animator.SetFloat(MoveYHash, direction.y, dampTime, Time.deltaTime);
            animator.SetFloat(MoveSpeedHash, AnimSpeed, dampTime, Time.deltaTime);

            animator.SetFloat(VerticalSpeedHash, AnimVerticalSpeed);
            animator.SetBool(GroundedHash, AnimGrounded);
            animator.SetBool(CarryingHash, AnimCarrying);
            animator.SetBool("IsCrouching", playerMovement != null && playerMovement.IsCrouching);
            UpdateCarryMode();
            UpdatePickup();
            // ★ 네트워크 점프 준비 상태 확인
            bool isJumpPreparing = playerMovement != null && playerMovement.IsJumpPreparing;

            // ★ 실제 점프 이전에 점프 애니메이션 재생
            animator.SetBool(JumpPreparingHash, isJumpPreparing);

            UpdateCarryLowerBody();
        }
        // 기존 네트워크 운반 상태로 대형 운반 모션 선택 (모든 클라이언트)
        private void UpdateCarryMode()
        {
            if (checkedAnimator != animator || checkedController != animator.runtimeAnimatorController)
            {
                checkedAnimator = animator;
                animator.applyRootMotion = false;
                pickupLayer = animator.GetLayerIndex("PickupLowerBody");
                playingPickup = false;
                checkedController = animator.runtimeAnimatorController;
                hasCarryMode = false;
                foreach (AnimatorControllerParameter parameter in animator.parameters)
                {
                    if (parameter.nameHash != CarryModeHash || parameter.type != AnimatorControllerParameterType.Float) continue;
                    hasCarryMode = true;
                    break;
                }
            }

            // 아직 수정하지 않은 캐릭터의 Animator도 기존대로 작동
            if (!hasCarryMode) return;

            float mode = 0f;
            CarryableItem item = interaction != null ? interaction.HeldCarryable : null;
            if (item != null && item.Object != null && item.Object.IsValid && item.Size == ItemSize.Large && item.IsCarried && (item.Carrier == Object || item.SecondCarrier == Object))
            {
                // 첫 리듬 중에는 아직 물건이 기울어져 있으므로 혼자 끌기 자세 유지
                // 운반 유지 리듬 중에는 물건이 수평이므로 협동 자세 유지
                bool coopPose = item.SecondCarrier != null && (!item.IsRhythmActive || item.IsRepeatRhythm);
                mode = coopPose ? 2f : 0f;
            }

            // 중간 값으로 보간하면 다른 운반 종류의 모션이 섞일 수 있으므로 즉시 선택
            animator.SetFloat(CarryModeHash, mode);
        }

        // 최초 들기와 협동 들기는 이삿짐 하나의 시작 틱을 공유한다.
        private void UpdatePickup()
        {
            if (pickupLayer < 0) return;
            CarryableItem item = interaction != null ? interaction.HeldCarryable : null;
            bool active = item != null && item.Object != null && item.Object.IsValid && item.IsPickingUp
                && (item.Carrier == Object || item.SecondCarrier == Object);
            animator.SetBool(PickupActiveHash, active);
            if (!active)
            {
                animator.SetLayerWeight(pickupLayer, 0f);
                playingPickup = false;
                return;
            }

            animator.SetBool(CarryingHash, true);
            if (!playingPickup)
                animator.CrossFadeInFixedTime(PickupStateHash, 0.1f, 0, 0f);
            playingPickup = true;

            float seconds = item.PickupRenderSeconds;
            float phase = Mathf.Clamp01((seconds - CarryableItem.PickupDescent) / CarryableItem.PickupClipTime);
            float weight = Mathf.SmoothStep(0f, 1f, seconds / CarryableItem.PickupDescent)
                * Mathf.SmoothStep(0f, 1f, (CarryableItem.PickupDuration - seconds) / 0.18f);
            // 이미 들고 있는 쪽은 덜 앉아서 어깨가 손보다 낮아지지 않게 한다.
            if (item.Size == ItemSize.Large && item.TryGetHandTargets(Object, out var left, out var right))
            {
                float height = (left.position.y + right.position.y) * 0.5f - transform.position.y;
                weight *= Mathf.Lerp(0.75f, 0.32f, Mathf.InverseLerp(0.8f, 1.18f, height));
            }
            animator.SetFloat(PickupPhaseHash, phase);
            animator.SetLayerWeight(pickupLayer, weight);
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
            bool useLowerBody = !playingPickup && isCarrying && isGrounded && isCarryState && (isMovingSideways || isMovingBackward);

            // 하체 애니메이션 가중치 조절
            float targetWeight = useLowerBody ? 1f : 0f;
            float currentWeight = animator.GetLayerWeight(layerIndex);
            float weight = Mathf.MoveTowards(currentWeight, targetWeight, Time.deltaTime * carryLowerBodyBlendSpeed);

            animator.SetLayerWeight(layerIndex, weight);
        }
        // 캐릭터 변경 시 Animator 교체
        public void SetCharacterAnimator(Animator newAnimator)
        {
            if (animator != null && pickupLayer >= 0 && animator.runtimeAnimatorController == checkedController)
            {
                animator.SetLayerWeight(pickupLayer, 0f);
                animator.SetBool(PickupActiveHash, false);
            }
            checkedAnimator = null;
            pickupLayer = -1;
            playingPickup = false;
            animator = newAnimator;
            if (animator != null) animator.applyRootMotion = false;
        }
    }
}
