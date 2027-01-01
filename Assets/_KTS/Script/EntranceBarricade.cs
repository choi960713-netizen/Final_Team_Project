using Fusion;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KTS
{
    [RequireComponent(typeof(NetworkObject))]
    public sealed class EntranceBarricade : NetworkBehaviour
    {
        [SerializeField, Min(0.1f)] private float holdSeconds = 2f;
        [SerializeField] private BoxCollider[] planks;
        [Header("안쪽 양문 동상 안내")]
        [SerializeField] private BoxCollider leftStatue;
        [SerializeField] private BoxCollider rightStatue;
        [SerializeField] private Vector3 statueLine;
        [Networked] private int RemovedMask { get; set; }
        [Networked, Capacity(3)] private NetworkArray<int> DropTicks => default;
        [Networked, Capacity(3)] private NetworkArray<float> GroundHeights => default;
        private readonly RaycastHit[] groundHits = new RaycastHit[32];
        private Pose[] mounted;
        private int fallingMask;
        private int displayedMask = -1;
        private bool Locked => displayedMask != (1 << planks.Length) - 1;

        internal bool NeedsRemoval => Object && Object.IsValid && displayedMask >= 0 && Locked;

        internal bool AtEntrance(Vector3 feet)
        {
            // 다른 팀원이 판자를 모두 뜯었더라도 정문 위치는 그대로 사용한다.
            if (!Object || !Object.IsValid || displayedMask < 0 || mounted == null || mounted.Length == 0) return false;
            Vector3 offset = feet - mounted[0].position;
            float depth = Vector3.Dot(offset, transform.right);
            return depth > 0f && depth <= 3f && Mathf.Abs(offset.y) <= 2f &&
                Mathf.Abs(Vector3.Dot(offset, transform.forward)) <= Mathf.Abs(planks[0].transform.lossyScale.z) * 0.5f;
        }

        internal bool InsideFoyer(Vector3 feet)
        {
            if (!Object || !Object.IsValid || displayedMask < 0 || Locked || !leftStatue || !rightStatue) return false;
            Vector3 delta = feet - transform.position;
            float depth = -Vector3.Dot(delta, transform.right);
            return depth >= 0.7f && depth <= 15f && Mathf.Abs(delta.y) < 3f &&
                Mathf.Abs(Vector3.Dot(delta, transform.forward)) <= 5.5f;
        }

        // 실제 통행은 동상 충돌체가 막는다. 한 사람 폭의 틈이 나면 안내만 종료한다.
        internal bool StatuesBlockPath()
        {
            if (!leftStatue || !rightStatue || !leftStatue.enabled || !rightStatue.enabled) return false;
            Bounds a = leftStatue.bounds, b = rightStatue.bounds;
            if (a.center.z > b.center.z) (a, b) = (b, a);
            const float halfDoor = 2.18f, playerWidth = 0.7f;
            return a.min.x <= statueLine.x && a.max.x >= statueLine.x &&
                   b.min.x <= statueLine.x && b.max.x >= statueLine.x &&
                   a.min.y <= statueLine.y && a.max.y >= statueLine.y &&
                   b.min.y <= statueLine.y && b.max.y >= statueLine.y &&
                   a.min.z - (statueLine.z - halfDoor) < playerWidth &&
                   b.min.z - a.max.z < playerWidth &&
                   statueLine.z + halfDoor - b.max.z < playerWidth;
        }

        [Header("첫 입장 연출 (플레이어별 1회)")]
        [SerializeField, Min(0.2f)] private float crossingSeconds = 1.6f;
        [SerializeField] private float crossingDepth = 5f;
        [SerializeField] private float crossingHalfWidth = 3.5f;
        private bool approached, crossed, warnedMissingGhostModel;
        private Transform innerLeft, innerRight;
        private float innerDoorRange;

        private void BindInnerDoors()
        {
            innerLeft = innerRight = null;
            foreach (var root in gameObject.scene.GetRootGameObjects())
            {
                if (!root.TryGetComponent(out MansionDoorInteract doors) || !doors.doorRigRoot) continue;
                foreach (var bone in doors.doorRigRoot.GetComponentsInChildren<Transform>(true))
                {
                    if (bone.name == "Door_1F_02_L") innerLeft = bone;
                    if (bone.name == "Door_1F_02_R") innerRight = bone;
                }
                innerDoorRange = doors.interactRange;
                if (innerLeft && innerRight) return;
            }
            Debug.LogWarning("[입구] 동상 뒤 양문을 찾지 못해 귀신 연출을 생략합니다.", this);
        }

        private bool InnerDoorsOpen(Vector3 feet)
        {
            if (!innerLeft || !innerRight) return false;
            // 문짝의 폭은 로컬 X축이다. 닫힌 문은 양 경첩을 잇는 선과 평행하다.
            // 처음 관찰했을 때 이미 열려 있거나 반대편에서 열어도 동일하게 판정한다.
            Vector3 across = Vector3.ProjectOnPlane(innerLeft.position - innerRight.position, Vector3.up);
            if (across.sqrMagnitude < .01f) return false;
            across.Normalize();
            var center = (innerLeft.position + innerRight.position) * .5f;
            Vector3 normal = Vector3.Cross(Vector3.up, across);
            if (Mathf.Abs(Vector3.Dot(feet - center, normal)) > innerDoorRange + .35f) return false;
            float threshold = Mathf.Cos(50f * Mathf.Deg2Rad);
            return Mathf.Abs(Vector3.Dot(innerLeft.right, across)) <= threshold &&
                   Mathf.Abs(Vector3.Dot(innerRight.right, across)) <= threshold;
        }

        internal void CheckFirstEntry(Vector3 feet)
        {
            if (crossed || !Object || !Object.IsValid || displayedMask < 0 || Locked) return;
            if (!approached)
            {
                approached = InsideFoyer(feet);
                return;
            }

            Vector3 offset = feet - statueLine;
            if (offset.x < -2f || Mathf.Abs(offset.z) > 2.3f || Mathf.Abs(offset.y) > 2f ||
                StatuesBlockPath() || !InnerDoorsOpen(feet)) return;
            Animator sourceAnimator = null;
            foreach (var root in gameObject.scene.GetRootGameObjects())
            {
                if (root.name != "Ghost_SeniorMaid") continue;

                // 현재 프리팹은 Animator가 루트에 있으므로 먼저 루트에서 찾고,
                // 다른 계층 구조라면 자식에서도 찾는다.
                sourceAnimator = root.GetComponent<Animator>();
                if (sourceAnimator == null)
                    sourceAnimator = root.GetComponentInChildren<Animator>(true);

                if (sourceAnimator != null)
                    break;
            }

            if (sourceAnimator == null ||
                !sourceAnimator.HasState(0, Animator.StringToHash("Base Layer.Holding Walk")))
            {
                if (!warnedMissingGhostModel)
                {
                    Debug.LogWarning(
                        "입구 연출용 Ghost_SeniorMaid Animator 또는 Base Layer.Holding Walk 상태를 찾지 못했습니다.",
                        this);
                    warnedMissingGhostModel = true;
                }
                return;
            }

            crossed = true;
            warnedMissingGhostModel = false;
            StartCoroutine(CrossHall(sourceAnimator));
        }

        private System.Collections.IEnumerator CrossHall(Animator model)
        {
            Vector3 middle = statueLine + Vector3.left * crossingDepth + Vector3.down * 0.9f;
            Vector3 span = Vector3.forward * crossingHalfWidth;

            // 루트 Animator를 복제하되 복제본의 AI/네트워크/이동 컴포넌트는 비활성화한다.
            GameObject ghostRoot = Instantiate(
                model.gameObject,
                middle - span,
                Quaternion.identity,
                transform);
            ghostRoot.name = "Ghost_SeniorMaid_EntryEcho";
            ghostRoot.transform.localScale = model.transform.lossyScale;
            ghostRoot.SetActive(false);

            Animator ghost = ghostRoot.GetComponentInChildren<Animator>(true);
            if (ghost == null)
            {
                Destroy(ghostRoot);
                yield break;
            }

            foreach (UnityEngine.Behaviour behaviour in ghostRoot.GetComponentsInChildren<UnityEngine.Behaviour>(true))
            {
                if (behaviour == null || behaviour == ghost)
                    continue;

                // Keep required components on the visual clone. Destroying a
                // required component (NavMeshAgent / NetworkTransform) is rejected
                // while GhostNetworkSync still depends on it.
                behaviour.enabled = false;
            }

            ghostRoot.SetActive(true);
            ghost.enabled = true;
            ghost.applyRootMotion = false;
            ghost.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            foreach (AnimatorControllerParameter parameter in ghost.parameters)
            {
                if (parameter.name == "GhostState" &&
                    parameter.type == AnimatorControllerParameterType.Int)
                    ghost.SetInteger("GhostState", 1);
                else if (parameter.name == "IsWalking" &&
                         parameter.type == AnimatorControllerParameterType.Bool)
                    ghost.SetBool("IsWalking", true);
                else if (parameter.name == "IsChasing" &&
                         parameter.type == AnimatorControllerParameterType.Bool)
                    ghost.SetBool("IsChasing", false);
            }

            ghost.Play("Base Layer.Holding Walk", 0, 0f);
            ghost.Update(0f);

            float duration = Mathf.Max(0.2f, crossingSeconds);
            for (float t = 0f; ghostRoot && t < duration; t += Time.deltaTime)
            {
                ghostRoot.transform.position =
                    Vector3.Lerp(middle - span, middle + span, t / duration);
                yield return null;
            }

            if (ghostRoot)
                Destroy(ghostRoot);
        }

        internal int IndexOf(Collider hit) => System.Array.IndexOf<Collider>(planks, hit);

        // Plank local X is thickness, Y is height and Z follows the long edge.
        // Store the grip along that edge once, so aim jitter never slides the hands.
        internal bool InReach(int index, Vector3 player, Vector3 hit)
        {
            if (index < 0 || index >= planks.Length || !planks[index].enabled) return false;
            var plank = planks[index].transform;
            Vector3 delta = player - hit;
            float depth = Vector3.Dot(delta, transform.right);
            float lateral = Mathf.Abs(Vector3.Dot(delta, transform.forward));
            return depth > 0f && depth <= 0.78f && lateral <= 0.48f &&
                   Mathf.Abs(Vector3.Dot(player - plank.position, transform.forward)) <=
                       plank.lossyScale.z * 0.5f - 0.12f;
        }

        internal float GripAlong(int index, Vector3 player, Vector3 hit)
        {
            Transform t = planks[index].transform;
            float half = t.lossyScale.z * 0.5f - 0.32f;
            float aim = Vector3.Dot(hit - t.position, t.forward);
            float center = Vector3.Dot(player - t.position, transform.forward);
            return Mathf.Clamp(Mathf.Clamp(aim, center - 0.13f, center + 0.13f), -half, half);
        }

        internal bool GripPose(int index, float along, out Pose grip)
        {
            grip = default;
            if (index < 0 || index >= planks.Length || !planks[index].enabled) return false;
            var box = planks[index];
            var t = box.transform;
            Vector3 half = Vector3.Scale(box.size, t.lossyScale) * 0.5f;
            Vector3 point = t.TransformPoint(box.center) + t.right * half.x
                + t.up * (half.y - 0.035f) + t.forward * along;
            grip = new Pose(point, Quaternion.LookRotation(-t.right, t.up));
            return true;
        }

        internal float HoldSeconds => Mathf.Max(0.1f, holdSeconds);

        public override void Spawned()
        {
            approached = crossed = false;
            BindInnerDoors();
            SetStatueProtection(true);
            mounted = new Pose[planks.Length];
            for (int i = 0; i < planks.Length; ++i)
                mounted[i] = new Pose(planks[i].transform.position, planks[i].transform.rotation);
            fallingMask = 0;
            // 중간 접속 시 이미 뜯긴 판자까지 모두 초기화한다.
            displayedMask = ~RemovedMask;
            ApplyState();
        }
        private void SetStatueProtection(bool enabled)
        {
            if (leftStatue && leftStatue.TryGetComponent(out CarryableItem left)) left.EntranceStatue = enabled;
            if (rightStatue && rightStatue.TryGetComponent(out CarryableItem right)) right.EntranceStatue = enabled;
        }

        public override void Despawned(NetworkRunner runner, bool hasState) => SetStatueProtection(false);

        public override void Render()
        {
            ApplyState();
            if (fallingMask == 0) return;
            double now = HasStateAuthority ? Runner.LocalRenderTime : Runner.RemoteRenderTime;
            for (int i = 0; i < planks.Length; ++i)
            {
                if ((fallingMask & (1 << i)) == 0) continue;
                float elapsed = Mathf.Max(0f, (float)(now - DropTicks[i] * (double)Runner.DeltaTime));
                AnimateDrop(i, elapsed);
            }

            // 마지막 판자의 낙하와 반동이 끝나면 세 판자를 함께 숨긴다.
            if (!Locked && fallingMask == 0)
                foreach (var plank in planks)
                    plank.gameObject.SetActive(false);
        }

        // Offset each landing spot so the three boards remain separately visible.
        private Vector3 LandingPoint(int i) =>
            mounted[i].position + transform.right * (0.38f + 0.4f * i);

        private float FindGround(int i)
        {
            Vector3 origin = LandingPoint(i) + Vector3.up * 0.25f;
            int count = gameObject.scene.GetPhysicsScene().Raycast(origin, Vector3.down, groundHits,
                8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float height = float.NegativeInfinity;
            for (int k = 0; k < count; k++)
            {
                var hit = groundHits[k];
                if (hit.normal.y < 0.65f || hit.collider.transform.IsChildOf(transform) ||
                    hit.collider.GetComponentInParent<PlayerMovement>() ||
                    hit.collider.GetComponentInParent<CarryableItem>()) continue;
                height = Mathf.Max(height, hit.point.y);
            }
            return float.IsNegativeInfinity(height) ? transform.position.y - 2.2f : height;
        }

        private void AnimateDrop(int i, float elapsed)
        {
            var start = mounted[i];
            var plank = planks[i].transform;
            Vector3 end = LandingPoint(i);
            end.y = GroundHeights[i] + Mathf.Abs(plank.lossyScale.x) * 0.5f + 0.004f;
            float height = Mathf.Max(0.01f, start.position.y - end.y);
            float duration = Mathf.Sqrt(2f * height / 9.81f);
            float t = Mathf.Clamp01(elapsed / duration);
            Vector3 position = Vector3.Lerp(start.position, end, 1f - (1f - t) * (1f - t));
            position.y = end.y + height * (1f - t * t);
            float bounce = Mathf.Clamp01((elapsed - duration) / 0.18f);
            position.y += 0.04f * 4f * bounce * (1f - bounce);
            Quaternion flat = transform.rotation * Quaternion.Euler(0f, 0f, -90f);
            plank.SetPositionAndRotation(position, Quaternion.Slerp(start.rotation, flat, t));
            if (bounce >= 1f) fallingMask &= ~(1 << i);
        }

        // Also guard a direct hit on either hinge collider at the frame edges.
        internal static bool BlocksDoor(Collider hit)
        {
            if (hit.name != "Door_1F_01_L" && hit.name != "Door_1F_01_R") return false;
            foreach (var barrier in FindObjectsByType<EntranceBarricade>(FindObjectsSortMode.None))
                if (barrier.gameObject.scene == hit.gameObject.scene && barrier.Locked)
                    return true;
            return false;
        }

        internal void RemovePlank(int index)
        {
            if (!HasStateAuthority || index < 0 || index >= planks.Length) return;
            if ((RemovedMask & (1 << index)) != 0) return;
            DropTicks.Set(index, (int)Runner.Tick);
            GroundHeights.Set(index, FindGround(index));
            RemovedMask |= 1 << index;
            ApplyState();
        }

        private void ApplyState()
        {
            if (displayedMask == RemovedMask) return;
            int changed = displayedMask ^ RemovedMask;
            displayedMask = RemovedMask;
            for (int i = 0; i < planks.Length; ++i)
            {
                int bit = 1 << i;
                if (!planks[i].gameObject.activeSelf) planks[i].gameObject.SetActive(true);
                if ((changed & bit) == 0) continue;
                bool removed = (displayedMask & bit) != 0;
                planks[i].enabled = !removed;
                if (removed)
                {
                    if (planks[i].TryGetComponent(out ItemOutline outline)) outline.SetOutline(false);
                    fallingMask |= bit;
                }
                else
                {
                    fallingMask &= ~bit;
                    planks[i].transform.SetPositionAndRotation(mounted[i].position, mounted[i].rotation);
                }
            }
        }
    }
}
