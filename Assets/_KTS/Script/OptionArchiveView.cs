using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KTS
{
    public partial class GameOptionManager
    {
        [SerializeField] private Button[] sections;
        [SerializeField] private TMP_Text pageTitle, pageNumber, micState;
        [SerializeField] private Color selectedTab = new Color32(236,193,121,255);
        [SerializeField] private Color selectedText = new Color32(49,39,32,255);
        [SerializeField] private Color normalTab = new Color32(52,54,50,255);
        [SerializeField] private Color normalText = Color.white;

        private void BindArchive()
        {
            void ShowState(bool on) => micState.text = on ? "사용 중" : "사용 안 함";
            microphoneToggle.onValueChanged.AddListener(ShowState);
            ShowState(microphoneToggle.isOn);
        }

        private void SelectSection(int page)
        {
            for (int i = 0; i < sections.Length; i++)
            {
                var label = sections[i].GetComponentInChildren<TMP_Text>(true);
                sections[i].image.color = i == page ? selectedTab : normalTab;
                label.color = i == page ? selectedText : normalText;
                if (i == page) pageTitle.text = label.text;
            }
            pageNumber.text = $"{page+1:00}  /  {sections.Length:00}";
        }

#if UNITY_EDITOR
        public void PreviewOptionPage(int page, bool popup)
        {
            optionPanel.SetActive(true);
            quitPopup.SetActive(popup);
            for (int i = 0; i < optionPages.Length; i++)
                optionPages[i].SetActive(i == page);
            SelectSection(page);
        }
#endif
    }
}
