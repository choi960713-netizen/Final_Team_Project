using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DefaultExecutionOrder(1000)]
public class CSW_GameClearUI : MonoBehaviour
{
    [System.Serializable]
    public class EndingData
    {
        // Inspector에서 엔딩을 구분하기 위한 이름 (화면에는 출력하지 않음)
        public string endingName;
        public Sprite image;
        [TextArea(3, 10)] public string message;
    }

    [Header("UI References")]
    [SerializeField] private GameObject dimPanel;
    [SerializeField] private GameObject gameClearText;
    [SerializeField] private GameObject clearImage;
    [SerializeField] private TMP_Text message;
    [SerializeField] private GameObject buttonPanel;
    [SerializeField] private GameObject outMessage;

    [Header("Ending Data")]
    [SerializeField] private List<EndingData> endings = new List<EndingData>();
    [SerializeField, Min(0)] private int selectedEndingIndex = 0;

    [Header("Entry Sequence")]
    [SerializeField] private bool playOnEnable = true;
    [SerializeField, Range(0f, 1f)] private float dimOpacity = 0.85f;
    [SerializeField, Min(0f)] private float dimFadeTime = 0.8f;
    [SerializeField, Min(0f)] private float titleHoldTime = 0.6f;
    [SerializeField, Min(0f)] private float imageFadeTime = 1.2f;
    [SerializeField, Min(0f)] private float beforeTypingDelay = 0.3f;
    [SerializeField, Min(0f)] private float typingInterval = 0.045f;
    [SerializeField, Min(0f)] private float afterTypingDelay = 0.5f;

    [Header("Out Message")]
    [SerializeField, Range(0f, 1f)] private float blinkMinAlpha = 0.15f;
    [SerializeField, Min(0.05f)] private float blinkFadeTime = 1f;

    [Header("Input Lock")]
    [Tooltip("로컬 이동/시점/상호작용 입력 컴포넌트만 연결. NetworkRunner 등은 연결하지 마세요.")]
    [SerializeField] private List<Behaviour> gameplayInputBehaviours = new List<Behaviour>();

    [Header("Exit Sequence")]
    [SerializeField, Min(0f)] private float exitFadeTime = 1f;
    [SerializeField] private UnityEvent onExitFadeFinished = new UnityEvent();

    private CanvasGroup dimGroup;
    private CanvasGroup imageGroup;
    private CanvasGroup outGroup;
    private CanvasGroup exitGroup;
    private bool canExit;
    private bool exiting;

    private GameObject inputBlocker;
    private bool screenInputLocked;
    private CursorLockMode previousCursorLock;
    private bool previousCursorVisible;
    private EventSystem lockedEventSystem;
    private bool previousNavigationEvents;
    private readonly Dictionary<Behaviour, bool> savedInputStates =
        new Dictionary<Behaviour, bool>();

    // 기존 플레이어 입력 코드에서도 이 값으로 입력을 차단할 수 있습니다.
    public bool IsScreenOpen => screenInputLocked;
    public bool CanExit => canExit && !exiting;

    private bool Prepare()
    {
        if (dimPanel == null || gameClearText == null || clearImage == null
            || message == null || buttonPanel == null || outMessage == null)
        {
            Debug.LogError("[GameClearUI] UI References를 모두 연결하세요.", this);
            return false;
        }

        dimGroup = GetGroup(dimPanel);
        imageGroup = GetGroup(clearImage);
        outGroup = GetGroup(outMessage);
        return true;
    }

    private void OnEnable()
    {
        if (!Prepare()) return;
        ResetVisuals();

        if (playOnEnable && ApplySelectedEnding())
            StartCoroutine(EntryRoutine());
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        canExit = false;
        exiting = false;
        ReleaseScreenInput();
    }

    private void LateUpdate()
    {
        if (!screenInputLocked) return;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        if (lockedEventSystem != EventSystem.current)
            LockNavigation();
    }

    private void LockNavigation()
    {
        if (lockedEventSystem != null)
            lockedEventSystem.sendNavigationEvents = previousNavigationEvents;

        lockedEventSystem = EventSystem.current;
        if (lockedEventSystem == null) return;
        previousNavigationEvents = lockedEventSystem.sendNavigationEvents;
        lockedEventSystem.SetSelectedGameObject(null);
        lockedEventSystem.sendNavigationEvents = false;
    }

    private void LockScreenInput()
    {
        if (!screenInputLocked)
        {
            screenInputLocked = true;
            previousCursorLock = Cursor.lockState;
            previousCursorVisible = Cursor.visible;
            LockNavigation();

            foreach (Behaviour input in gameplayInputBehaviours)
                DisableGameplayInput(input);
        }

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (inputBlocker == null)
        {
            inputBlocker = new GameObject("ClearInputBlocker",
                typeof(RectTransform), typeof(Image));
            inputBlocker.transform.SetParent(transform, false);
            RectTransform rect = inputBlocker.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            Image image = inputBlocker.GetComponent<Image>();
            image.color = Color.clear;
            image.canvasRenderer.cullTransparentMesh = false;
            image.raycastTarget = true;
        }

        inputBlocker.SetActive(true);
        inputBlocker.transform.SetAsLastSibling();
    }

    // 런타임에 생성된 로컬 플레이어의 입력 컴포넌트도 등록 가능
    public void RegisterGameplayInput(Behaviour input)
    {
        if (input == null || input == this) return;
        if (!gameplayInputBehaviours.Contains(input))
            gameplayInputBehaviours.Add(input);
        if (screenInputLocked)
            DisableGameplayInput(input);
    }

    private void DisableGameplayInput(Behaviour input)
    {
        if (input == null || input == this || savedInputStates.ContainsKey(input))
            return;

        savedInputStates.Add(input, input.enabled);
        input.enabled = false;
    }

    private void ReleaseScreenInput()
    {
        if (!screenInputLocked) return;
        screenInputLocked = false;

        if (inputBlocker != null)
            inputBlocker.SetActive(false);

        if (lockedEventSystem != null)
            lockedEventSystem.sendNavigationEvents = previousNavigationEvents;
        lockedEventSystem = null;

        foreach (var item in savedInputStates)
            if (item.Key != null)
                item.Key.enabled = item.Value;
        savedInputStates.Clear();

        Cursor.lockState = previousCursorLock;
        Cursor.visible = previousCursorVisible;
    }

    private static CanvasGroup GetGroup(GameObject target)
    {
        CanvasGroup group = target.GetComponent<CanvasGroup>();
        if (group == null) group = target.AddComponent<CanvasGroup>();
        return group;
    }

    private void ResetVisuals()
    {
        canExit = false;
        exiting = false;

        dimGroup.alpha = 0f;
        imageGroup.alpha = 0f;
        outGroup.alpha = 1f;

        dimPanel.SetActive(false);
        gameClearText.SetActive(false);
        clearImage.SetActive(false);
        message.maxVisibleCharacters = 0;
        message.gameObject.SetActive(false);
        buttonPanel.SetActive(false);
        if (buttonPanel.TryGetComponent(out Button button))
            button.interactable = false;
        outMessage.SetActive(false);
        outGroup.blocksRaycasts = false;

        if (exitGroup != null)
        {
            exitGroup.alpha = 0f;
            exitGroup.gameObject.SetActive(false);
        }
    }

    // 게임 클리어 판정 이후 호출할 함수
    [ContextMenu("Test / Play Clear Sequence")]
    public void PlayClearSequence()
    {
        if (!Application.isPlaying) return;

        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true);
            // OnEnable이 이미 연출을 시작한 경우 중복 실행 방지
            if (playOnEnable) return;
        }

        if (!isActiveAndEnabled || !Prepare()) return;

        if (!ApplySelectedEnding()) return;

        StopAllCoroutines();
        ResetVisuals();
        StartCoroutine(EntryRoutine());
    }

    // 게임 클리어 조건에 따라 엔딩을 지정하고 연출 시작
    public void PlayClearSequence(int endingIndex)
    {
        if (!Application.isPlaying) return;

        if (endings == null || endingIndex < 0 || endingIndex >= endings.Count)
        {
            Debug.LogWarning($"[GameClearUI] 존재하지 않는 엔딩: {endingIndex}", this);
            return;
        }

        selectedEndingIndex = endingIndex;
        PlayClearSequence();
    }

    private bool ApplySelectedEnding()
    {
        // 리스트를 채우기 전에는 기존 Inspector의 이미지/메시지로 테스트 가능
        if (endings == null || endings.Count == 0)
            return true;

        if (selectedEndingIndex < 0 || selectedEndingIndex >= endings.Count)
        {
            Debug.LogWarning($"[GameClearUI] 존재하지 않는 엔딩: {selectedEndingIndex}", this);
            return false;
        }

        EndingData ending = endings[selectedEndingIndex];
        Image targetImage = clearImage.GetComponent<Image>();

        if (ending == null || targetImage == null || ending.image == null)
        {
            Debug.LogWarning("[GameClearUI] ClearImage의 Image 컴포넌트와 엔딩 Sprite를 확인하세요.", this);
            return false;
        }

        targetImage.sprite = ending.image;
        message.text = ending.message ?? string.Empty;
        return true;
    }

    private IEnumerator EntryRoutine()
    {
        // 연출 시작부터 UI 입력 차단 및 마우스 표시
        LockScreenInput();

        // 1. 배경이 서서히 어두워짐
        dimPanel.SetActive(true);
        yield return Fade(dimGroup, dimOpacity, dimFadeTime);

        // 2. 클리어 문구, 이후 이미지
        gameClearText.SetActive(true);
        yield return new WaitForSecondsRealtime(titleHoldTime);

        clearImage.SetActive(true);
        yield return Fade(imageGroup, 1f, imageFadeTime);

        // 3. TMP 타자기 효과 (텍스트 내용 및 줄 배치 유지)
        yield return new WaitForSecondsRealtime(beforeTypingDelay);
        message.gameObject.SetActive(true);
        message.maxVisibleCharacters = 0;
        message.ForceMeshUpdate();
        int total = message.textInfo.characterCount;

        if (typingInterval <= 0f)
        {
            message.maxVisibleCharacters = total;
        }
        else
        {
            for (int i = 1; i <= total; i++)
            {
                message.maxVisibleCharacters = i;
                yield return new WaitForSecondsRealtime(typingInterval);
            }
        }

        yield return new WaitForSecondsRealtime(afterTypingDelay);

        // 4. 버튼과 퇴장 문구 표시
        buttonPanel.SetActive(true);
        outMessage.SetActive(true);

        // 클릭 차단막은 버튼 뒤에 유지하여 다른 UI로 클릭이 전달되지 않게 함
        if (inputBlocker != null && buttonPanel.transform.parent == transform)
            inputBlocker.transform.SetSiblingIndex(buttonPanel.transform.GetSiblingIndex());

        if (buttonPanel.TryGetComponent(out Button button))
            button.interactable = true;

        canExit = true;

        while (!exiting)
        {
            yield return Fade(outGroup, blinkMinAlpha, blinkFadeTime);
            yield return Fade(outGroup, 1f, blinkFadeTime);
        }
    }

    // 나중에 Button.onClick에 연결할 함수
    [ContextMenu("Test / Play Exit Fade")]
    public void PlayExitSequence()
    {
        if (!Application.isPlaying || !isActiveAndEnabled || !canExit || exiting)
            return;

        canExit = false;
        exiting = true;
        if (inputBlocker != null) inputBlocker.transform.SetAsLastSibling();
        StopAllCoroutines();
        StartCoroutine(ExitRoutine());
    }

    private IEnumerator ExitRoutine()
    {
        if (buttonPanel.TryGetComponent(out Button button))
            button.interactable = false;

        // 기존 DimPanel을 이동하지 않고 맨 위에 검정 오버레이를 추가
        if (exitGroup == null)
        {
            GameObject overlay = new GameObject("ExitFadeOverlay",
                typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            overlay.transform.SetParent(transform, false);
            RectTransform rect = overlay.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            Image image = overlay.GetComponent<Image>();
            image.color = Color.black;
            image.raycastTarget = true;
            exitGroup = overlay.GetComponent<CanvasGroup>();
        }

        exitGroup.transform.SetAsLastSibling();
        exitGroup.alpha = 0f;
        exitGroup.blocksRaycasts = true;
        exitGroup.interactable = true;
        exitGroup.gameObject.SetActive(true);

        yield return Fade(exitGroup, 1f, exitFadeTime);

        // Fusion 씬 전환 또는 타이틀 복귀 함수는 추후 연결
        onExitFadeFinished.Invoke();
    }

    private static IEnumerator Fade(CanvasGroup group, float target, float duration)
    {
        float from = group.alpha;
        if (duration > 0f)
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                group.alpha = Mathf.Lerp(from, target, Mathf.SmoothStep(0f, 1f, t));
                yield return null;
            }
        }
        group.alpha = target;
    }
}
