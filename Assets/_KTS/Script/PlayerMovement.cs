
using Fusion;
using Fusion.Addons.SimpleKCC;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KTS
{
    [RequireComponent(typeof(SimpleKCC))]
    [RequireComponent(typeof(PlayerInteraction))]
    public class PlayerMovement : NetworkBehaviour
    {
        [Header("References")]
        [SerializeField] private Transform cameraRoot;
        [SerializeField] private GameObject body;
        [SerializeField] private PlayerFlashlight playerFlashlight;

        [Header("Movement Settings")]
        [SerializeField] private float walkSpeed = 4f;
        [SerializeField] private float sprintSpeed = 6.5f;
        [SerializeField] private float jumpHeight = 1f;
        [SerializeField] private float gravity = -20f;

        [Header("Crouch Settings")]
        [SerializeField] private float crouchSpeedMultiplier = 0.5f;
        [SerializeField] private float standingHeight = 1.05f;
        [SerializeField] private float crouchingHeight = 0.65f;
        [SerializeField] private float crouchCameraOffset = 0.35f;
        [SerializeField] private float crouchCameraSpeed = 12f;
        [SerializeField] private float characterRadius = 0.17f;
        [SerializeField] private LayerMask standBlockMask = ~0;

        [Header("Jump Settings")]
        [SerializeField, Min(0f)] private float jumpDelay = 0.2f;

        // 벽 함정 넉백 설정
        [Header("Knockback Settings")]
        [SerializeField] private float knockbackDamping = 18f;

        [Networked] private Vector3 KnockbackVelocity { get; set; }

        [Networked] private NetworkButtons PreviousButtons { get; set; }
        [Networked] public NetworkBool IsCrouching { get; set; }

        [Networked] private TickTimer JumpTimer { get; set; }

        [Networked] public NetworkBool IsJumpPreparing { get; private set; }

        private Vector3 standingCameraPosition;
        private readonly Collider[] standHits = new Collider[32];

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

            // 기본 카메라 위치 저장
            if (cameraRoot != null)
                standingCameraPosition = cameraRoot.localPosition;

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

                HideLocalBody();

                if (inputHandler != null)
                    inputHandler.LockCursor();
            }
        }

        // 현재 틱의 실제 월드 이동 의도 (협동 판정용)
        public Vector3 GetCarryMoveIntent()
        {
            if (!GetInput(out GameplayInput input))
                return Vector3.zero;

            return GetWorldMoveIntent(input);
        }

        public float CarryWalkSpeed =>
            IsCrouching ? walkSpeed * crouchSpeedMultiplier : walkSpeed;

        private static Vector3 GetWorldMoveIntent(GameplayInput input)
        {
            Vector2 move = Vector2.ClampMagnitude(input.MoveDirection, 1f);

            return Quaternion.Euler(0f, input.LookRotation.y, 0f)
                   * new Vector3(move.x, 0f, move.y);
        }

        // 벽 함정 등 외부에서 넉백 속도를 전달받는 함수
        public void ApplyWallKnockback(Vector3 velocity)
        {
            // 넉백 등록은 State Authority에서만
            if (!HasStateAuthority)
                return;

            KnockbackVelocity += velocity;
        }

        public override void FixedUpdateNetwork()
        {
            if (GetInput(out GameplayInput input))
            {
                // 시점 및 캐릭터 회전
                kcc.SetLookRotation(input.LookRotation);

                // 이삿짐 운반 상태 확인
                bool isLargeCarrying =
                    interaction != null && interaction.IsLargeCarryActive;

                bool isCarryingItem =
                    interaction != null && interaction.IsCarrying;

                // 앉기 토글 입력
                bool crouchPressed =
                    input.Buttons.WasPressed(PreviousButtons, PlayerButton.Crouch);

                if (crouchPressed)
                {
                    if (IsCrouching)
                    {
                        // 일어설 공간이 있을 때만 일어서기
                        if (CanStandUp())
                            IsCrouching = false;
                    }
                    else if (kcc.IsGrounded && !isCarryingItem)
                    {
                        IsCrouching = true;
                    }
                }

                // 물건을 들었을 때 일어서기
                if (IsCrouching && isCarryingItem && CanStandUp())
                    IsCrouching = false;

                // KCC 충돌 높이 변경
                kcc.SetHeight(IsCrouching ? crouchingHeight : standingHeight);

                // 달리기 상태 확인
                bool isSprinting =
                    input.Buttons.IsSet(PlayerButton.Sprint)
                    && !isLargeCarrying
                    && !IsCrouching;

                // 기본 이동속도
                float speed = isSprinting ? sprintSpeed : walkSpeed;

                // 앉기 이동속도 감소
                if (IsCrouching)
                    speed *= crouchSpeedMultiplier;

                // 이삿짐 운반에 따른 감속
                if (interaction != null)
                    speed *= interaction.SpeedMultiplier;

                // 이동 방향 계산
                Vector3 moveIntent = GetWorldMoveIntent(input);
                Vector3 velocity = moveIntent * speed;

                // 2인 운반은 Host가 결정한 공통 이동/회전 속도 사용
                CarryableItem cooperativeItem =
                    interaction != null ? interaction.HeldCarryable : null;

                bool rhythmLocked =
                    cooperativeItem != null && cooperativeItem.IsRhythmActive;

                if (rhythmLocked)
                {
                    velocity = Vector3.zero;
                }
                else if (cooperativeItem != null && cooperativeItem.IsCooperativeCarrying)
                {
                    velocity = cooperativeItem.GetCooperativeVelocity(Object, moveIntent);
                }

                // =====================================
                // 벽 함정 넉백 적용
                // =====================================

                if (KnockbackVelocity.sqrMagnitude > 0.01f)
                {
                    // 기존 이동속도에 넉백 속도 추가
                    velocity += KnockbackVelocity;

                    // State Authority에서만 넉백 감쇠 처리
                    if (HasStateAuthority)
                    {
                        KnockbackVelocity = Vector3.MoveTowards(
                            KnockbackVelocity,
                            Vector3.zero,
                            knockbackDamping * Runner.DeltaTime
                        );
                    }
                }

                float jumpImpulse = 0f;

                // 점프 입력 확인 및 준비 시작
                if (input.Buttons.WasPressed(PreviousButtons, PlayerButton.Jump)
                    && kcc.IsGrounded
                    && !IsCrouching
                    && !IsJumpPreparing
                    && !rhythmLocked)
                {
                    IsJumpPreparing = true;

                    JumpTimer = TickTimer.CreateFromSeconds(Runner, jumpDelay);
                }

                // 점프 준비 상태 처리
                if (IsJumpPreparing)
                {
                    // 공중, 이삿짐 운반, 앉기 상태일 경우 점프 취소
                    if (!kcc.IsGrounded || IsCrouching || rhythmLocked)
                    {
                        IsJumpPreparing = false;
                        JumpTimer = TickTimer.None;
                    }
                    // 준비 시간이 끝나면 실제 점프 실행
                    else if (JumpTimer.Expired(Runner))
                    {
                        jumpImpulse = Mathf.Sqrt(jumpHeight * -2f * gravity);

                        IsJumpPreparing = false;
                        JumpTimer = TickTimer.None;
                    }
                }

                // 네트워크 예측 이동
                kcc.Move(velocity, jumpImpulse);

                // 이삿짐 상호작용
                if (interaction != null)
                    interaction.ProcessInput(input, PreviousButtons);

                // R키 리듬 입력 (Host에서만 현재 입력 틱 판정)
                if (HasStateAuthority &&
                    input.Buttons.WasPressed(PreviousButtons, PlayerButton.Rhythm))
                {
                    interaction?.HeldCarryable?.TryRhythmPress(Object);
                }

                // 손전등 시선 방향 갱신
                if (playerFlashlight != null)
                    playerFlashlight.UpdateLookRotation(input.LookRotation);

                // F키 상호작용
                if (HasStateAuthority &&
                    input.Buttons.WasPressed(PreviousButtons, PlayerButton.DispatchTruck))
                {
                    // 트럭 단말기 근처라면 트럭 출발
                    bool truckInteraction =
                        TruckDelivery.DispatchNearby(Runner, transform.position);

                    // 단말기 근처가 아니라면 손전등 켜기 / 끄기
                    if (!truckInteraction && playerFlashlight != null)
                        playerFlashlight.ToggleFlashlight();
                }

                // 실제 이삿짐 운반 상태 확인
                CarryableItem heldItem =
                    interaction != null ? interaction.HeldCarryable : null;

                bool isCarrying = heldItem != null && heldItem.IsCarried;

                // 애니메이션 상태 갱신
                if (playerAnimation != null)
                {
                    playerAnimation.UpdateAnimationState(
                        kcc,
                        isSprinting,
                        speed,
                        isCarrying
                    );
                }

                // 이전 버튼 입력 저장
                PreviousButtons = input.Buttons;
            }
        }

        private void LateUpdate()
        {
            if (Object == null || !HasInputAuthority)
                return;

            if (mainCamera == null || cameraRoot == null || inputHandler == null)
                return;

            Vector2 look = inputHandler.LookRotation;

            // 앉기 카메라 높이 조절
            Vector3 targetCameraPosition = standingCameraPosition;

            if (IsCrouching)
                targetCameraPosition.y -= crouchCameraOffset;

            cameraRoot.localPosition = Vector3.Lerp(
                cameraRoot.localPosition,
                targetCameraPosition,
                1f - Mathf.Exp(-crouchCameraSpeed * Time.deltaTime)
            );

            mainCamera.transform.SetPositionAndRotation(
                cameraRoot.position,
                Quaternion.Euler(look.x, look.y, 0f)
            );
        }

        // 자신의 캐릭터만 카메라에서 숨기기
        private void HideLocalBody()
        {
            int layer = LayerMask.NameToLayer("LocalPlayerBody");

            if (layer == -1)
            {
                print("LocalPlayerBody Layer가 없습니다.");
                return;
            }

            if (body == null || Camera.main == null)
                return;

            // 캐릭터 모델의 Renderer만 Layer 변경
            foreach (Renderer renderer in body.GetComponentsInChildren<Renderer>(true))
            {
                renderer.gameObject.layer = layer;
            }

            // 자신의 카메라에서만 해당 Layer 제외
            Camera.main.cullingMask &= ~(1 << layer);
        }

        // 일어설 공간이 있는지 확인
        private bool CanStandUp()
        {
            float radius = characterRadius * 0.98f;

            Vector3 bottom =
                transform.position + Vector3.up * (crouchingHeight - characterRadius);

            Vector3 top =
                transform.position + Vector3.up * (standingHeight - characterRadius);

            int count = gameObject.scene.GetPhysicsScene().OverlapCapsule(
                bottom,
                top,
                radius,
                standHits,
                standBlockMask,
                QueryTriggerInteraction.Ignore
            );

            if (count >= standHits.Length)
                return false;

            for (int i = 0; i < count; i++)
            {
                Collider hit = standHits[i];

                // 자신의 콜라이더 제외
                if (hit == null || hit.transform.IsChildOf(transform))
                    continue;

                return false;
            }

            return true;
        }
    }
}
