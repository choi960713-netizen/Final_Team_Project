using UnityEngine;
using Fusion;

namespace KTS
{
    public class PlayerFlashlight : NetworkBehaviour
    {
        [Header("Flashlight Settings")]
        [SerializeField] private Light flashlight;

        [Networked] public NetworkBool IsFlashlightOn { get; set; }
        [Networked] private float LookPitch { get; set; }

        // 초기 상태
        public override void Spawned()
        {
            UpdateFlashlight();
        }

        // 손전등 켜기 / 끄기
        public void ToggleFlashlight()
        {
            if (!HasStateAuthority) return;

            IsFlashlightOn = !IsFlashlightOn;
        }

        // 플레이어 상하 시점 동기화
        public void UpdateLookRotation(Vector2 lookRotation)
        {
            if (!HasStateAuthority) return;

            LookPitch = lookRotation.x;
        }

        // 모든 플레이어에게 손전등 표시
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