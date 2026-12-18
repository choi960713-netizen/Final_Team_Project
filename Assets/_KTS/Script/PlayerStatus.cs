using UnityEngine;
using Fusion;

namespace KTS
{
    public class PlayerStatus : NetworkBehaviour
    {
        public static PlayerStatus Local { get; private set; }

        [Header("Health Settings")]
        [SerializeField] private int startingMaxHealth = 5;
        [SerializeField] private int healthLimit = 10;

        [Networked] public int Health { get; set; }
        [Networked] public int MaxHealth { get; set; }

        public PlayerInteraction Interaction { get; private set; }
        public PlayerFlashlight Flashlight { get; private set; }

        [Networked] public int TotalExperience { get; private set; }
        [Networked] public int TeamExperience { get; private set; }
        [Networked] public int PersonalExperience { get; private set; }
        public int SessionExperience => TeamExperience + PersonalExperience;
        public event System.Action<PlayerStatus> ExperienceChanged;
        internal string ExperienceId { get; private set; }
        private int observedTotal = -1, observedTeam, observedPersonal;

        internal void SyncExperience(ExperienceStore.Account account)
        {
            if (!HasStateAuthority) return;
            ExperienceId = account.id;
            TotalExperience = account.total;
            TeamExperience = account.team;
            PersonalExperience = account.personal;
        }

        private void LateUpdate()
        {
            if (IsEliminated)
            {
                pose ??= new DeathPose();
                pose.UpdatePose(this, DeathView.Clip);
            }
            else if (pose != null)
            {
                pose.Clear();
                pose = null;
            }
        }

        public override void Render()
        {
            if (observedTotal == TotalExperience && observedTeam == TeamExperience && observedPersonal == PersonalExperience) return;
            observedTotal = TotalExperience;
            observedTeam = TeamExperience;
            observedPersonal = PersonalExperience;
            ExperienceChanged?.Invoke(this);
        }

        [Networked] internal NetworkBool RestartReady { get; private set; }

        internal static bool AllDead(NetworkRunner runner, out int votes, out int total)
        {
            votes = total = 0;
            foreach (var id in runner.ActivePlayers)
            {
                if (!runner.TryGetPlayerObject(id, out var obj) || !obj || !obj.IsValid ||
                    !obj.TryGetComponent(out PlayerStatus player) || !player.IsEliminated)
                    return false;
                total++;
                if (player.RestartReady) votes++;
            }
            return total > 0;
        }

        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        internal void RPC_RequestRestart()
        {
            if (!RestartReady && IsEliminated && AllDead(Runner, out _, out _))
                RestartReady = true;
        }

        public bool IsDead => Health <= 0;
        public bool IsEliminated => Object != null && Object.IsValid && MaxHealth > 0 && IsDead;
        [Networked] private int DeathTick { get; set; }
        internal float DeathTime => Mathf.Max(0, (int)Runner.Tick - DeathTick) * Runner.DeltaTime;
        private DeathPose pose;

        private void Eliminate()
        {
            if (!HasStateAuthority || !IsEliminated || DeathTick != 0) return;
            DeathTick = (int)Runner.Tick;
            Interaction?.ReleaseOnDisconnect();
            if (Flashlight != null) Flashlight.IsFlashlightOn = false;
        }

#if UNITY_EDITOR
        private bool testDeath;

        [ContextMenu("KTS/Test Death (Host)")]
        private void RequestTestDeath()
        {
            if (Application.isPlaying && Object != null && Object.IsValid && HasStateAuthority)
                testDeath = true;
        }
#endif

        public override void FixedUpdateNetwork()
        {
#if UNITY_EDITOR
            if (testDeath)
            {
                testDeath = false;
                if (HasStateAuthority) TakeDamage(Health);
            }
#endif
            if (IsEliminated) Eliminate();
            if (HasStateAuthority && RestartReady && !AllDead(Runner, out _, out _))
                RestartReady = false;
        }

        // 플레이어 초기화
        public override void Spawned()
        {
            observedTotal = -1;
            Interaction = GetComponent<PlayerInteraction>();
            Flashlight = GetComponent<PlayerFlashlight>();

            if (HasStateAuthority)
            {
                SyncExperience(ExperienceStore.Join(this));
                MaxHealth = Mathf.Clamp(startingMaxHealth, 1, healthLimit);
                Health = MaxHealth;
                DeathTick = 0;
                RestartReady = false;
            }

            if (HasInputAuthority)
                Local = this;
        }

        // 플레이어 제거
        public override void Despawned(NetworkRunner runner, bool hasState)
        {
            pose?.Clear();
            pose = null;
            if (Local == this)
                Local = null;
        }

        // 피해 받기
        public void TakeDamage(int amount)
        {
            if (!HasStateAuthority || IsDead || amount <= 0) return;

            Health = Mathf.Max(0, Health - amount);

            print($"플레이어 피해 : {amount} / 남은 체력 : {Health}");

            if (IsDead)
            {
                Eliminate();
                print("플레이어 사망");
            }
        }

        [Rpc(RpcSources.All, RpcTargets.StateAuthority)]
        public void RPC_TakeDamage(int amount)
        {
            TakeDamage(amount);
        }

        // 체력 회복
        public void Heal(int amount)
        {
            if (!HasStateAuthority || IsDead || amount <= 0) return;

            Health = Mathf.Min(MaxHealth, Health + amount);
        }

        // 최대 체력 증가
        public void IncreaseMaxHealth(int amount)
        {
            if (!HasStateAuthority || IsDead || amount <= 0) return;

            int previousMaxHealth = MaxHealth;

            MaxHealth = Mathf.Min(healthLimit, MaxHealth + amount);
            Health = Mathf.Min(MaxHealth, Health + MaxHealth - previousMaxHealth);
        }
    }
}