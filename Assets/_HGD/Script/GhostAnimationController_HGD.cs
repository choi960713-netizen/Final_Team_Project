using UnityEngine;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

[DefaultExecutionOrder(200)]
public class GhostAnimationController_HGD : MonoBehaviour
{
    // 유령 애니메이션 상태 열거형
    public enum GhostState
    {
        Idle,
        Move,
        Chase,
        Cry,
        Attack
    }

    [Header("Animation Scripts / 애니메이션 참조")]
    [SerializeField] private GhostHoverAnimation_HGD hoverAnimation;
    [SerializeField] private GhostArmAnimation_HGD armAnimation;
    [SerializeField] private GhostChaseAnimation_HGD chaseAnimation;
    [SerializeField] private GhostAttackAnimation_HGD attackAnimation;
    [SerializeField] private GhostCryPose_HGD cryPose;

    [Header("Pose References / 자세 참조")]
    [SerializeField] private Transform hoverPivot;
    [SerializeField] private Transform tiltPivot;
    [SerializeField] private Transform leftUpperArm;
    [SerializeField] private Transform rightUpperArm;
    [SerializeField] private Transform leftForeArm;
    [SerializeField] private Transform rightForeArm;

    [Header("Transition / 상태 전환")]
    [SerializeField] private float transitionDuration = 0.4f;
    [SerializeField] private float attackTransitionDuration = 0.15f;
    [SerializeField] private float attackExitDuration = 0.3f;

    [Header("State / 현재 상태")]
    [SerializeField] private GhostState currentState = GhostState.Idle;
    [SerializeField] private GhostState locomotionState = GhostState.Idle;

    [Header("Debug / 테스트")]
    [SerializeField] private bool enableTestKey = true;

    private GhostState previousState; // 이전 애니메이션 상태

    private Transform[] poseBones; // 블렌딩할 회전 오브젝트 배열
    private Quaternion[] lastRotations; // 이전 프레임의 최종 회전값
    private Quaternion[] startRotations; // 상태 전환 시작 회전값

    private Vector3 lastHoverPosition; // 이전 프레임의 부유 위치
    private Vector3 startHoverPosition; // 상태 전환 시작 위치

    private float blendTimer; // 상태 전환 경과 시간
    private float blendDuration; // 현재 상태 전환 시간
    private bool isBlending; // 블렌딩 진행 여부
    private bool poseInitialized; // 최초 자세 저장 여부

    public GhostState CurrentState => currentState;
    public bool IsAttacking => currentState == GhostState.Attack;

    private void Awake()
    {
        // 동일 오브젝트에 있는 스크립트 자동 연결
        if (hoverAnimation == null) hoverAnimation = GetComponent<GhostHoverAnimation_HGD>();
        if (armAnimation == null) armAnimation = GetComponent<GhostArmAnimation_HGD>();
        if (chaseAnimation == null) chaseAnimation = GetComponent<GhostChaseAnimation_HGD>();
        if (attackAnimation == null) attackAnimation = GetComponent<GhostAttackAnimation_HGD>();
        if (cryPose == null) cryPose = GetComponent<GhostCryPose_HGD>();
        // 필수 스크립트 연결 확인
        if (hoverAnimation == null || armAnimation == null || chaseAnimation == null || attackAnimation == null || cryPose == null || hoverPivot == null || tiltPivot == null)
        {
            Debug.LogWarning("Ghost Controller : 애니메이션과 Pivot을 연결해주세요.");
            enabled = false;
            return;
        }

        // 상태 전환 시 보정할 회전 오브젝트 등록
        poseBones = new Transform[] { tiltPivot, leftUpperArm, rightUpperArm, leftForeArm, rightForeArm };

        // 자세 저장용 배열 생성
        lastRotations = new Quaternion[poseBones.Length];
        startRotations = new Quaternion[poseBones.Length];
    }

    private void Start()
    {
        // 게임 시작 시 Idle 상태 적용
        SetState(GhostState.Move);
        previousState = GhostState.Idle;
    }

    private void Update()
    {
        if (enableTestKey) HandleTestInput();

        // 공격 중에는 Attack 상태 유지
        if (attackAnimation.IsAttacking)
        {
            currentState = GhostState.Attack;
        }
        else
        {
            // 공격이 종료되면 기존 이동 상태 복귀
            currentState = locomotionState;
        }
    }

    private void HandleTestInput()
    {
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current == null) return;

        if (Keyboard.current.digit1Key.wasPressedThisFrame) SetState(GhostState.Idle);
        if (Keyboard.current.digit2Key.wasPressedThisFrame) SetState(GhostState.Move);
        if (Keyboard.current.digit3Key.wasPressedThisFrame) SetState(GhostState.Chase);
        if (Keyboard.current.digit4Key.wasPressedThisFrame) SetState(GhostState.Attack);
        if (Keyboard.current.digit5Key.wasPressedThisFrame) SetState(GhostState.Cry);

#elif ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.Alpha1)) SetState(GhostState.Idle);
        if (Input.GetKeyDown(KeyCode.Alpha2)) SetState(GhostState.Move);
        if (Input.GetKeyDown(KeyCode.Alpha3)) SetState(GhostState.Chase);
        if (Input.GetKeyDown(KeyCode.Alpha4)) SetState(GhostState.Attack);
        if (Input.GetKeyDown(KeyCode.Alpha5)) SetState(GhostState.Cry);
#endif
    }

    public void SetState(GhostState newState)
    {
        if (!isActiveAndEnabled) return;

        // 공격 요청 처리
        if (newState == GhostState.Attack)
        {
            // 실제 공격 가능 여부는 기존 공격 스크립트에서 판단
            attackAnimation.PlayAttack();

            // 공격이 정상적으로 시작된 경우에만 상태 변경
            if (attackAnimation.IsAttacking) currentState = GhostState.Attack;

            return;
        }

        // 공격 종료 후 복귀할 이동 상태 저장
        locomotionState = newState;

        switch (newState)
        {
            case GhostState.Idle:
                hoverAnimation.SetMoving(false);
                armAnimation.SetMoving(false);
                chaseAnimation.SetChase(false);
                cryPose.SetCrying(false);
                break;

            case GhostState.Move:
                hoverAnimation.SetMoving(true);
                armAnimation.SetMoving(true);
                chaseAnimation.SetChase(false);
                cryPose.SetCrying(false);
                break;

            case GhostState.Chase:
                hoverAnimation.SetMoving(true);
                armAnimation.SetMoving(true);
                chaseAnimation.SetChase(true);
                cryPose.SetCrying(false);
                break;

            case GhostState.Cry:
                hoverAnimation.SetMoving(false); // 울 때는 이동 멈춤
                armAnimation.SetMoving(false); // 기본 팔 이동 끄기
                chaseAnimation.SetChase(false); // 추격 끄기
                cryPose.SetCrying(true); // 우는 자세 켜기
                break;
        }
        // 공격 중이라면 공격 상태를 유지
        if (!attackAnimation.IsAttacking) currentState = newState;
    }

    private void LateUpdate()
    {
        // 기존 공격 스크립트의 최종 실행 결과를 반영
        currentState = attackAnimation.IsAttacking ? GhostState.Attack : locomotionState;

        // 첫 프레임의 기본 자세 저장
        if (!poseInitialized)
        {
            SaveCurrentPose();
            previousState = currentState;
            poseInitialized = true;
            return;
        }

        // 상태가 변경되었을 때 자세 블렌딩 시작
        if (currentState != previousState)
        {
            BeginTransition(previousState, currentState);
            previousState = currentState;
        }

        // 상태 전환 중일 때 자세 보정
        if (isBlending) BlendPose();

        // 최종 자세를 다음 프레임을 위해 저장
        SaveCurrentPose();
    }

    private void BeginTransition(GhostState fromState, GhostState toState)
    {
        // 이전 프레임의 자세를 전환 시작 자세로 사용
        startHoverPosition = lastHoverPosition;

        for (int i = 0; i < poseBones.Length; i++)
        {
            startRotations[i] = lastRotations[i];
        }

        // 공격 진입과 종료에는 별도의 전환 시간 사용
        if (toState == GhostState.Attack) blendDuration = attackTransitionDuration;
        else if (fromState == GhostState.Attack) blendDuration = attackExitDuration;
        else blendDuration = transitionDuration;

        blendTimer = 0f;
        isBlending = true;
    }

    private void BlendPose()
    {
        blendTimer += Time.deltaTime;

        // 0부터 1까지의 전환 진행률 계산
        float progress = Mathf.Clamp01(blendTimer / Mathf.Max(blendDuration, 0.01f));

        // 시작과 종료 부분을 부드럽게 보간
        float weight = Mathf.SmoothStep(0f, 1f, progress);

        // 기존 애니메이션이 계산한 위치로 부드럽게 이동
        hoverPivot.localPosition = Vector3.Lerp(startHoverPosition, hoverPivot.localPosition, weight);

        // 몸체와 팔의 회전값을 부드럽게 연결
        for (int i = 0; i < poseBones.Length; i++)
        {
            if (poseBones[i] == null) continue;

            poseBones[i].localRotation = Quaternion.Slerp(startRotations[i], poseBones[i].localRotation, weight);
        }

        // 상태 전환이 완료되면 블렌딩 종료
        if (progress >= 1f) isBlending = false;
    }

    private void SaveCurrentPose()
    {
        // 현재 최종 부유 위치 저장
        lastHoverPosition = hoverPivot.localPosition;

        // 현재 최종 본 회전값 저장
        for (int i = 0; i < poseBones.Length; i++)
        {
            if (poseBones[i] == null) continue;

            lastRotations[i] = poseBones[i].localRotation;
        }
    }
}