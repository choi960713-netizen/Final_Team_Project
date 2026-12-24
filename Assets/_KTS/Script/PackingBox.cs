using System.Collections.Generic;
using Fusion;
using UnityEngine;

namespace KTS
{
    [RequireComponent(typeof(CarryableItem))]
    [DisallowMultipleComponent]
    public sealed class PackingBox : NetworkBehaviour
    {
        [SerializeField, Min(1)] private int capacity = 5;
        [Networked] public int Count { get; private set; }
        [Networked] public int ContentsValue { get; private set; }
        public int Capacity => Mathf.Max(1, capacity);
        public bool Full => Count >= Capacity;

        // The host keeps the route and contribution history after despawning each small prop.
        internal readonly List<(string name, CarryProgress progress)> contents = new();
        private CarryableItem box;

        public override void Spawned()
        {
            box = GetComponent<CarryableItem>();
            contents.Clear();
            if (!HasStateAuthority) return;
            Count = 0;
            ContentsValue = 0;
        }

        internal bool Available => box && !box.IsCarried && !box.IsFalling && !box.IsPickingUp;

        internal void Pack(PlayerInteraction player, CarryableItem item)
        {
            if (!HasStateAuthority || !player.HasStateAuthority || player.Runner != Runner ||
                !Available || Full || !box.CanReceiveCargo || !item || item == box ||
                !item.HasStateAuthority || item.Runner != Runner || item.Size != ItemSize.Small ||
                player.HeldItem != item.Object || item.Carrier != player.Object || !item.IsCarried ||
                item.IsPickingUp || item.Progress.delivered || item.Container) return;

            contents.Add((item.ItemName, item.Progress));
            ContentsValue += Mathf.Max(0, item.DeliveryPrice);
            Count = contents.Count;
            player.ClearHeldItem(item.Object);
            Runner.Despawn(item.Object);
        }

        internal void Resume(Vector3 position, Vector3 carrier)
        {
            foreach (var entry in contents) entry.progress.Resume(position, carrier);
        }

        internal void Move(Vector3 before, Vector3 after, NetworkObject carrier)
        {
            foreach (var entry in contents) entry.progress.Move(before, after, carrier, null, true);
        }
    }
}
