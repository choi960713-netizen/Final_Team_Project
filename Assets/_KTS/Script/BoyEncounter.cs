using System;
using Fusion;
using UnityEngine;
using UnityEngine.Events;

namespace KTS
{
    public sealed partial class StoryQuestManager
    {
        [Header("2층 도련님 · 화장실 → 복도 → 여가실 문 앞 → 대화 위치")]
        [SerializeField] private Transform[] boyRoute = Array.Empty<Transform>();
        [SerializeField, Tooltip("여가실 안에서만 의뢰 수락 가능 (월드 좌표)")]
        private Bounds boyLounge = new Bounds(new Vector3(13.5f, 9f, .2f), new Vector3(18f, 4f, 10.6f));
        [SerializeField] private GameObject boyVisual;
        [SerializeField] private RuntimeAnimatorController boyController;
        [SerializeField, Min(.1f)] private float boyScale = 2.16f;
        [SerializeField, Range(1, 4)] private float boyApproach = 2.4f;
        [SerializeField, Range(.3f, 3)] private float boyDelay = 1.1f;
        [SerializeField, Range(0, .7f)] private float boyVariation = .35f;
        [SerializeField, TextArea(2, 4)] private string boyOffer =
            "엄마가 저 그림 속에 갇혀 있어요. 엄마가 그려진 초상화를 모두 치워 주세요. 대신 제가 락픽을 고쳐 드릴게요.";
        [SerializeField, TextArea(1, 3)] private string boyThanks =
            "이제 서관의 문도 열 수 있어요. 서재에서 중앙홀 열쇠를 찾아보세요.";
        [Header("도련님 AI 연결")]
        [SerializeField, Tooltip("켜면 Host AI가 TryAdvanceBoy를 호출해야 다음 지점으로 이동합니다.")]
        private bool externalBoyMovement;
        [SerializeField, Tooltip("팀원 AI가 모델까지 표시할 때만 켭니다.")] private bool externalBoyVisual;
        [SerializeField] private UnityEvent<Vector3> onBoyPointHost = new();
        [SerializeField] private UnityEvent<Vector3> onBoyPointView = new();
        [SerializeField] private UnityEvent onBoyAcceptedHost = new();
        [SerializeField] private UnityEvent onBoyHiddenView = new();

        // 0은 미등장, 1부터 경로 순서. 위치와 방향은 Host가 한 번만 정한다.
        [Networked] public int BoyStep { get; private set; }
        [Networked] public Vector3 BoyPosition { get; private set; }
        [Networked] private float BoyYaw { get; set; }
        [Networked] private TickTimer BoyDelayTimer { get; set; }
        [Networked] private TickTimer BoyThanksTimer { get; set; }
        private GameObject boyModel;
        private int drawnBoyStep;
        private float boyRevealAt;

        private bool BoyConfigured => waitForBoyEncounter && boyRoute != null && boyRoute.Length >= 3;
        public bool BoyAtDoor => BoyConfigured && BoyStep == boyRoute.Length - 1;
        public bool BoyInLounge => BoyConfigured && BoyStep == boyRoute.Length;

        private void PlaceBoy(int index)
        {
            Transform point = boyRoute[index];
            if (!point) return;
            Vector3 position = point.position;
            if (index > 0 && index < boyRoute.Length - 2)
            {
                Vector2 offset = UnityEngine.Random.insideUnitCircle * boyVariation;
                position += new Vector3(offset.x, 0, offset.y);
            }
            BoyPosition = position;
            BoyYaw = point.eulerAngles.y;
            BoyStep = index + 1;
            BoyDelayTimer = TickTimer.CreateFromSeconds(Runner, boyDelay);
            onBoyPointHost?.Invoke(position);
        }

        private bool CanSeeBoy(PlayerInteraction player)
        {
            Vector3 origin = player.RescueEye;
            Vector3 delta = BoyPosition + Vector3.up * 1.05f - origin;
            int count = gameObject.scene.GetPhysicsScene().Raycast(origin, delta.normalized, floorHits,
                delta.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == floorHits.Length) return false;
            for (int i = 0; i < count; i++)
                if (!floorHits[i].collider.GetComponentInParent<PlayerInteraction>()) return false;
            return true;
        }

        // 외부 AI도 동일한 Host 거리, 시야, 재진입 조건을 통과해야 한다.
        public bool TryAdvanceBoy(GameObject actor)
        {
            if (!FloorHost || !BoyConfigured || !actor || BoyStep < 1 || BoyAtDoor || BoyInLounge ||
                !BoyDelayTimer.ExpiredOrNotRunning(Runner) || !actor.TryGetComponent(out PlayerInteraction player) ||
                !Living(player.Object) || player.Shelter || !boyRoute[BoyStep]) return false;
            if (SecondFloorStage != FloorStage.MeetBoy && SecondFloorStage != FloorStage.FollowBoy) return false;
            Vector3 delta = actor.transform.position - BoyPosition;
            if (Mathf.Abs(delta.y) > 1.5f || delta.sqrMagnitude > boyApproach * boyApproach || !CanSeeBoy(player))
                return false;
            if (BoyStep == 1) BoyEncountered();
            PlaceBoy(BoyStep);
            return true;
        }

        private void TickBoy()
        {
            if (!BoyConfigured || (SecondFloorStage != FloorStage.MeetBoy && SecondFloorStage != FloorStage.FollowBoy)) return;
            if (BoyStep == 0)
            {
                if (DoorOpened(FloorDoor.Bathroom)) PlaceBoy(0);
                return;
            }
            if (BoyAtDoor)
            {
                if (DoorOpened(FloorDoor.Lounge)) PlaceBoy(BoyStep);
                return;
            }
            if (BoyInLounge || externalBoyMovement || !BoyDelayTimer.ExpiredOrNotRunning(Runner)) return;
            foreach (var id in Runner.ActivePlayers)
                if (Runner.TryGetPlayerObject(id, out var actor) && actor && TryAdvanceBoy(actor.gameObject)) break;
        }

        private bool FacingBoy(PlayerInteraction player, Ray ray, float range)
        {
            if (!BoyInLounge || !boyLounge.Contains(player.transform.position) || SecondFloorStage != FloorStage.FollowBoy || player.HeldItem || player.Shelter ||
                !BoyDelayTimer.ExpiredOrNotRunning(Runner)) return false;
            var bounds = new Bounds(BoyPosition + Vector3.up * .95f, new Vector3(1.1f, 1.9f, 1.1f));
            return bounds.IntersectRay(ray, out float distance) && distance <= range && CanSeeBoy(player);
        }

        internal bool TalkToBoy(PlayerInteraction player, Ray ray, float range)
        {
            if (!FloorHost || !Living(player.Object) || !FacingBoy(player, ray, range)) return false;
            if (!OwnsFloorItem(player.Object, FloorItem.Lockpick)) return true;
            AcceptBoyRequest();
            return true;
        }

        internal string BoyMessage(PlayerInteraction player, Ray ray, float range)
        {
            if (!BoyConfigured || BoyStep == 0) return null;
            if (UpgradedPick)
                return BoyThanksTimer.ExpiredOrNotRunning(Runner) ? null : "도련님   |   락픽 강화 완료\n" + boyThanks;
            if (BoyInLounge)
            {
                if (FacingBoy(player, ray, range))
                    return "도련님   |   엄마를 구해주세요\n" + boyOffer + "\n" +
                        (OwnsFloorItem(player.Object, FloorItem.Lockpick) ? "[E] 의뢰 수락" : "락픽을 가진 팀원이 수락할 수 있습니다.");
            }
            Vector3 to = BoyPosition - player.transform.position;
            if (Mathf.Abs(to.y) > 3 || to.sqrMagnitude > 900) return null;
            if (BoyStep == 1 && to.sqrMagnitude < 64) return "도련님   |   이쪽이에요. 저를 따라오세요…";
            if (BoyAtDoor && to.sqrMagnitude < 25) return "도련님   |   락픽으로 여가실 문을 열어 주세요.";
            if (BoyInLounge && !boyLounge.Contains(player.transform.position)) return "여가실 안으로 들어가세요.";
            if (BoyInLounge && to.sqrMagnitude < 16) return "도련님을 바라보고 의뢰를 확인하세요.";
            float angle = Vector3.SignedAngle(Vector3.ProjectOnPlane(ray.direction, Vector3.up), to, Vector3.up);
            string direction = Mathf.Abs(angle) < 25 ? "앞" : Mathf.Abs(angle) > 150 ? "뒤" : angle < 0 ? "왼쪽" : "오른쪽";
            return $"도련님 따라가기   |   {direction}   {to.magnitude:0} m";
        }

        private void RenderBoy()
        {
            if (!BoyConfigured || BoyStep == 0) return;
            if (UpgradedPick && BoyThanksTimer.ExpiredOrNotRunning(Runner))
            {
                if (drawnBoyStep != 0) ClearBoy();
                return;
            }
            if (drawnBoyStep != BoyStep)
            {
                drawnBoyStep = BoyStep;
                onBoyPointView?.Invoke(BoyPosition);
                if (externalBoyVisual || !boyVisual) return;
                if (!boyModel)
                {
                    boyModel = Instantiate(boyVisual, transform);
                    boyModel.name = "Quest Boy";
                    boyModel.transform.localScale = Vector3.one * boyScale;
                    var animator = boyModel.GetComponentInChildren<Animator>(true);
                    if (animator)
                    {
                        animator.applyRootMotion = false;
                        if (boyController) animator.runtimeAnimatorController = boyController;
                    }
                }
                boyModel.SetActive(false);
                boyModel.transform.SetPositionAndRotation(BoyPosition, Quaternion.Euler(0, BoyYaw, 0));
                boyRevealAt = Time.unscaledTime + .22f;
            }
            if (boyModel && !boyModel.activeSelf && Time.unscaledTime >= boyRevealAt) boyModel.SetActive(true);
        }

        private void ClearBoy()
        {
            if (boyModel) Destroy(boyModel);
            boyModel = null;
            if (drawnBoyStep != 0) onBoyHiddenView?.Invoke();
            drawnBoyStep = 0;
        }
    }
}
