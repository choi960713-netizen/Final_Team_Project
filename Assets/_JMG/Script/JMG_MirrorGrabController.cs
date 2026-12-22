
using Fusion;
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
            if (!HasStateAuthority || !IsGrabbed)
                return;

            GrabTimeRemaining -= Runner.DeltaTime;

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
                {
                    playerMovement.enabled = !IsGrabbed;
                }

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

        public void StartGrab()
        {
            if (!HasStateAuthority || IsGrabbed)
                return;

            IsGrabbed = true;
            EscapeProgress = 0f;
            LastEscapeKey = 0;
            GrabTimeRemaining = escapeTimeLimit;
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

            IsGrabbed = false;
            EscapeProgress = 0f;
            LastEscapeKey = 0;
            GrabTimeRemaining = 0f;

            if (ghostHands != null)
                ghostHands.ReturnFromStateAuthority();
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
