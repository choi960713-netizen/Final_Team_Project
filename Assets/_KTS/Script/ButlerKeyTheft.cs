using Fusion;
using UnityEngine;
using UnityEngine.Events;

namespace KTS
{
    // Optional contract for the patrol script on the network butler prefab.
    public interface IButlerVaseListener
    {
        void InvestigateVase(ButlerRoomStory quest, Vector3 position, int incident);
    }

    public sealed partial class ButlerRoomStory
    {
        [Header("Fixed lure vase")]
        [SerializeField] private Transform lureVase;
        [SerializeField] private GameObject shatteredVase;
        [SerializeField, Min(1)] private float vaseRetryDelay = 5;
        [SerializeField, Min(3)] private float aiArrivalTimeout = 25;
        [SerializeField, Min(.1f)] private float standInDelay = 2;
        [SerializeField, Min(3)] private float standInCleaning = 12;
        [SerializeField] private MJS.VaseBreakable vaseEffects;

        [System.Serializable]
        private struct Lure
        {
            public Transform vase;
            public MJS.VaseBreakable effects;
        }

        [SerializeField] private Lure[] additionalVases = System.Array.Empty<Lure>();
        [Networked] private int brokenMask { get; set; }
        [Networked] private int clearedMask { get; set; }
        [Networked] private int activeSlot { get; set; } // One-based, zero when idle.
        private int brokenIncident, lastExpiredIncident;
        private TickTimer vaseTimer;
        private TickTimer nextInvestigation;
        private readonly System.Collections.Generic.Queue<int> pendingVases = new();
        private GameObject[] shards;
        private TickTimer[] restoreTimers;
        private int VaseCount => Mathf.Min(32, 1 + additionalVases.Length);
        private Transform VaseAt(int index) => index == 0 ? lureVase : additionalVases[index - 1].vase;
        private Transform ActiveVase => activeSlot > 0 && activeSlot <= VaseCount ? VaseAt(activeSlot - 1) : null;

        private void InitVases()
        {
            pendingVases.Clear();
            brokenIncident = lastExpiredIncident = 0;
            vaseTimer = nextInvestigation = default;
            shards = new GameObject[VaseCount];
            restoreTimers = new TickTimer[VaseCount];
        }

        private void ReleaseVases()
        {
            pendingVases.Clear();
            if (shards == null) return;
            for (int i = 0; i < shards.Length; i++)
            {
                if (shards[i]) Destroy(shards[i]);
                if (VaseAt(i)) VaseAt(i).gameObject.SetActive(true);
            }
            shards = null;
        }

        private int FindVase(Collider hit)
        {
            if (!hit) return -1;
            for (int i = 0; i < VaseCount; i++)
            {
                var vase = VaseAt(i);
                if (vase && hit.transform.IsChildOf(vase)) return i;
            }
            return -1;
        }

        internal bool IsLure(Collider hit) => FindVase(hit) >= 0;
        internal bool LureReady => ready && Appeared && !StorageUnlocked && !StorageKeyHolder &&
            story.CanSignal("Vase.Broken");

        internal void CheckLureAtRelease(CarryableItem item, BoxCollider box)
        {
            if (!HasStateAuthority || !LureReady || !box) return;
            for (int i = 0; i < VaseCount; i++)
            {
                Transform target = VaseAt(i);
                if (!target || !target.gameObject.activeInHierarchy ||
                    !target.TryGetComponent(out BoxCollider vase) || !vase.enabled) continue;
                if (Physics.ComputePenetration(box, box.transform.position, box.transform.rotation,
                    vase, vase.transform.position, vase.transform.rotation, out _, out _) &&
                    TryBreakLureFromThrow(item, vase)) return;
            }
        }

        internal bool TryBreakLureFromThrow(CarryableItem item, Collider hit)
        {
            if (!HasStateAuthority || !item || !item.HasStateAuthority || item.Runner != Runner ||
                item.Size != ItemSize.Small || !LureReady) return false;
            int index = FindVase(hit);
            if (index < 0 || (brokenMask & (1 << index)) != 0 || !hit.gameObject.activeInHierarchy) return false;
            brokenMask |= 1 << index;
            pendingVases.Enqueue(index);
            RefreshVase();
            RPC_LureNotice(false);
            DispatchNextVase();
            return true;
        }

        // Host only. Do not overwrite the AI's current target or the running theft timer.
        private void DispatchNextVase()
        {
            if (activeSlot != 0 || pendingVases.Count == 0 || IsCleaning || keyAssigned ||
                !nextInvestigation.ExpiredOrNotRunning(Runner)) return;
            int index = pendingVases.Peek();
            int previous = VaseIncident;
            ReportVaseBroken(VaseAt(index).position);
            if (VaseIncident == previous) return; // Retry after the story event cooldown.
            activeSlot = pendingVases.Dequeue() + 1;
            brokenIncident = VaseIncident;
            vaseTimer = TickTimer.CreateFromSeconds(Runner, appearanceExit != 0 ? standInDelay : aiArrivalTimeout);
        }

        private void ClearVase(int index)
        {
            clearedMask |= 1 << index;
            restoreTimers[index] = TickTimer.CreateFromSeconds(Runner, vaseRetryDelay);
        }

        private void TickVase()
        {
            if (brokenMask == 0) return;
            if (keyAssigned || StorageUnlocked)
            {
                while (pendingVases.Count > 0) ClearVase(pendingVases.Dequeue());
            }
            else
            {
                for (int i = 0; i < VaseCount; i++)
                {
                    if ((clearedMask & (1 << i)) == 0 || !restoreTimers[i].Expired(Runner)) continue;
                    clearedMask &= ~(1 << i);
                    brokenMask &= ~(1 << i);
                }
            }
            if (activeSlot != 0 && !IsCleaning)
            {
                bool finished = lastCleaning == brokenIncident;
                if (!finished && !keyAssigned && !StorageUnlocked)
                {
                    if (!vaseTimer.Expired(Runner)) { RefreshVase(); return; }
                    if (appearanceExit != 0 && StartWindow(brokenIncident, standInCleaning))
                    {
                        RPC_LureNotice(true);
                        return;
                    }
                }
                lastExpiredIncident = brokenIncident;
                ClearVase(activeSlot - 1);
                activeSlot = 0;
                brokenIncident = 0;
                // Allow the patrol to exit its cleaning state before receiving the next incident.
                nextInvestigation = TickTimer.CreateFromSeconds(Runner, 1f);
            }
            RefreshVase();
            if (!StorageUnlocked) DispatchNextVase();
        }

        private void RefreshVase()
        {
            if (shards == null) return;
            for (int i = 0; i < VaseCount; i++)
            {
                Transform vase = VaseAt(i);
                if (!vase) continue;
                bool intact = (brokenMask & (1 << i)) == 0;
                bool debris = !intact && (clearedMask & (1 << i)) == 0 && !StorageUnlocked;
                var fx = i == 0 ? vaseEffects : additionalVases[i - 1].effects;
                if (HasStateAuthority && fx && fx.Object && fx.Object.IsValid)
                {
                    if (intact && fx.Shattered) fx.Restore();
                    if (!intact && !fx.Shattered) fx.Break();
                    if (!intact && !debris && !fx.Cleaned) fx.CleanShards();
                }
                if (vase.gameObject.activeSelf != intact) vase.gameObject.SetActive(intact);
                if (debris && !shards[i] && shatteredVase)
                {
                    shards[i] = Instantiate(shatteredVase, vase.position, vase.rotation, vase.parent);
                    shards[i].transform.localScale = vase.localScale;
                }
                if (shards[i] && shards[i].activeSelf != debris) shards[i].SetActive(debris);
            }
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_LureNotice(NetworkBool cleaning)
        {
            Notice = cleaning ? "집사가 청소를 시작했다. 뒤에서 열쇠를 훔치자." : "항아리가 깨졌다. 집사가 오기 전에 비켜서자.";
            NoticeUntil = Time.unscaledTime + 2;
        }

        [Header("Storage key theft")]
        [SerializeField, Min(.2f)] private float stealSeconds = 2f;
        [SerializeField, Range(.5f, 3f)] private float stealRange = 1.6f;
        [SerializeField, Range(10, 85)] private float rearHalfAngle = 55;
        [SerializeField, Min(.1f)] private float aimHeight = 1.05f;
        [SerializeField, Min(.1f)] private float aimRadius = .55f;
        [SerializeField, Min(.5f)] private float cleaningRadius = 2.5f;
        [SerializeField] private UnityEvent<Vector3> onVaseBrokenHost = new();

        [Networked] public NetworkObject StorageKeyHolder { get; private set; }
        [Networked] public int VaseIncident { get; private set; }
        [Networked] public Vector3 VasePosition { get; private set; }
        [Networked] private TickTimer cleaningTimer { get; set; }
        [Networked] private NetworkObject thief { get; set; }
        [Networked] private float heldSeconds { get; set; }
        private int lastHoldTick;
        private bool keyAssigned;
        private int lastCleaning;

        public bool IsCleaning => ready && !cleaningTimer.ExpiredOrNotRunning(Runner);
        public bool HasStorageKey(NetworkObject player) => ready && player && StorageKeyHolder == player;

        // Called by the trap authority at the actual break point, before despawning the vase.
        public void ReportVaseBroken(Vector3 point)
        {
            if (!ready || !HasStateAuthority || !Appeared || activeSlot != 0 || IsCleaning || keyAssigned ||
                story.IsComplete("Storage.Open") || !float.IsFinite(point.sqrMagnitude)) return;
            if (!story.TrySignal("Vase.Broken")) return;
            VasePosition = point;
            int id = ++VaseIncident;
            if (SpawnedButler)
            {
                foreach (var component in SpawnedButler.GetComponentsInChildren<MonoBehaviour>())
                {
                    if (component is not IButlerVaseListener listener) continue;
                    listener.InvestigateVase(this, point, id);
                    break;
                }
            }
            onVaseBrokenHost.Invoke(point);
        }

        // The patrol confirms arrival. A stale coroutine cannot reopen a previous window.
        public bool BeginCleaning(NetworkObject ai, int incident, float duration)
        {
            if (!ready || !HasStateAuthority || !ai || ai != SpawnedButler || !ai.HasStateAuthority ||
                Vector3.Distance(ai.transform.position, VasePosition) > cleaningRadius) return false;
            return StartWindow(incident, duration);
        }

        private bool StartWindow(int incident, float duration)
        {
            if (incident <= 0 || incident != VaseIncident || incident == lastExpiredIncident || incident == lastCleaning || IsCleaning ||
                keyAssigned || !float.IsFinite(duration) || duration <= 0 ||
                !story.TrySignal("Butler.Cleaning")) return false;
            lastCleaning = incident;
            ResetHold();
            cleaningTimer = TickTimer.CreateFromSeconds(Runner, duration);
            return true;
        }

        public void EndCleaning(int incident)
        {
            if (!ready || !HasStateAuthority || incident != lastCleaning) return;
            cleaningTimer = default;
            ResetHold();
        }

        private void ResetHold()
        {
            thief = null;
            heldSeconds = 0;
        }

        private void TickTheft()
        {
            if (keyAssigned)
            {
                var owner = StorageKeyHolder;
                if (!owner || !owner.IsValid || !Runner.TryGetPlayerObject(owner.InputAuthority, out var current) ||
                    current != owner || DeathView.Eliminated(owner))
                {
                    StorageKeyHolder = null;
                    keyAssigned = false;
                    if (!story.IsComplete("Storage.Open")) RPC_TheftNotice(PlayerRef.None);
                }
            }
            if (cleaningTimer.IsRunning && (!IsCleaning ||
                (appearanceExit == 0 && (!SpawnedButler ||
                Vector3.Distance(SpawnedButler.transform.position, VasePosition) > cleaningRadius))))
                EndCleaning(lastCleaning);
            if (heldSeconds > 0 && (!thief || DeathView.Eliminated(thief) || (int)Runner.Tick - lastHoldTick > 1))
                ResetHold();
        }

        // The approach starts outside stealing range. Share only the horizontal angle.
        internal bool InRearCone(Vector3 delta, Vector3 forward)
        {
            delta.y = forward.y = 0f;
            return Vector3.Dot(delta.normalized, -forward.normalized) >= Mathf.Cos(rearHalfAngle * Mathf.Deg2Rad);
        }

        // Host input and local HUD use the same geometry, including a colliderless visual stand-in.
        internal bool CanReachKey(PlayerInteraction player, Ray ray, int mask)
        {
            if (!IsCleaning || StorageKeyHolder || player.HeldItem || player.ActionActive || player.Shelter ||
                DeathView.Eliminated(player) || story.IsComplete("Storage.Open")) return false;
            Vector3 position, forward;
            var ai = SpawnedButler;
            if (ai)
            {
                position = ai.transform.position;
                forward = ai.transform.forward;
                if (Vector3.Distance(position, VasePosition) > cleaningRadius) return false;
            }
            else if (appearanceExit != 0)
            {
                GetPose(appearanceExit, out position, out var rotation);
                forward = rotation * Vector3.forward;
            }
            else return false;

            Vector3 delta = player.transform.position - position;
            if (delta.sqrMagnitude > stealRange * stealRange) return false;
            if (!InRearCone(delta, forward)) return false;
            Vector3 target = position + Vector3.up * aimHeight;
            Vector3 sight = target - ray.origin;
            float along = Vector3.Dot(ray.direction, sight);
            if (along <= 0 || (ray.GetPoint(along) - target).sqrMagnitude > aimRadius * aimRadius) return false;
            var physics = gameObject.scene.GetPhysicsScene();
            bool Clear(Vector3 dir, float distance) =>
                !physics.Raycast(ray.origin, dir, out var hit, distance, mask, QueryTriggerInteraction.Ignore) ||
                (ai && hit.transform.IsChildOf(ai.transform));
            return Clear(sight.normalized, sight.magnitude) && Clear(ray.direction, along);
        }

        internal float Progress(PlayerInteraction player) =>
            thief == player.Object ? Mathf.Clamp01(heldSeconds / stealSeconds) : 0;
        internal bool Busy(PlayerInteraction player) => thief && thief != player.Object;

        internal bool TrySteal(PlayerInteraction player, Ray ray, int mask, bool pressed)
        {
            if (!HasStateAuthority || player.Runner != Runner || !CanReachKey(player, ray, mask)) return false;
            if (Busy(player)) return true;
            int tick = (int)Runner.Tick;
            if (pressed)
            {
                thief = player.Object;
                heldSeconds = 0;
            }
            else if (thief != player.Object || tick - lastHoldTick != 1) return true;
            lastHoldTick = tick;
            heldSeconds += Runner.DeltaTime;
            if (heldSeconds < stealSeconds) return true;

            StorageKeyHolder = player.Object;
            keyAssigned = true;
            ResetHold();
            if (!story.IsComplete("Butler.KeyStolen") && !story.TrySignal("Butler.KeyStolen", player.gameObject))
            {
                StorageKeyHolder = null;
                keyAssigned = false;
                return true;
            }
            RPC_TheftNotice(player.Object.InputAuthority);
            return true;
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_TheftNotice(PlayerRef actor)
        {
            Notice = actor == PlayerRef.None ? "물품창고 열쇠를 잃었다. 집사를 다시 유인하자." :
                actor == Runner.LocalPlayer ? "물품창고 열쇠를 훔쳤다" : "팀원이 물품창고 열쇠를 훔쳤다";
            NoticeUntil = Time.unscaledTime + 4;
        }

#if UNITY_EDITOR
        [ContextMenu("테스트 - 임시 집사 항아리 파괴 및 청소 15초 (Host)")]
        private void TestCleaning()
        {
            if (!Application.isPlaying || !ready || !HasStateAuthority || !Appeared || appearanceExit == 0 ||
                IsCleaning || keyAssigned) { Debug.LogWarning("Host에서 임시 집사가 등장한 뒤 실행하세요.", this); return; }
            GetPose(appearanceExit, out var point, out var rotation);
            int before = VaseIncident;
            ReportVaseBroken(point + rotation * Vector3.forward);
            if (before == VaseIncident || !StartWindow(VaseIncident, 15))
                Debug.LogWarning("항아리 이벤트 조건과 재사용 시간을 확인하세요.", this);
        }
#endif
    }
}
