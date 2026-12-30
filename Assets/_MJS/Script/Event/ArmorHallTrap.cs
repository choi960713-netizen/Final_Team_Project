using System;
using System.Collections.Generic;
using Fusion;
using UnityEngine;
using KTS;

namespace MJS
{
    /// <summary>
    /// [MJS] 동관 1차: 연결홀 갑옷 4단계 함정 (호스트가 단계 확정, 모든 화면 동일).
    ///   단계 0 벽면 정렬 -> 1 소폭 축소 -> 2 대폭 축소 -> 3 최대 축소 + 공격
    /// - 마이크 소음/달리기: 태수 공통 소음 시스템이 호스트에서 ReportNoise / ReportRunning 호출
    /// - 주방 방문 후 복귀: 호스트에서 OnKitchenReturn() 호출 (팀 최초 1회만 한 단계 추가 축소)
    /// - 라운드 재시작: 호스트에서 ResetTrap()
    /// 위치는 [Networked] 값(시작거리/목표거리/시작틱)으로 계산 -> 모든 피어/중간 접속자가 같은 위치.
    /// 갑옷에는 이동할 몸체(body) 트랜스폼을 지정하고 콜라이더는 body 자식에 둔다.
    /// </summary>
    public class ArmorHallTrap : NetworkBehaviour
    {
        [Serializable]
        public class ArmorUnit
        {
            public Transform body;
            [Tooltip("body 부모 기준 로컬 방향. 복도 중앙을 향하게 (예: 왼쪽 벽 갑옷 = (1,0,0))")]
            public Vector3 closeDirection = Vector3.right;
            [Tooltip("공격 때 휘두를 팔/무기 (선택)")]
            public Transform swingArm;
            [HideInInspector] public Vector3 startPos;
            [HideInInspector] public Quaternion armRest;
            [HideInInspector] public float attackStart = -999f;
        }

        [Header("갑옷")]
        [SerializeField] private ArmorUnit[] armors;

        [Header("통로 크기 (Inspector 조정)")]
        [Tooltip("벽에 붙은 상태의 통로 폭(m). 양쪽 갑옷이 모두 밀려나오는 기준")]
        [SerializeField] private float hallWidth = 4f;
        [Tooltip("최대 단계에서도 남길 최소 통로 폭(m). 플레이어/필수 짐이 지나갈 수 있어야 함")]
        [SerializeField] private float minPassageWidth = 1.2f;
        [Tooltip("단계별 이동 비율 (0~1). 인덱스 = 단계. 길이 4 권장")]
        [SerializeField] private float[] stageFractions = { 0f, 0.3f, 0.7f, 1f };
        [SerializeField] private float moveSpeed = 0.6f;      // m/s

        [Header("반응 (호스트)")]
        [SerializeField] private Collider hallZone;           // 연결홀 구역(선택). 없으면 reactRadius
        [SerializeField] private float reactRadius = 12f;
        [Tooltip("단계 1,2,3 으로 올라가는 경계값 (경계도 누적)")]
        [SerializeField] private float[] stageThresholds = { 1f, 2.5f, 4f };
        [SerializeField] private float noiseToAlert = 1f;     // 소음 크기(0~1) x 이 값
        [SerializeField] private float runAlert = 0.4f;
        [SerializeField] private float noiseCooldown = 0.5f;  // 연속 소음이 매 프레임 쌓이지 않게

        [Header("공격 (최대 단계)")]
        [SerializeField] private float attackRange = 1.0f;
        [SerializeField] private int attackDamage = 1;
        [SerializeField] private float attackInterval = 1.5f;
        [SerializeField] private float swingAngle = 70f;
        [SerializeField] private float swingTime = 0.4f;
        [SerializeField] private LayerMask playerMask = ~0;

        [Header("소리 (선택, 각 피어 로컬)")]
        [SerializeField] private AudioSource moveSfx;
        [SerializeField] private AudioSource attackSfx;

        [Networked] public int Stage { get; private set; }
        [Networked] private float Alert { get; set; }
        [Networked] private NetworkBool KitchenApplied { get; set; }
        [Networked] private float StartDist { get; set; }
        [Networked] private float TargetDist { get; set; }
        [Networked] private int MoveStartTick { get; set; }

        private int MaxStage => Mathf.Max(0, stageFractions.Length - 1);
        private float MaxClose => Mathf.Max(0f, (hallWidth - minPassageWidth) * 0.5f);
        private int shownStage = -1;
        private float lastNoise = -999f;
        private TickTimer attackTimer;
        private readonly Collider[] buf = new Collider[8];
        private readonly HashSet<PlayerStatus> hitSet = new HashSet<PlayerStatus>();

        private void Awake()
        {
            foreach (var a in armors)
            {
                if (a.body) a.startPos = a.body.localPosition;
                if (a.swingArm) a.armRest = a.swingArm.localRotation;
            }
        }

        private bool Ready => Object != null && Object.IsValid;
        private bool IsHost => Ready && HasStateAuthority;

        // ───────── 호스트에서 호출 (태수 소음 시스템 / 주방 복귀 신호) ─────────
        public void ReportNoise(Vector3 position, float loudness01)
        {
            if (!CanReact(position)) return;
            AddAlert(Mathf.Max(0f, loudness01) * noiseToAlert);
        }

        public void ReportRunning(Vector3 position)
        {
            if (!CanReact(position)) return;
            AddAlert(runAlert);
        }

        /// <summary>주방 방문 후 연결홀 첫 복귀. 팀 최초 1회만 한 단계 추가 축소.</summary>
        public void OnKitchenReturn()
        {
            if (!IsHost || KitchenApplied) return;
            KitchenApplied = true;
            if (Stage < MaxStage)
            {
                int next = Stage + 1;
                Alert = Mathf.Max(Alert, ThresholdOf(next));
                SetStage(next);
            }
        }

        /// <summary>라운드 재시작: 모든 상태 초기화</summary>
        public void ResetTrap()
        {
            if (!IsHost) return;
            Stage = 0; Alert = 0f; KitchenApplied = false;
            StartDist = 0f; TargetDist = 0f; MoveStartTick = Runner.Tick.Raw;
        }

        private bool CanReact(Vector3 pos)
        {
            if (!IsHost || Stage >= MaxStage) return false;
            if (Time.time - lastNoise < noiseCooldown) return false;
            bool inside = hallZone ? hallZone.bounds.Contains(pos)
                                   : (pos - transform.position).sqrMagnitude <= reactRadius * reactRadius;
            if (!inside) return false;
            lastNoise = Time.time;
            return true;
        }

        private float ThresholdOf(int stage) =>
            stage >= 1 && stage - 1 < stageThresholds.Length ? stageThresholds[stage - 1] : float.MaxValue;

        private void AddAlert(float amount)
        {
            Alert += amount;
            int s = 0;
            for (int i = 1; i <= MaxStage; i++) if (Alert >= ThresholdOf(i)) s = i;
            if (s > Stage) SetStage(s);
        }

        private void SetStage(int s)
        {
            s = Mathf.Clamp(s, 0, MaxStage);
            StartDist = CurrentDist();
            TargetDist = MaxClose * Mathf.Clamp01(stageFractions[s]);
            MoveStartTick = Runner.Tick.Raw;
            Stage = s;
            attackTimer = TickTimer.CreateFromSeconds(Runner, attackInterval);
        }

        // ───────── 위치 (네트워크 값만으로 계산 -> 모든 피어 동일) ─────────
        private float CurrentDist()
        {
            if (!Ready) return 0f;
            float elapsed = Mathf.Max(0, Runner.Tick.Raw - MoveStartTick) * Runner.DeltaTime;
            return Mathf.MoveTowards(StartDist, TargetDist, moveSpeed * elapsed);
        }

        private void ApplyPositions()
        {
            float d = CurrentDist();
            foreach (var a in armors)
                if (a.body) a.body.localPosition = a.startPos + a.closeDirection.normalized * d;
        }

        public override void Spawned() { ApplyPositions(); shownStage = Stage; }

        public override void FixedUpdateNetwork()
        {
            ApplyPositions();
            if (!HasStateAuthority || Stage < MaxStage || MaxStage == 0) return;
            if (!attackTimer.ExpiredOrNotRunning(Runner)) return;

            hitSet.Clear();
            var phys = gameObject.scene.GetPhysicsScene();
            for (int i = 0; i < armors.Length; i++)
            {
                var a = armors[i];
                if (!a.body) continue;
                int n = phys.OverlapSphere(a.body.position, attackRange, buf, playerMask, QueryTriggerInteraction.Ignore);
                bool hit = false;
                for (int k = 0; k < n; k++)
                {
                    var ps = buf[k] ? buf[k].GetComponentInParent<PlayerStatus>() : null;
                    if (ps == null || ps.IsDead || !hitSet.Add(ps)) continue;
                    ps.TakeDamage(attackDamage);
                    hit = true;
                }
                if (hit) RPC_AttackFx(i);
            }
            if (hitSet.Count > 0) attackTimer = TickTimer.CreateFromSeconds(Runner, attackInterval);
        }

        [Rpc(RpcSources.StateAuthority, RpcTargets.All)]
        private void RPC_AttackFx(int index)
        {
            if (index >= 0 && index < armors.Length) armors[index].attackStart = Time.time;
            if (attackSfx) attackSfx.Play();
        }

        public override void Render()
        {
            if (Stage != shownStage)
            {
                if (shownStage != -1 && moveSfx) moveSfx.Play();
                shownStage = Stage;
            }
            ApplyPositions();
            foreach (var a in armors)
            {
                if (!a.swingArm) continue;
                float t = (Time.time - a.attackStart) / Mathf.Max(0.01f, swingTime);
                a.swingArm.localRotation = (t >= 0f && t <= 1f)
                    ? a.armRest * Quaternion.Euler(Mathf.Sin(t * Mathf.PI) * swingAngle, 0f, 0f)
                    : a.armRest;
            }
        }

        private void OnDrawGizmosSelected()
        {
            if (armors == null) return;
            foreach (var a in armors)
            {
                if (a == null || !a.body) continue;
                Transform p = a.body.parent;
                Vector3 dir = p ? p.TransformDirection(a.closeDirection.normalized) : a.closeDirection.normalized;
                Gizmos.color = Color.red;
                Gizmos.DrawLine(a.body.position, a.body.position + dir * MaxClose);
                Gizmos.DrawWireSphere(a.body.position, attackRange);
            }
        }

        [ContextMenu("테스트/경계 +1단계 (Host, 플레이 중)")] private void TestStageUp() { if (IsHost) { Alert = Mathf.Max(Alert, ThresholdOf(Stage + 1)); SetStage(Stage + 1); } }
        [ContextMenu("테스트/소음 (Host, 플레이 중)")] private void TestNoise() { ReportNoise(transform.position, 1f); }
        [ContextMenu("테스트/주방 복귀 (Host, 플레이 중)")] private void TestKitchen() { OnKitchenReturn(); }
        [ContextMenu("테스트/초기화 (Host, 플레이 중)")] private void TestReset() { ResetTrap(); }
    }
}
