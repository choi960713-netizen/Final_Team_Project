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
            // 메뉴 활성화 중 플레이어 입력 차단
            if (DeathView.LocalDead || EmoteMenu.IsOpen || CharacterCabinet.IsOpen || GameOptionManager.IsOpen || DeliveryScoreboard.IsOpen)
            {
                gameplayInput.MoveDirection = Vector2.zero;
                gameplayInput.Buttons = default;
                return;
            }

            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;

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
            
            if (!Application.isFocused || Cursor.lockState != CursorLockMode.Locked)
            {
                gameplayInput.MoveDirection = Vector2.zero;
                gameplayInput.Buttons = default;
                return;
            }

            gameplayInput.Buttons.Set(PlayerButton.PushHeld, mouse.leftButton.isPressed);
            if (mouse.leftButton.wasPressedThisFrame)
                gameplayInput.Buttons.Set(PlayerButton.ItemAction, true);

            // 트럭 출발 입력
            if (Keyboard.current.fKey.wasPressedThisFrame)
                gameplayInput.Buttons.Set(PlayerButton.DispatchTruck, true);

            // 이동 입력
            Vector2 move = Vector2.zero;

            if (keyboard.wKey.isPressed) move.y += 1;
            if (keyboard.sKey.isPressed) move.y -= 1;
            if (keyboard.aKey.isPressed) move.x -= 1;
            if (keyboard.dKey.isPressed) move.x += 1;

            gameplayInput.MoveDirection = move.normalized;

            // 마우스 입력 및 옵션 감도 적용
            Vector2 mouseDelta = mouse.delta.ReadValue() * GameOptionManager.MouseSensitivity;

            gameplayInput.LookRotation.x -= mouseDelta.y;
            gameplayInput.LookRotation.y += mouseDelta.x;

            gameplayInput.LookRotation.x = Mathf.Clamp(gameplayInput.LookRotation.x, -85f, 45f);
            gameplayInput.LookRotation.y = Mathf.DeltaAngle(0f, gameplayInput.LookRotation.y);

            // 점프 및 달리기
            if (keyboard.spaceKey.isPressed || keyboard.spaceKey.wasPressedThisFrame)
                gameplayInput.Buttons.Set(PlayerButton.Jump, true);

            gameplayInput.Buttons.Set(PlayerButton.Sprint, keyboard.leftShiftKey.isPressed);
            
            // 앉기 토글 입력
            if (Keyboard.current.ctrlKey.wasPressedThisFrame)
                gameplayInput.Buttons.Set(PlayerButton.Crouch, true);

            // 상호작용
            if (keyboard.eKey.isPressed || keyboard.eKey.wasPressedThisFrame)
                gameplayInput.Buttons.Set(PlayerButton.Interact, true);
        }

        public GameplayInput CollectInput()
        {
            // 메뉴 활성화 중 네트워크 입력 차단
            if (DeathView.LocalDead || EmoteMenu.IsOpen || CharacterCabinet.IsOpen || GameOptionManager.IsOpen || DeliveryScoreboard.IsOpen)
            {
                gameplayInput.MoveDirection = Vector2.zero;
                gameplayInput.Buttons = default;
            }

            // 현재 입력값 복사
            GameplayInput input = gameplayInput;

            // 버튼 입력 초기화
            gameplayInput.Buttons.Set(PlayerButton.ItemAction, false);
            resetJump = true;
            resetInteract = true;

            gameplayInput.Buttons.Set(PlayerButton.Crouch, false);
            gameplayInput.Buttons.Set(PlayerButton.DispatchTruck, false);
            gameplayInput.Buttons.Set(PlayerButton.Rhythm, Keyboard.current != null && Keyboard.current.rKey.isPressed);

            return input;
        }

        internal void ResetForScene()
        {
            gameplayInput = default;
            resetJump = resetInteract = false;
        }

        public void LockCursor()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }
}