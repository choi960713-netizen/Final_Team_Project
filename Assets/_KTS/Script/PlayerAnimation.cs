
using Fusion;
using Fusion.Addons.SimpleKCC;
using UnityEngine;
using Unity.Collections;
using UnityEngine.Animations;
using UnityEngine.Experimental.Animations;
using UnityEngine.Playables;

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

        [Header("Locomotion Playback")]
        [SerializeField, Min(0.01f)] private float walkAnimationMultiplier = 0.55f;
        [SerializeField, Min(0.01f)] private float runAnimationMultiplier = 1f;

        [Header("Carry Lower Body")]
        [SerializeField] private float carryLowerBodyBlendSpeed = 12f;
        [Tooltip("혼자 끌 때 원본 뒷걸음 대비 보폭 비율입니다. 보폭에 맞춰 재생 속도도 조절합니다.")]
        [SerializeField, Range(0.45f, 0.9f)] private float dragStride = 0.64f;
        [Tooltip("짐을 들고 뒤로 걸을 때의 보폭입니다. 혼자 끌 때는 Drag Stride를 사용합니다.")]
        [SerializeField, Range(0.65f, 1f)] private float carryBackStride = 0.87f;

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
        private bool hasCrouchPlayback;
        private bool hasLocomotionPlayback;
        private bool hasCarryPlayback;
        private bool hasCarryLegPlayback;
        private static readonly int CarryPlaybackHash = Animator.StringToHash("CarryPlayback");
        private static readonly int CarryLegPlaybackHash = Animator.StringToHash("CarryLegPlayback");
        [Networked] private float CarryHorizontalSpeed { get; set; }
        private static readonly int LocomotionPlaybackHash = Animator.StringToHash("LocomotionPlayback");
        [Networked] private float LocomotionPlayback { get; set; }
        private static readonly int CrouchPlaybackHash = Animator.StringToHash("CrouchPlayback");
        [Networked] private float CrouchPlayback { get; set; }
        private int pickupLayer = -1;
        private int carryJumpLayer = -1;
        private const float ArmReleaseTime = 0.1f;
        private static readonly int CarryStateHash = Animator.StringToHash("Base Layer.Carry");
        private static readonly int JumpStateHash = Animator.StringToHash("Base Layer.Jump");
        private static readonly int FallStateHash = Animator.StringToHash("Base Layer.Fall");
        private static readonly int ArmPoseHash = Animator.StringToHash("CarryJumpArms.CarryPose");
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
        private static readonly int ButlerGrabbedHash = Animator.StringToHash("IsButlerGrabbed");

        // ★ 점프 준비 파라미터
        private static readonly int JumpPreparingHash = Animator.StringToHash("IsJumpPreparing");

        [SerializeField] private AnimationClip throwClip;
        [SerializeField] private AnimationClip pushClip;
        [SerializeField] private AnimationClip slapClip;
        [SerializeField] private AnimationClip headHitClip;
        private PlayableGraph actionGraph;
        private AnimationClipPlayable actionMotion;
        private AnimationPlayableOutput actionOutput;
        private Animator actionAnimator;
        private AnimationClip playingAction;
        private NativeArray<TransformStreamHandle> gestureBones;

        // PreviousInputs supplies the controller pose. Sample the gesture separately
        // so even a missing root curve cannot reset the pelvis or the planted feet.
        private struct GestureJob : IAnimationJob
        {
            [Unity.Collections.ReadOnly] public NativeArray<TransformStreamHandle> bones;
            public TransformStreamHandle gazeAnchor;

            public void ProcessRootMotion(AnimationStream stream) { }

            public void ProcessAnimation(AnimationStream stream)
            {
                var gesture = stream.GetInputStream(0);
                if (!gesture.isValid) return;
                // Keep the controller's gaze even when the slap twists the spine.
                bool preserveGaze = gazeAnchor.IsValid(stream);
                Quaternion gaze = preserveGaze ? gazeAnchor.GetRotation(stream) : Quaternion.identity;
                for (int i = 0; i < bones.Length; i++)
                {
                    var bone = bones[i];
                    if (bone.IsValid(stream) && bone.IsValid(gesture))
                        bone.SetLocalRotation(stream, bone.GetLocalRotation(gesture));
                }
                if (preserveGaze) gazeAnchor.SetRotation(stream, gaze);
            }
        }

        private void ConnectSlap()
        {
            var handles = new System.Collections.Generic.List<TransformStreamHandle>();
            void Bind(HumanBodyBones id)
            {
                var bone = animator.GetBoneTransform(id);
                if (bone) handles.Add(animator.BindStreamTransform(bone));
            }

            Bind(HumanBodyBones.Spine);
            Bind(HumanBodyBones.Chest);
            Bind(HumanBodyBones.UpperChest);
            Bind(HumanBodyBones.LeftShoulder);
            Bind(HumanBodyBones.LeftUpperArm);
            Bind(HumanBodyBones.LeftLowerArm);
            Bind(HumanBodyBones.LeftHand);
            Bind(HumanBodyBones.RightShoulder);
            Bind(HumanBodyBones.RightUpperArm);
            Bind(HumanBodyBones.RightLowerArm);
            Bind(HumanBodyBones.RightHand);
            for (int i = (int)HumanBodyBones.LeftThumbProximal; i <= (int)HumanBodyBones.RightLittleDistal; i++)
                Bind((HumanBodyBones)i);
            TransformStreamHandle gazeAnchor = default;
            var anchor = animator.GetBoneTransform(HumanBodyBones.Head);
            if (anchor) gazeAnchor = animator.BindStreamTransform(anchor);
            gestureBones = new NativeArray<TransformStreamHandle>(handles.ToArray(), Unity.Collections.Allocator.Persistent);
            var overlay = AnimationScriptPlayable.Create(actionGraph, new GestureJob { bones = gestureBones, gazeAnchor = gazeAnchor }, 1);
            overlay.SetProcessInputs(false);
            actionGraph.Connect(actionMotion, 0, overlay, 0);
            overlay.SetInputWeight(0, 1f);
            actionOutput.SetSourcePlayable(overlay);
        }

        // 기존 컨트롤러 위에서만 클립을 재생하고 Host의 시작 틱으로 재생 위치를 맞춘다.
        private void RenderItemAction()
        {
            float t = interaction ? interaction.ActionSeconds : -1f;
            AnimationClip clip = interaction && interaction.Throwing ? throwClip : pushClip;
            float duration = PlayerInteraction.ThrowTime;
            bool pushing = interaction && interaction.Pushing;
            if (interaction && !pushing && !interaction.ActionActive && !interaction.Shelter)
            {
                float slap = interaction.SlapAge;
                if (!interaction.IsCarrying && slap >= 0f && slap < PlayerInteraction.SlapDuration)
                {
                    clip = slapClip;
                    t = slap;
                    duration = PlayerInteraction.SlapDuration;
                }
            }
            if (!clip || t < 0f || (pushing ? !interaction.PushReady : t >= duration))
            {
                StopItemAction();
                return;
            }

            if (!actionGraph.IsValid() || actionAnimator != animator || playingAction != clip)
            {
                StopItemAction();
                actionAnimator = animator;
                playingAction = clip;
                actionGraph = PlayableGraph.Create("Carry Action");
                actionMotion = AnimationClipPlayable.Create(actionGraph, clip);
                actionMotion.SetSpeed(0);
                actionOutput = AnimationPlayableOutput.Create(actionGraph, "Carry Action", animator);
                actionOutput.SetAnimationStreamSource(AnimationStreamSource.PreviousInputs);
                actionOutput.SetSortingOrder(500);
                if (clip == slapClip)
                    ConnectSlap();
                else
                    actionOutput.SetSourcePlayable(actionMotion);
                actionGraph.Play();
            }

            if (pushing)
            {
                // W를 놓거나 장애물을 만나면 현재 밀기 자세에서 정지한다.
                actionMotion.SetTime(Mathf.Repeat(interaction.PushSeconds, clip.length));
                actionOutput.SetWeight(Mathf.SmoothStep(0f, 1f, t / 0.14f));
                return;
            }
            actionMotion.SetTime(clip.length * Mathf.Clamp01(t / duration));
            actionOutput.SetWeight(Mathf.SmoothStep(0f, 1f, Mathf.Min(t / 0.1f, (duration - t) / 0.16f)));
        }

        private void StopItemAction()
        {
            if (actionGraph.IsValid()) actionGraph.Destroy();
            if (gestureBones.IsCreated) gestureBones.Dispose();
            actionAnimator = null;
            playingAction = null;
        }

        private PlayableGraph hitGraph;
        private Animator hitAnimator;
        private AnimationClipPlayable hitMotion;
        private AnimationScriptPlayable hitOverlay;
        private AnimationPlayableOutput hitOutput;

        // Compare only the Head bone with its first frame. Never copy the clip's neck,
        // hips, root or the initial head tilt onto the live controller pose.
        private struct HeadHitJob : IAnimationJob
        {
            public TransformStreamHandle head;
            public Vector3 bendAxis;
            public float rebound;
            public float side;

            public void ProcessRootMotion(AnimationStream stream) { }

            public void ProcessAnimation(AnimationStream stream)
            {
                var current = stream.GetInputStream(0);
                var rest = stream.GetInputStream(1);
                if (!current.isValid || !rest.isValid || !head.IsValid(stream) ||
                    !head.IsValid(current) || !head.IsValid(rest)) return;

                // Use the clip's angular excursion only. Its baked yaw would turn
                // the face the same way on hits from opposite sides.
                float amount = Quaternion.Angle(head.GetLocalRotation(rest), head.GetLocalRotation(current));
                float bend = Mathf.Min(46f, amount * 1.08f) - rebound;
                Quaternion recoil = Quaternion.AngleAxis(bend, bendAxis);
                Quaternion turn = Quaternion.AngleAxis(side * bend * 0.85f, Vector3.up);
                head.SetRotation(stream, recoil * turn * head.GetRotation(stream));
            }
        }

        private void RenderHeadHit()
        {
            float t = interaction ? interaction.HitAge : -1f;
            const float impact = 0.085f;
            const float recover = 0.40f;
            const float duration = 0.58f;
            if (!headHitClip || t < 0f || t >= duration || interaction.Shelter)
            {
                StopHeadHit();
                return;
            }

            if (!hitGraph.IsValid() || hitAnimator != animator)
            {
                StopHeadHit();
                var head = animator.GetBoneTransform(HumanBodyBones.Head);
                if (!head) return;
                hitAnimator = animator;
                hitGraph = PlayableGraph.Create("Directional Head Hit");
                hitOverlay = AnimationScriptPlayable.Create(hitGraph,
                    new HeadHitJob { head = animator.BindStreamTransform(head) }, 2);
                hitOverlay.SetProcessInputs(false);
                AnimationClipPlayable Sample(int port, float seconds)
                {
                    var sample = AnimationClipPlayable.Create(hitGraph, headHitClip);
                    sample.SetSpeed(0);
                    sample.SetTime(seconds);
                    hitGraph.Connect(sample, 0, hitOverlay, port);
                    hitOverlay.SetInputWeight(port, 1f);
                    return sample;
                }
                hitMotion = Sample(0, 0f);
                Sample(1, 0f);
                hitOutput = AnimationPlayableOutput.Create(hitGraph, "Head Only", animator);
                hitOutput.SetAnimationStreamSource(AnimationStreamSource.PreviousInputs);
                hitOutput.SetSortingOrder(600);
                hitOutput.SetSourcePlayable(hitOverlay);
                hitGraph.Play();
            }

            var job = hitOverlay.GetJobData<HeadHitJob>();
            float angle = (interaction.LocalHitYaw + 90f) * Mathf.Deg2Rad;
            Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            job.side = Mathf.Sin(angle);
            job.bendAxis = right * Mathf.Cos(angle) - forward * job.side;
            // Reach the original frame 8 peak quickly, then ease past neutral once.
            float phase = t < impact ? 0.25f * (t / impact)
                : Mathf.Lerp(0.25f, 1f, Mathf.InverseLerp(impact, recover, t));
            float bounce = Mathf.Sin(Mathf.PI * Mathf.InverseLerp(recover, duration, t));
            job.rebound = 6f * bounce * bounce;
            hitOverlay.SetJobData(job);
            hitMotion.SetTime(headHitClip.length * phase);
            hitOutput.SetWeight(Mathf.SmoothStep(0f, 1f, Mathf.Min(t / 0.018f, (duration - t) / 0.04f)));
        }

        private void StopHeadHit()
        {
            if (hitGraph.IsValid()) hitGraph.Destroy();
            hitAnimator = null;
        }

        private void OnDisable()
        {
            StopHeadHit();
            StopItemAction();
        }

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

        private static readonly int LocomotionStateHash = Animator.StringToHash("Base Layer.Locomotion");
        private static readonly int CrouchStateHash = Animator.StringToHash("Base Layer.Crouch");
        private float diagonalYaw;

        // Strafe clips also step forward. Use a single signed stride for diagonals
        // and turn the legs, so backward travel cannot blend with forward footwork.
        private static float DiagonalWeight(Vector2 heading)
        {
            float side = Mathf.Abs(heading.x);
            float longitudinal = Mathf.Abs(heading.y);
            return Mathf.SmoothStep(0f, 1f, Mathf.Min(side, longitudinal) / 0.65f);
        }

        private float GetLocomotionPlayback(Vector2 direction, float speed, float runWeight)
        {
            float lateral = direction.x * direction.x;
            bool backward = direction.y < 0f;
            float run = Mathf.Lerp((backward ? 3.2f : 3.35f) * 1.4f, 3.62f, lateral);
            float walk = Mathf.Lerp(backward ? 2.04f : 1.68f, 1.68f, lateral);
            float walkRate = Mathf.Clamp(speed / walk, 0.05f, 3.5f) * walkAnimationMultiplier;
            float runRate = Mathf.Clamp(speed / run, 0.05f, 3.5f) * runAnimationMultiplier;
            float diagonalSpeed = Mathf.Lerp(backward ? 2.04f : 1.68f,
                (backward ? 3.2f : 3.35f) * 1.4f, runWeight);
            return Mathf.Lerp(Mathf.Lerp(walkRate, runRate, runWeight),
                Mathf.Clamp(speed / diagonalSpeed, 0.05f, 3.5f)*0.8f, DiagonalWeight(direction));
        }

        private static float AlignLegs(ref Vector2 direction)
        {
            float weight = DiagonalWeight(direction.normalized);
            if (weight <= 0f) return 0f;
            float sign = Mathf.Sign(direction.y);
            float angle = Mathf.Atan2(direction.x * sign, Mathf.Abs(direction.y));
            float remaining = angle * (1f - weight);
            direction = new Vector2(Mathf.Sin(remaining), Mathf.Cos(remaining)) * (sign * direction.magnitude);
            return angle * Mathf.Rad2Deg * weight;
        }

        private Vector2 displayedHeadOffset;

        private void ApplyFreeLook()
        {
            if (!playerMovement || !Object || !Object.IsValid || !animator ||
                !animator.isActiveAndEnabled || !animator.isHuman || DeathView.Eliminated(this) ||
                (playerMovement && playerMovement.IsButlerGrabbed) || (interaction && interaction.Shelter))
            {
                displayedHeadOffset = default;
                return;
            }

            displayedHeadOffset = Vector2.MoveTowards(displayedHeadOffset, playerMovement.HeadOffset,
                Time.deltaTime * 540f);
            if (displayedHeadOffset.sqrMagnitude < .001f) return;
            var head = animator.GetBoneTransform(HumanBodyBones.Head);
            if (!head) return;
            var neck = animator.GetBoneTransform(HumanBodyBones.Neck);
            var basis = animator.transform.rotation;
            var turn = basis * Quaternion.Euler(displayedHeadOffset.x, displayedHeadOffset.y, 0f)
                * Quaternion.Inverse(basis);
            // Apply after the animated pose and carry IK, without rotating the spine or hands.
            var target = turn * head.rotation;
            if (neck) neck.rotation = Quaternion.Slerp(Quaternion.identity, turn, .35f) * neck.rotation;
            head.rotation = target;
        }

        [Header("Butler Neck Snap")]
        [Tooltip("붙잡힌 플레이어의 목 꺾임 회전값입니다. Z 부호를 바꾸면 반대 방향으로 꺾입니다.")]
        [SerializeField] private Vector3 butlerNeckSnapEuler = new Vector3(8f, 0f, -28f);
        [Tooltip("붙잡힌 플레이어의 머리 꺾임 회전값입니다. Z 부호를 바꾸면 반대 방향으로 꺾입니다.")]
        [SerializeField] private Vector3 butlerHeadSnapEuler = new Vector3(18f, 0f, -58f);
        [SerializeField, Min(1f)] private float butlerNeckSnapBlendSpeed = 36f;

        private float butlerNeckSnapWeight;

        private void ApplyButlerGrabPose()
        {
            if (playerMovement == null || !playerMovement.IsButlerGrabbed ||
                animator == null || !animator.isActiveAndEnabled || !animator.isHuman)
            {
                butlerNeckSnapWeight = 0f;
                return;
            }

            float neckTarget = playerMovement.IsButlerNeckSnapped ? 1f : 0f;
            butlerNeckSnapWeight = Mathf.MoveTowards(butlerNeckSnapWeight, neckTarget, Time.deltaTime * butlerNeckSnapBlendSpeed);
            if (butlerNeckSnapWeight <= 0f) return;
            PoseButlerBone(HumanBodyBones.Neck, butlerNeckSnapEuler, butlerNeckSnapWeight);
            PoseButlerBone(HumanBodyBones.Head, butlerHeadSnapEuler, butlerNeckSnapWeight);
        }

        private void PoseButlerBone(HumanBodyBones bone, Vector3 eulerOffset, float weight)
        {
            if (weight <= 0f) return;
            Transform target = animator.GetBoneTransform(bone);
            if (target == null) return;
            Quaternion offset = Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(eulerOffset), weight);
            target.localRotation = target.localRotation * offset;
        }

        private void LateUpdate()
        {
            ApplyFreeLook();
            ApplyButlerGrabPose();
            if (!animator || !animator.isActiveAndEnabled || !animator.isHuman ||
                Mathf.Abs(diagonalYaw) < 0.01f)
                return;
            int state = animator.GetCurrentAnimatorStateInfo(0).fullPathHash;
            if (state != LocomotionStateHash && state != CrouchStateHash)
                return;

            Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            Transform spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            if (!hips || !spine) return;
            Quaternion upperBody = spine.rotation;
            hips.rotation = Quaternion.AngleAxis(diagonalYaw, transform.up) * hips.rotation;
            // Crouched diagonal backsteps turn the torso with the hips.
            if (state == LocomotionStateHash)
                spine.rotation = upperBody;
        }

        // 네트워크 애니메이션 상태 저장
        public void UpdateAnimationState(SimpleKCC kcc, bool isSprinting, float targetSpeed, bool isCarrying)
        {
            if (!HasStateAuthority && !HasInputAuthority) return;

            Vector3 velocity = kcc.RealVelocity;
            Vector3 localVelocity = Quaternion.Inverse(kcc.TransformRotation) * velocity;

            Vector2 horizontalVelocity = new Vector2(localVelocity.x, localVelocity.z);

            float horizontalSpeed = horizontalVelocity.magnitude;
            bool crouchMoving = playerMovement != null && playerMovement.IsCrouching &&
                horizontalSpeed >= idleThreshold && horizontalSpeed > 0.001f;
            CarryHorizontalSpeed = isCarrying && kcc.IsGrounded && horizontalSpeed >= idleThreshold
                ? horizontalSpeed : 0f;
            LocomotionPlayback = 1f;
            CrouchPlayback = 1f;
            if (crouchMoving)
            {
                // Player01 기준 각 클립의 접지 구간에서 측정한 발의 수평 속도(m/s).
                // 전후진은 같은 클립을 쓰며, 대각선은 방향별 속도를 보간한다.
                Vector2 clipDirection = horizontalVelocity / horizontalSpeed;
                if (clipDirection.y < 0f && !isCarrying && kcc.IsGrounded)
                    AlignLegs(ref clipDirection);
                float sideways = clipDirection.x;
                float lateralSpeed = sideways < 0f ? 0.95f : 1.05f;
                float clipSpeed = Mathf.Lerp(1.31f, lateralSpeed, sideways * sideways);
                CrouchPlayback = Mathf.Clamp(horizontalSpeed / clipSpeed, 0.05f, 3.5f);
            }

            if (horizontalSpeed < idleThreshold)
            {
                AnimDirection = Vector2.zero;
                AnimSpeed = 0f;
            }
            else
            {
                float speedRatio = Mathf.Clamp01(horizontalSpeed / Mathf.Max(targetSpeed, 0.01f));
                float blendSpeed = speedRatio * (isSprinting ? 2f : 1f);

                Vector2 direction = horizontalVelocity.normalized;
                float treeSpeed = crouchMoving ? 1f : blendSpeed;
                if (!crouchMoving && !isCarrying && kcc.IsGrounded)
                {
                    // 이동 중에는 정지 모션을 섞어 보폭과 재생 속도가 동시에 줄어들지 않게 한다.
                    treeSpeed = Mathf.Max(1f, blendSpeed);
                    LocomotionPlayback = GetLocomotionPlayback(direction, horizontalSpeed, treeSpeed - 1f);
                }
                AnimDirection = direction * treeSpeed;
                AnimSpeed = blendSpeed;
            }

            AnimVerticalSpeed = velocity.y;
            AnimGrounded = kcc.IsGrounded;
            AnimCarrying = isCarrying;
        }

        // 각 플레이어 화면에서 애니메이션 재생
        public override void Render()
        {
            diagonalYaw = 0f;
            if (animator == null)
            {
                StopHeadHit();
                StopItemAction();
                return;
            }

            bool isButlerGrabbed = playerMovement != null && playerMovement.IsButlerGrabbed;
            bool isEliminated = DeathView.Eliminated(this);
            animator.SetBool(ButlerGrabbedHash, isButlerGrabbed && !isEliminated);
            if (isEliminated)
            {
                StopHeadHit();
                StopItemAction();
                return;
            }
            if (isButlerGrabbed)
            {
                StopHeadHit();
                StopItemAction();
                animator.SetFloat(MoveXHash, 0f);
                animator.SetFloat(MoveYHash, 0f);
                animator.SetFloat(MoveSpeedHash, 0f);
                animator.SetFloat(VerticalSpeedHash, 0f);
                animator.SetBool(GroundedHash, true);
                animator.SetBool(CarryingHash, false);
                animator.SetBool(JumpPreparingHash, false);
                if (hasLocomotionPlayback)
                    animator.SetFloat(LocomotionPlaybackHash, 1f);
                return;
            }

            RenderItemAction();
            RenderHeadHit();

            // 운반 중 모델만 짐 쪽을 향하므로 하체 Blend Tree의 이동 방향도 모델 기준으로 변환한다.
            Vector2 direction = AnimDirection;
            if (AnimGrounded && !AnimCarrying && animator.isHuman && direction.sqrMagnitude > 0.01f &&
                (playerMovement == null || !playerMovement.IsCrouching || direction.y < 0f))
            {
                diagonalYaw = AlignLegs(ref direction);
            }
            if (animator.TryGetComponent<LargeCarryHandIK>(out var handIK) && handIK.IsPosing)
            {
                Vector3 world = transform.rotation * new Vector3(direction.x, 0f, direction.y);
                Vector3 local = Quaternion.Inverse(animator.transform.rotation) * world;
                direction = new Vector2(local.x, local.z);
            }

            UpdateCarryMode();
            UpdatePickup();
            CarryableItem held = interaction != null && AnimCarrying ? interaction.HeldCarryable : null;
            int layer = animator.GetLayerIndex("CarryLowerBody");

            animator.SetFloat(VerticalSpeedHash, AnimVerticalSpeed);
            animator.SetBool(GroundedHash, AnimGrounded);
            animator.SetBool(CarryingHash, AnimCarrying);
            animator.SetBool("IsCrouching", playerMovement != null && playerMovement.IsCrouching);
            if (hasLocomotionPlayback)
                animator.SetFloat(LocomotionPlaybackHash, LocomotionPlayback > 0f ? LocomotionPlayback : 1f);
            if (hasCrouchPlayback)
                animator.SetFloat(CrouchPlaybackHash, CrouchPlayback > 0f ? CrouchPlayback : 1f);
            // ★ 네트워크 점프 준비 상태 확인
            bool isJumpPreparing = playerMovement != null && playerMovement.IsJumpPreparing;

            // ★ 실제 점프 이전에 점프 애니메이션 재생
            animator.SetBool(JumpPreparingHash, isJumpPreparing);

            bool carryJump = UpdateCarryJumpArms(isJumpPreparing);
            if (layer >= 0 && handIK && held && held.Object && held.Object.IsValid && AnimGrounded && !playingPickup && !carryJump && hasCarryPlayback && hasCarryLegPlayback)
            {
                UpdateCarryWalk(direction.normalized, CarryHorizontalSpeed, layer, Time.deltaTime, held.IsSoloDragging, held.Size == ItemSize.Large, handIK);
            }
            else
            {
                ResetCarryWalk();
                if (layer >= 0) animator.SetLayerWeight(layer, carryJump ? 0f : Mathf.MoveTowards(animator.GetLayerWeight(layer), 0f, Time.deltaTime * carryLowerBodyBlendSpeed));
                if (handIK)
                {
                    handIK.DragYaw = 0f;
                    handIK.DragStride = 1f;
                }
                if (hasCarryPlayback) animator.SetFloat(CarryPlaybackHash, 1f);
                if (hasCarryLegPlayback) animator.SetFloat(CarryLegPlaybackHash, 1f);
                animator.SetFloat(MoveXHash, direction.x, dampTime, Time.deltaTime);
                animator.SetFloat(MoveYHash, direction.y, dampTime, Time.deltaTime);
                animator.SetFloat(MoveSpeedHash, AnimSpeed, dampTime, Time.deltaTime);
            }
        }
        // 기존 네트워크 운반 상태로 대형 운반 모션 선택 (모든 클라이언트)
        private void UpdateCarryMode()
        {
            if (checkedAnimator != animator || checkedController != animator.runtimeAnimatorController)
            {
                checkedAnimator = animator;
                animator.applyRootMotion = false;
                pickupLayer = animator.GetLayerIndex("PickupLowerBody");
                carryJumpLayer = animator.GetLayerIndex("CarryJumpArms");
                playingPickup = false;
                checkedController = animator.runtimeAnimatorController;
                hasCarryMode = false;
                hasCrouchPlayback = false;
                hasLocomotionPlayback = false;
                hasCarryPlayback = false;
                hasCarryLegPlayback = false;
                foreach (AnimatorControllerParameter parameter in animator.parameters)
                {
                    if (parameter.type != AnimatorControllerParameterType.Float) continue;
                    if (parameter.nameHash == CarryModeHash) hasCarryMode = true;
                    if (parameter.nameHash == CrouchPlaybackHash) hasCrouchPlayback = true;
                    if (parameter.nameHash == LocomotionPlaybackHash) hasLocomotionPlayback = true;
                    if (parameter.nameHash == CarryPlaybackHash) hasCarryPlayback = true;
                    if (parameter.nameHash == CarryLegPlaybackHash) hasCarryLegPlayback = true;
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

        private static bool IsAirState(int state) => state == JumpStateHash || state == FallStateHash;

        // 준비 틱이 생략돼도 Any State → Jump가 평가되는 첫 프레임부터 팔을 보호한다.
        // 착지는 별도 상태 없이 Jump/Fall → Carry 전환이 끝날 때까지 유지한다.
        private bool UpdateCarryJumpArms(bool preparing)
        {
            if (carryJumpLayer < 0) return false;

            var current = animator.GetCurrentAnimatorStateInfo(0);
            bool inAir = preparing || !AnimGrounded || IsAirState(current.fullPathHash) ||
                (animator.IsInTransition(0) && IsAirState(animator.GetNextAnimatorStateInfo(0).fullPathHash));
            bool hold = AnimCarrying && !playingPickup && inAir;
            float weight = animator.GetLayerWeight(carryJumpLayer);
            if (hold && weight <= 0f && current.fullPathHash == CarryStateHash)
            {
                // 기존 Carry 보행 주기에서 이어 받아 손이 튀지 않도록 한다.
                animator.Play(ArmPoseHash, carryJumpLayer, Mathf.Repeat(current.normalizedTime, 1f));
            }

            float next = playingPickup ? 0f : hold ? 1f : Mathf.MoveTowards(weight, 0f, Time.deltaTime / ArmReleaseTime);
            animator.SetLayerWeight(carryJumpLayer, next);
            return hold;
        }

        // 짐을 들면 기본 운반 보행을 유지하고 후진할 때만 하체를 교체한다.
        private bool carryBacking;
        private float carrySpeed, carryYaw, carryWeight;

        private void UpdateCarryWalk(Vector2 travel, float speed, int layer, float dt, bool dragging, bool large, LargeCarryHandIK ik)
        {
            // 한 틱의 정지나 속도 변화가 걸음 주기와 방향을 바로 바꾸지 않도록 한다.
            carrySpeed = Mathf.Lerp(carrySpeed, speed, 1f - Mathf.Exp(-18f * dt));
            if (carrySpeed < 0.01f) carrySpeed = 0f;
            float amount = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.06f, 0.55f, carrySpeed));
            float run = large ? 0f : Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.65f, 2.85f, carrySpeed));
            bool moving = speed > 0.1f && travel.sqrMagnitude > 0.5f;
            // 횡이동 경계의 작은 속도 오차로 전진·후진이 반복 전환되지 않게 한다.
            if (moving && Mathf.Abs(travel.y) > 0.22f) carryBacking = travel.y < 0f;
            else if (amount <= 0f) carryBacking = false;

            bool useOverlay = carryBacking && animator.GetCurrentAnimatorStateInfo(0).fullPathHash == CarryStateHash;
            carryWeight = Mathf.MoveTowards(carryWeight, useOverlay ? amount : 0f, dt * Mathf.Clamp(carryLowerBodyBlendSpeed, 1f, 8f));
            animator.SetLayerWeight(layer, carryWeight);

            // 좌우 보행 슬롯에 같은 클립이 들어 있어 빈손 보행처럼 다리만 이동축으로 회전한다.
            animator.SetFloat(MoveXHash, 0f);
            animator.SetFloat(MoveYHash, carryWeight > 0f || useOverlay ? -1f - run : amount * (1f + run));
            animator.SetFloat(MoveSpeedHash, amount * (1f + run));
            float stride = dragging ? Mathf.Clamp(dragStride, 0.45f, 0.9f) : Mathf.Clamp(carryBackStride, 0.65f, 1f);
            float legSpeed = Mathf.Lerp(1.1f, 2.23f, run) * stride;
            animator.SetFloat(CarryLegPlaybackHash, Mathf.Clamp(carrySpeed / legSpeed, 0f, 3.5f));
            float walkRate = carrySpeed / Mathf.Lerp(0.94f, 3f, run);
            animator.SetFloat(CarryPlaybackHash, Mathf.Lerp(1f, Mathf.Clamp(walkRate, 0.35f, 2f), amount));

            float target = carryYaw;
            if (moving)
            {
                Vector2 axis = carryBacking ? -travel : travel;
                target = Mathf.Atan2(axis.x, Mathf.Max(0f, axis.y)) * Mathf.Rad2Deg;
            }
            else if (amount < 0.95f) target = 0f;
            float turn = Mathf.Lerp(carryYaw, target, 1f - Mathf.Exp(-22f * dt));
            carryYaw = Mathf.MoveTowards(carryYaw, turn, dt * 360f);
            ik.DragYaw = carryYaw;
            ik.DragStride = Mathf.Lerp(1f, stride, carryWeight);
        }

        private void ResetCarryWalk()
        {
            carrySpeed = carryYaw = carryWeight = 0f;
            carryBacking = false;
        }

        public void SetCharacterAnimator(Animator newAnimator)
        {
            ResetCarryWalk();
            if (animator != null && pickupLayer >= 0 && animator.runtimeAnimatorController == checkedController)
            {
                animator.SetLayerWeight(pickupLayer, 0f);
                animator.SetBool(PickupActiveHash, false);
            }
            if (animator != null && carryJumpLayer >= 0 && animator.runtimeAnimatorController == checkedController)
                animator.SetLayerWeight(carryJumpLayer, 0f);
            carryJumpLayer = -1;
            checkedAnimator = null;
            pickupLayer = -1;
            playingPickup = false;
            animator = newAnimator;
            if (animator != null) animator.applyRootMotion = false;
        }
    }
}
