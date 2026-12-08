using UnityEngine;
using UnityEngine.Animations.Rigging;

namespace KTS
{
    // Animator가 있는 캐릭터 모델마다 하나씩 추가
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-50)]
    public class LargeCarryHandIK : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private PlayerInteraction interaction;
        [SerializeField] private Rig carryRig;
        [SerializeField] private Transform leftIKTarget;
        [SerializeField] private Transform rightIKTarget;

        [Header("Wrist Rotation Offsets")]
        [SerializeField] private Vector3 leftRotationOffset;
        [SerializeField] private Vector3 rightRotationOffset;

        private void Awake()
        {
            if (interaction == null) interaction = GetComponentInParent<PlayerInteraction>(true);
            SetWeight(0f);
        }

        private void OnEnable()
        {
            SetWeight(0f);
        }

        // 기존 Animator 위에 손 위치를 보정. 로컬 및 원격 캐릭터 모두 처리
        private void Update()
        {
            if (interaction == null || interaction.Object == null || !interaction.Object.IsValid || carryRig == null || leftIKTarget == null || rightIKTarget == null)
            {
                SetWeight(0f);
                return;
            }

            CarryableItem item = interaction.HeldCarryable;
            if (item == null || !item.TryGetHandTargets(interaction.Object, out Transform leftHand, out Transform rightHand))
            {
                SetWeight(0f);
                return;
            }

            // 물건의 실제 렌더링 Transform에서 손 위치와 회전을 가져옴
            leftIKTarget.SetPositionAndRotation(leftHand.position, leftHand.rotation * Quaternion.Euler(leftRotationOffset));
            rightIKTarget.SetPositionAndRotation(rightHand.position, rightHand.rotation * Quaternion.Euler(rightRotationOffset));
            SetWeight(1f);
        }

        private void SetWeight(float weight)
        {
            if (carryRig != null) carryRig.weight = weight;
        }

        private void OnDisable()
        {
            SetWeight(0f);
        }
    }
}
