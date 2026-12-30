using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Experimental.Animations;
using UnityEngine.Playables;

namespace KTS
{
    // Runs on the selected visual model (Player01), while PlayerMovement lives on its networked parent.
    public sealed class ButlerGrabPoseDriver : MonoBehaviour
    {
        [SerializeField] private AnimationClip grabHoldClip;
        [Header("Neck Snap")]
        [Tooltip("목 꺾임 방향입니다. Z 값의 부호를 바꾸면 좌우 방향이 반대로 바뀝니다.")]
        [SerializeField] private Vector3 neckSnapEuler = new Vector3(8f, 0f, 28f);
        [SerializeField] private Vector3 headSnapEuler = new Vector3(18f, 0f, 58f);
        [SerializeField, Min(1f)] private float neckSnapBlendSpeed = 36f;

        private float neckSnapWeight;
        private Animator animator;
        private PlayerMovement movement;
        private PlayerStatus status;
        private PlayableGraph graph;
        private AnimationClipPlayable motion;
        private AnimationPlayableOutput output;

        private void Awake()
        {
            animator = GetComponentInChildren<Animator>(true);
            movement = GetComponentInParent<PlayerMovement>();
            status = GetComponentInParent<PlayerStatus>();
        }

        private void LateUpdate()
        {
            if (animator == null)
                animator = GetComponentInChildren<Animator>(true);
            if (movement == null)
                movement = GetComponentInParent<PlayerMovement>();
            if (status == null)
                status = GetComponentInParent<PlayerStatus>();

            bool shouldHold = grabHoldClip != null && animator != null && animator.isHuman &&
                movement != null && movement.IsButlerGrabbed && (status == null || !status.IsDead);

            if (!shouldHold)
            {
                StopPose();
                return;
            }

            if (!graph.IsValid())
            {
                graph = PlayableGraph.Create("Player01 Butler Grab Hold");
                motion = AnimationClipPlayable.Create(graph, grabHoldClip);
                motion.SetSpeed(1f);
                output = AnimationPlayableOutput.Create(graph, "Player01 Butler Grab Hold", animator);
                output.SetAnimationStreamSource(AnimationStreamSource.PreviousInputs);
                output.SetSortingOrder(700);
                output.SetSourcePlayable(motion);
                graph.Play();
            }

            output.SetWeight(1f);
            ApplyNeckSnap();
        }

        private void ApplyNeckSnap()
        {
            float target = movement != null && movement.IsButlerNeckSnapped ? 1f : 0f;
            neckSnapWeight = Mathf.MoveTowards(neckSnapWeight, target, Time.deltaTime * neckSnapBlendSpeed);
            if (neckSnapWeight <= 0f || animator == null) return;

            ApplyBoneOffset(HumanBodyBones.Neck, neckSnapEuler, neckSnapWeight);
            ApplyBoneOffset(HumanBodyBones.Head, headSnapEuler, neckSnapWeight);
        }

        private void ApplyBoneOffset(HumanBodyBones bone, Vector3 euler, float weight)
        {
            Transform target = animator.GetBoneTransform(bone);
            if (target == null) return;
            Quaternion offset = Quaternion.Slerp(Quaternion.identity, Quaternion.Euler(euler), weight);
            target.localRotation = target.localRotation * offset;
        }

        private void OnDisable()
        {
            StopPose();
        }

        private void OnDestroy()
        {
            StopPose();
        }

        private void StopPose()
        {
            if (graph.IsValid())
                graph.Destroy();
            neckSnapWeight = 0f;
        }
    }
}