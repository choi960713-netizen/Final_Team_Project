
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

        [Header("Mirror Pull [MJS]")]
        [SerializeField] private Transform cameraRoot;
        [SerializeField] private float pullDuration = 0.6f;
        [SerializeField] private float lookTurnSpeed = 12f;

        [Header("Grab Shake [MJS]")]
        [SerializeField] private float shakeAmplitude = 0.04f;
        [SerializeField] private float shakeFrequency = 9f;
        [SerializeField] private float shakeRoll = 1.5f;

        [Header("Escape Gauge Decay [MJS]")]
        [SerializeField] private float escapeDecayPerSecond = 4f;

        [Networked] private TickTimer PullTimer { get; set; }
        [Networked] private Vector3 PullStart { get; set; }

        // 공격한 거울의 위치를 네트워크로 저장
        [Networked] private Vector3 MirrorLookPosition { get; set; }
        [Networked] private Vector3 PullStandPosition { get; set; }

        // 공격한 GhostHands의 NetworkId 저장
        [Networked] private NetworkId ActiveGhostHandsId { get; set; }

        private SimpleKCC kcc;
        private JMG_GhostHandsController activeGhostHands;

        private PlayerStatus playerStatus;
        private JMG_MirrorGrabUI grabUI;
        private PlayerInteraction playerInteraction;

        private Quaternion mirrorViewRotation;
        private bool mirrorViewInitialized;
        private bool previousGrabState;

        [Networked]
        public NetworkBool IsGrabbed { get; private set; }

        [Networked]
        public float EscapeProgress { get; private set; }

        [Networked]
        public float GrabTimeRemaining { get; private set; }

        [Networked]
        private int LastEscapeKey { get; set; }

        public override void Spawned()
        {
            if (playerMovement == null)
                playerMovement = GetComponent<PlayerMovement>();

            playerStatus = GetComponent<PlayerStatus>();
            playerInteraction = GetComponent<PlayerInteraction>();

            kcc = GetComponent<SimpleKCC>();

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
            // 잡힌 동안 해당 거울 앞으로 이동
            if (IsGrabbed && kcc != null)
            {
                if (PullTimer.IsRunning)
                {
                    float remaining =
                        PullTimer.RemainingTime(Runner) ?? 0f;

                    float t = 1f -
                        remaining / Mathf.Max(pullDuration, 0.01f);

                    t = Mathf.SmoothStep(
                        0f,
                        1f,
                        Mathf.Clamp01(t)
                    );

                    kcc.SetPosition(
                        Vector3.Lerp(
                            PullStart,
                            PullStandPosition,
                            t
                        )
                    );

                    if (HasStateAuthority && remaining <= 0f)
                        PullTimer = TickTimer.None;
                }

                LookAtMirror();
            }

            if (!HasStateAuthority || !IsGrabbed)
                return;

            GrabTimeRemaining -= Runner.DeltaTime;

            if (EscapeProgress > 0f)
            {
                EscapeProgress = Mathf.Max(
                    0f,
                    EscapeProgress -
                    escapeDecayPerSecond * Runner.DeltaTime
                );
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

        private void LookAtMirror()
        {
            Vector3 eye = cameraRoot != null
                ? cameraRoot.position
                : transform.position + Vector3.up;

            Vector3 dir = MirrorLookPosition - eye;

            if (dir.sqrMagnitude < 0.0001f)
                return;

            Quaternion rot = Quaternion.LookRotation(dir);

            float pitch = rot.eulerAngles.x;

            if (pitch > 180f)
                pitch -= 360f;

            kcc.SetLookRotation(
                new Vector2(pitch, rot.eulerAngles.y)
            );
        }

        private void LateUpdate()
        {
            if (Object == null || !HasInputAuthority)
                return;

            if (!IsGrabbed)
            {
                mirrorViewInitialized = false;
                return;
            }

            if (cameraRoot == null)
                return;

            Camera cam = Camera.main;

            if (cam == null)
                return;

            Vector3 camPos = cameraRoot.position;

            if (!mirrorViewInitialized)
            {
                mirrorViewRotation = cam.transform.rotation;
                mirrorViewInitialized = true;
            }

            Vector3 dir = MirrorLookPosition - camPos;

            if (dir.sqrMagnitude > 0.0001f)
            {
                mirrorViewRotation = Quaternion.Slerp(
                    mirrorViewRotation,
                    Quaternion.LookRotation(dir),
                    1f - Mathf.Exp(
                        -lookTurnSpeed * Time.deltaTime
                    )
                );
            }

            float sway =
                Mathf.Sin(Time.time * shakeFrequency) * 0.7f
                + Mathf.Sin(
                    Time.time * shakeFrequency * 1.7f + 1.3f
                ) * 0.3f;

            cam.transform.rotation =
                mirrorViewRotation *
                Quaternion.AngleAxis(
                    sway * shakeRoll,
                    Vector3.forward
                );

            cam.transform.position =
                camPos +
                cam.transform.right * (sway * shakeAmplitude);
        }

        // 기존 StartGrab 유지
        public void StartGrab()
        {
            if (!HasStateAuthority || IsGrabbed)
                return;

            PlayerInteraction interaction =
                GetComponent<PlayerInteraction>();

            if (interaction != null && interaction.IsCarrying)
            {
                interaction.ReleaseOnDisconnect();
            }

            IsGrabbed = true;
            EscapeProgress = 0f;
            LastEscapeKey = 0;
            GrabTimeRemaining = escapeTimeLimit;

            PullStart = transform.position;

            PullTimer = TickTimer.CreateFromSeconds(
                Runner,
                pullDuration
            );
        }

        // 거울에서 손과 위치를 함께 전달
        public void RequestStartGrab(
            NetworkId ghostHandsId,
            Vector3 mirrorLookPosition,
            Vector3 pullStandPosition)
        {
            RPC_RequestStartGrab(
                ghostHandsId,
                mirrorLookPosition,
                pullStandPosition
            );
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        private void RPC_RequestStartGrab(
            NetworkId ghostHandsId,
            Vector3 mirrorLookPosition,
            Vector3 pullStandPosition)
        {
            if (IsGrabbed)
                return;

            if (!Runner.TryFindObject(
                ghostHandsId,
                out NetworkObject ghostHandsObject))
            {
                Debug.LogError(
                    "[MirrorGrab] GhostHands를 찾지 못했습니다."
                );
                return;
            }

            JMG_GhostHandsController selectedGhostHands =
                ghostHandsObject.GetComponent<JMG_GhostHandsController>();

            if (selectedGhostHands == null)
                return;

            activeGhostHands = selectedGhostHands;
            ActiveGhostHandsId = ghostHandsId;

            MirrorLookPosition = mirrorLookPosition;
            PullStandPosition = pullStandPosition;

            StartGrab();
        }

        public void EndGrab()
        {
            if (!HasStateAuthority || !IsGrabbed)
                return;

            Debug.Log("[MirrorGrab] 플레이어 탈출 처리 시작");

            IsGrabbed = false;

            EscapeProgress = 0f;
            LastEscapeKey = 0;
            GrabTimeRemaining = 0f;

            PullTimer = TickTimer.None;

            // NetworkId로 공격했던 손을 다시 찾음
            if (Runner.TryFindObject(
                ActiveGhostHandsId,
                out NetworkObject ghostHandsObject))
            {
                JMG_GhostHandsController selectedGhostHands =
                    ghostHandsObject.GetComponent<JMG_GhostHandsController>();

                if (selectedGhostHands != null)
                    selectedGhostHands.RequestReturn();
            }

            activeGhostHands = null;
            ActiveGhostHandsId = default;
        }

        private void Update()
        {
            if (!HasInputAuthority || !IsGrabbed)
                return;

            if (Input.GetKeyDown(KeyCode.A))
                RPC_EscapeInput(1);

            else if (Input.GetKeyDown(KeyCode.D))
                RPC_EscapeInput(2);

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
