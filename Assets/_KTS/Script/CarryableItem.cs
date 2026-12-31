using Fusion;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KTS
{
    public enum ItemSize
    {
        Small,
        Medium,
        Large
    }

    [RequireComponent(typeof(NetworkObject))]
    [RequireComponent(typeof(NetworkTransform))]
    [RequireComponent(typeof(BoxCollider))]
    public class CarryableItem : NetworkBehaviour
    {
        [Header("Item Information")]
        [SerializeField] private string itemName = "Box";
        [SerializeField] private ItemSize itemSize = ItemSize.Small;
        [SerializeField] private float weight = 5f;
        [SerializeField] private int value = 100;

        [Header("Movement Settings")]
        [SerializeField] private float smallSpeed = 1f;
        [SerializeField] private float mediumSpeed = 0.5f;
        [SerializeField] private float largeSpeed = 0.35f;
        [SerializeField, Range(0.05f, 1f)] private float soloDragSpeed = 0.15f;

        [SerializeField] private PantryKind pantryKind;
        internal PantryKind PantryType => pantryKind;
        [Networked] private TickTimer CurseTimer { get; set; }
        private bool pendingCurse;

        internal float CurseSpeed
        {
            get
            {
                if (pantryKind != PantryKind.CursedSack || !CurseTimer.IsRunning) return 1f;
                var story = StoryQuestManager.For(Runner);
                return story ? story.SackSpeed(CurseTimer.RemainingTime(Runner) ?? 0f) : 1f;
            }
        }

        [Header("Durability Settings")]
        [SerializeField] private int maxDurability = 100;
        // 이미 파손된 상태로 배치된 소품도 운반할 수 있다.
        [SerializeField] private bool startsBroken;
        [SerializeField, Range(1, 100)] private int minimumCondition = 100;
        [SerializeField, Range(1, 100)] private int maximumCondition = 100;
        private BookPickupVisual bookVisual;
        [SerializeField] private int wallDamage = 5;
        [SerializeField] private float safeImpactSpeed = 8f;
        [SerializeField] private float impactDamageMultiplier = 10f;
        [SerializeField, Min(0f)] private float soloDragDamagePerMeter = 1f;

        [Header("Physics Settings")]
        [SerializeField] private float gravity = 20f;
        [SerializeField] private float maxFallSpeed = 25f;
        [SerializeField] private LayerMask obstacleMask = ~0;
        [Tooltip("들어 올리기가 끝난 뒤 다른 이삿짐과의 겹침을 허용하는 시간(초)")]
        [SerializeField, Min(0f)] private float pickupGraceSeconds = 1f;

        // Only State Authority performs the carry casts. Keep world geometry solid.
        private TickTimer pickupGrace;
        private enum ContactFilter { All, Carry, IgnoreCargo, WallsOnly }

        // 입구에 연결된 두 동상만 적용한다. 같은 모델의 일반 배송 물건은 제외한다.
        internal bool EntranceStatue { get; set; }

        private ContactFilter CarryFilter(bool startingLift = false)
        {
            if (itemSize == ItemSize.Small && IsCarried) return ContactFilter.WallsOnly;
            if (startingLift || IsPickingUp || (IsCarried && !pickupGrace.ExpiredOrNotRunning(Runner)))
                return ContactFilter.IgnoreCargo;
            return ContactFilter.Carry;
        }

        [Header("Cooperative Carry Settings")]
        [SerializeField] private float partnerWaitDistance = 2.5f;
        [SerializeField] private float liftHeight = 0.35f;
        [SerializeField] private float maxGripDrift = 1.4f;
        [SerializeField] private float maxHeightDifference = 0.7f;
        [SerializeField, Range(0f, 90f)] private float coopMoveAngle = 45f;
        [SerializeField, Range(0.5f, 1f)] private float coopTurnAlignment = 0.75f;
        [SerializeField, Min(1f)] private float coopTurnSpeed = 90f;
        [SerializeField, Range(0.01f, 0.5f)] private float coopInputDeadzone = 0.1f;

        [Header("Carry Rhythm Settings")]
        [SerializeField, Min(0.5f)] private float rhythmReadySeconds = 1.5f;
        [SerializeField, Min(0.2f)] private float rhythmBeatSeconds = 0.6f;
        [SerializeField, Min(0.03f)] private float rhythmHitWindow = 0.15f;

        [Header("Repeat Rhythm Settings")]
        [SerializeField] private bool enableRepeatRhythm = true;
        [SerializeField, Min(0.5f)] private float repeatRhythmMinSeconds = 10f;
        [SerializeField, Min(0.5f)] private float repeatRhythmMaxSeconds = 20f;

        [Header("Large Grip Settings")]
        [SerializeField] private LargeCarryGrip largeCarryGrip;
        [SerializeField, Range(5f, 65f)] private float soloMaxTilt = 35f;
        [SerializeField, Min(0.05f)] private float soloGroundStep = 0.25f;
        [SerializeField, Min(0.1f)] private float soloGroundDrop = 0.6f;
        [SerializeField, Min(0.1f)] private float soloMaxHandDrift = 0.8f;
        [SerializeField, Min(1f)] private float soloTurnSpeed = 360f;
        [SerializeField, Range(0.25f, 2f)] private float soloTrailerSteering = 1f;
        [SerializeField, Min(0f)] private float soloGripPullIn = 0.08f;
        [SerializeField, Min(0f)] private float soloMinGripDistance = 0.22f;

        [Networked] public NetworkBool IsRhythmActive { get; private set; }
        [Networked] public NetworkBool IsRepeatRhythm { get; private set; }
        [Networked] private float RepeatRhythmRemaining { get; set; }
        [Networked] private Vector3 RhythmFirstStartPosition { get; set; }
        [Networked] private Vector3 RhythmSecondStartPosition { get; set; }
        [Networked] public int RhythmBeatIndex { get; private set; }
        [Networked] public int RhythmTargetTick { get; private set; }
        [Networked] public NetworkBool RhythmFirstHit { get; private set; }
        [Networked] public NetworkBool RhythmSecondHit { get; private set; }
        // 0: 진행 중/미시작, 1: 성공, -1: 실패
        [Networked] public int RhythmResult { get; private set; }
        [Networked] private int RhythmIntervalTicks { get; set; }
        [Networked] private int RhythmWindowTicks { get; set; }
        public const int RhythmBeatCount = 3;
        public float RhythmTimeToBeat => (RhythmTargetTick - (int)Runner.Tick) * Runner.DeltaTime;
        public float RhythmInterval => RhythmIntervalTicks * Runner.DeltaTime;
        public float RhythmWindow => RhythmWindowTicks * Runner.DeltaTime;

        [Networked] private int FirstGripEnd { get; set; }
        [Networked] private int SecondGripEnd { get; set; }
        [Networked] private float FirstGripAlong { get; set; }
        [Networked] private float SecondGripAlong { get; set; }
        [Networked] private Quaternion SoloBaseRotation { get; set; }
        [Networked] private Vector3 SoloAnchorOffset { get; set; }
        [Networked] private Vector3 SoloPreviousPlayerPosition { get; set; }
        [Networked] public NetworkObject SecondCarrier { get; private set; }
        [Networked] private Vector3 CarryOffset { get; set; }
        [Networked] private Vector3 StartSeparation { get; set; }
        [Networked] private Quaternion CoopStartRotation { get; set; }
        [Networked] private int CoopPlanTick { get; set; }
        [Networked] private NetworkBool CoopPlanValid { get; set; }
        [Networked] private Vector3 CoopFirstVelocity { get; set; }
        [Networked] private Vector3 CoopSecondVelocity { get; set; }
        [Networked] public NetworkBool FirstCarrierStraining { get; private set; }
        [Networked] public NetworkBool SecondCarrierStraining { get; private set; }
        [Networked] public NetworkObject Carrier { get; private set; }
        [Networked] public NetworkBool IsCarried { get; private set; }
        [Networked] public NetworkBool IsFalling { get; private set; }
        [Networked] public int PortraitRoom { get; internal set; }
        internal NetworkObject LastPortraitCarrier { get; private set; }
        internal void RuinPortrait()
        {
            if (HasStateAuthority && (PortraitRoom > 0 || IsBedroomPortrait)) Durability = 0;
        }
        internal bool CanCutPortrait => (PortraitRoom > 0 || IsBedroomPortrait) && !ReservedForStory &&
            !IsCarried && !IsFalling && !IsPickingUp && !IsRhythmActive && !Carrier && !SecondCarrier &&
            pushLock.ExpiredOrNotRunning(Runner);

        [Networked] public int Durability { get; private set; }
        [Networked] private float FallSpeed { get; set; }
        [Networked] private float SoloDragWearRemainder { get; set; }

        public bool IsWaitingForPartner => itemSize == ItemSize.Large && Carrier != null && !IsCarried;
        public bool IsCooperativeCarrying => itemSize == ItemSize.Large && IsCarried && Carrier != null && SecondCarrier != null && !IsRhythmActive && !IsPickingUp;
        public bool IsSoloDragging => itemSize == ItemSize.Large && IsCarried && Carrier != null && SecondCarrier == null;
        private readonly RaycastHit[] groundHits = new RaycastHit[64];
        private RaycastHit[] obstacleHits = new RaycastHit[128];
        private Collider[] poseHits = new Collider[128];
        private BoxCollider itemCollider;
        private MeshCollider[] modelColliders;
        private bool[] restoreModelCollider;
        private bool modelCollisionSuspended;
        private Vector3 originalPosition;
        private Quaternion originalRotation;

        private const float Skin = 0.015f;

        // 이미 앉아 있는 Snatch 첫 프레임까지 내려간 뒤 원속도로 일어난다.
        public const float PickupDescent = 0.24f;
        public const float PickupClipTime = 35f / 30f;
        public const float PickupDuration = PickupDescent + PickupClipTime;
        [Networked] public NetworkBool IsPickingUp { get; private set; }
        [Networked] private int PickupStartTick { get; set; }

        // 위치와 회전은 Host에서만 계산한다. 클라이언트는 짐의 렌더 시각에 맞춰 같은 클립을 평가한다.
        private Pose pickupFrom, pickupTo;
        private Transform pickupHoldPoint;
        private bool pickupPair;
        public float PickupRenderSeconds => Mathf.Clamp(
            (float)(HasStateAuthority ? Runner.LocalRenderTime : Runner.RemoteRenderTime)
            - PickupStartTick * Runner.DeltaTime, 0f, PickupDuration);

        // Snatch의 mixamorig:Hips Y (30fps). 27프레임 이후 잔동작은 물건에 반영하지 않는다.
        private static readonly float[] SnatchHipY =
        {
            21.29f, 21.30f, 22.19f, 23.98f, 26.50f, 29.59f, 33.08f, 36.74f,
            40.32f, 43.52f, 46.04f, 47.82f, 49.29f, 50.77f, 52.22f, 53.56f,
            54.76f, 55.84f, 56.79f, 57.59f, 58.26f, 58.83f, 59.32f, 59.74f,
            60.08f, 60.34f, 60.50f, 60.55f
        };

        private static float LiftFraction(float seconds)
        {
            float frame = Mathf.Clamp((seconds - PickupDescent) * 30f, 0f, SnatchHipY.Length - 1);
            int i = Mathf.Min(Mathf.FloorToInt(frame), SnatchHipY.Length - 2);
            float y = Mathf.Lerp(SnatchHipY[i], SnatchHipY[i + 1], frame - i);
            return Mathf.InverseLerp(SnatchHipY[0], SnatchHipY[SnatchHipY.Length - 1], y);
        }

        private void BeginPickup(Vector3 position, Quaternion rotation, Transform follow = null)
        {
            pickupFrom = new Pose(transform.position, transform.rotation);
            pickupTo = new Pose(position, rotation);
            pickupHoldPoint = follow;
            pickupPair = SecondCarrier != null;
            PickupStartTick = (int)Runner.Tick;
            IsPickingUp = true;
        }

        private void UpdatePickup()
        {
            if (Carrier == null || !Carrier.IsValid ||
                (pickupPair && (SecondCarrier == null || !SecondCarrier.IsValid)) ||
                (itemSize != ItemSize.Large && pickupHoldPoint == null))
            {
                BeginDrop();
                return;
            }

            float elapsed = ((int)Runner.Tick - PickupStartTick) * Runner.DeltaTime;
            float lift = LiftFraction(elapsed);
            if (lift <= 0f) return;
            if (pickupHoldPoint != null)
                pickupTo = new Pose(pickupHoldPoint.position, pickupHoldPoint.rotation);

            Vector3 position = Vector3.Lerp(pickupFrom.position, pickupTo.position, lift);
            Quaternion rotation = Quaternion.Slerp(pickupFrom.rotation, pickupTo.rotation, lift);
            if (IsSoloDragging && GetSoloBottomPoints(out _, out var free))
            {
                // 반대쪽 끝을 바닥에 둔 채 회전한다.
                Vector3 pivot = Vector3.Lerp(pickupFrom.position + pickupFrom.rotation * free,
                    pickupTo.position + pickupTo.rotation * free, lift);
                position = pivot - rotation * free;
            }

            // 들어 올리는 도중 문이 닫혀도 마지막 안전 위치에서 잡기를 유지한다.
            if (!TryMoveTo(position, rotation) && !EntranceStatue)
            {
                BeginDrop(true);
                return;
            }
            if (elapsed < PickupDuration) return;

            IsPickingUp = false;
            pickupHoldPoint = null;
            pickupGrace = pickupGraceSeconds > 0f
                ? TickTimer.CreateFromSeconds(Runner, pickupGraceSeconds) : TickTimer.None;
            Vector3 carrierCenter = pickupPair
                ? (Carrier.transform.position + SecondCarrier.transform.position) * 0.5f
                : Carrier.transform.position;
            if (Container) Container.Resume(transform.position, carrierCenter);
            else Progress.Resume(transform.position, carrierCenter);
            if (pickupPair) ScheduleRepeatRhythm();
        }

        [Header("Delivery XP")]
        [Tooltip("비워 두면 생성 위치로 구역 자동 선택. 직접 지정하면 해당 노드의 Next로 출발합니다.")]
        [SerializeField] private ContributionZone contributionStart;
        internal CarryProgress Progress { get; private set; }
        internal PackingBox Container { get; private set; }
        internal bool CanReceiveCargo => pushLock.ExpiredOrNotRunning(Runner);

        public string ItemName => itemName;
        public ItemSize Size => itemSize;
        public float Weight => weight;
        public int OriginalValue => value;
        public int MaxDurability => Mathf.Max(1, maxDurability);
        public float DurabilityRatio => Mathf.Clamp01((float)Durability / MaxDurability);
        public int Value => Mathf.RoundToInt(value * DurabilityRatio);
        public bool IsBroken => Durability <= 0;
        // 내구도 UI에 전달할 비율
        public float HudDurabilityRatio => Mathf.Clamp01(DurabilityRatio);

        // 배송 시 지급할 이삿짐 가격
        public int DeliveryPrice => Value;
        public float SpeedMultiplier => itemSize switch
        {
            ItemSize.Small => smallSpeed,
            ItemSize.Medium => mediumSpeed,
            ItemSize.Large => (IsSoloDragging ? soloDragSpeed : largeSpeed) * CurseSpeed,
            _ => 1f
        };

        // 현재 운반자가 잡은 끝의 손 IK 위치 반환 (모든 클라이언트에서 읽기 전용)
        public bool TryGetHandTargets(NetworkObject player, out Transform leftHand, out Transform rightHand)
        {
            leftHand = null;
            rightHand = null;

            if (Object == null || !Object.IsValid || player == null || !player.IsValid) return false;
            if (itemSize != ItemSize.Large || largeCarryGrip == null || !IsCarried) return false;

            Transform grab = GetCarrierGripPoint(player);
            if (grab == null) return false;

            leftHand = grab.Find("LeftHandTarget");
            rightHand = grab.Find("RightHandTarget");
            return leftHand != null && rightHand != null;
        }

        private void Awake()
        {
            if (pantryKind == PantryKind.CursedSack) SackMesh.Apply(gameObject);
            itemCollider = GetComponent<BoxCollider>();
            Container = GetComponent<PackingBox>();
            TryGetComponent(out bookVisual);
            if (itemSize != ItemSize.Large)
            {
                modelColliders = GetComponentsInChildren<MeshCollider>(true);
                restoreModelCollider = new bool[modelColliders.Length];
            }
            if (largeCarryGrip == null) largeCarryGrip = GetComponent<LargeCarryGrip>();
        }

        public override void Spawned()
        {
            throwVelocity = Vector3.zero;
            fallingAfterThrow = false;
            pushLock = TickTimer.None;
            pusher = null;
            pendingCurse = false;
            noiseCarrier = null;
            LastPortraitCarrier = null;
            originalPosition = transform.position;
            originalRotation = transform.rotation;

            if (HasStateAuthority)
            {
                CurseTimer = TickTimer.None;
                Progress = new CarryProgress();
                if (!Container)
                {
                    var route = contributionStart != null ? contributionStart : ContributionZone.Resolve(this, originalPosition);
                    Progress.Initialize(route, originalPosition, this);
                }
                // 호스트만 보존 상태를 정한다. 생성 추첨의 난수 순서는 유지한다.
                int low = Mathf.Clamp(minimumCondition, 1, 100);
                int high = Mathf.Clamp(maximumCondition, low, 100);
                int condition = low;
                if (high > low)
                {
                    // 폐가의 무작위 짐은 심한 훼손 60%, 중간 30%, 양호 10%를 목표로 한다.
                    var rng = new System.Random(originalPosition.GetHashCode() ^ (int)Runner.Tick);
                    int roll = rng.Next(100);
                    int sampled = roll < 60 ? rng.Next(28, 50) :
                                  roll < 90 ? rng.Next(50, 76) : rng.Next(76, 101);
                    condition = Mathf.Clamp(sampled, low, high);
                }
                Durability = PortraitRoom > 0 ? MaxDurability : startsBroken ? 0 : Mathf.Max(1, Mathf.RoundToInt(MaxDurability * condition / 100f));
                PickupStartTick = 0;
                pickupGrace = TickTimer.None;
                SoloDragWearRemainder = 0f;
                FallSpeed = 0f;
                IsFalling = false;
            }

            UpdateCollider();
        }

        // 물건 들기
        internal bool ReservedForStory { get; set; }
        internal bool IsBedroomPortrait { get; set; }

        public bool TryPickup(NetworkObject player)
        {
            if (ReservedForStory) return false;
            if (!HasStateAuthority || IsPickingUp || IsFalling || player == null || !player.IsValid) return false;
            if (!pushLock.ExpiredOrNotRunning(Runner)) return false;

            // 대형 이삿짐 협동 운반
            if (itemSize == ItemSize.Large)
                return TryPickupLarge(player);

            // 소형 및 중형 이삿짐
            if (IsCarried || !player.TryGetComponent(out PlayerInteraction interaction)) return false;
            Transform point = interaction.HoldPoint;
            if (point == null) return false;
            if (PortraitRoom > 0) LastPortraitCarrier = player;
            BeginPickup(point.position, point.rotation, point);
            Carrier = player;
            IsCarried = true;
            FallSpeed = 0f;

            UpdateCollider();

            return true;
        }
        // 대형 이삿짐 양쪽 잡기 및 혼자 끌기
        internal bool HasLargeSlot => itemSize == ItemSize.Large && largeCarryGrip && !IsFalling &&
            !IsPickingUp && !IsRhythmActive && SecondCarrier == null && (!IsCarried || IsSoloDragging);

        internal bool CanGrip(NetworkObject player, out LargeCarryGrip.GripEnd end, out float along)
        {
            end = LargeCarryGrip.GripEnd.None;
            along = 0f;
            if (!HasLargeSlot || !player || Carrier == player || !pushLock.ExpiredOrNotRunning(Runner)) return false;
            Quaternion level = Carrier ? SoloBaseRotation : LevelRotation();
            end = largeCarryGrip.Select(itemCollider, player.transform.position, level, out along);
            if (end == LargeCarryGrip.GripEnd.None) return false;
            if (!Carrier) return true;
            return Carrier.IsValid && IsNearItem(Carrier) &&
                (FirstGripEnd != (int)end || Mathf.Abs(FirstGripAlong - along) >= 0.65f);
        }

        private Quaternion LevelRotation()
        {
            Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            return forward.sqrMagnitude > 0.001f ? Quaternion.LookRotation(forward, Vector3.up) : originalRotation;
        }

        private bool TryPickupLarge(NetworkObject player)
        {
            if (!CanGrip(player, out var gripEnd, out float along)) return false;

            if (Carrier == null)
            {
                if (IsBedroomPortrait) LastPortraitCarrier = player;
                FirstGripEnd = (int)gripEnd;
                FirstGripAlong = along;
                SoloBaseRotation = LevelRotation();

                if (!GetSoloBottomPoints(out Vector3 heldBottom, out _))
                {
                    FirstGripEnd = 0;
                    return false;
                }

                SoloAnchorOffset = transform.position + transform.rotation * heldBottom + Vector3.up * liftHeight - player.transform.position;

                // 처음 잡을 때만 수평 운반 간격을 줄임 (높이와 트레일러 회전은 유지)
                Vector3 flatOffset = Vector3.ProjectOnPlane(SoloAnchorOffset, Vector3.up);
                float distance = flatOffset.magnitude;
                if (distance > 0.001f)
                {
                    float targetDistance = Mathf.Min(distance, Mathf.Max(soloMinGripDistance, distance - soloGripPullIn));
                    // 모서리에서는 면 중앙까지의 거리보다 실제 캡슐과 면의 간격이 짧다.
                    float pull = distance - targetDistance;
                    if (pull > 0f && player.TryGetComponent(out Fusion.Addons.SimpleKCC.SimpleKCC controller))
                    {
                        Vector3 normal = SoloBaseRotation * largeCarryGrip.Normal(gripEnd);
                        float clearance = Vector3.Dot(-flatOffset, normal) - controller.Collider.radius;
                        pull = Mathf.Min(pull, Mathf.Max(0f, clearance - 0.02f));
                    }
                    SoloAnchorOffset -= flatOffset.normalized * pull;
                }
                Carrier = player;
                SoloPreviousPlayerPosition = player.transform.position;

                if (!TryStartSoloLift(player.transform.position))
                {
                    Carrier = null;
                    FirstGripEnd = 0;
                    SoloAnchorOffset = Vector3.zero;
                    SoloPreviousPlayerPosition = Vector3.zero;
                    SoloBaseRotation = Quaternion.identity;
                    print("이삿짐을 끌 공간 또는 바닥이 부족합니다.");
                    return false;
                }

                IsCarried = true;
                FallSpeed = 0f;
                UpdateCollider();
                print($"{itemName} : {gripEnd} 방향 혼자 운반 시작");
                return true;
            }

            // 합류한 면과 위치를 리듬 시작 전에 고정한다.
            SecondGripEnd = (int)gripEnd;
            SecondGripAlong = along;
            SecondCarrier = player;
            StartSeparation = player.transform.position - Carrier.transform.position;
            StartRhythm(false);
            UpdateCollider();
            return true;
        }

        // Host 틱 기준으로 첫 들기 / 운반 유지 리듬 공통 시작
        private void StartRhythm(bool repeat)
        {
            IsRepeatRhythm = repeat;
            RepeatRhythmRemaining = 0f;
            RhythmFirstStartPosition = Carrier.transform.position;
            RhythmSecondStartPosition = SecondCarrier.transform.position;
            float dt = Runner.DeltaTime;
            RhythmIntervalTicks = Mathf.Max(3, Mathf.RoundToInt(rhythmBeatSeconds / dt));
            RhythmWindowTicks = Mathf.Clamp(Mathf.RoundToInt(rhythmHitWindow / dt), 1, (RhythmIntervalTicks - 1) / 2);
            int readyTicks = Mathf.Max(RhythmIntervalTicks, Mathf.CeilToInt(rhythmReadySeconds / dt));
            RhythmTargetTick = (int)Runner.Tick + readyTicks;
            RhythmBeatIndex = 0;
            RhythmFirstHit = false;
            RhythmSecondHit = false;
            RhythmResult = 0;
            IsRhythmActive = true;
            ClearCoopPlan();
            print(repeat ? $"{itemName} : 운반 유지 리듬 시작" : $"{itemName} : 협동 리듬 시작");
        }

        // PlayerMovement에서 현재 네트워크 입력 틱의 R키 상승 에지 전달
        public void TryRhythmPress(NetworkObject player)
        {
            if (!HasStateAuthority || !IsRhythmActive || player == null) return;
            bool first = player == Carrier;
            if (!first && player != SecondCarrier) return;
            // 같은 박자에서 이미 맞춘 플레이어의 추가 입력은 무시
            if (first ? (bool)RhythmFirstHit : (bool)RhythmSecondHit) return;

            int difference = (int)Runner.Tick - RhythmTargetTick;
            if (Mathf.Abs(difference) > RhythmWindowTicks)
            {
                FailRhythm("타이밍 실패");
                return;
            }

            if (first) RhythmFirstHit = true;
            else RhythmSecondHit = true;
            if (!RhythmFirstHit || !RhythmSecondHit) return;

            RhythmBeatIndex++;
            if (RhythmBeatIndex >= RhythmBeatCount)
            {
                if (IsRepeatRhythm)
                    FinishRepeatRhythm();
                else if (!TryFinishCoopLift())
                    FailRhythm("들어 올릴 공간 부족");
                return;
            }

            // 실제 입력 시점에 관계없이 일정한 박자 유지
            RhythmTargetTick += RhythmIntervalTicks;
            RhythmFirstHit = false;
            RhythmSecondHit = false;
        }

        // 입력하지 않은 경우에도 판정 종료 / 이탈 검사
        private void UpdateRhythm()
        {
            if (Carrier == null || SecondCarrier == null || !Carrier.IsValid || !SecondCarrier.IsValid)
            {
                FailRhythm("운반자 이탈");
                return;
            }
            // 반복 리듬은 첫 운반 때의 방향이 아니라 현재 잡은 위치를 기준으로 검사
            Vector3 firstDrift = Carrier.transform.position - RhythmFirstStartPosition;
            Vector3 secondDrift = SecondCarrier.transform.position - RhythmSecondStartPosition;
            Vector3 drift = secondDrift - firstDrift;
            bool invalidGrip = IsRepeatRhythm
                ? HasRhythmGripDrift(firstDrift) || HasRhythmGripDrift(secondDrift) || HasRhythmGripDrift(drift)
                : HasRhythmGripDrift(drift) || !IsNearItem(Carrier) || !IsNearItem(SecondCarrier);
            if (invalidGrip)
            {
                FailRhythm("잡는 위치 이탈");
                return;
            }
            // 마지막 허용 틱의 입력이 실행 순서에 관계없이 처리되도록 그 다음 틱에 실패
            if ((int)Runner.Tick - RhythmTargetTick > RhythmWindowTicks)
                FailRhythm("리듬 입력 시간 초과");
        }

        private bool HasRhythmGripDrift(Vector3 drift)
        {
            return Mathf.Abs(drift.y) > maxHeightDifference || Vector3.ProjectOnPlane(drift, Vector3.up).magnitude > maxGripDrift;
        }

        // 다음 리듬 발생까지 실제 운반 이동 시간 (Host에서만 난수 선택)
        private void ScheduleRepeatRhythm()
        {
            if (!enableRepeatRhythm)
            {
                RepeatRhythmRemaining = 0f;
                return;
            }
            float min = Mathf.Max(0.5f, repeatRhythmMinSeconds);
            float max = Mathf.Max(min, repeatRhythmMaxSeconds);
            RepeatRhythmRemaining = UnityEngine.Random.Range(min, max);
        }

        private void UpdateRepeatRhythm(bool moved)
        {
            if (!enableRepeatRhythm || !IsCooperativeCarrying || !moved) return;
            RepeatRhythmRemaining = Mathf.Max(0f, RepeatRhythmRemaining - Runner.DeltaTime);
            if (RepeatRhythmRemaining <= 0f)
            {
                StartRhythm(true);
                UpdateCollider();
            }
        }

        // 이미 수평으로 들고 있으므로 위치 / 높이 / 회전 기준을 다시 계산하지 않음
        private void FinishRepeatRhythm()
        {
            IsRhythmActive = false;
            RhythmResult = 1;
            ClearCoopPlan();
            ScheduleRepeatRhythm();
            UpdateCollider();
            print($"{itemName} : 운반 유지 리듬 성공");
        }

        private void FailRhythm(string reason)
        {
            if (!IsRhythmActive) return;
            print($"{itemName} : 협동 리듬 실패 ({reason})");
            BeginDrop();
        }

        // 세 박자를 모두 맞춘 뒤 기존 2인 운반 자세로 전환
        private bool TryFinishCoopLift()
        {
            if (Carrier == null || SecondCarrier == null || !Carrier.IsValid || !SecondCarrier.IsValid) return false;
            Vector3 center = GetCenter(transform.position, transform.rotation);
            float bottomY = center.y - GetVerticalExtent(transform.rotation);
            Quaternion levelRotation = SoloBaseRotation;
            Vector3 levelCenter = center;
            levelCenter.y = bottomY + liftHeight + GetVerticalExtent(levelRotation);
            Vector3 liftedPosition = levelCenter - levelRotation * Vector3.Scale(itemCollider.center, transform.lossyScale);

            Physics.SyncTransforms();
            if (!CanPlaceAt(liftedPosition, levelRotation, CarryFilter(true))) return false;

            BeginPickup(liftedPosition, levelRotation);
            Vector3 firstPosition = Carrier.transform.position;
            Vector3 secondPosition = SecondCarrier.transform.position;
            CarryOffset = liftedPosition - (firstPosition + secondPosition) * 0.5f;
            StartSeparation = secondPosition - firstPosition;
            CoopStartRotation = levelRotation;
            ClearCoopPlan();
            IsRhythmActive = false;
            RhythmResult = 1;
            IsCarried = true;
            FallSpeed = 0f;
            UpdateCollider();
            print($"{itemName} : 리듬 성공 / 양쪽 협동 운반 시작");
            return true;
        }

        // 잡는 면과 반대 면의 하단 중앙점 (스케일을 반영한 로컬 좌표)
        private bool GetSoloBottomPoints(out Vector3 heldBottom, out Vector3 freeBottom)
        {
            heldBottom = freeBottom = Vector3.zero;
            if (largeCarryGrip == null || FirstGripEnd == 0) return false;
            LargeCarryGrip.GripEnd end = (LargeCarryGrip.GripEnd)FirstGripEnd;
            Vector3 offset = Vector3.Scale(largeCarryGrip.Normal(end), itemCollider.size) * 0.5f;
            Vector3 bottom = itemCollider.center - Vector3.up * itemCollider.size.y * 0.5f;
            heldBottom = Vector3.Scale(bottom + offset, transform.lossyScale);
            freeBottom = Vector3.Scale(bottom - offset, transform.lossyScale);
            return true;
        }

        // 반대쪽 끝이 놓일 바닥 탐색 (자기 자신과 플레이어 제외)
        private bool TryGetDragGround(Vector3 point, float referenceY, out float groundY, ContactFilter filter = ContactFilter.All)
        {
            groundY = float.NegativeInfinity;
            Vector3 origin = new Vector3(point.x, referenceY + soloGroundStep, point.z);
            int count = gameObject.scene.GetPhysicsScene().Raycast(origin, Vector3.down, groundHits, soloGroundStep + soloGroundDrop, obstacleMask, QueryTriggerInteraction.Ignore);
            if (count >= groundHits.Length) return false;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = groundHits[i];
                if (!IsObstacle(hit.collider, filter, groundProbe: true) || hit.normal.y < 0.6f) continue;
                groundY = Mathf.Max(groundY, hit.point.y);
            }
            return !float.IsNegativeInfinity(groundY);
        }

        // Host에서 잡기 시작 시 정한 각도를 이동 예측과 실제 이동에 동일하게 사용한다.
        private float statueTilt;

        private bool TryStartSoloLift(Vector3 playerPosition)
        {
            statueTilt = soloMaxTilt;
            if (TryUpdateSoloPose(playerPosition, out _, true)) return true;
            if (!EntranceStatue) return false;

            // 키가 큰 동상은 조금만 기울여도 윗부분이 뒤쪽 문에 걸린다.
            statueTilt = 1f;
            if (TryUpdateSoloPose(playerPosition, out _, true)) return true;

            // 기울일 여유가 전혀 없어도 현재 위치에서 잡고, 이후 이동은 충돌 검사를 거친다.
            statueTilt = 0f;
            BeginPickup(transform.position, transform.rotation);
            return true;
        }

        // 동상과 운반자가 떨어지지 않도록 KCC 이동 전에 트레일러 자세만 검사한다.
        internal bool CanDragStatue(Vector3 velocity)
        {
            if (!EntranceStatue || !HasStateAuthority || velocity.sqrMagnitude < 0.000001f) return true;
            if (!Carrier || !Carrier.IsValid) return false;
            return TryUpdateSoloPose(Carrier.transform.position + velocity * Runner.DeltaTime, out _, preview: true);
        }

        private bool TryUpdateSoloPose(Vector3 playerPosition, out bool hitWall, bool pickingUp = false, bool preview = false)
        {
            hitWall = false;
            var filter = CarryFilter(pickingUp);
            if (!GetSoloBottomPoints(out Vector3 heldBottom, out Vector3 freeBottom)) return false;
            if (Carrier == null || !Carrier.IsValid) return false;

            // 트레일러 방식: 시선이 아니라 실제 이동과 직전 바닥 접점을 기준으로 회전
            Vector3 playerDelta = playerPosition - SoloPreviousPlayerPosition;
            if (IsSoloDragging && playerDelta.sqrMagnitude < 0.00000001f) return true;

            Vector3 previousDragPoint = transform.position + transform.rotation * freeBottom;
            float yawDelta = GetSoloTrailerYaw(playerPosition, previousDragPoint);
            Quaternion yawRotation = Quaternion.AngleAxis(yawDelta, Vector3.up);
            Quaternion baseRotation = yawRotation * SoloBaseRotation;
            Vector3 anchorOffset = yawRotation * SoloAnchorOffset;
            Vector3 desiredHeld = playerPosition + anchorOffset;
            Vector3 span = baseRotation * (heldBottom - freeBottom);
            float length = span.magnitude;
            if (length < 0.01f) return false;
            Vector3 axis = Vector3.Cross(span.normalized, Vector3.up).normalized;
            if (axis.sqrMagnitude < 0.001f) return false;

            Physics.SyncTransforms();
            float referenceY = previousDragPoint.y;
            Vector3 probe = desiredHeld - span;
            Vector3 position = transform.position;
            Quaternion rotation = transform.rotation;

            float tilt = EntranceStatue ? statueTilt : soloMaxTilt;
            // 기울기에 따라 바닥 쪽 끝의 수평 위치도 달라지므로 한 번 더 보정
            for (int i = 0; i < 2; i++)
            {
                if (!TryGetDragGround(probe, referenceY, out float groundY, filter))
                {
                    // 문턱에서 반대쪽 끝이 바닥을 놓치면 받침대 중앙의 지지면도 확인한다.
                    if (!EntranceStatue || !TryGetDragGround((probe + desiredHeld) * 0.5f, referenceY, out groundY, filter))
                        return false;
                }
                float rise = Mathf.Clamp(desiredHeld.y - groundY - Skin, 0f, length * Mathf.Sin(tilt * Mathf.Deg2Rad));
                float angle = Mathf.Asin(rise / length) * Mathf.Rad2Deg;
                rotation = Quaternion.AngleAxis(angle, axis) * baseRotation;
                Vector3 anchor = new Vector3(desiredHeld.x, groundY + Skin + rise, desiredHeld.z);
                if (Mathf.Abs(anchor.y - desiredHeld.y) > soloMaxHandDrift) return false;
                position = anchor - rotation * heldBottom;
                probe = position + rotation * freeBottom;
            }

            // 바닥과 스치는 이동은 정상으로 처리하고 벽/장애물만 검사
            Vector3 currentCenter = GetCenter(transform.position, transform.rotation);
            Vector3 targetCenter = GetCenter(position, rotation);
            Vector3 horizontal = Vector3.ProjectOnPlane(targetCenter - currentCenter, Vector3.up);
            if (horizontal.sqrMagnitude > 0.000001f && FindObstacle(currentCenter + Vector3.up * Skin * 2f, GetHalfSize(), horizontal.normalized, transform.rotation, horizontal.magnitude, out _, true, filter))
            {
                hitWall = true;
                return false;
            }
            if (!CanPlaceAt(position, rotation, filter)) return false;

            if (preview) return true;
            if (pickingUp) BeginPickup(position, rotation);
            else
            {
                Vector3 before = transform.position;
                transform.SetPositionAndRotation(position, rotation);
                Progress.Move(before, position, Carrier, null, true);
            }
            // 이동/회전에 성공한 경우에만 다음 틱 기준값 저장
            SoloBaseRotation = baseRotation;
            SoloAnchorOffset = anchorOffset;
            SoloPreviousPlayerPosition = playerPosition;

            // 처음 들어 올리는 순간은 제외하고, 바닥 쪽 끝의 이동 거리만 마찰 피해로 계산
            if (IsSoloDragging) ApplySoloDragWear(previousDragPoint, position + rotation * freeBottom);
            return true;
        }

        // 직전 바닥 접점을 축으로, 플레이어가 실제로 이동한 만큼만 방향 전환
        private float GetSoloTrailerYaw(Vector3 playerPosition, Vector3 previousDragPoint)
        {
            Vector3 movement = Vector3.ProjectOnPlane(playerPosition - SoloPreviousPlayerPosition, Vector3.up);
            float distance = movement.magnitude;
            if (distance < 0.0001f) return 0f;

            Vector3 before = Vector3.ProjectOnPlane(SoloPreviousPlayerPosition - previousDragPoint, Vector3.up);
            Vector3 after = before + movement;
            if (before.sqrMagnitude < 0.0001f || after.sqrMagnitude < 0.0001f) return 0f;

            float yawDelta = Vector3.SignedAngle(before, after, Vector3.up) * soloTrailerSteering;

            // 이동 거리와 연결 길이에 비례한 회전 제한: 순간 회전 및 급격한 뒤집힘 방지
            float effectiveLength = Mathf.Max(0.25f, before.magnitude);
            float distanceLimit = distance / effectiveLength * Mathf.Rad2Deg * soloTrailerSteering;
            float speedLimit = soloTurnSpeed * Runner.DeltaTime;
            float maxYaw = Mathf.Min(distanceLimit, speedLimit);
            return Mathf.Clamp(yawDelta, -maxYaw, maxYaw);
        }

        // 혼자 끌 때 이동 거리 비례 내구도 감소 (회전 포함, 정지/공동 운반 제외)
        private void ApplySoloDragWear(Vector3 previousPoint, Vector3 currentPoint)
        {
            if (!HasStateAuthority || !IsSoloDragging || IsBroken || soloDragDamagePerMeter <= 0f) return;

            Vector3 displacement = currentPoint - previousPoint;
            displacement.y = 0f;
            float distance = displacement.magnitude;
            if (distance < 0.0001f) return;

            SoloDragWearRemainder += distance * soloDragDamagePerMeter;
            int damage = Mathf.FloorToInt(SoloDragWearRemainder);
            if (damage <= 0) return;

            // 소수점 피해는 누적하여 짧게 여러 번 끌어도 피해가 적용되도록 유지
            SoloDragWearRemainder -= damage;
            ApplyDamage(damage);
        }

        private float GetVerticalExtent(Quaternion rotation)
        {
            Vector3 half = Vector3.Scale(itemCollider.size * 0.5f, transform.lossyScale);
            return Mathf.Abs((rotation * Vector3.right).y * half.x) + Mathf.Abs((rotation * Vector3.up).y * half.y) + Mathf.Abs((rotation * Vector3.forward).y * half.z);
        }

        // 플레이어가 이삿짐 근처에 있는지 확인
        private bool IsNearItem(NetworkObject player)
        {
            if (player == null || !player.IsValid) return false;

            Vector3 playerPosition = player.transform.position + Vector3.up * 1.6f;
            Vector3 closestPoint = itemCollider.ClosestPoint(playerPosition);

            return Vector3.Distance(playerPosition, closestPoint) <= partnerWaitDistance;
        }

        // IK 및 상체 애니메이션에서 사용할 플레이어별 힘주는 상태
        public bool IsCarrierStraining(NetworkObject player)
        {
            if (!IsCooperativeCarrying || player == null) return false;
            if (player == Carrier) return FirstCarrierStraining;
            if (player == SecondCarrier) return SecondCarrierStraining;
            return false;
        }

        // 실제 손 IK에서 사용할 현재 운반자의 잡는 면
        public Transform GetCarrierGripPoint(NetworkObject player)
        {
            if (largeCarryGrip == null || player == null || !IsCarried || FirstGripEnd == 0) return null;
            if (player == Carrier)
                return largeCarryGrip.Contact(itemCollider, (LargeCarryGrip.GripEnd)FirstGripEnd, FirstGripAlong, false);
            if (player == SecondCarrier && SecondGripEnd != 0)
                return largeCarryGrip.Contact(itemCollider, (LargeCarryGrip.GripEnd)SecondGripEnd, SecondGripAlong, true);
            return null;
        }

        // 양쪽 입력을 Host에서 같은 틱 기준으로 읽고 공통 이동량 결정
        private void RefreshCoopPlan()
        {
            if (!HasStateAuthority || !IsCooperativeCarrying) return;
            int tick = (int)Runner.Tick;
            if (CoopPlanValid && CoopPlanTick == tick) return;

            CoopPlanTick = tick;
            CoopPlanValid = true;
            CoopFirstVelocity = Vector3.zero;
            CoopSecondVelocity = Vector3.zero;
            FirstCarrierStraining = false;
            SecondCarrierStraining = false;

            if (!Carrier.IsValid || !SecondCarrier.IsValid) return;
            PlayerMovement first = Carrier.GetComponent<PlayerMovement>();
            PlayerMovement second = SecondCarrier.GetComponent<PlayerMovement>();
            if (first == null || second == null) return;

            Vector3 a = first.GetCarryMoveIntent();
            Vector3 b = second.GetCarryMoveIntent();
            bool firstMoving = a.magnitude >= coopInputDeadzone;
            bool secondMoving = b.magnitude >= coopInputDeadzone;
            FirstCarrierStraining = firstMoving;
            SecondCarrierStraining = secondMoving;
            if (!firstMoving || !secondMoving) return;

            Vector3 dirA = a.normalized;
            Vector3 dirB = b.normalized;
            float speed = Mathf.Min(first.CarryWalkSpeed, second.CarryWalkSpeed) * SpeedMultiplier * Mathf.Min(a.magnitude, b.magnitude);

            // 같은 월드 방향이면 두 플레이어에게 동일한 이동 속도 적용
            if (Vector3.Dot(dirA, dirB) >= Mathf.Cos(coopMoveAngle * Mathf.Deg2Rad))
            {
                Vector3 shared = (dirA + dirB).normalized * speed;
                CoopFirstVelocity = shared;
                CoopSecondVelocity = shared;
                CheckStatuePlan();
                FirstCarrierStraining = false;
                SecondCarrierStraining = false;
                return;
            }

            // 물건의 양쪽에서 서로 반대 방향으로 옆걸음할 때만 제자리 회전 허용
            Vector3 separation = Vector3.ProjectOnPlane(SecondCarrier.transform.position - Carrier.transform.position, Vector3.up);
            if (separation.sqrMagnitude < 0.01f) return;
            Vector3 tangentA = Vector3.Cross(Vector3.up, -separation.normalized);
            float turnA = Vector3.Dot(dirA, tangentA);
            float turnB = Vector3.Dot(dirB, -tangentA);
            if (Mathf.Abs(turnA) < coopTurnAlignment || Mathf.Abs(turnB) < coopTurnAlignment || turnA * turnB <= 0f) return;
            if (Vector3.Dot(dirA, dirB) > -0.5f) return;

            float dt = Runner.DeltaTime;
            if (dt <= 0f) return;
            float radius = separation.magnitude * 0.5f;
            float angularSpeed = Mathf.Min(coopTurnSpeed, speed / radius * Mathf.Rad2Deg);
            float angle = Mathf.Sign(turnA) * angularSpeed * Mathf.Min(Mathf.Abs(turnA), Mathf.Abs(turnB)) * dt;
            Vector3 firstOffset = -separation * 0.5f;
            Vector3 nextOffset = Quaternion.AngleAxis(angle, Vector3.up) * firstOffset;
            CoopFirstVelocity = (nextOffset - firstOffset) / dt;
            CoopSecondVelocity = -CoopFirstVelocity;
            CheckStatuePlan();
            FirstCarrierStraining = false;
            SecondCarrierStraining = false;
        }

        // 두 KCC가 이동하기 전에 다음 위치와 회전을 함께 검사한다.
        private void CheckStatuePlan()
        {
            if (!EntranceStatue) return;
            Vector3 a = Carrier.transform.position + CoopFirstVelocity * Runner.DeltaTime;
            Vector3 b = SecondCarrier.transform.position + CoopSecondVelocity * Runner.DeltaTime;
            GetCoopPose(a, b, out var position, out var rotation);
            if (CanMoveTo(position, rotation)) return;
            CoopFirstVelocity = Vector3.zero;
            CoopSecondVelocity = Vector3.zero;
        }

        private void GetCoopPose(Vector3 a, Vector3 b, out Vector3 position, out Quaternion rotation)
        {
            Vector3 start = Vector3.ProjectOnPlane(StartSeparation, Vector3.up);
            Vector3 current = Vector3.ProjectOnPlane(b - a, Vector3.up);
            Quaternion delta = Quaternion.AngleAxis(Vector3.SignedAngle(start, current, Vector3.up), Vector3.up);
            rotation = delta * CoopStartRotation;
            position = (a + b) * 0.5f + delta * CarryOffset;
        }

        // Host는 동일한 틱의 공동 이동 계획 사용, 클라이언트는 최근 수신한 계획으로 예측
        public Vector3 GetCooperativeVelocity(NetworkObject player, Vector3 localIntent)
        {
            if (!IsCooperativeCarrying || player == null) return Vector3.zero;
            if (HasStateAuthority) RefreshCoopPlan();
            else if (localIntent.magnitude < coopInputDeadzone) return Vector3.zero;

            if (!CoopPlanValid) return Vector3.zero;
            if (player == Carrier) return CoopFirstVelocity;
            if (player == SecondCarrier) return CoopSecondVelocity;
            return Vector3.zero;
        }

        private void ClearCoopPlan()
        {
            CoopPlanValid = false;
            CoopPlanTick = 0;
            CoopFirstVelocity = Vector3.zero;
            CoopSecondVelocity = Vector3.zero;
            FirstCarrierStraining = false;
            SecondCarrierStraining = false;
        }

        // 협동 운반 위치 갱신
        private void UpdateLargeCarry()
        {
            if (itemSize != ItemSize.Large) return;

            // 리듬 판정 중에는 물건의 기존 기울기와 위치 유지
            if (IsRhythmActive)
            {
                UpdateRhythm();
                return;
            }

            // 동료 대기 상태
            if (IsWaitingForPartner)
            {
                if (!IsNearItem(Carrier))
                {
                    BeginDrop();

                    print("이삿짐에서 너무 멀어져 운반이 취소되었습니다.");
                }

                return;
            }

            if (IsSoloDragging)
            {
                bool hitWall = false;
                if (!Carrier.IsValid || !TryUpdateSoloPose(Carrier.transform.position, out hitWall))
                {
                    // 바닥이 없거나 끌 공간이 없으면 내려놓음 (실패한 이동은 마찰 피해 제외)
                    if (EntranceStatue && Carrier.IsValid) return;
                    BeginDrop(hitWall);
                    print("혼자 운반할 수 없어 이삿짐을 내려놓았습니다.");
                }
                return;
            }

            if (!IsCarried) return;

            // 운반자 이탈 확인
            if (Carrier == null || SecondCarrier == null || !Carrier.IsValid || !SecondCarrier.IsValid)
            {
                BeginDrop();
                return;
            }

            Vector3 firstPosition = Carrier.transform.position;
            Vector3 secondPosition = SecondCarrier.transform.position;

            RefreshCoopPlan();
            Vector3 separation = secondPosition - firstPosition;
            Vector3 startFlat = Vector3.ProjectOnPlane(StartSeparation, Vector3.up);
            Vector3 currentFlat = Vector3.ProjectOnPlane(separation, Vector3.up);

            // 회전 자체는 허용하고 운반자 간 거리 및 높이 변화만 검사
            float heightDifference = Mathf.Abs(separation.y - StartSeparation.y);
            float distanceDrift = Mathf.Abs(currentFlat.magnitude - startFlat.magnitude);
            if (startFlat.sqrMagnitude < 0.01f || currentFlat.sqrMagnitude < 0.01f || distanceDrift > maxGripDrift || heightDifference > maxHeightDifference)
            {
                BeginDrop();
                print("두 플레이어의 운반 위치가 너무 멀어졌습니다.");
                return;
            }

            // 두 플레이어의 실제 위치에서 이삿짐의 방향과 중심을 계산
            GetCoopPose(firstPosition, secondPosition, out var targetPosition, out var targetRotation);

            // 수평 이동 또는 회전이 실제로 발생했는지 확인 (점프/낙하만으로는 시간 차감 안 함)
            Vector3 horizontalDelta = Vector3.ProjectOnPlane(targetPosition - transform.position, Vector3.up);
            bool moved = horizontalDelta.sqrMagnitude > 0.000001f || Quaternion.Angle(transform.rotation, targetRotation) > 0.02f;
            // 충돌이나 미세한 위치 보정이 아닌 공동 이동 계획이 있을 때만 차감
            moved = moved && (CoopFirstVelocity.sqrMagnitude > 0.0001f || CoopSecondVelocity.sqrMagnitude > 0.0001f);

            // 장애물 충돌 확인 (회전 후 자세도 검사)
            Vector3 previousCargo = transform.position;
            if (!TryMoveTo(targetPosition, targetRotation))
            {
                if (EntranceStatue) return;
                BeginDrop(true);
                print("대형 이삿짐이 장애물에 충돌했습니다.");
                return;
            }

            Progress.Move(previousCargo, transform.position, Carrier, SecondCarrier,
                moved && (CoopFirstVelocity + CoopSecondVelocity).sqrMagnitude > 0.0001f);
            UpdateRepeatRhythm(moved);
        }

        // 운반 중 이동 및 충돌 검사
        // 밀기는 운반이나 낙하로 기록하지 않는다. Host가 틱마다 물리 공간을 검사한다.
        private NetworkObject pusher;
        private TickTimer pushLock;
        private Vector3 throwVelocity;
        private bool fallingAfterThrow;

        // 실제 손에서 출발하는 위치와 물리 틱 중력을 반영한다. 일반 투척 속도는 유지한다.
        internal Vector3 AimAtLure(Transform hold, Vector3 velocity, Vector3 target)
        {
            Vector3 origin = GetCenter(ThrowPosition(hold, 1f), hold.rotation);
            Vector3 offset = target - origin;
            Vector3 flat = Vector3.ProjectOnPlane(offset, Vector3.up);
            float speed = Vector3.ProjectOnPlane(velocity, Vector3.up).magnitude;
            if (speed < .1f || flat.magnitude < .15f || Vector3.Dot(flat, velocity) <= 0f) return velocity;
            float time = flat.magnitude / speed;
            float vertical = offset.y / time + .5f * gravity * (time + Runner.DeltaTime);
            if (Mathf.Abs(vertical) > velocity.magnitude) return velocity;
            return flat.normalized * speed + Vector3.up * vertical;
        }
        internal bool CanPush => !ReservedForStory && itemSize != ItemSize.Small && !IsCarried && !IsPickingUp &&
            !IsFalling && !IsRhythmActive && !Carrier && !SecondCarrier;

        internal bool ReservePush(NetworkObject player)
        {
            if (!HasStateAuthority || !CanPush || (pusher != player && !pushLock.ExpiredOrNotRunning(Runner))) return false;
#if UNITY_EDITOR
            if (pusher != player || pushLock.ExpiredOrNotRunning(Runner)) reportedPushBlock = false;
#endif
            pusher = player;
            pushLock = TickTimer.CreateFromSeconds(Runner, 0.25f);
            return true;
        }

#if UNITY_EDITOR
        private bool reportedPushBlock;
#endif
        private bool PushBlocked(string reason, Collider obstacle = null, float step = 0f)
        {
#if UNITY_EDITOR
            if (!reportedPushBlock)
            {
                reportedPushBlock = true;
                print($"[밀기 차단] {itemName} / {reason} / 대상 {obstacle} / 단차 {step:F3}m");
            }
#endif
            return false;
        }

        internal void ReleasePush(NetworkObject player)
        {
            if (!HasStateAuthority || player != pusher) return;
            pusher = null;
            pushLock = TickTimer.None;
        }

        internal bool TryPushStep(NetworkObject player, Vector3 direction, float distance, float reach)
        {
            if (!HasStateAuthority || !CanPush || player != pusher || pushLock.ExpiredOrNotRunning(Runner)) return false;
            Physics.SyncTransforms();
            Vector3 origin = player.transform.position + Vector3.up;
            if ((itemCollider.ClosestPoint(origin) - origin).sqrMagnitude > reach * reach) return false;

            Quaternion rotation = transform.rotation;
            Vector3 center = GetCenter(transform.position, rotation);
            Vector3 half = GetHalfSize();
            Vector3 next = center + direction * distance;
            float bottom = center.y - GetVerticalExtent(rotation);
            if (!TryGetDragGround(next, bottom, out float floor)) return PushBlocked("바닥 없음");
            if (Mathf.Abs(floor - bottom) > 0.08f) return PushBlocked("바닥 단차", null, floor - bottom);

            // 벽, 다른 짐, 다른 플레이어를 관통하지 않도록 검사한다.
            var scene = gameObject.scene.GetPhysicsScene();
            Vector3 skin = Vector3.up * Skin;
            int count = scene.BoxCast(center + skin, half, direction, obstacleHits, rotation,
                distance + Skin, obstacleMask, QueryTriggerInteraction.Ignore);
            if (count >= obstacleHits.Length) return false;
            for (int i = 0; i < count; i++)
            {
                var hit = obstacleHits[i];
                if (!hit.collider || hit.collider.transform.IsChildOf(transform) || IsFloorRug(hit.collider)) continue;
                if (hit.collider.GetComponentInParent<PlayerMovement>()?.Object == player) continue;
                if (hit.normal.y >= 0.65f) continue;
                // 시작 시 이미 맞닿은 면에서 멀어지는 경우만 예외로 둔다.
                if (hit.distance <= 0f && Separating(hit.collider, direction)) continue;
                return PushBlocked("경로", hit.collider);
            }

            Vector3 offset = direction * distance + Vector3.up * (floor - bottom);
            count = scene.OverlapBox(center + offset, half, poseHits, rotation, obstacleMask, QueryTriggerInteraction.Ignore);
            if (count >= poseHits.Length) return false;
            for (int i = 0; i < count; i++)
            {
                Collider other = poseHits[i];
                if (!other || other.transform.IsChildOf(transform) || IsFloorRug(other)) continue;
                if (other.GetComponentInParent<PlayerMovement>()?.Object == player) continue;
                if (!Separating(other, direction)) return PushBlocked("도착 위치", other);
            }
            transform.position += offset;
            return true;
        }

        // 장식 카펫 아래의 실제 바닥을 기준으로 밀기, 끌기, 착지를 일관되게 처리한다.
        private static bool IsFloorRug(Collider other)
        {
            if (other.GetComponentInParent<CarryableItem>()) return false;
            const System.StringComparison ignoreCase = System.StringComparison.OrdinalIgnoreCase;
            for (Transform node = other.transform; node; node = node.parent)
            {
                string label = node.name;
                if (label.IndexOf("_carpet", ignoreCase) >= 0 || label.IndexOf("_rug_", ignoreCase) >= 0 ||
                    label.StartsWith("AntiqueRug", ignoreCase) || label.StartsWith("Rug", ignoreCase) ||
                    label.StartsWith("Carpet", ignoreCase) || label.StartsWith("FloorRug", ignoreCase) ||
                    label.StartsWith("카펫", ignoreCase) || label.StartsWith("러그", ignoreCase))
                    return true;
            }
            return false;
        }

        private bool Separating(Collider other, Vector3 direction)
        {
            return Physics.ComputePenetration(itemCollider, transform.position, transform.rotation,
                other, other.transform.position, other.transform.rotation, out Vector3 away, out _) &&
                Vector3.Dot(away, direction) > 0.01f;
        }

        // 손을 들어 올리는 동안만 HoldPoint 대신 어깨 위를 지나는 경로를 쓴다.
        // 렌더 본을 물리 입력으로 사용하지 않고 Host가 동일한 충돌 검사를 수행한다.
        internal bool FollowThrow(Transform hold, float phase)
        {
            if (!HasStateAuthority || !IsCarried || itemSize != ItemSize.Small || !hold) return false;
            return TryMoveTo(ThrowPosition(hold, phase), hold.rotation);
        }

        private Vector3 ThrowPosition(Transform hold, float phase)
        {
            float windup = Mathf.SmoothStep(0f, 1f, phase * 11f / 8f);
            float swing = Mathf.Clamp01((phase * 11f - 8f) / 3f);
            Vector3 half = GetHalfSize() + Vector3.one * Skin;
            float gripX = CarryContacts.TryGet(itemName, out _, out var right)
                ? Mathf.Abs(right.point.x * transform.lossyScale.x) : half.x;
            // 폭이 넓은 짐은 손목이 지나치게 멀어지지 않도록 몸 앞쪽으로 들어 올린다.
            float wide = Mathf.InverseLerp(0.1f, 0.3f, half.x);
            float forward = Mathf.Lerp(0.12f + wide * (half.z + 0.12f),
                Mathf.Max(0.51f, half.z + 0.39f), swing * swing);
            float side = Mathf.Lerp(0.48f, 0.36f, swing) - Mathf.Min(gripX, 0.28f);
            float rise = 0.78f - 0.12f * swing * swing;
            Vector3 offset = new Vector3(side, rise, forward - hold.localPosition.z);
            return hold.position + hold.rotation * (offset * windup);
        }

        internal void ThrowFrom(NetworkObject player, Vector3 velocity)
        {
            if (!HasStateAuthority || itemSize != ItemSize.Small || !IsCarried || IsPickingUp || Carrier != player) return;
            BeginDrop();
            throwVelocity = velocity;
            ButlerRoomStory.For(Runner)?.CheckLureAtRelease(this, itemCollider);
        }

        // Use the same tick integration and swept box for local prediction and host flight.
        private bool ThrowStep(ref Vector3 velocity, float dt, Vector3 center, Vector3 half,
            Quaternion rotation, out Vector3 delta, out RaycastHit hit)
        {
            velocity.y = Mathf.Max(-maxFallSpeed, velocity.y - gravity * dt);
            delta = velocity * dt;
            hit = default;
            if (delta.sqrMagnitude < 0.00000001f ||
                !FindObstacle(center, half, delta.normalized, rotation, delta.magnitude + Skin, out hit))
                return false;
            delta = delta.normalized * Mathf.Max(0f, hit.distance - Skin);
            return true;
        }

        internal int PredictThrow(Transform hold, Vector3 velocity, Vector3[] path, out RaycastHit contact)
        {
            Physics.SyncTransforms();
            Quaternion rotation = hold.rotation;
            Vector3 half = GetHalfSize();
            // The hand path is two straight segments: windup then forward swing.
            Vector3 center = GetCenter(hold.position, rotation);
            contact = default;
            for (int segment = 0; segment < 2; segment++)
            {
                Vector3 goal = ThrowPosition(hold, segment == 0 ? 8f / 11f : 1f);
                Vector3 next = GetCenter(goal, rotation);
                Vector3 step = next - center;
                if ((step.sqrMagnitude > 0.000001f && FindObstacle(center, half, step.normalized,
                        rotation, step.magnitude, out _, filter: ContactFilter.WallsOnly)) ||
                    !CanPlaceAt(goal, rotation, ContactFilter.WallsOnly))
                    return 0;
                center = next;
            }
            path[0] = center;
            int count = 1;
            while (count < path.Length)
            {
                bool stop = ThrowStep(ref velocity, Runner.DeltaTime, center, half, rotation,
                    out var delta, out contact);
                center += delta;
                path[count++] = center;
                if (stop || center.y < -20f) break;
            }
            return count;
        }

        private void AdvanceThrow(float dt)
        {
            Physics.SyncTransforms();
            Quaternion rotation = transform.rotation;
            Vector3 center = GetCenter(transform.position, rotation);
            bool stop = ThrowStep(ref throwVelocity, dt, center, GetHalfSize(), rotation, out var delta, out var hit);
            transform.position += delta;
            if (stop)
            {
                // Only authoritative flight can break the vase, never the shared prediction step.
                bool brokeVase = itemSize == ItemSize.Small &&
                    ButlerRoomStory.For(Runner) is ButlerRoomStory room && room.TryBreakLureFromThrow(this, hit.collider);
                bool landed = hit.normal.y >= 0.6f && throwVelocity.y <= 0f;
                if (landed) HandleImpact(throwVelocity.magnitude);
                else
                {
                    ImpactNoise(true, throwVelocity.magnitude);
                    ApplyDamage(wallDamage);
                }
                FallSpeed = landed ? 0f : Mathf.Max(0f, -throwVelocity.y);
                // A shattered vase can no longer support a throw that hit its top.
                IsFalling = !landed || brokeVase;
                fallingAfterThrow = !landed && !brokeVase;
                throwVelocity = Vector3.zero;
            }
            if (transform.position.y < -20f) ResetToOriginalPosition();
        }

        // 소형 및 중형 이삿짐 이동
        public bool Follow(Transform holdPoint)
        {
            if (!HasStateAuthority || !IsCarried || holdPoint == null) return false;

            if (IsPickingUp) return true;
            Vector3 before = transform.position;
            if (!TryMoveTo(holdPoint.position, holdPoint.rotation)) return false;
            if (Container) Container.Move(before, transform.position, Carrier);
            else Progress.Move(before, transform.position, Carrier, null, true);
            return true;
        }

        // 공통 이동 및 충돌 검사
        private bool TryMoveTo(Vector3 position, Quaternion rotation)
        {
            if (!CanMoveTo(position, rotation)) return false;
            transform.SetPositionAndRotation(position, rotation);
            return true;
        }

        private bool CanMoveTo(Vector3 position, Quaternion rotation)
        {
            Physics.SyncTransforms();

            Vector3 currentCenter = GetCenter(transform.position, transform.rotation);
            Vector3 targetCenter = GetCenter(position, rotation);

            Vector3 movement = targetCenter - currentCenter;
            float distance = movement.magnitude;

            Vector3 halfSize = GetHalfSize();

            // 이동 경로의 장애물 검사
            var filter = CarryFilter();
            if (distance > 0.001f && FindObstacle(currentCenter, halfSize, movement.normalized, transform.rotation,
                distance, out _, filter: filter))
                return false;

            // 최종 위치의 장애물 검사
            return CanPlaceAt(position, rotation, filter);
        }

        // 최종 자세에 장애물이 겹치는지 확인
        private bool CanPlaceAt(Vector3 position, Quaternion rotation, ContactFilter filter = ContactFilter.All)
        {
            int count = gameObject.scene.GetPhysicsScene().OverlapBox(GetCenter(position, rotation), GetHalfSize(), poseHits, rotation, obstacleMask, QueryTriggerInteraction.Ignore);
            while (filter != ContactFilter.All && count == poseHits.Length)
            {
                System.Array.Resize(ref poseHits, poseHits.Length * 2);
                count = gameObject.scene.GetPhysicsScene().OverlapBox(GetCenter(position, rotation), GetHalfSize(), poseHits, rotation, obstacleMask, QueryTriggerInteraction.Ignore);
            }
            if (count >= poseHits.Length) return false;
            for (int i = 0; i < count; i++)
            {
                Collider obstacle = poseHits[i];
                if (!IsObstacle(obstacle, filter)) continue;
                if (EntranceStatue && IsCarried && ReducesOverlap(obstacle, position, rotation)) continue;
                return false;
            }
            return true;
        }

        // 움직이는 문이 동상을 덮은 경우에도 기존 겹침이 줄어드는 방향으로만 빠져나온다.
        private bool ReducesOverlap(Collider other, Vector3 position, Quaternion rotation)
        {
            Transform t = other.transform;
            if (!Physics.ComputePenetration(itemCollider, transform.position, transform.rotation,
                other, t.position, t.rotation, out Vector3 away, out float before)) return false;
            if (Vector3.Dot(position - transform.position, away) < -0.00001f) return false;
            return !Physics.ComputePenetration(itemCollider, position, rotation,
                other, t.position, t.rotation, out _, out float after) || after < before - 0.00001f;
        }

        private bool TrySetLevel(Vector3 position)
        {
            if (!CanPlaceAt(position, SoloBaseRotation))
            {
                position += Vector3.up * 0.08f;
                if (!CanPlaceAt(position, SoloBaseRotation)) return false;
            }
            transform.SetPositionAndRotation(position, SoloBaseRotation);
            return true;
        }

        // 물건 떨어뜨리기
        public void BeginDrop(bool hitWall = false)
        {
            if (!HasStateAuthority) return;

            fallingAfterThrow = false;
            bool wasCarried = IsCarried;
            if (wasCarried && pantryKind == PantryKind.CursedSack)
            {
                pendingCurse = true;
                CurseTimer = TickTimer.None;
            }
            noiseCarrier = Carrier;
            if (wasCarried && hitWall) ImpactNoise(true, 1f);

            // 리듬 실패 또는 E키 취소 시에도 양쪽 운반 상태 해제
            if (IsRhythmActive) RhythmResult = -1;

            // 혼자 끌던 물건 및 들어 올리기 전 리듬은 바닥에 수평으로 내려놓음
            if (IsSoloDragging || (IsRhythmActive && !IsRepeatRhythm))
            {
                Vector3 center = GetCenter(transform.position, transform.rotation);
                float bottomY = center.y - GetVerticalExtent(transform.rotation);
                center.y = bottomY + GetVerticalExtent(SoloBaseRotation);
                Vector3 levelPosition = center - SoloBaseRotation * Vector3.Scale(itemCollider.center, transform.lossyScale);
                Physics.SyncTransforms();
                // 바닥 이음새와 살짝 겹치면 여유를 두고 세운 후 기존 낙하 처리로 안착시킨다.
                if (!TrySetLevel(levelPosition) && GetSoloBottomPoints(out _, out Vector3 freeBottom))
                {
                    // 키가 큰 짐은 기울어진 중심보다 바닥에 닿은 끝을 축으로 세울 때 벽을 피할 수 있다.
                    Vector3 pivot = transform.position + transform.rotation * freeBottom;
                    TrySetLevel(pivot - SoloBaseRotation * freeBottom);
                }
            }

            if (wasCarried) LiftOutOfLoadingSurface();

            // 모든 운반자의 상태 해제
            ClearCarriers();

            IsCarried = false;
            IsFalling = wasCarried;
            FallSpeed = 0f;

            if (wasCarried && hitWall)
                ApplyDamage(wallDamage);

            UpdateCollider();
            Physics.SyncTransforms();
        }

        // 이미 바닥과 겹치면 아래 방향 BoxCast가 바닥을 놓칠 수 있다.
        private void LiftOutOfLoadingSurface()
        {
            var scene = gameObject.scene.GetPhysicsScene();
            var rotation = transform.rotation;
            var center = GetCenter(transform.position, rotation);
            var half = GetHalfSize();
            int count = scene.OverlapBox(center, half, poseHits, rotation, obstacleMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var surface = poseHits[i];
                if (!(surface.GetComponentInParent<TruckDelivery>() is TruckDelivery truck) ||
                    !truck.LoadingSurface(surface)) continue;

                float lift = surface.bounds.max.y - center.y + GetVerticalExtent(rotation) + 2f * Skin;
                if (lift <= 0f) continue;
                int hits = scene.BoxCast(center + Vector3.up * lift, half, Vector3.down, obstacleHits,
                    rotation, lift + Skin, obstacleMask, QueryTriggerInteraction.Ignore);
                for (int j = 0; j < hits; j++)
                {
                    var hit = obstacleHits[j];
                    if (hit.collider != surface || hit.normal.y < 0.5f) continue;
                    float correction = Mathf.Max(0f, lift - hit.distance + Skin);
                    transform.position += Vector3.up * correction;
                    center.y += correction;
                    break;
                }
            }
        }

        // 운반자 초기화
        private void ClearCarriers()
        {
            IsPickingUp = false;
            pickupGrace = TickTimer.None;
            pickupHoldPoint = null;
            NetworkObject first = Carrier;
            NetworkObject second = SecondCarrier;

            Carrier = null;
            SecondCarrier = null;
            if (IsRhythmActive) RhythmResult = -1;
            IsRhythmActive = false;
            // 결과 UI가 직전 리듬 종류를 읽을 수 있도록 IsRepeatRhythm은 다음 StartRhythm까지 유지
            RepeatRhythmRemaining = 0f;
            RhythmFirstStartPosition = Vector3.zero;
            RhythmSecondStartPosition = Vector3.zero;
            RhythmFirstHit = false;
            RhythmSecondHit = false;
            FirstGripEnd = SecondGripEnd = 0;
            FirstGripAlong = SecondGripAlong = 0f;
            SoloAnchorOffset = Vector3.zero;
            SoloBaseRotation = Quaternion.identity;
            SoloPreviousPlayerPosition = Vector3.zero;

            CarryOffset = Vector3.zero;
            StartSeparation = Vector3.zero;
            CoopStartRotation = Quaternion.identity;
            ClearCoopPlan();

            if (first != null && first.IsValid)
                first.GetComponent<PlayerInteraction>()?.ClearHeldItem(Object);

            if (second != null && second.IsValid)
                second.GetComponent<PlayerInteraction>()?.ClearHeldItem(Object);
        }

        // 네트워크 물리 처리
        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority) return;

            // 대형 이삿짐 협동 운반 처리
            if (IsPickingUp)
            {
                UpdatePickup();
                return;
            }
            if (pantryKind == PantryKind.CursedSack && IsCarried && !CurseTimer.IsRunning)
                CurseTimer = TickTimer.CreateFromSeconds(Runner, StoryQuestManager.For(Runner)?.SackDuration ?? 25f);
            UpdateLargeCarry();

            if (!IsFalling) return;
            if (throwVelocity != Vector3.zero)
            {
                AdvanceThrow(Runner.DeltaTime);
                return;
            }

            float deltaTime = Runner.DeltaTime;

            FallSpeed = Mathf.Min(FallSpeed + gravity * deltaTime, maxFallSpeed);

            float distance = FallSpeed * deltaTime;

            Physics.SyncTransforms();

            Vector3 center = GetCenter(transform.position, transform.rotation);
            Vector3 halfSize = GetHalfSize();

            // 낙하 중 바닥 및 장애물 충돌 검사
            if (FindObstacle(center, halfSize, Vector3.down, transform.rotation, distance + Skin, out RaycastHit hit))
            {
                float moveDistance = Mathf.Max(0f, hit.distance - Skin);

                transform.position += Vector3.down * moveDistance;

                // 벽에 맞아 수평 속도가 사라져도 처음 착지할 때까지 실제 투척으로 취급한다.
                bool brokeVase = fallingAfterThrow && ButlerRoomStory.For(Runner) is ButlerRoomStory room &&
                    room.TryBreakLureFromThrow(this, hit.collider);
                fallingAfterThrow = false;
                HandleImpact(FallSpeed);
                FallSpeed = 0f;
                IsFalling = brokeVase;
            }
            else
            {
                transform.position += Vector3.down * distance;
            }

            // 맵 아래로 떨어졌을 경우 복구
            if (transform.position.y < -20f)
            {
                ResetToOriginalPosition();
            }
        }

        // 낙하 충격에 따른 데미지
        private NetworkObject noiseCarrier;
        private void ImpactNoise(bool wall, float speed)
        {
            var story = StoryQuestManager.For(Runner);
            if (!story || !HasStateAuthority || !noiseCarrier || !noiseCarrier.IsValid) return;
            story.ReportNoise(wall ? MansionNoiseKind.Collision : MansionNoiseKind.Drop, transform.position,
                Mathf.Clamp(speed / 8f, 0.25f, 2f), wall ? story.Noise.collisionRadius : story.Noise.dropRadius,
                noiseCarrier.gameObject);
        }

        private void HandleImpact(float impactSpeed)
        {
            if (pendingCurse)
            {
                pendingCurse = false;
                StoryQuestManager.For(Runner)?.Scream(transform.position,
                    noiseCarrier && noiseCarrier.IsValid ? noiseCarrier.gameObject : null);
            }
            else if (impactSpeed > 0.5f) ImpactNoise(false, impactSpeed);
            noiseCarrier = null;
            if (impactSpeed <= safeImpactSpeed) return;

            int damage = Mathf.CeilToInt((impactSpeed - safeImpactSpeed) * impactDamageMultiplier);

            ApplyDamage(damage);
        }

        // 내구도 감소
        public void ApplyDamage(int damage)
        {
            if (!HasStateAuthority || EntranceStatue || damage <= 0 || IsBroken) return;

            Durability = Mathf.Max(0, Durability - damage);
            if (IsBedroomPortrait && LastPortraitCarrier && LastPortraitCarrier.IsValid)
                StoryQuestManager.For(Runner)?.BedroomImpact(this, LastPortraitCarrier);
            if (PortraitRoom > 0 && LastPortraitCarrier && LastPortraitCarrier.IsValid &&
                StoryQuestManager.For(Runner) is StoryQuestManager story)
                story.PortraitImpact(this, LastPortraitCarrier);

            print($"{itemName} 손상 : -{damage} / 남은 내구도 : {Durability}");

            if (IsBroken)
            {
                print($"{itemName} 파손되었습니다.");
            }
        }

        // 충돌체의 중심
        private Vector3 GetCenter(Vector3 position, Quaternion rotation)
        {
            return position + rotation * Vector3.Scale(itemCollider.center, transform.lossyScale);
        }

        // 충돌체의 절반 크기
        private Vector3 GetHalfSize()
        {
            Vector3 size = Vector3.Scale(itemCollider.size * 0.5f, transform.lossyScale);

            return new Vector3(
                Mathf.Max(0.005f, Mathf.Abs(size.x) - Skin),
                Mathf.Max(0.005f, Mathf.Abs(size.y) - Skin),
                Mathf.Max(0.005f, Mathf.Abs(size.z) - Skin)
            );
        }

        // 이동 경로의 가장 가까운 장애물 탐색
        private bool FindObstacle(Vector3 center, Vector3 halfSize, Vector3 direction, Quaternion rotation, float distance, out RaycastHit closestHit, bool ignoreFloor = false, ContactFilter filter = ContactFilter.All)
        {
            closestHit = default;

            int count = gameObject.scene.GetPhysicsScene().BoxCast(center, halfSize, direction, obstacleHits, rotation, distance, obstacleMask, QueryTriggerInteraction.Ignore);
            while (filter != ContactFilter.All && count == obstacleHits.Length)
            {
                System.Array.Resize(ref obstacleHits, obstacleHits.Length * 2);
                count = gameObject.scene.GetPhysicsScene().BoxCast(center, halfSize, direction, obstacleHits, rotation, distance, obstacleMask, QueryTriggerInteraction.Ignore);
            }

            float nearestDistance = float.PositiveInfinity;
            bool found = false;

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = obstacleHits[i];
                if (!IsObstacle(hit.collider, filter)) continue;
                if (ignoreFloor && hit.normal.y >= 0.6f) continue;
                if (EntranceStatue && IsCarried && hit.distance <= 0f && Separating(hit.collider, direction)) continue;
                if (hit.distance >= nearestDistance) continue;

                nearestDistance = hit.distance;
                closestHit = hit;
                found = true;
            }

            return found;
        }

        // 자기 자신의 Collider 및 플레이어 제외
        private bool IsObstacle(Collider obstacle, ContactFilter filter, bool groundProbe = false)
        {
            if (obstacle == null) return false;
            if (obstacle.transform == transform || obstacle.transform.IsChildOf(transform)) return false;
            if (obstacle.GetComponentInParent<PlayerMovement>() != null) return false;
            if (itemSize != ItemSize.Small && IsFloorRug(obstacle)) return false;
            if (filter == ContactFilter.All) return true;
            // 적재 중 이동 검사만 통과시킨다. 끄는 끝의 지면 검사와 낙하 물리는 유지한다.
            if (!groundProbe && obstacle.GetComponentInParent<TruckDelivery>() is TruckDelivery truck &&
                truck.AllowsCarriedItem(obstacle)) return false;
            if (filter == ContactFilter.Carry) return true;
            if (obstacle.GetComponentInParent<CarryableItem>() != null) return false;
            if (filter == ContactFilter.IgnoreCargo) return true;

            // NavMeshWall also contains props. Match the mansion's structural meshes instead.
            if (IsWallName(obstacle.name)) return true;
            return obstacle is MeshCollider mesh && mesh.sharedMesh && IsWallName(mesh.sharedMesh.name);
        }

        private static bool IsWallName(string name)
        {
            const System.StringComparison cmp = System.StringComparison.OrdinalIgnoreCase;
            return name.Equals("Wall", cmp) || name.StartsWith("Wall (", cmp) ||
                   name.StartsWith("Wall_", cmp) || name.StartsWith("Walls___", cmp) ||
                   name.EndsWith("_exterior_walls", cmp) || name.EndsWith("_side_walls", cmp) ||
                   name.StartsWith("Grand_Hall___upper_walls", cmp) ||
                   name.EndsWith("_StoneWall", cmp) || name.EndsWith("_BoundaryCollider", cmp);
        }

        // 초기 위치 복구
        public void ResetToOriginalPosition()
        {
            if (!HasStateAuthority) return;

            ClearCarriers();
            pendingCurse = false;
            fallingAfterThrow = false;
            CurseTimer = TickTimer.None;

            IsCarried = false;
            IsFalling = false;
            FallSpeed = 0f;

            throwVelocity = Vector3.zero;
            pushLock = TickTimer.None;
            pusher = null;
            transform.SetPositionAndRotation(originalPosition, originalRotation);

            UpdateCollider();
            Physics.SyncTransforms();
        }

        private void UpdateCollider()
        {
            // 집기 시작 틱은 내려놓은 뒤에도 유지되어 늦게 접속해도 같은 책이 보인다.
            if (bookVisual != null) bookVisual.ShowClosed(IsCarried || PickupStartTick != 0);
            if (itemCollider != null)
                itemCollider.enabled = !IsCarried || IsSoloDragging || (IsRhythmActive && !IsRepeatRhythm);

            // FBX에서 생성된 자식 메시가 운반자의 KCC를 밀지 않도록 한다.
            // 벽과 바닥 판정은 기존 TryMoveTo의 BoxCast와 OverlapBox가 담당한다.
            SetModelCollisionSuspended(IsCarried);
        }

        private void SetModelCollisionSuspended(bool suspend)
        {
            if (modelColliders == null || modelCollisionSuspended == suspend) return;
            modelCollisionSuspended = suspend;
            for (int i = 0; i < modelColliders.Length; i++)
            {
                MeshCollider part = modelColliders[i];
                if (!part) continue;
                if (suspend)
                {
                    restoreModelCollider[i] = part.enabled && !part.isTrigger &&
                        part.GetComponentInParent<NetworkObject>(true) == Object;
                    if (restoreModelCollider[i]) part.enabled = false;
                }
                else if (restoreModelCollider[i])
                {
                    part.enabled = true;
                }
            }
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (bookVisual != null) bookVisual.ShowClosed(false);
            SetModelCollisionSuspended(false);
        }

        public override void Render()
        {
            UpdateCollider();
        }
    }
}