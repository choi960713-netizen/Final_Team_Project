using UnityEngine;

[DefaultExecutionOrder(80)]
public class GhostCryPose_HGD : MonoBehaviour
{
    [Header("References / 참조")]
    [SerializeField] private Transform chest;
    [SerializeField] private Transform head;
    [SerializeField] private Transform leftUpperArm;
    [SerializeField] private Transform rightUpperArm;
    [SerializeField] private Transform leftForeArm;
    [SerializeField] private Transform rightForeArm;
    [SerializeField] private Transform leftHand;
    [SerializeField] private Transform rightHand;
    [SerializeField] private GhostAttackAnimation_HGD attackAnimation; // 공격 상태 확인

    [Header("Cry Pose / 기본 우는 자세")]
    [SerializeField] private Vector3 chestRotation = new Vector3(12f, 0f, 0f);
    [SerializeField] private Vector3 headRotation = new Vector3(25f, 0f, 0f);
    [SerializeField] private Vector3 leftUpperArmRotation = new Vector3(-10f, -20f, 65f);
    [SerializeField] private Vector3 rightUpperArmRotation = new Vector3(-10f, 20f, -65f);
    [SerializeField] private Vector3 leftForeArmRotation = new Vector3(0f, 0f, 55f);
    [SerializeField] private Vector3 rightForeArmRotation = new Vector3(0f, 0f, -55f);
    [SerializeField] private Vector3 leftHandRotation = new Vector3(0f, 0f, 15f);
    [SerializeField] private Vector3 rightHandRotation = new Vector3(0f, 0f, -15f);

    [Header("Cry Motion / 흐느낌 모션")]
    [SerializeField] private float sobDuration = 1.4f;
    [SerializeField] private float chestSobAmplitude = 2.5f;
    [SerializeField] private float headSobAmplitude = 3f;
    [SerializeField] private float armSobAmplitude = 2f;

    [Header("Transition / 상태 전환")]
    [SerializeField] private float blendSpeed = 3f;

    [Header("Debug / 테스트")]
    [SerializeField] private bool enableTestKey = false;
    [SerializeField] private bool isCrying;

    private Quaternion initialChestRotation;
    private Quaternion initialHeadRotation;
    private Quaternion initialLeftUpperArmRotation;
    private Quaternion initialRightUpperArmRotation;
    private Quaternion initialLeftForeArmRotation;
    private Quaternion initialRightForeArmRotation;
    private Quaternion initialLeftHandLocalRotation;
    private Quaternion initialRightHandLocalRotation;

    private float cryWeight; // 우는 자세 적용 비율
    private float elapsedTime; // 흐느낌 경과 시간
    private bool initialized; // 초기화 여부
    private bool poseApplied; // Cry 자세 적용 여부

    public bool IsCrying => isCrying;

    private void Awake()
    {
        // 필수 본 연결 확인
        if (chest == null || head == null || leftUpperArm == null || rightUpperArm == null || leftForeArm == null || rightForeArm == null)
        {
            Debug.LogWarning("Ghost Cry : 필수 본을 연결해주세요.");
            enabled = false;
            return;
        }

        // 최초 본의 로컬 회전값 저장
        initialChestRotation = chest.localRotation;
        initialHeadRotation = head.localRotation;

        initialLeftUpperArmRotation = leftUpperArm.localRotation;
        initialRightUpperArmRotation = rightUpperArm.localRotation;
        initialLeftForeArmRotation = leftForeArm.localRotation;
        initialRightForeArmRotation = rightForeArm.localRotation;

        if (leftHand != null) initialLeftHandLocalRotation = leftHand.localRotation;
        if (rightHand != null) initialRightHandLocalRotation = rightHand.localRotation;

        // 기존 공격 스크립트 자동 연결
        if (attackAnimation == null) attackAnimation = GetComponent<GhostAttackAnimation_HGD>();

        initialized = true;
    }

    public void SetCrying(bool value)
    {
        isCrying = value; // 컨트롤러에서 Cry 상태 변경
    }

    private void Update()
    {
        if (!enableTestKey) return;

#if ENABLE_INPUT_SYSTEM
        if (UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.digit5Key.wasPressedThisFrame) SetCrying(!isCrying);
#elif ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.Alpha5)) SetCrying(!isCrying);
#endif
    }

    private void LateUpdate()
    {
        if (!initialized) return;

        // 공격 중에는 Cry 자세가 공격 본을 제어하지 않도록 처리
        if (attackAnimation != null && attackAnimation.IsAttacking)
        {
            if (poseApplied) ResetCryBody();

            cryWeight = 0f;
            poseApplied = false;
            return;
        }

        // 현재 상태에 따른 목표 가중치
        float targetWeight = isCrying ? 1f : 0f;

        // 우는 자세의 부드러운 진입 및 해제
        cryWeight = Mathf.MoveTowards(cryWeight, targetWeight, Mathf.Max(0.01f, blendSpeed) * Time.deltaTime);

        // Cry 종료 시 남아 있는 몸체 회전값 초기화
        if (cryWeight <= 0f)
        {
            if (poseApplied) ResetCryBody();

            poseApplied = false;
            return;
        }

        poseApplied = true;

        // 흐느낌 반복 시간 계산
        elapsedTime += Time.deltaTime;

        float phase = elapsedTime / Mathf.Max(sobDuration, 0.01f) * Mathf.PI * 2f;
        float sob = Mathf.Sin(phase);
        float weight = Mathf.SmoothStep(0f, 1f, cryWeight);

        // 몸체 흐느낌 계산
        Vector3 chestOffset = new Vector3(sob * chestSobAmplitude, 0f, 0f);
        Vector3 headOffset = new Vector3(Mathf.Abs(sob) * headSobAmplitude, 0f, sob * headSobAmplitude * 0.15f);

        // 팔의 미세한 흔들림 계산
        Vector3 leftArmOffset = new Vector3(sob * armSobAmplitude, 0f, sob * armSobAmplitude * 0.5f);
        Vector3 rightArmOffset = new Vector3(sob * armSobAmplitude, 0f, -sob * armSobAmplitude * 0.5f);

        Vector3 leftForeOffset = new Vector3(0f, 0f, Mathf.Abs(sob) * armSobAmplitude);
        Vector3 rightForeOffset = new Vector3(0f, 0f, -Mathf.Abs(sob) * armSobAmplitude);

        // Chest와 Head는 최초 회전값을 기준으로 계산
        // 이전 프레임의 회전값이 남거나 누적되지 않도록 처리
        ApplyFixedRotation(chest, initialChestRotation, chestRotation + chestOffset, weight);
        ApplyFixedRotation(head, initialHeadRotation, headRotation + headOffset, weight);

        // 팔은 기존 Idle, Move, Chase 애니메이션 결과에서 보간
        ApplyAnimatedRotation(leftUpperArm, initialLeftUpperArmRotation, leftUpperArmRotation + leftArmOffset, weight);
        ApplyAnimatedRotation(rightUpperArm, initialRightUpperArmRotation, rightUpperArmRotation + rightArmOffset, weight);

        ApplyAnimatedRotation(leftForeArm, initialLeftForeArmRotation, leftForeArmRotation + leftForeOffset, weight);
        ApplyAnimatedRotation(rightForeArm, initialRightForeArmRotation, rightForeArmRotation + rightForeOffset, weight);

        // 손목은 기존 Chase 스크립트의 제어 결과에서 보간
        ApplyAnimatedRotation(leftHand, initialLeftHandLocalRotation, leftHandRotation, weight);
        ApplyAnimatedRotation(rightHand, initialRightHandLocalRotation, rightHandRotation, weight);
    }

    private void ApplyFixedRotation(Transform bone, Quaternion initialRotation, Vector3 rotationEuler, float weight)
    {
        if (bone == null) return;

        // 최초 회전을 기준으로 목표 자세 계산
        Quaternion targetRotation = initialRotation * Quaternion.Euler(rotationEuler);

        // 매 프레임 최초 자세에서 보간하므로 이전 회전값이 남지 않음
        bone.localRotation = Quaternion.Slerp(initialRotation, targetRotation, weight);
    }

    private void ApplyAnimatedRotation(Transform bone, Quaternion initialRotation, Vector3 rotationEuler, float weight)
    {
        if (bone == null) return;

        // 현재 기본 애니메이션 자세와 Cry 자세를 보간
        Quaternion targetRotation = initialRotation * Quaternion.Euler(rotationEuler);

        bone.localRotation = Quaternion.Slerp(bone.localRotation, targetRotation, weight);
    }

    private void ResetCryBody()
    {
        // 다른 기본 애니메이션에서 제어하지 않는 본 복구
        chest.localRotation = initialChestRotation;
        head.localRotation = initialHeadRotation;

        // 팔과 손목은 기존 Arm 및 Chase 스크립트에서 제어
    }

    private void OnDisable()
    {
        // 컴포넌트가 꺼질 때도 우는 자세 초기화
        if (initialized && poseApplied) ResetCryBody();

        cryWeight = 0f;
        poseApplied = false;
        isCrying = false;
    }
}