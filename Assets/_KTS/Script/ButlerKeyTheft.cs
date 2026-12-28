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
            if (!ready || !HasStateAuthority || !Appeared || IsCleaning || keyAssigned ||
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
            if (incident <= 0 || incident != VaseIncident || incident == lastCleaning || IsCleaning ||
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
            delta.y = forward.y = 0;
            if (Vector3.Dot(delta.normalized, -forward.normalized) < Mathf.Cos(rearHalfAngle * Mathf.Deg2Rad))
                return false;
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
