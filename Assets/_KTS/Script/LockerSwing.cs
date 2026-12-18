using UnityEngine;
namespace KTS
{
    public sealed class LockerSwing : MonoBehaviour
    {
        public Transform left, right;
        float phase;
        // 로컬 캐릭터 선택창에 맞춰 양쪽 경첩을 반대 방향으로 돌린다.
        void LateUpdate()
        {
            float target = CharacterCabinet.IsOpen ? 1f : 0f;
            if (phase == target) return;
            phase = Mathf.MoveTowards(phase, target, Time.unscaledDeltaTime / .55f);
            ApplyPose();
        }
        void ApplyPose()
        {
            float angle = Mathf.SmoothStep(0f, 105f, phase);
            if (left) left.localRotation = Quaternion.Euler(0f, angle, 0f);
            if (right) right.localRotation = Quaternion.Euler(0f, -angle, 0f);
        }
        void OnDisable() { phase = 0f; ApplyPose(); }
    }
}