using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using Fusion;

namespace KTS
{
    public class CharacterCabinet : NetworkBehaviour
    {
        public static bool IsOpen { get; private set; }

        [Header("Interaction Settings")]
        [SerializeField] private Transform interactPoint;
        [SerializeField] private float interactDistance = 2.5f;

        [Header("Character UI")]
        [SerializeField] private GameObject characterPromptPanel;
        [SerializeField] private GameObject characterSelectPanel;

        private readonly List<(Button button, UnityAction action)> boundButtons = new();
        private TMPro.TMP_Text promptKey;
        private bool menuOpen;
        private CursorLockMode previousCursorLock;
        private bool previousCursorVisible;

        // UI 초기화
        private void Start()
        {
            characterPromptPanel.SetActive(false);
            characterSelectPanel.SetActive(false);
        }

        public override void Spawned()
        {
            // 기존 씬에서 연결한 버튼은 유지한다. PlayerNNButton은 배열의 NN - 1을 선택한다.
            foreach (Button button in characterSelectPanel.GetComponentsInChildren<Button>(true))
            {
                string key = button.name;
                if (!key.StartsWith("Player", System.StringComparison.Ordinal) ||
                    !key.EndsWith("Button", System.StringComparison.Ordinal) || key.Length <= 12) continue;
                if (!int.TryParse(key.Substring(6, key.Length - 12), out int number) || number < 1) continue;

                bool assigned = false;
                for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
                {
                    if (button.onClick.GetPersistentTarget(i) == null ||
                        button.onClick.GetPersistentMethodName(i) != nameof(SelectCharacter)) continue;
                    assigned = true;
                    break;
                }
                if (assigned) continue;

                int index = number - 1;
                UnityAction action = () => SelectCharacter(index);
                button.onClick.AddListener(action);
                boundButtons.Add((button, action));
            }
        }

        // 캐비닛 상호작용
        private void Update()
        {
            if (Object == null || !Object.IsValid) return;

            NetworkObject player = GetLocalPlayer();
            bool canUse = !DocumentInventory.IsOpen && !GameOptionManager.IsOpen && !DeliveryScoreboard.IsOpen && CanUse(player);

            if (!canUse || EmoteMenu.IsOpen)
                CloseMenu();

            if (canUse && !IsOpen)
            {
                if (!promptKey) promptKey = characterPromptPanel.GetComponentInChildren<TMPro.TMP_Text>(true);
                if (promptKey) promptKey.text = $"[{GameKeys.Name(Binding.Cabinet)}] 캐릭터 변경";
            }
            characterPromptPanel.SetActive(canUse && !IsOpen && !EmoteMenu.IsOpen);

            if (Keyboard.current == null) return;

            // G키로 선택창 열기 / 닫기
            if (GameKeys.Down(Binding.Cabinet))
            {
                if (menuOpen)
                    CloseMenu();
                else if (canUse && !IsOpen && !EmoteMenu.IsOpen)
                    OpenMenu();
            }

            // ESC로 선택창 닫기
            if (menuOpen && Keyboard.current.escapeKey.wasPressedThisFrame)
                CloseMenu();
        }

        // 로컬 플레이어 확인
        private NetworkObject GetLocalPlayer()
        {
            if (Runner.TryGetPlayerObject(Runner.LocalPlayer, out NetworkObject player))
                return player;

            return null;
        }

        // 캐비닛 사용 가능 여부
        public bool CanUse(NetworkObject player)
        {
            if (player == null || !player.IsValid || interactPoint == null) return false;
            if (player.TryGetComponent(out PlayerStatus status) && status.IsEliminated) return false;

            float distance = Vector3.Distance(player.transform.position, interactPoint.position);

            if (distance > interactDistance) return false;

            PlayerInteraction interaction = player.GetComponent<PlayerInteraction>();

            // 이삿짐 운반 중에는 변경 불가
            if (interaction != null && (interaction.IsCarrying || interaction.HeldCarryable != null))
                return false;

            return true;
        }

        // 캐릭터 선택창 열기
        public void OpenMenu()
        {
            if (menuOpen || IsOpen || GameOptionManager.IsOpen || DeliveryScoreboard.IsOpen || EmoteMenu.IsOpen || !CanUse(GetLocalPlayer())) return;

            previousCursorLock = Cursor.lockState;
            previousCursorVisible = Cursor.visible;

            menuOpen = true;
            IsOpen = true;

            characterPromptPanel.SetActive(false);
            characterSelectPanel.SetActive(true);

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        // 캐릭터 선택창 닫기
        public void CloseMenu()
        {
            if (!menuOpen) return;

            menuOpen = false;
            IsOpen = false;

            characterSelectPanel.SetActive(false);

            Cursor.lockState = previousCursorLock;
            Cursor.visible = previousCursorVisible;
        }

        // 캐릭터 선택 버튼
        public void SelectCharacter(int index)
        {
            if (!menuOpen) return;

            NetworkObject player = GetLocalPlayer();

            if (!CanUse(player)) return;

            PlayerCharacterSelection selection = player.GetComponent<PlayerCharacterSelection>();

            if (selection == null || !selection.HasInputAuthority) return;

            selection.RPC_SelectCharacter(index, Object);

            CloseMenu();
        }

        // 네트워크 종료
        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            foreach (var binding in boundButtons)
            {
                if (binding.button != null) binding.button.onClick.RemoveListener(binding.action);
            }
            boundButtons.Clear();
            CloseMenu();
            characterPromptPanel.SetActive(false);
        }
    }
}