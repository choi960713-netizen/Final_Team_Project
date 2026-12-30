using Fusion;
using Fusion.Addons.SimpleKCC;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using UnityEngine.InputSystem;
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
        [SerializeField, Range(0f, 1f)]
        [Tooltip("앉아서 이동할 때 걷기 속도에 곱하는 비율입니다. 0.5는 걷기의 절반, 1은 걷기와 같은 속도입니다.")]
        private float crouchSpeedMultiplier = 0.5f;
        [SerializeField] private float standingHeight = 1.05f;
        [SerializeField] private float crouchingHeight = 0.65f;
        [SerializeField] private float crouchCameraOffset = 0.35f;
        [SerializeField] private float crouchCameraSpeed = 12f;
        [SerializeField] private float characterRadius = 0.17f;
        [SerializeField] private LayerMask standBlockMask = ~0;

        // ★ 점프 준비 시간
        [Header("Jump Settings")]
        [SerializeField, Min(0f)] private float jumpDelay = 0.2f;

        // [MJS 추가] 벽 함정 넉백 설정
        // 넉백 속도가 1초에 얼마나 줄어드는지 (클수록 빨리 멈춤)
        [Header("Knockback Settings")]
        [SerializeField] private float knockbackDamping = 18f;

        // [MJS 추가] 현재 남아있는 넉백 속도.
        // [Networked]로 둔 이유: 호스트가 값을 정하고 모든 피어가 같은 값으로 이동을 계산해야
        // 클라이언트 예측과 호스트 결과가 어긋나는 현상(러버밴딩)이 생기지 않는다.
        [Networked] private Vector3 KnockbackVelocity { get; set; }

        [Networked] private NetworkButtons PreviousButtons { get; set; }
        [Networked] public NetworkBool IsCrouching { get; set; }

        // 집사 잡기 단계는 네트워크로 복제해 모든 클라이언트에서 같은 포즈를 재생한다.
        [Networked] public NetworkBool IsButlerGrabbed { get; private set; }
        [Networked] public NetworkBool IsButlerNeckSnapped { get; private set; }
        [Networked] private NetworkBool IsButlerThrown { get; set; }
        [Networked] private Vector3 ButlerThrowStart { get; set; }
        [Networked] private Vector3 ButlerThrowVelocity { get; set; }
        [Networked] private float ButlerThrowDuration { get; set; }
        [Networked] private TickTimer ButlerThrowTimer { get; set; }
        private Transform butlerGrabPoint;

        public bool BeginButlerGrab(Transform grabPoint)
        {
            if (!HasStateAuthority || grabPoint == null || status == null || status.IsEliminated)
                return false;

            butlerGrabPoint = grabPoint;
            IsButlerGrabbed = true;
            IsButlerNeckSnapped = false;
            IsButlerThrown = false;
            ButlerThrowTimer = TickTimer.None;
            KnockbackVelocity = Vector3.zero;
            IsJumpPreparing = false;
            JumpTimer = TickTimer.None;
            ClimbTimer = TickTimer.None;
            return true;
        }

        public bool SnapButlerNeck()
        {
            if (!HasStateAuthority || !IsButlerGrabbed)
                return false;

            IsButlerNeckSnapped = true;
            return true;
        }

        public bool BeginButlerThrow(Vector3 velocity, float duration)
        {
            if (!HasStateAuthority || !IsButlerGrabbed || duration <= 0f)
                return false;

            ButlerThrowStart = transform.position;
            ButlerThrowVelocity = velocity;
            ButlerThrowDuration = duration;
            ButlerThrowTimer = TickTimer.CreateFromSeconds(Runner, duration);
            IsButlerThrown = true;
            IsButlerGrabbed = false;
            butlerGrabPoint = null;
            KnockbackVelocity = Vector3.zero;
            return true;
        }

        public void EndButlerGrab()
        {
            if (!HasStateAuthority)
                return;

            IsButlerGrabbed = false;
            IsButlerNeckSnapped = false;
            butlerGrabPoint = null;
        }

        private void UpdateButlerThrow()
        {
            if (!HasStateAuthority || kcc == null)
                return;

            float duration = Mathf.Max(ButlerThrowDuration, 0.01f);
            float remaining = ButlerThrowTimer.RemainingTime(Runner) ?? 0f;
            float elapsed = Mathf.Clamp(duration - remaining, 0f, duration);
            Vector3 position = ButlerThrowStart
                + ButlerThrowVelocity * elapsed
                + Vector3.up * (0.5f * gravity * elapsed * elapsed);
            kcc.SetPosition(position);

            if (ButlerThrowTimer.Expired(Runner))
            {
                ButlerThrowTimer = TickTimer.None;
                IsButlerThrown = false;
            }
        }
        // [MJS 추가] 벽잡기 올라오기 상태 (호스트가 시작, 값은 모든 피어에 복제)
        [Networked] private TickTimer ClimbTimer { get; set; }
        [Networked] private Vector3 ClimbStart { get; set; }
        [Networked] private Vector3 ClimbEnd { get; set; }
        [Networked] private float ClimbDuration { get; set; }

        // 애니메이션 담당 팀원이 이걸 보고 애니메이션을 틀면 됨
        public bool IsClimbing => ClimbTimer.IsRunning;

        //소년 귀신 이벤트 전용 [JMG]
        // 플레이어의 시선 방향을 모든 클라이언트에 공유
        [Networked] public Vector2 NetworkLookRotation { get; private set; }

        // ★ 네트워크 점프 준비 타이머
        [Networked] private TickTimer JumpTimer { get; set; }

        // ★ 점프 준비 상태
        [Networked] public NetworkBool IsJumpPreparing { get; private set; }

        private Vector3 standingCameraPosition;
        private readonly Collider[] standHits = new Collider[32];
        private SimpleKCC kcc;
        private PlayerInputHandler inputHandler;
        private PlayerInteraction interaction;
        private Camera mainCamera;
        private float stepPhase, stepWeight;

        [Header("Third Person Camera (F5)")]
        [SerializeField, Min(0.8f)] private float thirdPersonDistance = 3f;
        [SerializeField] private Vector2 shoulderOffset = new Vector2(.68f, .32f);
        [SerializeField] private LayerMask cameraObstacleMask = ~0;
        private readonly RaycastHit[] cameraHits = new RaycastHit[32];
        private bool thirdPerson;
        private bool showingBody;
        private float boomLength;
        [SerializeField, Min(.8f)] private float minimumZoom = 1.2f;
        [SerializeField, Min(.8f)] private float maximumZoom = 6f;
        [SerializeField, Min(.01f)] private float zoomStep = .4f;
        [SerializeField, Range(45f, 170f)] private float freeLookYaw = 120f;
        [SerializeField, Min(1f)] private float returnDegreesPerSecond = 480f;
        private float zoomDistance;
        [Networked] private Vector2 NetworkViewOffset { get; set; }
        internal Vector2 HeadOffset => HasInputAuthority && inputHandler
            ? HeadAngles(inputHandler.FreeLook) : HeadAngles(NetworkViewOffset);

        // The beam follows the full view angle, not the anatomical limit of the neck.
        internal Quaternion ViewRotation(bool useLocalInput)
        {
            Vector2 look = useLocalInput && HasInputAuthority && inputHandler
                ? inputHandler.LookRotation + inputHandler.FreeLook
                : NetworkLookRotation + NetworkViewOffset;
            return Quaternion.Euler(Mathf.Clamp(look.x, -85f, 90f), look.y, 0f);
        }

        private static Vector2 HeadAngles(Vector2 offset) =>
            new Vector2(Mathf.Clamp(offset.x, -35f, 35f), Mathf.Clamp(offset.y, -72f, 72f));
        private PlayerAnimation playerAnimation;
        private KTS.PlayerStatus status;

        private void Awake()
        {
            kcc = GetComponent<SimpleKCC>();
            interaction = GetComponent<PlayerInteraction>();
            playerAnimation = GetComponent<PlayerAnimation>();
            status = GetComponent<KTS.PlayerStatus>();
        }

        private System.Func<KCC, Collider, bool> previousCollisionFilter;

        // 운반자 자신의 KCC에만 적용한다. 다른 사람의 접근, 합류 레이와 짐의 벽 검사는 유지한다.
        private bool ResolvePlayerCollision(KCC controller, Collider hit)
        {
            if (previousCollisionFilter != null && !previousCollisionFilter(controller, hit)) return false;
            var held = interaction.HeldItem;
            return !held || !held.IsValid || !hit.transform.IsChildOf(held.transform);
        }

        public override void Spawned()
        {
            GameOptionManager.RegisterSteps(this);
            previousCollisionFilter = kcc.ResolveCollision;
            kcc.ResolveCollision = ResolvePlayerCollision;
            kcc.SetGravity(gravity);

            // 기본 카메라 위치 저장
            standingCameraPosition = cameraRoot.localPosition;

            if (HasInputAuthority)
            {
                inputHandler = Runner.GetComponent<PlayerInputHandler>();
                mainCamera = Camera.main;
                thirdPerson = showingBody = false;
                boomLength = 0f;

                if (!firstPersonModel && body)
                    SetFirstPersonModel(body.GetComponentInParent<Animator>());
                RenderPipelineManager.beginCameraRendering += BeginFirstPerson;
                RenderPipelineManager.endCameraRendering += EndFirstPerson;

                zoomDistance = Mathf.Clamp(thirdPersonDistance, minimumZoom, Mathf.Max(minimumZoom, maximumZoom));
                if (inputHandler != null)
                {
                    inputHandler.CameraOwner = this;
                    inputHandler.LockCursor();
                }
            }
        }

        // 현재 틱의 실제 월드 이동 의도 (협동 판정용, 속도 배율 적용 전)
        public Vector3 GetCarryMoveIntent()
        {
            if (!GetInput(out GameplayInput input))
                return Vector3.zero;

            return GetWorldMoveIntent(input);
        }

        public float CarryWalkSpeed => IsCrouching ? walkSpeed * crouchSpeedMultiplier : walkSpeed;

        private static Vector3 GetWorldMoveIntent(GameplayInput input)
        {
            Vector2 move = Vector2.ClampMagnitude(input.MoveDirection, 1f);
            return Quaternion.Euler(0f, input.LookRotation.y, 0f) * new Vector3(move.x, 0f, move.y);
        }

        // [MJS 추가] 벽 함정(WallPushTrap) 등 외부에서 넉백 속도를 전달받는 함수
        // 호출한 쪽이 호스트에서만 부르더라도, 여기서도 한 번 더 호스트인지 확인한다.
        public void ApplyWallKnockback(Vector3 velocity)
        {
            // 넉백 등록은 State Authority(호스트)에서만
            if (!HasStateAuthority)
                return;

            // 이미 넉백 중이면 합산 (여러 번 맞아도 값이 사라지지 않게)
            KnockbackVelocity += velocity;
        }
        // [MJS 추가] 호스트에서만 호출 (LedgeClimbPoint가 부름)
        public void StartClimb(Vector3 end, float duration)
        {
            if (!HasStateAuthority) return;

            ClimbStart = transform.position;
            ClimbEnd = end;
            ClimbDuration = duration;
            ClimbTimer = TickTimer.CreateFromSeconds(Runner, duration);
            KnockbackVelocity = Vector3.zero;   // 남은 넉백 제거
        }

        // 올라가는 경로: 먼저 위로 → 그 다음 앞으로 (t: 0~1)
        private Vector3 EvaluateClimb(float t)
        {
            float up = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.6f));
            float forward = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.4f) / 0.6f));

            Vector3 p = Vector3.Lerp(ClimbStart, ClimbEnd, forward);
            p.y = Mathf.Lerp(ClimbStart.y, ClimbEnd.y, up);
            return p;
        }
        public override void FixedUpdateNetwork()
        {
            // 죽음 판정 뒤에도 집사가 던진 궤적을 끝까지 네트워크 동기화한다.
            if (IsButlerThrown)
            {
                UpdateButlerThrow();
                return;
            }

            if (DeathView.Eliminated(this)) return;

            // 집사에게 잡힌 동안 일반 입력/KCC 이동을 중단한다.
            // 손 Transform은 State Authority에서만 참조하고, KCC 위치는 Fusion으로 복제된다.
            if (IsButlerGrabbed)
            {
                if (HasStateAuthority && butlerGrabPoint != null)
                {
                    kcc.SetPosition(butlerGrabPoint.position);
                }
                return;
            }

            // [MJS 추가] 올라오는 중에는 일반 이동 대신 경로를 따라 이동
            if (ClimbTimer.IsRunning)
            {
                float remaining = ClimbTimer.RemainingTime(Runner) ?? 0f;
                float t = 1f - remaining / Mathf.Max(ClimbDuration, 0.01f);
                t = Mathf.Clamp01(t);

                kcc.SetPosition(EvaluateClimb(t));

                if (t >= 1f && HasStateAuthority)
                    ClimbTimer = TickTimer.None;   // 끝나면 다음 틱부터 일반 이동

                return;
            }
            if (GetInput(out GameplayInput input))
            {
                //타깃 플레이어의 시선 방향 네트워크 동기화
                if (HasStateAuthority)
                {
                    NetworkLookRotation = input.LookRotation;
                    NetworkViewOffset = interaction && interaction.Shelter ? default :
                        new Vector2(input.FreeLook.x, Mathf.Clamp(input.FreeLook.y, -freeLookYaw, freeLookYaw));
                }

                // 시점 및 캐릭터 회전
                kcc.SetLookRotation(input.LookRotation);
                if (interaction && interaction.Shelter)
                {
                    // 출입 중 이동은 막고 시점과 나가기 입력은 허용한다.
                    if (HasStateAuthority && input.Buttons.WasPressed(PreviousButtons, PlayerButton.Interact))
                        interaction.Shelter.Exit(interaction);
                    PreviousButtons = input.Buttons;
                    return;
                }

                // 이삿짐 운반 상태 확인
                bool isLargeCarrying = interaction != null && interaction.IsLargeCarryActive;
                bool isCarryingItem = interaction != null && interaction.IsCarrying;

                // Host와 예측 클라이언트 모두 같은 입력으로 판단한다. 낮은 천장에서는 일어서기를 재시도한다.
                bool crouchPressed = input.Buttons.IsSet(PlayerButton.HoldCrouch)
                    ? input.Buttons.IsSet(PlayerButton.Crouch) != IsCrouching
                    : input.Buttons.WasPressed(PreviousButtons, PlayerButton.Crouch);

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
                bool isSprinting = input.Buttons.IsSet(PlayerButton.Sprint) && !isLargeCarrying && !IsCrouching;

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
                CarryableItem cooperativeItem = interaction != null ? interaction.HeldCarryable : null;
                bool carryLocked = cooperativeItem != null && (cooperativeItem.IsRhythmActive || cooperativeItem.IsPickingUp);
                Vector3 pushVelocity = interaction
                    ? interaction.ProcessPush(input, PreviousButtons, kcc.IsGrounded) : Vector3.zero;
                if (interaction && interaction.Pushing)
                {
                    carryLocked = true;
                    velocity = pushVelocity;
                    isSprinting = false;
                }
                else if (carryLocked)
                    velocity = Vector3.zero;
                else if (cooperativeItem != null && cooperativeItem.IsSoloDragging)
                {
                    // 후진 입력만 허용한다. 방향 전환은 기존 트레일러 계산에 맡긴다.
                    float back = Mathf.Clamp01(-input.MoveDirection.y);
                    Vector3 reverse = Quaternion.Euler(0f, input.LookRotation.y, 0f) * Vector3.back;
                    Transform grip = cooperativeItem.GetCarrierGripPoint(Object);
                    velocity = grip && Vector3.Dot(reverse, grip.forward) > 0f
                        ? reverse * (back * speed) : Vector3.zero;
                    if (!cooperativeItem.CanDragStatue(velocity)) velocity = Vector3.zero;
                }
                else if (cooperativeItem != null && cooperativeItem.IsCooperativeCarrying)
                    velocity = cooperativeItem.GetCooperativeVelocity(Object, moveIntent);

                // =====================================
                // [MJS 추가] 벽 함정 넉백 적용
                // 위에서 속도가 0이 되었더라도(운반 고정 등) 넉백은 더해져서 밀려난다.
                // =====================================
                if (KnockbackVelocity.sqrMagnitude > 0.01f)
                {
                    // 기존 이동속도에 넉백 속도 추가
                    // (모든 피어가 같은 값으로 계산하므로 예측과 결과가 일치한다)
                    velocity += KnockbackVelocity;

                    // 감쇠(점점 줄이기)는 State Authority에서만 처리
                    // → 복제된 값이 모든 피어에 같게 줄어든다
                    if (HasStateAuthority)
                    {
                        KnockbackVelocity = Vector3.MoveTowards(
                            KnockbackVelocity,
                            Vector3.zero,
                            knockbackDamping * Runner.DeltaTime);
                    }
                }

                float jumpImpulse = 0f;

                // 점프 입력 확인 및 준비 시작
                if (input.Buttons.WasPressed(PreviousButtons, PlayerButton.Jump)
                    && kcc.IsGrounded && !IsCrouching && !IsJumpPreparing && !carryLocked)
                {
                    IsJumpPreparing = true;
                    JumpTimer = TickTimer.CreateFromSeconds(Runner, jumpDelay);
                }

                // 점프 준비 상태 처리
                if (IsJumpPreparing)
                {
                    // 공중, 이삿짐 운반, 앉기 상태일 경우 점프 취소
                    if (!kcc.IsGrounded || IsCrouching || carryLocked)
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
                using (MaidRoomStory.ForMovement(interaction))
                {
                    kcc.Move(velocity, jumpImpulse);
                    if (HasStateAuthority && interaction && !DeathView.Eliminated(interaction))
                    {
                        bool running = isSprinting && kcc.IsGrounded && input.MoveDirection.sqrMagnitude > 0.01f &&
                            Vector3.ProjectOnPlane(kcc.RealVelocity, Vector3.up).sqrMagnitude > 0.25f;
                        bool talking = input.Buttons.IsSet(PlayerButton.VoiceNoise);
                        if ((running || talking) && StoryQuestManager.For(Runner) is StoryQuestManager story)
                            story.Noise.Sample(story, Object, running, talking);
                    }

                    // 이삿짐 상호작용
                    if (interaction != null)
                        interaction.ProcessInput(input, PreviousButtons);
                }

                // R키 리듬 입력 (Host에서만 현재 입력 틱 판정)
                if (HasStateAuthority && input.Buttons.WasPressed(PreviousButtons, PlayerButton.Rhythm))
                    interaction?.HeldCarryable?.TryRhythmPress(Object);

                // F키 상호작용
                if (HasStateAuthority && interaction?.HeldCarryable?.IsPickingUp != true &&
                    input.Buttons.WasPressed(PreviousButtons, PlayerButton.DispatchTruck))
                {
                    // 트럭 단말기 근처라면 트럭 출발
                    bool truckInteraction = TruckDelivery.DispatchNearby(Runner, transform.position);

                    // 단말기 근처가 아니라면 손전등 켜기 / 끄기
                    if (!truckInteraction && playerFlashlight != null)
                        playerFlashlight.ToggleFlashlight();
                }

                // 실제 이삿짐 운반 상태 확인
                CarryableItem heldItem = interaction != null ? interaction.HeldCarryable : null;
                bool isCarrying = heldItem != null && heldItem.IsCarried;

                // 애니메이션 상태 갱신
                if (playerAnimation != null)
                    playerAnimation.UpdateAnimationState(kcc, isSprinting, speed, isCarrying);

                // 이전 버튼 입력 저장
                PreviousButtons = input.Buttons;
            }
        }

        internal bool UpdateViewInput(Keyboard keyboard, Mouse mouse, Vector2 delta, ref Vector2 offset)
        {
            if (status.IsEliminated || (interaction && interaction.Shelter))
            {
                offset = default;
                return false;
            }
            if (GameKeys.Down(Binding.View))
            {
                thirdPerson = !thirdPerson;
                boomLength = 0f;
            }
            float scroll = thirdPerson ? mouse.scroll.ReadValue().y : 0f;
            if (scroll != 0f)
            {
                // Input System reports either normalized steps or Windows wheel units.
                float steps = Mathf.Abs(scroll) >= 120f ? scroll / 120f : Mathf.Sign(scroll);
                zoomDistance = Mathf.Clamp(zoomDistance - steps * zoomStep,
                    minimumZoom, Mathf.Max(minimumZoom, maximumZoom));
            }

            if (!GameKeys.Held(Binding.Look))
            {
                offset = Vector2.MoveTowards(offset, Vector2.zero, returnDegreesPerSecond * Time.unscaledDeltaTime);
                return false;
            }

            float pitch = inputHandler.LookRotation.x;
            offset.x = Mathf.Clamp(offset.x + delta.x, -85f - pitch, 90f - pitch);
            offset.y = Mathf.Clamp(offset.y + delta.y, -freeLookYaw, freeLookYaw);
            return true;
        }

        private void LateUpdate()
        {
            if (Object == null || !HasInputAuthority) return;
            if (mainCamera == null || cameraRoot == null || inputHandler == null) return;

            mainCamera.fieldOfView = GameOptionManager.FieldOfView;
            // 1인칭 문틈 시점. 문을 열면 가림막이 함께 걷힌다.
            showingBody = false;
            if (interaction && interaction.Shelter && interaction.Shelter.Concealed)
            {
                var cabinet = interaction.Shelter.transform;
                mainCamera.transform.SetPositionAndRotation(cabinet.TransformPoint(0, 1.42f, .72f), cabinet.rotation);
                return;
            }

            // 앉기 카메라 높이 조절
            Vector3 targetCameraPosition = standingCameraPosition;

            if (IsCrouching)
                targetCameraPosition.y -= crouchCameraOffset;

            cameraRoot.localPosition = Vector3.Lerp(cameraRoot.localPosition, targetCameraPosition, 1f - Mathf.Exp(-crouchCameraSpeed * Time.deltaTime));

            var rotation = ViewRotation(true);
            if (thirdPerson && !status.IsEliminated && !DeathView.LocalDead)
                showingBody = PlaceThirdPersonCamera(rotation);
            if (!showingBody)
                mainCamera.transform.SetPositionAndRotation(cameraRoot.position, rotation);

            // 이동에 따른 화면 효과만 조절하고 KCC, 조준 및 손전등 기준은 유지한다.
            if (DeathView.LocalDead || status.IsEliminated || GameOptionManager.CameraShake <= 0f)
            {
                stepWeight = 0;
                return;
            }
            float speed = Vector3.ProjectOnPlane(kcc.RealVelocity, Vector3.up).magnitude;
            float strength = kcc.IsGrounded && !GameOptionManager.IsOpen ? Mathf.Clamp01(speed / 5f) : 0f;
            stepWeight = Mathf.MoveTowards(stepWeight, strength, Time.deltaTime * 5f);
            stepPhase = Mathf.Repeat(stepPhase + Mathf.Min(speed, 7f) * Time.deltaTime * 2.6f, 2 * Mathf.PI);
            float amount = stepWeight * GameOptionManager.CameraShake;
            mainCamera.transform.localRotation *= Quaternion.Euler(
                Mathf.Sin(stepPhase * 2f) * .35f * amount, 0, Mathf.Sin(stepPhase) * .65f * amount);
        }

        private bool PlaceThirdPersonCamera(Quaternion rotation)
        {
            Vector3 eye = cameraRoot.position;
            Vector3 offset = rotation * new Vector3(shoulderOffset.x, shoulderOffset.y, -zoomDistance);
            float limit = offset.magnitude;
            Vector3 direction = offset.normalized;
            var physics = gameObject.scene.GetPhysicsScene();
            using var personalDoor = MaidRoomStory.ForMovement(interaction);
            int count = physics.SphereCast(eye, .25f, direction, cameraHits, limit,
                cameraObstacleMask, QueryTriggerInteraction.Ignore);
            var held = interaction.HeldItem;
            for (int i = 0; i < count; i++)
            {
                var hit = cameraHits[i];
                var obstacle = hit.collider.transform;
                if (obstacle.IsChildOf(transform) || (held && held.IsValid && obstacle.IsChildOf(held.transform)))
                    continue;
                limit = Mathf.Min(limit, Mathf.Max(0f, hit.distance - .04f));
            }

            // Retract immediately at walls and ease back when the path clears.
            boomLength = boomLength <= 0f ? limit : Mathf.MoveTowards(boomLength, limit, 6f * Time.deltaTime);
            boomLength = Mathf.Min(boomLength, limit);
            if (boomLength < .65f) return false;

            Vector3 position = eye + direction * boomLength;
            Vector3 forward = rotation * Vector3.forward;
            float focus = physics.Raycast(eye, forward, out var target, 2.5f,
                cameraObstacleMask, QueryTriggerInteraction.Ignore)
                ? Mathf.Max(.35f, target.distance) : 2.5f;
            Vector3 aim = eye + forward * focus - position;
            mainCamera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(aim, rotation * Vector3.up));
            return true;
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || !Object || !Object.IsValid || !HasInputAuthority ||
                !interaction || !interaction.Shelter || !interaction.Shelter.Concealed) return;
            float shut = 1f - Mathf.Clamp01(Quaternion.Angle(Quaternion.identity, interaction.Shelter.left.localRotation) / 101f);
            float w = Screen.width * .436f * shut;
            var color = GUI.color;
            GUI.color = new Color(.027f, .016f, .012f, 1);
            GUI.DrawTexture(new Rect(0, 0, w, Screen.height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(Screen.width - w, 0, w, Screen.height), Texture2D.whiteTexture);
            GUI.color = color;
        }
        private Animator firstPersonModel;
        private Renderer[] fullBody;
        private bool[] previousForceRenderingOff;
        private readonly System.Collections.Generic.List<SkinnedMeshRenderer> hands = new();
        private bool showingHands;

        internal void SetFirstPersonModel(Animator model)
        {
            if (firstPersonModel == model) return;
            ClearFirstPerson();
            if (!model) return;
            firstPersonModel = model;
            fullBody = model.GetComponentsInChildren<Renderer>(true);
            previousForceRenderingOff = new bool[fullBody.Length];
            var library = Resources.Load<FirstPersonHands>("KTSFirstPersonHands");
            foreach (var renderer in fullBody)
            {
                if (!library || renderer is not SkinnedMeshRenderer source || !source.sharedMesh) continue;
                Mesh mesh = library.Find(source.sharedMesh);
                if (!mesh) continue;
                var go = new GameObject("FirstPersonHands");
                go.layer = source.gameObject.layer;
                go.transform.SetParent(source.transform, false);
                var hand = go.AddComponent<SkinnedMeshRenderer>();
                hand.enabled = false;
                hand.sharedMesh = mesh;
                hand.bones = source.bones;
                hand.rootBone = source.rootBone;
                hand.localBounds = source.localBounds;
                hand.sharedMaterials = source.sharedMaterials;
                hand.shadowCastingMode = ShadowCastingMode.Off;
                hands.Add(hand);
            }
            if (hands.Count == 0)
                Debug.LogWarning("손 메시가 없습니다. Tools/KTS/Rebuild First Person Hands를 실행하세요.", model);
        }

        // 로컬 카메라에서만 전신 대신 같은 애니메이션과 IK를 사용하는 손을 표시한다.
        private void BeginFirstPerson(ScriptableRenderContext context, Camera camera)
        {
            if (showingBody || camera != mainCamera || !firstPersonModel || showingHands || !isActiveAndEnabled ||
                !Object || !Object.IsValid || !HasInputAuthority || status.IsEliminated) return;

            showingHands = true;
            for (int i = 0; i < fullBody.Length; i++)
            {
                var part = fullBody[i];
                if (!part) continue;
                previousForceRenderingOff[i] = part.forceRenderingOff;
                part.forceRenderingOff = true; // Exclude the local body from both color and shadow passes.
            }
            foreach (var hand in hands)
                if (hand) hand.enabled = true;
        }

        private void EndFirstPerson(ScriptableRenderContext context, Camera camera)
        {
            if (camera == mainCamera) RestoreBody();
        }

        private void RestoreBody()
        {
            if (!showingHands) return;
            showingHands = false;
            foreach (var hand in hands)
                if (hand) hand.enabled = false;
            for (int i = 0; i < fullBody.Length; i++)
                if (fullBody[i]) fullBody[i].forceRenderingOff = previousForceRenderingOff[i];
        }

        private void ClearFirstPerson()
        {
            RestoreBody();
            foreach (var hand in hands)
                if (hand) Destroy(hand.gameObject);
            hands.Clear();
            firstPersonModel = null;
            fullBody = null;
            previousForceRenderingOff = null;
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (inputHandler && inputHandler.CameraOwner == this) inputHandler.CameraOwner = null;
            if (kcc && kcc.ResolveCollision == ResolvePlayerCollision)
                kcc.ResolveCollision = previousCollisionFilter;
            previousCollisionFilter = null;
            RenderPipelineManager.beginCameraRendering -= BeginFirstPerson;
            RenderPipelineManager.endCameraRendering -= EndFirstPerson;
            ClearFirstPerson();
        }

        // 일어설 공간이 있는지 확인
        private bool CanStandUp()
        {
            float radius = characterRadius * 0.98f;

            Vector3 bottom = transform.position + Vector3.up * (crouchingHeight - characterRadius);
            Vector3 top = transform.position + Vector3.up * (standingHeight - characterRadius);

            int count = gameObject.scene.GetPhysicsScene().OverlapCapsule(bottom, top, radius, standHits, standBlockMask, QueryTriggerInteraction.Ignore);

            if (count >= standHits.Length) return false;

            for (int i = 0; i < count; i++)
            {
                Collider hit = standHits[i];

                // 자신의 콜라이더 제외
                if (hit == null || hit.transform.IsChildOf(transform)) continue;

                return false;
            }

            return true;
        }
    }
}