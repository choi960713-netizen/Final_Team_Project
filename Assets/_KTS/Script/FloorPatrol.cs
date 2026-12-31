using Fusion;
using UnityEngine;
using UnityEngine.Events;

namespace KTS
{
    public sealed partial class StoryQuestManager
    {
        [Header("2층 감시자 · 초 단위")]
        [SerializeField] private Vector2 waitSeconds = new(300, 480);
        [SerializeField, Min(0)] private float reductionPerDefaced;
        [SerializeField, Min(60)] private float minimumWait = 60;
        [SerializeField] private UnityEvent<int> onBell = new();
        [SerializeField] private UnityEvent<bool> onPatrolHost = new();
        [SerializeField] private UnityEvent<bool> onPatrolView = new();
        [Networked] public NetworkBool PatrolActive { get; private set; }
        [Networked] public TickTimer PatrolTimer { get; private set; }
        [Networked] private int SignalStep { get; set; }
        [Networked] private int PatrolReductionCount { get; set; }
        private bool? presentedPatrol;

        private void TickPatrol()
        {
            if (SecondFloorStage < FloorStage.Portraits) return;
            if (!PatrolTimer.IsRunning) SchedulePatrol();
            float left = PatrolTimer.RemainingTime(Runner) ?? 0f;
            if (!PatrolActive)
            {
                if (PatrolReductionCount != DefacedCount)
                {
                    if (left > 60 && reductionPerDefaced > 0)
                    {
                        float floor = Mathf.Min(left, Mathf.Max(60, minimumWait));
                        left = Mathf.Max(floor, left - (DefacedCount - PatrolReductionCount) * reductionPerDefaced);
                        PatrolTimer = TickTimer.CreateFromSeconds(Runner, left);
                    }
                    PatrolReductionCount = DefacedCount;
                }
                if (SignalStep == 0 && left <= 60) { SignalStep = 1; RPC_FloorBell(3); }
                else if (SignalStep == 1 && left <= 30) { SignalStep = 2; RPC_FloorBell(3); }
                else if (SignalStep == 2 && left <= 0)
                {
                    bool longer = Random.value < .5f;
                    PatrolActive = true;
                    SignalStep = longer ? 3 : 4;
                    PatrolTimer = TickTimer.CreateFromSeconds(Runner, longer ? 180 : 120);
                    foreach (var gate in floorGates)
                    {
                        if (gate == null || !gate.root || gate.kind != FloorDoor.UpperHall) continue;
                        var door = gate.root.GetComponentInParent<MansionDoorInteract>();
                        if (door && door.Object && door.Object.IsValid) door.TryCloseStoryDoor(gate.root.name);
                    }
                    RPC_FloorBell(3);
                    onPatrolHost.Invoke(true);
                }
            }
            else if (left <= 0)
            {
                PatrolActive = false;
                SchedulePatrol();
                RPC_FloorBell(3);
                onPatrolHost.Invoke(false);
            }
            else if (SignalStep == 3 && left <= 30)
            {
                SignalStep = 4;
                RPC_FloorBell(2);
            }
        }

        private void SchedulePatrol()
        {
            PatrolReductionCount = DefacedCount;
            float delay = Random.Range(waitSeconds.x, Mathf.Max(waitSeconds.x, waitSeconds.y));
            PatrolTimer = TickTimer.CreateFromSeconds(Runner,
                Mathf.Max(Mathf.Max(60, minimumWait), delay - DefacedCount * reductionPerDefaced));
            SignalStep = 0;
        }

        public void ReportPatrolKill()
        {
            if (FloorHost && PatrolActive) RPC_FloorBell(1);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_FloorBell(int count) => onBell.Invoke(count);
    }
}
