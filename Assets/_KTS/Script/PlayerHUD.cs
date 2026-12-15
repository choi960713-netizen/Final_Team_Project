using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Fusion;
using Photon.Voice.Fusion;

namespace KTS
{
    public class PlayerHUD : MonoBehaviour
    {
        [Header("HealthPanel")]
        [SerializeField] private GameObject healthPanel;
        [SerializeField] private Image[] heartImages = new Image[10];
        [SerializeField] private Color fullHeartColor = Color.white;
        [SerializeField] private Color emptyHeartColor = new Color32(65, 65, 65, 180);

        [Header("FlashPanel")]
        [SerializeField] private GameObject flashPanel;
        [SerializeField] private Image flashFill;
        [SerializeField] private TMP_Text flashText;

        [Header("DurabilityPanel")]
        [SerializeField] private GameObject durabilityPanel;
        [SerializeField] private Image durabilityFill;
        [SerializeField] private Image protectionFill;
        [SerializeField] private float durabilityDisplayTime = 2f;

        [Header("VoicePanel")]
        [SerializeField] private GameObject voicePanel;
        [SerializeField] private GameObject[] playerRows = new GameObject[4];
        [SerializeField] private TMP_Text[] playerNames = new TMP_Text[4];
        [SerializeField] private Image[] voiceIcons = new Image[4];

        [SerializeField] private Color speakingColor = new Color32(100, 255, 130, 255);
        [SerializeField] private Color silentColor = new Color32(130, 130, 130, 255);

        private CarryableItem previousItem;
        private float previousDurability;
        private float durabilityHideTime;

        // UI 초기화
        private void Start()
        {
            HideAllPanels();

            if (protectionFill != null)
                protectionFill.gameObject.SetActive(false);
        }

        // 로컬 플레이어 UI 갱신
        private void LateUpdate()
        {
            PlayerStatus player = PlayerStatus.Local;

            if (player == null || player.Object == null || !player.Object.IsValid || player.IsEliminated)
            {
                HideAllPanels();
                previousItem = null;
                return;
            }

            bool showHUD = !EmoteMenu.IsOpen;

            SetPanel(healthPanel, showHUD);
            SetPanel(flashPanel, showHUD && player.Flashlight != null);
            SetPanel(voicePanel, showHUD);

            UpdateHealth(player);
            UpdateFlash(player);
            UpdateDurability(player);
            UpdateVoice(player);
        }

        // 체력 UI 갱신
        private void UpdateHealth(PlayerStatus player)
        {
            for (int i = 0; i < heartImages.Length; i++)
            {
                Image heart = heartImages[i];

                if (heart == null) continue;

                bool unlocked = i < player.MaxHealth;
                bool hasHealth = i < player.Health;

                SetPanel(heart.gameObject, unlocked);

                heart.color = hasHealth ? fullHeartColor : emptyHeartColor;
            }
        }

        // 손전등 배터리 UI 갱신
        private void UpdateFlash(PlayerStatus player)
        {
            if (player.Flashlight == null) return;

            float ratio = player.Flashlight.BatteryRatio;

            if (flashFill != null)
            {
                flashFill.fillAmount = ratio;

                flashFill.color = ratio <= 0.2f
                    ? new Color32(230, 65, 65, 255)
                    : new Color32(255, 210, 31, 255);
            }

            if (flashText != null)
                flashText.text = $"{Mathf.CeilToInt(ratio * 100f)}%";
        }

        // 이삿짐 내구도 UI 갱신
        private void UpdateDurability(PlayerStatus player)
        {
            CarryableItem item = player.Interaction != null
                ? player.Interaction.HeldCarryable
                : null;

            // 운반 중인 이삿짐이 없으면 숨기기
            if (item == null || item.Object == null || !item.Object.IsValid || !item.IsCarried)
            {
                SetPanel(durabilityPanel, false);

                previousItem = null;
                durabilityHideTime = 0f;
                return;
            }

            float ratio = item.HudDurabilityRatio;

            // 처음 들었거나 내구도가 감소했을 때 표시
            if (previousItem != item || ratio < previousDurability - 0.0001f)
                durabilityHideTime = Time.unscaledTime + durabilityDisplayTime;

            previousItem = item;
            previousDurability = ratio;

            if (durabilityFill != null)
                durabilityFill.fillAmount = ratio;

            bool showUI = Time.unscaledTime < durabilityHideTime && !EmoteMenu.IsOpen;

            SetPanel(durabilityPanel, showUI);
        }

        // 파티 플레이어 및 음성채팅 상태 갱신
        private void UpdateVoice(PlayerStatus player)
        {
            int index = 0;

            foreach (PlayerRef member in player.Runner.ActivePlayers)
            {
                if (index >= playerRows.Length) break;

                SetPanel(playerRows[index], true);

                bool isLocal = member == player.Runner.LocalPlayer;
                bool isSpeaking = false;

                // 플레이어 이름 표시
                if (index < playerNames.Length && playerNames[index] != null)
                {
                    playerNames[index].text = isLocal
                        ? $"Player {member.PlayerId} (나)"
                        : $"Player {member.PlayerId}";
                }

                // 실제 음성채팅 상태 확인
                if (player.Runner.TryGetPlayerObject(member, out NetworkObject playerObject))
                {
                    VoiceNetworkObject voice = playerObject.GetComponent<VoiceNetworkObject>();

                    if (voice != null)
                        isSpeaking = isLocal ? voice.IsRecording : voice.IsSpeaking;
                }

                // 발화 중이면 초록색 표시
                if (index < voiceIcons.Length && voiceIcons[index] != null)
                    voiceIcons[index].color = isSpeaking ? speakingColor : silentColor;

                index++;
            }

            // 접속하지 않은 플레이어 슬롯 숨기기
            for (int i = index; i < playerRows.Length; i++)
                SetPanel(playerRows[i], false);
        }

        // 모든 패널 숨기기
        private void HideAllPanels()
        {
            SetPanel(healthPanel, false);
            SetPanel(flashPanel, false);
            SetPanel(durabilityPanel, false);
            SetPanel(voicePanel, false);
        }

        // UI 활성화 및 비활성화
        private void SetPanel(GameObject panel, bool active)
        {
            if (panel != null && panel.activeSelf != active)
                panel.SetActive(active);
        }
    }
}