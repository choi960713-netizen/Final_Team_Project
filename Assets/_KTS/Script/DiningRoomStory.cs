using Fusion;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace KTS
{
    [RequireComponent(typeof(StoryQuestManager))]
    public sealed class DiningRoomStory : NetworkBehaviour
    {
        [SerializeField] private CarryableItem table;
        [SerializeField] private CarryableItem drawer;
        [SerializeField, Min(.01f)] private float tableTop = .62f;
        [SerializeField, Range(.2f, .45f)] private float spacing = .34f;
        [SerializeField, TextArea(2, 4)] private string clue;
        [Tooltip("빈 줄로 날짜별 페이지를 구분합니다. 각 페이지의 첫 줄은 제목입니다.")]
        [SerializeField, TextArea(6, 20)] private string diaryText;
        [SerializeField, Min(4)] private float readSeconds = 18;

        // Three decimal digits, from table local +X to -X (viewed from the sofa).
        private const int Answer = 123;
        private static readonly string[] Names = { "", "포크", "접시", "나이프" };
        [Networked] private int Layout { get; set; }
        [Networked] private NetworkObject EditorPlayer { get; set; }
        [Networked] private int Pick { get; set; }
        [Networked] private TickTimer SelectionTimer { get; set; }
        private StoryQuestManager story;
        [SerializeField] private Transform shakingSurface;
        private Transform[] dishes;
        private int shownLayout, shownPick;
        private bool ready;
        private bool receivedDrawerState;

        // StoryQuestManager also emits onState during live play. Let PlaySolved animate
        // those transitions and snap only on initial sync or reset.
        public void RestoreDrawer(bool solved)
        {
            if ((!receivedDrawerState || !solved) && TryGetComponent(out MJS.DiningHallHorror fx))
                fx.StateSolved(solved);
            receivedDrawerState = true;
        }
        private bool Active => story.IsComplete("Maid.Return");
        private bool Solved => story.IsComplete("Dining.Solved");
        internal bool Read => story.IsComplete("Dining.Diary");
        internal float ReadUntil { get; private set; }
        internal string Diary => diaryText;
        internal float Duration => readSeconds;

        internal static DiningRoomStory For(NetworkRunner runner)
        {
            var manager = StoryQuestManager.For(runner);
            return manager && manager.TryGetComponent(out DiningRoomStory room) && room.ready ? room : null;
        }

        public override void Spawned()
        {
            story = GetComponent<StoryQuestManager>();
            ready = table && drawer && table != drawer;
            if (!ready) { Debug.LogError("하인 전실 식탁과 서랍장을 연결하세요.", this); return; }
            ReadUntil = SolvedUntil = 0;
            if (HasStateAuthority) Layout = 312;
            table.ReservedForStory = !Read;
            drawer.ReservedForStory = !Read;
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (ready && table) table.ReservedForStory = false;
            if (ready && drawer) drawer.ReservedForStory = false;
            receivedDrawerState = false;
            ready = false;
            RemoveDishes();
        }

        private void ClearPick()
        {
            Pick = 0;
            EditorPlayer = null;
            SelectionTimer = default;
        }

        public override void FixedUpdateNetwork()
        {
            if (!ready || !HasStateAuthority || Pick == 0) return;
            if (Solved || !EditorPlayer || DeathView.Eliminated(EditorPlayer) ||
                SelectionTimer.ExpiredOrNotRunning(Runner)) ClearPick();
        }

        private int Slot(Vector3 point) => Mathf.Clamp(1 - Mathf.RoundToInt(
            table.transform.InverseTransformPoint(point).x / spacing), 0, 2);
        private static int Place(int slot) => slot == 0 ? 100 : slot == 1 ? 10 : 1;
        private int Dish(int slot) => Layout / Place(slot) % 10;

        internal string Prompt(RaycastHit hit, PlayerInteraction player)
        {
            var item = hit.collider.GetComponentInParent<CarryableItem>();
            if (!item || Read) return null;
            if (item == drawer) return Solved ? "[E] 하인의 일기장 읽기" : "서랍이 잠겨 있다";
            if (item != table || Layout == 0) return null;
            if (Solved) return "서랍이 열렸다. 하인 전실의 높은 서랍장을 조사하자";
            if (!Active) return "아직 식사를 준비할 때가 아니다";
            if (Pick != 0 && EditorPlayer != player.Object) return "팀원이 식기를 배치하고 있다";
            int slot = Slot(hit.point);
            string action = Pick == 0 ? "선택" : Pick == slot + 1 ? "선택 취소" : "자리 바꾸기";
            return $"{clue}\n[E] {Names[Dish(slot)]} {action}";
        }

        internal bool Use(RaycastHit hit, PlayerInteraction player)
        {
            if (!HasStateAuthority || player.HeldItem || player.Shelter || DeathView.Eliminated(player) ||
                Prompt(hit, player) == null) return false;
            if (!Active) return true;
            if (hit.collider.GetComponentInParent<CarryableItem>() == drawer)
            {
                if (Solved && story.TrySignal("Dining.Diary", player.gameObject))
                {
                    drawer.ReservedForStory = false;
                    if (table) table.ReservedForStory = false;
                    RPC_OpenDiary();
                }
                return true;
            }
            if (Solved) return true;
            if (!story.IsComplete("Dining.Start")) story.TrySignal("Dining.Start", player.gameObject);
            int slot = Slot(hit.point);
            if (Pick == 0)
            {
                EditorPlayer = player.Object;
                Pick = slot + 1;
                SelectionTimer = TickTimer.CreateFromSeconds(Runner, 8);
                return true;
            }
            if (EditorPlayer != player.Object) return true;
            int first = Pick - 1;
            ClearPick();
            if (first == slot) return true;
            int next = Layout + (Dish(slot) - Dish(first)) * (Place(first) - Place(slot));
            if (next == Answer)
            {
                if (!story.TrySignal("Dining.Solved", player.gameObject)) return true;
                RPC_Solved();
            }
            Layout = next;
            return true;
        }

        internal float SolvedUntil { get; private set; }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_Solved() => SolvedUntil = Time.unscaledTime + 5;

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_OpenDiary() => ReadUntil = Time.unscaledTime + readSeconds;

        public override void Render()
        {
            if (!ready || !story.IsReady) return;
            if (Read && drawer) drawer.ReservedForStory = false;
            if (Read && table) table.ReservedForStory = false;
            if (!table || !Active || Read || table.IsCarried || Layout == 0)
            {
                RemoveDishes();
                return;
            }
            if (dishes == null) BuildDishes();
            int layout = Solved ? Answer : Layout;
            if (shownLayout == layout && shownPick == Pick) return;
            shownLayout = layout;
            shownPick = Pick;
            for (int i = 0; i < 3; i++)
            {
                int id = layout / Place(i) % 10;
                dishes[id].localPosition = new Vector3((1 - i) * spacing, tableTop + (Pick == i + 1 ? .09f : 0), 0);
            }
        }

        private void RemoveDishes()
        {
            if (dishes == null) return;
            foreach (var dish in dishes) if (dish) Destroy(dish.gameObject);
            dishes = null;
            shownLayout = 0;
        }

        private void BuildDishes()
        {
            dishes = new Transform[4];
            for (int i = 1; i <= 3; i++)
            {
                dishes[i] = new GameObject(Names[i]).transform;
                dishes[i].SetParent(shakingSurface ? shakingSurface : table.transform, false);
            }
            // Visuals only. The existing table collider handles all aiming.
            void Part(int id, float x, float z, float w, float length, float height = .012f)
            {
                var part = GameObject.CreatePrimitive(id == 2 ? PrimitiveType.Cylinder : PrimitiveType.Cube);
                part.GetComponent<Collider>().enabled = false;
                Destroy(part.GetComponent<Collider>());
                part.transform.SetParent(dishes[id], false);
                part.transform.localPosition = new Vector3(x, height / 2, z);
                part.transform.localScale = new Vector3(w, id == 2 ? height / 2 : height, length);
                var tint = new MaterialPropertyBlock();
                var color = id == 2 ? new Color(.93f,.84f,.65f) : new Color(.68f,.75f,.8f);
                tint.SetColor("_BaseColor", color);
                tint.SetColor("_Color", color);
                part.GetComponent<Renderer>().SetPropertyBlock(tint);
            }
            Part(2, 0, 0, .33f, .33f, .025f);
            Part(1, 0, .055f, .032f, .24f);
            Part(1, 0, -.065f, .10f, .04f);
            for (int i = 0; i < 4; i++) Part(1, -.042f + i * .028f, -.125f, .015f, .09f);
            Part(3, 0, .09f, .042f, .17f, .026f);
            Part(3, .014f, -.09f, .07f, .19f);
        }
    }

    internal sealed class DiningRoomHUD
    {
        private RectTransform panel;
        private TMP_Text title, body, hint;
        private DiningRoomStory source;
        private float seen, until, ledgerSeen, noticeSeen;
        private bool ledgerOpen;
        private string displayedDiary;

        internal static string FormatDiary(string raw, string accent = "#F0C67C")
        {
            var entries = (raw ?? "").Replace("\r", "").Split(
                new[] { "\n\n" }, System.StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < entries.Length; i++)
            {
                string entry = entries[i].Trim().Replace("<", "<noparse><</noparse>");
                int end = entry.IndexOf('\n');
                entries[i] = end < 0 ? entry :
                    "<color=" + accent + "><b>" + entry.Substring(0, end) + "</b></color>" + entry.Substring(end);
            }
            return string.Join("<page>", entries);
        }

        private int page;

        internal void Hide()
        {
            if (panel) panel.gameObject.SetActive(false);
        }

        internal void DismissPreview(DiningRoomStory room, ButlerRoomStory butler)
        {
            source = room;
            seen = room ? room.ReadUntil : 0;
            ledgerSeen = butler ? butler.ReadUntil : 0;
            until = 0;
            Hide();
        }

        internal void Refresh(DiningRoomStory room, ButlerRoomStory butler, TMP_Text sample)
        {
            if (source != room)
            {
                source = room;
                seen = until = ledgerSeen = noticeSeen = 0;
                ledgerOpen = false;
            }
            if (!room) { Hide(); return; }
            float now = Time.unscaledTime;
            if (room.ReadUntil > seen)
            {
                ledgerOpen = false;
                seen = room.ReadUntil;
                until = seen;
                page = 1;
            }
            if (butler && butler.ReadUntil > ledgerSeen)
            {
                ledgerOpen = true;
                until = ledgerSeen = butler.ReadUntil;
                page = 1;
            }
            if (butler && butler.NoticeUntil > noticeSeen)
            {
                noticeSeen = butler.NoticeUntil;
                until = 0;
            }
            bool reading = now < until && (!ledgerOpen || butler);
            bool keyNotice = butler && now < butler.NoticeUntil;
            if (!reading && !keyNotice && (room.Read || now >= room.SolvedUntil)) { Hide(); return; }
            if (!panel)
            {
                panel = new GameObject("Last Meal", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
                panel.SetParent(sample.canvas.transform, false);
                panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(.5f, 1);
                panel.anchoredPosition = new Vector2(0, -48);
                var bg = panel.GetComponent<Image>();
                bg.color = new Color32(29, 24, 20, 245);
                bg.raycastTarget = false;
                var gold = new Color32(240, 198, 124, 255);
                title = OperatorDialogue.Label(panel, "Heading", sample, 14, 40, 28, gold);
                body = OperatorDialogue.Label(panel, "Diary", sample, 70, 282, 25, new Color32(249, 235, 208, 255));
                body.alignment = TextAlignmentOptions.TopLeft;
                body.enableAutoSizing = false;
                body.richText = true;
                body.overflowMode = TextOverflowModes.Page;
                hint = OperatorDialogue.Label(panel, "Controls", sample, 358, 36, 21, gold);
            }
            panel.gameObject.SetActive(true);
            panel.sizeDelta = new Vector2(800, reading ? 410 : 72);
            title.text = reading ? (ledgerOpen ? "집사의 비밀 장부" : "하인의 일기장") :
                keyNotice ? butler.Notice : "식기를 모두 맞췄다. 하인 전실의 높은 서랍장을 조사하자.";
            body.gameObject.SetActive(reading);
            hint.gameObject.SetActive(reading);
            if (!reading) return;
            string document = ledgerOpen ? butler.Ledger : room.Diary;
            if (displayedDiary != document || body.textInfo.pageCount == 0)
            {
                displayedDiary = document;
                body.text = FormatDiary(displayedDiary);
                body.ForceMeshUpdate();
            }
            int pages = Mathf.Max(1, body.textInfo.pageCount);
            page = Mathf.Clamp(page, 1, pages);
            if (pages > 1 && Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame)
            {
                page = page % pages + 1;
                until = now + (ledgerOpen ? butler.Duration : room.Duration);
            }
            body.pageToDisplay = page;
            hint.text = (pages > 1 ? $"[우클릭] {(page == pages ? "첫 장" : "다음 장")}   {page}/{pages}     " : "") +
                "[" + GameKeys.Name(Binding.Inventory) + "] 문서 보관함";
        }
    }
}
