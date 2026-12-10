using UnityEngine;

namespace KTS
{
    public class LargeCarryGrip : MonoBehaviour
    {
        public enum GripEnd
        {
            None,
            A,
            B
        }

        [Header("Grab Points")]
        [SerializeField] private Transform grabA;
        [SerializeField] private Transform grabB;

        [Header("Grab Settings")]
        [SerializeField] private float grabDistance = 1.5f;
        [SerializeField] private float grabAngle = 45f;

        // 플레이어가 물건의 어느 쪽에서 잡는지 확인
        public GripEnd GetGripEnd(Vector3 playerPosition)
        {
            bool validA = CanGrab(grabA, playerPosition);
            bool validB = CanGrab(grabB, playerPosition);

            if (validA && validB)
            {
                float distanceA = Vector3.Distance(grabA.position, playerPosition);
                float distanceB = Vector3.Distance(grabB.position, playerPosition);

                return distanceA < distanceB ? GripEnd.A : GripEnd.B;
            }

            if (validA) return GripEnd.A;
            if (validB) return GripEnd.B;

            return GripEnd.None;
        }

        // 거리 및 잡는 방향 확인
        private bool CanGrab(Transform grabPoint, Vector3 playerPosition)
        {
            if (grabPoint == null) return false;

            Vector3 direction = playerPosition - grabPoint.position;
            direction.y = 0f;

            if (direction.magnitude > grabDistance) return false;
            if (direction.sqrMagnitude < 0.0001f) return false;

            Vector3 forward = grabPoint.forward;
            forward.y = 0f;

            if (forward.sqrMagnitude < 0.0001f) return false;

            return Vector3.Angle(forward, direction) <= grabAngle;
        }

        // 운반 위치 반환
        public Transform GetGrabPoint(GripEnd gripEnd)
        {
            if (gripEnd == GripEnd.A) return grabA;
            if (gripEnd == GripEnd.B) return grabB;

            return null;
        }

        // Scene 창에서 잡기 범위 표시
        private void OnDrawGizmosSelected()
        {
            DrawGrabPoint(grabA, Color.green);
            DrawGrabPoint(grabB, Color.cyan);
        }

        private void DrawGrabPoint(Transform point, Color color)
        {
            if (point == null) return;

            Gizmos.color = color;
            Gizmos.DrawWireSphere(point.position, grabDistance);
            Gizmos.DrawRay(point.position, point.forward * grabDistance);
        }
    }
}