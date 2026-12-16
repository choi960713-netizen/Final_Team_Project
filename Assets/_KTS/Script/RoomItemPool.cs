using Fusion;
using UnityEngine;

namespace KTS
{
    [DisallowMultipleComponent]
    public sealed class RoomItemPool : MonoBehaviour
    {
        [System.Serializable]
        private class Selection
        {
            public bool useCustom;
            public NetworkObject[] items = System.Array.Empty<NetworkObject>();
        }

        [SerializeField] private Selection small = new Selection();
        [SerializeField] private Selection medium = new Selection();
        [SerializeField] private Selection large = new Selection();

        internal NetworkObject[] Resolve(ItemSize size, NetworkObject[] defaults)
        {
            var group = size switch
            {
                ItemSize.Small => small,
                ItemSize.Medium => medium,
                ItemSize.Large => large,
                _ => null
            };
            // 직접 선택한 빈 목록은 이 크기의 생성을 끈다.
            return group != null && group.useCustom ? group.items : defaults;
        }
    }
}
