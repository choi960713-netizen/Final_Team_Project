using Fusion;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.AI;

namespace KTS
{
    // Optional adapter on the team's Fusion prefab. Called only on State Authority.
    public interface IPortraitGhost
    {
        void BeginPortraitHunt(NetworkObject target, int index);
    }

    public sealed partial class StoryQuestManager
    {
        [Header("부인의 침실 · 대형 초상화")]
        [SerializeField] private CarryableItem bedroomPortrait;
        [SerializeField] private Transform[] portraitGhostPoints;
        [SerializeField] private Animator portraitGhostModel;
        [SerializeField, Min(.1f)] private float portraitGhostScale = 3.1f;
        [SerializeField, Min(.3f)] private float portraitRevealSeconds = 1.3f;
        [SerializeField, Min(.1f)] private float bedroomCutSeconds = 20f;
        internal float BedroomCutDuration => Mathf.Max(.1f, bedroomCutSeconds);
        private GameObject cutMarks;
        internal bool CanCutBedroom(CarryableItem item) => bedroomPortrait && item == bedroomPortrait &&
            RevealComplete && SecondFloorStage == FloorStage.LastPortrait && !FinalLoaded && !FinalDefaced &&
            DoorOpened(FloorDoor.Bedroom) && item.CanCutPortrait;

        [Tooltip("팀원 Fusion AI 프리팹. 비워두면 등장 모델을 유지합니다.")]
        [SerializeField] private NetworkObject portraitGhostAI;
        [SerializeField] private UnityEvent<GameObject, int> onPortraitEncounterHost = new();
        [SerializeField] private UnityEvent<GameObject, GameObject> onPortraitAIHost = new();

        [Networked] public int PortraitGhostCount { get; private set; }
        [Networked] public NetworkObject PortraitTarget { get; private set; }
        [Networked] private Vector3 RevealOrigin { get; set; }
        [Networked] private TickTimer RevealTimer { get; set; }
        [Networked] private NetworkBool RevealComplete { get; set; }
        [Networked] private int GhostAIFlags { get; set; }
        private readonly Animator[] bedroomModels = new Animator[2];
        private readonly NetworkObject[] bedroomAI = new NetworkObject[2];

        internal string BedroomHint(CarryableItem item)
        {
            if (!bedroomPortrait || item != bedroomPortrait) return null;
            if (FinalDefaced) return SecondFloorStage == FloorStage.FindMasterKey
                ? "[E] 훼손된 초상화 조사" : "조사를 마친 초상화";
            if (RevealComplete) return null;
            if (!DoorOpened(FloorDoor.Bedroom)) return "부인의 침실 열쇠 필요";
            return PortraitGhostCount == 0 ? "[E] 대형 초상화 조사" : "초상화에서 무언가 나오고 있다";
        }

        internal bool InspectBedroom(PlayerInteraction player, RaycastHit hit, float range)
        {
            if (!bedroomPortrait || hit.collider.GetComponentInParent<CarryableItem>() != bedroomPortrait) return false;
            if (FinalDefaced)
            {
                if (hit.distance <= range && !player.HeldItem && !player.Shelter)
                    InspectRuinedPortrait(player.gameObject);
                return true;
            }
            if (RevealComplete) return false;
            if (!FloorHost || PortraitGhostCount != 0 || hit.distance > range || !Living(player.Object) ||
                player.HeldItem || player.Shelter || SecondFloorStage != FloorStage.LastPortrait ||
                !DoorOpened(FloorDoor.Bedroom)) return true;
            PortraitTarget = player.Object;
            RevealOrigin = bedroomPortrait.transform.position;
            PortraitGhostCount = BedroomCount();
            RevealTimer = TickTimer.CreateFromSeconds(Runner, portraitRevealSeconds);
            onPortraitEncounterHost?.Invoke(player.gameObject, PortraitGhostCount);
            return true;
        }

        internal void BedroomImpact(CarryableItem item, NetworkObject actor)
        {
            if (!FloorHost || !RevealComplete || item != bedroomPortrait || FinalLoaded) return;
            PortraitDamage = true;
            if (item.transform.position.y >= 7.5f) ReportFloorPortraitDamage(actor.gameObject);
        }

        internal void CommitBedroomDelivery(CarryableItem item)
        {
            if (!FloorHost || !bedroomPortrait || item != bedroomPortrait || !RevealComplete ||
                FinalLoaded || FinalDefaced || SecondFloorStage != FloorStage.LastPortrait) return;
            FinalLoaded = true;
            SecondFloorStage = FloorStage.FindMasterKey;
        }

        // 훼손한 액자는 네트워크 오브젝트로 남기고, 조사 가능한 원래 콜라이더를 유지한다.
        private void RenderCutMarks()
        {
            if (!FinalDefaced || !bedroomPortrait || cutMarks) return;
            cutMarks = new GameObject("Portrait cuts");
            cutMarks.transform.SetParent(bedroomPortrait.transform, false);
            var color = new MaterialPropertyBlock();
            color.SetColor("_BaseColor", new Color(.07f, .008f, .008f));
            color.SetColor("_Color", new Color(.07f, .008f, .008f));
            for (int i = -1; i <= 1; i++)
            {
                var slash = GameObject.CreatePrimitive(PrimitiveType.Cube);
                slash.GetComponent<Collider>().enabled = false;
                slash.transform.SetParent(cutMarks.transform, false);
                slash.transform.localPosition = new Vector3(i * .21f, i * .07f, .072f);
                slash.transform.localRotation = Quaternion.Euler(0, 0, -27f + i * 4f);
                slash.transform.localScale = new Vector3(.036f, i == 0 ? 1.56f : 1.23f, .014f);
                var mesh = slash.GetComponent<Renderer>();
                mesh.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (hallDoorWood) mesh.sharedMaterial = hallDoorWood;
                mesh.SetPropertyBlock(color);
            }
        }

        private int BedroomCount()
        {
            int count = 0;
            foreach (var id in Runner.ActivePlayers)
                if (Runner.TryGetPlayerObject(id, out var actor) && Living(actor)) count++;
            return count >= 3 ? 2 : 1;
        }

        private Vector3 GhostPoint(int index) =>
            portraitGhostPoints != null && index < portraitGhostPoints.Length && portraitGhostPoints[index]
            ? portraitGhostPoints[index].position
            : RevealOrigin + new Vector3(index == 0 ? -1 : 1, -2, -2);

        private Quaternion GhostFacing(Vector3 point)
        {
            Vector3 target = PortraitTarget && PortraitTarget.IsValid ? PortraitTarget.transform.position : RevealOrigin;
            Vector3 look = Vector3.ProjectOnPlane(target - point, Vector3.up);
            return look.sqrMagnitude > .001f ? Quaternion.LookRotation(look) : Quaternion.identity;
        }

        private void TickBedroom()
        {
            if (bedroomPortrait)
            {
                bedroomPortrait.IsBedroomPortrait = true;
                bedroomPortrait.ReservedForStory = !RevealComplete || FinalDefaced;
            }
            if (PortraitGhostCount == 0) return;
            if (PortraitGhostCount == 2 && BedroomCount() == 1)
            {
                PortraitGhostCount = 1;
                if (bedroomAI[1] && bedroomAI[1].IsValid) Runner.Despawn(bedroomAI[1]);
                bedroomAI[1] = null;
            }
            if (RevealComplete || !RevealTimer.Expired(Runner)) return;
            RevealComplete = true;
            if (bedroomPortrait) bedroomPortrait.ReservedForStory = false;
            if (!portraitGhostAI) return;
            if (!Living(PortraitTarget))
                foreach (var id in Runner.ActivePlayers)
                    if (Runner.TryGetPlayerObject(id, out var actor) && Living(actor)) { PortraitTarget = actor; break; }
            for (int i = 0; i < PortraitGhostCount; i++)
            {
                var point = GhostPoint(i);
                if (portraitGhostAI.GetComponentInChildren<NavMeshAgent>(true))
                {
                    if (!NavMesh.SamplePosition(point, out var nav, 1.5f, NavMesh.AllAreas))
                    {
                        Debug.LogWarning("[2F] 귀신 등장 지점 근처에 NavMesh가 없어 기본 모델을 유지합니다.", this);
                        continue;
                    }
                    point = nav.position;
                }
                var status = Runner.TrySpawn(portraitGhostAI, out var ghost, point, GhostFacing(point));
                if (!ghost)
                {
                    Debug.LogWarning($"[2F] 초상화 AI 생성 실패 ({status}). Fusion 등록을 확인하세요.", this);
                    continue;
                }
                bedroomAI[i] = ghost;
                GhostAIFlags |= 1 << i;
                var adapter = ghost.GetComponentInChildren<IPortraitGhost>(true);
                if (adapter != null) adapter.BeginPortraitHunt(PortraitTarget, i);
                else if (ghost.GetComponentInChildren<JMG_GhostGirlPatrol>(true) is JMG_GhostGirlPatrol patrol)
                {
                    if (portraitGhostPoints != null && portraitGhostPoints.Length > 0)
                        patrol.SetWaypoints(portraitGhostPoints);
                    if (PortraitTarget) patrol.SetPlayer(PortraitTarget.transform);
                }
                onPortraitAIHost?.Invoke(ghost.gameObject, PortraitTarget ? PortraitTarget.gameObject : null);
            }
        }

        private void RenderBedroom()
        {
            if (bedroomPortrait)
            {
                bedroomPortrait.IsBedroomPortrait = true;
                bedroomPortrait.ReservedForStory = !RevealComplete || FinalDefaced;
            }
            RenderCutMarks();
            for (int i = 0; i < bedroomModels.Length; i++)
            {
                var model = bedroomModels[i];
                if (i >= PortraitGhostCount || (GhostAIFlags & (1 << i)) != 0)
                {
                    if (model) Destroy(model.gameObject);
                    bedroomModels[i] = null;
                    continue;
                }
                if (!portraitGhostModel) continue;
                if (!model)
                {
                    model = bedroomModels[i] = Instantiate(portraitGhostModel, transform);
                    model.gameObject.SetActive(true);
                    model.enabled = true;
                    model.applyRootMotion = false;
                    model.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                }
                float left = RevealTimer.RemainingTime(Runner) ?? 0;
                float t = Mathf.Clamp01(1 - left / Mathf.Max(.3f, portraitRevealSeconds));
                var point = GhostPoint(i);
                var start = RevealOrigin + new Vector3(i == 0 ? -.32f : .32f, -.7f, -.22f);
                model.transform.SetPositionAndRotation(Vector3.Lerp(start, point, 1 - (1-t)*(1-t)), GhostFacing(point));
                model.transform.localScale = Vector3.one * (portraitGhostScale * Mathf.SmoothStep(.22f, 1, t));
                model.SetInteger("GhostState", t < .8f ? 4 : 6);
            }
        }

        private void ClearBedroom()
        {
            if (cutMarks) Destroy(cutMarks);
            cutMarks = null;
            if (bedroomPortrait) bedroomPortrait.IsBedroomPortrait = false;
            if (bedroomPortrait) bedroomPortrait.ReservedForStory = false;
            for (int i = 0; i < bedroomModels.Length; i++)
            {
                if (bedroomModels[i]) Destroy(bedroomModels[i].gameObject);
                bedroomModels[i] = null;
                bedroomAI[i] = null;
            }
        }
    }
}
