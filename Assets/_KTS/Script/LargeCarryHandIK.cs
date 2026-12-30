using UnityEngine;
using UnityEngine.Animations.Rigging;

namespace KTS
{
    // 가구의 HandTarget은 읽기 전용이다. Carry 평가 후 선택된 모델의 본만 보정한다.
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-50)]
    public class LargeCarryHandIK : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private PlayerInteraction interaction;
        [SerializeField] private Rig carryRig;
        [SerializeField] private Transform leftIKTarget;
        [SerializeField] private Transform rightIKTarget;

        [Header("Solo drag / Medium carry")]
        [Tooltip("혼자 끌 때 팔꿈치가 굽는 각도. 0도는 완전히 편 상태입니다.")]
        [SerializeField, Range(18f, 60f)] private float dragBend = 32f;
        [SerializeField, Range(25f, 70f)] private float mediumBend = 43f;
        [Tooltip("중형 짐의 접촉점을 유지하면서 손목을 올리는 각도입니다.")]
        [SerializeField, Range(0f, 30f)] private float mediumWristLift = 21f;
        [Tooltip("중대형 짐을 들 때 팔꿈치가 이 각도보다 펴지지 않게 합니다.")]
        [SerializeField, Range(15f, 40f)] private float minimumCarryBend = 28f;
        private Quaternion stepHips, stepSpine;
        private Quaternion leftThighPose, rightThighPose, leftKneePose, rightKneePose, leftAnklePose, rightAnklePose;
        private bool stepApplied;
        internal float DragStride { get; set; } = 1f;
        internal float DragYaw { get; set; }
        private CarryableItem mediumItem;
        private Vector3 mediumShift;
        private Quaternion mediumLean = Quaternion.identity;

        [Header("Upright Carry")]
        [Tooltip("골반에서 목까지의 목표 기울기(도). 0은 수직, 양수는 앞으로 기울입니다.")]
        [SerializeField, Range(-8f, 12f)] private float torsoLean = 0f;
        [Tooltip("원본 클립에서 한 프레임에 허용하는 척추 보정의 최대 각도입니다.")]
        [SerializeField, Range(0f, 80f)] private float maxSpineCorrection = 35f;
        [Tooltip("모델 중심에서 양손 접촉점 중앙까지의 수평 거리(m). 짐과 KCC는 움직이지 않습니다.")]
        [SerializeField, Range(0.24f, 0.40f)] private float gripDistance = 0.305f;
        [Tooltip("발을 포함한 시각 자세의 최대 수평 보정 거리(m)")]
        [SerializeField, Range(0f, 0.65f)] private float maxStanceShift = 0.48f;
        [Tooltip("낮은 끝에서 잡을 때 발을 고정하고 무릎으로 낮출 수 있는 거리(m)")]
        [SerializeField, Range(0f, 0.28f)] private float maxKneeDrop = 0.28f;

        [Header("Elbows")]
        [Tooltip("어깨에서 본 팔꿈치 방향(m). X는 양쪽 바깥, Y는 위, Z는 몸 앞입니다.")]
        [SerializeField] private Vector3 elbowOffset = new Vector3(0.06f, -0.25f, -0.065f);
        [SerializeField, Range(40f, 105f)] private float elbowBend = 78f;
        [SerializeField, Range(0f, 45f)] private float maxShoulderCorrection = 42f;
        [SerializeField, Min(0f)] private float strainAmplitude = 0.025f;

        [Header("Palm and Fingers")]
        [Tooltip("손목에서 손바닥 접촉점까지의 거리(m). 손가락 쪽은 손 로컬 +Y, 손바닥 면은 +Z입니다.")]
        [SerializeField, Min(0f)] private float palmAlongHand = 0.095f;
        [SerializeField, Min(0f)] private float palmDepth = 0.0685f;
        [SerializeField, Range(0f, 30f)] private float fingerInwardAngle = 0f;
        [Tooltip("Player01 손 메시 기준 굽힘 비율입니다. 0이면 원본 손가락 애니메이션을 유지합니다.")]
        [SerializeField, Range(0f, 1f)] private float fingerCurl = 1f;
        [Tooltip("HandTarget 기준 자세에서 추가할 손 로컬 회전(도). 회전해도 접촉점은 유지됩니다.")]
        [SerializeField] private Vector3 leftRotationOffset;
        [SerializeField] private Vector3 rightRotationOffset;
        [SerializeField] private bool drawContactDebug;

        private TwoBoneIKConstraint leftArm, rightArm;
        private Transform hips, spine, neck, leftIndex, rightIndex;
        private Quaternion restRotation;
        private Transform leftFoot, rightFoot;
        private Vector3 animatedHipPosition;
        private bool stanceApplied;
        private bool carryLeanApplied;
        private Quaternion carrySpinePose;
        private CarryableItem currentItem;
        private BoxCollider boundsBox;
        private float strain;
        private bool ready;
        public bool IsPosing { get; private set; }

        private void Awake()
        {
            restRotation = transform.localRotation;
            if (interaction == null) interaction = GetComponentInParent<PlayerInteraction>(true);
            if (carryRig == null || leftIKTarget == null || rightIKTarget == null) return;

            // 자동 Rig가 숙인 자세로 먼저 팔을 풀지 않게 한다. 기존 두 Constraint의 본과 Target을
            // 그대로 사용하되 실제 계산은 Carry 평가 후 LateUpdate에서 상체 → 팔 순으로 한 번만 한다.
            carryRig.weight = 0f;
            foreach (var arm in carryRig.GetComponentsInChildren<TwoBoneIKConstraint>(true))
            {
                if (!arm.IsValid()) continue;
                if (arm.data.target == leftIKTarget) leftArm = arm;
                if (arm.data.target == rightIKTarget) rightArm = arm;
            }

            var animator = GetComponent<Animator>();
            if (animator != null && animator.isHuman)
            {
                hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                spine = animator.GetBoneTransform(HumanBodyBones.Spine);
                neck = animator.GetBoneTransform(HumanBodyBones.Neck);
                leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
                leftIndex = animator.GetBoneTransform(HumanBodyBones.LeftIndexProximal);
                rightIndex = animator.GetBoneTransform(HumanBodyBones.RightIndexProximal);
            }

            ready = leftArm != null && rightArm != null && hips != null && spine != null && neck != null;
            if (!ready) Debug.LogWarning("운반 IK의 양팔 Constraint, Target, Hips, Spine, Neck 연결을 확인하세요.", this);
        }

        private bool TryGetItem(out CarryableItem item)
        {
            item = null;
            if (!ready || interaction == null || interaction.Object == null || !interaction.Object.IsValid) return false;
            var held = interaction.HeldItem;
            if (held == null || !held.IsValid || !held.TryGetComponent(out item)) return false;
            return item.Object != null && item.Object.IsValid && item.IsCarried;
        }

        private void Update()
        {
            RestoreStance();
            // PlayerAnimation.Render가 이동 방향을 변환할 수 있게 시각 모델의 방향만 먼저 맞춘다.
            if (TryGetItem(out var item) && item.Size == ItemSize.Large && FaceGrip(item.GetCarrierGripPoint(interaction.Object))) return;
            ResetPose();
        }

        private bool FaceGrip(Transform grip)
        {
            if (grip == null) return false;
            Vector3 forward = Vector3.ProjectOnPlane(-grip.forward, Vector3.up);
            if (forward.sqrMagnitude < 0.0001f) return false;
            transform.rotation = Quaternion.LookRotation(forward, Vector3.up);
            IsPosing = true;
            return true;
        }

        private bool PosePush()
        {
            if (!ready || !interaction || !interaction.Object || !interaction.Object.IsValid ||
                !interaction.GetPushHands(out var l, out var r, out var ln, out var rn)) return false;

            float blend = Mathf.SmoothStep(0f, 1f, interaction.ActionSeconds / 0.14f);
            if (blend <= 0f) return false;
            transform.rotation = Quaternion.LookRotation(interaction.PushDirection, Vector3.up);
            IsPosing = true;
            SetPushWrist(leftIKTarget, l, ln, leftRotationOffset);
            SetPushWrist(rightIKTarget, r, rn, rightRotationOffset);

            // 낮은 짐에만 상체와 무릎을 보정한다. 이동 루트와 충돌체는 건드리지 않는다.
            Vector3 goal = (leftIKTarget.position + rightIKTarget.position) * 0.5f;
            Vector3 shoulders = (leftArm.data.root.position + rightArm.data.root.position) * 0.5f;
            float deficit = Mathf.Max(MissingReach(leftArm), MissingReach(rightArm));
            if (deficit > 0f)
            {
                Vector3 axis = Vector3.Cross(shoulders - spine.position, goal - shoulders);
                if (axis.sqrMagnitude > 0.000001f)
                {
                    carrySpinePose = spine.localRotation;
                    carryLeanApplied = true;
                    float low = Mathf.InverseLerp(1f, 0.42f, goal.y - transform.position.y);
                    float angle = Mathf.Min(maxSpineCorrection + 20f * low, deficit * Mathf.Rad2Deg /
                        Mathf.Max(0.1f, Vector3.Distance(shoulders, spine.position)));
                    spine.rotation = Quaternion.AngleAxis(angle * blend, axis.normalized) * spine.rotation;
                }
                deficit = Mathf.Max(MissingReach(leftArm), MissingReach(rightArm));
                if (deficit > 0f && leftFoot && rightFoot && shoulders.y > goal.y)
                {
                    animatedHipPosition = hips.localPosition;
                    stanceApplied = true;
                    Vector3 lf = leftFoot.position, rf = rightFoot.position;
                    float low = Mathf.InverseLerp(1f, 0.42f, goal.y - transform.position.y);
                    hips.position += Vector3.down * (Mathf.Min(deficit, maxKneeDrop + 0.18f * low) * blend);
                    PlantFoot(leftFoot, lf);
                    PlantFoot(rightFoot, rf);
                }
            }
            CarryArm(leftArm, -1f, blend);
            CarryArm(rightArm, 1f, blend);
            FlattenFingers(leftIndex, leftIKTarget.up, blend);
            FlattenFingers(rightIndex, rightIKTarget.up, blend);
            return true;
        }

        private void SetPushWrist(Transform target, Vector3 contact, Vector3 normal, Vector3 offset)
        {
            Vector3 along = normal.y > 0.6f ? interaction.PushDirection : Vector3.up;
            Vector3 fingers = Vector3.ProjectOnPlane(along, normal).normalized;
            Quaternion rotation = Quaternion.LookRotation(-normal, fingers) * Quaternion.Euler(offset);
            target.SetPositionAndRotation(contact - rotation * PalmOffset, rotation);
        }

        private static void FlattenFingers(Transform joint, Vector3 along, float blend)
        {
            for (int i = 0; i < 3 && joint && joint.childCount > 0; i++)
            {
                Transform child = joint.GetChild(0);
                Quaternion turn = Quaternion.FromToRotation(child.position - joint.position, along);
                joint.rotation = Quaternion.Slerp(Quaternion.identity, turn, blend) * joint.rotation;
                joint = child;
            }
        }

        private Pose lastBoardGrip;
        private float boardBlend;
        private float lastPull;

        private bool PoseBoard()
        {
            if (!ready || !interaction || !interaction.Object || !interaction.Object.IsValid ||
                interaction.IsCarrying || interaction.ActionActive || interaction.Shelter || DeathView.Eliminated(interaction))
            {
                boardBlend = 0f;
                return false;
            }

            bool gripping = interaction.TryBoardPose(out Pose grip, out float progress);
            if (gripping)
            {
                lastBoardGrip = grip;
                boardBlend = Mathf.SmoothStep(0f, 1f, interaction.BoardHoldTime / 0.16f);
                // Two preparatory tugs and a stronger final pull, timed by the host.
                float phase = Mathf.InverseLerp(0.10f, 1f, progress);
                float pulse = Mathf.Sin(phase * 2.5f * Mathf.PI);
                lastPull = pulse * pulse * Mathf.Lerp(0.60f, 1f, phase);
            }
            else
            {
                boardBlend = Mathf.MoveTowards(boardBlend, 0f, Time.deltaTime / 0.15f);
                if (boardBlend <= 0f) return false;
                grip = lastBoardGrip;
                grip.position -= grip.forward * (0.12f * (1f - boardBlend));
            }

            float weight = boardBlend;
            transform.rotation = Quaternion.Slerp(transform.rotation,
                Quaternion.LookRotation(grip.forward, Vector3.up), weight);
            IsPosing = true;
            Vector3 l = grip.position - grip.right * 0.215f;
            Vector3 r = grip.position + grip.right * 0.215f;
            Quaternion left = grip.rotation * Quaternion.Euler(leftRotationOffset);
            Quaternion right = grip.rotation * Quaternion.Euler(rightRotationOffset);
            leftIKTarget.SetPositionAndRotation(l - left * PalmOffset, left);
            rightIKTarget.SetPositionAndRotation(r - right * PalmOffset, right);

            // Keep the contact points fixed while the torso rocks away from the door.
            animatedHipPosition = hips.localPosition;
            stanceApplied = true;
            Vector3 lf = leftFoot ? leftFoot.position : Vector3.zero;
            Vector3 rf = rightFoot ? rightFoot.position : Vector3.zero;
            Vector3 shoulders = (leftArm.data.root.position + rightArm.data.root.position) * 0.5f;
            Vector3 wrists = (leftIKTarget.position + rightIKTarget.position) * 0.5f;
            float low = Mathf.InverseLerp(0.15f, 0.55f, shoulders.y - wrists.y);
            float high = Mathf.InverseLerp(0.1f, 0.48f, wrists.y - shoulders.y);
            Vector3 shift = Vector3.ProjectOnPlane(grip.position - shoulders, Vector3.up)
                - transform.forward * Mathf.Lerp(0.40f, 0.29f, high);
            hips.position += (Vector3.ClampMagnitude(shift, maxStanceShift)
                - Vector3.up * (low * maxKneeDrop + lastPull * 0.025f * (1f - high))) * weight;
            carrySpinePose = spine.localRotation;
            carryLeanApplied = true;
            float lean = 7f + 12f * low - 15f * lastPull;
            spine.rotation = Quaternion.AngleAxis(lean * weight, transform.right) * spine.rotation;

            float shortfall = Mathf.Max(MissingReach(leftArm), MissingReach(rightArm));
            if (shortfall > 0f)
            {
                shoulders = (leftArm.data.root.position + rightArm.data.root.position) * 0.5f;
                Vector3 correction = (wrists - shoulders).normalized * (shortfall + 0.015f);
                correction.y = Mathf.Clamp(correction.y, -0.12f, 0.055f);
                hips.position += Vector3.ClampMagnitude(correction, 0.16f) * weight;
            }
            if (leftFoot) PlantFoot(leftFoot, lf);
            if (rightFoot) PlantFoot(rightFoot, rf);
            CarryArm(leftArm, -1f, weight);
            CarryArm(rightArm, 1f, weight);
            CurlFingers(leftIndex, leftArm.data.tip, l, -grip.forward, 0.035f, weight);
            CurlFingers(rightIndex, rightArm.data.tip, r, -grip.forward, 0.035f, weight);
            return true;
        }

        private void LateUpdate()
        {
            if (PoseBoard() || PosePush()) { mediumItem = null; return; }
            if (!TryGetItem(out var item))
            {
                mediumItem = null;
                ResetPose();
                return;
            }
            if (item.Size != ItemSize.Medium) mediumItem = null;
            ApplyBackstep();
            if (item.Size != ItemSize.Large)
            {
                PoseCarry(item);
                return;
            }
            if (!item.TryGetHandTargets(interaction.Object, out var left, out var right) || !FaceGrip(left.parent))
            {
                ResetPose();
                return;
            }

            if (currentItem != item)
            {
                currentItem = item;
                boundsBox = item.GetComponent<BoxCollider>();
            }

            // 가구에 기록한 월드 접촉점과 방향을 그대로 사용한다. 자세를 맞춘 뒤 팔을 한 번만 푼다.
            animatedHipPosition = hips.localPosition;
            stanceApplied = true;
            AlignTorso();
            SetWrist(leftIKTarget, left, -1f, leftRotationOffset);
            SetWrist(rightIKTarget, right, 1f, rightRotationOffset);
            bool dragging = item.IsSoloDragging;
            AdjustStance((left.position + right.position) * 0.5f, dragging);

            bool oneMoving = (bool)item.FirstCarrierStraining != (bool)item.SecondCarrierStraining;
            bool effort = oneMoving && item.IsCarrierStraining(interaction.Object);
            strain = Mathf.MoveTowards(strain, effort ? 1f : 0f, Time.deltaTime * 10f);
            float shake = strain * strainAmplitude * Mathf.Sin(Time.time * 2f * Mathf.PI * 12f);
            float bend = dragging ? dragBend : elbowBend;
            SolveArm(leftArm, -1f, shake, bend, minimumCarryBend);
            SolveArm(rightArm, 1f, -shake, bend, minimumCarryBend);
            CurlIndex(leftIndex, leftArm.data.tip, left);
            CurlIndex(rightIndex, rightArm.data.tip, right);
        }

        // 물건 로컬 좌표에 고정한 접촉점을 픽업부터 내려놓기 전까지 추적한다.
        private void PoseCarry(CarryableItem item)
        {
            if (!item.TryGetComponent(out BoxCollider box)) return;
            float blend = item.IsPickingUp
                ? Mathf.SmoothStep(0f, 1f, item.PickupRenderSeconds / CarryableItem.PickupDescent)
                : 1f;
            if (blend <= 0f) return;

            if (!CarryContacts.TryGet(item.ItemName, out var left, out var right))
            {
                // 기본 박스 및 별도 데이터가 없는 물건은 양 옆면의 가까운 쪽을 잡는다.
                Vector3 half = box.size * 0.5f;
                Vector3 center = box.center - Vector3.forward * (half.z * 0.65f);
                left = new CarryContacts.Contact(center + Vector3.left * half.x, Vector3.left);
                right = new CarryContacts.Contact(center + Vector3.right * half.x, Vector3.right);
            }

            Transform basis = box.transform;
            Vector3 l = basis.TransformPoint(left.point), r = basis.TransformPoint(right.point);
            Vector3 ln = basis.TransformDirection(left.normal), rn = basis.TransformDirection(right.normal);
            bool medium = item.Size == ItemSize.Medium;
            float lift = medium ? mediumWristLift : 0f;
            SetCarryWrist(leftIKTarget, l, ln, basis.up, -1f, leftRotationOffset, lift);
            SetCarryWrist(rightIKTarget, r, rn, basis.up, 1f, rightRotationOffset, lift);

            if (item.Size == ItemSize.Small && interaction.Throwing && interaction.ActionActive)
            {
                // 양손 운반에서 왼손을 먼저 풀고 오른손은 물건이 떠나는 순간까지 따라간다.
                float frame = Mathf.Max(0f, interaction.ActionSeconds) * 30f;
                float support = 1f - Mathf.SmoothStep(0f, 1f, frame / 3f);
                if (support > 0f)
                {
                    CarryArm(leftArm, -1f, support);
                    CurlFingers(leftIndex, leftArm.data.tip, l, ln, float.PositiveInfinity, support);
                }
                CarryArm(rightArm, 1f, 1f);
                CurlFingers(rightIndex, rightArm.data.tip, r, rn, float.PositiveInfinity, 1f);
                return;
            }

            // 짐의 접촉점은 그대로 두고 중형 보행의 척추·골반 보정만 모델 기준으로 완화한다.
            float follow = mediumItem == item ? 1f - Mathf.Exp(-20f * Time.deltaTime) : 1f;
            if (medium) mediumItem = item;
            Quaternion lean = Quaternion.identity;
            float bend = medium ? mediumBend : 0f;
            float shortage = Mathf.Max(MissingReach(leftArm, bend), MissingReach(rightArm, bend));
            if (shortage > 0f)
            {
                Vector3 shoulders = (leftArm.data.root.position + rightArm.data.root.position) * 0.5f;
                Vector3 toward = (leftIKTarget.position + rightIKTarget.position) * 0.5f - shoulders;
                Vector3 axis = Vector3.Cross(shoulders - spine.position, toward);
                if (axis.sqrMagnitude > 0.000001f)
                {
                    float radius = Mathf.Max(0.01f, Vector3.Distance(shoulders, spine.position));
                    float angle = Mathf.Min(18f, shortage / radius * Mathf.Rad2Deg);
                    lean = Quaternion.AngleAxis(angle * blend, transform.InverseTransformDirection(axis));
                }
            }
            if (medium) lean = mediumLean = Quaternion.Slerp(mediumLean, lean, follow);
            if (lean != Quaternion.identity)
            {
                carrySpinePose = spine.localRotation;
                carryLeanApplied = true;
                spine.rotation = transform.rotation * lean * Quaternion.Inverse(transform.rotation) * spine.rotation;
            }

            // 여유가 생겼을 때도 보정량을 서서히 0으로 되돌려 지지발이 튀지 않게 한다.
            if (medium && leftFoot && rightFoot)
            {
                float gap = Mathf.Max(MissingReach(leftArm, bend), MissingReach(rightArm, bend));
                Vector3 toward = (leftIKTarget.position + rightIKTarget.position - leftArm.data.root.position - rightArm.data.root.position) * 0.5f;
                toward.y = Mathf.Min(0f, toward.y);
                Vector3 shift = transform.InverseTransformDirection(toward.normalized) * (Mathf.Clamp(gap, 0f, 0.095f) * blend);
                mediumShift = Vector3.Lerp(mediumShift, shift, follow);
                if (mediumShift.sqrMagnitude > 0.00000001f)
                {
                    animatedHipPosition = hips.localPosition;
                    stanceApplied = true;
                    Vector3 lf = leftFoot.position, rf = rightFoot.position;
                    hips.position += transform.TransformDirection(mediumShift);
                    PlantFoot(leftFoot, lf);
                    PlantFoot(rightFoot, rf);
                }
            }
            CarryArm(leftArm, -1f, blend, medium ? mediumBend : elbowBend, medium ? minimumCarryBend : 0f);
            CarryArm(rightArm, 1f, blend, medium ? mediumBend : elbowBend, medium ? minimumCarryBend : 0f);
            CurlFingers(leftIndex, leftArm.data.tip, l, ln, float.PositiveInfinity, blend);
            CurlFingers(rightIndex, rightArm.data.tip, r, rn, float.PositiveInfinity, blend);
        }

        private static float MissingReach(TwoBoneIKConstraint arm, float bend = 0f)
        {
            ref var data = ref arm.data;
            float a = UpperLength(arm), b = Vector3.Distance(data.mid.position, data.tip.position);
            float length = Mathf.Sqrt(a * a + b * b + 2f * a * b * Mathf.Cos(bend * Mathf.Deg2Rad));
            return Vector3.Distance(data.root.position, data.target.position) - length;
        }

        private void SetCarryWrist(Transform target, Vector3 point, Vector3 normal, Vector3 up,
            float side, Vector3 offset, float lift)
        {
            Vector3 fingers = Vector3.Cross(up, normal) * -side;
            // 손가락 방향을 표면을 따라 아래로 돌리면 같은 접점에서 손목이 올라간다.
            if (lift > 0f) fingers = Vector3.RotateTowards(fingers.normalized, Vector3.ProjectOnPlane(-up, normal).normalized, lift * Mathf.Deg2Rad, 0f);
            Quaternion rotation = Quaternion.LookRotation(-normal, fingers)
                * Quaternion.AngleAxis(-side * fingerInwardAngle, Vector3.forward) * Quaternion.Euler(offset);
            target.SetPositionAndRotation(point - rotation * PalmOffset, rotation);
        }

        private void CarryArm(TwoBoneIKConstraint arm, float side, float blend, float bend = -1f, float minimum = 0f)
        {
            Transform wrist = arm.data.tip;
            Transform upper = arm.data.root, elbow = arm.data.mid, clavicle = upper.parent;
            Quaternion shoulderPose = clavicle.localRotation, upperPose = upper.localRotation;
            Quaternion elbowPose = elbow.localRotation, wristPose = wrist.localRotation;
            SolveArm(arm, side, 0f, bend < 0f ? elbowBend : bend, minimum);
            // 손목뿐 아니라 팔꿈치와 쇄골도 원본 Carry에서 부드럽게 전환한다.
            clavicle.localRotation = Quaternion.Slerp(shoulderPose, clavicle.localRotation, blend);
            upper.localRotation = Quaternion.Slerp(upperPose, upper.localRotation, blend);
            elbow.localRotation = Quaternion.Slerp(elbowPose, elbow.localRotation, blend);
            wrist.localRotation = Quaternion.Slerp(wristPose, wrist.localRotation, blend);
        }

        private void AlignTorso()
        {
            // 골반-목 축의 앞뒤 기울기만 정렬한다. 좌우 체중 이동, 하체와 원래 시선은 보존한다.
            Vector3 side = transform.right;
            Vector3 from = Vector3.ProjectOnPlane(neck.position - spine.position, side);
            Vector3 offset = Vector3.ProjectOnPlane(spine.position - hips.position, side);
            Vector3 up = Quaternion.AngleAxis(torsoLean, side) * Vector3.up;
            float along = Vector3.Dot(offset, up);
            float radius = Mathf.Sqrt(Mathf.Max(0f, from.sqrMagnitude - offset.sqrMagnitude + along * along));
            Vector3 to = up * (along + radius) - offset;
            if (from.sqrMagnitude < 0.0001f || to.sqrMagnitude < 0.0001f) return;
            Quaternion gaze = neck.rotation;
            Quaternion correction = Quaternion.FromToRotation(from, to);
            spine.rotation = Quaternion.RotateTowards(Quaternion.identity, correction, maxSpineCorrection) * spine.rotation;
            neck.rotation = gaze;
        }

        // +Z(파랑)는 가구 밖으로 나오는 표면 법선, +Y(초록)는 손가락이 뻗는 방향이다.
        // Player01 손의 +Z는 손바닥 면, +Y는 Hand → Index1이다. 접촉 오프셋은 월드 m 단위다.
        private Vector3 PalmOffset => new Vector3(0f, palmAlongHand, palmDepth);

        private void SetWrist(Transform target, Transform contact, float side, Vector3 offset)
        {
            Quaternion rotation = Quaternion.LookRotation(-contact.forward, contact.up)
                * Quaternion.AngleAxis(-side * fingerInwardAngle, Vector3.forward) * Quaternion.Euler(offset);
            target.SetPositionAndRotation(contact.position - rotation * PalmOffset, rotation);
        }

        // 손을 고정하고 캐릭터별 팔 길이와 높이 차로 필요한 어깨의 전후 이동량을 계산한다.
        private float DragShift(TwoBoneIKConstraint arm, Vector3 correction)
        {
            float a = UpperLength(arm), b = Vector3.Distance(arm.data.mid.position, arm.data.tip.position);
            float reachSq = a * a + b * b + 2f * a * b * Mathf.Cos(dragBend * Mathf.Deg2Rad);
            Vector3 delta = arm.data.target.position - arm.data.root.position - correction;
            float depth = Vector3.Dot(delta, transform.forward);
            return depth - Mathf.Sqrt(Mathf.Max(0f, reachSq - (delta.sqrMagnitude - depth * depth)));
        }

        // 후진 클립의 양발과 무릎을 골반과 함께 돌리고 상체의 월드 방향은 유지한다.
        private void ApplyBackstep()
        {
            if (!leftFoot || !rightFoot || (DragStride >= 1f && Mathf.Abs(DragYaw) < 0.01f)) return;
            stepHips = hips.localRotation;
            stepSpine = spine.localRotation;
            leftThighPose = leftFoot.parent.parent.localRotation;
            rightThighPose = rightFoot.parent.parent.localRotation;
            leftKneePose = leftFoot.parent.localRotation;
            rightKneePose = rightFoot.parent.localRotation;
            leftAnklePose = leftFoot.localRotation;
            rightAnklePose = rightFoot.localRotation;
            stepApplied = true;
            Quaternion facing = spine.rotation;
            // 옆걸음은 허리를 과도하게 비틀지 않도록 남은 각도를 양쪽 고관절에 나눠 적용한다.
            float hipYaw = Mathf.Clamp(DragYaw, -55f, 55f);
            Quaternion turn = Quaternion.AngleAxis(hipYaw, Vector3.up);
            hips.rotation = turn * hips.rotation;
            spine.rotation = facing;
            if (Mathf.Abs(DragYaw - hipYaw) > 0.01f)
            {
                Quaternion legTurn = Quaternion.AngleAxis(DragYaw - hipYaw, Vector3.up);
                leftFoot.parent.parent.rotation = legTurn * leftFoot.parent.parent.rotation;
                rightFoot.parent.parent.rotation = legTurn * rightFoot.parent.parent.rotation;
            }
            if (DragStride >= 1f) return;
            Vector3 axis = Quaternion.AngleAxis(DragYaw, Vector3.up) * transform.forward;
            Vector3 origin = transform.position;
            PlantFoot(leftFoot, leftFoot.position - axis * (Vector3.Dot(leftFoot.position - origin, axis) * (1f - DragStride)));
            PlantFoot(rightFoot, rightFoot.position - axis * (Vector3.Dot(rightFoot.position - origin, axis) * (1f - DragStride)));
        }

        private void AdjustStance(Vector3 center, bool dragging)
        {
            // 잡은 거리와 옆으로 빗나간 만큼만 시각 골격을 정렬한다. 루트, 모델 Transform, 충돌체는 이동하지 않는다.
            Vector3 offset = Vector3.ProjectOnPlane(center - transform.position, Vector3.up) - transform.forward * gripDistance;
            Vector3 shoulders = (leftArm.data.root.position + rightArm.data.root.position) * 0.5f;
            float sway = Vector3.Dot(shoulders - transform.position, transform.right);
            offset -= transform.right * (sway - Mathf.Clamp(sway, -0.04f, 0.04f));
            if (!leftFoot || !rightFoot)
            {
                hips.position += Vector3.ClampMagnitude(offset, maxStanceShift);
                return;
            }

            // 처음 합류하는 사람은 기울어진 짐의 낮은 쪽을 잡는다. 발의 현재 보행 위치를 보존한다.
            float shoulderY = (leftArm.data.root.position.y + rightArm.data.root.position.y) * 0.5f;
            float wristY = (leftIKTarget.position.y + rightIKTarget.position.y) * 0.5f;
            float armLength = (UpperLength(leftArm) + UpperLength(rightArm)) * 0.5f;
            float drop = Mathf.Clamp(shoulderY - wristY - armLength - 0.015f, 0f, maxKneeDrop);
            if (dragging)
            {
                Vector3 side = Vector3.Project(offset, transform.right);
                Vector3 correction = side + Vector3.down * drop;
                float shift = Mathf.Max(DragShift(leftArm, correction), DragShift(rightArm, correction));
                offset = side + transform.forward * shift;
            }
            offset = Vector3.ClampMagnitude(offset, maxStanceShift);
            // 어깨가 흔들려도 지지발은 같이 밀리지 않도록 팔 보정 이전의 발 궤적을 사용한다.
            Vector3 footOffset = offset;
            if (dragging)
            {
                float stanceDepth = (armLength * 2f + palmDepth) * 0.9f;
                footOffset = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(center - transform.position, Vector3.up) - transform.forward * stanceDepth, maxStanceShift);
            }
            Vector3 l = leftFoot.position + footOffset;
            Vector3 r = rightFoot.position + footOffset;
            hips.position += offset + Vector3.down * drop;
            if (!dragging && drop <= 0.0001f) return;
            PlantFoot(leftFoot, l);
            PlantFoot(rightFoot, r);
        }

        private static float UpperLength(TwoBoneIKConstraint arm)
        {
            return Vector3.Distance(arm.data.root.position, arm.data.mid.position);
        }

        private void PlantFoot(Transform foot, Vector3 goal)
        {
            Transform knee = foot.parent, thigh = knee.parent;
            Quaternion rotation = foot.rotation;
            Vector3 pole = Vector3.ProjectOnPlane(knee.position - thigh.position, foot.position - thigh.position);
            if (pole.sqrMagnitude < 0.0001f) pole = transform.forward;
            SolveChain(thigh, knee, foot, goal, pole, transform.forward);
            foot.rotation = rotation;
        }

        private void SolveArm(TwoBoneIKConstraint arm, float side, float shake, float bend, float minimum)
        {
            ref var data = ref arm.data;
            Transform upper = data.root, elbow = data.mid, wrist = data.tip;
            Vector3 goal = data.target.position;
            float a = Vector3.Distance(upper.position, elbow.position);
            float b = Vector3.Distance(elbow.position, wrist.position);
            if (a < 0.001f || b < 0.001f) return;

            // 손이 먼 경우 쇄골만 제한적으로 따라가고 상체 기울기를 다시 바꾸지 않는다.
            float reachSq = a * a + b * b + 2f * a * b * Mathf.Cos(bend * Mathf.Deg2Rad);
            if ((goal - upper.position).sqrMagnitude > reachSq)
            {
                Transform clavicle = upper.parent;
                Vector3 bone = upper.position - clavicle.position;
                Vector3 toGoal = goal - clavicle.position;
                Vector3 axis = Vector3.Cross(bone, toGoal);
                if (axis.sqrMagnitude > 0.00000001f)
                {
                    float cosine = (bone.sqrMagnitude + toGoal.sqrMagnitude - reachSq) / (2f * bone.magnitude * toGoal.magnitude);
                    float angle = Vector3.Angle(bone, toGoal) - Mathf.Acos(Mathf.Clamp(cosine, -1f, 1f)) * Mathf.Rad2Deg;
                    clavicle.rotation = Quaternion.AngleAxis(Mathf.Clamp(angle, 0f, maxShoulderCorrection), axis.normalized) * clavicle.rotation;
                }
            }

            // 낮은 팔꿈치를 기준으로 굽힘 평면을 정한다. 힘주는 효과는 목표 좌표를 바꾸지 않는다.
            Vector3 hint = transform.rotation * new Vector3(side * elbowOffset.x + shake, elbowOffset.y, elbowOffset.z);
            Quaternion wristRotation = data.target.rotation;
            if (minimum > 0f)
            {
                // 쇄골 보정 후에도 팔이 잠기면 손바닥 접점을 축으로 손목부터 돌려 여유를 확보한다.
                float limit = Mathf.Sqrt(a * a + b * b + 2f * a * b * Mathf.Cos(minimum * Mathf.Deg2Rad));
                Vector3 delta = goal - upper.position;
                if (delta.sqrMagnitude > limit * limit)
                {
                    Vector3 palm = wristRotation * PalmOffset;
                    Vector3 contact = delta + palm;
                    float radius = palm.magnitude, distance = contact.magnitude;
                    if (radius > 0.001f && distance > 0.001f)
                    {
                        float cosine = (distance * distance + radius * radius - limit * limit) / (2f * distance * radius);
                        float turn = Vector3.Angle(palm, contact) - Mathf.Acos(Mathf.Clamp(cosine, -1f, 1f)) * Mathf.Rad2Deg;
                        Vector3 rotated = Vector3.RotateTowards(palm, contact, Mathf.Clamp(turn, 0f, 24f) * Mathf.Deg2Rad, 0f);
                        wristRotation = Quaternion.FromToRotation(palm, rotated) * wristRotation;
                        delta = contact - rotated;
                    }
                    goal = upper.position + Vector3.ClampMagnitude(delta, limit);
                }
            }
            SolveChain(upper, elbow, wrist, goal, hint, transform.right * side);
            wrist.rotation = wristRotation;
        }

        private static void SolveChain(Transform upper, Transform elbow, Transform wrist, Vector3 goal, Vector3 hint, Vector3 fallback)
        {
            float a = Vector3.Distance(upper.position, elbow.position);
            float b = Vector3.Distance(elbow.position, wrist.position);
            if (a < 0.001f || b < 0.001f) return;
            Vector3 start = upper.position;
            Vector3 delta = goal - start;
            if (delta.sqrMagnitude < 0.000001f) return;
            Vector3 forward = delta.normalized;
            float d = Mathf.Clamp(delta.magnitude, Mathf.Abs(a - b) + 0.0001f, a + b - 0.0001f);
            float along = (a * a - b * b + d * d) / (2f * d);
            float height = Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
            Vector3 pole = Vector3.ProjectOnPlane(hint, forward);
            if (pole.sqrMagnitude < 0.00001f) pole = Vector3.ProjectOnPlane(Vector3.down, forward);
            if (pole.sqrMagnitude < 0.00001f) pole = Vector3.ProjectOnPlane(fallback, forward);
            Vector3 mid = start + forward * along + pole.normalized * height;
            upper.rotation = Quaternion.FromToRotation(elbow.position - start, mid - start) * upper.rotation;
            elbow.rotation = Quaternion.FromToRotation(wrist.position - elbow.position, start + forward * d - elbow.position) * elbow.rotation;
        }

        // 협동 중에는 본체 Collider가 꺼질 수 있다. 물리 질의 없이 지정한 면에서 모서리까지의
        // 실제 거리를 구한다. 외곽 박스와 일치하지 않는 소파 등은 HandTarget 접평면을 우선한다.
        private float EdgeDistance(Transform contact, Vector3 tangent)
        {
            if (boundsBox == null) return float.PositiveInfinity;
            Transform box = boundsBox.transform;
            Vector3 local = box.InverseTransformPoint(contact.position) - boundsBox.center;
            Vector3 half = boundsBox.size * 0.5f;
            Vector3 normal = box.InverseTransformDirection(contact.forward);
            Vector3 step = box.InverseTransformVector(tangent);
            Vector3 scale = box.lossyScale;
            bool onFace = false;
            float edge = float.PositiveInfinity;
            for (int i = 0; i < 3; i++)
            {
                float gap = half[i] - Mathf.Abs(local[i]);
                if (gap * Mathf.Abs(scale[i]) < -0.005f) return float.PositiveInfinity;
                if (Mathf.Abs(normal[i]) > 0.98f && normal[i] * local[i] > 0f && gap * Mathf.Abs(scale[i]) < 0.005f)
                {
                    onFace = true;
                    continue;
                }
                if (Mathf.Abs(step[i]) < 0.00001f) continue;
                float distance = (Mathf.Sign(step[i]) * half[i] - local[i]) / step[i];
                edge = Mathf.Min(edge, Mathf.Max(0f, distance));
            }
            return onFace ? edge : float.PositiveInfinity;
        }

        // Player01의 손가락은 손마다 Index1~4 한 체인으로 묶여 있다. 엄지 쪽 두께와 손끝의 차이를
        // 메시에서 측정한 기본 굽힘으로 보완하고, 모서리를 지나면 끝마디를 더 감는다.
        private void CurlIndex(Transform joint, Transform wrist, Transform contact)
        {
            if (joint == null || fingerCurl <= 0f) return;
            Vector3 along = Vector3.ProjectOnPlane(wrist.up, contact.forward).normalized;
            if (along.sqrMagnitude < 0.001f) return;
            float edge = EdgeDistance(contact, along);
            CurlFingers(joint, wrist, contact.position, contact.forward, edge, 1f);
        }

        private void CurlFingers(Transform joint, Transform wrist, Vector3 point, Vector3 normal,
            float edge, float blend)
        {
            if (joint == null || fingerCurl <= 0f) return;
            Vector3 along = Vector3.ProjectOnPlane(wrist.up, normal).normalized;
            if (along.sqrMagnitude < 0.001f) return;
            Vector3 inward = -normal;
            Vector3 axis = Vector3.Cross(along, inward);
            for (int i = 0; i < 3 && joint != null && joint.childCount > 0; i++)
            {
                Transform next = joint.GetChild(0);
                Vector3 segment = next.position - joint.position;
                float end = Vector3.Dot(joint.position - point, along) + segment.magnitude;
                float wrap = Mathf.Clamp01((end - edge) / Mathf.Max(segment.magnitude, 0.001f));
                float curl = (i == 0 ? 0f : i == 1 ? 42.5f : 62f + 14f * wrap) * fingerCurl;
                Vector3 direction = Quaternion.AngleAxis(curl, axis) * along;
                joint.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(segment, direction), blend) * joint.rotation;
                joint = next;
            }
        }

        private void ResetPose()
        {
            RestoreStance();
            if (!IsPosing) return;
            currentItem = null;
            boundsBox = null;
            transform.localRotation = restRotation;
            strain = 0f;
            IsPosing = false;
        }

        // Animator가 평가되지 않는 프레임에도 골반 이동이 누적되지 않게 한다.
        private void RestoreStance()
        {
            if (carryLeanApplied && spine) spine.localRotation = carrySpinePose;
            carryLeanApplied = false;
            if (stepApplied && hips && spine)
            {
                hips.localRotation = stepHips;
                spine.localRotation = stepSpine;
                if (leftFoot && rightFoot)
                {
                    leftFoot.parent.parent.localRotation = leftThighPose;
                    rightFoot.parent.parent.localRotation = rightThighPose;
                    leftFoot.parent.localRotation = leftKneePose;
                    rightFoot.parent.localRotation = rightKneePose;
                    leftFoot.localRotation = leftAnklePose;
                    rightFoot.localRotation = rightAnklePose;
                }
            }
            stepApplied = false;
            if (!stanceApplied) return;
            if (hips != null) hips.localPosition = animatedHipPosition;
            stanceApplied = false;
        }

        private void OnDisable()
        {
            mediumItem = null;
            DragStride = 1f;
            DragYaw = 0f;
            boardBlend = 0f;
            ResetPose();
        }

        private void OnDrawGizmosSelected()
        {
            if (!drawContactDebug) return;
            if (ready && interaction && interaction.Object && interaction.Object.IsValid &&
                interaction.GetPushHands(out var l, out var r, out _, out _))
            {
                DrawContact(leftArm, l);
                DrawContact(rightArm, r);
                return;
            }
            if (!TryGetItem(out var item)) return;
            if (item.Size != ItemSize.Large)
            {
                DrawContact(leftArm, leftIKTarget.position + leftIKTarget.rotation * PalmOffset);
                DrawContact(rightArm, rightIKTarget.position + rightIKTarget.rotation * PalmOffset);
                return;
            }
            if (!IsPosing) return;
            if (!item.TryGetHandTargets(interaction.Object, out var left, out var right)) return;
            DrawContact(leftArm, left.position);
            DrawContact(rightArm, right.position);
            Gizmos.color = Color.yellow;
            Gizmos.DrawLine(hips.position, neck.position);
        }

        private void DrawContact(TwoBoneIKConstraint arm, Vector3 contact)
        {
            Vector3 palm = arm.data.tip.position + arm.data.tip.rotation * PalmOffset;
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(contact, 0.015f);
            Gizmos.color = Vector3.Distance(palm, contact) < 0.005f ? Color.green : Color.red;
            Gizmos.DrawSphere(palm, 0.01f);
            Gizmos.DrawLine(palm, contact);
            Gizmos.DrawLine(palm, palm + arm.data.tip.forward * 0.1f);
#if UNITY_EDITOR
            float error = Vector3.Distance(palm, contact) * 1000f;
            float bend = Vector3.Angle(arm.data.mid.position - arm.data.root.position, arm.data.tip.position - arm.data.mid.position);
            UnityEditor.Handles.Label(arm.data.mid.position, $"{arm.name}  {error:F1} mm  /  {bend:F0}°");
#endif
        }
    }
}
