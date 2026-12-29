using UnityEngine;
using Fusion;

namespace KTS
{
    public class PlayerFlashlight : NetworkBehaviour
    {
        [Header("Flashlight Settings")]
        [SerializeField] private Light flashlight;

        [Header("Battery Settings")]
        [SerializeField] private float maxBattery = 100f;
        [SerializeField] private float batteryDrainPerSecond = 0.5f;

        [Networked] public NetworkBool IsFlashlightOn { get; set; }
        [Networked] private float LookPitch { get; set; }
        [Networked] public float Battery { get; set; }

        public float BatteryRatio => Mathf.Clamp01(Battery / Mathf.Max(0.001f, maxBattery));
        public float MaxBattery => maxBattery;

        internal bool CoversRescueTarget(Vector3 forward, Vector3 delta)
        {
            return IsFlashlightOn && Battery > 0 && flashlight &&
                delta.sqrMagnitude <= flashlight.range * flashlight.range &&
                Vector3.Angle(forward, delta) <= flashlight.spotAngle * 0.5f;
        }

        // 초기 상태
        public override void Spawned()
        {
            if (HasStateAuthority)
                Battery = maxBattery;

            UpdateFlashlight();
        }

        // 손전등 켜기 / 끄기
        public void ToggleFlashlight()
        {
            if (!HasStateAuthority) return;

            if (!IsFlashlightOn && Battery <= 0f)
            {
                print("손전등 배터리 부족");
                return;
            }

            IsFlashlightOn = !IsFlashlightOn;
        }

        // 배터리 소모
        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority || !IsFlashlightOn) return;

            Battery = Mathf.Max(0f, Battery - batteryDrainPerSecond * Runner.DeltaTime);

            if (Battery <= 0f)
            {
                IsFlashlightOn = false;

                print("손전등 배터리 소진");
            }
        }

        // 배터리 충전
        public void RechargeBattery(float amount)
        {
            if (!HasStateAuthority || amount <= 0f) return;

            Battery = Mathf.Min(maxBattery, Battery + amount);

            print($"손전등 충전 : {Battery:F1}");
        }

        // 플레이어 상하 시점 동기화
        public void UpdateLookRotation(Vector2 lookRotation)
        {
            if (!HasStateAuthority) return;

            LookPitch = lookRotation.x;
        }

        // 손전등 렌더링
        public override void Render()
        {
            UpdateFlashlight();
        }

        // 손전등 상태 및 방향 적용
        private void UpdateFlashlight()
        {
            if (flashlight == null) return;

            flashlight.enabled = IsFlashlightOn;
            flashlight.transform.localRotation = Quaternion.Euler(LookPitch, 0f, 0f);
        }
    }
}