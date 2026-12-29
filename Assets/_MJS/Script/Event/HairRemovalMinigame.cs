using Fusion;
using UnityEngine;
using KTS;

namespace MJS
{
    // 머리카락 제거 미니게임 (A/D 번갈아 연타). 플레이어 프리팹에 붙인다.
    //
    // 흐름
    //   1) 팀원의 MaidRoomStory.Work()가 욕조 E 입력에서 Begin()을 호출한다. (호스트)
    //   2) 로컬 플레이어가 A/D를 번갈아 누르면 RPC로 호스트에 전달 → 게이지 증가
    //   3) 아무것도 안 누르면 게이지가 줄고, 가끔 반대편에서 확 잡아당겨 게이지가 뚝 떨어진다
    //   4) 게이지 100%  → 성공: Laundry.Drain 이벤트 발생 (욕조 연출은 LaundryTubHorror가 이벤트로 재생)
    //      제한 시간 초과 → 실패: 귀신 얼굴 등장 + 체력 감소 → 다시 E를 눌러 재도전
    //
    // - 게이지, 판정은 전부 호스트가 계산하고 복제한다. (클라이언트는 입력만 보냄)
    // - 미니게임 중에는 PlayerMovement를 꺼서 이동을 막는다. (JMG_MirrorGrabController와 같은 방식)
    public class HairRemovalMinigame : NetworkBehaviour
    {
        [Header("References")]
        [SerializeField] private PlayerMovement playerMovement;

        [Header("게이지")]
        [SerializeField] private float progressPerPress = 6f;      // A/D를 한 번 번갈아 누를 때 오르는 양 (0~100 기준)
        [SerializeField] private float decayPerSecond = 12f;       // 입력이 없을 때 초당 줄어드는 양
        [SerializeField, Min(1f)] private float timeLimit = 8f;    // 제한 시간(초). 넘기면 실패

        [Header("반대편에서 잡아당김")]
        [SerializeField] private float jerkAmount = 10f;           // 잡아당길 때 한 번에 떨어지는 게이지. 0이면 사용 안 함
        [SerializeField] private Vector2 jerkInterval = new Vector2(1.5f, 3f); // 잡아당기는 간격(초, 최소~최대)

        [Header("실패 / 성공")]
        [SerializeField] private int failDamage = 1;
        [SerializeField] private string successEventId = "Laundry.Drain";

        [Networked] public NetworkBool IsActive { get; private set; }
        [Networked] public float Progress { get; private set; }          // 0~100
        [Networked] public float TimeRemaining { get; private set; }
        [Networked] private int LastKey { get; set; }                     // 0 = 없음, 1 = A, 2 = D
        [Networked] private TickTimer JerkTimer { get; set; }

        private PlayerStatus status;
        private HairRemovalUI ui;
        private bool previousActive;

        public override void Spawned()
        {
            if (playerMovement == null)
                playerMovement = GetComponent<PlayerMovement>();

            status = GetComponent<PlayerStatus>();
            ui = FindFirstObjectByType<HairRemovalUI>(FindObjectsInactive.Include);
            previousActive = false;

            if (HasInputAuthority && ui != null)
                ui.Hide();
        }

        // ============================================================
        // 시작 (호스트에서 호출: MaidRoomStory.Work)
        // ============================================================
        public void Begin()
        {
            if (!HasStateAuthority || IsActive)
                return;

            if (status != null && status.IsEliminated)
                return;

            IsActive = true;
            Progress = 0f;
            TimeRemaining = timeLimit;
            LastKey = 0;
            JerkTimer = TickTimer.CreateFromSeconds(Runner, Random.Range(jerkInterval.x, jerkInterval.y));
        }

        // ============================================================
        // 호스트: 게이지 감소 / 잡아당김 / 제한 시간
        // ============================================================
        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority || !IsActive)
                return;

            // 도중에 사망하면 중단
            if (status != null && status.IsEliminated)
            {
                Stop();
                return;
            }

            TimeRemaining -= Runner.DeltaTime;
            Progress = Mathf.Max(0f, Progress - decayPerSecond * Runner.DeltaTime);

            // 반대편에서 확 잡아당김
            if (jerkAmount > 0f && JerkTimer.Expired(Runner))
            {
                Progress = Mathf.Max(0f, Progress - jerkAmount);
                JerkTimer = TickTimer.CreateFromSeconds(Runner, Random.Range(jerkInterval.x, jerkInterval.y));
            }

            if (TimeRemaining <= 0f)
                Fail();
        }

        // ============================================================
        // 입력 (로컬 플레이어)
        // ============================================================
        private void Update()
        {
            if (!HasInputAuthority || !IsActive)
                return;

            if (Input.GetKeyDown(KeyCode.A))
                RPC_Key(1);
            else if (Input.GetKeyDown(KeyCode.D))
                RPC_Key(2);
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        private void RPC_Key(int key)
        {
            if (!IsActive)
                return;

            if (key != 1 && key != 2)
                return;

            // 같은 키를 연속으로 누르면 무시 (A, D를 번갈아 눌러야 함)
            if (key == LastKey)
                return;

            LastKey = key;
            Progress = Mathf.Min(100f, Progress + progressPerPress);

            if (Progress >= 100f)
                Succeed();
        }

        // ============================================================
        // 결과
        // ============================================================
        private void Succeed()
        {
            Stop();

            StoryQuestManager story = StoryQuestManager.For(Runner);
            if (story != null)
                story.TrySignal(successEventId, gameObject);
        }

        private void Fail()
        {
            Stop();

            if (status != null)
                status.TakeDamage(failDamage);

            RPC_JumpScare();
        }

        private void Stop()
        {
            IsActive = false;
            Progress = 0f;
            TimeRemaining = 0f;
            LastKey = 0;
        }

        // 귀신 얼굴은 실패한 본인 화면에만 보인다
        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_JumpScare()
        {
            if (HasInputAuthority && ui != null)
                ui.ShowJumpScare();
        }

        // ============================================================
        // 모든 피어: 이동 잠금, UI, 욕조 머리카락 당김 연출
        // ============================================================
        public override void Render()
        {
            if (previousActive != IsActive)
            {
                previousActive = IsActive;

                if (playerMovement != null)
                    playerMovement.enabled = !IsActive;

                if (!IsActive && LaundryTubHorror.Instance != null)
                    LaundryTubHorror.Instance.SetPull(0f);
            }

            // 지켜보는 다른 플레이어에게도 머리카락이 당겨지는 모습이 보인다
            if (IsActive && LaundryTubHorror.Instance != null)
                LaundryTubHorror.Instance.SetPull(Progress / 100f);

            if (!HasInputAuthority || ui == null)
                return;

            if (IsActive)
            {
                ui.Show();
                ui.UpdateUI(Progress / 100f, TimeRemaining, timeLimit);
            }
            else
            {
                ui.Hide();
            }
        }

        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            if (playerMovement != null)
                playerMovement.enabled = true;

            if (HasInputAuthority && ui != null)
                ui.Hide();

            if (LaundryTubHorror.Instance != null)
                LaundryTubHorror.Instance.SetPull(0f);
        }
    }
}