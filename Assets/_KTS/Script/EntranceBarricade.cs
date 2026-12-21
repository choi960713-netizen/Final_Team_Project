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
        [Networked] private int RemovedMask { get; set; }
        [Networked, Capacity(3)] private NetworkArray<int> DropTicks => default;
        [Networked, Capacity(3)] private NetworkArray<float> GroundHeights => default;
        private readonly RaycastHit[] groundHits = new RaycastHit[32];
        private Pose[] mounted;
        private int fallingMask;
        private int displayedMask = -1;
        private bool Locked => displayedMask != (1 << planks.Length) - 1;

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
            mounted = new Pose[planks.Length];
            for (int i = 0; i < planks.Length; ++i)
                mounted[i] = new Pose(planks[i].transform.position, planks[i].transform.rotation);
            fallingMask = 0;
            // 중간 접속 시 이미 뜯긴 판자까지 모두 초기화한다.
            displayedMask = ~RemovedMask;
            ApplyState();
        }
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
