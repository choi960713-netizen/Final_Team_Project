using Fusion;
using HGD.Mansion;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KTS
{
    public class PlayerInteraction : NetworkBehaviour
    {
        [Header("References")]
        [SerializeField] private Transform cameraRoot;
        internal Vector3 RescueEye => cameraRoot ? cameraRoot.position : transform.position + Vector3.up;
        [SerializeField] private Transform holdPoint;

        [Header("Interaction Settings")]
        [SerializeField] private float interactionDistance = 2.5f;
        [SerializeField] private LayerMask interactionMask = ~0;

        // Expired timers stay assigned so re-entering cannot restart the lock.
        [Networked] internal TickTimer MaidDoorTimer { get; set; }
        [Networked] public NetworkObject HeldItem { get; private set; }

        [Networked] public HidingWardrobe Shelter { get; internal set; }
        internal Transform HoldPoint => holdPoint;
        public bool IsCarrying => HeldItem != null;

        public CarryableItem HeldCarryable => HeldItem != null ? HeldItem.GetComponent<CarryableItem>() : null;

        public bool IsLargeCarryActive
        {
            get
            {
                CarryableItem item = HeldCarryable;

                return item != null && item.Size == ItemSize.Large && item.IsCarried;
            }
        }

        // 운반 중 이동속도
        public float SpeedMultiplier
        {
            get
            {
                CarryableItem item = HeldCarryable;

                if (item == null) return 1f;

                return item.SpeedMultiplier;
            }
        }

        // 동작 시간은 Host 틱을 기준으로 전파한다. 실제 대상과 힘은 Host만 결정한다.
        // Overhand Throw 원본 0~49 프레임. 오른손이 전방으로 넘어가는 11프레임에 발사한다.
        internal const float ThrowTime = 49f / 30f;
        internal const float ReleaseTime = 11f / 30f;
        private const float PushStart = 0.14f;
        [Header("소형 이삿짐 던지기")]
        [Tooltip("수평 속도만 조절합니다. 1은 기존 거리, 1.5는 같은 높이에서 약 1.5배입니다.")]
        [SerializeField, Range(0.5f, 3f), InspectorName("투척 거리 배율")] private float throwDistanceMultiplier = 1.5f;
        [SerializeField, Min(0f)] private float throwSpeed = 8f;
        [SerializeField, Min(0f)] private float throwLift = 2.6f;
        [Header("이삿짐 밀기")]
        [SerializeField, Min(0f)] private float mediumPushSpeed = 0.8f;
        [SerializeField, Min(0f)] private float largePushSpeed = 0.5f;

        [Networked] private int ActionTick { get; set; }
        [Networked] private int ActionKind { get; set; }
        private CarryableItem actionItem;
        private TickTimer pushInputTimeout;
        private Vector3 actionDirection;
        [Networked] private float PushSpeed { get; set; }
        [Networked] internal float PushSeconds { get; private set; }
        internal bool Pushing => ActionKind == 2;
        internal bool Throwing => ActionKind == 1;
        internal bool ActionActive => Pushing || (Throwing && ((int)Runner.Tick - ActionTick) * Runner.DeltaTime < ThrowTime);
        internal float ActionSeconds => ActionKind == 0 ? -1f :
            (float)(HasStateAuthority ? Runner.LocalRenderTime : Runner.RemoteRenderTime) - ActionTick * Runner.DeltaTime;

        // Cosmetic events only. Never use the carry action lock for a slap or reaction.
        internal const float SlapDuration = 46f / 30f;
        internal const float HitDuration = 32f / 30f;
        [SerializeField, Min(0.1f)] private float slapRange = 1.25f;
        [Networked] private int SlapTick { get; set; }
        [Networked] internal int LocalHitYaw { get; private set; }
        [Networked] private int HitTick { get; set; }
        private bool slapPending;
        private readonly RaycastHit[] slapHits = new RaycastHit[32];

        private float RenderAge(int tick) => tick == 0 ? -1f :
            (float)(HasStateAuthority ? Runner.LocalRenderTime : Runner.RemoteRenderTime) - tick * Runner.DeltaTime;
        internal float SlapAge => RenderAge(SlapTick);
        internal float HitAge => RenderAge(HitTick);

        private void StartSlap(Vector2 look)
        {
            if (Shelter || (SlapTick != 0 && ((int)Runner.Tick - SlapTick) * Runner.DeltaTime < SlapDuration))
                return;
            // A quick click on pushable furniture still belongs to the push interaction.
            if (TryRaycastInteraction(look, out var hit) &&
                hit.collider.GetComponentInParent<CarryableItem>() is CarryableItem item &&
                item.Size != ItemSize.Small) return;
            SlapTick = (int)Runner.Tick;
            slapPending = true;
        }

        private void CheckSlapContact()
        {
            if (!slapPending) return;
            if (HeldItem || ActionActive || Shelter || DeathView.Eliminated(this))
            {
                slapPending = false;
                SlapTick = 0;
                return;
            }
            if (((int)Runner.Tick - SlapTick) * Runner.DeltaTime < 20f / 30f) return;
            slapPending = false;
            Vector3 origin = cameraRoot.position;
            float best = slapRange;
            PlayerInteraction target = null;
            var scene = gameObject.scene.GetPhysicsScene();
            Physics.SyncTransforms();
            foreach (var player in Runner.ActivePlayers)
            {
                if (!Runner.TryGetPlayerObject(player, out var obj) || obj == Object ||
                    !obj.TryGetComponent(out PlayerInteraction other) || !other.HasStateAuthority ||
                    !other.cameraRoot || other.Shelter || DeathView.Eliminated(other)) continue;
                Vector3 delta = other.cameraRoot.position - origin;
                float distance = delta.magnitude;
                if (distance > best || Vector3.Dot(transform.forward, delta.normalized) < 0.8f) continue;
                int count = scene.Raycast(origin, delta.normalized, slapHits, distance,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                bool blocked = count == slapHits.Length;
                for (int i = 0; i < count && !blocked; i++)
                {
                    var owner = slapHits[i].collider.GetComponentInParent<PlayerInteraction>();
                    blocked = owner != this && owner != other;
                }
                if (blocked) continue;
                best = distance;
                target = other;
            }
            if (!target) return;
            // Freeze the impact side in the victim's frame, independent of camera offsets.
            Vector3 away = Vector3.ProjectOnPlane(target.transform.position - transform.position, Vector3.up);
            if (away.sqrMagnitude < 0.0001f) away = transform.forward;
            target.LocalHitYaw = Mathf.RoundToInt(Vector3.SignedAngle(target.transform.forward, away, Vector3.up));
            target.HitTick = (int)Runner.Tick;
        }

        private static Vector3 ThrowDirection(Vector2 look) =>
            Quaternion.Euler(Mathf.Clamp(look.x, -85f, 45f), look.y, 0f) * Vector3.forward;

        private Vector3 ThrowVelocity(CarryableItem item, Vector3 direction)
        {
            Vector3 velocity = direction * throwSpeed + Vector3.up * throwLift;
            velocity.x *= throwDistanceMultiplier;
            velocity.z *= throwDistanceMultiplier;
            // 조준선에 가장 먼저 닿는 물체가 퀘스트 항아리일 때만 손과 카메라의 시차를 보정한다.
            if (cameraRoot && ButlerRoomStory.For(Runner) is ButlerRoomStory room && room.LureReady &&
                gameObject.scene.GetPhysicsScene().Raycast(cameraRoot.position, direction, out var hit,
                    6f, interactionMask, QueryTriggerInteraction.Ignore) && room.IsLure(hit.collider))
                return item.AimAtLure(holdPoint, velocity, hit.collider.bounds.center);
            return velocity;
        }

        internal int PreviewThrow(CarryableItem item, Vector2 look, Vector3[] path, out RaycastHit hit) =>
            item.PredictThrow(holdPoint, ThrowVelocity(item, ThrowDirection(look)), path, out hit);

        private void StartThrow(Vector2 look)
        {
            var item = HeldCarryable;
            if (!item || item.Size != ItemSize.Small || item.Carrier != Object || !item.IsCarried) return;
            if (!float.IsFinite(look.x) || !float.IsFinite(look.y)) return;
            actionItem = item;
            actionDirection = ThrowDirection(look);
            ActionKind = 1;
            ActionTick = (int)Runner.Tick;
        }

        [Header("Push Contact")]
        [SerializeField, Range(0.39f, 0.58f)] private float pushStandOff = 0.43f;
        [SerializeField, Min(0.1f)] private float pushApproachSpeed = 2.6f;
        [Networked] private NetworkObject PushTarget { get; set; }
        [Networked] private Vector3 PushAnchor { get; set; }
        [Networked] internal Vector3 PushDirection { get; private set; }
        [Networked] internal NetworkBool PushReady { get; private set; }
        [Networked] private Vector3 LeftContact { get; set; }
        [Networked] private Vector3 RightContact { get; set; }
        [Networked] private Vector3 LeftNormal { get; set; }
        [Networked] private Vector3 RightNormal { get; set; }

        internal bool GetPushHands(out Vector3 left, out Vector3 right, out Vector3 ln, out Vector3 rn)
        {
            left = right = ln = rn = default;
            if (!Pushing || !PushReady || !PushTarget || !PushTarget.IsValid) return false;
            var basis = PushTarget.transform;
            left = basis.TransformPoint(LeftContact);
            right = basis.TransformPoint(RightContact);
            ln = basis.TransformDirection(LeftNormal);
            rn = basis.TransformDirection(RightNormal);
            return true;
        }

        // 상자 외곽을 기준으로 접근하되 손은 쿠션, 등받이 등 실제 모델의 면을 우선한다.
        private bool PreparePush(CarryableItem item, Vector3 view)
        {
            var box = item.GetComponent<BoxCollider>();
            if (!box || !box.enabled) return false;
            var basis = box.transform;
            Vector3 center = basis.TransformPoint(box.center);
            Vector3 near = box.ClosestPoint(new Vector3(transform.position.x, center.y, transform.position.z));
            Vector3 forward = Vector3.ProjectOnPlane(near - transform.position, Vector3.up).normalized;
            if (Vector3.Dot(view, forward) < 0.45f) return false;
            Vector3 side = Vector3.Cross(Vector3.up, forward);
            Vector3 half = Vector3.Scale(box.size, basis.lossyScale) * 0.5f;
            float extent = Mathf.Abs(Vector3.Dot(side, basis.right) * half.x)
                         + Mathf.Abs(Vector3.Dot(side, basis.forward) * half.z);
            float width = Mathf.Min(0.19f, extent * 0.58f);
            float limit = Mathf.Max(0f, extent - width - 0.025f);
            float x = Mathf.Clamp(Vector3.Dot(near - center, side), -limit, limit);
            near += side * (x - Vector3.Dot(near - center, side));
            float y = Mathf.Min(transform.position.y + 1.19f, box.bounds.max.y - Mathf.Min(0.065f, half.y * 0.4f));
            Vector3 origin = new Vector3(near.x, y, near.z) - forward * 0.65f;
            var meshes = item.GetComponentsInChildren<MeshCollider>();
            bool Sample(float sign, out RaycastHit best)
            {
                best = default;
                float score = float.PositiveInfinity;
                for (int i = 0; i < 75; i++)
                {
                    float lateral = (i % 5) switch
                    {
                        0 => width,
                        1 => width * 0.64f,
                        2 => width * 0.32f,
                        3 => 0.26f,
                        _ => 0.32f
                    };
                    if (lateral > extent) continue;
                    Vector3 start = origin + side * (sign * lateral) - Vector3.up * (0.065f * (i / 5));
                    if (start.y < transform.position.y + 0.32f) break;
                    var ray = new Ray(start, forward);
                    foreach (var mesh in meshes)
                    {
                        if (!mesh.enabled || mesh.isTrigger || !mesh.Raycast(ray, out var hit, 1.06f)) continue;
                        float facing = Vector3.Dot(hit.normal, -forward);
                        if (facing < 0.28f) continue;
                        float cost = hit.distance + Mathf.Abs(width - lateral) + 0.05f * (i / 5) - facing * 0.1f;
                        if (cost >= score) continue;
                        score = cost;
                        best = hit;
                    }
                }
                // 낮은 탁자 또는 의자 앞쪽의 열린 공간은 윗면을 짚는다.
                if (score == float.PositiveInfinity || best.point.y < transform.position.y + 0.64f)
                {
                    for (int j = 0; j < 6; j++)
                    {
                        float spread = width * (j % 3 == 0 ? 1f : j % 3 == 1 ? 0.64f : 0.32f);
                        Vector3 top = near + side * (sign * spread) + forward * (j < 3 ? 0.05f : 0.12f);
                        top.y = transform.position.y + 1.3f;
                        foreach (var mesh in meshes)
                        {
                            if (!mesh.enabled || mesh.isTrigger ||
                                !mesh.Raycast(new Ray(top, Vector3.down), out var hit, 1.1f) ||
                                hit.normal.y < 0.6f) continue;
                            float cost = hit.distance + 0.03f * j - 0.4f;
                            if (cost >= score) continue;
                            best = hit;
                            score = cost;
                        }
                    }
                }
                if (score < float.PositiveInfinity) return true;
                return box.Raycast(new Ray(origin + side * (sign * width), forward), out best, 1.06f);
            }
            if (!Sample(-1f, out var l) || !Sample(1f, out var r)) return false;
            PushDirection = forward;
            PushTarget = item.Object;
            PushAnchor = basis.InverseTransformPoint(near);
            LeftContact = basis.InverseTransformPoint(l.point);
            RightContact = basis.InverseTransformPoint(r.point);
            LeftNormal = basis.InverseTransformDirection(l.normal);
            RightNormal = basis.InverseTransformDirection(r.normal);
            return true;
        }

        private void EndPush()
        {
            if (actionItem && actionItem.Object && actionItem.Object.IsValid)
                actionItem.ReleasePush(Object);
            actionItem = null;
            ActionKind = 0;
            PushSpeed = 0f;
            PushReady = false;
            PushTarget = null;
            PushSeconds = 0f;
        }

        // 좌클릭은 대상을 잡고, 전진 입력이 있는 틱에만 짐과 KCC를 함께 움직인다.
        internal Vector3 ProcessPush(GameplayInput input, NetworkButtons previous, bool grounded)
        {
            bool held = input.Buttons.IsSet(PlayerButton.PushHeld);
            Vector3 view = Quaternion.Euler(0f, input.LookRotation.y, 0f) * Vector3.forward;
            if (HasStateAuthority)
            {
                if (!Pushing)
                {
                    if (!held || !grounded || HeldItem || ActionActive || Shelter || DeathView.Eliminated(this) ||
                        !input.Buttons.WasPressed(previous, PlayerButton.ItemAction) ||
                        !TryRaycastInteraction(input.LookRotation, out var hit)) return Vector3.zero;
                    var item = hit.collider.GetComponentInParent<CarryableItem>();
                    if (!item || !item.CanPush || !PreparePush(item, view) || !item.ReservePush(Object))
                    {
                        PushTarget = null;
                        return Vector3.zero;
                    }
                    actionItem = item;
                    ActionKind = 2;
                    ActionTick = (int)Runner.Tick;
                    PushSeconds = 0f;
                }
                if (!held || !grounded || Shelter || DeathView.Eliminated(this) ||
                    !PushTarget || !PushTarget.IsValid || Vector3.Dot(view, PushDirection) < 0.4f ||
                    !actionItem || !actionItem.ReservePush(Object))
                {
                    EndPush();
                    return Vector3.zero;
                }
                pushInputTimeout = TickTimer.CreateFromSeconds(Runner, 0.2f);
                PushSpeed = 0f;
            }

            if (!Pushing || !held || !grounded || !PushTarget || !PushTarget.IsValid) return Vector3.zero;
            Vector3 forward = PushDirection;
            Vector3 target = PushTarget.transform.TransformPoint(PushAnchor) - forward * pushStandOff;
            Vector3 delta = Vector3.ProjectOnPlane(target - transform.position, Vector3.up);
            if (delta.magnitude > (PushReady ? 0.09f : 0.035f))
            {
                // 짐을 당기지 않고 플레이어만 KCC로 접근한다. 막히면 자동 접근을 취소한다.
                if (HasStateAuthority)
                {
                    if (PushReady)
                    {
                        PushReady = false;
                        ActionTick = (int)Runner.Tick;
                    }
                    if (delta.magnitude > interactionDistance ||
                        ((int)Runner.Tick - ActionTick) * Runner.DeltaTime > 1.5f)
                    {
                        EndPush();
                        return Vector3.zero;
                    }
                }
                return Vector3.ClampMagnitude(delta / Runner.DeltaTime, pushApproachSpeed);
            }
            if (HasStateAuthority && !PushReady)
            {
                PushReady = true;
                ActionTick = (int)Runner.Tick;
            }
            if (!PushReady || input.MoveDirection.y <= 0f ||
                ((int)Runner.Tick - ActionTick) * Runner.DeltaTime < PushStart) return Vector3.zero;
            if (HasStateAuthority)
            {
                float speed = actionItem.Size == ItemSize.Medium ? mediumPushSpeed : largePushSpeed;
                if (speed > 0f && actionItem.TryPushStep(Object, forward, speed * Runner.DeltaTime, interactionDistance))
                {
                    PushSpeed = speed;
                    PushSeconds += Runner.DeltaTime;
                }
            }
            return forward * PushSpeed;
        }

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority) return;
            if (BoardHoldTime > 0f && ((int)Runner.Tick - lastBoardTick > 1 || Shelter || DeathView.Eliminated(this)))
                CancelBoards();
            CheckSlapContact();
            if (Pushing)
            {
                if (!actionItem || !actionItem.Object || !actionItem.Object.IsValid ||
                    Shelter || DeathView.Eliminated(this) || pushInputTimeout.ExpiredOrNotRunning(Runner))
                    EndPush();
                return;
            }
            if (!Throwing || !actionItem) return;
            if (!actionItem.Object || !actionItem.Object.IsValid || Shelter || DeathView.Eliminated(this))
            {
                actionItem = null;
                return;
            }
            if (HeldItem != actionItem.Object)
            {
                actionItem = null;
                ActionKind = 0;
                return;
            }

            float elapsed = ((int)Runner.Tick - ActionTick) * Runner.DeltaTime;
            if (!actionItem.FollowThrow(holdPoint, Mathf.Clamp01(elapsed / ReleaseTime)))
            {
                // 천장이나 벽에 걸리면 현재 안전한 위치에 내려놓는다.
                actionItem.BeginDrop();
                actionItem = null;
                ActionKind = 0;
                return;
            }
            if (elapsed < ReleaseTime) return;
            actionItem.ThrowFrom(Object, ThrowVelocity(actionItem, actionDirection));
            actionItem = null;
        }

        [Networked] internal float BoardHoldTime { get; private set; }
        [Networked] internal int HeldPlankIndex { get; private set; }
        [Networked] private NetworkObject BoardTarget { get; set; }
        [Networked] private float BoardGripAlong { get; set; }
        private EntranceBarricade heldBoards;

        internal bool TryBoardPose(out Pose grip, out float progress)
        {
            grip = default;
            progress = 0f;
            if (BoardHoldTime <= 0f || !BoardTarget || !BoardTarget.IsValid ||
                !BoardTarget.TryGetComponent(out EntranceBarricade boards)) return false;
            progress = Mathf.Clamp01(BoardHoldTime / boards.HoldSeconds);
            return boards.GripPose(HeldPlankIndex, BoardGripAlong, out grip);
        }

        private int lastBoardTick;

        private void CancelBoards()
        {
            BoardHoldTime = 0f;
            heldBoards = null;
            BoardTarget = null;
            HeldPlankIndex = -1;
        }

        private void HoldBoards(EntranceBarricade boards, int index, Vector3 hit)
        {
            if (index < 0 || boards.Runner != Runner || !boards.HasStateAuthority) return;
            if (!boards.InReach(index, transform.position, hit) ||
                (heldBoards && Mathf.Abs(Vector3.Dot(transform.position - boards.transform.position,
                    boards.transform.forward) - BoardGripAlong) > 0.24f))
            {
                CancelBoards();
                return;
            }
            if (!heldBoards)
            {
                BoardTarget = boards.Object;
                BoardGripAlong = boards.GripAlong(index, transform.position, hit);
            }
            HeldPlankIndex = index;
            heldBoards = boards;
            lastBoardTick = (int)Runner.Tick;
            BoardHoldTime += Runner.DeltaTime;
            if (BoardHoldTime + 0.00001f < boards.HoldSeconds) return;
            boards.RemovePlank(index);
            CancelBoards();
        }

        private TruckDelivery questTruck;
        private float nextTruckSearch;
        internal TruckDelivery QuestTruck
        {
            get
            {
                if (!questTruck || !questTruck.Object || !questTruck.Object.IsValid)
                {
                    if (Time.unscaledTime < nextTruckSearch) return null;
                    nextTruckSearch = Time.unscaledTime + 1f;
                    foreach (var truck in FindObjectsByType<TruckDelivery>(FindObjectsSortMode.None))
                        if (truck.Object && truck.Object.IsValid && truck.Runner == Runner)
                            return questTruck = truck;
                    return null;
                }
                return questTruck;
            }
        }

        [Networked] internal int CuttingRoom { get; private set; }
        [Networked] internal float CuttingSeconds { get; private set; }
        private int lastCutTick;

        private bool CutPortrait(GameplayInput input)
        {
            if (input.Buttons.IsSet(PlayerButton.CutPortrait) && !HeldItem && !Shelter &&
                !ActionActive && !DeathView.Eliminated(this) && BoardHoldTime <= 0f &&
                TryRaycastInteraction(input.LookRotation, out var hit) && hit.distance <= interactionDistance &&
                hit.collider.GetComponentInParent<CarryableItem>() is CarryableItem item &&
                item.Object && item.Object.IsValid && item.CanCutPortrait &&
                StoryQuestManager.For(Runner) is StoryQuestManager story && (story.PendingPortrait(item) || story.CanCutBedroom(item)) &&
                story.OwnsFloorItem(Object, FloorItem.CarvingTool))
            {
                int tick = (int)Runner.Tick;
                // 일반 그림은 방 번호 1~8, 침실 그림은 -1, 대기 중은 0.
                bool bedroom = item.IsBedroomPortrait;
                int target = bedroom ? -1 : item.PortraitRoom;
                if (CuttingRoom != target || tick - lastCutTick != 1) CuttingSeconds = 0;
                lastCutTick = tick;
                CuttingRoom = target;
                CuttingSeconds += Runner.DeltaTime;
                if (CuttingSeconds >= (bedroom ? story.BedroomCutDuration : story.CutDuration))
                {
                    if (bedroom) story.DefaceBedroomPortrait(Object, item);
                    else if (story.RecordFloorPortrait(target - 1, Object, true))
                    {
                        item.RuinPortrait();
                        Runner.Despawn(item.Object);
                    }
                    CuttingRoom = 0;
                    CuttingSeconds = 0;
                }
                return true;
            }
            CuttingRoom = 0;
            CuttingSeconds = 0;
            return false;
        }

        public void ProcessInput(GameplayInput input, NetworkButtons previousButtons)
        {
            if (!HasStateAuthority) return;
            if (cameraRoot == null || holdPoint == null) return;
            if (CutPortrait(input)) return;

            // 구조 입력만 소비한다. 들고 있는 물건의 위치 갱신은 계속한다.
            if (input.Buttons.IsSet(PlayerButton.Interact) && StoryQuestManager.For(Runner) is StoryQuestManager rescue &&
                rescue.RescueKey(this, input.LookRotation, input.Buttons.WasPressed(previousButtons, PlayerButton.Interact)))
                input.Buttons.Set(PlayerButton.Interact, false);

            if (BoardHoldTime > 0f)
            {
                if (!HeldItem && !Shelter && !ActionActive && !DeathView.Eliminated(this) &&
                    input.Buttons.IsSet(PlayerButton.Interact) && heldBoards &&
                    (int)Runner.Tick - lastBoardTick == 1 &&
                    TryRaycastInteraction(input.LookRotation, out var boardHit) &&
                    heldBoards.IndexOf(boardHit.collider) == HeldPlankIndex)
                {
                    HoldBoards(heldBoards, HeldPlankIndex, boardHit.point);
                    return;
                }
                CancelBoards();
            }

            // 소형 및 중형 운반 처리
            if (HeldItem != null)
            {
                CarryableItem item = HeldCarryable;

                if (item == null)
                {
                    HeldItem = null;
                    return;
                }

                // 대형은 CarryableItem에서 별도로 이동 처리
                if (item.IsPickingUp || (Throwing && actionItem == item)) return;
                if (item.Size != ItemSize.Large)
                {
                    if (!item.Follow(holdPoint))
                    {
                        item.BeginDrop(true);
                        HeldItem = null;

                        print("장애물 충돌로 이삿짐을 떨어뜨렸습니다.");

                        return;
                    }
                }
            }

            if (ActionActive || DeathView.Eliminated(this)) return;
            if (HeldItem && HeldItem.Id == input.ThrowReleaseItem)
            {
                StartThrow(input.LookRotation);
                return;
            }
            if (input.Buttons.WasPressed(previousButtons, PlayerButton.ItemAction))
            {
                if (!HeldItem) StartSlap(input.LookRotation);
                return;
            }

            // E키 상호작용
            bool pressed = input.Buttons.WasPressed(previousButtons, PlayerButton.Interact);
            if (!HeldItem && !Shelter && input.Buttons.IsSet(PlayerButton.Interact) &&
                ButlerRoomStory.For(Runner) is ButlerRoomStory theft && theft.IsCleaning)
            {
                Physics.SyncTransforms();
                var aim = new Ray(cameraRoot.position,
                    Quaternion.Euler(input.LookRotation.x, input.LookRotation.y, 0f) * Vector3.forward);
                if (theft.TrySteal(this, aim, interactionMask, pressed)) return;
            }
            if (!HeldItem && !Shelter && input.Buttons.IsSet(PlayerButton.Interact) &&
                MaidRoomStory.For(Runner) is MaidRoomStory laundry && laundry.UniformHolder == Object &&
                TryRaycastInteraction(input.LookRotation, out var tubHit) && tubHit.distance <= interactionDistance &&
                laundry.Work(this, tubHit.collider, pressed)) return;
            if (!pressed) return;
            bool hitSomething = TryRaycastInteraction(input.LookRotation, out RaycastHit hit, 4.5f);
            if (!HeldItem && !Shelter && StoryQuestManager.For(Runner) is StoryQuestManager floor)
            {
                var aim = new Ray(cameraRoot.position, Quaternion.Euler(input.LookRotation.x, input.LookRotation.y, 0f) * Vector3.forward);
                float range = hitSomething ? Mathf.Min(hit.distance, interactionDistance) : interactionDistance;
                if (hitSomething && floor.InspectBedroom(this, hit, interactionDistance)) return;
                if (floor.TalkToBoy(this, aim, range) || floor.PickupFloorItem(Object, aim, range)) return;
            }
            if (!HeldItem && !Shelter && QuestTruck is TruckDelivery truck &&
                truck.LookingAtOperator(new Ray(cameraRoot.position,
                    Quaternion.Euler(input.LookRotation.x, input.LookRotation.y, 0f) * Vector3.forward), interactionDistance, hit))
            {
                if (StoryQuestManager.For(Runner) is StoryQuestManager manager &&
                    manager.SpeakFloorOperator(truck, Object)) return;
                truck.TalkToOperator();
                return;
            }
            if (hitSomething && hit.distance <= interactionDistance &&
                ButlerRoomStory.For(Runner) is ButlerRoomStory butler && butler.Use(hit.collider, this)) return;
            if (hitSomething && hit.distance <= interactionDistance &&
                DiningRoomStory.For(Runner) is DiningRoomStory dining && dining.Use(hit, this)) return;
            if (hitSomething && MaidRoomStory.For(Runner) is MaidRoomStory room &&
                room.Use(this, hit, interactionDistance)) return;
            if (hitSomething && hit.distance <= interactionDistance && !HeldItem && !Shelter &&
                hit.collider.GetComponentInParent<StoryEventTrigger>() is StoryEventTrigger story && story.CanUse(this))
            {
                story.FireFor(gameObject);
                return;
            }
            if (hitSomething && !HeldItem && hit.collider.GetComponentInParent<EntranceBarricade>() is EntranceBarricade boards)
            {
                if (hit.distance <= interactionDistance) HoldBoards(boards, boards.IndexOf(hit.collider), hit.point);
                return;
            }
            if (hitSomething && EntranceBarricade.BlocksDoor(hit.collider)) return;
            if (hitSomething && StoryQuestManager.For(Runner) is StoryQuestManager gates &&
                gates.UseFloorGate(hit, this, interactionDistance)) return;
            if (hitSomething && ButlerRoomStory.For(Runner) is ButlerRoomStory storage &&
                storage.UseStorageDoor(this, hit, interactionDistance)) return;
            if (hitSomething && hit.collider.GetComponentInParent<MansionDoorInteract>() is MansionDoorInteract mansion &&
                mansion.TryToggle(this, hit)) return;
            hitSomething = hitSomething && hit.distance <= interactionDistance;
            if (hitSomething && !HeldItem && hit.collider.GetComponentInParent<HidingWardrobe>() is HidingWardrobe wardrobe)
            {
                wardrobe.Enter(this);
                return;
            }
            if (hitSomething && HeldCarryable is CarryableItem small && small.Size == ItemSize.Small &&
                hit.collider.GetComponentInParent<PackingBox>() is PackingBox box)
            {
                // A rejected deposit must never fall through to TryDrop.
                box.Pack(this, small);
                return;
            }
            if (hitSomething && MansionDoorNetwork.TryInteract(hit.collider)) return;
            if (hitSomething && !HeldItem && !Shelter && MJS.Candle.TryInteract(hit.collider)) return;
            // [MJS 추가] 구덩이 벽잡기 (물건을 든 상태에서는 불가)
            if (hitSomething && !IsCarrying
                && MJS.LedgeClimbPoint.TryInteract(hit.collider, GetComponent<PlayerMovement>())) return;
            if (HeldItem != null)
                TryDrop();
            else if (hitSomething)
                TryPickup(hit.collider);
        }

        private bool TryRaycastInteraction(Vector2 lookRotation, out RaycastHit hit, float minimumRange = 0f)
        {
            Vector3 origin = cameraRoot.position;
            Vector3 direction = Quaternion.Euler(lookRotation.x, lookRotation.y, 0f) * Vector3.forward;
            Physics.SyncTransforms();
            return gameObject.scene.GetPhysicsScene().Raycast(origin, direction, out hit,
                Mathf.Max(interactionDistance, minimumRange), interactionMask, QueryTriggerInteraction.Ignore);
        }

        // 물건 들기
        private void TryPickup(Collider target)
        {
            CarryableItem item = target.GetComponentInParent<CarryableItem>();

            if (item == null || item.IsFalling) return;

            if (!item.TryPickup(Object)) return;

            HeldItem = item.Object;
        }

        // 물건 내려놓기
        private void TryDrop()
        {
            CarryableItem item = HeldCarryable;

            if (item != null)
            {
                item.BeginDrop();

                print($"{item.ItemName} 운반 해제");
            }

            HeldItem = null;
        }

        // 거울 귀신에게 붙잡혔을 때 강제로 물건 내려놓기
        public void DropItemForMirrorGrab()
        {
            if (!HasStateAuthority)
                return;

            if (HeldItem == null)
                return;

            // 진행 중인 던지기 동작 취소
            actionItem = null;
            ActionKind = 0;
            PushSpeed = 0f;

            // 기존 내려놓기 기능 사용
            TryDrop();

            Debug.Log("[PlayerInteraction] 거울 귀신에게 붙잡혀 물건을 떨어뜨렸습니다.");
        }

        // 이삿짐에서 운반 상태를 해제할 때 호출
        public void ClearHeldItem(NetworkObject item)
        {
            if (!HasStateAuthority) return;

            if (HeldItem == item)
                HeldItem = null;
        }

        // 개인 퀘스트 아이템 전달·드롭 요청은 소유 플레이어만 전송한다.
        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        public void RPC_MoveFloorItem(int index, int revision, NetworkId target)
        {
            if (!HasStateAuthority || DeathView.Eliminated(this) || Shelter) return;
            StoryQuestManager.For(Runner)?.MoveFloorItem(Object, index, revision, target);
        }

        public void ReleaseOnDisconnect()
        {
            if (!HasStateAuthority) return;
            StoryQuestManager.For(Runner)?.ReleaseFloorItems(Object);

            if (Pushing) EndPush();
            actionItem = null;
            ActionKind = 0;
            TryDrop();
        }
    }
}
