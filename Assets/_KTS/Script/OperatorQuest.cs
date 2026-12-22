using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KTS
{
    [System.Serializable]
    public sealed class OperatorQuest
    {
        public enum Objective
        {
            [InspectorName("전체 이삿짐 배송")] All,
            [InspectorName("소형 배송")] Small,
            [InspectorName("중형 배송")] Medium,
            [InspectorName("대형 배송")] Large,
            [InspectorName("배송 성공 횟수")] Trips,
            [InspectorName("배송 수익 (보너스 포함)")] Revenue
        }

        [Header("팀 의뢰 설정")]
        [InspectorName("의뢰 제목")] public string title = "첫 배송";
        [InspectorName("목표 종류")] public Objective objective;
        [InspectorName("목표 수치"), Min(1)] public int target = 3;
        [InspectorName("목표 문구"), Tooltip("비우면 자동 표시합니다. 예시: 큰 가구 옮기기. 진행 수치는 자동으로 붙습니다.")]
        public string objectiveText;

        [Header("오퍼레이터 대사  ·  {target} 목표 / {count} 진행 / {left} 남은 수치")]
        [InspectorName("수락 전"), TextArea(2, 5)] public string offer = "저택에서 이삿짐을 가져와 트럭으로 보내 주세요. 여러 번 나눠 보내도 돼요.";
        [InspectorName("진행 중"), TextArea(2, 5)] public string progress = "트럭에 짐을 싣고 배송을 보내면 제가 수량을 확인할게요.";
        [InspectorName("목표 달성"), TextArea(2, 5)] public string ready = "요청한 짐이 모두 도착했어요. 제게 돌아와 보고해 주세요.";
        [InspectorName("보고 완료"), TextArea(2, 5)] public string complete = "배송 확인했어요. 다들 고생 많았어요!";
        internal int Goal => Mathf.Max(1, target);

        internal string Dialogue(string line, int count) => (line ?? "").Replace("{target}", Goal.ToString("N0"))
            .Replace("{count}", count.ToString("N0")).Replace("{left}", Mathf.Max(0, Goal - count).ToString("N0"));

        internal string Summary(int count)
        {
            string label = string.IsNullOrWhiteSpace(objectiveText) ? objective switch
            {
                Objective.Small => "소형 이삿짐 배송",
                Objective.Medium => "중형 이삿짐 배송",
                Objective.Large => "대형 이삿짐 배송",
                Objective.Trips => "배송 성공",
                Objective.Revenue => "배송 수익",
                _ => "이삿짐 배송"
            } : objectiveText;
            string unit = objective == Objective.Trips ? "회" : objective == Objective.Revenue ? "원" : "개";
            return $"{label}  {count:N0} / {Goal:N0}{unit}";
        }

        internal int Advance(int count, int total, int small, int medium, int large, int earned)
        {
            int amount = objective switch
            {
                Objective.Small => small,
                Objective.Medium => medium,
                Objective.Large => large,
                Objective.Trips => 1,
                Objective.Revenue => earned,
                _ => total
            };
            return count + Mathf.Clamp(amount, 0, Goal - count);
        }
    }

    // InteractionCanvas의 폰트와 해상도 설정을 공유한다. 입력을 가로채지 않는다.
    internal sealed class OperatorDialogue
    {
        private RectTransform panel;
        private TMP_Text heading, body, footer;
        private TruckDelivery source;
        private int lastIndex, lastCount;
        private bool lastActive;
        private float until;
        private string noticeTitle, noticeBody, noticeFooter;
        private bool showingNotice;

        private void Build(TMP_Text sample)
        {
            var go = new GameObject("OperatorDialogue", typeof(RectTransform), typeof(Image));
            panel = (RectTransform)go.transform;
            panel.SetParent(sample.canvas.transform, false);
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0.5f, 1f);
            panel.anchoredPosition = new Vector2(0, -32);
            panel.sizeDelta = new Vector2(Mathf.Min(860f, ((RectTransform)panel.parent).rect.width * 0.7f), 178f);
            var background = go.GetComponent<Image>();
            background.color = new Color(0.045f, 0.065f, 0.078f, 0.95f);
            background.raycastTarget = false;
            heading = Label("Speaker", sample, 12, 38, 26, new Color32(249, 207, 125, 255));
            body = Label("Dialogue", sample, 50, 76, 28, Color.white);
            footer = Label("Objective", sample, 126, 38, 23, new Color32(154, 231, 201, 255));
        }

        private TMP_Text Label(string name, TMP_Text sample, float top, float height, float size, Color color)
        {
            var t = new GameObject(name, typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
            var r = t.rectTransform;
            r.SetParent(panel, false);
            r.anchorMin = new Vector2(0, 1);
            r.anchorMax = Vector2.one;
            r.offsetMin = new Vector2(24, -top - height);
            r.offsetMax = new Vector2(-24, -top);
            t.font = sample.font;
            t.fontSize = t.fontSizeMax = size;
            t.fontSizeMin = 16;
            t.enableAutoSizing = true;
            t.color = color;
            t.alignment = TextAlignmentOptions.Center;
            t.raycastTarget = false;
            return t;
        }

        internal void Hide()
        {
            if (panel && panel.gameObject.activeSelf) panel.gameObject.SetActive(false);
        }

        internal void Refresh(TruckDelivery truck, TMP_Text sample, bool looking)
        {
            if (!truck || !truck.Object || !truck.Object.IsValid || !truck.HasOperator)
            {
                Hide();
                return;
            }

            int index = truck.QuestIndex;
            int count = truck.QuestCount;
            bool active = truck.QuestActive;
            var quest = truck.CurrentQuest;
            bool changed = source != truck || index != lastIndex || active != lastActive || count != lastCount;
            if (source != truck)
            {
                source = truck;
                until = 0;
            }
            else if (index != lastIndex || active != lastActive || count != lastCount)
            {
                // 정산 화면이 열려 있으면 닫힌 뒤에 알림을 시작한다.
                var done = index > lastIndex ? truck.QuestAt(index - 1) : null;
                if (done != null || active && quest != null)
                {
                    var q = done ?? quest;
                    noticeTitle = q.title;
                    noticeBody = q.Dialogue(done != null ? q.complete : count >= q.Goal ? q.ready : q.progress,
                        done != null ? q.Goal : count);
                    noticeFooter = done != null ? "팀 의뢰 완료" : q.Summary(count);
                    until = Time.unscaledTime + 4f;
                }
            }
            lastIndex = index;
            lastActive = active;
            lastCount = count;
            bool notice = Time.unscaledTime < until && (!looking || !active);
            if (!looking && !notice) { Hide(); return; }
            if (!panel) Build(sample);
            if (panel.gameObject.activeSelf && !changed && showingNotice == notice) return;
            showingNotice = notice;
            if (!panel.gameObject.activeSelf) panel.gameObject.SetActive(true);
            heading.text = "오퍼레이터   |   " + (notice ? noticeTitle : quest?.title ?? "업무 종료");
            body.text = notice ? noticeBody : quest == null ? "오늘 맡길 일은 모두 끝났어요." :
                quest.Dialogue(!active ? quest.offer : count >= quest.Goal ? quest.ready : quest.progress, count);
            footer.text = notice ? noticeFooter : quest == null ? "모든 의뢰 완료" :
                quest.Summary(count) + (!active ? "     [E] 팀 의뢰 수락" :
                    count >= quest.Goal ? "     [E] 완료 보고" : "     진행 중");
        }
    }
}
