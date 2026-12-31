using Fusion;
using TMPro;
using UnityEngine.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace KTS
{
    [DefaultExecutionOrder(100)]
    public class InteractionHUD : MonoBehaviour
    {
        [Header("UI References")]
        [SerializeField] private TMP_Text crosshair;
        [SerializeField] private TMP_Text itemInfoText;
        [SerializeField] private TMP_Text interactionText;

        [Header("Interaction Settings")]
        [SerializeField] private float interactionDistance = 2.5f;
        [SerializeField] private LayerMask interactionMask = ~0;

        private NetworkRunner runner;
        private PlayerInteraction playerInteraction;
        private Camera mainCamera;
        private ItemOutline currentOutline;
        private TMP_Text questItemLabel;
        private TMP_Text rescueNotice;
        private CarryableItem inspectedItem;
        private HoldProgressRing boardRing;
        private bool showBoardProgress;
        private readonly OperatorDialogue dialogue = new();
        private readonly DiningRoomHUD diningHUD = new();
        private readonly DocumentInventory documents = new();
        private readonly MaidRoomHUD maidHUD = new();
        private readonly StoryQuestHUD storyHUD = new();
        private bool lookingAtOperator;
        private TMP_Text boyText;
        private Image boyPanel;

        private void UpdateBoyDialogue(bool available)
        {
            string message = null;
            if (available && !lookingAtOperator && StoryQuestManager.For(runner) is StoryQuestManager story)
                message = story.BoyMessage(playerInteraction, InteractionRay(), interactionDistance);
            if (string.IsNullOrEmpty(message))
            {
                if (boyPanel) boyPanel.gameObject.SetActive(false);
                return;
            }
            if (!boyPanel)
            {
                boyPanel = new GameObject("BoyDialogue", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                boyPanel.raycastTarget = false;
                boyPanel.color = new Color32(22, 29, 31, 243);
                var rect = boyPanel.rectTransform;
                rect.SetParent(interactionText.canvas.transform, false);
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, 1f);
                rect.anchoredPosition = new Vector2(0, -32);
                boyText = OperatorDialogue.Label(rect, "Request", interactionText, 10, 132, 25, new Color32(245, 225, 186, 255));
            }
            boyPanel.gameObject.SetActive(true);
            float height = message.Contains("\n") ? 158 : 64;
            float width = ((RectTransform)boyPanel.rectTransform.parent).rect.width;
            boyPanel.rectTransform.sizeDelta = new Vector2(Mathf.Min(890, width * .74f), height);
            boyText.rectTransform.offsetMin = new Vector2(24, 10 - height);
            boyText.text = GameKeys.Prompt(message);
        }

        private void ShowBoards(EntranceBarricade boards, Collider plank, Vector3 hit)
        {
            SetOutline(plank.GetComponent<ItemOutline>());
            int index = boards.IndexOf(plank);
            if (itemInfoText) itemInfoText.text = "";
            if (!boards.InReach(index, playerInteraction.transform.position, hit))
            {
                interactionText.text = "판자 정면으로 가까이 다가가세요";
                return;
            }
            bool holding = Keyboard.current != null && GameKeys.Held(Binding.Interact);
            float seconds = holding && playerInteraction.HeldPlankIndex == index ? playerInteraction.BoardHoldTime : 0f;
            interactionText.text = seconds > 0f
                ? $"판자 뜯는 중   {Mathf.Max(0f, boards.HoldSeconds - seconds):0.0}초"
                : "[E] 꾹 눌러 판자 뜯기";
            if (seconds <= 0f) return;
            ShowHoldRing(seconds / boards.HoldSeconds);
        }

        private void ShowHoldRing(float progress)
        {
            if (!boardRing)
            {
                var go = new GameObject("Board Hold Gauge", typeof(RectTransform), typeof(CanvasRenderer), typeof(HoldProgressRing));
                boardRing = go.GetComponent<HoldProgressRing>();
                boardRing.raycastTarget = false;
                var rect = boardRing.rectTransform;
                rect.SetParent(crosshair ? crosshair.transform.parent : interactionText.transform.parent, false);
                rect.sizeDelta = new Vector2(106, 106);
                rect.anchoredPosition = Vector2.zero;
            }
            boardRing.SetProgress(progress);
            showBoardProgress = true;
        }

        private EntranceBarricade entrance;
        private GameObject entranceTip;
        private bool entranceShown, statueShown;
        private TMP_Text tipTitle, tipInstructions;
        private float tipRemaining;

        private Color defaultAim;
        private Vector3 aimScale;
        private void Start()
        {
            if (crosshair)
            {
                defaultAim=crosshair.color;
                aimScale=crosshair.transform.localScale;
            }
            foreach (var barrier in FindObjectsByType<EntranceBarricade>(FindObjectsSortMode.None))
                if (barrier.gameObject.scene == gameObject.scene)
                {
                    entrance = barrier;
                    break;
                }
            ClearUI();
        }

        // 각 클라이언트에서 처음 문 앞에 온 순간만 안내한다. 메뉴나 대화 중에는 표시 시간을 보존한다.
        private void UpdateEntranceTip(bool available)
        {
            bool boards = entrance && entrance.NeedsRemoval;
            bool statues = entrance && !boards && available && (!statueShown || tipRemaining > 0f) &&
                entrance.InsideFoyer(playerInteraction.transform.position) && entrance.StatuesBlockPath();
            if (!available || dialogue.IsVisible || (!boards && !statues))
            {
                if (entranceTip && entranceTip.activeSelf) entranceTip.SetActive(false);
                return;
            }
            if (boards && !entranceShown && !entrance.AtEntrance(playerInteraction.transform.position)) return;
            if (!entranceTip)
            {
                entranceTip = new GameObject("EntranceTutorial", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                var rect = (RectTransform)entranceTip.transform;
                rect.SetParent(interactionText.canvas.transform, false);
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 1f);
                rect.anchoredPosition = new Vector2(0, -32);
                rect.sizeDelta = new Vector2(Mathf.Min(840f, ((RectTransform)rect.parent).rect.width * 0.65f), 144f);
                var background = entranceTip.GetComponent<UnityEngine.UI.Image>();
                background.color = new Color(0.045f, 0.065f, 0.078f, 0.95f);
                background.raycastTarget = false;
                tipTitle = OperatorDialogue.Label(rect, "Title", interactionText, 12, 38, 27,
                    new Color32(249, 207, 125, 255));
                tipInstructions = OperatorDialogue.Label(rect, "Instructions", interactionText, 50, 80, 26, Color.white);
            }
            if (statues && !statueShown)
            {
                statueShown = true;
                tipRemaining = 7f;
                tipTitle.text = "동상이 길을 막고 있어요";
                tipInstructions.text = GameKeys.Prompt("안쪽 문 앞의 동상을 옮겨 통로를 만드세요.\n동상 앞에서 <color=#9AE7C9>[E]</color>로 잡고 <color=#9AE7C9>[S]</color>로 뒤로 당기세요.");
            }
            else if (boards && !entranceShown)
            {
                entranceShown = true;
                tipRemaining = 6f;
                tipTitle.text = "저택 입구";
                tipInstructions.text =
                    GameKeys.Prompt("판자를 모두 뜯어야 저택 문을 열 수 있어요.\n판자 가까이 다가가 하나씩 바라보며 <color=#9AE7C9>[E]</color>를 꾹 누르세요.");
            }
            bool visible = tipRemaining > 0f;
            if (entranceTip.activeSelf != visible) entranceTip.SetActive(visible);
            if (visible) tipRemaining -= Time.unscaledDeltaTime;
        }

        private void LateUpdate()
        {
            showBoardProgress = false;
            lookingAtOperator = false;
            inspectedItem = null;
            UpdatePrompt();
            if (interactionText) interactionText.text = GameKeys.Prompt(interactionText.text);
            bool wasReading = DocumentInventory.IsOpen;
            documents.Tick(runner, interactionText, playerInteraction && playerInteraction.Object &&
                playerInteraction.Object.IsValid && runner && runner.IsRunning && interactionText &&
                !DeathView.LocalDead && !playerInteraction.Shelter && !NetworkManager.IsQuitting &&
                !GameOptionManager.IsOpen && !CharacterCabinet.IsOpen && !EmoteMenu.IsOpen && !DeliveryScoreboard.IsOpen);
            if (DocumentInventory.IsOpen)
            {
                if (!wasReading)
                {
                    MaidRoomStory.For(runner)?.DismissPreview();
                    diningHUD.DismissPreview(DiningRoomStory.For(runner), ButlerRoomStory.For(runner));
                }
                ClearUI();
                inspectedItem = null;
                showBoardProgress = false;
            }
            UpdateQuestItemLabel();
            if (crosshair)
            {
                if (!GameOptionManager.ShowAim) crosshair.enabled=false;
                crosshair.color=GameOptionManager.AimColor(defaultAim);
                crosshair.transform.localScale=aimScale*GameOptionManager.AimScale;
            }
            if (interactionText)
                interactionText.text=GameOptionManager.ShowHints ? GameOptionManager.HudColors(interactionText.text) : "";
            if (itemInfoText)
                itemInfoText.text=GameOptionManager.ShowInfo ? GameOptionManager.HudColors(itemInfoText.text) : "";
            bool available = false;
            if (playerInteraction && playerInteraction.Object && playerInteraction.Object.IsValid && runner && runner.IsRunning &&
                !DeathView.LocalDead && Cursor.lockState == CursorLockMode.Locked && interactionText && !playerInteraction.Shelter)
            {
                var truck = playerInteraction.QuestTruck;
                available = Application.isFocused && !GameOptionManager.IsOpen && !CharacterCabinet.IsOpen &&
                    !EmoteMenu.IsOpen && !DeliveryScoreboard.IsOpen;
                if (available)
                {
                    Vector3 feet = playerInteraction.transform.position;
                    dialogue.Refresh(truck, interactionText, lookingAtOperator, entrance && entrance.AtEntrance(feet));
                    if (entrance) entrance.CheckFirstEntry(feet);
                }
                else dialogue.Hide();
                if (available && (GameOptionManager.TrackAlways || GameKeys.Held(Binding.Quest)))
                {
                    dialogue.Track(truck, interactionText);
                    storyHUD.Refresh(StoryQuestManager.For(runner), interactionText);
                }
                else
                {
                    dialogue.HideTracker();
                    storyHUD.Hide();
                }
            }
            else
            {
                dialogue.Hide();
                dialogue.HideTracker();
                storyHUD.Hide();
            }
            if (available) maidHUD.Refresh(MaidRoomStory.For(runner), playerInteraction, interactionText);
            else maidHUD.Hide();
            if (available) diningHUD.Refresh(DiningRoomStory.For(runner), ButlerRoomStory.For(runner), interactionText);
            else diningHUD.Hide();
            UpdateEntranceTip(available && GameOptionManager.ShowTutorial);
            UpdateRescueNotice(available);
            UpdateBoyDialogue(available);
            if (rescueNotice && rescueNotice.enabled) rescueNotice.text = GameKeys.Prompt(rescueNotice.text);
            if (boardRing && boardRing.enabled != showBoardProgress)
                boardRing.enabled = showBoardProgress;
        }

        private void UpdateRescueNotice(bool available)
        {
            var story = available ? StoryQuestManager.For(runner) : null;
            if (!story || !story.MaidVictim || !story.MaidVictim.IsValid || !mainCamera)
            {
                if (rescueNotice) rescueNotice.enabled = false;
                return;
            }

            if (!rescueNotice)
            {
                rescueNotice = OperatorDialogue.Label((RectTransform)interactionText.transform.parent,
                    "CeilingMaidNotice", interactionText, 100, 82, 26, new Color32(255, 210, 129, 255));
                var rect = rescueNotice.rectTransform;
                rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.74f);
                rect.sizeDelta = new Vector2(720, 82);
                rect.anchoredPosition = Vector2.zero;
            }
            rescueNotice.enabled = true;
            if (story.RescuePrompt(playerInteraction, InteractionRay().direction, out var prompt))
            {
                rescueNotice.text = prompt;
                interactionText.text = "";
                SetOutline(null);
                if (story.MaidLightProgress > 0f) ShowHoldRing(story.MaidLightProgress);
            }
            else
            {
                rescueNotice.text = $"Player {story.MaidVictim.InputAuthority.PlayerId} 메이드 습격!  {story.MaidSecondsLeft:0.0}초\n가까이서 [E] 또는 [F] 손전등으로 계속 비추기";
            }
        }

        // The host casts from the eyes even when the local camera is behind the player.
        private Ray InteractionRay()
        {
            if (runner && runner.TryGetComponent(out PlayerInputHandler input))
            {
                var look = input.LookRotation;
                return new Ray(playerInteraction.RescueEye, Quaternion.Euler(look.x, look.y, 0f) * Vector3.forward);
            }
            return new Ray(playerInteraction.RescueEye, mainCamera.transform.forward);
        }

        private void UpdatePrompt()
        {
            if (DeathView.LocalDead || !FindLocalPlayer())
            {
                ClearUI();
                return;
            }

            if (Cursor.lockState != CursorLockMode.Locked)
            {
                ClearUI();
                return;
            }

            using var personalDoor = MaidRoomStory.ForMovement(playerInteraction);
            if (crosshair != null) crosshair.enabled = true;

            // 물건을 잡고 있거나 운반 중인 상태
            if (playerInteraction.Shelter)
            {
                ClearUI();
                if (interactionText) interactionText.text = playerInteraction.Shelter.CanExit ? "[E] 나가기" : "";
                return;
            }
            if (playerInteraction.ActionActive)
            {
                SetOutline(null);
                interactionText.text = playerInteraction.Throwing ? "던지는 중" :
                    playerInteraction.PushReady ? "[W] 밀기  [좌클릭 떼기] 종료" : "다가가는 중";
                return;
            }

            if (playerInteraction.IsCarrying)
            {
                CarryableItem heldItem = playerInteraction.HeldCarryable;
                if (heldItem && heldItem.Size == ItemSize.Small && runner.TryGetComponent(out PlayerInputHandler handler) && handler.AimingThrow)
                {
                    SetOutline(null);
                    ShowItemInfo(heldItem);
                    interactionText.text = handler.ThrowBlocked
                        ? "던질 공간이 부족합니다" : handler.LureHint ?? "[좌클릭 떼기] 던지기";
                    return;
                }
                if (heldItem && heldItem.Size == ItemSize.Small && !heldItem.IsPickingUp &&
                    Physics.Raycast(InteractionRay(),
                        out var boxHit, interactionDistance, interactionMask, QueryTriggerInteraction.Ignore) &&
                    boxHit.collider.GetComponentInParent<PackingBox>() is PackingBox box &&
                    box.Object && box.Object.IsValid)
                {
                    SetOutline(box.GetComponent<ItemOutline>());
                    ShowItemInfo(heldItem);
                    string action = box.Full ? "상자가 가득 찼습니다" : box.Available ? "[E] 상자에 담기" : "상자 이동 중";
                    interactionText.text = $"{action}  ({box.Count}/{box.Capacity})";
                    return;
                }
                SetOutline(null);

                if (heldItem != null)
                {
                    ShowItemInfo(heldItem);
                    if (heldItem.Size == ItemSize.Large)
                    {
                        if (heldItem.IsWaitingForPartner)
                        {
                            interactionText.text = "<color=#FFD966>동료 대기 중 (1/2)</color>\n[E] 잡기 취소";
                        }
                        else if (heldItem.IsSoloDragging && !heldItem.IsPickingUp)
                        {
                            interactionText.text = "[S] 뒤로 끌기  [E] 내려놓기";
                        }
                        else if (heldItem.IsCooperativeCarrying)
                        {
                            interactionText.text = "<color=#66FF99>협동 운반 중 (2/2)</color>\n[E] 내려놓기";
                        }
                        else
                        {
                            interactionText.text = "";
                        }
                    }
                    else
                    {
                        interactionText.text = heldItem.Size == ItemSize.Small && !heldItem.IsPickingUp
                            ? "[E] 내려놓기  [좌클릭 유지] 조준" : "[E] 내려놓기";
                    }
                }

                return;
            }

            // 바라보고 있는 물건 감지
            Ray ray = InteractionRay();
            if (ButlerRoomStory.For(runner) is ButlerRoomStory theft &&
                theft.CanReachKey(playerInteraction, ray, interactionMask))
            {
                SetOutline(null);
                if (itemInfoText) itemInfoText.text = "";
                float progress = Keyboard.current != null && GameKeys.Held(Binding.Interact) ?
                    theft.Progress(playerInteraction) : 0;
                interactionText.text = theft.Busy(playerInteraction) ? "팀원이 열쇠를 훔치는 중" :
                    progress > 0 ? "물품창고 열쇠를 훔치는 중" : "[E] 꾹 눌러 물품창고 열쇠 훔치기";
                if (progress > 0) ShowHoldRing(progress);
                return;
            }

            bool hitSomething = Physics.Raycast(ray, out RaycastHit hit, interactionDistance, interactionMask, QueryTriggerInteraction.Ignore);
            var floor = StoryQuestManager.For(runner);
            int pickup = floor ? floor.AimFloorItem(ray, hitSomething ? Mathf.Min(hit.distance, interactionDistance) : interactionDistance) : -1;
            if (pickup >= 0)
            {
                SetOutline(null);
                itemInfoText.text = "";
                interactionText.text = "[E] " + floor.ItemName(pickup) + " 줍기";
                return;
            }
            if (playerInteraction.QuestTruck is TruckDelivery truck && truck.LookingAtOperator(ray, interactionDistance, hit))
            {
                lookingAtOperator = true;
                SetOutline(null);
                itemInfoText.text = "";
                interactionText.text = "";
                return;
            }
            if (hitSomething)
            {
                if (floor && floor.GateHint(hit.collider, playerInteraction.Object) is string gate)
                {
                    SetOutline(null);
                    itemInfoText.text = "";
                    interactionText.text = gate;
                    return;
                }
                var butler = ButlerRoomStory.For(runner);
                if (!playerInteraction.HeldItem && (MJS.Candle.PromptFor(hit.collider) ??
                    butler?.StorageHint(hit.collider, playerInteraction) ??
                    butler?.Prompt(hit.collider) ??
                    DiningRoomStory.For(runner)?.Prompt(hit, playerInteraction) ??
                    MaidRoomStory.For(runner)?.Prompt(hit.collider, playerInteraction)) is string hint)
                {
                    SetOutline(null);
                    itemInfoText.text = "";
                    interactionText.text = hint;
                    return;
                }
                if (hit.collider.GetComponentInParent<StoryEventTrigger>() is StoryEventTrigger story &&
                    story.CanUse(playerInteraction))
                {
                    SetOutline(null);
                    itemInfoText.text = "";
                    interactionText.text = story.Prompt;
                    return;
                }
                if (hit.collider.GetComponentInParent<EntranceBarricade>() is EntranceBarricade boards)
                {
                    ShowBoards(boards, hit.collider, hit.point);
                    return;
                }
                if (EntranceBarricade.BlocksDoor(hit.collider))
                {
                    SetOutline(null);
                    if (itemInfoText) itemInfoText.text = "";
                    interactionText.text = "판자를 모두 뜯어야 합니다";
                    return;
                }
                var wardrobe = hit.collider.GetComponentInParent<HidingWardrobe>();
                if (wardrobe && wardrobe.InFront(playerInteraction.transform.position))
                {
                    SetOutline(null, wardrobe.Free ? wardrobe : null);
                    if (itemInfoText) itemInfoText.text = "";
                    if (interactionText) interactionText.text = wardrobe.Free ? "[E] 숨기 가능" : "사용 중";
                    return;
                }
                CarryableItem item = hit.collider.GetComponentInParent<CarryableItem>();

                if (item != null && item.Object != null && item.Object.IsValid && !item.IsFalling &&
                    (item.Size == ItemSize.Large ? item.HasLargeSlot : !item.IsCarried))
                {
                    SetOutline(item.GetComponent<ItemOutline>());
                    inspectedItem = item;
                    ShowItemInfo(item);

                    if (floor && floor.BedroomHint(item) is string bedroomHint)
                    {
                        itemInfoText.text = floor.FinalDefaced ? "훼손된 대형 초상화 · 0 G" : "부인의 대형 초상화";
                        interactionText.text = bedroomHint;
                        return;
                    }
                    if (floor && floor.CanCutBedroom(item))
                    {
                        itemInfoText.text = "부인의 대형 초상화\n" + itemInfoText.text;
                        float duration = floor.BedroomCutDuration;
                        interactionText.text = playerInteraction.CuttingRoom == -1
                            ? $"[X] 훼손 중  {playerInteraction.CuttingSeconds:0.0} / {duration:0.#}초"
                            : floor.OwnsFloorItem(playerInteraction.Object, FloorItem.CarvingTool)
                                ? $"[E] 원본 운반  [X 유지] 훼손 ({duration:0.#}초)"
                                : "[E] 원본 운반  ·  훼손하려면 조각용 나이프 필요";
                        return;
                    }
                    if (floor && floor.PendingPortrait(item))
                    {
                        itemInfoText.text = $"<color=#FFD379>목표 초상화 · {item.PortraitRoom}번 방</color>\n" + itemInfoText.text;
                        if (playerInteraction.CuttingRoom == item.PortraitRoom)
                            interactionText.text = $"[X] 훼손 중  {playerInteraction.CuttingSeconds / floor.CutDuration:P0}";
                        else
                            interactionText.text = floor.OwnsFloorItem(playerInteraction.Object, FloorItem.CarvingTool)
                                ? $"[E] 원본 운반  [X 유지] 훼손 ({floor.CutDuration:0.#}초)"
                                : "[E] 원본 운반  ·  훼손하려면 조각용 나이프 필요";
                        return;
                    }

                    if (item.Size == ItemSize.Large)
                    {
                        if (!item.CanGrip(playerInteraction.Object, out var face, out _))
                        {
                            interactionText.text = face == LargeCarryGrip.GripEnd.None
                                ? (item.Carrier ? "가까이 이동 후 [E] 운반 합류" : "가까이 이동 후 [E] 잡기")
                                : "동료와 조금 떨어진 후 [E] 운반 합류";
                        }
                        else if (item.Carrier != null)
                        {
                            interactionText.text = "<color=#66FF99>동료 운반 중 (1/2)</color>\n[E] 운반 합류";
                        }
                        else
                        {
                            interactionText.text = "[E] 잡기  [좌클릭 유지 + W] 밀기";
                        }
                    }
                    else
                    {
                        interactionText.text = item.CanPush ? "[E] 들기  [좌클릭 유지 + W] 밀기" : "[E] 들기";
                    }
                    return;
                }
            }

            // 상호작용할 물건이 없는 상태
            SetOutline(null);

            itemInfoText.text = "";
            interactionText.text = "";
        }

        private bool FindLocalPlayer()
        {
            if (runner == null) runner = FindFirstObjectByType<NetworkRunner>();
            if (runner == null || !runner.IsRunning) return false;

            if (mainCamera == null) mainCamera = Camera.main;
            if (mainCamera == null) return false;

            if (playerInteraction != null && playerInteraction.Object != null && playerInteraction.Object.IsValid)
                return true;

            if (!runner.TryGetPlayerObject(runner.LocalPlayer, out NetworkObject player))
                return false;

            if (player == null || !player.IsValid) return false;

            playerInteraction = player.GetComponent<PlayerInteraction>();

            return playerInteraction != null;
        }

        // 시선으로 선택된 물건만 표시한다. 운반 중 고정 정보, 일반 짐, 반출 완료 물건은 제외한다.
        private void UpdateQuestItemLabel()
        {
            string label = null;
            if (inspectedItem && itemInfoText && StoryQuestManager.For(runner) is StoryQuestManager story)
                label = story.East.RequiredLabel(story, inspectedItem);
            if (label == null)
            {
                if (questItemLabel && questItemLabel.enabled) questItemLabel.enabled = false;
                return;
            }

            if (!questItemLabel)
                questItemLabel = OperatorDialogue.Label(itemInfoText.rectTransform, "QuestItemLabel",
                    itemInfoText, -42, 36, 26, new Color32(255, 213, 103, 255));
            if (questItemLabel.text != label) questItemLabel.text = label;
            if (!questItemLabel.enabled) questItemLabel.enabled = true;
        }

        private void ShowItemInfo(CarryableItem item)
        {
            if (item.Container)
            {
                var box = item.Container;
                itemInfoText.text = $"포장 상자  ({box.Count}/{box.Capacity})\n내용물 가치 {box.ContentsValue:N0} G";
                return;
            }
            string sizeName = item.Size switch
            {
                ItemSize.Small => "소형",
                ItemSize.Medium => "중형",
                ItemSize.Large => "대형",
                _ => ""
            };

            int durabilityPercent = Mathf.RoundToInt(item.DurabilityRatio * 100f);

            string durabilityColor = durabilityPercent > 60 ? "#66FF99" :
                                     durabilityPercent > 30 ? "#FFD966" : "#FF6666";

            string status = item.IsBroken ? " (파손)" : "";

            string treasure = ButlerRoomStory.For(runner)?.IsValuable(item) == true ?
                "<color=#FFD36A>[귀중품]</color> " : "";
            if (item.PantryType != PantryKind.None)
                treasure = item.PantryType == PantryKind.CursedSack ?
                    "<color=#FF8877>[저주]</color> " : "<color=#FFD36A>[고가품]</color> ";
            if (item.PantryType == PantryKind.CursedSack && item.IsCarried)
                status += $" <color=#FF8877>속도 {item.CurseSpeed * 100f:0}%</color>";
            itemInfoText.text = $"{treasure}{item.ItemName} ({sizeName}){status}\n" +
                                $"무게 : {item.Weight:0.#}kg | 가치 : {item.Value} G\n" +
                                $"<color={durabilityColor}>내구도 : {durabilityPercent}%</color>";
        }

        [SerializeField, Range(0f, .3f)] private float wardrobeBrightness = .04f;
        private HidingWardrobe focusedWardrobe;
        private static readonly int HoverBoost = Shader.PropertyToID("_WardrobeHoverBoost");
        private readonly System.Collections.Generic.List<MeshRenderer> wardrobeParts = new();
        private readonly System.Collections.Generic.List<MaterialPropertyBlock> originals = new();
        private MaterialPropertyBlock tempBlock;

        // 로컬 조준 대상의 본체와 양쪽 문만 강조하고 이전 속성을 복구한다.
        private void FocusWardrobe(HidingWardrobe next)
        {
            if (ReferenceEquals(focusedWardrobe, next)) return;
            for (int i = 0; i < wardrobeParts.Count; i++)
                if (wardrobeParts[i])
                    wardrobeParts[i].SetPropertyBlock(originals[i].isEmpty ? null : originals[i]);
            wardrobeParts.Clear();
            focusedWardrobe = next;
            if (!next) return;
            next.GetComponentsInChildren<MeshRenderer>(true, wardrobeParts);
            tempBlock ??= new MaterialPropertyBlock();
            for (int i = 0; i < wardrobeParts.Count; i++)
            {
                if (i == originals.Count) originals.Add(new MaterialPropertyBlock());
                var part = wardrobeParts[i];
                part.GetPropertyBlock(originals[i]);
                part.GetPropertyBlock(tempBlock);
                tempBlock.SetFloat(HoverBoost, wardrobeBrightness);
                part.SetPropertyBlock(tempBlock);
            }
        }

        private void SetOutline(ItemOutline nextOutline, HidingWardrobe wardrobe = null)
        {
            if (!GameOptionManager.ShowLines) { nextOutline=null; wardrobe=null; }
            FocusWardrobe(wardrobe);
            if (currentOutline == nextOutline)
            {
                if (currentOutline) currentOutline.RefreshTint();
                return;
            }

            if (currentOutline != null)
                currentOutline.SetOutline(false);

            currentOutline = nextOutline;

            if (currentOutline != null)
                currentOutline.SetOutline(true);
        }

        private void ClearUI()
        {
            SetOutline(null);

            if (crosshair != null) crosshair.enabled = false;
            if (itemInfoText != null) itemInfoText.text = "";
            if (interactionText != null) interactionText.text = "";
        }

        private void OnDisable()
        {
            if (boyPanel) boyPanel.gameObject.SetActive(false);
            documents.Dispose();
            if (rescueNotice) rescueNotice.enabled = false;
            if (questItemLabel) questItemLabel.enabled = false;
            diningHUD.Hide();
            maidHUD.Hide();
            dialogue.Hide();
            dialogue.HideTracker();
            storyHUD.Hide();
            if (entranceTip) entranceTip.SetActive(false);
            if (boardRing) boardRing.enabled = false;
            ClearUI();
        }
    }
}
