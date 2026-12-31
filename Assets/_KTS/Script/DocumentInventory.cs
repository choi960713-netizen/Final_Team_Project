using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace KTS
{
    // 획득 여부는 팀 스토리 상태에서 읽고, 선택 문서와 페이지는 로컬에서만 관리한다.
    internal sealed class DocumentInventory
    {
        private static DocumentInventory active;
        internal static bool IsOpen => active != null && active.root && active.root.activeSelf;
        private static readonly string[] Titles = { "메이드의 메모", "하인의 일기장", "집사의 비밀 장부" };
        private static readonly Color Gold = new Color32(236, 193, 121, 255);
        private static readonly Color Ink = new Color32(49, 39, 32, 255);
        private static readonly Color Muted = new Color32(177, 170, 151, 255);
        private readonly string[] texts = new string[3];
        private readonly Button[] tabs = new Button[3];
        private readonly TMP_Text[] labels = new TMP_Text[3];
        private GameObject root;
        private TMP_Text heading, content, counter, pageLabel, help;
        private Button previous, next;
        private int selected, page, pages;
        private bool closeRequested;
        private CursorLockMode priorLock;
        private bool priorVisible;
        private NetworkRunner owner;
        private ulong storyVersion;

        internal void Tick(NetworkRunner runner, TMP_Text sample, bool allowed)
        {
            var keys = Keyboard.current;
            bool toggle = keys != null && GameKeys.Down(Binding.Inventory);
            if (active != this)
            {
                if (!toggle || IsOpen || !allowed || !Application.isFocused ||
                    Cursor.lockState != CursorLockMode.Locked) return;
                if (!root) Build(sample);
                owner = runner;
                active = this;
                priorLock = Cursor.lockState;
                priorVisible = Cursor.visible;
                root.SetActive(true);
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                ShowDocuments();
                return;
            }

            if (!allowed || !root || owner != runner || toggle || closeRequested ||
                (keys != null && keys.escapeKey.wasPressedThisFrame))
            {
                Close();
                return;
            }
            if (!Application.isFocused) return;
            if (selected == -2)
            {
                if (Time.unscaledTime >= refreshItemsAt &&
                    (Mouse.current == null || !Mouse.current.leftButton.isPressed)) RefreshItems();
                return;
            }
            var story = StoryQuestManager.For(owner);
            if ((story ? story.Version : 0UL) != storyVersion) Refresh();
            if (Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame)
                Turn(1);
        }

        private Button itemTab, drop;
        private readonly Button[] itemRows = new Button[8];
        private readonly Button[] recipients = new Button[3];
        private readonly NetworkId[] targets = new NetworkId[3];
        private int chosen = -1, revision;
        private float refreshItemsAt;

        private void OpenItems()
        {
            selected = -2;
            chosen = -1;
            foreach (var button in tabs) button.gameObject.SetActive(false);
            previous.gameObject.SetActive(false);
            next.gameObject.SetActive(false);
            pageLabel.text = "";
            help.text = "";
            itemTab.image.color = Gold;
            itemTab.GetComponentInChildren<TMP_Text>().color = Ink;
            RefreshItems();
        }

        private void RefreshItems()
        {
            refreshItemsAt = Time.unscaledTime + .2f;
            var story = StoryQuestManager.For(owner);
            NetworkObject me = null;
            if (owner && owner.IsRunning) owner.TryGetPlayerObject(owner.LocalPlayer, out me);
            int count = 0, first = -1;
            for (int i = 0; i < itemRows.Length; i++)
            {
                bool mine = story && story.OwnsFloorItem(me, (FloorItem)i);
                itemRows[i].gameObject.SetActive(mine);
                if (!mine) continue;
                itemRows[i].GetComponentInChildren<TMP_Text>().text = story.ItemName(i);
                if (first < 0) first = i;
                ((RectTransform)itemRows[i].transform).anchoredPosition = new Vector2(28, -209 - 48 * count++);
            }
            if (chosen < 0 || !itemRows[chosen].gameObject.activeSelf) chosen = first;
            counter.text = $"내 퀘스트 아이템   {count}개";
            pageLabel.text = story ? story.FloorProgress : "";
            int visible = 0;
            drop.gameObject.SetActive(chosen >= 0);
            if (chosen < 0) heading.text = "퀘스트 아이템";
            else
            {
                revision = story.ItemRevision(chosen);
                heading.text = story.ItemName(chosen);
                for (int i = 0; i < itemRows.Length; i++)
                    itemRows[i].image.color = i == chosen ? new Color32(121, 83, 43, 255) : Ink;
                foreach (var id in owner.ActivePlayers)
                {
                    if (visible >= recipients.Length || !owner.TryGetPlayerObject(id, out var other) ||
                        !story.CanGiveFloorItem(me, other)) continue;
                    targets[visible] = other.Id;
                    var button = recipients[visible++];
                    button.gameObject.SetActive(true);
                    button.GetComponentInChildren<TMP_Text>().text = $"Player {id.PlayerId}에게 전달";
                }
            }
            for (int i = visible; i < recipients.Length; i++) recipients[i].gameObject.SetActive(false);
            content.alignment = TextAlignmentOptions.Center;
            content.pageToDisplay = 1;
            content.text = chosen < 0 ? "현재 소지한 퀘스트 아이템이 없습니다." :
                visible == 0 ? "전달하려면 팀원 가까이 다가가세요.\n내려놓은 물건은 다시 주울 수 있습니다." :
                "아래에서 전달할 팀원을 선택하세요.";
        }

        private void SendItem(NetworkId target)
        {
            if (selected != -2 || chosen < 0 || !owner || !owner.IsRunning ||
                !owner.TryGetPlayerObject(owner.LocalPlayer, out var me) || !me || !me.IsValid) return;
            me.GetComponent<PlayerInteraction>().RPC_MoveFloorItem(chosen, revision, target);
        }

        private void ShowDocuments()
        {
            pageLabel.text = "";
            itemTab.GetComponentInChildren<TMP_Text>().text = "퀘스트 아이템";
            itemTab.image.color = Ink;
            itemTab.GetComponentInChildren<TMP_Text>().color = Color.white;
            foreach (var row in itemRows) row.gameObject.SetActive(false);
            foreach (var button in recipients) button.gameObject.SetActive(false);
            drop.gameObject.SetActive(false);
            selected = -1;
            Refresh();
        }

        private void Close()
        {
            if (active != this) return;
            active = null;
            closeRequested = false;
            if (root) root.SetActive(false);
            if (owner && owner.IsRunning && !NetworkManager.IsQuitting)
            {
                Cursor.lockState = priorLock;
                Cursor.visible = priorVisible;
            }
            owner = null;
        }

        internal void Dispose()
        {
            Close();
            if (root) Object.Destroy(root);
            root = null;
        }

        private void Refresh()
        {
            var story = StoryQuestManager.For(owner);
            storyVersion = story ? story.Version : 0UL;
            var maid = MaidRoomStory.For(owner);
            var dining = DiningRoomStory.For(owner);
            var butler = ButlerRoomStory.For(owner);
            texts[0] = maid && story && story.IsComplete("Maid.Note") ? maid.Memo : null;
            texts[1] = dining && dining.Read ? dining.Diary : null;
            texts[2] = butler && butler.LedgerRead ? butler.Ledger : null;
            int count = 0, latest = -1;
            for (int i = 0; i < texts.Length; i++)
            {
                bool found = texts[i] != null;
                tabs[i].gameObject.SetActive(found);
                if (!found) continue;
                latest = i;
                ((RectTransform)tabs[i].transform).anchoredPosition = new Vector2(28, -209 - count * 86);
                count++;
            }
            counter.text = $"수집한 문서   {count} / {texts.Length}";
            if (selected < 0 || texts[selected] == null) Select(latest);
        }

        private void Select(int index)
        {
            selected = index;
            for (int i = 0; i < tabs.Length; i++)
            {
                tabs[i].image.color = index == i ? Gold : new Color32(52, 54, 50, 255);
                labels[i].color = index == i ? Ink : Color.white;
            }
            heading.text = index < 0 ? "비어 있는 기록함" : Titles[index];
            content.alignment = index < 0 ? TextAlignmentOptions.Center : TextAlignmentOptions.TopLeft;
            content.text = index < 0 ? "저택에서 메모나 일기장을 조사하면\n이곳에서 다시 읽을 수 있습니다." :
                DiningRoomHUD.FormatDiary(texts[index], "#844724");
            content.pageToDisplay = 1;
            content.ForceMeshUpdate();
            pages = Mathf.Max(1, content.textInfo.pageCount);
            page = 1;
            Turn(0);
        }

        private void Turn(int delta)
        {
            page = (page - 1 + delta + pages) % pages + 1;
            content.pageToDisplay = page;
            previous.gameObject.SetActive(pages > 1);
            next.gameObject.SetActive(pages > 1);
            pageLabel.text = selected < 0 ? "" : $"{page}  /  {pages}";
            help.text = pages == 1 ? "" : page == pages ? "마우스 우클릭으로 첫 장" : "마우스 우클릭으로 다음 장";
        }

        private static Image Box(Transform parent, string name, float x, float y, float w, float h, Color color)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            var rect = image.rectTransform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(w, h);
            image.color = color;
            return image;
        }

        private void Build(TMP_Text font)
        {
            root = new GameObject("DocumentInventory", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 31990;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1440, 900);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            var dim = Box(root.transform, "Backdrop", 0, 0, 0, 0, new Color(0, 0, 0, .72f)).rectTransform;
            dim.anchorMin = Vector2.zero;
            dim.anchorMax = Vector2.one;
            var panel = Box(dim, "Archive", 0, 0, 1136, 704, new Color32(27, 31, 29, 255)).rectTransform;
            panel.anchorMin = panel.anchorMax = panel.pivot = Vector2.one * .5f;
            var paper = Box(panel, "Paper", 334, 22, 780, 660, new Color32(236, 224, 198, 255)).rectTransform;

            TMP_Text Label(RectTransform parent, string name, string text, float top, float h, float size, Color color)
            {
                var label = OperatorDialogue.Label(parent, name, font, top, h, size, color);
                label.text = text;
                return label;
            }
            Button ButtonAt(RectTransform parent, string text, int x, int y, int w, int h, Color color,
                UnityEngine.Events.UnityAction click)
            {
                var face = Box(parent, text, x, y, w, h, color);
                var button = face.gameObject.AddComponent<Button>();
                button.targetGraphic = face;
                button.navigation = new Navigation { mode = Navigation.Mode.None };
                button.onClick.AddListener(click);
                Label(face.rectTransform, "Label", text, 0, h, 23, Color.white);
                return button;
            }

            var left = Box(panel, "Index", 0, 0, 334, 704, Color.clear).rectTransform;
            Label(left, "Title", "문서 보관함", 33, 48, 34, Gold);
            counter = Label(left, "Count", "", 86, 30, 20, Muted);
            Box(left, "Line", 28, 127, 278, 1, Muted);
            itemTab = ButtonAt(left, "퀘스트 아이템", 28, 143, 278, 50, Ink, () =>
            {
                if (selected == -2) ShowDocuments();
                else OpenItems();
                itemTab.GetComponentInChildren<TMP_Text>().text = selected == -2 ? "문서로 돌아가기" : "퀘스트 아이템";
            });
            for (int i = 0; i < itemRows.Length; i++)
            {
                int item = i;
                itemRows[i] = ButtonAt(left, StoryQuestManager.FloorNames[i], 28, 209, 278, 43, Ink,
                    () => { chosen = item; RefreshItems(); });
            }
            drop = ButtonAt(paper, "내려놓기", 548, 585, 185, 48, Ink, () => SendItem(default));
            for (int i = 0; i < recipients.Length; i++)
            {
                int row = i;
                recipients[i] = ButtonAt(paper, "전달", 52 + i * 230, 480, 216, 54, Ink,
                    () => SendItem(targets[row]));
            }
            for (int i = 0; i < tabs.Length; i++)
            {
                int id = i;
                tabs[i] = ButtonAt(left, Titles[i], 28, 148, 278, 72, Ink, () => Select(id));
                labels[i] = tabs[i].GetComponentInChildren<TMP_Text>();
            }
            help = Label(left, "Controls", "", 564, 38, 18, Muted);
            ButtonAt(left, "닫기   [ESC]", 28, 616, 278, 58, new Color32(86, 75, 59, 255), () => closeRequested = true);
            heading = Label(paper, "Title", "", 27, 56, 33, Ink);
            Box(paper, "Rule", 46, 98, 688, 2, new Color32(167, 139, 99, 255));
            content = Label(paper, "Text", "", 126, 435, 25, Ink);
            content.rectTransform.offsetMin += Vector2.right * 24;
            content.rectTransform.offsetMax -= Vector2.right * 24;
            content.enableAutoSizing = false;
            content.richText = true;
            content.overflowMode = TextOverflowModes.Page;
            pageLabel = Label(paper, "Page", "", 585, 48, 21, Ink);
            previous = ButtonAt(paper, "이전 장", 46, 585, 148, 48, Ink, () => Turn(-1));
            next = ButtonAt(paper, "다음 장", 586, 585, 148, 48, Ink, () => Turn(1));
        }
    }
}
