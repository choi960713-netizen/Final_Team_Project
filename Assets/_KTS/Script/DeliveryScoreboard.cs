using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace KTS
{
    // 배송별 스냅샷을 보관한다. 다른 메뉴 사용 중이거나 이전 보고서를 읽는 동안에는 순서대로 대기한다.
    internal sealed class DeliveryScoreboard
    {
        private readonly struct Score
        {
            internal readonly int id, team, personal;
            internal int Total => team + personal;
            internal Score(int id, int team, int personal)
            {
                this.id = id;
                this.team = team;
                this.personal = personal;
            }
        }

        private readonly Queue<(int number, int money, int count, int points, int percent, int bonus, Score[] scores, int local)> pending = new();
        private static DeliveryScoreboard active;
        internal static bool IsOpen => active != null;
        private int lastNumber;
        private GameObject root;
        private RectTransform panel;
        private TMP_FontAsset font;
        private CursorLockMode previousLock;
        private bool previousVisible;

        private static readonly Color32 Gold = new(235, 198, 111, 255);
        private static readonly Color32 Mint = new(139, 210, 168, 255);
        private static readonly Color32 White = new(242, 241, 232, 255);
        private static readonly Color32 Muted = new(183, 196, 190, 255);
        private static readonly Color32 Line = new(66, 79, 73, 255);
        private static readonly Color32 Ink = new(27, 34, 32, 255);

        internal void Enqueue(int number, int money, int count, int points, int percent, int bonus, int[] rows, int local)
        {
            if (number <= lastNumber || rows == null || rows.Length % 3 != 0) return;
            lastNumber = number;
            var scores = new List<Score>();
            for (int i = 0; i < rows.Length; i += 3)
                scores.Add(new Score(rows[i], rows[i + 1], rows[i + 2]));
            pending.Enqueue((number, money, count, points, percent, bonus, scores.OrderByDescending(s => s.Total).ThenBy(s => s.id).ToArray(), local));
        }

        internal void ShowNext(TMP_FontAsset source)
        {
            if (pending.Count == 0 || IsOpen || DocumentInventory.IsOpen || GameOptionManager.IsOpen || EmoteMenu.IsOpen ||
                CharacterCabinet.IsOpen || NetworkManager.IsQuitting || Application.isBatchMode) return;

            var report = pending.Dequeue();
            font = source;
            var scores = report.scores;
            int height = 462 + 76 * scores.Length;
            root = new GameObject("DeliveryReport", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(960, 940);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            var shade = Box(root.transform, "Backdrop", new Color(0, 0, 0, 0.66f), 0, 0, 0, 0);
            shade.raycastTarget = true;
            shade.rectTransform.anchorMin = Vector2.zero;
            shade.rectTransform.anchorMax = Vector2.one;
            panel = Box(root.transform, "Report", Ink, 0, 0, 800, height).rectTransform;
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0.5f, 0.5f);
            Box(panel, "Accent", Gold, 0, 0, 800, 4);
            Label("배송 완료", 32, 24, 736, 44, 34, Gold, TextAlignmentOptions.Center);
            Label($"수상한 이삿짐 센터   /   제{report.number}차 배송 보고서", 32, 72, 736, 30, 19, Muted, TextAlignmentOptions.Center);
            Rule(122);
            string revenueLabel = report.percent > 0
                ? $"팀 배송 수익  (+{report.percent}%  {report.bonus:N0}원 포함)"
                : "팀 배송 수익";
            Label(revenueLabel, 32, 140, 350, 28, 18, Muted);
            Label($"{report.money:N0}원", 32, 171, 350, 42, 30, Mint);
            Label($"배송한 이삿짐  ({report.points}점)", 420, 140, 348, 28, 18, Muted);
            Label($"{report.count:N0}개", 420, 171, 348, 42, 30, White);
            Rule(230);

            int best = scores.Length == 0 ? 0 : scores[0].Total;
            var leaders = scores.Where(s => s.Total == best).Select(s => $"Player {s.id}").ToArray();
            Label(leaders.Length > 1 && best > 0 ? "공동 우수 사원" : "이번 배송 우수 사원", 32, 245, 500, 28, 18, Gold);
            Label(best > 0 ? string.Join("  /  ", leaders) : "해당 없음", 32, 275, 555, 34, 23, White);
            Label($"{best:N0} XP", 590, 269, 178, 40, 24, Gold, TextAlignmentOptions.Right);

            int y = 325;
            foreach (var score in scores)
            {
                bool mine = score.id == report.local;
                Label($"Player {score.id}" + (mine ? "  (나)" : ""), 32, y, 380, 34, 22, mine ? Mint : White);
                Label($"+{score.Total:N0} XP", 420, y, 348, 34, 22, White, TextAlignmentOptions.Right);
                Box(panel, "Track", Line, 32, y + 45, 736, 7);
                if (score.Total > 0) Box(panel, "Score", Mint, 32, y + 45, 736f * score.Total / best, 7);
                y += 76;
            }

            Rule(y);
            var me = scores.FirstOrDefault(s => s.id == report.local);
            Label("나의 획득 경험치", 32, y + 14, 240, 34, 19, Muted);
            Label($"팀 +{me.team:N0} XP     개인 기여 +{me.personal:N0} XP", 275, y + 14, 493, 34, 20, Gold, TextAlignmentOptions.Right);
            var face = Box(panel, "Close", Gold, 270, y + 62, 260, 52);
            face.raycastTarget = true;
            var button = face.gameObject.AddComponent<Button>();
            button.targetGraphic = face;
            button.onClick.AddListener(Close);
            Label("닫기", 270, y + 62, 260, 52, 23, Ink, TextAlignmentOptions.Center);

            previousLock = Cursor.lockState;
            previousVisible = Cursor.visible;
            active = this;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void Rule(int y) => Box(panel, "Divider", Line, 32, y, 736, 1);

        private static void Place(RectTransform rect, Transform parent, float x, float y, float width, float height)
        {
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.up;
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
        }

        private static Image Box(Transform parent, string name, Color color, float x, float y, float width, float height)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            Place(image.rectTransform, parent, x, y, width, height);
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private void Label(string value, int x, int y, int width, int height, int size, Color color,
            TextAlignmentOptions alignment = TextAlignmentOptions.Left)
        {
            var text = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            Place(text.rectTransform, panel, x, y, width, height);
            if (font != null) text.font = font;
            text.text = value;
            text.alignment = alignment;
            text.color = color;
            text.enableAutoSizing = true;
            text.fontSizeMax = size;
            text.fontSizeMin = 12;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.raycastTarget = false;
        }

        private void Close()
        {
            if (active != this) return;
            active = null;
            Cursor.lockState = previousLock;
            Cursor.visible = previousVisible;
            if (root != null)
            {
                root.SetActive(false);
                Object.Destroy(root);
            }
        }

        internal void Clear()
        {
            Close();
            pending.Clear();
            lastNumber = 0;
        }
    }
}
