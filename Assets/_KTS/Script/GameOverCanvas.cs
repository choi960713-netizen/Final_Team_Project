using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KTS
{
    public sealed class GameOverCanvas : MonoBehaviour
    {
        [SerializeField] private GameObject gameOverPanel;
        [SerializeField] private Button restartButton;
        [SerializeField] private TMP_Text voteCount;
        [SerializeField] private GameObject spectatorPanel;
        [SerializeField] private TMP_Text spectatorText;

        public void RequestRestart()
        {
            var local = PlayerStatus.Local;
            if (gameOverPanel.activeInHierarchy && local && local.IsEliminated && !local.RestartReady)
                local.RPC_RequestRestart();
        }

        internal void Display(bool gameOver, PlayerStatus survivor, int votes, int total, bool ready)
        {
            gameOverPanel.SetActive(gameOver);
            spectatorPanel.SetActive(!gameOver);
            if (gameOver)
            {
                restartButton.interactable = !ready;
                voteCount.SetText("{0}/{1}", votes, total);
            }
            else
            {
                spectatorText.text = survivor
                    ? $"관전 중   ·   Player {survivor.Object.InputAuthority.PlayerId}" : "관전 중";
            }
        }
    }
}
