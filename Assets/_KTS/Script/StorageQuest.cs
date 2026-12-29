using Fusion;
using UnityEngine;

namespace KTS
{
    public sealed partial class ButlerRoomStory
    {
        [Header("Hidden wealth")]
        [SerializeField] private MansionDoorInteract storageDoors;
        [Tooltip("양문은 양쪽 문 본을 모두 포함합니다.")]
        [SerializeField] private string[] storageLeaves = { "Door_1F_10", "Door_1F_22_L", "Door_1F_22_R" };
        [Tooltip("목록 중 하나를 들어 올리면 완료됩니다. 씬의 이삿짐을 지정하세요.")]
        [SerializeField] private CarryableItem[] valuables;

        public bool StorageUnlocked => ready && story.IsComplete("Storage.Open");
        public bool LootSecured => ready && story.IsComplete("Storage.Loot");

        private bool valuablesReserved;
        private void ReserveValuables(bool reserve)
        {
            valuablesReserved = reserve;
            if (valuables == null) return;
            foreach (var item in valuables)
                if (item) item.ReservedForStory = reserve;
        }

        internal bool IsValuable(CarryableItem item) =>
            item && valuables != null && System.Array.IndexOf(valuables, item) >= 0;

        private bool IsStorageDoor(Collider hit) =>
            storageDoors && storageLeaves != null && System.Array.IndexOf(storageLeaves, hit.name) >= 0 &&
            hit.GetComponentInParent<MansionDoorInteract>() == storageDoors;

        internal string StorageHint(Collider hit, PlayerInteraction player)
        {
            if (IsStorageDoor(hit))
            {
                if (StorageUnlocked) return "[E] 물품창고 문 열기 / 닫기";
                if (HasStorageKey(player.Object)) return "[E] 물품창고 열쇠로 잠금 해제";
                return StorageKeyHolder ? "물품창고 열쇠를 가진 팀원이 열 수 있다" : "잠긴 물품창고 · 집사의 열쇠가 필요하다";
            }
            if (!StorageUnlocked && IsValuable(hit.GetComponentInParent<CarryableItem>()))
                return "물품창고를 먼저 열어야 한다";
            return null;
        }

        // Intercept both entrances before the generic door action, including its longer ray.
        internal bool UseStorageDoor(PlayerInteraction player, RaycastHit hit, float range)
        {
            if (StorageUnlocked || !IsStorageDoor(hit.collider)) return false;
            if (!HasStateAuthority || player.Runner != Runner || player.Shelter || player.HeldItem ||
                DeathView.Eliminated(player) || hit.distance > range || !HasStorageKey(player.Object) ||
                !story.CanSignal("Storage.Open")) return true;

            if (storageDoors.TryToggle(player, hit) && story.TrySignal("Storage.Open", player.gameObject))
            {
                StorageKeyHolder = null;
                keyAssigned = false;
                ReserveValuables(false);
                RPC_StorageNotice(false);
            }
            return true;
        }

        private void CheckStorageLoot()
        {
            if (!StorageUnlocked || LootSecured || valuables == null) return;
            foreach (var item in valuables)
            {
                if (!item || !item.Object || !item.Object.IsValid || item.Runner != Runner ||
                    !item.IsCarried || item.IsPickingUp || item.IsRhythmActive || item.IsBroken) continue;
                var carrier = item.Carrier;
                if (!carrier || !carrier.IsValid || DeathView.Eliminated(carrier) ||
                    !carrier.TryGetComponent(out PlayerInteraction player) || player.HeldItem != item.Object) continue;
                if (story.TrySignal("Storage.Loot", carrier.gameObject)) RPC_StorageNotice(true);
                return;
            }
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_StorageNotice(NetworkBool collected)
        {
            Notice = collected ? "감춰진 재산 완료 · 귀중품을 트럭에 실어 배송하자" :
                "물품창고 개방 · 장식 항아리나 여행 가방 세트를 확보하자";
            NoticeUntil = Time.unscaledTime + 5;
        }
    }
}
