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

        public override void Render()
        {
            if (observedTotal == TotalExperience && observedTeam == TeamExperience && observedPersonal == PersonalExperience) return;
            observedTotal = TotalExperience;
            observedTeam = TeamExperience;
            observedPersonal = PersonalExperience;
            ExperienceChanged?.Invoke(this);
        }

        public bool IsDead => Health <= 0;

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
            }

            if (HasInputAuthority)
                Local = this;
        }

        // 플레이어 제거
        public override void Despawned(NetworkRunner runner, bool hasState)
        {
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
                print("플레이어 사망");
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