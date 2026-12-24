using UnityEngine;

namespace KTS
{
    public class LargeCarryGrip : MonoBehaviour
    {
        public enum GripEnd
        {
            None,
            A,
            B,
            SideA,
            SideB
        }

        [Header("Grab Points")]
        [SerializeField] private Transform grabA;
        [SerializeField] private Transform grabB;

        [Header("Grab Settings")]
        [SerializeField] private float grabDistance = 1.5f;
        // 기존 프리팹의 직렬화 값은 보존하되 각도로 접근을 차단하지 않는다.
        [SerializeField, HideInInspector] private float grabAngle = 45f;
        private Transform firstContact, secondContact;
        private float heightA, heightB;

        private void Awake()
        {
            if (grabA) heightA = HandHeight(grabA);
            if (grabB) heightB = HandHeight(grabB);
        }

        // 씬 가구는 Grab이 중앙에 있고 손 높이 보정은 자식 타깃에 들어 있다.
        // 두 손의 접촉점을 이삿짐 로컬 좌표로 변환해 기울여도 같은 위치를 유지한다.
        private float HandHeight(Transform grab)
        {
            Transform left = grab.Find("LeftHandTarget");
            Transform right = grab.Find("RightHandTarget");
            Vector3 center = left && right ? (left.position + right.position) * 0.5f : grab.position;
            return transform.InverseTransformPoint(center).y;
        }


        private bool AlongX
        {
            get
            {
                Vector3 span = grabA.localPosition - grabB.localPosition;
                return Mathf.Abs(span.x) >= Mathf.Abs(span.z);
            }
        }

        internal Vector3 Normal(GripEnd end)
        {
            Vector3 axis = AlongX ? Vector3.right : Vector3.forward;
            if (Vector3.Dot(grabA.localPosition - grabB.localPosition, axis) < 0f) axis = -axis;
            if (end == GripEnd.A) return axis;
            if (end == GripEnd.B) return -axis;
            Vector3 side = Vector3.Cross(Vector3.up, axis);
            return end == GripEnd.SideA ? side : -side;
        }

        // 기울어진 짐의 높이 대신 수평 운반 방향을 기준으로 가장 가까운 면을 고른다.
        internal GripEnd Select(BoxCollider box, Vector3 player, Quaternion level, out float along)
        {
            along = 0f;
            if (!grabA || !grabB || !box) return GripEnd.None;
            Vector3 half = Vector3.Scale(box.size, transform.lossyScale) * 0.5f;
            Vector3 delta = Quaternion.Inverse(level) * (player - transform.TransformPoint(box.center));
            // 혼자 끌 때는 위쪽 모서리가 더 튀어나오므로 기울어진 상자의 수평 투영을 사용한다.
            Quaternion tilt = Quaternion.Inverse(level) * transform.rotation;
            Vector3 x = tilt * Vector3.right * half.x;
            Vector3 y = tilt * Vector3.up * half.y;
            Vector3 z = tilt * Vector3.forward * half.z;
            float dx = Mathf.Abs(delta.x) - (Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x));
            float dz = Mathf.Abs(delta.z) - (Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z));
            if (new Vector2(Mathf.Max(0f, dx), Mathf.Max(0f, dz)).sqrMagnitude > grabDistance * grabDistance)
                return GripEnd.None;

            GripEnd end = (dx >= dz) == AlongX ? GripEnd.A : GripEnd.SideA;
            if (Vector3.Dot(delta, Normal(end)) < 0f)
                end = end == GripEnd.A ? GripEnd.B : GripEnd.SideB;

            Vector3 tangent = Vector3.Cross(Vector3.up, Normal(end));
            float limit = Mathf.Max(0f, Mathf.Abs(Vector3.Dot(half, tangent)) - 0.26f);
            along = Mathf.Clamp(Vector3.Dot(delta, tangent), -limit, limit);
            if (Mathf.Abs(along) < 0.14f) along = 0f;
            return end;
        }

        public GripEnd GetGripEnd(Vector3 playerPosition) =>
            Select(GetComponent<BoxCollider>(), playerPosition, Quaternion.Euler(0f, transform.eulerAngles.y, 0f), out _);

        public Transform GetGrabPoint(GripEnd end) =>
            end == GripEnd.None ? null : Contact(GetComponent<BoxCollider>(), end, 0f, false);

        // 양 끝의 기존 IK는 유지한다. 측면과 중앙에서 벗어난 지점은 운반자별로 한 번만 생성한다.
        internal Transform Contact(BoxCollider box, GripEnd end, float along, bool second)
        {
            Transform authored = end == GripEnd.A ? grabA : end == GripEnd.B ? grabB : null;
            if (along == 0f && authored) return authored;
            Transform grip = second ? secondContact : firstContact;
            if (!grip)
            {
                grip = new GameObject(second ? "SecondGrip" : "FirstGrip").transform;
                grip.SetParent(transform, false);
                new GameObject("LeftHandTarget").transform.SetParent(grip, false);
                new GameObject("RightHandTarget").transform.SetParent(grip, false);
                if (second) secondContact = grip;
                else firstContact = grip;
            }

            Vector3 normal = Normal(end);
            Vector3 tangent = Vector3.Cross(Vector3.up, normal);
            float scale = Mathf.Abs(Vector3.Dot(tangent, transform.lossyScale));
            Vector3 point = box.center + Vector3.Scale(normal, box.size) * 0.5f + tangent * (along / scale);
            point.y = end == GripEnd.A ? heightA : end == GripEnd.B ? heightB : (heightA + heightB) * 0.5f;
            grip.SetLocalPositionAndRotation(point, Quaternion.LookRotation(normal, Vector3.up));
            float halfWidth = Mathf.Abs(Vector3.Dot(tangent, box.size)) * 0.5f;
            float spread = Mathf.Min(0.22f / scale, halfWidth * 0.85f);
            grip.GetChild(0).SetLocalPositionAndRotation(Vector3.right * spread, Quaternion.AngleAxis(-90f, Vector3.forward));
            grip.GetChild(1).SetLocalPositionAndRotation(Vector3.left * spread, Quaternion.AngleAxis(90f, Vector3.forward));
            return grip;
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