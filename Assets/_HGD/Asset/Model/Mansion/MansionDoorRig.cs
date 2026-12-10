using UnityEngine;

namespace HGD.Mansion
{
    [DisallowMultipleComponent]
    public sealed class MansionDoorRig : MonoBehaviour
    {
        [SerializeField] private Transform leftLeaf;
        [SerializeField] private Transform rightLeaf;
        [SerializeField] private Vector3 leftAnchor;
        [SerializeField] private Vector3 rightAnchor;
        [SerializeField] private bool useFixedAnchors;
        [SerializeField] private Quaternion leftClosed = Quaternion.identity;
        [SerializeField] private Quaternion rightClosed = Quaternion.identity;
        [SerializeField] private float leftSwing = -85f;
        [SerializeField] private float rightSwing = 85f;
        [SerializeField, Range(0, 1)] private float initialOpening;
        [SerializeField, Min(.05f)] private float secondsToOpen = .83f;
        [SerializeField, Min(.05f)] private float secondsToClose = .72f;
        [SerializeField] private AnimationClip openingAnimation;
        [SerializeField] private AnimationClip closingAnimation;
        [SerializeField] private MansionDoorNetwork coordinator;

        // 두 애니메이션 클립은 이 값만 샘플링합니다. 경첩의 위치에는 키프레임을 기록하지 않습니다.
        [SerializeField, HideInInspector] private float clipProgress;
        private float fraction;
        private float startingFraction;
        private float elapsed;
        private float duration;
        private bool moving;
        private bool requestedOpen;

        public bool IsOpen => requestedOpen;
        public MansionDoorNetwork Coordinator => coordinator;

        private void Awake()
        {
            if (!leftLeaf || !rightLeaf)
            {
                enabled = false;
                return;
            }
            if (!useFixedAnchors)
            {
                leftAnchor = leftLeaf.localPosition;
                rightAnchor = rightLeaf.localPosition;
                useFixedAnchors = true;
            }
            requestedOpen = initialOpening > .5f;
            SetFixedPose(initialOpening);
        }

        public void Open() => Request(true);
        public void Close() => Request(false);
        public void Toggle() => Request(!requestedOpen);

        // 늦게 접속한 플레이어는 동기화된 자세에서 시작하고, 그 뒤의 전환은 같은 클립으로 재생합니다.
        public void ApplyDoorState(bool open, bool immediate)
        {
            if (!immediate)
            {
                Request(open);
                return;
            }
            requestedOpen = open;
            moving = false;
            SetFixedPose(open ? 1f : 0f);
        }

        private void Request(bool open)
        {
            if (!leftLeaf || !rightLeaf || requestedOpen == open) return;
            requestedOpen = open;
            startingFraction = fraction;
            elapsed = 0f;
            float target = open ? 1f : 0f;
            duration = Mathf.Max(.08f, (open ? secondsToOpen : secondsToClose) * Mathf.Abs(target - fraction));
            moving = true;
        }

        private void Update() => Advance(Time.deltaTime);

        private void Advance(float delta)
        {
            if (!moving) return;
            elapsed = Mathf.Min(elapsed + delta, duration);
            float t = elapsed / duration;
            var clip = requestedOpen ? openingAnimation : closingAnimation;
            if (clip)
                clip.SampleAnimation(gameObject, t * clip.length);
            else
                clipProgress = Mathf.SmoothStep(0f, 1f, t);

            float target = requestedOpen ? 1f : 0f;
            SetFixedPose(t >= 1f ? target : Mathf.Lerp(startingFraction, target, clipProgress));
            moving = t < 1f;
            Physics.SyncTransforms();
        }

        private void SetFixedPose(float position)
        {
            fraction = Mathf.Clamp01(position);
            // 회전은 닫힌 문 기준 로컬 Y축에서만 일어납니다. 물리 힘으로 문을 이동시키지 않습니다.
            if (leftLeaf)
                leftLeaf.SetLocalPositionAndRotation(useFixedAnchors ? leftAnchor : leftLeaf.localPosition,
                    leftClosed * Quaternion.AngleAxis(leftSwing * fraction, Vector3.up));
            if (rightLeaf)
                rightLeaf.SetLocalPositionAndRotation(useFixedAnchors ? rightAnchor : rightLeaf.localPosition,
                    rightClosed * Quaternion.AngleAxis(rightSwing * fraction, Vector3.up));
        }

#if UNITY_EDITOR
        [ContextMenu("Preview/Open")]
        private void PreviewOpen()
        {
            if (Application.isPlaying) Open();
            else SetFixedPose(1f);
        }

        [ContextMenu("Preview/Close")]
        private void PreviewClose()
        {
            if (Application.isPlaying) Close();
            else SetFixedPose(0f);
        }
#endif
    }
}
