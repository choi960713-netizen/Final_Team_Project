using UnityEngine;
using UnityEngine.InputSystem;

namespace KTS
{
    public class EmoteMenu : MonoBehaviour
    {
        [SerializeField] private GameObject emotePanel;

        public static bool IsOpen { get; private set; }

        private CursorLockMode previousLockMode;
        private bool previousCursorVisible;

        private void Start()
        {
            IsOpen = false;
            emotePanel.SetActive(false);
        }

        private void Update()
        {
            if (PlayerEmote.Local == null)
            {
                if (IsOpen) SetOpen(false);
                return;
            }

            if (Keyboard.current == null) return;

            // T키로 메뉴 열기 및 닫기
            if (Keyboard.current.tKey.wasPressedThisFrame)
            {
                if (DocumentInventory.IsOpen || CharacterCabinet.IsOpen || GameOptionManager.IsOpen || DeliveryScoreboard.IsOpen) return;

                if (IsOpen)
                    SetOpen(false);
                else if (PlayerEmote.Local.CanEmote)
                    SetOpen(true);
            }

            // ESC로 메뉴 닫기
            if (IsOpen && Keyboard.current.escapeKey.wasPressedThisFrame)
                SetOpen(false);

            // 이모트 사용 불가능 상태
            if (IsOpen && !PlayerEmote.Local.CanEmote)
                SetOpen(false);
        }

        // 메뉴 활성화
        private void SetOpen(bool open)
        {
            if (IsOpen == open) return;

            IsOpen = open;
            emotePanel.SetActive(open);

            if (open)
            {
                previousLockMode = Cursor.lockState;
                previousCursorVisible = Cursor.visible;

                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else
            {
                Cursor.lockState = previousLockMode;
                Cursor.visible = previousCursorVisible;
            }
        }

        // 이모트 버튼 클릭
        public void SelectEmote(int emoteID)
        {
            if (!IsOpen || PlayerEmote.Local == null) return;

            PlayerEmote.Local.RequestEmote(emoteID);
            SetOpen(false);
        }

        private void OnDisable()
        {
            if (IsOpen)
                SetOpen(false);
        }
    }
}