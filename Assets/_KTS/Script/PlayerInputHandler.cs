using Fusion;
using UnityEngine;
using UnityEngine.InputSystem;

namespace KTS
{
    public class PlayerInputHandler : MonoBehaviour
    {
        private GameplayInput gameplayInput;
        private bool sprintLatched;
        private bool resetJump;
        private bool resetInteract;
        private CarryableItem aimedItem;
        private readonly Vector3[] trajectory = new Vector3[241];
        private LineRenderer arc, impact;
        private Material previewMaterial;

        public bool AimingThrow => aimedItem != null;
        public bool ThrowBlocked { get; private set; }
        internal string LureHint { get; private set; }

        private void CancelAim()
        {
            aimedItem = null;
            gameplayInput.ThrowReleaseItem = default;
            if (arc) arc.enabled = false;
            if (impact) impact.enabled = false;
        }

        private LineRenderer CreateLine(string label, float width, Color tint)
        {
            var go = new GameObject(label);
            go.transform.SetParent(transform, false);
            var line = go.AddComponent<LineRenderer>();
            line.sharedMaterial = previewMaterial;
            line.useWorldSpace = true;
            line.startColor = line.endColor = tint;
            line.widthMultiplier = width;
            line.numCapVertices = 4;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        private void LateUpdate()
        {
            if (arc) arc.enabled = false;
            if (impact) impact.enabled = false;
            if (!aimedItem) return;
            var local = PlayerStatus.Local;
            if (!local || !local.Object || !local.Object.IsValid || local.IsEliminated ||
                !local.Interaction || !aimedItem.Object || !aimedItem.Object.IsValid ||
                local.Interaction.HeldItem != aimedItem.Object || local.Interaction.ActionActive ||
                !Application.isFocused || Cursor.lockState != CursorLockMode.Locked)
            {
                CancelAim();
                return;
            }
            if (!arc)
            {
                previewMaterial = new Material(Shader.Find("Sprites/Default"));
                arc = CreateLine("Throw path", 0.025f, new Color(1f, 0.94f, 0.72f, 0.94f));
                impact = CreateLine("Throw contact", 0.024f, new Color(1f, 0.71f, 0.24f));
                impact.loop = true;
                impact.positionCount = 40;
            }

            int count = local.Interaction.PreviewThrow(aimedItem, LookRotation, trajectory, out var hit);
            ThrowBlocked = count == 0;
            LureHint = null;
            if (hit.collider && ButlerRoomStory.For(local.Runner) is ButlerRoomStory room && room.IsLure(hit.collider))
            {
                if (room.LureReady) LureHint = "<color=#FFD36A>유인 항아리 명중 예상</color>  [좌클릭 떼기] 던지기";
                else if (!room.Appeared) LureHint = "집사가 등장한 뒤에 항아리를 깰 수 있습니다";
            }
            if (ThrowBlocked)
            {
                impact.enabled = false;
                return;
            }
            arc.positionCount = count;
            for (int i = 0; i < count; i++) arc.SetPosition(i, trajectory[i]);
            arc.enabled = true;
            impact.enabled = hit.collider && hit.distance > 0f;
            if (!impact.enabled) return;
            Vector3 center = hit.point + hit.normal * 0.018f;
            Quaternion plane = Quaternion.FromToRotation(Vector3.forward, hit.normal);
            for (int i = 0; i < impact.positionCount; i++)
            {
                float angle = i * 2f * Mathf.PI / impact.positionCount;
                impact.SetPosition(i, center + plane * new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * 0.145f);
            }
        }

        private void OnDisable() => CancelAim();

        private void OnDestroy()
        {
            if (previewMaterial) Destroy(previewMaterial);
        }

        public Vector2 LookRotation => gameplayInput.LookRotation;
        private PlayerMovement cameraOwner;
        internal PlayerMovement CameraOwner
        {
            get => cameraOwner;
            set { sprintLatched = false; cameraOwner = value; gameplayInput.FreeLook = default; }
        }
        internal Vector2 FreeLook => gameplayInput.FreeLook;

        private void Update()
        {
            // 메뉴 활성화 중 플레이어 입력 차단
            if (DocumentInventory.IsOpen || DeathView.LocalDead || EmoteMenu.IsOpen || CharacterCabinet.IsOpen || GameOptionManager.IsOpen || DeliveryScoreboard.IsOpen)
            {
                sprintLatched = false;
                gameplayInput.MoveDirection = Vector2.zero;
                gameplayInput.Buttons = default;
                gameplayInput.FreeLook = default;
                CancelAim();
                return;
            }

            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;

            if (keyboard == null || mouse == null)
            {
                sprintLatched = false;
                gameplayInput.Buttons = default;
                gameplayInput.MoveDirection = Vector2.zero;
                gameplayInput.FreeLook = default;
                CancelAim();
                return;
            }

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
                sprintLatched = false;
                gameplayInput.MoveDirection = Vector2.zero;
                gameplayInput.Buttons = default;
                gameplayInput.FreeLook = default;
                CancelAim();
                return;
            }

            gameplayInput.Buttons.Set(PlayerButton.PushHeld, mouse.leftButton.isPressed);
            gameplayInput.Buttons.Set(PlayerButton.CutPortrait, keyboard.xKey.isPressed);
            if (mouse.leftButton.wasPressedThisFrame)
            {
                var local = PlayerStatus.Local;
                var interaction = local && local.Object && local.Object.IsValid ? local.Interaction : null;
                var item = interaction && interaction.HeldItem && interaction.HeldItem.IsValid
                    ? interaction.HeldCarryable : null;
                if (item && item.Size == ItemSize.Small)
                {
                    if (!item.IsPickingUp && !interaction.ActionActive) aimedItem = item;
                }
                else gameplayInput.Buttons.Set(PlayerButton.ItemAction, true);
            }

            // Only a physical release can launch. Cleared menu inputs are never a release.
            if (aimedItem && mouse.leftButton.wasReleasedThisFrame)
            {
                if (aimedItem.Object && aimedItem.Object.IsValid)
                    gameplayInput.ThrowReleaseItem = aimedItem.Object.Id;
                aimedItem = null;
            }

            // 트럭 출발 입력
            if (GameKeys.Down(Binding.Action))
                gameplayInput.Buttons.Set(PlayerButton.DispatchTruck, true);

            // 이동 입력
            Vector2 move = Vector2.zero;

            if (GameKeys.Held(Binding.Forward)) move.y += 1;
            if (GameKeys.Held(Binding.Back)) move.y -= 1;
            if (GameKeys.Held(Binding.Left)) move.x -= 1;
            if (GameKeys.Held(Binding.Right)) move.x += 1;

            gameplayInput.MoveDirection = move.normalized;

            // 마우스 입력 및 옵션 감도 적용
            Vector2 mouseDelta = mouse.delta.ReadValue() * GameOptionManager.MouseSensitivity;

            var delta = new Vector2(-mouseDelta.y, mouseDelta.x);
            bool lookingAround = CameraOwner && CameraOwner.Object && CameraOwner.Object.IsValid &&
                CameraOwner.UpdateViewInput(keyboard, mouse, delta, ref gameplayInput.FreeLook);
            // KCC, interaction rays and movement use the unchanged body angles.
            if (!lookingAround) gameplayInput.LookRotation += delta;

            gameplayInput.LookRotation.x = Mathf.Clamp(gameplayInput.LookRotation.x, -85f, 90f);
            gameplayInput.LookRotation.y = Mathf.DeltaAngle(0f, gameplayInput.LookRotation.y);

            // 점프 및 달리기
            if (GameKeys.Held(Binding.Jump) || GameKeys.Down(Binding.Jump))
                gameplayInput.Buttons.Set(PlayerButton.Jump, true);

            if (!GameOptionManager.ToggleSprint) sprintLatched = false;
            else if (GameKeys.Down(Binding.Sprint)) sprintLatched = !sprintLatched;
            gameplayInput.Buttons.Set(PlayerButton.Sprint,
                GameOptionManager.ToggleSprint ? sprintLatched : GameKeys.Held(Binding.Sprint));

            // 누르기 모드는 틱마다 유지 상태를 보낸다. 토글은 기존 단발 입력을 유지한다.
            if (GameKeys.Down(Binding.Crouch) && !GameOptionManager.HoldCrouch)
                gameplayInput.Buttons.Set(PlayerButton.Crouch, true);

            // 상호작용
            if (GameKeys.Held(Binding.Interact) || GameKeys.Down(Binding.Interact))
                gameplayInput.Buttons.Set(PlayerButton.Interact, true);
        }

        public GameplayInput CollectInput()
        {
            // 메뉴 활성화 중 네트워크 입력 차단
            if (DocumentInventory.IsOpen || DeathView.LocalDead || EmoteMenu.IsOpen || CharacterCabinet.IsOpen || GameOptionManager.IsOpen || DeliveryScoreboard.IsOpen)
            {
                sprintLatched = false;
                gameplayInput.MoveDirection = Vector2.zero;
                gameplayInput.Buttons = default;
                gameplayInput.FreeLook = default;
                CancelAim();
            }
            else if (GameOptionManager.HoldCrouch && Application.isFocused &&
                Cursor.lockState == CursorLockMode.Locked && Keyboard.current != null && Mouse.current != null)
            {
                gameplayInput.Buttons.Set(PlayerButton.HoldCrouch, true);
                gameplayInput.Buttons.Set(PlayerButton.Crouch, GameKeys.Held(Binding.Crouch));
            }

            // 현재 입력값 복사
            GameplayInput input = gameplayInput;
            gameplayInput.ThrowReleaseItem = default;

            // 버튼 입력 초기화
            gameplayInput.Buttons.Set(PlayerButton.ItemAction, false);
            resetJump = true;
            resetInteract = true;

            gameplayInput.Buttons.Set(PlayerButton.Crouch, false);
            gameplayInput.Buttons.Set(PlayerButton.HoldCrouch, false);
            gameplayInput.Buttons.Set(PlayerButton.DispatchTruck, false);
            gameplayInput.Buttons.Set(PlayerButton.Rhythm, !GameOptionManager.IsOpen && !DocumentInventory.IsOpen && Keyboard.current != null && GameKeys.Held(Binding.Rhythm));

            return input;
        }

        internal void ResetForScene()
        {
            CancelAim();
            sprintLatched = false;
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