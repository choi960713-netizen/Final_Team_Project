using UnityEngine;

namespace HGD.Mansion
{
    [DisallowMultipleComponent]
    public sealed class MansionDoorRig : MonoBehaviour
    {
        [SerializeField] private Transform leftLeaf = null;
        [SerializeField] private Transform rightLeaf = null;
        [SerializeField] private Quaternion leftClosed = Quaternion.identity;
        [SerializeField] private Quaternion rightClosed = Quaternion.identity;
        [SerializeField] private Quaternion leftAuthored = Quaternion.identity;
        [SerializeField] private Quaternion rightAuthored = Quaternion.identity;
        [SerializeField] private Vector3 leftHingeAxis = Vector3.up;
        [SerializeField] private Vector3 rightHingeAxis = Vector3.up;
        [SerializeField] private float leftSwing = 85f;
        [SerializeField] private float rightSwing = -85f;
        [SerializeField, Range(0, 1)] private float initialOpening = 0f;
        [SerializeField, Min(.05f)] private float secondsToOpen = .60f;

        private float progress = 1f;
        private bool requestedOpen;
        private Quaternion startLeft;
        private Quaternion startRight;
        private Quaternion endLeft;
        private Quaternion endRight;
        private Rigidbody leftBody;
        private Rigidbody rightBody;

        public bool IsOpen => requestedOpen;

        private void Awake()
        {
            if (leftLeaf == null || rightLeaf == null)
            {
                enabled = false;
                return;
            }

            leftBody = leftLeaf.GetComponent<Rigidbody>();
            rightBody = rightLeaf.GetComponent<Rigidbody>();
            requestedOpen = initialOpening > .24f;
        }

        public void Open() => SetDoor(true);
        public void Close() => SetDoor(false);
        public void Toggle() => SetDoor(!IsOpen);

        private void SetDoor(bool open)
        {
            if (leftLeaf == null || rightLeaf == null)
                return;
            requestedOpen = open;
            startLeft = leftLeaf.localRotation;
            startRight = rightLeaf.localRotation;
            endLeft = LeftRotation(open ? 1f : 0f);
            endRight = RightRotation(open ? 1f : 0f);
            progress = 0;
        }

        private Quaternion LeftRotation(float fraction) =>
            Quaternion.AngleAxis(leftSwing * fraction, leftHingeAxis) * leftClosed;

        private Quaternion RightRotation(float fraction) =>
            Quaternion.AngleAxis(rightSwing * fraction, rightHingeAxis) * rightClosed;

        private void ApplyImmediate(float fraction)
        {
            if (leftLeaf != null)
                leftLeaf.localRotation = LeftRotation(fraction);
            if (rightLeaf != null)
                rightLeaf.localRotation = RightRotation(fraction);
        }

        private static void RotateLeaf(Transform leaf, Rigidbody body, Quaternion local)
        {
            if (body == null)
                leaf.localRotation = local;
            else
                body.MoveRotation(leaf.parent.rotation * local);
        }

        private void FixedUpdate()
        {
            if (progress >= 1f)
                return;
            progress = Mathf.MoveTowards(progress, 1f, Time.fixedDeltaTime / secondsToOpen);
            float eased = Mathf.SmoothStep(0f, 1f, progress);
            RotateLeaf(leftLeaf, leftBody, Quaternion.Slerp(startLeft, endLeft, eased));
            RotateLeaf(rightLeaf, rightBody, Quaternion.Slerp(startRight, endRight, eased));
        }

#if UNITY_EDITOR
        [ContextMenu("Preview/Open")]
        private void PreviewOpen()
        {
            if (Application.isPlaying) Open();
            else ApplyImmediate(1f);
        }

        [ContextMenu("Preview/Close")]
        private void PreviewClose()
        {
            if (Application.isPlaying) Close();
            else ApplyImmediate(0f);
        }

        [ContextMenu("Preview/Restore authored pose")]
        private void RestorePreview()
        {
            if (leftLeaf != null) leftLeaf.localRotation = leftAuthored;
            if (rightLeaf != null) rightLeaf.localRotation = rightAuthored;
        }
#endif
    }
}
