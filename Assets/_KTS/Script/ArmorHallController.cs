using Fusion;
using UnityEngine;
using UnityEngine.Events;

namespace KTS
{
    public class ArmorHallController : NetworkBehaviour
    {
        [Header("스토리 연결")]
        [SerializeField] private StoryQuestManager story;
        [SerializeField] private MJS.ArmorHallTrap hallTrap;

        [Header("갑옷 경계 설정")]
        [SerializeField, Min(1)]
        private int noiseRequired = 3;

        [SerializeField, Min(0.1f)]
        private float noiseCooldown = 0.5f;

        [SerializeField, Min(0f)]
        private float voiceWeight = 1f;

        [SerializeField, Min(0f)]
        private float sprintWeight = 1f;

        [Header("갑옷 이동 단계 - 전체 플레이어")]
        public UnityEvent<int> onStageChanged = new();

        [Header("Host 전용 공격 판정")]
        public UnityEvent<bool> onAttackEnabled = new();

        [Header("디버그")]
        [SerializeField] private bool debugArmor = true;

        [Networked] public int Stage { get; private set; }
        [Networked] private float NoisePoints { get; set; }
        [Networked] private NetworkBool ReturnApplied { get; set; }
        [Networked] private TickTimer NoiseTimer { get; set; }

        private int displayedStage = -1;
        private float pendingNoise;
        private bool subscribed;

        public override void Spawned()
        {
            displayedStage = -1;
            pendingNoise = 0f;

            if (HasStateAuthority)
            {
                Subscribe();
                onAttackEnabled?.Invoke(Stage >= 3);
            }

            ApplyStage();
        }

        private void Subscribe()
        {
            if (subscribed || !story)
                return;

            story.HostNoise += ReceiveNoise;
            subscribed = true;
        }

        public override void Despawned(
            NetworkRunner runner, bool hasState)
        {
            if (subscribed && story)
                story.HostNoise -= ReceiveNoise;

            subscribed = false;
            pendingNoise = 0f;
        }

        private void ReceiveNoise(MansionNoise noise)
        {
            if (!Object || !Object.IsValid ||
                !HasStateAuthority || !story || !story.IsReady)
                return;

            if (story.Runner != Runner ||
                !story.IsComplete(EastWingStory.Armor) ||
                story.IsComplete(EastWingStory.Complete))
                return;

            if (Stage >= 3)
                return;

            // 연결홀 내부에서 발생한 소음만 인정
            if (!story.East.armor.Contains(noise.Position))
                return;

            float weight = noise.Kind switch
            {
                MansionNoiseKind.Sprint => sprintWeight,
                MansionNoiseKind.Voice => voiceWeight,
                _ => 0f
            };

            if (weight <= 0f)
                return;

            if (!NoiseTimer.ExpiredOrNotRunning(Runner))
                return;

            if (hallTrap)
            {
                if (hallTrap.Object && hallTrap.Object.IsValid && hallTrap.Runner == Runner)
                    hallTrap.ReportNoise(noise.Position, weight * noise.Strength);
                return;
            }
            pendingNoise += weight * noise.Strength;
        }

        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority)
                return;

            if (!story)
                story = StoryQuestManager.For(Runner);

            Subscribe();

            if (!story || !story.IsReady ||
                story.Runner != Runner)
                return;

            if (story.IsComplete(EastWingStory.Complete))
            {
                pendingNoise = 0f;
                return;
            }

            // 주방 방문 후 첫 복귀 시 추가 축소
            if (!ReturnApplied &&
                story.IsComplete(EastWingStory.ReturnArmor))
            {
                ReturnApplied = true;
                if (hallTrap) hallTrap.OnKitchenReturn();
                else IncreaseStage("주방 복귀");
            }

            // 연결된 씬은 실제 함정의 단계만 사용한다.
            if (hallTrap)
            {
                if (hallTrap.Object && hallTrap.Object.IsValid && Stage != hallTrap.Stage)
                {
                    Stage = hallTrap.Stage;
                    onAttackEnabled?.Invoke(Stage >= 3);
                }
                return;
            }

            if (pendingNoise <= 0f || Stage >= 3)
            {
                pendingNoise = 0f;
                return;
            }

            NoisePoints += pendingNoise;
            pendingNoise = 0f;

            NoiseTimer = TickTimer.CreateFromSeconds(
                Runner, noiseCooldown);

            if (debugArmor)
                print($"[Armor] 소음 {NoisePoints}/{noiseRequired}");

            if (NoisePoints >= Mathf.Max(1, noiseRequired))
            {
                NoisePoints = 0f;
                IncreaseStage("소음 누적");
            }
        }

        private void IncreaseStage(string reason)
        {
            if (Stage >= 3)
                return;

            Stage++;

            if (debugArmor)
                print($"[Armor] {reason} → {Stage}단계");

            onAttackEnabled?.Invoke(Stage >= 3);
        }

        public override void Render()
        {
            ApplyStage();
        }

        private void ApplyStage()
        {
            if (displayedStage == Stage)
                return;

            displayedStage = Stage;
            onStageChanged?.Invoke(Stage);
        }
    }
}