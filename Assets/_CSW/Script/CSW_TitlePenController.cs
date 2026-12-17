
using UnityEngine;

public class CSW_TitlePenController : MonoBehaviour
{
    [Header("IK 타겟")]
    [SerializeField] private Transform handTarget;

    [Header("체크박스 목록")]
    [SerializeField] private RectTransform[] checkButtons;

    [Header("이동 속도")]
    [SerializeField] private float moveSpeed = 8f;

    [Header("종이 표면과 펜의 간격")]
    [SerializeField] private float hoverOffset = 0.01f;

    private int selectedIndex = 0;

    private void Update()
    {
        if (handTarget == null ||
            checkButtons == null ||
            checkButtons.Length == 0)
            return;

        RectTransform button = checkButtons[selectedIndex];

        if (button == null)
            return;

        // 체크박스의 실제 중심 위치
        Vector3 targetPosition =
            button.TransformPoint(button.rect.center);

        // 펜이 종이에 박히지 않도록 간격 유지
        targetPosition -= button.forward * hoverOffset;

        // 부드럽게 이동
        handTarget.position = Vector3.Lerp(
            handTarget.position,
            targetPosition,
            1f - Mathf.Exp(-moveSpeed * Time.deltaTime)
        );
    }

    public void SelectMenu(int index)
    {
        if (checkButtons == null ||
            index < 0 ||
            index >= checkButtons.Length)
            return;

        selectedIndex = index;
    }
}

