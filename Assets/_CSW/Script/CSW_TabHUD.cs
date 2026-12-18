using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

[RequireComponent(typeof(CanvasGroup))]
public class CSW_TabHUD : MonoBehaviour
{
    [Header("Tab Settings")]
    [SerializeField] private bool holdToShow = true;
    [SerializeField] private bool allowUIInteraction = false;
    [SerializeField, Min(0f)] private float fadeTime = 0.1f;

    private CanvasGroup group;
    private bool toggled;

    private void Awake()
    {
        group = GetComponent<CanvasGroup>();
    }

    private void OnEnable()
    {
        toggled = false;
        group.alpha = 0f;
        group.interactable = false;
        group.blocksRaycasts = false;
    }

    private void Update()
    {
        bool held = false;
        bool pressed = false;

#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null)
        {
            held = Keyboard.current.tabKey.isPressed;
            pressed = Keyboard.current.tabKey.wasPressedThisFrame;
        }
#elif ENABLE_LEGACY_INPUT_MANAGER
        held = Input.GetKey(KeyCode.Tab);
        pressed = Input.GetKeyDown(KeyCode.Tab);
#endif

        if (!holdToShow && pressed)
            toggled = !toggled;

        bool visible = holdToShow ? held : toggled;
        float target = visible ? 1f : 0f;
        group.alpha = fadeTime <= 0f
            ? target
            : Mathf.MoveTowards(group.alpha, target, Time.unscaledDeltaTime / fadeTime);

        group.interactable = visible && allowUIInteraction;
        group.blocksRaycasts = visible && allowUIInteraction;
    }
}
