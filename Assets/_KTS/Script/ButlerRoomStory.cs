using Fusion;
using UnityEngine;
using UnityEngine.AI;

namespace KTS
{
    [RequireComponent(typeof(StoryQuestManager))]
    public sealed partial class ButlerRoomStory : NetworkBehaviour
    {
        [SerializeField] private CarryableItem desk;
        [SerializeField] private Transform keyDrawer;
        [Tooltip("빈 줄로 페이지를 구분합니다. 각 페이지의 첫 줄은 제목입니다.")]
        [SerializeField, TextArea(6, 20)] private string ledgerText;
        [SerializeField, Min(4)] private float readSeconds = 18;

        [Header("Butler appearance (West Wing Story local coordinates)")]
        [SerializeField] private Bounds quartersAndBathroom = new Bounds(new Vector3(-66.65f, 1.8f, -60.45f), new Vector3(13.3f, 5, 18.1f));
        [SerializeField] private Bounds corridorExit = new Bounds(new Vector3(-66.7f, 1.8f, -50.3f), new Vector3(5, 5, 2));
        [SerializeField] private Bounds laundryExit = new Bounds(new Vector3(-58.9f, 1.8f, -63.5f), new Vector3(2, 5, 5));
        [SerializeField] private Vector3 corridorSpawn = new Vector3(-66.7f, .05f, -47.8f);
        [SerializeField] private Vector3 laundrySpawn = new Vector3(-57.8f, .05f, -63.7f);
        [Tooltip("Fusion에 등록한 집사 AI 프리팹. 비워 두면 등장용 모델만 표시합니다.")]
        [SerializeField] private NetworkObject butlerAiPrefab;
        [SerializeField] private Transform[] patrolPoints;
        [SerializeField] private BoxCollider chaseArea1;

        [SerializeField] private BoxCollider maidExclusion;
        [SerializeField] private BoxCollider maidExclusion2;
        [SerializeField] private BoxCollider patrolBounds;
        [SerializeField] private GameObject appearanceModel;
        [SerializeField] private RuntimeAnimatorController idleController;
        [SerializeField, Min(.01f)] private float appearanceScale = 3.6f;

        [Networked] private int appearanceExit { get; set; }
        [Networked] public NetworkObject SpawnedButler { get; private set; }
        public bool Appeared => ready && story.IsComplete("Butler.Appear");
        private bool insideWithKey;
        private GameObject visual;
        private Vector3 spawnFloor;
        private Quaternion spawnFacing;
        private TickTimer spawnCheck;

        [Networked] public NetworkObject UpstairsKeyHolder { get; private set; }
        private StoryQuestManager story;
        private bool ready;
        // Keep the host aware of a pickup even after Fusion resolves a despawned holder to null.
        private bool trackingHolder;
        public bool LedgerRead => ready && story.IsComplete("Butler.Ledger");
        internal string Ledger => ledgerText;
        internal float Duration => readSeconds;
        internal float ReadUntil { get; private set; }
        internal float NoticeUntil { get; private set; }
        internal string Notice { get; private set; }

        internal static ButlerRoomStory For(NetworkRunner runner)
        {
            var manager = StoryQuestManager.For(runner);
            return manager && manager.TryGetComponent(out ButlerRoomStory room) && room.ready ? room : null;
        }

        public override void Spawned()
        {
            story = GetComponent<StoryQuestManager>();
            ReadUntil = NoticeUntil = 0;
            insideWithKey = false;
            trackingHolder = false;
            keyAssigned = false;
            lastCleaning = 0;
            spawnCheck = default;
            InitVases();
            ready = desk && keyDrawer;
            if (!ready)
            {
                Debug.LogError("집사 책상과 욕실 세면대를 연결하세요.", this);
                return;
            }
            desk.ReservedForStory = !LedgerRead;
            ReserveValuables(!StorageUnlocked);
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            ReleaseVases();
            if (visual) Destroy(visual);
            visual = null;
            if (ready) ReserveValuables(false);
            if (ready && desk) desk.ReservedForStory = false;
            ready = false;
        }

        public override void Render()
        {
            if (valuablesReserved && StorageUnlocked) ReserveValuables(false);
            if (LedgerRead && desk) desk.ReservedForStory = false;
            // Replicated state also presents the stand-in to late joiners.
            if (!ready) return;
            RefreshVase();
            if (appearanceExit == 0 || !appearanceModel) return;
            GetPose(appearanceExit, out var position, out var rotation);
            if (visual)
            {
                visual.transform.SetPositionAndRotation(position, rotation);
                return;
            }
            visual = Instantiate(appearanceModel, position, rotation, transform);
            visual.name = "Butler (visual only)";
            visual.transform.localScale *= appearanceScale;
            var animator = visual.GetComponentInChildren<Animator>(true);
            if (animator && idleController)
            {
                animator.applyRootMotion = false;
                animator.runtimeAnimatorController = idleController;
            }
        }

        public override void FixedUpdateNetwork()
        {
            if (!ready || !HasStateAuthority) return;
            CheckSpawnFloor();
            TickTheft();
            TickVase();
            CheckStorageLoot();
            if (!trackingHolder) return;
            var holder = UpstairsKeyHolder;
            if (!holder || !holder.IsValid || !Runner.TryGetPlayerObject(holder.InputAuthority, out var current) ||
                current != holder || DeathView.Eliminated(holder))
            {
                trackingHolder = false;
                insideWithKey = false;
                UpstairsKeyHolder = null;
                RPC_KeyNotice(PlayerRef.None);
                return;
            }

            if (Appeared || !story.IsComplete("Butler.UpstairsKey")) return;
            Vector3 local = transform.InverseTransformPoint(holder.transform.position);
            if (quartersAndBathroom.Contains(local))
            {
                insideWithKey = true;
                return;
            }
            if (!insideWithKey) return;
            int exit = corridorExit.Contains(local) ? 1 : laundryExit.Contains(local) ? 2 : 0;
            if (exit == 0 || !story.TrySignal("Butler.Appear", holder.gameObject)) return;
            insideWithKey = false;
            SpawnAtExit(exit);
        }

        private void GetPose(int exit, out Vector3 position, out Quaternion rotation)
        {
            // The stand-in uses the same pose for display and the host's rear-angle check.
            var targetVase = ActiveVase;
            if (targetVase && IsCleaning)
            {
                position = targetVase.position + targetVase.forward * 1.2f;
                rotation = Quaternion.LookRotation(-targetVase.forward, Vector3.up);
                return;
            }
            var point = exit == 1 ? corridorSpawn : laundrySpawn;
            position = transform.TransformPoint(point);
            var facing = (exit == 1 ? corridorExit.center : laundryExit.center) - point;
            facing.y = 0;
            rotation = transform.rotation * (facing.sqrMagnitude > .001f ? Quaternion.LookRotation(facing) : Quaternion.identity);
        }

        private void BindRoute(NetworkRunner runner, NetworkObject instance)
        {
            if (!instance.TryGetComponent(out JMG_GhostButlerPatrol patrol)) return;
            patrol.BindWestRoute(patrolPoints, chaseArea1, maidExclusion, maidExclusion2, patrolBounds);

            // Instantiation can attach the enabled agent to the prefab's original floor
            // before Fusion applies the spawn pose. Rebind before patrol.Spawned sets a path.
            var agent = instance.GetComponent<NavMeshAgent>();
            if (!agent) return;
            agent.enabled = false;
            instance.transform.SetPositionAndRotation(spawnFloor, spawnFacing);
            // JMG_GhostButlerPatrol.Spawned enables the agent on State Authority only.
        }

        private void CheckSpawnFloor()
        {
            if (!spawnCheck.IsRunning) return;
            var instance = SpawnedButler;
            if (spawnCheck.Expired(Runner) || !instance || !instance.IsValid)
            {
                spawnCheck = default;
                return;
            }

            var agent = instance.GetComponent<NavMeshAgent>();
            if (!agent || !agent.enabled || !agent.isOnNavMesh) return;
            if (Mathf.Abs(agent.nextPosition.y - spawnFloor.y) < 2f &&
                Mathf.Abs(instance.transform.position.y - spawnFloor.y) < 2f) return;

            // Only recover a wrong-floor jump during startup, never constrain later patrols.
            spawnCheck = default;
            bool resume = agent.hasPath || agent.pathPending;
            Vector3 destination = resume ? agent.destination : default;
            if (!agent.Warp(spawnFloor))
            {
                Debug.LogWarning($"[Butler] NavMesh warp failed at {spawnFloor}", this);
                return;
            }
            instance.transform.rotation = spawnFacing;
            if (instance.TryGetComponent(out NetworkTransform sync))
                sync.Teleport(spawnFloor, spawnFacing);
            if (resume && float.IsFinite(destination.sqrMagnitude)) agent.SetDestination(destination);
        }

        private void SpawnAtExit(int exit)
        {
            if (butlerAiPrefab)
            {
                GetPose(exit, out var position, out var rotation);
                if (butlerAiPrefab.TryGetComponent(out JMG_GhostButlerPatrol _))
                {
                    if (!chaseArea1 || !maidExclusion || !maidExclusion2 || !patrolBounds || patrolPoints == null || patrolPoints.Length == 0 ||
                        System.Array.Exists(patrolPoints, point => !point) ||
                        !NavMesh.SamplePosition(position, out var hit, 1.5f, NavMesh.AllAreas))
                    {
                        Debug.LogWarning("[Butler] Check patrol points, patrol bounds, exclusion areas and spawn NavMesh.", this);
                        appearanceExit = exit;
                        return;
                    }
                    position = hit.position;
                    spawnFloor = position;
                    spawnFacing = rotation;
                }
                var status = Runner.TrySpawn(butlerAiPrefab, out var spawned, position, rotation, null, BindRoute);
                if (spawned)
                {
                    SpawnedButler = spawned;
                    if (spawned.TryGetComponent(out JMG_GhostButlerPatrol _))
                        spawnCheck = TickTimer.CreateFromSeconds(Runner, 1f);
                    return;
                }
                Debug.LogWarning($"집사 AI 생성 실패 ({status}). Fusion 프리팹 등록을 확인하세요.", this);
            }
            appearanceExit = exit;
        }

        private void OnDrawGizmosSelected()
        {
            var previous = Gizmos.matrix;
            var color = Gizmos.color;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireCube(quartersAndBathroom.center, quartersAndBathroom.size);
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireCube(corridorExit.center, corridorExit.size);
            Gizmos.DrawWireCube(laundryExit.center, laundryExit.size);
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(corridorSpawn, .35f);
            Gizmos.DrawWireSphere(laundrySpawn, .35f);
            Gizmos.matrix = previous;
            Gizmos.color = color;
        }

        internal string Prompt(Collider hit)
        {
            if (IsLure(hit))
            {
                if (!Appeared) return "복도 항아리";
                if (StorageUnlocked || StorageKeyHolder) return "이미 물품창고 열쇠를 확보했다";
                return activeSlot != 0 ? "소형 이삿짐을 던져 깨기 · 순서대로 청소" : "소형 이삿짐을 던져 항아리 깨기";
            }
            if (!LedgerRead && desk && hit.transform.IsChildOf(desk.transform))
                return story.IsComplete("Dining.Diary") ? "[E] 집사의 비밀 장부 조사" : "책상 서랍이 잠겨 있다";
            if (!keyDrawer || !hit.transform.IsChildOf(keyDrawer) || !story.IsComplete("Dining.Diary")) return null;
            if (!LedgerRead) return "집사 숙소의 장부부터 조사하자";
            if (UpstairsKeyHolder) return null;
            return "[E] 세면대 서랍에서 2층 열쇠 꺼내기";
        }

        // Called only for the first hit of the host's in-range interaction ray.
        internal bool Use(Collider hit, PlayerInteraction player)
        {
            if (!HasStateAuthority || player.Runner != Runner || player.HeldItem || player.Shelter ||
                DeathView.Eliminated(player) || Prompt(hit) == null) return false;
            if (IsLure(hit)) return true;
            if (!LedgerRead)
            {
                if (desk && hit.transform.IsChildOf(desk.transform) &&
                    story.TrySignal("Butler.Ledger", player.gameObject))
                {
                    desk.ReservedForStory = false;
                    RPC_OpenLedger();
                }
                return true;
            }
            // A replacement holder must not advance the story a second time.
            if (!UpstairsKeyHolder && hit.transform.IsChildOf(keyDrawer) &&
                (story.IsComplete("Butler.UpstairsKey") || story.TrySignal("Butler.UpstairsKey", player.gameObject)))
            {
                UpstairsKeyHolder = player.Object;
                trackingHolder = true;
                insideWithKey = quartersAndBathroom.Contains(transform.InverseTransformPoint(player.transform.position));
                RPC_KeyNotice(player.Object.InputAuthority);
            }
            return true;
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_OpenLedger() => ReadUntil = Time.unscaledTime + readSeconds;

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_KeyNotice(PlayerRef actor)
        {
            Notice = actor == PlayerRef.None ? "2층 열쇠가 욕실 세면대 서랍으로 돌아갔다" :
                actor == Runner.LocalPlayer ? "2층 열쇠를 획득했다" : "팀원이 2층 열쇠를 획득했다";
            NoticeUntil = Time.unscaledTime + 4;
        }
    }
}
