using UnityEngine;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

[DefaultExecutionOrder(50)]
public class GhostChaseAnimation_HGD : MonoBehaviour
{
    [Header("References / 참조")]
    [SerializeField] private Transform hoverPivot; // 상하 부유 오브젝트
    [SerializeField] private Transform tiltPivot; // 몸체 기울기 오브젝트
    [SerializeField] private Transform leftUpperArm; // 왼쪽 위팔 본
    [SerializeField] private Transform rightUpperArm; // 오른쪽 위팔 본
    [SerializeField] private Transform leftForeArm; // 왼쪽 아래팔 본
    [SerializeField] private Transform rightForeArm; // 오른쪽 아래팔 본
    [SerializeField] private Transform leftHand; // 왼쪽 손목 본
    [SerializeField] private Transform rightHand; // 오른쪽 손목 본
    [SerializeField] private GhostAttackAnimation_HGD attackAnimation; // 공격 애니메이션

    [Header("Chase Body / 추격 몸체")]
    [SerializeField] private float chaseTilt = 30f; // 전방 기울기
    [SerializeField] private float chaseHeight = 0.3f; // 부유 높이
    [SerializeField] private float hoverAmplitude = 0.03f; // 상하 움직임
    [SerializeField] private float hoverDuration = 1.2f; // 반복 주기
    [SerializeField] private float pitchAmplitude = 1.5f; // 앞뒤 흔들림
    [SerializeField] private float rollAmplitude = 2f; // 좌우 흔들림

    [Header("Chase Upper Arm / 위팔 자세")]
    [SerializeField] private Vector3 leftArmRotation = new Vector3(0f, 80f, 0f);
    [SerializeField] private Vector3 rightArmRotation = new Vector3(0f, -80f, 0f);

    [Header("Chase Fore Arm / 팔꿈치 자세")]
    [SerializeField] private Vector3 leftElbowRotation = Vector3.zero;
    [SerializeField] private Vector3 rightElbowRotation = Vector3.zero;

    [Header("Chase Hand / 손목 자세")]
    [SerializeField] private Vector3 leftHandRotation = Vector3.zero;
    [SerializeField] private Vector3 rightHandRotation = Vector3.zero;

    [Header("Chase Swing / 팔 흔들림")]
    [SerializeField] private Vector3 leftArmSwing = new Vector3(1f, 1f, 2f);
    [SerializeField] private Vector3 rightArmSwing = new Vector3(1f, -1f, -2f);
    [SerializeField] private Vector3 leftElbowSwing = Vector3.zero;
    [SerializeField] private Vector3 rightElbowSwing = Vector3.zero;
    [SerializeField] private float armSwingDuration = 1.2f; // 팔 흔들림 주기
    [SerializeField] private float phaseOffset = 0.15f; // 좌우 팔 위상 차이

    [Header("Jitter / 불규칙한 움직임")]
    [SerializeField] private float jitterAmplitude = 0.4f; // 떨림 강도
    [SerializeField] private float jitterSpeed = 1.8f; // 떨림 속도

    [Header("Transition / 상태 전환")]
    [SerializeField] private float blendSpeed = 2.5f; // 자세 전환 속도

    [Header("Debug / 테스트")]
    [SerializeField] private bool enableTestKey = false;
    [SerializeField] private bool isChasing;

    private Vector3 initialHoverPosition; // 최초 부유 위치

    private Quaternion initialTiltRotation; // 최초 몸체 회전
    private Quaternion initialLeftArmRotation; // 최초 왼쪽 위팔 회전
    private Quaternion initialRightArmRotation; // 최초 오른쪽 위팔 회전
    private Quaternion initialLeftElbowRotation; // 최초 왼쪽 팔꿈치 회전
    private Quaternion initialRightElbowRotation; // 최초 오른쪽 팔꿈치 회전
    private Quaternion initialLeftHandRotation; // 최초 왼쪽 손목 회전
    private Quaternion initialRightHandRotation; // 최초 오른쪽 손목 회전

    private float chaseWeight; // 추격 자세 적용 비율
    private float elapsedTime; // 누적 시간

    public bool IsChasing => isChasing; // 외부에서 추격 상태 확인

    private void Awake()
    {
        // 필수 오브젝트 연결 확인
        if (hoverPivot == null || tiltPivot == null || leftUpperArm == null || rightUpperArm == null || leftForeArm == null || rightForeArm == null)
        {
            Debug.LogWarning("Ghost Chase : Pivot과 팔 본을 연결해주세요.");
            enabled = false;
            return;
        }

        // 최초 위치 및 회전값 저장
        initialHoverPosition = hoverPivot.localPosition;
        initialTiltRotation = tiltPivot.localRotation;

        initialLeftArmRotation = leftUpperArm.localRotation;
        initialRightArmRotation = rightUpperArm.localRotation;

        initialLeftElbowRotation = leftForeArm.localRotation;
        initialRightElbowRotation = rightForeArm.localRotation;

        // 손목 본은 선택적으로 연결
        if (leftHand != null) initialLeftHandRotation = leftHand.localRotation;
        if (rightHand != null) initialRightHandRotation = rightHand.localRotation;

        // 공격 스크립트 자동 연결
        if (attackAnimation == null) attackAnimation = GetComponent<GhostAttackAnimation_HGD>();
    }

    private void Update()
    {
        // 테스트 입력이 비활성화되어 있으면 실행하지 않음
        if (!enableTestKey) return;

#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.gKey.wasPressedThisFrame) SetChase(!isChasing);
#elif ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.G)) SetChase(!isChasing);
#endif
    }

    private void LateUpdate()
    {
        elapsedTime += Time.deltaTime; // 시간 누적

        // 공격 중에는 추격 자세를 해제
        bool isAttacking = attackAnimation != null && attackAnimation.IsAttacking;

        // 추격 상태에 따른 목표 가중치
        float targetWeight = isChasing && !isAttacking ? 1f : 0f;

        // 부드러운 상태 전환
        chaseWeight = Mathf.MoveTowards(chaseWeight, targetWeight, Mathf.Max(0.01f, blendSpeed) * Time.deltaTime);

        // 손목은 기존 팔 스크립트에서 초기화하지 않으므로 별도로 처리
        UpdateHands();

        // 추격 상태가 아니거나 공격 중이면 몸체와 팔을 덮어쓰지 않음
        if (chaseWeight <= 0f || isAttacking) return;

        // 부유와 팔 흔들림의 반복 위상 계산
        float bodyPhase = elapsedTime / Mathf.Max(hoverDuration, 0.01f) * Mathf.PI * 2f;
        float armPhase = elapsedTime / Mathf.Max(armSwingDuration, 0.01f) * Mathf.PI * 2f;

        UpdateChaseHover(bodyPhase);
        UpdateChaseTilt(bodyPhase);
        UpdateChaseArms(armPhase);
    }

    public void SetChase(bool value)
    {
        isChasing = value; // 외부 컨트롤러에서 추격 상태 설정
    }

    private void UpdateChaseHover(float phase)
    {
        // 추격 시 낮게 떠서 부드럽게 상하 이동
        float height = chaseHeight + Mathf.Sin(phase) * hoverAmplitude;

        Vector3 targetPosition = initialHoverPosition + Vector3.up * height;

        hoverPivot.localPosition = Vector3.Lerp(hoverPivot.localPosition, targetPosition, chaseWeight);
    }

    private void UpdateChaseTilt(float phase)
    {
        // 불규칙하지만 부드러운 몸체 떨림
        float jitter = (Mathf.PerlinNoise(elapsedTime * jitterSpeed, 0.5f) * 2f - 1f) * jitterAmplitude;

        float pitch = chaseTilt + Mathf.Sin(phase) * pitchAmplitude + jitter;
        float roll = Mathf.Cos(phase) * rollAmplitude + jitter;

        // Y축 회전 없이 몸체 기울기 계산
        Quaternion targetRotation = initialTiltRotation * Quaternion.Euler(pitch, 0f, roll);

        tiltPivot.localRotation = Quaternion.Slerp(tiltPivot.localRotation, targetRotation, chaseWeight);
    }

    private void UpdateChaseArms(float phase)
    {
        // 좌우 팔의 미세한 시간 차이
        float leftWave = Mathf.Sin(phase);
        float rightWave = Mathf.Sin(phase + phaseOffset);

        // 위팔의 개별 자세와 흔들림 적용
        ApplyBoneRotation(leftUpperArm, initialLeftArmRotation, leftArmRotation, leftArmSwing * leftWave);
        ApplyBoneRotation(rightUpperArm, initialRightArmRotation, rightArmRotation, rightArmSwing * rightWave);

        // 팔꿈치의 개별 자세와 흔들림 적용
        ApplyBoneRotation(leftForeArm, initialLeftElbowRotation, leftElbowRotation, leftElbowSwing * leftWave);
        ApplyBoneRotation(rightForeArm, initialRightElbowRotation, rightElbowRotation, rightElbowSwing * rightWave);
    }

    private void UpdateHands()
    {
        // 추격 종료 시 손목을 초기 자세로 부드럽게 복귀
        float weight = Mathf.SmoothStep(0f, 1f, chaseWeight);

        if (leftHand != null) leftHand.localRotation = Quaternion.Slerp(initialLeftHandRotation, initialLeftHandRotation * Quaternion.Euler(leftHandRotation), weight);

        if (rightHand != null) rightHand.localRotation = Quaternion.Slerp(initialRightHandRotation, initialRightHandRotation * Quaternion.Euler(rightHandRotation), weight);
    }

    private void ApplyBoneRotation(Transform bone, Quaternion initialRotation, Vector3 poseRotation, Vector3 swingRotation)
    {
        if (bone == null) return;

        // 초기 본 회전에 설정한 자세와 흔들림을 적용
        Quaternion targetRotation = initialRotation * Quaternion.Euler(poseRotation) * Quaternion.Euler(swingRotation);

        // 기존 자세에서 추격 자세로 부드럽게 전환
        bone.localRotation = Quaternion.Slerp(bone.localRotation, targetRotation, chaseWeight);
    }
}