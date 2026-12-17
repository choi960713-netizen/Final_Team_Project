
using UnityEngine;

public class CSW_TitlePenController : MonoBehaviour
{
    [Header("IK 설정")]
    [SerializeField] private Transform handTarget;
    [SerializeField] private Transform rightHand;
    [SerializeField] private Transform penTip;

    [Header("체크박스 목록")]
    [SerializeField] private RectTransform[] checkButtons;

    [Header("이동 설정")]
    [SerializeField] private float moveSpeed = 8f;
    [SerializeField] private float hoverOffset = 0.005f;

    private int selectedIndex = 0;

    private Vector3 penOffset;
    private Quaternion handRotation;

    private void Awake()
    {
        if (handTarget == null ||
            rightHand == null ||
            penTip == null)
        {
            Debug.LogError("IK 관련 오브젝트가 연결되지 않았습니다.");
            enabled = false;
            return;
        }

        // 초기 손목 위치 및 회전 저장
        handRotation = rightHand.rotation;

        handTarget.SetPositionAndRotation(
            rightHand.position,
            handRotation
        );

        // 손목 기준 펜 끝의 상대 위치 저장
        penOffset = Quaternion.Inverse(rightHand.rotation)
                    * (penTip.position - rightHand.position);
    }

    private void Update()
    {
        if (checkButtons == null ||
            checkButtons.Length == 0)
            return;

        RectTransform button = checkButtons[selectedIndex];

        if (button == null)
            return;

        // 체크박스의 실제 중심 좌표
        Vector3 desiredPenPosition =
            button.TransformPoint(button.rect.center);

        // 종이 표면과 펜 사이의 간격
        desiredPenPosition -= button.forward * hoverOffset;

        // 손목 회전을 기준으로 펜의 오프셋 계산
        Vector3 worldOffset = handRotation * penOffset;

        // 펜 끝이 체크박스에 도달하기 위한 손목 위치
        Vector3 desiredHandPosition =
            desiredPenPosition - worldOffset;

        // 부드러운 이동
        float t = 1f - Mathf.Exp(-moveSpeed * Time.deltaTime);

        handTarget.position = Vector3.Lerp(
            handTarget.position,
            desiredHandPosition,
            t
        );

        // 초기 필기 자세 유지
        handTarget.rotation = handRotation;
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
