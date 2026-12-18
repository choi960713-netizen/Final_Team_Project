using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Fusion;
using Photon.Voice.Fusion;

namespace KTS
{
    public class CSW_VoiceHUD : MonoBehaviour
    {
        [Header("VoicePanel")]
        [SerializeField] private GameObject voicePanel;
        [SerializeField] private GameObject[] playerRows = new GameObject[4];
        [SerializeField] private TMP_Text[] playerNames = new TMP_Text[4];
        [SerializeField] private Image[] voiceIcons = new Image[4];

        [Header("Voice Feedback")]
        [SerializeField, Range(0f, 1f)] private float silentAlpha = 0.25f;
        [SerializeField, Range(0f, 1f)] private float speakingAlpha = 1f;
        [SerializeField] private Color iconColor = Color.white;
        [SerializeField, Min(0f)] private float fadeInTime = 0.1f;
        [SerializeField, Min(0f)] private float fadeOutTime = 0.3f;
        [SerializeField, Min(0f)] private float speakingHoldTime = 0.5f;

        private CanvasGroup[] rowGroups;
        private float[] holdUntil;
        private PlayerRef[] rowMembers;
        private bool[] occupied;

        private void Awake()
        {
            int count = playerRows.Length;
            rowGroups = new CanvasGroup[count];
            holdUntil = new float[count];
            rowMembers = new PlayerRef[count];
            occupied = new bool[count];

            for (int i = 0; i < count; i++)
            {
                if (playerRows[i] == null) continue;

                CanvasGroup group = playerRows[i].GetComponent<CanvasGroup>();
                if (group == null)
                    group = playerRows[i].AddComponent<CanvasGroup>();

                rowGroups[i] = group;
                group.alpha = silentAlpha;
                if (i < voiceIcons.Length && voiceIcons[i] != null)
                    voiceIcons[i].color = iconColor;
                SetPanel(playerRows[i], false);
            }

            SetPanel(voicePanel, false);
        }

        private void LateUpdate()
        {
            PlayerStatus player = PlayerStatus.Local;

            // 기존 PlayerHUD의 표시 조건 유지
            if (player == null || player.Object == null ||
                !player.Object.IsValid || player.IsEliminated ||
                player.Runner == null || EmoteMenu.IsOpen)
            {
                SetPanel(voicePanel, false);
                for (int i = 0; i < playerRows.Length; i++)
                    ClearRow(i);
                return;
            }

            SetPanel(voicePanel, true);
            int index = 0;

            foreach (PlayerRef member in player.Runner.ActivePlayers)
            {
                if (index >= playerRows.Length) break;

                // 다른 플레이어가 슬롯을 사용하게 된 경우 초기화
                if (!occupied[index] || rowMembers[index] != member)
                {
                    ClearRow(index);
                    occupied[index] = true;
                    rowMembers[index] = member;
                }

                SetPanel(playerRows[index], true);

                bool isLocal = member == player.Runner.LocalPlayer;
                bool isSpeaking = false;

                if (index < playerNames.Length && playerNames[index] != null)
                {
                    playerNames[index].text = isLocal
                        ? $"Player {member.PlayerId} (나)"
                        : $"Player {member.PlayerId}";
                }

                // 기존 Photon Voice 상태 판정 유지
                if (player.Runner.TryGetPlayerObject(member, out NetworkObject playerObject)
                    && playerObject != null)
                {
                    VoiceNetworkObject voice = playerObject.GetComponent<VoiceNetworkObject>();
                    if (voice != null)
                        isSpeaking = isLocal ? voice.IsRecording : voice.IsSpeaking;
                }

                if (isSpeaking)
                    holdUntil[index] = Time.unscaledTime + speakingHoldTime;

                bool showSpeaking = isSpeaking || Time.unscaledTime < holdUntil[index];
                FadeRow(index, showSpeaking);
                index++;
            }

            // 접속하지 않은 플레이어 슬롯 숨김
            for (int i = index; i < playerRows.Length; i++)
                ClearRow(i);
        }

        private void FadeRow(int index, bool isSpeaking)
        {
            CanvasGroup group = rowGroups[index];
            if (group == null) return;

            float target = isSpeaking ? speakingAlpha : silentAlpha;
            float duration = isSpeaking ? fadeInTime : fadeOutTime;

            if (duration <= 0f)
            {
                group.alpha = target;
                return;
            }

            float range = Mathf.Abs(speakingAlpha - silentAlpha);
            group.alpha = Mathf.MoveTowards(group.alpha, target,
                range / duration * Time.unscaledDeltaTime);
        }

        private void ClearRow(int index)
        {
            occupied[index] = false;
            holdUntil[index] = 0f;
            if (rowGroups[index] != null)
                rowGroups[index].alpha = silentAlpha;

            SetPanel(playerRows[index], false);
        }

        private void SetPanel(GameObject panel, bool active)
        {
            if (panel != null && panel.activeSelf != active)
                panel.SetActive(active);
        }
    }
}
