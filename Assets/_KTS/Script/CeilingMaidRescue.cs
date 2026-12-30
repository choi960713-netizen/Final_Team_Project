using System;
using System.Collections.Generic;
using Fusion;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

namespace KTS
{
    public sealed partial class StoryQuestManager
    {
        [Serializable]
        public sealed class CeilingMaidSettings
        {
            [Min(0.5f)] public float rescueSeconds = 5f;
            [Min(0.1f)] public float beamSeconds = 3f;
            [Min(0.1f)] public float interactRange = 2.5f;
            [Range(5, 90)] public float interactHalfAngle = 35f;
            [Min(0.1f)] public float beamRange = 10f;
            [Min(0)] public float retryDelay = 5f;
            [Min(0)] public float rescueNoiseRadius = 9f;
            public LayerMask obstructionMask = Physics.DefaultRaycastLayers;
            public bool debugMaid;
            [Header("Host · 인수는 피해 플레이어 루트")]
            public UnityEvent<GameObject> onAttached = new();
            public UnityEvent<GameObject> onRescued = new();
            public UnityEvent<GameObject> onTimeout = new();
            [Tooltip("구조, 사망, 접속 해제 등 모든 종료 시 AI 상태 정리")]
            public UnityEvent onReleased = new();
            [Header("전체 화면 · 모델과 애니메이션 전용")]
            public UnityEvent<GameObject> onShowAttached = new();
            public UnityEvent onHideAttached = new();
        }

        [Header("동관 · 천장의 메이드")]
        [SerializeField] private CeilingMaidSettings ceilingMaid = new();
        [Networked] public NetworkObject MaidVictim { get; private set; }
        [Networked] private TickTimer MaidDeadline { get; set; }
        [Networked] private TickTimer MaidRetry { get; set; }
        [Networked] public float MaidLightProgress { get; private set; }
        public float MaidSecondsLeft => IsReady ? MaidDeadline.RemainingTime(Runner) ?? 0f : 0f;

        // 같은 틱을 두 번 더하지 않고, 조사하지 않은 틱이 하나라도 있으면 처음부터 센다.
        internal struct BeamStreak
        {
            private int lastTick;
            private int count;
            internal float Advance(int tick, float deltaTime)
            {
                if (count == 0 || tick != lastTick)
                    count = count > 0 && tick == lastTick + 1 ? count + 1 : 1;
                lastTick = tick;
                return count * deltaTime;
            }
        }

        private readonly Dictionary<NetworkId, BeamStreak> illuminatedTicks = new();
        private readonly RaycastHit[] rescueHits = new RaycastHit[24];
        private NetworkObject shownVictim;
        private enum ReleaseReason { Cancelled, Rescued, Timeout }

        // AI의 Host 기습 이벤트에서 호출한다. 접근이나 복도 입장만으로 사망 타이머가 시작되지는 않는다.
        public void AttachCeilingMaid(GameObject player) => TryAttachCeilingMaid(player);

        public bool TryAttachCeilingMaid(GameObject player)
        {
            if (!IsReady || !HasStateAuthority || !player || !east.enabled || !IsComplete(EastWingStory.Hall) ||
                IsComplete(EastWingStory.Complete) || MaidDeadline.IsRunning || !MaidRetry.ExpiredOrNotRunning(Runner))
                return false;
            var victim = player.GetComponentInParent<PlayerInteraction>();
            if (!Alive(victim) || victim.Shelter || !east.longHall.Contains(victim.transform.position) ||
                !Runner.TryGetPlayerObject(victim.Object.InputAuthority, out var registered) || registered != victim.Object)
                return false;

            illuminatedTicks.Clear();
            MaidLightProgress = 0;
            MaidVictim = victim.Object;
            MaidDeadline = TickTimer.CreateFromSeconds(Runner, Mathf.Max(0.5f, ceilingMaid.rescueSeconds));
            if (ceilingMaid.debugMaid) print($"[CeilingMaid] 부착 {victim.Object.InputAuthority}");
            ceilingMaid.onAttached?.Invoke(victim.gameObject);
            return true;
        }

        private bool Alive(PlayerInteraction p) => p && p.Object && p.Object.IsValid && p.Runner == Runner &&
            p.TryGetComponent(out PlayerStatus status) && status.MaxHealth > 0 && !status.IsEliminated;

        private bool Solo()
        {
            int players = 0;
            foreach (var id in Runner.ActivePlayers)
                if (++players > 1) return false;
            return players == 1;
        }

        // 서버에서는 매 틱 피해자의 상체와 구조자의 실제 시선 사이에 가림막이 있는지 검사한다.
        private bool Reaches(PlayerInteraction helper, PlayerInteraction victim, Vector3 forward, bool light)
        {
            Vector3 origin = helper.RescueEye;
            Vector3 delta = Vector3.Lerp(victim.transform.position, victim.RescueEye, 0.82f) - origin;
            float distance = delta.magnitude;
            if (distance < 0.001f || !float.IsFinite(distance) || !float.IsFinite(forward.sqrMagnitude)) return false;
            if (light)
            {
                if (distance > ceilingMaid.beamRange || !helper.TryGetComponent(out PlayerFlashlight lamp) ||
                    !lamp.CoversRescueTarget(forward, delta)) return false;
            }
            else if (distance > ceilingMaid.interactRange ||
                Vector3.Angle(forward, delta) > ceilingMaid.interactHalfAngle) return false;

            int count = gameObject.scene.GetPhysicsScene().Raycast(origin, delta / distance, rescueHits,
                distance, ceilingMaid.obstructionMask, QueryTriggerInteraction.Ignore);
            if (count == rescueHits.Length) return false;
            for (int i = 0; i < count; i++)
            {
                var t = rescueHits[i].collider.transform;
                if (!t.IsChildOf(helper.transform) && !t.IsChildOf(victim.transform)) return false;
            }
            return true;
        }

        internal bool RescueKey(PlayerInteraction helper, Vector2 aim, bool pressed)
        {
            if (!HasStateAuthority || !MaidDeadline.IsRunning || !Alive(helper) || helper.Shelter ||
                !float.IsFinite(aim.x) || !float.IsFinite(aim.y) ||
                !MaidVictim || !MaidVictim.IsValid || !MaidVictim.TryGetComponent(out PlayerInteraction victim) ||
                !Alive(victim)) return false;
            bool self = helper == victim;
            bool canRescue = self ? Solo() : Reaches(helper, victim, Quaternion.Euler(aim.x, aim.y, 0) * Vector3.forward, false);
            if (canRescue && pressed && !MaidDeadline.Expired(Runner))
                ReleaseMaid(ReleaseReason.Rescued, helper);
            // 피해자가 옷장에 들어가거나 구조자가 같은 E 입력으로 짐을 내려놓는 것을 막는다.
            return self || canRescue;
        }

        private void TickMaid()
        {
            if (!MaidDeadline.IsRunning) return;
            if (!MaidVictim || !MaidVictim.IsValid || !MaidVictim.TryGetComponent(out PlayerInteraction victim) ||
                !Alive(victim) || IsComplete(EastWingStory.Complete))
            {
                ReleaseMaid(ReleaseReason.Cancelled);
                return;
            }
            if (MaidDeadline.Expired(Runner))
            {
                ReleaseMaid(ReleaseReason.Timeout);
                return;
            }

            float best = 0;
            float required = Mathf.Clamp(ceilingMaid.beamSeconds, Runner.DeltaTime,
                Mathf.Max(Runner.DeltaTime, ceilingMaid.rescueSeconds - Runner.DeltaTime));
            foreach (var id in Runner.ActivePlayers)
            {
                if (!Runner.TryGetPlayerObject(id, out var obj) || !obj || !obj.IsValid || obj == MaidVictim) continue;
                if (!obj.TryGetComponent(out PlayerInteraction helper) || !Alive(helper) || helper.Shelter ||
                    !obj.TryGetComponent(out PlayerMovement movement) ||
                    !Reaches(helper, victim, movement.ViewRotation(false) * Vector3.forward, true))
                {
                    illuminatedTicks.Remove(obj.Id);
                    continue;
                }

                // 여러 명의 시간을 합산하지 않는다. 한 명이 연속 조사에 성공하면 구조한다.
                illuminatedTicks.TryGetValue(obj.Id, out var streak);
                float elapsed = streak.Advance((int)Runner.Tick, Runner.DeltaTime);
                illuminatedTicks[obj.Id] = streak;
                if (elapsed + 0.00001f >= required)
                {
                    ReleaseMaid(ReleaseReason.Rescued, helper);
                    return;
                }
                best = Mathf.Max(best, elapsed / required);
            }
            MaidLightProgress = best;
        }

        private void ReleaseMaid(ReleaseReason reason, PlayerInteraction helper = null)
        {
            var victim = MaidVictim;
            MaidDeadline = TickTimer.None;
            MaidVictim = null;
            MaidLightProgress = 0;
            MaidRetry = TickTimer.CreateFromSeconds(Runner, Mathf.Max(Runner.DeltaTime, ceilingMaid.retryDelay));
            illuminatedTicks.Clear();
            if (ceilingMaid.debugMaid) print($"[CeilingMaid] 종료 {reason}");
            if (reason == ReleaseReason.Timeout && victim && victim.IsValid)
            {
                var status = victim.GetComponent<PlayerStatus>();
                status.TakeDamage(status.Health);
                ceilingMaid.onTimeout?.Invoke(victim.gameObject);
            }
            else if (reason == ReleaseReason.Rescued && helper)
            {
                ceilingMaid.onRescued?.Invoke(victim.gameObject);
                ReportNoise(MansionNoiseKind.Rescue, victim.transform.position, 1, ceilingMaid.rescueNoiseRadius, helper.gameObject);
            }
            ceilingMaid.onReleased?.Invoke();
        }

        private void RenderMaid(NetworkObject victim)
        {
            if (ReferenceEquals(shownVictim, victim)) return;
            if (!ReferenceEquals(shownVictim, null)) ceilingMaid.onHideAttached?.Invoke();
            shownVictim = victim;
            if (corridorHorror)
            {
                if (victim) corridorHorror.Follow(victim.transform);
                else corridorHorror.StopFollow();
            }
            if (victim) ceilingMaid.onShowAttached?.Invoke(victim.gameObject);
        }

        internal bool RescuePrompt(PlayerInteraction local, Vector3 forward, out string text)
        {
            text = null;
            if (!MaidVictim || !MaidVictim.IsValid || !MaidVictim.TryGetComponent(out PlayerInteraction victim)) return false;
            string seconds = $"{MaidSecondsLeft:0.0}초";
            if (local == victim)
                text = Solo() ? $"메이드가 등에 붙었다!  {seconds}\n[E] 떼어내기" :
                    $"메이드가 등에 붙었다!  {seconds}\n팀원에게 구조를 요청하세요";
            else if (Reaches(local, victim, forward, false))
                text = $"메이드 습격  {seconds}\n[E] 동료 구조";
            else if (local.TryGetComponent(out PlayerMovement movement) &&
                Reaches(local, victim, movement.ViewRotation(true) * Vector3.forward, true))
                text = $"손전등으로 구조 중  {seconds}\n계속 비추세요";
            return text != null;
        }

#if UNITY_EDITOR
        [ContextMenu("천장 메이드 테스트 · 긴 복도에서 부착 (Host)")]
        private void TestCeilingMaid()
        {
            if (!Application.isPlaying || !IsReady || !HasStateAuthority ||
                !Runner.TryGetPlayerObject(Runner.LocalPlayer, out var local) || !local ||
                !TryAttachCeilingMaid(local.gameObject))
                Debug.LogWarning("[CeilingMaid] 동관 주방을 거쳐 긴 복도에 들어간 Host로 실행하세요.", this);
        }
#endif
    }
}
