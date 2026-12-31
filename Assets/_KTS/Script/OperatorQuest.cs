using System.Collections.Generic;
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
            [InspectorName("배송 수익 (보너스 포함)")] Revenue,
            [InspectorName("특정 오브젝트 배송")] Specific
        }

        [Header("팀 의뢰 설정")]
        [InspectorName("의뢰 제목")] public string title = "첫 배송";
        [InspectorName("목표 종류")] public Objective objective;
        [InspectorName("목표 수치"), Min(1)] public int target = 3;
        [InspectorName("목표 문구"), Tooltip("비우면 자동 표시합니다. 예시: 큰 가구 옮기기. 진행 수치는 자동으로 붙습니다.")]
        public string objectiveText;

        [System.Serializable]
        public sealed class Requirement
        {
            [InspectorName("배송 오브젝트")] public CarryableItem item;
            [InspectorName("필요 개수"), Min(1)] public int quantity = 1;
            [InspectorName("표시 이름 (선택)")] public string displayName;
            [InspectorName("같이 인정할 다른 모델 (선택)")] public CarryableItem[] alternatives;
            internal string Label { get; private set; }
            internal void CacheLabel() => Label = string.IsNullOrWhiteSpace(displayName) ? item.ItemName : displayName;
        }

        public const int MaxRequirements = 8;
        [InspectorName("특정 배송 목록"), Tooltip("특정 오브젝트 배송 전용. 최대 8개 항목을 모두 채워야 완료됩니다. 목표 수치는 무시합니다.")]
        public Requirement[] requirements = System.Array.Empty<Requirement>();
        internal bool Specific => objective == Objective.Specific;
        private Dictionary<(ItemSize, string), int> slots;
        private int requiredTotal;
        internal bool Configured => !Specific || requiredTotal > 0;

        // 씬에 놓인 원본이 먼저 배송되어 Despawn되더라도 종류와 표시 이름을 유지한다.
        private static string Key(string name) => (name ?? "").Replace("_", "").Replace(" ", "").ToUpperInvariant();

        internal bool Prepare()
        {
            if (!Specific) return true;
            requiredTotal = 0;
            if (requirements == null || requirements.Length == 0 || requirements.Length > MaxRequirements) return false;
            slots = new();
            long total = 0;
            for (int i = 0; i < requirements.Length; ++i)
            {
                var row = requirements[i];
                if (row == null || row.quantity < 1 || !Register(row.item, i)) return false;
                row.CacheLabel();
                if (row.alternatives != null)
                    foreach (var other in row.alternatives)
                        if (!Register(other, i)) return false;
                total += row.quantity;
            }
            if (total > int.MaxValue) return false;
            requiredTotal = (int)total;
            return true;
        }

        private bool Register(CarryableItem item, int index)
        {
            if (!item || item.GetComponent<PackingBox>()) return false;
            string name = Key(item.ItemName);
            return name.Length > 0 && slots.TryAdd((item.Size, name), index);
        }

        internal bool TrySlot(ItemSize size, string name, out int index) =>
            slots.TryGetValue((size, Key(name)), out index);

        internal string Checklist(TruckDelivery truck, bool compact)
        {
            if (!Configured) return "배송 목록 설정을 확인하세요";
            var lines = new System.Text.StringBuilder();
            for (int i = 0; i < requirements.Length; ++i)
            {
                if (i > 0) lines.Append(compact && i % 2 != 0 ? "   /   " : "\n");
                var row = requirements[i];
                lines.Append(row.Label).Append("  ").Append(truck.RequirementCount(i)).Append('/').Append(row.quantity);
            }
            return lines.ToString();
        }

        [Header("완료 보고 보상")]
        [InspectorName("팀 보상금 (원)"), Min(0), Tooltip("팀 자금에 한 번 지급합니다. 배송 수익에는 포함되지 않습니다.")]
        public int rewardMoney;
        [InspectorName("1인당 경험치 (XP)"), Min(0), Tooltip("보고 시 접속 중인 팀원마다 지급합니다.")]
        public int rewardXP;

        internal int Money => Mathf.Max(0, rewardMoney);
        internal int XP => Mathf.Max(0, rewardXP);

        internal string RewardText()
        {
            string money = Money > 0 ? $"팀 자금 +{Money:N0}원" : "";
            string xp = XP > 0 ? $"1인당 +{XP:N0} XP" : "";
            return money + (Money > 0 && XP > 0 ? "   /   " : "") + xp;
        }

        [Header("오퍼레이터 대사  ·  {target} 목표 / {count} 진행 / {left} 남은 수치")]
        [InspectorName("수락 전"), TextArea(2, 5)] public string offer = "저택에서 이삿짐을 가져와 트럭으로 보내 주세요. 여러 번 나눠 보내도 돼요.";
        [InspectorName("진행 중"), TextArea(2, 5)] public string progress = "트럭에 짐을 싣고 배송을 보내면 제가 수량을 확인할게요.";
        [InspectorName("목표 달성"), TextArea(2, 5)] public string ready = "요청한 짐이 모두 도착했어요. 제게 돌아와 보고해 주세요.";
        [InspectorName("보고 완료"), TextArea(2, 5)] public string complete = "배송 확인했어요. 다들 고생 많았어요!";
        internal int Goal => Specific ? requiredTotal : Mathf.Max(1, target);

        internal string Dialogue(string line, int count) => (line ?? "").Replace("{target}", Goal.ToString("N0"))
            .Replace("{count}", count.ToString("N0")).Replace("{left}", Mathf.Max(0, Goal - count).ToString("N0"));

        internal string ObjectiveLabel => string.IsNullOrWhiteSpace(objectiveText) ? objective switch
            {
                Objective.Specific => "지정 이삿짐 배송",
                Objective.Small => "소형 이삿짐 배송",
                Objective.Medium => "중형 이삿짐 배송",
                Objective.Large => "대형 이삿짐 배송",
                Objective.Trips => "배송 성공",
                Objective.Revenue => "배송 수익",
                _ => "이삿짐 배송"
            } : objectiveText;

        internal string Summary(int count)
        {
            string unit = objective == Objective.Trips ? "회" : objective == Objective.Revenue ? "원" : "개";
            return $"{ObjectiveLabel}  {count:N0} / {Goal:N0}{unit}";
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
            heading = Label(panel, "Speaker", sample, 12, 38, 26, new Color32(249, 207, 125, 255));
            body = Label(panel, "Dialogue", sample, 50, 76, 28, Color.white);
            footer = Label(panel, "Objective", sample, 126, 38, 23, new Color32(154, 231, 201, 255));
        }

        internal bool IsVisible => panel && panel.gameObject.activeInHierarchy;

        internal static TMP_Text Label(RectTransform panel, string name, TMP_Text sample, float top, float height, float size, Color color)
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

        private RectTransform tracker;
        private TMP_Text trackerTitle, objective, progress;
        private OperatorQuest displayed;
        private int displayedCount;

        internal void HideTracker()
        {
            if (tracker && tracker.gameObject.activeSelf) tracker.gameObject.SetActive(false);
        }

        internal void Track(TruckDelivery truck, TMP_Text sample)
        {
            if (!truck || !truck.Object || !truck.Object.IsValid || !truck.QuestActive || truck.CurrentQuest == null)
            {
                HideTracker();
                return;
            }

            if (!tracker)
            {
                var go = new GameObject("QuestTracker", typeof(RectTransform), typeof(Image));
                tracker = (RectTransform)go.transform;
                tracker.SetParent(sample.canvas.transform, false);
                tracker.anchorMin = tracker.anchorMax = tracker.pivot = Vector2.one;
                tracker.sizeDelta = new Vector2(410f, 166f);
                var background = go.GetComponent<Image>();
                background.color = new Color(0.045f, 0.065f, 0.078f, 0.95f);
                background.raycastTarget = false;
                trackerTitle = Label(tracker, "Title", sample, 10, 36, 25, new Color32(249, 207, 125, 255));
                objective = Label(tracker, "Objective", sample, 46, 62, 23, Color.white);
                progress = Label(tracker, "Progress", sample, 111, 42, 26, new Color32(154, 231, 201, 255));
                progress.textWrappingMode = TextWrappingModes.NoWrap;
                displayed = null;
            }

            // 트럭 단말기 앞에서는 우측 상단의 배송 정보 아래에 배치한다.
            tracker.anchoredPosition = new Vector2(-32f, truck.TruckPanelVisible ? -338f : -32f);
            if (!tracker.gameObject.activeSelf) tracker.gameObject.SetActive(true);
            var quest = truck.CurrentQuest;
            int count = truck.QuestCount;
            if (displayed == quest && displayedCount == count) return;
            displayed = quest;
            displayedCount = count;
            trackerTitle.text = quest.title;
            int extra = quest.Specific ? 32 * (quest.requirements.Length - 1) : 0;
            tracker.sizeDelta = new Vector2(410f, 166f + extra);
            objective.rectTransform.offsetMin = new Vector2(24, -108 - extra);
            progress.rectTransform.anchoredPosition = new Vector2(0, -132 - extra);
            objective.text = quest.Specific ? quest.ObjectiveLabel + "\n" + quest.Checklist(truck, false) : quest.ObjectiveLabel;
            string state = count >= quest.Goal ? "오퍼레이터에게 보고" : "진행 중";
            progress.text = $"{state}    {count:N0}/{quest.Goal:N0}";
        }

        internal void Hide()
        {
            if (panel && panel.gameObject.activeSelf) panel.gameObject.SetActive(false);
        }

        private bool calledPlayer;
        private string lastFloorOffer;
        private bool floorNotice, clueShown;
        private FloorStage previousFloor;

        internal void Refresh(TruckDelivery truck, TMP_Text sample, bool looking, bool atEntrance)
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
                calledPlayer = false;
                until = 0;
            }
            else if (index != lastIndex || active != lastActive || count != lastCount)
            {
                // 정산 화면이 열려 있으면 닫힌 뒤에 알림을 시작한다.
                var done = index > lastIndex ? truck.QuestAt(index - 1) : null;
                if (done != null || active && quest != null)
                {
                    floorNotice = false;
                    var q = done ?? quest;
                    noticeTitle = q.title;
                    noticeBody = q.Dialogue(done != null ? q.complete : count >= q.Goal ? q.ready : q.progress,
                        done != null ? q.Goal : count);
                    noticeFooter = done != null ? ("팀 의뢰 완료    " + q.RewardText()).TrimEnd() : q.Summary(count);
                    until = Time.unscaledTime + 4f;
                }
            }
            lastIndex = index;
            lastActive = active;
            lastCount = count;
            // 팀이 첫 의뢰를 받지 않은 상태로 정문에 도착하면 개인별로 한 번만 안내한다.
            if (!calledPlayer && !looking && atEntrance && !active && index == 0)
            {
                calledPlayer = true;
                noticeTitle = "잠깐만요!";
                noticeBody = "아직 의뢰를 안 받으셨어요! 저택에 들어가기 전에 제게 돌아와 주세요.";
                noticeFooter = "오퍼레이터에게 가까이 가서 바라본 뒤 [E] 의뢰 수락";
                until = Time.unscaledTime + 5f;
                changed = true;
            }
            var floor = StoryQuestManager.For(truck.Runner);
            string offer = looking && floor ? floor.FloorOffer(truck) : null;
            bool clue = floor && floor.BasementClue;
            var stage = floor ? floor.SecondFloorStage : FloorStage.Inactive;
            changed |= offer != lastFloorOffer;
            if (looking && floor && ((clue && !clueShown) ||
                (stage == FloorStage.Entry && previousFloor == FloorStage.Inactive) ||
                (stage == FloorStage.MasterRoom && previousFloor == FloorStage.FindMasterKey && floor.FinalLoaded)))
            {
                floorNotice = true;
                noticeTitle = clue ? "저택의 비밀" : "추가 의뢰";
                noticeBody = clue ? "지하실 문을 열려면 집사의 허리춤에 있는 열쇠 꾸러미를 확인하세요." :
                    stage == FloorStage.Entry ? "동관 계단의 양문을 열고 2층 하인 숙소 1에서 락픽을 찾으세요." :
                    "대형 초상화에 붙어 있던 주인의 방 열쇠를 받았습니다.";
                noticeFooter = clue ? "지하실 단서 획득" : GameKeys.Prompt("[I] 퀘스트 아이템 확인");
                until = Time.unscaledTime + 4f;
                changed = true;
            }
            clueShown = clue;
            previousFloor = stage;
            lastFloorOffer = offer;
            if (looking && !active && index == 0) until = 0f;
            bool notice = Time.unscaledTime < until && (!looking || !active || floorNotice);
            if (!looking && !notice) { Hide(); return; }
            if (!panel) Build(sample);
            else if (panel.gameObject.activeSelf && !changed && showingNotice == notice) return;
            showingNotice = notice;
            if (!panel.gameObject.activeSelf) panel.gameObject.SetActive(true);
            if (offer != null)
            {
                panel.sizeDelta = new Vector2(panel.sizeDelta.x, 178f);
                footer.rectTransform.offsetMin = new Vector2(24, -164);
                heading.text = "오퍼레이터   |   추가 의뢰";
                body.text = stage == FloorStage.Inactive ? "2층에 추가 작업이 있어요. 출입 열쇠를 받아 가세요." :
                    stage == FloorStage.FindMasterKey ? "배송된 초상화 뒤에서 저택 주인의 방 열쇠를 찾았어요." : "쪽지를 전부 찾으셨군요. 지하실 이야기를 들려드릴게요.";
                footer.text = GameKeys.Prompt("[E] " + offer);
                return;
            }
            heading.text = "오퍼레이터   |   " + (notice ? noticeTitle : quest?.title ?? "업무 종료");
            if (!notice && quest != null && (quest.Money > 0 || quest.XP > 0))
                heading.text += "     |     " + quest.RewardText();
            body.text = notice ? noticeBody : quest == null ? "오늘 맡길 일은 모두 끝났어요." :
                quest.Dialogue(!active ? quest.offer : count >= quest.Goal ? quest.ready : quest.progress, count);
            int extra = !notice && quest != null && quest.Specific && quest.Configured
                ? (quest.requirements.Length - 1) / 2 * 30 : 0;
            panel.sizeDelta = new Vector2(panel.sizeDelta.x, 178f + extra);
            footer.rectTransform.offsetMin = new Vector2(24, -164 - extra);
            if (!notice && quest != null && quest.Specific && !quest.Configured)
            {
                footer.text = "배송 목록 설정을 확인하세요";
                return;
            }
            footer.text = GameKeys.Prompt(notice ? noticeFooter : quest == null ? "모든 의뢰 완료" :
                (quest.Specific ? quest.Checklist(truck, true) : quest.Summary(count)) + (!active ? "     [E] 팀 의뢰 수락" :
                    count >= quest.Goal ? "     [E] 완료 보고" : "     진행 중"));
        }
    }
}
