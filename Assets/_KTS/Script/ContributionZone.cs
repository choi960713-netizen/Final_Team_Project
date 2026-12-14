using System.Collections.Generic;
using Fusion;
using UnityEngine;

namespace KTS
{
    // 현재 노드에서 다음 노드까지의 구간에 적용한다. 마지막 노드는 도착점이다.
    public sealed class ContributionZone : MonoBehaviour
    {
        public enum Area { Inside, Outside }
        public Area area;
        public ContributionZone next;
        [Min(0.1f)] public float corridorRadius = 2f;
        [Min(0.1f)] public float checkpointRadius = 1f;

        [Header("Random item spawning")]
        public bool spawnRegion;
        public Vector3 spawnSize = new Vector3(5f, 3f, 5f);

        // 생성 시에만 검사한다. 벽 너머나 다른 층의 가까운 체크포인트로 연결하지 않는다.
        internal static ContributionZone Resolve(CarryableItem item, Vector3 position)
        {
            ContributionZone match = null;
            foreach (var zone in FindObjectsByType<ContributionZone>(FindObjectsSortMode.None))
            {
                if (!zone.spawnRegion || !zone.isActiveAndEnabled || zone.gameObject.scene != item.gameObject.scene) continue;
                if (!new Bounds(Vector3.zero, zone.spawnSize).Contains(zone.transform.InverseTransformPoint(position))) continue;
                if (match != null)
                {
                    Debug.LogError($"[XP] {item.name} {position} 생성 구역 중복: {match.name}, {zone.name}", item);
                    return null;
                }
                match = zone;
            }
            if (match == null) Debug.LogError($"[XP] {item.name} {position} 생성 구역 누락. 개인 XP 제외", item);
            return match;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = area == Area.Inside ? Color.cyan : Color.yellow;
            if (spawnRegion)
            {
                var matrix = Gizmos.matrix;
                Gizmos.matrix = transform.localToWorldMatrix;
                Gizmos.DrawWireCube(Vector3.zero, spawnSize);
                Gizmos.matrix = matrix;
            }
            else Gizmos.DrawWireSphere(transform.position, checkpointRadius);
            if (next != null) Gizmos.DrawLine(transform.position, next.transform.position);
        }
    }

    // 물건의 한 번의 Spawn 수명 동안만 유지한다. 놓기/재획득/낙하 시에는 초기화하지 않는다.
    internal sealed class CarryProgress
    {
        internal readonly Dictionary<string, double>[] meters = { new(), new() };
        internal readonly bool[] exists = new bool[2];
        internal bool valid;
        internal bool delivered;
        internal bool loaded;
        private ContributionZone node;
        private Vector3 segmentStart;
        private float peak;
        private Vector3 lastCarrier;
        private bool tracking;

        internal void Initialize(ContributionZone start, Vector3 position, CarryableItem item)
        {
            node = start;
            segmentStart = position;
            if (start == null) return;
            // 구역 중심이 아닌 생성 당시의 월드 좌표에서 첫 구간을 시작한다.
            if (start.next != null && Vector3.Distance(position, start.next.transform.position) < 0.01f)
            {
                node = start.next;
                if (node.next == null) return;
            }
            var seen = new HashSet<ContributionZone>();
            for (var p = node; p != null; p = p.next)
            {
                if (!seen.Add(p) || p.corridorRadius <= 0 || p.checkpointRadius <= 0) break;
                if (p.next == null)
                {
                    valid = p != node;
                    break;
                }
                if (Vector3.Distance(p == node ? segmentStart : p.transform.position, p.next.transform.position) < 0.01f) break;
                exists[(int)p.area] = true;
            }
            if (!valid) Debug.LogError($"[XP] {item.name} 경로 누락, 순환, 중복 위치 또는 시작점 범위 오류. 개인 XP 제외", item);
        }

        internal void Resume(Vector3 item, Vector3 carrier)
        {
            tracking = true;
            lastCarrier = carrier;
            Advance(item, item, Vector3.zero, null, null);
        }

        internal void Move(Vector3 before, Vector3 after, NetworkObject first, NetworkObject second, bool moving)
        {
            if (!valid || loaded || delivered || first == null || !first.IsValid) return;
            Vector3 center = first.transform.position;
            if (second != null && second.IsValid) center = (center + second.transform.position) * 0.5f;
            Vector3 delta = center - lastCarrier;
            lastCarrier = center;
            if (!tracking || !moving || new Vector2(delta.x, delta.z).sqrMagnitude < 0.00000001f)
                delta = Vector3.zero;
            tracking = true;
            Advance(before, after, delta, first, second);
        }

        // 각 선분의 최고점만 올리고 이전 선분은 다시 열지 않는다. 이동하지 않은 채 회전하거나
        // 경로 밖에서 재진입한 거리, 재획득 순간의 위치 보정은 최고점에는 반영하되 지급하지 않는다.
        private void Advance(Vector3 before, Vector3 after, Vector3 delta, NetworkObject first, NetworkObject second)
        {
            if (!valid || loaded || node == null || node.next == null) return;
            Vector3 a = segmentStart, b = node.next.transform.position;
            float length = Vector3.Distance(a, b);
            if (length < 0.01f) return;
            Vector3 axis = (b - a) / length;
            float Project(Vector3 p) => Mathf.Clamp(Vector3.Dot(p - a, axis), 0f, length);
            bool Inside(Vector3 p) => Vector3.Distance(p, a + axis * Project(p)) <= node.corridorRadius;
            if (!Inside(after)) return;
            float past = Project(before), now = Project(after);
            float gain = Mathf.Min(now - Mathf.Max(peak, past), Vector3.Dot(delta, axis));
            peak = Mathf.Max(peak, now);
            if (gain > 0 && Inside(before) && first != null)
            {
                var scores = meters[(int)node.area];
                float share = second == null ? gain : gain * 0.5f;
                Add(scores, first, share);
                if (second != null) Add(scores, second, share);
            }

            if (delta.sqrMagnitude < 0.00000001f || !Inside(before) || node.next.next == null || Vector3.Distance(after, b) > node.next.checkpointRadius) return;
            Vector3 outgoing = (node.next.next.transform.position - b).normalized;
            if (now < length - 0.001f && Vector3.Dot(after - b, outgoing) <= 0f) return;
            segmentStart = b;
            node = node.next;
            peak = Mathf.Max(0f, Vector3.Dot(after - b, outgoing));
        }

        private static void Add(Dictionary<string, double> scores, NetworkObject player, float distance)
        {
            if (!player.IsValid || !player.TryGetComponent(out PlayerStatus status) || status.ExperienceId == null) return;
            scores.TryGetValue(status.ExperienceId, out double current);
            scores[status.ExperienceId] = current + distance;
        }
    }
}
