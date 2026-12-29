using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KTS
{
    internal sealed class StoryQuestHUD
    {
        private RectTransform panel;
        private TMP_Text body;
        private StoryQuestManager source;
        private ulong version;
        private bool emerging;

        internal void Hide()
        {
            if (panel && panel.gameObject.activeSelf) panel.gameObject.SetActive(false);
        }

        internal void Refresh(StoryQuestManager story, TMP_Text sample)
        {
            if (!story || !story.IsReady) { Hide(); return; }
            if (panel && panel.gameObject.activeSelf && source == story && version == story.Version &&
                emerging == story.LadyEmerging) return;
            emerging = story.LadyEmerging;
            source = story;
            version = story.Version;
            var text = new StringBuilder();
            int lines = 0;
            foreach (var q in story.Quests)
            {
                if (!story.IsComplete(q.start)) continue;
                int count = 0;
                while (count < q.steps.Length && story.IsComplete(q.steps[count].eventId)) count++;
                if (count == q.steps.Length) continue;
                if (lines > 0) text.AppendLine();
                bool finalLady = q == story.East.route && q.steps[count].eventId is
                    EastWingStory.Return or EastWingStory.Ambush or EastWingStory.Escape;
                bool chef = q == story.East.route && q.steps[count].eventId == EastWingStory.Hall;
                text.Append("<color=#F9CF7D>").Append(q.optional ? "[선택] " : "[필수] ")
                    .Append(finalLady ? "동관 · 그만 좀 쳐먹어" : chef ? "동관 · 공포의 요리장" :
                        q == story.East.route && q.steps[count].eventId == EastWingStory.Pantry ?
                        "동관 · 천장의 메이드" :
                        q == story.East.route && q.steps[count].eventId == EastWingStory.Exit ?
                        "동관 · 욕심쟁이 우후훗" : q.title)
                    .Append("   ").Append(count).Append('/').Append(q.steps.Length).AppendLine("</color>");
                if (q == story.East.route && q.steps[count].eventId == EastWingStory.Exit)
                {
                    text.AppendLine("포대자루는 들수록 느려지고,");
                    text.AppendLine("내려놓으면 비명이 울립니다.");
                    lines += 2;
                }
                if (finalLady && story.LadyActive)
                {
                    text.AppendLine(emerging ? "식탁 아래에서 무언가 움직입니다…" : "귀부인의 추격을 피하세요!");
                    lines++;
                }
                text.Append(q.steps[count].text);
                lines += 3;
                if (chef && !string.IsNullOrWhiteSpace(story.Kitchen.objective))
                {
                    text.AppendLine().Append(story.Kitchen.objective);
                    lines += 2;
                }
            }
            if (story.East.enabled && story.IsComplete(EastWingStory.Dining) && !story.IsComplete(EastWingStory.Complete))
            {
                if (lines > 0) text.AppendLine();
                text.AppendLine("<color=#F9CF7D>[필수] 동관 이삿짐</color>");
                text.AppendLine(story.East.CargoLine(story, true));
                text.Append(story.East.CargoLine(story, false));
                lines += 4;
            }
            if (lines == 0) { Hide(); return; }
            if (!panel)
            {
                var go = new GameObject("StoryQuestTracker", typeof(RectTransform), typeof(Image));
                panel = (RectTransform)go.transform;
                panel.SetParent(sample.canvas.transform, false);
                panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0, 0.5f);
                panel.anchoredPosition = new Vector2(32, 0);
                var bg = go.GetComponent<Image>();
                bg.color = new Color(0.045f, 0.065f, 0.078f, 0.95f);
                bg.raycastTarget = false;
                body = OperatorDialogue.Label(panel, "Story", sample, 16, 100, 24, Color.white);
                body.alignment = TextAlignmentOptions.MidlineLeft;
                body.rectTransform.anchorMin = Vector2.zero;
                body.rectTransform.offsetMin = new Vector2(22, 16);
            }
            panel.sizeDelta = new Vector2(416, Mathf.Min(500, 36 + 34 * lines));
            body.text = text.ToString();
            panel.gameObject.SetActive(true);
        }
    }
}
