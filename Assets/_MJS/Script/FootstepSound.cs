using UnityEngine;

namespace MJS
{
    // 플레이어 프리팹에 붙인다. 프리팹은 모든 PC에서 생성되므로 내 발소리, 다른 플레이어 발소리가
    // 각자 PC에서 자동으로 재생된다. (네트워크로 소리를 보내지 않는다)
    [RequireComponent(typeof(AudioSource))]
    public class FootstepSound : MonoBehaviour
    {
        [Header("Clips")]
        [SerializeField] private AudioClip[] clips;                      // footstep_a, footstep_b ...
        [SerializeField] private AudioClip[] mansionClips;
        [SerializeField, Range(0f, 0.2f)] private float pitchRange = 0.07f;

        [Header("Speed (PlayerMovement 값과 맞출 것)")]
        [SerializeField] private float walkSpeed = 3f;                   // 걷기 속도
        [SerializeField] private float runSpeed = 6f;                  // 달리기 속도

        [Header("Step Interval (초)")]
        [SerializeField, Min(0.05f)] private float walkInterval = 0.35f; // 걸을 때 걸음 간격
        [SerializeField, Min(0.05f)] private float runInterval = 0.25f;   // 달릴 때 걸음 간격
        [SerializeField, Min(0.05f)] private float minInterval = 0.1f;   // 간격 하한
        [SerializeField, Min(0.1f)] private float maxInterval = 1f;      // 간격 상한 (아주 느릴 때)

        [Header("Move Detection")]
        [SerializeField] private float minSpeed = 0.5f;                  // 이 속도 미만이면 멈춘 것으로 본다
        [SerializeField] private float maxSpeed = 15f;                   // 이 속도 초과는 순간이동으로 보고 무시
        [SerializeField, Min(1f)] private float smoothing = 15f;         // 속도 보정 강도 (클수록 즉각 반응)

        [Header("Volume")]
        [SerializeField] private float fullVolumeSpeed = 4f;             // 이 속도 이상이면 최대 볼륨
        [SerializeField, Range(0f, 1f)] private float minVolume = 0.3f;  // 느리게 움직일 때(앉기 등) 볼륨

        [Header("Ground Check")]
        [SerializeField] private LayerMask groundMask = ~0;
        [SerializeField] private float groundCheckDistance = 0.3f;

        [Header("3D Sound")]
        [SerializeField] private float minDistance = 1f;
        [SerializeField] private float maxDistance = 15f;

        private AudioSource source;
        private Vector3 lastPos;
        private float smoothSpeed;
        private float timer;
        private int lastIndex = -1;
        private bool initialized;

        private void Awake()
        {
            source = GetComponent<AudioSource>();

            // 다른 플레이어 발소리는 거리에 따라 작아져야 하므로 3D 설정을 코드로 보장한다.
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = minDistance;
            source.maxDistance = maxDistance;
        }

        // Update가 아니라 LateUpdate: Fusion이 위치를 갱신(보간)한 "다음에" 읽어야 프레임마다 값이 튀지 않는다.
        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;                      // 일시정지(timeScale 0) 시 0으로 나누기 방지

            Vector3 pos = transform.position;

            // 첫 프레임에는 위치만 기억한다. (프리팹 원점 → 스폰 위치로 옮겨지는 순간을 걸음으로 착각하지 않게)
            if (!initialized)
            {
                lastPos = pos;
                timer = maxInterval;
                initialized = true;
                return;
            }

            Vector3 delta = pos - lastPos;
            delta.y = 0f;                              // 수평 이동만 계산
            lastPos = pos;

            float rawSpeed = delta.magnitude / dt;

            // 순간이동(리스폰 등)은 무시
            if (rawSpeed > maxSpeed)
            {
                smoothSpeed = 0f;
                return;
            }

            // 보간 때문에 프레임마다 속도가 들쭉날쭉한 것을 부드럽게 보정
            smoothSpeed = Mathf.Lerp(smoothSpeed, rawSpeed, 1f - Mathf.Exp(-smoothing * dt));

            // 계단 모서리에서 접지가 잠깐 끊겨도 마지막 발걸음부터의 경과 시간을 유지한다.
            timer = Mathf.Min(timer + dt, maxInterval);
            if (smoothSpeed < minSpeed) return;

            if (timer >= GetStepInterval(smoothSpeed) && TryGetGround(out var ground))
            {
                timer = 0f;
                PlayStep(smoothSpeed, ground.collider);
            }
        }

        // 속도에 따른 걸음 간격을 구한다.
        //   걷기 이상 : walkInterval ~ runInterval 사이를 속도에 맞춰 부드럽게 보간
        //   걷기 미만 : 느린 만큼 간격을 늘림 (앉기, 이삿짐 운반 등)
        private float GetStepInterval(float speed)
        {
            float interval;

            if (speed >= walkSpeed)
            {
                float t = Mathf.InverseLerp(walkSpeed, runSpeed, speed);
                interval = Mathf.Lerp(walkInterval, runInterval, t);
            }
            else
            {
                interval = walkInterval * (walkSpeed / speed);
            }

            return Mathf.Clamp(interval, minInterval, maxInterval);
        }

        private bool TryGetGround(out RaycastHit ground)
        {
            Vector3 origin = transform.position + Vector3.up * 0.1f;

            // 이 프로젝트의 다른 코드처럼 오브젝트가 속한 씬의 물리 씬을 쓴다.
            return gameObject.scene.GetPhysicsScene().Raycast(
                origin, Vector3.down, out ground, groundCheckDistance + 0.1f, groundMask, QueryTriggerInteraction.Ignore);
        }

        private AudioClip[] GetStepClips(Collider ground)
        {
            // 발을 디딘 플레이어의 바닥을 기준으로 실내와 실외를 구분한다.
            if (mansionClips != null && mansionClips.Length > 0 &&
                ground.GetComponentInParent<MansionDoorInteract>())
                return mansionClips;

            return clips;
        }

        private void PlayStep(float speed, Collider ground)
        {
            var sounds = GetStepClips(ground);
            if (sounds == null || sounds.Length == 0) return;

            int index;
            do { index = Random.Range(0, sounds.Length); }
            while (sounds.Length > 1 && index == lastIndex);   // 같은 소리 연속 방지
            lastIndex = index;

            float speedRatio = Mathf.Clamp01(speed / Mathf.Max(fullVolumeSpeed, 0.01f));
            float volume = Mathf.Lerp(minVolume, 1f, speedRatio * speedRatio);

            source.pitch = 1f + Random.Range(-pitchRange, pitchRange);
            source.PlayOneShot(sounds[index], volume);
        }
    }
}