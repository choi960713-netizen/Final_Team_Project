using System;
using System.Collections.Generic;
using Fusion;
using UnityEngine;
using UnityEngine.Events;

namespace KTS
{
    public enum DiningLadyPhase { Inactive, Eating, Watching, Turning, Resumed, FinalEncounter }

    public enum MansionNoiseKind { Sprint, Voice, Drop, Collision, Trap, Rescue, Curse }

    public readonly struct MansionNoise
    {
        public readonly MansionNoiseKind Kind;
        public readonly Vector3 Position;
        public readonly float Strength, Radius;
        public readonly GameObject Actor;

        internal MansionNoise(MansionNoiseKind kind, Vector3 position, float strength, float radius, GameObject actor)
        {
            Kind = kind;
            Position = position;
            Strength = strength;
            Radius = radius;
            Actor = actor;
        }
    }

    // 같은 Runner의 Host에서만 발생한다. AI와 함정은 거리와 종류를 각자 판정한다.
    [Serializable]
    public sealed class MansionNoiseSettings
    {
        [Range(0.001f, 1f)] public float voiceThreshold = 0.08f;
        [Min(0.1f)] public float interval = 0.5f;
        [Min(0)] public float sprintRadius = 9, voiceRadius = 12, dropRadius = 10, collisionRadius = 12;
        public bool debugNoise;
        public UnityEvent<Vector3, float> onNoise = new();
        private readonly Dictionary<NetworkObject, TickTimer> sprintTimers = new(), voiceTimers = new();

        internal void Clear()
        {
            sprintTimers.Clear();
            voiceTimers.Clear();
        }

        internal void Sample(StoryQuestManager owner, NetworkObject player, bool sprint, bool speaking)
        {
            if (sprint) Pulse(owner, player, MansionNoiseKind.Sprint, sprintRadius, sprintTimers);
            if (speaking) Pulse(owner, player, MansionNoiseKind.Voice, voiceRadius, voiceTimers);
        }

        private void Pulse(StoryQuestManager owner, NetworkObject player, MansionNoiseKind kind, float radius,
            Dictionary<NetworkObject, TickTimer> timers)
        {
            if (timers.TryGetValue(player, out var timer) && !timer.ExpiredOrNotRunning(owner.Runner)) return;
            timers[player] = TickTimer.CreateFromSeconds(owner.Runner, Mathf.Max(interval, 0.1f));
            owner.ReportNoise(kind, player.transform.position, 1f, radius, player.gameObject);
        }
    }

    [Serializable]
    public sealed class EastWingStory
    {
        // 배열 순서가 아닌 고정 슬롯 번호로 물건을 구별한다.
        [Serializable]
        public sealed class Targets
        {
            [InspectorName("고급 식탁 의자 1")] public CarryableItem chairA;
            [InspectorName("고급 식탁 의자 2")] public CarryableItem chairB;
            [InspectorName("식기 장식장")] public CarryableItem hutch;
            [InspectorName("귀부인 그림")] public CarryableItem portrait;
            [InspectorName("오래된 장식장")] public CarryableItem cabinet;
            [InspectorName("고급 식기 5개가 든 상자")] public CarryableItem dishes;
            [InspectorName("화려한 촛대 1")] public CarryableItem candleA;
            [InspectorName("화려한 촛대 2")] public CarryableItem candleB;
            [InspectorName("장식 도자기 1")] public CarryableItem urnA;
            [InspectorName("장식 도자기 2")] public CarryableItem urnB;

            internal CarryableItem[] Items() => new[] { chairA, chairB, hutch, portrait, cabinet, dishes, candleA, candleB, urnA, urnB };
        }

        public bool enabled = true;
        public Targets targets = new();
        [Tooltip("빈 슬롯 중 MainScene의 고정 초상화와 장식 도자기만 정확한 경로로 찾습니다.")]
        public bool bindSceneArt = true;
        [Header("1층 동관 판정 범위 (월드 좌표)")]
        public Bounds banquet = Room(-2.5f, 32.5f, 13.8f, 24);
        public Bounds servant = Room(-16.3f, 35, 13.6f, 18);
        public Bounds armor = Room(-32, 33.5f, 17, 10);
        public Bounds kitchen = Room(-52, 33.5f, 22, 10);
        public Bounds longHall = Room(-52, 49, 33, 8);
        public Bounds pantry = Room(-68.5f, 33, 10, 12);
        public Bounds table = Room(-2.5f, 32.2f, 10, 6);
        public Bounds outside = Room(25, 0, 4, 8);
        private static Bounds Room(float x, float z, float width, float depth) =>
            new(new Vector3(x, 1.5f, z), new Vector3(width, 5, depth));

        public const string Dining = "East.Dining", Servant = "East.Servant", Armor = "East.Armor",
            Kitchen = "East.Kitchen", ReturnArmor = "East.ArmorReturn", Hall = "East.LongHall",
            Pantry = "East.Pantry", Exit = "East.PantryExit", Return = "East.DiningReturn",
            Ambush = "East.Ambush", Escape = "East.Escape", DiningDone = "East.DiningCargo",
            ServantDone = "East.ServantCargo", Complete = "East.Complete";
        private static readonly string[] cargo = { "East.ChairA", "East.ChairB", "East.Hutch", "East.Portrait",
            "East.Cabinet", "East.Dishes", "East.CandleA", "East.CandleB", "East.UrnA", "East.UrnB" };
        private static readonly ItemSize[] sizes = { ItemSize.Medium, ItemSize.Medium, ItemSize.Large, ItemSize.Medium,
            ItemSize.Large, ItemSize.Medium, ItemSize.Small, ItemSize.Small, ItemSize.Medium, ItemSize.Medium };

        private static StoryQuestManager.StoryEvent Event(string id, params string[] requires) =>
            new() { id = id, requires = requires };

        public StoryQuestManager.StoryEvent[] signals = {
            Event(Dining), Event(Servant, Dining), Event(Armor, Servant), Event(Kitchen, Armor),
            Event(ReturnArmor, Kitchen), Event(Hall, Kitchen), Event(Pantry, Hall), Event(Exit, Pantry),
            Event(Return, Exit), Event(Ambush, Return), Event(Escape, Ambush),
            Event(DiningDone, cargo[..4]), Event(ServantDone, cargo[4..]), Event(Complete, DiningDone, ServantDone, Escape)
        };

        private static StoryQuestManager.Step Step(string id, string text) => new() { eventId = id, text = text };
        public StoryQuestManager.Quest route = new()
        {
            title = "동관 · 끝나지 않는 만찬", start = Dining,
            steps = new[] {
                Step(Servant, "만찬장에서 연결홀 복도로 이동하세요."),
                Step(Armor, "고개 숙인 하인 · 소음을 줄이고 갑옷 통로로 이동하세요."),
                Step(Kitchen, "연결홀을 지나 주방에 진입하세요."),
                Step(Hall, "주방을 지나 긴 복도로 이동하세요."),
                Step(Pantry, "긴 복도를 지나 식자재실로 들어가세요."),
                Step(Exit, "식자재실에서 나오세요. 고가품 운반은 선택입니다."),
                Step(Return, "만찬장으로 돌아가세요."),
                Step(Ambush, "만찬장 식탁 근처를 확인하세요."),
                Step(Escape, "현관을 통해 저택 밖으로 나가세요.")
            }
        };

        internal void Register(ref StoryQuestManager.StoryEvent[] events, ref StoryQuestManager.Quest[] quests)
        {
            if (!enabled || Array.IndexOf(quests, route) >= 0) return;
            var list = new List<StoryQuestManager.StoryEvent>(events);
            list.AddRange(signals);
            for (int i = 0; i < cargo.Length; i++) list.Add(Event(cargo[i], i < 4 ? Dining : Servant));
            events = list.ToArray();
            quests = new List<StoryQuestManager.Quest>(quests) { route }.ToArray();
        }

        private CarryableItem[] items;
        private readonly Dictionary<NetworkId, Vector3> previous = new();
        private readonly HashSet<NetworkId> live = new();
        private readonly HashSet<NetworkId> returning = new();
        private readonly List<NetworkId> departed = new();
        [Tooltip("만찬장 지정 물건을 처음 반출할 때마다 Host에서 운반자와 누적 개수 전달")]
        public UnityEvent<GameObject, int> onDiningCargo = new();
        [Header("만찬장 귀부인 AI (Host 전용)")]
        [InspectorName("첫 진입 · 식사 시작")] public UnityEvent<GameObject> onStartEating = new();
        [InspectorName("첫 반출 · 눈동자 응시")] public UnityEvent<GameObject> onWatchCarrier = new();
        [InspectorName("두 번째 · 식사 중단 후 고개 돌리기")] public UnityEvent<GameObject> onTurnToCarrier = new();
        [InspectorName("세 번째 · 식사 재개")] public UnityEvent<GameObject> onResumeEating = new();

        // 별도 타이머나 RPC 없이 기존 팀 이벤트 비트로 중간 접속 시에도 현재 단계를 복원한다.
        public DiningLadyPhase LadyPhase(StoryQuestManager story)
        {
            if (!enabled || !story || !story.IsComplete(Dining)) return DiningLadyPhase.Inactive;
            if (story.IsComplete(Return)) return DiningLadyPhase.FinalEncounter;
            return Count(story, true) switch
            {
                0 => DiningLadyPhase.Eating,
                1 => DiningLadyPhase.Watching,
                2 => DiningLadyPhase.Turning,
                _ => DiningLadyPhase.Resumed
            };
        }

        internal void OnHostSignal(StoryQuestManager story, string id, GameObject actor)
        {
            if (!enabled || !story.HasStateAuthority) return;
            if (id == Dining)
            {
                onStartEating?.Invoke(actor);
                return;
            }
            int slot = Array.IndexOf(cargo, id, 0, 4);
            if (slot < 0) return;
            int count = Count(story, true);
            // 네 번째에도 수량은 전달하되 식사 애니메이션을 재시작하지 않는다.
            if (!story.IsComplete(Return))
            {
                switch (count)
                {
                    case 1: onWatchCarrier?.Invoke(actor); break;
                    case 2: onTurnToCarrier?.Invoke(actor); break;
                    case 3: onResumeEating?.Invoke(actor); break;
                }
            }
            onDiningCargo?.Invoke(actor, count);
        }

        internal string RequiredLabel(StoryQuestManager story, CarryableItem item)
        {
            if (!enabled || items == null || !item) return null;
            int slot = Array.IndexOf(items, item);
            if (slot < 0 || story.IsComplete(cargo[slot])) return null;
            return slot < 4 ? "[필수 퀘스트 물품]  만찬장" : "[필수 퀘스트 물품]  연결홀";
        }

        private readonly bool[] pickedInside = new bool[10];

        internal void Bind(StoryQuestManager owner)
        {
            previous.Clear();
            returning.Clear();
            Array.Clear(pickedInside, 0, pickedInside.Length);
            if (!enabled) return;
            if (bindSceneArt)
                foreach (var root in owner.gameObject.scene.GetRootGameObjects())
                {
                    if (root.name != "Mansion_Fixed_Cargo") continue;
                    if (!targets.portrait) targets.portrait = root.transform.Find("1F_BanquetHall/Cargo_RE_Portrait_MourningLady")?.GetComponent<CarryableItem>();
                    if (!targets.urnA) targets.urnA = root.transform.Find("1F_Corridor_MainFoyer/Cargo_RE_Estate_MediciUrn")?.GetComponent<CarryableItem>();
                }

            items = targets.Items();
            var seen = new HashSet<CarryableItem>();
            for (int i = 0; i < items.Length; i++)
            {
                var item = items[i];
                if (!item) continue;
                if (item.gameObject.scene == owner.gameObject.scene && item.Size == sizes[i] && seen.Add(item)) continue;
                Debug.LogWarning($"[East] {cargo[i]} 씬 물건, 크기({sizes[i]}), 중복 연결을 확인하세요.", owner);
                items[i] = null;
            }
        }

        public CarryableItem Target(int slot) =>
            items != null && slot >= 0 && slot < items.Length ? items[slot] : null;

        internal void Tick(StoryQuestManager story)
        {
            if (!enabled || items == null) return;
            live.Clear();
            foreach (var id in story.Runner.ActivePlayers)
            {
                if (!story.Runner.TryGetPlayerObject(id, out var obj) || !obj || !obj.IsValid ||
                    !obj.TryGetComponent(out PlayerInteraction player) || DeathView.Eliminated(player)) continue;
                var actor = obj.gameObject;
                var p = obj.transform.position;
                bool dining = banquet.Contains(p);
                live.Add(obj.Id);
                bool tracked = previous.TryGetValue(obj.Id, out var last);
                previous[obj.Id] = p;
                bool entered = tracked && dining && !banquet.Contains(last);
                if (dining) story.TrySignal(Dining, actor);
                if (servant.Contains(p)) story.TrySignal(Servant, actor);
                bool corridor = armor.Contains(p);
                if (corridor) story.TrySignal(Armor, actor);
                if (tracked && corridor && !armor.Contains(last) && last.x < armor.min.x) story.TrySignal(ReturnArmor, actor);
                if (kitchen.Contains(p)) story.TrySignal(Kitchen, actor);
                if (longHall.Contains(p)) story.TrySignal(Hall, actor);
                bool storage = pantry.Contains(p);
                if (storage) story.TrySignal(Pantry, actor);
                if (tracked && !storage && pantry.Contains(last) && story.IsComplete(Pantry))
                {
                    story.TrySignal(Exit, actor);
                    returning.Add(obj.Id);
                }
                // 이미 만찬장에 남은 팀원이 먼저 습격을 소비하지 않도록 한다.
                bool returningPlayer = returning.Count == 0 || returning.Contains(obj.Id);
                if (entered && returningPlayer) story.TrySignal(Return, actor);
                if (dining && returningPlayer && (story.WaitForTable ? table.Contains(p) : entered))
                    story.TrySignal(Ambush, actor);
                if (tracked && outside.Contains(p) && last.x < outside.min.x) story.TrySignal(Escape, actor);
            }

            // 사망이나 연결 종료를 식자재실 퇴실로 처리하지 않는다.
            departed.Clear();
            foreach (var id in previous.Keys)
                if (!live.Contains(id)) departed.Add(id);
            foreach (var id in departed)
            {
                previous.Remove(id);
                returning.Remove(id);
            }

            for (int i = 0; i < items.Length; i++)
            {
                var item = items[i];
                if (!item || !item.Object || !item.Object.IsValid || item.Runner != story.Runner ||
                    !story.CanSignal(cargo[i])) continue;
                if (!item.IsCarried || !item.Carrier || !item.Carrier.IsValid)
                {
                    pickedInside[i] = false;
                    continue;
                }
                var region = i < 4 ? banquet : servant;
                var point = item.transform.position;
                // 높은 벽에 걸린 그림을 내리거나 점프하는 것만으로 반출되지 않도록 수평 경계를 검사한다.
                point.y = region.center.y;
                var carrierPoint = item.Carrier.transform.position;
                carrierPoint.y = region.center.y;
                if (region.Contains(point)) pickedInside[i] = true;
                else if (pickedInside[i] && !item.IsPickingUp && !item.IsRhythmActive &&
                    !region.Contains(carrierPoint))
                {
                    story.TrySignal(cargo[i], item.Carrier.gameObject);
                }
            }
            story.TrySignal(DiningDone);
            story.TrySignal(ServantDone);
            story.TrySignal(Complete);
        }

        public int Count(StoryQuestManager story, bool dining)
        {
            int count = 0;
            for (int i = dining ? 0 : 4; i < (dining ? 4 : 10); i++)
                if (story.IsComplete(cargo[i])) count++;
            return count;
        }

        internal string CargoLine(StoryQuestManager story, bool dining)
        {
            int missing = 0;
            for (int i = dining ? 0 : 4; i < (dining ? 4 : 10); i++)
                if (!items[i] && !story.IsComplete(cargo[i])) missing++;
            string label = dining ? "만찬장" : "연결홀";
            return $"{label} 반출  {Count(story, dining)}/{(dining ? 4 : 6)}" +
                (missing > 0 ? $"  (미연결 {missing})" : "");
        }

        internal void Draw()
        {
            if (!enabled) return;
            var old = Gizmos.color;
            Gizmos.color = Color.cyan;
            foreach (var b in new[] { banquet, servant, armor, kitchen, longHall, pantry, table, outside })
                Gizmos.DrawWireCube(b.center, b.size);
            Gizmos.color = old;
        }
    }
}
