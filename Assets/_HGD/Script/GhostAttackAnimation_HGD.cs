using UnityEngine;
using UnityEngine.Events;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

[DefaultExecutionOrder(100)]
public class GhostAttackAnimation_HGD : MonoBehaviour
{
    [Header("References / 몸체 참조")]
    [SerializeField] private Transform tiltPivot; // 캐릭터 방향 기준
    [SerializeField] private Transform hips; // 골반 본
    [SerializeField] private Transform spine; // 허리 본
    [SerializeField] private Transform chest; // 가슴 본

    [Header("References / 왼팔 참조")]
    [SerializeField] private Transform leftUpperArm;
    [SerializeField] private Transform leftForeArm;
    [SerializeField] private Transform leftHand;

    [Header("References / 오른팔 참조")]
    [SerializeField] private Transform rightUpperArm;
    [SerializeField] private Transform rightForeArm;
    [SerializeField] private Transform rightHand;

    [Header("Attack Timing / 공격 시간")]
    [SerializeField] private float windUpDuration = 0.6f; // 공격 준비
    [SerializeField] private float strikeDuration = 0.2f; // 내려치는 시간
    [SerializeField] private float recoveryDuration = 0.8f; // 자세 복귀
    [SerializeField] private float attackCooldown = 1f; // 재공격 대기

    [Header("Wind Up Body / 준비 몸체")]
    [SerializeField] private Vector3 windUpHipsRotation = new Vector3(0f, -3f, 0f);
    [SerializeField] private Vector3 windUpSpineRotation = new Vector3(-15f, -15f, -5f);
    [SerializeField] private Vector3 windUpChestRotation = new Vector3(-10f, -15f, -10f);

    [Header("Strike Body / 공격 몸체")]
    [SerializeField] private Vector3 strikeHipsRotation = new Vector3(2f, 5f, 0f);
    [SerializeField] private Vector3 strikeSpineRotation = new Vector3(20f, 20f, 5f);
    [SerializeField] private Vector3 strikeChestRotation = new Vector3(15f, 15f, 10f);

    [Header("Left Arm / 왼팔 공격")]
    [SerializeField] private float windUpArmAngle = 110f; // 머리 위로 들어 올리는 각도
    [SerializeField] private float strikeArmAngle = -65f; // 아래로 내려치는 각도
    [SerializeField] private float windUpArmSpread = 0.4f; // 준비 시 팔 벌어짐
    [SerializeField] private float strikeArmSpread = 0.1f; // 공격 시 팔 벌어짐
    [SerializeField] private float leftArmTwist = 0f; // 위팔 비틀림 보정

    [Header("Left Elbow / 왼쪽 팔꿈치")]
    [SerializeField] private Vector3 windUpElbowRotation = Vector3.zero;
    [SerializeField] private Vector3 strikeElbowRotation = Vector3.zero;

    [Header("Left Hand / 왼쪽 손목")]
    [SerializeField] private Vector3 windUpHandRotation = Vector3.zero;
    [SerializeField] private Vector3 strikeHandRotation = Vector3.zero;

    [Header("Right Arm / 오른팔 균형 자세")]
    [SerializeField] private Vector3 windUpRightDirection = new Vector3(0.6f, -0.7f, -0.2f);
    [SerializeField] private Vector3 strikeRightDirection = new Vector3(0.4f, -0.5f, -0.8f);
    [SerializeField] private float rightArmTwist = 0f;
    [SerializeField] private Vector3 rightElbowRotation = Vector3.zero;
    [SerializeField] private Vector3 rightHandRotation = Vector3.zero;

    [Header("Attack Event / 공격 이벤트")]
    [SerializeField] private UnityEvent onAttackHit;

    [Header("Debug / 테스트")]
    [SerializeField] private bool enableTestKey = false;
    [SerializeField] private bool isAttacking;

    private Quaternion initialHipsRotation;
    private Quaternion initialSpineRotation;
    private Quaternion initialChestRotation;

    private Quaternion initialLeftArmRotation;
    private Quaternion initialLeftElbowRotation;
    private Quaternion initialLeftHandRotation;

    private Quaternion initialRightArmRotation;
    private Quaternion initialRightElbowRotation;
    private Quaternion initialRightHandRotation;

    private float attackTimer; // 공격 경과 시간
    private float cooldownTimer; // 재공격 대기 시간
    private bool hitExecuted; // 타격 이벤트 중복 방지
    private bool initialized; // 초기화 확인

    public bool IsAttacking => isAttacking;

    private void Awake()
    {
        // 필수 본 연결 확인
        if (tiltPivot == null || hips == null || spine == null || chest == null || leftUpperArm == null || leftForeArm == null || rightUpperArm == null || rightForeArm == null)
        {
            Debug.LogWarning("Ghost Attack : 몸체와 양팔 본을 연결해주세요.");
            enabled = false;
            return;
        }

        // 몸체 초기 회전 저장
        initialHipsRotation = hips.localRotation;
        initialSpineRotation = spine.localRotation;
        initialChestRotation = chest.localRotation;

        // 왼팔 초기 회전 저장
        initialLeftArmRotation = leftUpperArm.localRotation;
        initialLeftElbowRotation = leftForeArm.localRotation;

        // 오른팔 초기 회전 저장
        initialRightArmRotation = rightUpperArm.localRotation;
        initialRightElbowRotation = rightForeArm.localRotation;

        // 손목은 선택적으로 연결
        if (leftHand != null) initialLeftHandRotation = leftHand.localRotation;
        if (rightHand != null) initialRightHandRotation = rightHand.localRotation;

        isAttacking = false;
        initialized = true;
    }

    private void Update()
    {
        cooldownTimer = Mathf.Max(0f, cooldownTimer - Time.deltaTime);

        if (!enableTestKey) return;

#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame) PlayAttack();
#elif ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.F)) PlayAttack();
#endif
    }

    [ContextMenu("Play Attack")]
    public void PlayAttack()
    {
        // 공격 가능 상태 확인
        if (!initialized || isAttacking || cooldownTimer > 0f || !isActiveAndEnabled || !Application.isPlaying) return;

        isAttacking = true;
        hitExecuted = false;
        attackTimer = 0f;
    }

    private void LateUpdate()
    {
        if (!isAttacking) return;

        attackTimer += Time.deltaTime;

        float windUp = Mathf.Max(windUpDuration, 0.01f);
        float strike = Mathf.Max(strikeDuration, 0.01f);
        float recovery = Mathf.Max(recoveryDuration, 0.01f);

        float strikeEnd = windUp + strike;
        float attackEnd = strikeEnd + recovery;

        // 1단계 : 왼팔을 머리 위로 크게 들어 올림
        if (attackTimer < windUp)
        {
            float progress = SmoothProgress(attackTimer / windUp);
            ApplyAttackPose(0f, progress);
        }
        // 2단계 : 위에서 아래로 강하게 내리침
        else if (attackTimer < strikeEnd)
        {
            float progress = SmoothProgress((attackTimer - windUp) / strike);
            ApplyAttackPose(progress, 1f);
        }
        // 3단계 : 공격 후 기본 자세 복귀
        else if (attackTimer < attackEnd)
        {
            float progress = SmoothProgress((attackTimer - strikeEnd) / recovery);
            ApplyAttackPose(1f, 1f - progress);

            ExecuteHit();
        }
        // 4단계 : 공격 종료
        else
        {
            ResetBodyPose();

            isAttacking = false;
            cooldownTimer = attackCooldown;

            ExecuteHit();
        }
    }

    private void ApplyAttackPose(float strikeProgress, float poseWeight)
    {
        UpdateBody(strikeProgress, poseWeight); // 골반과 허리 움직임
        UpdateLeftArm(strikeProgress, poseWeight); // 왼팔 내려치기
        UpdateRightArm(strikeProgress, poseWeight); // 오른팔 균형 잡기
    }

    private void UpdateBody(float progress, float weight)
    {
        // 골반은 최소한으로 회전하고 상체는 크게 움직임
        Vector3 hipsRotation = Vector3.Lerp(windUpHipsRotation, strikeHipsRotation, progress);
        Vector3 spineRotation = Vector3.Lerp(windUpSpineRotation, strikeSpineRotation, progress);
        Vector3 chestRotation = Vector3.Lerp(windUpChestRotation, strikeChestRotation, progress);

        ApplyFixedRotation(hips, initialHipsRotation, hipsRotation, weight);
        ApplyFixedRotation(spine, initialSpineRotation, spineRotation, weight);
        ApplyFixedRotation(chest, initialChestRotation, chestRotation, weight);
    }

    private void UpdateLeftArm(float progress, float weight)
    {
        // 높은 위치에서 낮은 위치로 공격 각도 이동
        float angle = Mathf.Lerp(windUpArmAngle, strikeArmAngle, progress);
        float spread = Mathf.Lerp(windUpArmSpread, strikeArmSpread, progress);

        float radian = angle * Mathf.Deg2Rad; // 각도를 라디안으로 변환

        // 캐릭터의 정면을 기준으로 수직 공격 방향 계산
        Vector3 localDirection = new Vector3(-spread, Mathf.Sin(radian), Mathf.Cos(radian));

        Vector3 worldDirection = tiltPivot.TransformDirection(localDirection.normalized);

        // 왼팔을 목표 방향으로 회전
        AimArm(leftUpperArm, leftForeArm, initialLeftArmRotation, worldDirection, leftArmTwist, weight);

        // 팔꿈치와 손목 자세 보간
        Vector3 elbowRotation = Vector3.Lerp(windUpElbowRotation, strikeElbowRotation, progress);
        Vector3 handRotation = Vector3.Lerp(windUpHandRotation, strikeHandRotation, progress);

        ApplyAnimatedRotation(leftForeArm, initialLeftElbowRotation, elbowRotation, weight);
        ApplyFixedRotation(leftHand, initialLeftHandRotation, handRotation, weight);
    }

    private void UpdateRightArm(float progress, float weight)
    {
        // 오른팔은 공격하지 않고 몸의 균형을 유지
        Vector3 localDirection = Vector3.Lerp(windUpRightDirection, strikeRightDirection, progress);

        Vector3 worldDirection = tiltPivot.TransformDirection(localDirection.normalized);

        AimArm(rightUpperArm, rightForeArm, initialRightArmRotation, worldDirection, rightArmTwist, weight);

        ApplyAnimatedRotation(rightForeArm, initialRightElbowRotation, rightElbowRotation, weight);
        ApplyFixedRotation(rightHand, initialRightHandRotation, rightHandRotation, weight);
    }

    private void AimArm(Transform upperArm, Transform foreArm, Quaternion initialRotation, Vector3 direction, float twist, float weight)
    {
        // 방향 벡터가 유효한지 확인
        if (direction.sqrMagnitude < 0.001f) return;

        // 기존 부유 애니메이션의 팔 자세 저장
        Quaternion animatedRotation = upperArm.localRotation;

        // 최초 회전을 기준으로 목표 방향을 계산하여 비틀림 변화 감소
        upperArm.localRotation = initialRotation;

        Vector3 currentDirection = foreArm.position - upperArm.position;

        if (currentDirection.sqrMagnitude < 0.001f)
        {
            upperArm.localRotation = animatedRotation;
            return;
        }

        direction.Normalize();

        // 위팔 방향을 목표 방향으로 변경
        Quaternion correction = Quaternion.FromToRotation(currentDirection.normalized, direction);

        // 팔의 길이 방향을 기준으로 비틀림 보정
        Quaternion twistRotation = Quaternion.AngleAxis(twist, direction);

        Quaternion targetWorldRotation = twistRotation * correction * upperArm.rotation;

        // 월드 회전을 부모 기준 로컬 회전으로 변환
        Quaternion targetLocalRotation = upperArm.parent != null ? Quaternion.Inverse(upperArm.parent.rotation) * targetWorldRotation : targetWorldRotation;

        // 기존 애니메이션 자세와 공격 자세를 보간
        upperArm.localRotation = Quaternion.Slerp(animatedRotation, targetLocalRotation, weight);
    }

    private void ApplyFixedRotation(Transform bone, Quaternion initialRotation, Vector3 rotation, float weight)
    {
        if (bone == null) return;

        // 최초 자세 기준 회전 적용 : 회전 누적 방지
        Quaternion targetRotation = initialRotation * Quaternion.Euler(rotation);

        bone.localRotation = Quaternion.Slerp(initialRotation, targetRotation, weight);
    }

    private void ApplyAnimatedRotation(Transform bone, Quaternion initialRotation, Vector3 rotation, float weight)
    {
        if (bone == null) return;

        Quaternion targetRotation = initialRotation * Quaternion.Euler(rotation);

        // 기존 팔 애니메이션 자세에서 공격 자세로 전환
        bone.localRotation = Quaternion.Slerp(bone.localRotation, targetRotation, weight);
    }

    private void ResetBodyPose()
    {
        hips.localRotation = initialHipsRotation;
        spine.localRotation = initialSpineRotation;
        chest.localRotation = initialChestRotation;

        if (leftHand != null) leftHand.localRotation = initialLeftHandRotation;
        if (rightHand != null) rightHand.localRotation = initialRightHandRotation;
    }

    private void OnDisable()
    {
        if (initialized && isAttacking) ResetBodyPose();

        isAttacking = false;
    }

    private float SmoothProgress(float progress)
    {
        return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(progress));
    }

    private void ExecuteHit()
    {
        if (hitExecuted) return;

        hitExecuted = true;

        onAttackHit?.Invoke();

        Debug.Log("Ghost : 왼팔 내려치기 공격!");
    }
}