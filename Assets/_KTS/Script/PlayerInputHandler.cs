using Fusion;
using UnityEngine;
using UnityEngine.InputSystem;

namespace KTS
{
    public class PlayerInputHandler : MonoBehaviour
    {
        [Header("Mouse Settings")]
        [SerializeField] private float mouseSensitivity = 0.15f;

        private GameplayInput gameplayInput;
        private bool resetJump;
        private bool resetInteract;

        public Vector2 LookRotation => gameplayInput.LookRotation;

        private void Update()
        {
            // 이모트 메뉴 활성화 중 입력 수집 중지
            if (EmoteMenu.IsOpen) return;

            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;

            // 이모트 메뉴 활성화 중 이동 및 버튼 입력 차단
            if (EmoteMenu.IsOpen)
            {
                gameplayInput.MoveDirection = Vector2.zero;
                gameplayInput.Buttons = default;
            }

            if (keyboard == null || mouse == null) return;

            if (resetJump)
            {
                gameplayInput.Buttons.Set(PlayerButton.Jump, false);
                resetJump = false;
            }

            if (resetInteract)
            {
                gameplayInput.Buttons.Set(PlayerButton.Interact, false);
                resetInteract = false;
            }

            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }

            if (!Application.isFocused || Cursor.lockState != CursorLockMode.Locked)
            {
                gameplayInput.MoveDirection = Vector2.zero;
                gameplayInput.Buttons = default;
                return;
            }

            // 이동 입력
            Vector2 move = Vector2.zero;

            if (keyboard.wKey.isPressed) move.y += 1;
            if (keyboard.sKey.isPressed) move.y -= 1;
            if (keyboard.aKey.isPressed) move.x -= 1;
            if (keyboard.dKey.isPressed) move.x += 1;

            gameplayInput.MoveDirection = move.normalized;

            // 마우스 입력
            Vector2 mouseDelta = mouse.delta.ReadValue() * mouseSensitivity;

            gameplayInput.LookRotation.x -= mouseDelta.y;
            gameplayInput.LookRotation.y += mouseDelta.x;

            gameplayInput.LookRotation.x = Mathf.Clamp(gameplayInput.LookRotation.x, -85f, 85f);
            gameplayInput.LookRotation.y = Mathf.DeltaAngle(0f, gameplayInput.LookRotation.y);

            // 점프 및 달리기
            if (keyboard.spaceKey.isPressed || keyboard.spaceKey.wasPressedThisFrame)
                gameplayInput.Buttons.Set(PlayerButton.Jump, true);

            gameplayInput.Buttons.Set(PlayerButton.Sprint, keyboard.leftShiftKey.isPressed);

            // 상호작용
            if (keyboard.eKey.isPressed || keyboard.eKey.wasPressedThisFrame)
                gameplayInput.Buttons.Set(PlayerButton.Interact, true);
        }

        public GameplayInput CollectInput()
        {
            resetJump = true;
            resetInteract = true;

            return gameplayInput;
        }

        public void LockCursor()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }
}