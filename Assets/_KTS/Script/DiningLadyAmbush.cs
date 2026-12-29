using System;
using Fusion;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;

namespace KTS
{
    public sealed partial class StoryQuestManager
    {
        [Serializable]
        public sealed class DiningLadySettings
        {
            [Tooltip("해제하면 만찬장 재진입 즉시 기습합니다.")]
            public bool waitForTable;
            [Tooltip("비워두면 MainScene 만찬장 식탁을 사용합니다.")]
            public Transform banquetModel;
            [Min(.1f)] public float shakeSeconds = 2.1f;
            [Range(.05f, .45f)] public float shakeHeight = .26f;
            [Min(.15f)] public float burstSeconds = .6f;
            [Tooltip("추격 시작 직전 Host에서 AI에 등장 위치를 전달합니다.")]
            public UnityEvent<Vector3> onEmerged = new();
            public bool disarmOnce = true;
            [Tooltip("팀원 AI가 추격과 공격을 전담할 때 사용합니다. On Ambush에 대상 GameObject를 받는 함수를 연결하세요.")]
            public bool externalAI;
            public UnityEvent<GameObject> onAmbush = new();
            public UnityEvent<GameObject> onTargetChanged = new();
            public UnityEvent onEscape = new();
            [Header("기본 추격 설정")]
            public Transform spawnPoint;
            [Min(.1f)] public float speed = 2.1f;
            [Min(.1f)] public float reach = 1.65f;
            [Min(.1f)] public float windup = .55f;
            [Min(.1f)] public float recovery = 1.8f;
            [Min(0)] public int damage = 1;
            public Bounds foyer = new(new Vector3(11, 1.5f, 11), new Vector3(28, 5, 26));
        }

        [Header("동관 7 · 그만 좀 쳐먹어")]
        [SerializeField] private DiningLadySettings diningLady = new();
        [Networked] public NetworkId LadyTargetId { get; private set; }
        [Networked] private Vector3 LadyPosition { get; set; }
        [Networked] private float LadyYaw { get; set; }
        [Networked] private int LadyMotion { get; set; }
        [Networked] private NetworkBool UsingLadyAI { get; set; }
        public bool LadyActive => IsComplete(EastWingStory.Ambush) && !IsComplete(EastWingStory.Escape);
        internal bool WaitForTable => diningLady.waitForTable;

        private Animator ladyModel;
        private bool ladyModelChecked;
        private TickTimer ladyDelay;
        private TickTimer nextPath;
        private NavMeshPath ladyPath;
        private Vector3 nextCorner;
        private readonly RaycastHit[] ladyHits = new RaycastHit[32];

        private void StartLady(GameObject actor)
        {
            if (!actor || !actor.TryGetComponent(out PlayerInteraction player)) return;
            LadyTargetId = player.Object.Id;
            UsingLadyAI = diningLady.externalAI;
            if (UsingLadyAI && diningLady.onAmbush.GetPersistentEventCount() == 0)
                Debug.LogWarning("[East] External AI가 켜졌습니다. On Ambush 또는 코드 연결을 확인하세요.", this);
            BeginEntrance(player);
        }

        private bool CanHunt(NetworkObject obj)
        {
            if (!obj || !obj.IsValid || !obj.TryGetComponent(out PlayerInteraction player) ||
                player.Shelter || DeathView.Eliminated(player)) return false;
            var p = obj.transform.position;
            return east.banquet.Contains(p) || diningLady.foyer.Contains(p);
        }

        private void FaceLady(Vector3 target)
        {
            Vector3 delta = target - LadyPosition;
            LadyYaw = Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
        }

        private bool LadyBlocked(Vector3 delta)
        {
            int n = gameObject.scene.GetPhysicsScene().Raycast(LadyPosition + Vector3.up, delta.normalized,
                ladyHits, delta.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (n == ladyHits.Length) return true;
            for (int i = 0; i < n; i++)
            {
                Collider hit = ladyHits[i].collider;
                if (!hit.GetComponentInParent<PlayerInteraction>() && !hit.GetComponentInParent<CarryableItem>())
                    return true;
            }
            return false;
        }

        private void TickLady()
        {
            if (!LadyActive) return;
            if (!Runner.TryFindObject(LadyTargetId, out var target) || !CanHunt(target))
            {
                target = null;
                foreach (var id in Runner.ActivePlayers)
                    if (Runner.TryGetPlayerObject(id, out var candidate) && CanHunt(candidate))
                    {
                        target = candidate;
                        break;
                    }
                NetworkId newId = target ? target.Id : default;
                if (LadyTargetId != newId)
                {
                    LadyTargetId = newId;
                    LadyMotion = 0;
                    nextPath = TickTimer.None;
                    if (!LadyEmerging && waitingForLadyTarget && target)
                    {
                        waitingForLadyTarget = false;
                        diningLady.onAmbush?.Invoke(target.gameObject);
                    }
                    else if (!LadyEmerging) diningLady.onTargetChanged?.Invoke(target ? target.gameObject : null);
                }
            }
            if (LadyEmerging)
            {
                if (LadyIntro.Expired(Runner)) FinishEntrance(target);
                return;
            }
            if (UsingLadyAI || !target || !ladyDelay.ExpiredOrNotRunning(Runner)) return;
            // 기본 모델이 누락된 씬에서는 보이지 않는 적이 피해를 주지 않는다.
            if (ladyModelChecked && !ladyModel) return;

            var goal = target.transform.position;
            Vector3 delta = goal - LadyPosition;
            bool close = delta.magnitude <= diningLady.reach && !LadyBlocked(delta);
            FaceLady(goal);
            if (LadyMotion == 3)
            {
                // 출렁이는 문이나 회피로 공격 거리에서 벗어났다면 피해 없음.
                LadyMotion = 6;
                ladyDelay = TickTimer.CreateFromSeconds(Runner, diningLady.recovery);
                if (close && target.TryGetComponent(out PlayerStatus status)) status.TakeDamage(diningLady.damage);
                return;
            }
            if (close)
            {
                LadyMotion = 3;
                ladyDelay = TickTimer.CreateFromSeconds(Runner, diningLady.windup);
                return;
            }

            if (nextPath.ExpiredOrNotRunning(Runner) || (nextCorner - LadyPosition).sqrMagnitude < .01f && LadyMotion == 2)
            {
                nextPath = TickTimer.CreateFromSeconds(Runner, .22f);
                ladyPath ??= new NavMeshPath();
                nextCorner = goal;
                if (NavMesh.CalculatePath(LadyPosition, goal, NavMesh.AllAreas, ladyPath))
                {
                    var corners = ladyPath.corners;
                    for (int i = 1; i < corners.Length; i++)
                    {
                        if ((corners[i] - LadyPosition).sqrMagnitude < .01f) continue;
                        nextCorner = corners[i];
                        break;
                    }
                }
            }
            Vector3 step = Vector3.MoveTowards(LadyPosition, nextCorner, diningLady.speed * Runner.DeltaTime);
            Vector3 move = step - LadyPosition;
            if ((!east.banquet.Contains(step) && !diningLady.foyer.Contains(step)) ||
                move.sqrMagnitude < .000001f || LadyBlocked(move.normalized * (move.magnitude + .22f)))
            {
                LadyMotion = 0;
                return;
            }
            FaceLady(nextCorner);
            LadyPosition = step;
            LadyMotion = 2;
        }

        private void ClearLady()
        {
            RestoreDiningRoom();
            ClearLadyModel();
        }

        private void ClearLadyModel()
        {
            if (ladyModel) Destroy(ladyModel.gameObject);
            ladyModel = null;
            ladyModelChecked = false;
        }

        private void RenderLady()
        {
            RenderTable();
            if (!LadyActive || (UsingLadyAI && !LadyEmerging) || (LadyEmerging && IntroElapsed < ShakeTime))
            {
                if (ladyModel) ClearLadyModel();
                return;
            }
            if (!ladyModelChecked)
            {
                ladyModelChecked = true;
                // 기존 귀신의 AI, NetworkObject, 순찰 상태는 복제하지 않는다.
                foreach (var root in gameObject.scene.GetRootGameObjects())
                {
                    if (root.name != "Ghost01") continue;
                    var model = root.transform.Find("Ghost01_T_Pose");
                    if (!model || !model.TryGetComponent(out Animator source) ||
                        model.GetComponentInChildren<MonoBehaviour>(true)) continue;
                    ladyModel = Instantiate(source, LadyPosition, Quaternion.identity, transform);
                    ladyModel.transform.localScale = source.transform.lossyScale;
                    ladyModel.gameObject.SetActive(true);
                    ladyModel.enabled = true;
                    ladyModel.applyRootMotion = false;
                    ladyModel.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    break;
                }
                if (!ladyModel) Debug.LogWarning("[East] 귀부인 연출용 Ghost01/Ghost01_T_Pose 누락", this);
            }
            if (!ladyModel) return;
            if (LadyEmerging)
            {
                RenderBurst();
                return;
            }
            ladyModel.transform.SetPositionAndRotation(LadyPosition, Quaternion.Euler(0, LadyYaw, 0));
            ladyModel.SetInteger("GhostState", LadyMotion);
        }
    }
}
