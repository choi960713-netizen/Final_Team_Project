using Fusion;
using Fusion.Addons.SimpleKCC;
using UnityEngine;

namespace KTS
{
    [RequireComponent(typeof(SimpleKCC))]
    [RequireComponent(typeof(PlayerInteraction))]
    public class PlayerMovement : NetworkBehaviour
    {
        [Header("References")]
        [SerializeField] private Transform cameraRoot;
        [SerializeField] private GameObject body;

        [Header("Movement Settings")]
        [SerializeField] private float walkSpeed = 4f;
        [SerializeField] private float sprintSpeed = 6.5f;
        [SerializeField] private float jumpHeight = 1f;
        [SerializeField] private float gravity = -20f;

        [Networked] private NetworkButtons PreviousButtons { get; set; }

        private SimpleKCC kcc;
        private PlayerInputHandler inputHandler;
        private PlayerInteraction interaction;
        private Camera mainCamera;
        private PlayerAnimation playerAnimation;

        private void Awake()
        {
            kcc = GetComponent<SimpleKCC>();
            interaction = GetComponent<PlayerInteraction>();
            playerAnimation = GetComponent<PlayerAnimation>();
        }

        public override void Spawned()
        {
            kcc.SetGravity(gravity);

            if (HasInputAuthority)
            {
                inputHandler = Runner.GetComponent<PlayerInputHandler>();
                mainCamera = Camera.main;

                // 자신의 캐릭터만 카메라에서 숨기기
                int localBodyLayer = LayerMask.NameToLayer("LocalPlayerBody");

                if (body != null && localBodyLayer >= 0)
                {
                    foreach (Renderer renderer in body.GetComponentsInChildren<Renderer>(true))
                    {
                        renderer.gameObject.layer = localBodyLayer;
                    }

                    if (mainCamera != null)
                        mainCamera.cullingMask &= ~(1 << localBodyLayer);
                }

                if (inputHandler != null) inputHandler.LockCursor();
            }
        }

        public override void FixedUpdateNetwork()
        {
            if (GetInput(out GameplayInput input))
            {
                // 시점 및 캐릭터 회전
                kcc.SetLookRotation(input.LookRotation);

                // 대형 이삿짐 운반 상태
                bool isLargeCarrying = interaction != null && interaction.IsLargeCarryActive;

                // 대형 운반 중 달리기 제한
                bool isSprinting = input.Buttons.IsSet(PlayerButton.Sprint) && !isLargeCarrying;

                float speed = isSprinting ? sprintSpeed : walkSpeed;

                // 이삿짐 운반에 따른 감속
                if (interaction != null)
                    speed *= interaction.SpeedMultiplier;

                Vector2 moveInput = Vector2.ClampMagnitude(input.MoveDirection, 1f);
                Vector3 direction = new Vector3(moveInput.x, 0f, moveInput.y);
                Vector3 velocity = Quaternion.Euler(0f, input.LookRotation.y, 0f) * direction * speed;

                // 점프
                float jumpImpulse = 0f;

                // 대형 이삿짐 운반 중 점프 제한
                if (input.Buttons.WasPressed(PreviousButtons, PlayerButton.Jump) && kcc.IsGrounded && !isLargeCarrying)
                {
                    jumpImpulse = Mathf.Sqrt(jumpHeight * -2f * gravity);
                }

                // 네트워크 예측 이동
                kcc.Move(velocity, jumpImpulse);

                // 이삿짐 상호작용
                if (interaction != null)
                    interaction.ProcessInput(input, PreviousButtons);

                // 실제 이삿짐 운반 상태 확인
                CarryableItem heldItem = interaction != null ? interaction.HeldCarryable : null;
                bool isCarrying = heldItem != null && heldItem.IsCarried;

                // 애니메이션 상태 갱신
                if (playerAnimation != null)
                    playerAnimation.UpdateAnimationState(kcc, isSprinting, speed, isCarrying);

                PreviousButtons = input.Buttons;
            }
        }

        private void LateUpdate()
        {
            if (Object == null || !HasInputAuthority) return;
            if (mainCamera == null || cameraRoot == null || inputHandler == null) return;

            Vector2 look = inputHandler.LookRotation;

            mainCamera.transform.SetPositionAndRotation(cameraRoot.position, Quaternion.Euler(look.x, look.y, 0f));
        }
    }
}