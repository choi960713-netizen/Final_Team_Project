using UnityEngine;

public class GhostArmAnimation_HGD : MonoBehaviour
{
    [Header("References / 본 참조")]
    [SerializeField] private Transform leftUpperArm; // 왼쪽 위팔 본
    [SerializeField] private Transform rightUpperArm; // 오른쪽 위팔 본
    [SerializeField] private Transform leftForeArm; // 왼쪽 아래팔 본
    [SerializeField] private Transform rightForeArm; // 오른쪽 아래팔 본

    [Header("Idle Pose / 대기 자세")]
    [SerializeField] private Vector3 idleLeftArmRotation = new Vector3(0f, 0f, 80f);
    [SerializeField] private Vector3 idleRightArmRotation = new Vector3(0f, 0f, -80f);
    [SerializeField] private Vector3 idleLeftElbowRotation = new Vector3(0f, 0f, 5f);
    [SerializeField] private Vector3 idleRightElbowRotation = new Vector3(0f, 0f, -5f);

    [Header("Move Pose / 이동 자세")]
    [SerializeField] private Vector3 leftArmRotation = new Vector3(0f, 15f, 55f);
    [SerializeField] private Vector3 rightArmRotation = new Vector3(0f, -15f, -55f);
    [SerializeField] private Vector3 leftElbowRotation = new Vector3(0f, 0f, 10f);
    [SerializeField] private Vector3 rightElbowRotation = new Vector3(0f, 0f, -10f);

    [Header("Idle Swing / 대기 흔들림")]
    [SerializeField] private Vector3 idleSwingAmplitude = new Vector3(0.5f, 0.5f, 1f);
    [SerializeField] private float idleSwingDuration = 4f;
    [SerializeField] private float idleElbowSwing = 0.5f;

    [Header("Move Swing / 이동 흔들림")]
    [SerializeField] private Vector3 swingAmplitude = new Vector3(1.5f, 1f, 2f);
    [SerializeField] private float swingDuration = 4f;
    [SerializeField] private float elbowSwing = 1.5f;
    [SerializeField] private float phaseOffset = 0.3f;

    [Header("Transition / 자세 전환")]
    [SerializeField] private float transitionDuration = 0.4f;

    private Quaternion initialLeftArmRotation; // 왼팔 초기 회전값
    private Quaternion initialRightArmRotation; // 오른팔 초기 회전값
    private Quaternion initialLeftElbowRotation; // 왼쪽 아래팔 초기 회전값
    private Quaternion initialRightElbowRotation; // 오른쪽 아래팔 초기 회전값

    private bool isMoving; // 현재 이동 상태
    private float moveWeight; // 이동 자세 적용 비율
    private float phase; // 연속적인 반복 애니메이션 위상

    private void Awake()
    {
        // 필수 본 연결 확인
        if (leftUpperArm == null || rightUpperArm == null)
        {
            Debug.LogWarning("Ghost Arm : UpperArm 본을 연결해주세요.");
            enabled = false;
            return;
        }

        // 각 본의 초기 로컬 회전값 저장
        initialLeftArmRotation = leftUpperArm.localRotation;
        initialRightArmRotation = rightUpperArm.localRotation;

        if (leftForeArm != null) initialLeftElbowRotation = leftForeArm.localRotation;
        if (rightForeArm != null) initialRightElbowRotation = rightForeArm.localRotation;
    }

    public void SetMoving(bool value)
    {
        isMoving = value; // 컨트롤러에서 이동 상태 전달
    }

    private void LateUpdate()
    {
        // 이동 상태에 따른 목표 가중치 설정
        float targetWeight = isMoving ? 1f : 0f;

        // Idle과 Move 사이를 부드럽게 전환
        moveWeight = Mathf.MoveTowards(moveWeight, targetWeight, Time.deltaTime / Mathf.Max(transitionDuration, 0.01f));

        float weight = Mathf.SmoothStep(0f, 1f, moveWeight);

        // 상태별 반복 시간 보간
        float duration = Mathf.Lerp(idleSwingDuration, swingDuration, weight);

        // 상태가 변경되어도 반복 움직임이 끊기지 않도록 위상 누적
        phase = Mathf.Repeat(phase + Time.deltaTime / Mathf.Max(duration, 0.01f) * Mathf.PI * 2f, Mathf.PI * 2f);

        UpdateUpperArms(weight);
        UpdateForeArms(weight);
    }

    private void UpdateUpperArms(float weight)
    {
        // 대기 자세와 이동 자세를 부드럽게 보간
        Quaternion leftPose = Quaternion.Slerp(Quaternion.Euler(idleLeftArmRotation), Quaternion.Euler(leftArmRotation), weight);
        Quaternion rightPose = Quaternion.Slerp(Quaternion.Euler(idleRightArmRotation), Quaternion.Euler(rightArmRotation), weight);

        // 상태별 흔들림 강도 보간
        Vector3 amplitude = Vector3.Lerp(idleSwingAmplitude, swingAmplitude, weight);

        float rightPhase = phase + phaseOffset;

        // 왼팔과 오른팔의 미세한 흔들림 계산
        Vector3 leftSwing = new Vector3(Mathf.Sin(phase) * amplitude.x, Mathf.Cos(phase) * amplitude.y, Mathf.Sin(phase) * amplitude.z);
        Vector3 rightSwing = new Vector3(Mathf.Sin(rightPhase) * amplitude.x, -Mathf.Cos(rightPhase) * amplitude.y, -Mathf.Sin(rightPhase) * amplitude.z);

        // 초기 본 회전에 상태별 자세 및 흔들림 적용
        leftUpperArm.localRotation = initialLeftArmRotation * leftPose * Quaternion.Euler(leftSwing);
        rightUpperArm.localRotation = initialRightArmRotation * rightPose * Quaternion.Euler(rightSwing);
    }

    private void UpdateForeArms(float weight)
    {
        // 상태별 아래팔 자세 보간
        Quaternion leftPose = Quaternion.Slerp(Quaternion.Euler(idleLeftElbowRotation), Quaternion.Euler(leftElbowRotation), weight);
        Quaternion rightPose = Quaternion.Slerp(Quaternion.Euler(idleRightElbowRotation), Quaternion.Euler(rightElbowRotation), weight);

        // 상태별 팔꿈치 흔들림 강도 보간
        float amplitude = Mathf.Lerp(idleElbowSwing, elbowSwing, weight);

        float motion = Mathf.Sin(phase - 0.5f) * amplitude;

        // 아래팔 본이 연결되어 있다면 회전 적용
        if (leftForeArm != null) leftForeArm.localRotation = initialLeftElbowRotation * leftPose * Quaternion.Euler(0f, 0f, motion);
        if (rightForeArm != null) rightForeArm.localRotation = initialRightElbowRotation * rightPose * Quaternion.Euler(0f, 0f, -motion);
    }
}