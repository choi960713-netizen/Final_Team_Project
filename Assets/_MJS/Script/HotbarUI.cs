using TMPro;
using UnityEngine;
using UnityEngine.UI;
using KTS;

namespace MJS
{
    // 핫바 "표시만" 담당. 데이터는 PlayerHotbar가 갖고, 여기서는 읽어서 그리기만 한다.
    // MonoBehaviour인 이유: 네트워크 오브젝트가 아니라 내 화면에만 존재하는 UI이기 때문.
    public class HotbarUI : MonoBehaviour
    {
        // 칸 하나의 UI 요소 묶음. 인스펙터에서 3개를 채운다.
        [System.Serializable]
        public class SlotView
        {
            public Image icon;      // 아이템 그림
            public TMP_Text count;  // "x2"
        }

        [SerializeField] private SlotView[] slots = new SlotView[PlayerHotbar.SlotCount];
        [SerializeField] private Sprite meatIcon;
        [SerializeField] private Sprite batteryIcon;

        private PlayerHotbar hotbar;   // 매 프레임 GetComponent를 피하려고 저장해둔다

        // PlayerHUD처럼 LateUpdate에서 갱신. 플레이어 상태가 먼저 갱신된 뒤 그린다.
        private void LateUpdate()
        {
            // 로컬 플레이어가 아직 없거나 스폰 전이면 아무것도 안 한다.
            PlayerStatus player = PlayerStatus.Local;
            if (player == null || player.Object == null || !player.Object.IsValid)
            {
                hotbar = null;
                return;
            }

            // 처음 한 번만 찾아서 저장 (플레이어가 바뀌면 위에서 null로 초기화되어 다시 찾는다)
            if (hotbar == null) hotbar = player.GetComponent<PlayerHotbar>();
            if (hotbar == null) return;

            for (int i = 0; i < slots.Length && i < PlayerHotbar.SlotCount; i++)
            {
                SlotView view = slots[i];
                if (view == null) continue;

                ItemId id = hotbar.GetItem(i);
                bool hasItem = id != ItemId.None;

                // 빈 칸이면 그림/숫자를 숨기고, 박스 틀만 보이게 한다.
                if (view.icon != null)
                {
                    view.icon.enabled = hasItem;
                    if (hasItem) view.icon.sprite = GetIcon(id);
                }

                if (view.count != null)
                {
                    int count = hotbar.GetCount(i);
                    view.count.enabled = hasItem && count > 1;       // 1개일 땐 숫자 숨김
                    if (view.count.enabled) view.count.text = $"x{count}";
                }
            }
        }

        private Sprite GetIcon(ItemId id)
        {
            switch (id)
            {
                case ItemId.Meat: return meatIcon;
                case ItemId.Battery: return batteryIcon;
                default: return null;
            }
        }
    }
}