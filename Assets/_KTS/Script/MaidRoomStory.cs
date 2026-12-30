using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KTS
{
    [RequireComponent(typeof(StoryQuestManager))]
    public sealed class MaidRoomStory : NetworkBehaviour
    {
        [SerializeField] private MansionDoorInteract doors;
        [SerializeField] private string doorBone = "Door_1F_24";
        [SerializeField] private CarryableItem bed;
        [SerializeField] private CarryableItem basket;
        [Header("Laundry")]
        [SerializeField] private Transform tub;
        [SerializeField, Min(0)] private float inspectDelay = 3f;
        [SerializeField, Min(0)] private float refillDelay = 10.2f;
        [Networked] private TickTimer TubEffect { get; set; }
        private CarryableItem movableTub;
        [SerializeField, Min(.2f)] private float drainSeconds = 2;
        [SerializeField, Min(.2f)] private float washSeconds = 4;
        [SerializeField, TextArea(2, 6)] private string inspectionText = "배수구가 머리카락으로 막혀 있다. 먼저 머리카락을 걷어 내자.";
        [Header("Maid room")]
        [SerializeField, TextArea(4, 14)] private string memoText;
        [SerializeField, Min(3)] private float readSeconds = 5;
        [SerializeField, Min(1)] private float lockSeconds = 90;

        [Networked] public NetworkObject UniformHolder { get; private set; }
        private Transform leaf;
        private Quaternion closed;
        private StoryEventTrigger entrance;
        private Quaternion sharedLeafRotation;
        private bool localPoseApplied;
        private Coroutine restoreLoop;

        [Networked] private float WorkTime { get; set; }
        private int lastWorkTick;
        public bool UniformWashed => ready && story.IsComplete("Laundry.Wash");
        private StoryQuestManager story;
        private float readingUntil;
        private bool ready;
        internal bool LockedFor(PlayerInteraction player) =>
            ready && leaf && player && player.Runner == Runner && player.MaidDoorTimer.IsRunning &&
            !player.MaidDoorTimer.Expired(Runner) && !story.IsComplete("Maid.Uniform") &&
            !DeathView.Eliminated(player);

        private void Awake()
        {
            foreach (var area in GetComponents<StoryEventTrigger>())
                if (area.IsMaidEntrance) { entrance = area; break; }
            if (!doors || !doors.doorRigRoot) return;
            // Read the authored pose before the shared door snapshots are applied.
            foreach (var bone in doors.doorRigRoot.GetComponentsInChildren<Transform>(true))
                if (bone.name == doorBone) { leaf = bone; closed = bone.localRotation; break; }
        }

        // Only override the collider during a personal movement or interaction query.
        // Never write the mansion's shared LeafStates.
        internal readonly struct DoorPose : System.IDisposable
        {
            private readonly Transform bone;
            private readonly Quaternion previous;

            internal DoorPose(Transform target, Quaternion rotation)
            {
                bone = target;
                previous = target.localRotation;
                bone.localRotation = rotation;
                Physics.SyncTransforms();
            }

            public void Dispose()
            {
                if (!bone) return;
                bone.localRotation = previous;
                Physics.SyncTransforms();
            }
        }

        internal static DoorPose ForMovement(PlayerInteraction player)
        {
            if (!player || !player.Object || !player.Object.IsValid ||
                player.MaidDoorTimer.ExpiredOrNotRunning(player.Runner)) return default;
            var room = For(player.Runner);
            return room && room.LockedFor(player) && room.leaf.localRotation != room.closed
                ? new DoorPose(room.leaf, room.closed) : default;
        }

        // Apply the original hinge before Unity skins the mesh. Keep it in the same
        // pose for every camera and shadow pass, then restore it before simulation.
        private void LateUpdate()
        {
            if (!ready || !Object || !Object.IsValid || !Runner || !Runner.IsRunning ||
                !Runner.TryGetPlayerObject(Runner.LocalPlayer, out var obj) || !obj || !obj.IsValid ||
                !obj.TryGetComponent(out PlayerInteraction player) || !LockedFor(player)) return;

            if (localPoseApplied || leaf.localRotation == closed) return;
            sharedLeafRotation = leaf.localRotation;
            leaf.localRotation = closed;
            localPoseApplied = true;
            if (restoreLoop == null) restoreLoop = StartCoroutine(RestoreAfterRendering());
        }

        private System.Collections.IEnumerator RestoreAfterRendering()
        {
            var end = new WaitForEndOfFrame();
            do
            {
                yield return end;
                RestoreSharedPose();
            }
            while (ready && Runner && Runner.IsRunning && Runner.TryGetPlayerObject(Runner.LocalPlayer, out var obj)
                && obj && obj.IsValid && obj.TryGetComponent(out PlayerInteraction player) && LockedFor(player));
            restoreLoop = null;
        }

        private void RestoreSharedPose()
        {
            if (!localPoseApplied) return;
            localPoseApplied = false;
            // Do not overwrite a newer door animation sample.
            if (leaf && leaf.localRotation == closed) leaf.localRotation = sharedLeafRotation;
        }

        // The editor can skip WaitForEndOfFrame when Game view is hidden.
        private void Update() => RestoreSharedPose();
        private void FixedUpdate() => RestoreSharedPose();

        private void StopLocalPose()
        {
            if (restoreLoop != null) StopCoroutine(restoreLoop);
            restoreLoop = null;
            RestoreSharedPose();
        }

        private void OnDisable() => StopLocalPose();

        internal string LaundryMessage => UniformWashed ? "세탁 완료! 깨끗한 유니폼을 메이드 침대에 돌려놓자." :
            story.IsComplete("Laundry.Drain") ? "머리카락을 제거했다. 깨끗한 물이 차면 세탁하자." :
            story.IsComplete("Laundry.Tub") ? inspectionText : null;
        internal bool Returned => ready && story.IsComplete("Maid.Return");
        internal string ReturnNotice()
        {
            string result = "세탁한 유니폼 반납 완료";
            foreach (var quest in story.Quests)
            {
                if (quest.steps[quest.steps.Length - 1].eventId == "Maid.Return")
                    result = quest.title + " 완료";
            }
            foreach (var quest in story.Quests)
                if (quest.start == "Maid.Return")
                    return result + "\n새 퀘스트 시작 · " + quest.title;
            return result;
        }

        internal string Memo => memoText;
        internal void DismissPreview() => readingUntil = 0;
        internal string Reading => ready && !Returned && Time.unscaledTime < readingUntil ? memoText : null;

        internal static MaidRoomStory For(NetworkRunner runner)
        {
            var manager = StoryQuestManager.For(runner);
            return manager && manager.TryGetComponent(out MaidRoomStory room) && room.ready ? room : null;
        }

        public override void Spawned()
        {
            story = GetComponent<StoryQuestManager>();
            readingUntil = 0;
            ready = doors && bed && basket && bed != basket;
            if (!ready) { Debug.LogError("메이드 숙소의 문, 침대, 바구니 연결을 확인하세요.", this); return; }
            if (!leaf || !entrance) Debug.LogWarning("숙소 문 또는 진입 구역이 없어 개인 잠금을 생략합니다.", this);
            movableTub = tub ? tub.GetComponentInParent<CarryableItem>() : null;
            Reserve(true);
        }

        private void Reserve(bool value)
        {
            if (bed) bed.ReservedForStory = value;
            if (basket) basket.ReservedForStory = value;
            if (movableTub) movableTub.ReservedForStory = value && !UniformWashed;
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            StopLocalPose();
            if (ready) Reserve(false);
            ready = false;
        }

        public override void Render()
        {
            if (ready && story.IsComplete("Maid.Return")) Reserve(false);
            else if (movableTub && UniformWashed) movableTub.ReservedForStory = false;
        }

        public override void FixedUpdateNetwork()
        {
            if (!ready || !HasStateAuthority || !story.IsComplete("Maid.Enter")) return;
            if (WorkTime > 0 && ((int)Runner.Tick - lastWorkTick > 1 || !UniformHolder))
                WorkTime = 0;
            if (UniformWashed && movableTub) movableTub.ReservedForStory = false;
            if (story.IsComplete("Maid.Return"))
            {
                Reserve(false);
                if (UniformHolder) UniformHolder = null;
                return;
            }
            if (story.IsComplete("Maid.Uniform"))
            {
                var holder = UniformHolder;
                if (holder && (!Runner.TryGetPlayerObject(holder.InputAuthority, out var current) ||
                    current != holder || DeathView.Eliminated(holder))) UniformHolder = null;
                return;
            }
            if (!leaf || !entrance || !entrance.isActiveAndEnabled || !bed || !basket) return;
            foreach (var id in Runner.ActivePlayers)
            {
                if (!Runner.TryGetPlayerObject(id, out var obj) || !obj || !obj.IsValid ||
                    !obj.TryGetComponent(out PlayerInteraction player) || player.MaidDoorTimer.IsRunning ||
                    DeathView.Eliminated(player) || !entrance.Contains(obj.transform.position)) continue;
                player.MaidDoorTimer = TickTimer.CreateFromSeconds(Runner, lockSeconds);
            }
        }

        private bool IsTub(Collider hit) => tub && !UniformWashed && !story.IsComplete("Maid.Return") &&
            hit.transform.IsChildOf(tub);

        // Require a new press for each stage, and uninterrupted host ray hits while holding E.
        public void BeginRefill()
        {
            if (!HasStateAuthority) return;
            WorkTime = 0;
            TubEffect = TickTimer.CreateFromSeconds(Runner, refillDelay);
        }

        internal bool Work(PlayerInteraction player, Collider hit, bool pressed)
        {
            if (!HasStateAuthority || !IsTub(hit)) return false;
            if (player.Object != UniformHolder || player.HeldItem || player.Shelter ||
                !story.IsComplete("Maid.Uniform") || DeathView.Eliminated(player)) return true;
            if (!story.IsComplete("Laundry.Tub"))
            {
                if (pressed && story.TrySignal("Laundry.Tub", player.gameObject))
                    TubEffect = TickTimer.CreateFromSeconds(Runner, inspectDelay);
                return true;
            }
            if (UniformWashed || !TubEffect.ExpiredOrNotRunning(Runner)) return true;
            // [MJS 추가] 머리카락 제거 단계는 A/D 연타 미니게임으로 진행한다.
            if (!story.IsComplete("Laundry.Drain"))
            {
                if (pressed && player.TryGetComponent(out MJS.HairRemovalMinigame hair))
                    hair.Begin();
                return true;
            }

            int tick = (int)Runner.Tick;
            if (pressed)
            {
                WorkTime = 0;
            }
            else if (WorkTime <= 0 || tick - lastWorkTick != 1) return true;
            lastWorkTick = tick;
            WorkTime += Runner.DeltaTime;
            if (WorkTime >= washSeconds)
            {
                WorkTime = 0;
                story.TrySignal("Laundry.Wash", player.gameObject);
            }
            return true;
        }

        internal string Prompt(Collider hit, PlayerInteraction player)
        {
            if (LockedFor(player) && hit.name == doorBone && hit.GetComponentInParent<MansionDoorInteract>() == doors)
                return "문이 잠겼다. 침대와 빨래 바구니를 조사하자.";
            if (story.IsComplete("Maid.Return")) return null;
            if (IsTub(hit))
            {
                if (!UniformHolder) return "세탁용 욕조 · 먼저 유니폼을 가져오자";
                if (UniformHolder != player.Object) return "세탁용 욕조 · 유니폼 소지자가 사용할 수 있다";
                if (!story.IsComplete("Laundry.Tub")) return "[E] 구리 욕조 조사";
                bool wash = story.IsComplete("Laundry.Drain");
                if (!TubEffect.ExpiredOrNotRunning(Runner))
                {
                    string effect = wash ? "깨끗한 물로 바뀌는 중" : "배수구 조사 중";
                    return $"{effect}  {Mathf.CeilToInt(TubEffect.RemainingTime(Runner) ?? 0f)}초";
                }
                if (UniformWashed) return "세탁 완료 · 메이드 침대에 반납하자";
                if (!wash)
                {
                    if (player.TryGetComponent(out MJS.HairRemovalMinigame hair) && hair.IsActive) return "";
                    return "[E] 머리카락 제거 (A/D 연타)";
                }
                int percent = Mathf.Clamp(Mathf.FloorToInt(100 * WorkTime / washSeconds), 0, 100);
                return $"[E 길게] 유니폼 세탁  {percent}%";
            }
            var item = hit.GetComponentInParent<CarryableItem>();
            if (!item || (item != bed && item != basket)) return null;
            if (!story.IsComplete("Maid.Enter")) return "숙소 안으로 들어가자";
            if (item == bed)
            {
                if (!UniformWashed) return "[E] 메모 조사";
                if (!UniformHolder) return "빨래 바구니에서 유니폼을 다시 챙기자";
                return UniformHolder == player.Object ? "[E] 세탁한 유니폼 반납" : "유니폼 소지자가 반납할 수 있다";
            }
            if (!story.IsComplete("Maid.Note")) return "먼저 침대의 메모를 읽자";
            return UniformHolder ? "유니폼을 이미 챙겼다" : "[E] 유니폼 획득";
        }

        internal bool Use(PlayerInteraction player, RaycastHit hit, float range)
        {
            if (!HasStateAuthority || Prompt(hit.collider, player) == null) return false;
            if (hit.collider.name == doorBone) return true;
            if (player.HeldItem) return false;
            if (hit.distance > range || player.Shelter ||
                !story.IsComplete("Maid.Enter") || DeathView.Eliminated(player)) return true;
            var item = hit.collider.GetComponentInParent<CarryableItem>();
            if (item && item == bed && UniformWashed)
            {
                if (UniformHolder == player.Object && story.TrySignal("Maid.Return", player.gameObject))
                {
                    UniformHolder = null;
                    Reserve(false);
                }
                return true;
            }
            if (item && item == bed && (story.IsComplete("Maid.Note") ||
                story.TrySignal("Maid.Note", player.gameObject)))
                RPC_Read(player.Object.InputAuthority);
            if (item && item == basket && !UniformHolder && story.IsComplete("Maid.Note") &&
                (story.IsComplete("Maid.Uniform") || story.TrySignal("Maid.Uniform", player.gameObject)))
            {
                UniformHolder = player.Object;
            }
            return true;
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_Read([RpcTarget] PlayerRef reader)
        {
            readingUntil = Time.unscaledTime + readSeconds;
        }
    }

    internal sealed class MaidRoomHUD
    {
        private TMP_Text label;
        private bool locked;
        private bool carrying;
        private MaidRoomStory observedRoom;
        private bool returned;
        private string laundry;
        private string message;
        private float until;

        internal void Hide()
        {
            if (label) label.transform.parent.gameObject.SetActive(false);
        }

        internal void Refresh(MaidRoomStory room, PlayerInteraction player, TMP_Text sample)
        {
            if (!room) { observedRoom = null; Hide(); locked = carrying = false; laundry = null; until = 0; return; }
            bool held = room.UniformHolder == player.Object;
            bool justAcquired = held && !carrying;
            bool personalLock = room.LockedFor(player);
            if (justAcquired || locked != personalLock)
            {
                locked = personalLock;
                message = justAcquired ? "유니폼을 획득했다" : locked ?
                    "숙소 문이 잠겼다. 침대의 메모를 조사하자." : "숙소 문 잠금이 풀렸다";
                until = Time.unscaledTime + 3;
            }
            string current = held ? room.LaundryMessage : null;
            if (current != null && current != laundry)
            {
                message = current;
                until = Time.unscaledTime + 5;
            }
            laundry = current;
            if (observedRoom == room && room.Returned && !returned)
            {
                message = room.ReturnNotice();
                until = Time.unscaledTime + 5;
            }
            observedRoom = room;
            returned = room.Returned;
            carrying = held;
            string note = laundry == null ? room.Reading : null;
            string text = note != null ? "메이드의 메모    [" + GameKeys.Name(Binding.Inventory) + "] 문서 보관함\n\n" + note : "";
            if (Time.unscaledTime < until) text += (note != null ? "\n\n" : "") + message;
            if (text.Length == 0) { Hide(); return; }
            if (!label)
            {
                var panel = new GameObject("Maid Room", typeof(RectTransform)).GetComponent<RectTransform>();
                panel.SetParent(sample.canvas.transform, false);
                panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(.5f, 1);
                panel.anchoredPosition = new Vector2(0, -48);
                var bg = panel.gameObject.AddComponent<Image>();
                bg.color = new Color(.08f, .065f, .05f, .95f);
                bg.raycastTarget = false;
                label = OperatorDialogue.Label(panel, "Memo", sample, 16, 60, 26, new Color32(250,232,195,255));
                label.richText = false;
            }
            float height = note != null ? 330 : (returned || laundry != null) ? 110 : 60;
            var rect = (RectTransform)label.transform.parent;
            rect.sizeDelta = new Vector2(800, height + 32);
            label.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
            label.rectTransform.anchoredPosition = new Vector2(0, -16 - height / 2);
            label.text = text;
            rect.gameObject.SetActive(true);
        }
    }
}
