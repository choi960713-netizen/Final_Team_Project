using UnityEngine;

public class GhostHoverAnimation_HGD : MonoBehaviour
{
    [Header("References / 참조")]
    [SerializeField] private Transform hoverPivot;
    [SerializeField] private Transform tiltPivot;

    [Header("Idle / 공중 대기")]
    [SerializeField] private float idleHeight = 0.4f;
    [SerializeField] private float idleAmplitude = 0.06f;
    [SerializeField] private float idleDuration = 4f;
    [SerializeField] private float idleTilt = 0f;
    [SerializeField] private float idlePitch = 0.5f;
    [SerializeField] private float idleRoll = 1f;

    [Header("Move / 일반 이동")]
    [SerializeField] private float hoverHeight = 0.4f;
    [SerializeField] private float hoverAmplitude = 0.08f;
    [SerializeField] private float hoverDuration = 4f;
    [SerializeField] private float forwardTilt = 15f;
    [SerializeField] private float pitchAmplitude = 1f;
    [SerializeField] private float rollAmplitude = 1.5f;

    [Header("Transition / 상태 전환")]
    [SerializeField] private float transitionDuration = 0.4f;

    private Vector3 initialHoverPosition; // 최초 부유 위치
    private Quaternion initialTiltRotation; // 최초 몸체 회전

    private bool isMoving; // 현재 일반 이동 여부
    private float moveWeight; // 이동 자세 적용 비율
    private float phase; // 부유 애니메이션 위상

    private void Awake()
    {
        // 필수 참조 확인
        if (hoverPivot == null || tiltPivot == null)
        {
            Debug.LogWarning("Ghost Hover : Pivot을 연결해주세요.");
            enabled = false;
            return;
        }

        initialHoverPosition = hoverPivot.localPosition;
        initialTiltRotation = tiltPivot.localRotation;
    }

    private void LateUpdate()
    {
        // 이동 여부에 따른 목표 가중치
        float targetWeight = isMoving ? 1f : 0f;

        // Idle과 Move 사이의 전환을 부드럽게 처리
        moveWeight = Mathf.MoveTowards(moveWeight, targetWeight, Time.deltaTime / Mathf.Max(transitionDuration, 0.01f));

        float weight = Mathf.SmoothStep(0f, 1f, moveWeight);

        // 현재 상태에 맞는 반복 주기 계산
        float duration = Mathf.Lerp(idleDuration, hoverDuration, weight);

        // 위상을 연속적으로 누적하여 상태 변경 시 움직임 끊김 방지
        phase = Mathf.Repeat(phase + Time.deltaTime / Mathf.Max(duration, 0.01f) * Mathf.PI * 2f, Mathf.PI * 2f);

        UpdateHover(weight);
        UpdateTilt(weight);
    }

    public void SetMoving(bool value)
    {
        isMoving = value; // 외부 컨트롤러에서 이동 상태 변경
    }

    private void UpdateHover(float weight)
    {
        // Idle과 Move의 부유 높이 보간
        float height = Mathf.Lerp(idleHeight, hoverHeight, weight);

        // 상하 움직임의 크기 보간
        float amplitude = Mathf.Lerp(idleAmplitude, hoverAmplitude, weight);

        // Sin 함수를 이용한 반복적인 상하 이동
        float offset = Mathf.Sin(phase) * amplitude;

        hoverPivot.localPosition = initialHoverPosition + Vector3.up * (height + offset);
    }

    private void UpdateTilt(float weight)
    {
        // 상태별 기본 기울기 보간
        float tilt = Mathf.Lerp(idleTilt, forwardTilt, weight);

        // 앞뒤 및 좌우 흔들림 크기 보간
        float pitch = Mathf.Lerp(idlePitch, pitchAmplitude, weight);
        float roll = Mathf.Lerp(idleRoll, rollAmplitude, weight);

        // 현재 상태의 최종 회전값 계산
        float currentPitch = tilt + Mathf.Sin(phase) * pitch;
        float currentRoll = Mathf.Cos(phase) * roll;

        // Y축 회전 없이 기울기 적용
        tiltPivot.localRotation = initialTiltRotation * Quaternion.Euler(currentPitch, 0f, currentRoll);
    }
}