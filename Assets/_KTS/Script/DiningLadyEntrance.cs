using Fusion;
using UnityEngine;
using UnityEngine.AI;

namespace KTS
{
    public sealed partial class StoryQuestManager
    {
        [HideInInspector] public Mesh banquetSeats, banquetTop;
#if UNITY_EDITOR
        public static System.Action<StoryQuestManager> PrepareBanquet;
#endif
        [Networked] private TickTimer LadyIntro { get; set; }
        [Networked] private Vector3 LadyOrigin { get; set; }
        [Networked] private NetworkId LadyFirstItem { get; set; }
        public bool LadyEmerging => LadyActive && LadyIntro.IsRunning;
        public Vector3 LadyExitPosition => LadyPosition;

        private Transform diningTable, shakingTable, brokenSeats;
        private MeshRenderer originalDiningMesh;
        [SerializeField] private MJS.DiningReentryHorror diningReentry;
        [SerializeField] private Transform tableMotion;
        private bool reentryPlaying, reentryStopped;
        private bool searchedTable;
        private bool originalEnabled;
        private bool localBake;
        private bool waitingForLadyTarget;

        public Transform FindBanquetTable()
        {
            if (diningLady.banquetModel) return diningLady.banquetModel;
            foreach (var root in gameObject.scene.GetRootGameObjects())
                if (root.name == "Mansion_Interior_Props_Root")
                    return root.transform.Find("1F_BanquetHall/RE_BanquetEnsemble_GrandHaunted");
            return null;
        }

        private Transform TableRoot()
        {
            if (!searchedTable)
            {
                searchedTable = true;
                diningTable = FindBanquetTable();
            }
            return diningTable;
        }

        private Transform MakePart(Mesh mesh)
        {
            var part = new GameObject(mesh.name);
            part.transform.SetParent(diningTable, false);
            part.layer = originalDiningMesh.gameObject.layer;
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = originalDiningMesh.sharedMaterials;
            renderer.shadowCastingMode = originalDiningMesh.shadowCastingMode;
            renderer.receiveShadows = originalDiningMesh.receiveShadows;
            renderer.renderingLayerMask = originalDiningMesh.renderingLayerMask;
            return part.transform;
        }

        private void ShowBrokenSeat()
        {
            if (originalDiningMesh || !TableRoot()) return;
            originalDiningMesh = diningTable.GetComponentInChildren<MeshRenderer>(true);
            if (!originalDiningMesh) return;
            originalEnabled = originalDiningMesh.enabled;
#if UNITY_EDITOR
            if (!banquetTop)
            {
                PrepareBanquet?.Invoke(this);
                localBake = banquetTop;
            }
#endif
            if (!banquetTop || !banquetSeats)
            {
                Debug.LogWarning("[East] 식탁 연출 메시가 없습니다.", this);
                return;
            }
            brokenSeats = MakePart(banquetSeats);
            shakingTable = MakePart(banquetTop);
            originalDiningMesh.enabled = false;
        }

        private void RestoreDiningRoom()
        {
            if (originalDiningMesh) originalDiningMesh.enabled = originalEnabled;
            if (brokenSeats) Destroy(brokenSeats.gameObject);
            if (shakingTable) Destroy(shakingTable.gameObject);
            originalDiningMesh = null;
            if (diningReentry && reentryPlaying) diningReentry.StateReentry(false);
            reentryPlaying = reentryStopped = false;
            searchedTable = false;
            if (localBake)
            {
                Destroy(banquetSeats);
                Destroy(banquetTop);
                localBake = false;
                banquetSeats = banquetTop = null;
            }
        }

        private float ShakeTime => Mathf.Max(.1f, diningLady.shakeSeconds);
        private float RiseTime => Mathf.Max(.15f, diningLady.burstSeconds);
        private float IntroElapsed => ShakeTime + RiseTime - (LadyIntro.RemainingTime(Runner) ?? 0f);

        private void BeginEntrance(PlayerInteraction player)
        {
            waitingForLadyTarget = false;
            var table = TableRoot();
            Vector3 feet = player.transform.position;
            if (table)
            {
                // 양쪽 의자 사이의 빈 틈을 사용한다. 물리용 식탁과 NavMesh는 고정한다.
                Vector3 local = table.InverseTransformPoint(feet);
                float side = local.x < 0 ? -1 : 1;
                float gap = local.z >= 0 ? 2.14f : -2.14f;
                LadyOrigin = table.TransformPoint(0, .12f, gap);
                LadyPosition = table.TransformPoint(side * 2.96f, 0, gap);
            }
            else
            {
                LadyPosition = feet + Vector3.ProjectOnPlane(east.table.center - feet, Vector3.up).normalized * 2.8f;
                LadyOrigin = LadyPosition;
            }
            if (diningLady.spawnPoint) LadyPosition = diningLady.spawnPoint.position;
            if (NavMesh.SamplePosition(LadyPosition, out var hit, .9f, NavMesh.AllAreas))
                LadyPosition = hit.position;
            FaceLady(feet);
            LadyMotion = 4;
            LadyFirstItem = player.HeldItem ? player.HeldItem.Id : default;
            LadyIntro = TickTimer.CreateFromSeconds(Runner, ShakeTime + RiseTime);
            nextPath = TickTimer.None;
        }

        private void FinishEntrance(NetworkObject target)
        {
            LadyIntro = TickTimer.None;
            ladyDelay = TickTimer.CreateFromSeconds(Runner, .4f);
            var player = target ? target.GetComponent<PlayerInteraction>() : null;
            var item = player ? player.HeldCarryable : null;
            if (diningLady.disarmOnce && item && item.Object.IsValid && item.Object.Id == LadyFirstItem &&
                item.IsCarried && (item.Carrier == target || item.SecondCarrier == target))
                item.BeginDrop();
            LadyFirstItem = default;
            diningLady.onEmerged?.Invoke(LadyPosition);
            waitingForLadyTarget = !target;
            if (target) diningLady.onAmbush?.Invoke(target.gameObject);
        }

        private void RenderTable()
        {
            if (!IsComplete(EastWingStory.Return)) return;
            ShowBrokenSeat();
            if (!shakingTable) return;
            // 팀원 연출의 미세 진동을 분리한 상판에만 더한다. 원본 식탁 충돌체는 고정한다.
            if (diningReentry && tableMotion)
            {
                if (!reentryPlaying)
                {
                    reentryPlaying = true;
                    if (LadyEmerging || !IsComplete(EastWingStory.Ambush)) diningReentry.PlayReentry();
                    else diningReentry.StateReentry(true);
                }
                if (!reentryStopped && !LadyEmerging && IsComplete(EastWingStory.Ambush))
                {
                    reentryStopped = true;
                    diningReentry.StopShake();
                }
            }
            float t = LadyEmerging ? IntroElapsed / ShakeTime : 1f;
            float pulse = 0;
            if (t > 0 && t < 1)
            {
                // 강도가 다른 세 번의 충격. 정점에서 느려지고 착지 때 빠르게 멈춘다.
                float phase = t < .3f ? t / .3f : t < .65f ? (t - .3f) / .35f : (t - .65f) / .35f;
                pulse = 4 * phase * (1 - phase) * (t < .3f ? .35f : t < .65f ? .6f : 1);
            }
            float lift = diningLady.shakeHeight * pulse;
            shakingTable.localPosition = Vector3.up * lift;
            if (reentryPlaying && tableMotion) shakingTable.localPosition += tableMotion.localPosition;
            shakingTable.localRotation = Quaternion.Euler(lift * 8 * Mathf.Sin(19 * t), 0, lift * 12 * Mathf.Cos(26 * t));
            if (reentryPlaying && tableMotion) shakingTable.localRotation *= tableMotion.localRotation;
        }

        private void RenderBurst()
        {
            float t = Mathf.Clamp01((IntroElapsed - ShakeTime) / RiseTime);
            float slide = 1 - (1 - t) * (1 - t);
            float rise = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.22f, 1f, t));
            Vector3 path = LadyPosition - LadyOrigin;
            float heading = Mathf.Atan2(path.x, path.z) * Mathf.Rad2Deg;
            var point = Vector3.Lerp(LadyOrigin, LadyPosition, slide) + Vector3.up * (.32f * Mathf.Sin(Mathf.PI * rise));
            var facing = Quaternion.Euler(78 * (1 - rise), Mathf.LerpAngle(heading, LadyYaw, rise), 0);
            ladyModel.transform.SetPositionAndRotation(point, facing);
            ladyModel.SetInteger("GhostState", 4);
        }
    }
}
