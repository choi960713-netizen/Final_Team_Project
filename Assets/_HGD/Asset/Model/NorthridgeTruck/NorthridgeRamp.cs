using UnityEngine;

namespace HGD
{
    // 배송 타이머가 회전시키는 축을 읽어 블렌더의 2단 발판 동작을 재현한다.
    // 별도 타이머를 두지 않아 중간 접속과 배송 취소 때도 같은 자세를 사용한다.
    [DefaultExecutionOrder(500)]
    public sealed class NorthridgeRamp : MonoBehaviour
    {
        public Transform foldSignal, carriage, deck, extension;
        public float foldDegrees = 108.627f;
        float previous = -1f;

        static float Ease(float start, float end, float t) =>
            .5f - .5f * Mathf.Cos(Mathf.PI * Mathf.InverseLerp(start, end, t));

        void OnEnable() => previous = -1f;

        void LateUpdate() => SyncPose();

        public void SyncPose()
        {
            if (!foldSignal) return;
            // 배송 중 축이 비활성화되면 접힌 상태를 유지한다.
            float t = foldSignal.gameObject.activeSelf
                ? 1f - Mathf.Clamp01(Quaternion.Angle(Quaternion.identity, foldSignal.localRotation) / foldDegrees)
                : 0f;
            if (t == previous) return;
            previous = t;
            PoseRamp(t);
        }

        public void PoseRamp(float t)
        {
            // 문이 열린 뒤 받침대가 범퍼 너머로 나온다. 닫을 때는 역순이다.
            carriage.localPosition = new Vector3(0, 1.145f, -2.83f - .4f * Ease(0, .12f, t));
            // 연결판을 별도 축으로 접고, 발판의 절대 각도는 유지한다.
            float bridge = -90f * (1f - Ease(.12f, .30f, t));
            carriage.localRotation = Quaternion.Euler(bridge, 0, 0);
            float tilt = 90f - 90f * Ease(.30f, .71f, t) - (foldDegrees - 90f) * Ease(.71f, 1f, t);
            deck.localRotation = Quaternion.Euler(tilt - bridge, 0, 0);
            extension.localPosition = Vector3.back * (1.56f * Ease(.52f, .91f, t));
        }
    }
}
