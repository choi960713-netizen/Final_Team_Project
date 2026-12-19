
using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using TMPro;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class CSW_TitlePenController : MonoBehaviour
{
    [Header("IK 설정")]
    [SerializeField] private Transform handTarget;
    [SerializeField] private Transform rightHand;
    [SerializeField] private Transform penTip;

    [Header("메뉴 오브젝트")]
    [SerializeField] private RectTransform[] checkButtons;
    [SerializeField] private TMP_Text[] menuTexts;

    [Header("텍스트 색상")]
    [SerializeField] private Color normalColor = Color.white;
    [SerializeField] private Color selectedColor = Color.red;

    [Header("펜 이동 설정")]
    [SerializeField] private float moveSpeed = 8f;
    [SerializeField] private float hoverOffset = 0.03f;

    [Header("펜 접촉 설정")]
    [SerializeField] private float pressOffset = 0.001f;
    [SerializeField] private float pressDuration = 0.12f;
    [SerializeField] private float holdDuration = 0.08f;
    [SerializeField] private float releaseDuration = 0.15f;

    [Header("메뉴별 실행 이벤트")]
    [SerializeField] private UnityEvent[] menuActions;

    private int selectedIndex = 0;
    private bool isPressing;

    private Vector3 penOffset;
    private Quaternion handRotation;

    private void Awake()
    {
        if (handTarget == null ||
            rightHand == null ||
            penTip == null)
        {
            Debug.LogError("IK 오브젝트 연결을 확인하세요.");
            enabled = false;
            return;
        }

        handRotation = rightHand.rotation;

        handTarget.SetPositionAndRotation(
            rightHand.position,
            handRotation
        );

        penOffset = Quaternion.Inverse(rightHand.rotation)
                    * (penTip.position - rightHand.position);
    }

    private void Start()
    {
        UpdateTextColors();
    }

    private void Update()
    {
        if (checkButtons == null ||
            checkButtons.Length == 0)
            return;

        if (isPressing || CSW_SceneTransitionManager.IsEnteringGame)
            return;

        HandleKeyboard();

        if (isPressing || CSW_SceneTransitionManager.IsEnteringGame)
            return;

        MovePen();
    }

    // ==============================
    // 펜 위치 계산
    // ==============================

    private Vector3 GetHandPosition(
        int index, float offset)
    {
        RectTransform button = checkButtons[index];

        Vector3 desiredPenPosition =
            button.TransformPoint(button.rect.center);

        desiredPenPosition -= button.forward * offset;

        Vector3 worldOffset = handRotation * penOffset;

        return desiredPenPosition - worldOffset;
    }

    private void MovePen()
    {
        if (checkButtons[selectedIndex] == null)
            return;

        Vector3 destination =
            GetHandPosition(selectedIndex, hoverOffset);

        float t = 1f - Mathf.Exp(
            -moveSpeed * Time.unscaledDeltaTime);

        handTarget.position = Vector3.Lerp(
            handTarget.position,
            destination,
            t
        );

        handTarget.rotation = handRotation;
    }

    // ==============================
    // 메뉴 선택
    // ==============================

    public void SelectMenu(int index)
    {
        if (isPressing ||
            CSW_SceneTransitionManager.IsEnteringGame ||
            checkButtons == null ||
            index < 0 ||
            index >= checkButtons.Length)
            return;

        if (checkButtons[index] == null)
            return;

        selectedIndex = index;

        UpdateTextColors();
    }

    private void MoveSelection(int direction)
    {
        int count = checkButtons.Length;

        int nextIndex =
            (selectedIndex + direction + count) % count;

        SelectMenu(nextIndex);
    }

    // ==============================
    // 텍스트 색상 변경
    // ==============================

    private void UpdateTextColors()
    {
        if (menuTexts == null)
            return;

        for (int i = 0; i < menuTexts.Length; i++)
        {
            if (menuTexts[i] == null)
                continue;

            menuTexts[i].color =
                i == selectedIndex
                ? selectedColor
                : normalColor;
        }
    }

    // ==============================
    // 키보드 입력
    // ==============================

    private void HandleKeyboard()
    {
        bool up = false;
        bool down = false;
        bool confirm = false;

#if ENABLE_INPUT_SYSTEM

        Keyboard keyboard = Keyboard.current;

        if (keyboard != null)
        {
            up = keyboard.upArrowKey.wasPressedThisFrame ||
                 keyboard.wKey.wasPressedThisFrame;

            down = keyboard.downArrowKey.wasPressedThisFrame ||
                   keyboard.sKey.wasPressedThisFrame;

            confirm = keyboard.enterKey.wasPressedThisFrame ||
                      keyboard.numpadEnterKey.wasPressedThisFrame ||
                      keyboard.spaceKey.wasPressedThisFrame;
        }

#elif ENABLE_LEGACY_INPUT_MANAGER

        up = Input.GetKeyDown(KeyCode.UpArrow) ||
             Input.GetKeyDown(KeyCode.W);

        down = Input.GetKeyDown(KeyCode.DownArrow) ||
               Input.GetKeyDown(KeyCode.S);

        confirm = Input.GetKeyDown(KeyCode.Return) ||
                  Input.GetKeyDown(KeyCode.KeypadEnter) ||
                  Input.GetKeyDown(KeyCode.Space);

#endif

        if (up)
            MoveSelection(-1);
        else if (down)
            MoveSelection(1);

        if (confirm)
            ConfirmMenu(selectedIndex);
    }

    // ==============================
    // 메뉴 확정
    // ==============================

    public void ConfirmMenu(int index)
    {
        if (isPressing ||
            CSW_SceneTransitionManager.IsEnteringGame ||
            checkButtons == null ||
            index < 0 ||
            index >= checkButtons.Length)
            return;

        if (checkButtons[index] == null)
            return;

        SelectMenu(index);

        isPressing = true;

        StartCoroutine(PressRoutine(index));
    }

    private IEnumerator PressRoutine(int index)
    {
        // 먼저 체크박스 위로 이동
        yield return MoveHand(
            index, hoverOffset, 0.1f);

        // 종이를 향해 펜 내려찍기
        yield return MoveHand(
            index, pressOffset, pressDuration);

        // 펜이 종이에 닿은 상태 유지
        yield return new WaitForSecondsRealtime(
            holdDuration);

        // 펜 다시 들어올리기
        yield return MoveHand(
            index, hoverOffset, releaseDuration);

        isPressing = false;

        // 메뉴 기능 실행
        if (menuActions != null &&
            index < menuActions.Length)
        {
            menuActions[index]?.Invoke();
        }
    }

    private IEnumerator MoveHand(
        int index, float offset, float duration)
    {
        Vector3 startPosition = handTarget.position;

        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;

            float t = Mathf.Clamp01(elapsed / duration);

            Vector3 destination =
                GetHandPosition(index, offset);

            handTarget.position = Vector3.Lerp(
                startPosition,
                destination,
                Mathf.SmoothStep(0f, 1f, t)
            );

            handTarget.rotation = handRotation;

            yield return null;
        }

        handTarget.position =
            GetHandPosition(index, offset);
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        isPressing = false;
    }
}
