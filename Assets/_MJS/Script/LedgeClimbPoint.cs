using System.Collections.Generic;
using UnityEngine;
using KTS;

namespace MJS
{
    // 구덩이 벽면에 붙여두는 "E키로 올라가기" 지점.
    // - 이 오브젝트(또는 자식)에 "Trigger가 아닌" Collider를 붙인다. (PlayerInteraction 레이캐스트가 Trigger를 무시함)
    // - destinations: 올라가서 서게 될 위치(구덩이 가장자리 위, 발이 닿을 높이)를 빈 오브젝트로 만들어 연결
    // - 실제 이동은 PlayerMovement.StartClimb()이 담당. 여기는 "어디로 올라갈지 고르기"만 한다.
    public class LedgeClimbPoint : MonoBehaviour
    {
        [Header("올라갈 도착 지점들 (가장 가까운 곳으로 감)")]
        [SerializeField] private Transform[] destinations;

        [Header("설정")]
        [SerializeField] private float climbDuration = 0.8f;      // 올라오는 데 걸리는 시간(초)
        [SerializeField] private float minHeightBelow = 0.3f;     // 플레이어 발이 도착점보다 이만큼 낮을 때만 가능
        [SerializeField] private float maxHorizontalDistance = 4f; // 너무 먼 도착점은 후보에서 제외

        // Collider → 이 스크립트 (문 스크립트의 TryInteract와 같은 방식)
        private static readonly Dictionary<Collider, LedgeClimbPoint> Registry = new Dictionary<Collider, LedgeClimbPoint>();

        private void Awake()
        {
            foreach (Collider c in GetComponentsInChildren<Collider>())
            {
                if (!c.isTrigger)
                    Registry[c] = this;
            }
        }

        private void OnDestroy()
        {
            // 내가 등록한 항목만 정리
            var remove = new List<Collider>();
            foreach (var pair in Registry)
                if (pair.Value == this) remove.Add(pair.Key);
            foreach (var c in remove) Registry.Remove(c);
        }

        // PlayerInteraction(호스트)에서 호출. 처리했으면 true → E키 입력을 여기서 소비한다.
        public static bool TryInteract(Collider col, PlayerMovement player)
        {
            if (col == null || player == null) return false;
            if (!Registry.TryGetValue(col, out LedgeClimbPoint point) || point == null) return false;
            return point.Climb(player);
        }

        private bool Climb(PlayerMovement player)
        {
            if (player.IsClimbing) return true; // 이미 오르는 중이면 입력만 소비

            Vector3 from = player.transform.position;
            Transform best = null;
            float bestSqr = float.MaxValue;

            foreach (Transform d in destinations)
            {
                if (d == null) continue;

                // 도착점이 충분히 위에 있을 때만 (평지에서 E 눌러 순간이동 방지)
                if (from.y > d.position.y - minHeightBelow) continue;

                Vector3 flat = d.position - from;
                flat.y = 0f;
                float sqr = flat.sqrMagnitude;
                if (sqr > maxHorizontalDistance * maxHorizontalDistance) continue;

                if (sqr < bestSqr)
                {
                    bestSqr = sqr;
                    best = d;
                }
            }

            if (best == null) return false;

            player.StartClimb(best.position, climbDuration);
            return true;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.green;
            if (destinations == null) return;
            foreach (Transform d in destinations)
                if (d != null) Gizmos.DrawWireSphere(d.position, 0.25f);
        }
    }
}