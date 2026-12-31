using System;
using System.Collections.Generic;
using Fusion;
using UnityEngine;
using UnityEngine.Events;

namespace KTS
{
    [DisallowMultipleComponent, RequireComponent(typeof(NetworkObject))]
    public sealed partial class StoryQuestManager : NetworkBehaviour
    {
        [Serializable]
        public sealed class StoryEvent
        {
            [InspectorName("이벤트 ID")] public string id;
            [InspectorName("선행 이벤트 (모두 필요)")] public string[] requires = Array.Empty<string>();
            [InspectorName("반복 허용"), Tooltip("반복 시에도 퀘스트 진행은 최초 한 번만 기록됩니다.")]
            public bool repeat;
            [InspectorName("반복 대기 시간 (초)"), Min(0)] public float cooldown = 1;
            [InspectorName("Host 판정 (실행한 플레이어)")] public UnityEvent<GameObject> onHost = new();
            [InspectorName("전체 일회성 연출")] public UnityEvent onEveryone = new();
            [InspectorName("실행자 개인 연출")] public UnityEvent onActor = new();
            [InspectorName("지속 상태 적용 (완료 여부)"), Tooltip("초기화 및 중간 접속 시에도 호출합니다. 보상이나 일회성 효과를 연결하지 마세요.")]
            public UnityEvent<bool> onState = new();
        }

        [Serializable]
        public sealed class Step
        {
            [InspectorName("완료 이벤트 ID")] public string eventId;
            [InspectorName("목표 안내")] public string text;
        }

        [Serializable]
        public sealed class Quest
        {
            [InspectorName("제목")] public string title;
            [InspectorName("선택 퀘스트")] public bool optional;
            [InspectorName("시작 이벤트 ID")] public string start;
            [InspectorName("진행 순서")] public Step[] steps = Array.Empty<Step>();
        }

        [Header("공통 이벤트 (최대 64개)")]
        [SerializeField] private StoryEvent[] events = Array.Empty<StoryEvent>();
        [Header("팀 스토리")]
        [SerializeField] private Quest[] quests = Array.Empty<Quest>();
        [SerializeField] private bool debugEvents;

        [Header("동관 진행 및 소음")]
        [SerializeField] private EastWingStory east = new();
        [SerializeField] private MansionNoiseSettings noise = new();
        [SerializeField] private ServantAlert servantAlert = new();
        [SerializeField] private KitchenEncounter kitchen = new();
        public KitchenEncounter Kitchen => kitchen;
        public bool KitchenActive => east.enabled && IsComplete(EastWingStory.Kitchen) && !IsComplete(EastWingStory.Complete);
        [Networked] public int ChefLevel { get; private set; }
        internal void SetChefLevel(int level)
        {
            if (HasStateAuthority) ChefLevel = level;
        }

        // AI의 자체 시야 판정 또는 함정의 Host 이벤트에서 호출한다.
        public void ReportChefSight(GameObject player) => kitchen.Spotted(this, player);
        public void ReportKitchenTrap(Transform source) => kitchen.Trap(this, source, null);
        public void ReportKitchenTrapBy(Transform source, GameObject player) => kitchen.Trap(this, source, player);

        public ServantAlert Servant => servantAlert;
        public bool ServantActive => east.enabled && IsComplete(EastWingStory.Servant) && !IsComplete(EastWingStory.Complete);
        [Networked] public int ServantAlertLevel { get; private set; }
        internal void SetServantLevel(int level)
        {
            if (HasStateAuthority) ServantAlertLevel = level;
        }

        public EastWingStory East => east;
        public MansionNoiseSettings Noise => noise;
        public event Action<MansionNoise> HostNoise;

        // 함정의 UnityEvent에서 소음원 Transform을 직접 지정할 때 사용한다.
        public void ReportTrapNoise(Transform source)
        {
            if (source && source.gameObject.scene == gameObject.scene)
                ReportNoise(MansionNoiseKind.Trap, source.position, 1f, noise.collisionRadius);
        }

        public void ReportNoise(MansionNoiseKind kind, Vector3 position, float strength, float radius, GameObject actor = null)
        {
            if (!IsReady || !HasStateAuthority || !(radius > 0) || !(strength > 0) ||
                !float.IsFinite(radius) || !float.IsFinite(strength) || !float.IsFinite(position.sqrMagnitude)) return;
            if (noise.debugNoise) print($"[Noise] {kind} {position} / {strength:F2} / {radius:F1}m");
            var sound = new MansionNoise(kind, position, strength, radius, actor);
            servantAlert.Hear(this, sound);
            kitchen.Hear(this, sound);
            HostNoise?.Invoke(sound);
            noise.onNoise?.Invoke(position, radius);
        }

        private void OnDrawGizmosSelected() => east?.Draw();

        [Networked] private ulong Completed { get; set; }
        private readonly Dictionary<string, int> ids = new(StringComparer.Ordinal);
        private readonly ulong[] dependencies = new ulong[64];
        private readonly TickTimer[] timers = new TickTimer[64];
        private ulong rendered, invoking;
        private bool ready;
        private static readonly List<StoryQuestManager> instances = new();

        public event Action<string, GameObject> HostEvent;
        public event Action<string, PlayerRef> Presentation;
        public bool IsReady => ready && Object && Object.IsValid;
        internal ulong Version => Completed;
        internal IReadOnlyList<Quest> Quests => quests;

        public static StoryQuestManager For(NetworkRunner runner)
        {
            foreach (var m in instances)
                if (m && m.IsReady && m.Runner == runner) return m;
            return null;
        }

        public bool HasEvent(string id) => IsReady && id != null && ids.ContainsKey(id);
        public bool IsComplete(string id) => HasEvent(id) && (Completed & (1UL << ids[id])) != 0;

        public bool CanSignal(string id)
        {
            if (!HasEvent(id)) return false;
            int i = ids[id];
            return (dependencies[i] & Completed) == dependencies[i] &&
                (events[i].repeat || (Completed & (1UL << i)) == 0);
        }

        // 인스펙터 UnityEvent의 정적 문자열 인수용. 클라이언트에는 임의 진행 RPC를 제공하지 않는다.
        public void Signal(string id) => TrySignal(id);

        public bool TrySignal(string id, GameObject actor = null)
        {
            if (!CanSignal(id) || !HasStateAuthority) return false;
            if (id == EastWingStory.Ambush && !actor) return false;
            PlayerRef who = PlayerRef.None;
            if (actor)
            {
                if (!actor.TryGetComponent(out PlayerInteraction player) || !player.Object ||
                    !player.Object.IsValid || player.Runner != Runner || DeathView.Eliminated(player)) return false;
                who = player.Object.InputAuthority;
            }

            int i = ids[id];
            ulong bit = 1UL << i;
            if ((invoking & bit) != 0 || !timers[i].ExpiredOrNotRunning(Runner)) return false;
            var entry = events[i];
            invoking |= bit;
            try
            {
                Completed |= bit;
                if (entry.repeat)
                    timers[i] = TickTimer.CreateFromSeconds(Runner, Mathf.Max(Runner.DeltaTime, entry.cooldown));
                if (debugEvents) print($"[Story] {id} / {who}");
                RPC_Present(i, who);
                entry.onHost?.Invoke(actor);
                if (id == EastWingStory.Servant) servantAlert.Activate(this);
                if (id == EastWingStory.Kitchen) kitchen.Start(this);
                if (id == EastWingStory.Ambush) StartLady(actor);
                if (id == EastWingStory.Escape)
                {
                    LadyTargetId = default;
                    diningLady.onEscape?.Invoke();
                }
                east.OnHostSignal(this, id, actor);
                HostEvent?.Invoke(id, actor);
                return true;
            }
            finally { invoking &= ~bit; }
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_Present(int i, PlayerRef actor)
        {
            if (!ready || i < 0 || i >= events.Length) return;
            var entry = events[i];
            entry.onEveryone?.Invoke();
            if (actor != PlayerRef.None && Runner.LocalPlayer == actor) entry.onActor?.Invoke();
            Presentation?.Invoke(entry.id, actor);
        }

        private StoryEventTrigger[] areas;

        public override void FixedUpdateNetwork()
        {
            if (!ready || !HasStateAuthority) return;
            if (east.enabled && !pantrySpawned) SpawnPantry();
            TickFloor();
            east.Tick(this);
            servantAlert.Tick(this);
            kitchen.Tick(this);
            TickMaid();
            TickLady();
            foreach (var area in areas)
                if (area && area.IsArea) area.CheckArea(this);
        }

        public override void Spawned()
        {
            ready = false;
            pantrySpawned = false;
            instances.RemoveAll(x => !x || x == this);
            if (For(Runner)) { Debug.LogError("[Story] Runner에 관리자가 이미 있습니다.", this); return; }
            Array.Clear(timers, 0, timers.Length);
            noise.Clear();
            servantAlert.Reset();
            kitchen.Reset();
            illuminatedTicks.Clear();
            var westEvents = events;
            var westQuests = quests;
            east.Register(ref events, ref quests);
            ready = Configure();
            if (!ready && east.enabled)
            {
                // 잘못된 동관 설정 때문에 서관까지 정지하지 않게 한다.
                events = westEvents;
                quests = westQuests;
                east.enabled = false;
                ready = Configure();
            }
            if (!ready) return;
            areas = FindObjectsByType<StoryEventTrigger>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            east.Bind(this);
            instances.Add(this);
            rendered = Completed;
            for (int i = 0; i < events.Length; i++)
                events[i].onState?.Invoke((rendered & (1UL << i)) != 0);
        }

        public override void Render()
        {
            if (!ready) return;
            RenderFloor();
            servantAlert.Render(ServantActive ? ServantAlertLevel : -1);
            kitchen.Render(KitchenActive ? ChefLevel : KitchenEncounter.Off);
            RenderMaid(MaidVictim);
            RenderLady();
            if (rendered == Completed) return;
            ulong changed = rendered ^ Completed;
            rendered = Completed;
            for (int i = 0; i < events.Length; i++)
                if ((changed & (1UL << i)) != 0)
                    events[i].onState?.Invoke((rendered & (1UL << i)) != 0);
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            ClearFloor();
            ClearLady();
            RenderMaid(null);
            ready = false;
            instances.Remove(this);
        }

        private bool Error(string message)
        {
            Debug.LogError("[Story] " + message, this);
            return false;
        }

#if UNITY_EDITOR
        [Header("Play Mode 테스트 (Host 전용)")]
        [SerializeField, InspectorName("테스트 이벤트 ID")] private string testEvent = "Maid.Enter";

        [ContextMenu("주방 테스트 · 식기 소음 1회 (Host)")]
        private void TestKitchenTrap() => TestChef(false);

        [ContextMenu("주방 테스트 · 주방장에게 발각 (Host)")]
        private void TestChefSight() => TestChef(true);

        private void TestChef(bool sight)
        {
            if (!Application.isPlaying || !IsReady || !HasStateAuthority || !KitchenActive ||
                !Runner.TryGetPlayerObject(Runner.LocalPlayer, out var local) || !local ||
                !east.kitchen.Contains(local.transform.position) || DeathView.Eliminated(local))
            {
                Debug.LogWarning("[Kitchen] Host가 동관 연결홀을 거쳐 주방에 들어간 후 실행하세요.", this);
                return;
            }
            if (sight) ReportChefSight(local.gameObject);
            else ReportKitchenTrapBy(local.transform, local.gameObject);
            print($"[Kitchen] 주방장 {ChefLevel}단계");
        }

        [ContextMenu("하인 테스트 · 연결홀 달리기 소음 1회 (Host)")]
        private void TestServantNoise()
        {
            if (!Application.isPlaying || !IsReady || !HasStateAuthority || !ServantActive ||
                !Runner.TryGetPlayerObject(Runner.LocalPlayer, out var local) || !local ||
                !east.servant.Contains(local.transform.position) || DeathView.Eliminated(local))
            {
                Debug.LogWarning("[Servant] Host가 살아 있는 상태로 만찬장을 거쳐 연결홀 복도에 들어가세요.", this);
                return;
            }
            ReportNoise(MansionNoiseKind.Sprint, local.transform.position, 1, noise.sprintRadius, local.gameObject);
            print($"[Servant] 현재 단계 {ServantAlertLevel} / 감지되지 않으면 거리와 높이를 확인하세요.");
        }

        [ContextMenu("테스트 이벤트 실행 (Host)")]
        private void TestEvent()
        {
            if (!Application.isPlaying || !IsReady || !HasStateAuthority)
            {
                Debug.LogWarning("[Story] Play Mode의 Host에서 실행하세요.", this);
                return;
            }
            Runner.TryGetPlayerObject(Runner.LocalPlayer, out var local);
            if (TrySignal(testEvent, local ? local.gameObject : null)) print($"[Story] 테스트 성공 {testEvent}");
            else Debug.LogWarning($"[Story] {testEvent} 거절. ID, 선행 조건, 중복, 대기 시간, 생존 상태를 확인하세요.", this);
        }
#endif

        [ContextMenu("스토리 설정 검사")]
        private void ValidateSettings()
        {
            if (Application.isPlaying) return;
            var originalEvents = events;
            var originalQuests = quests;
            try
            {
                east.Register(ref events, ref quests);
                if (Configure()) print($"[Story] 이벤트 {events.Length}개, 퀘스트 {quests.Length}개 확인 완료");
            }
            finally { events = originalEvents; quests = originalQuests; }
        }

        // 명시한 선행 조건에 퀘스트 단계 순서를 합쳐 공통 이벤트 진입 조건을 만든다.
        private bool Configure()
        {
            ids.Clear();
            Array.Clear(dependencies, 0, dependencies.Length);
            if (events.Length > 64) return Error("이벤트는 최대 64개입니다.");
            for (int i = 0; i < events.Length; i++)
            {
                string id = events[i]?.id;
                if (string.IsNullOrWhiteSpace(id) || !ids.TryAdd(id, i))
                    return Error($"이벤트 {i}의 ID가 비었거나 중복됩니다. {id}");
            }
            for (int i = 0; i < events.Length; i++)
                foreach (var dependency in events[i].requires ?? Array.Empty<string>())
                {
                    if (dependency == null || !ids.TryGetValue(dependency, out int index))
                        return Error($"{events[i].id}의 선행 ID 확인 필요. {dependency}");
                    dependencies[i] |= 1UL << index;
                }

            foreach (var q in quests)
            {
                if (q == null || q.start == null || !ids.TryGetValue(q.start, out int previous) ||
                    q.steps == null || q.steps.Length == 0) return Error($"시작 ID 또는 단계 누락. {q?.title}");
                foreach (var step in q.steps)
                {
                    if (step?.eventId == null || !ids.TryGetValue(step.eventId, out int index))
                        return Error($"{q.title}의 단계 ID 확인 필요. {step?.eventId}");
                    dependencies[index] |= 1UL << previous;
                    previous = index;
                }
            }

            for (int k = 0; k < events.Length; k++)
                for (int i = 0; i < events.Length; i++)
                    if ((dependencies[i] & (1UL << k)) != 0) dependencies[i] |= dependencies[k];
            for (int i = 0; i < events.Length; i++)
                if ((dependencies[i] & (1UL << i)) != 0) return Error($"순환 조건 발견. {events[i].id}");
            return true;
        }
    }
}
