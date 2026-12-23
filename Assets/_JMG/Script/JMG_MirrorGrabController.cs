using Fusion;
using Fusion.Addons.SimpleKCC;
using UnityEngine;

namespace KTS
{
    public class JMG_MirrorGrabController : NetworkBehaviour
    {
        [Header("Player References")]
        [SerializeField] private PlayerMovement playerMovement;

        [Header("Escape Settings")]
        [SerializeField] private float escapePerPress = 10f;

        [Header("Timer Settings")]
        [SerializeField] private float escapeTimeLimit = 10f;
        [SerializeField] private int timeoutDamage = 1;

        [Header("Interaction UI")]
        [SerializeField] private GameObject interactionCanvas;

        // =====================================================
        // [MJS 추가] 거울로 끌려가기 + 거울 응시 설정
        // =====================================================
        [Header("Mirror Pull [MJS]")]
        [SerializeField] private Transform mirrorLookTarget;   // 바라볼 거울 중심 (씬 오브젝트)
        [SerializeField] private Transform pullStandPoint;     // 끌려와서 서게 될 거울 앞 위치 (씬 오브젝트)
        [SerializeField] private Transform cameraRoot;         // 플레이어의 cameraRoot (PlayerMovement와 같은 것)
        [SerializeField] private float pullDuration = 0.6f;    // 끌려오는 시간(초)
        [SerializeField] private float lookTurnSpeed = 12f;    // 카메라가 거울을 향해 도는 속도

        [Header("Grab Shake [MJS]")]
        [SerializeField] private float shakeAmplitude = 0.04f;  // 좌우로 흔들리는 거리(m)
        [SerializeField] private float shakeFrequency = 9f;     // 흔들리는 속도
        [SerializeField] private float shakeRoll = 1.5f;        // 카메라 좌우 기울기(도)

        [Header("Escape Gauge Decay [MJS]")]
        [SerializeField] private float escapeDecayPerSecond = 4f; // 초당 줄어드는 게이지 (0~100 기준)

        // 흔들림을 얹기 전의 "거울을 향한 기본 회전" (흔들림이 누적되지 않게 따로 보관)
        private Quaternion mirrorViewRotation;
        private bool mirrorViewInitialized;


        // 호스트가 시작하고 모든 피어가 같은 값으로 이동을 계산한다 (올라오기/넉백과 같은 방식)
        [Networked] private TickTimer PullTimer { get; set; }
        [Networked] private Vector3 PullStart { get; set; }
        private SimpleKCC kcc;
        // =====================================================

        private JMG_GhostHandsController ghostHands;
        private PlayerStatus playerStatus;
        private JMG_MirrorGrabUI grabUI;

        [Networked]
        public NetworkBool IsGrabbed { get; private set; }

        [Networked]
        public float EscapeProgress { get; private set; }

        [Networked]
        public float GrabTimeRemaining { get; private set; }

        // 0 = 처음 상태, 1 = A, 2 = D
        [Networked]
        private int LastEscapeKey { get; set; }

        private bool previousGrabState;

        public override void Spawned()
        {
            if (playerMovement == null)
                playerMovement = GetComponent<PlayerMovement>();

            playerStatus = GetComponent<PlayerStatus>();

            // [MJS 추가]
            kcc = GetComponent<SimpleKCC>();
            // [MJS 추가] 프리팹은 씬 오브젝트를 직접 참조할 수 없으므로 이름으로 찾는다
            if (mirrorLookTarget == null)
            {
                GameObject t = GameObject.Find("MirrorLookTarget");
                if (t != null) mirrorLookTarget = t.transform;
            }
            if (pullStandPoint == null)
            {
                GameObject p = GameObject.Find("MirrorStandPoint");
                if (p != null) pullStandPoint = p.transform;
            }

            ghostHands =
                FindFirstObjectByType<JMG_GhostHandsController>();

            grabUI = FindFirstObjectByType<JMG_MirrorGrabUI>(
                FindObjectsInactive.Include
            );

            previousGrabState = false;

            if (HasInputAuthority && grabUI != null)
                grabUI.Hide();

            if (interactionCanvas == null)
            {
                GameObject obj = GameObject.Find("InteractionCanvas");

                if (obj != null)
                    interactionCanvas = obj;
            }
        }

        public override void FixedUpdateNetwork()
        {
            // [MJS 추가] 잡힌 동안: 거울 앞으로 끌려가고, 몸을 거울 쪽으로 돌린다.
            // 호스트와 입력 권한 클라이언트에서 실행된다.
            if (IsGrabbed && kcc != null && mirrorLookTarget != null)
            {
                if (PullTimer.IsRunning && pullStandPoint != null)
                {
                    float remaining = PullTimer.RemainingTime(Runner) ?? 0f;
                    float t = 1f - remaining / Mathf.Max(pullDuration, 0.01f);
                    t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));

                    kcc.SetPosition(Vector3.Lerp(PullStart, pullStandPoint.position, t));

                    if (HasStateAuthority && remaining <= 0f)
                        PullTimer = TickTimer.None;
                }

                LookAtMirror();
            }

            if (!HasStateAuthority || !IsGrabbed)
                return;

            GrabTimeRemaining -= Runner.DeltaTime;
            // [MJS 추가] 탈출 게이지가 시간이 지나면 천천히 줄어든다 (호스트가 계산 → 복제)
            if (EscapeProgress > 0f)
            {
                EscapeProgress = Mathf.Max(0f, EscapeProgress - escapeDecayPerSecond * Runner.DeltaTime);
            }

            if (GrabTimeRemaining <= 0f)
            {
                GrabTimeRemaining = 0f;

                if (playerStatus != null)
                    playerStatus.TakeDamage(timeoutDamage);

                EndGrab();
            }
        }

        public override void Render()
        {
            if (previousGrabState != IsGrabbed)
            {
                if (playerMovement != null)
                    playerMovement.enabled = !IsGrabbed;

                previousGrabState = IsGrabbed;
            }

            if (!HasInputAuthority)
                return;

            if (interactionCanvas != null)
                interactionCanvas.SetActive(!IsGrabbed);

            if (grabUI != null)
            {
                if (IsGrabbed)
                {
                    grabUI.Show();

                    grabUI.UpdateUI(
                        GrabTimeRemaining,
                        escapeTimeLimit,
                        EscapeProgress
                    );
                }
                else
                {
                    grabUI.Hide();
                }
            }
        }

        // [MJS 추가] 몸(KCC)을 거울 쪽으로 회전: 거울을 향하는 pitch/yaw 계산
        private void LookAtMirror()
        {
            Vector3 eye = cameraRoot != null
                ? cameraRoot.position
                : transform.position + Vector3.up;

            Vector3 dir = mirrorLookTarget.position - eye;
            if (dir.sqrMagnitude < 0.0001f)
                return;

            Quaternion rot = Quaternion.LookRotation(dir);

            float pitch = rot.eulerAngles.x;
            if (pitch > 180f)
                pitch -= 360f;

            // PlayerMovement의 SetLookRotation(input.LookRotation)과 같은 형식 (x = pitch, y = yaw)
            kcc.SetLookRotation(new Vector2(pitch, rot.eulerAngles.y));
        }

        // [MJS 추가] 카메라: 잡히는 동안 PlayerMovement가 꺼져서 카메라가 멈추므로 여기서 직접 거울을 향하게 한다.
        private void LateUpdate()
        {
            if (Object == null || !HasInputAuthority)
                return;

            // 잡힘이 풀리면 다음 번을 위해 초기화
            if (!IsGrabbed)
            {
                mirrorViewInitialized = false;
                return;
            }

            if (mirrorLookTarget == null || cameraRoot == null)
                return;

            Camera cam = Camera.main;
            if (cam == null)
                return;

            Vector3 camPos = cameraRoot.position;

            // 잡히는 순간의 카메라 방향에서 시작해서 거울 쪽으로 돈다
            if (!mirrorViewInitialized)
            {
                mirrorViewRotation = cam.transform.rotation;
                mirrorViewInitialized = true;
            }

            Vector3 dir = mirrorLookTarget.position - camPos;
            if (dir.sqrMagnitude > 0.0001f)
            {
                mirrorViewRotation = Quaternion.Slerp(
                    mirrorViewRotation,
                    Quaternion.LookRotation(dir),
                    1f - Mathf.Exp(-lookTurnSpeed * Time.deltaTime)
                );
            }

            // 좌우 흔들림: 사인 파형 두 개를 섞어 규칙적이지 않게
            float sway = Mathf.Sin(Time.time * shakeFrequency) * 0.7f
                       + Mathf.Sin(Time.time * shakeFrequency * 1.7f + 1.3f) * 0.3f;

            // 기본 회전 위에 살짝 기울기를 얹고, 카메라 오른쪽 방향으로 위치도 흔든다
            cam.transform.rotation = mirrorViewRotation * Quaternion.AngleAxis(sway * shakeRoll, Vector3.forward);
            cam.transform.position = camPos + cam.transform.right * (sway * shakeAmplitude);
        }

        public void StartGrab()
        {
            if (!HasStateAuthority || IsGrabbed)
                return;

            IsGrabbed = true;
            EscapeProgress = 0f;
            LastEscapeKey = 0;
            GrabTimeRemaining = escapeTimeLimit;

            // [MJS 추가] 끌려가기 시작 (시작 위치 저장 + 타이머)
            PullStart = transform.position;
            PullTimer = TickTimer.CreateFromSeconds(Runner, pullDuration);
        }
        public void RequestStartGrab()
        {
            RPC_RequestStartGrab();
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void RPC_RequestStartGrab()
        {
            StartGrab();
        }

        public void EndGrab()
        {
            if (!HasStateAuthority || !IsGrabbed)
                return;

            Debug.Log("[MirrorGrab] 플레이어 탈출 처리 시작");

            // 플레이어 잡힘 해제
            IsGrabbed = false;

            EscapeProgress = 0f;
            LastEscapeKey = 0;
            GrabTimeRemaining = 0f;

            // 거울 끌어당김 종료
            PullTimer = TickTimer.None;

            // 기존 참조가 없으면 다시 찾기
            if (ghostHands == null)
            {
                ghostHands =
                    FindFirstObjectByType<JMG_GhostHandsController>();
            }

            if (ghostHands != null)
            {
                Debug.Log("[MirrorGrab] 귀신 손 복귀 요청");

                ghostHands.ReturnFromStateAuthority();
            }
            else
            {
                Debug.LogError(
                    "[MirrorGrab] JMG_GhostHandsController를 찾지 못했습니다!"
                );
            }
        }

        private void Update()
        {
            if (!HasInputAuthority || !IsGrabbed)
                return;

            if (Input.GetKeyDown(KeyCode.A))
                RPC_EscapeInput(1);

            else if (Input.GetKeyDown(KeyCode.D))
                RPC_EscapeInput(2);

            // 임시 테스트용 G키
            if (Input.GetKeyDown(KeyCode.G))
                RPC_ToggleGrab(!IsGrabbed);
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        private void RPC_EscapeInput(int key)
        {
            if (!IsGrabbed)
                return;

            if (key == LastEscapeKey)
                return;

            if (key != 1 && key != 2)
                return;

            LastEscapeKey = key;

            EscapeProgress = Mathf.Clamp(
                EscapeProgress + escapePerPress,
                0f,
                100f
            );

            if (EscapeProgress >= 100f)
                EndGrab();
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        private void RPC_ToggleGrab(NetworkBool grabbed)
        {
            if (grabbed)
                StartGrab();
            else
                EndGrab();
        }

        public override void Despawned(
            NetworkRunner runner,
            bool hasState)
        {
            if (playerMovement != null)
                playerMovement.enabled = true;

            if (HasInputAuthority && grabUI != null)
                grabUI.Hide();
        }
    }
}