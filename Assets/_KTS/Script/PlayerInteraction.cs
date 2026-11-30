using Fusion;
using UnityEngine;

namespace KTS
{
    public class PlayerInteraction : NetworkBehaviour
    {
        [Header("References")]
        [SerializeField] private Transform cameraRoot;
        [SerializeField] private Transform holdPoint;

        [Header("Interaction Settings")]
        [SerializeField] private float interactionDistance = 2.5f;
        [SerializeField] private LayerMask interactionMask = ~0;

        [Networked] public NetworkObject HeldItem { get; private set; }

        public bool IsCarrying => HeldItem != null;

        public float SpeedMultiplier
        {
            get
            {
                if (HeldItem == null) return 1f;

                CarryableItem item = HeldItem.GetComponent<CarryableItem>();

                return item != null ? item.SpeedMultiplier : 1f;
            }
        }

        public void ProcessInput(GameplayInput input, NetworkButtons previousButtons)
        {
            // 물건의 최종 상태는 Host에서만 변경
            if (!HasStateAuthority) return;
            if (cameraRoot == null || holdPoint == null) return;

            if (HeldItem != null)
            {
                CarryableItem item = HeldItem.GetComponent<CarryableItem>();

                if (item != null) item.Follow(holdPoint);
            }

            if (!input.Buttons.WasPressed(previousButtons, PlayerButton.Interact)) return;

            if (HeldItem != null)
                TryDrop();
            else
                TryPickup(input.LookRotation);
        }

        // 물건 감지 및 들기
        private void TryPickup(Vector2 lookRotation)
        {
            Vector3 origin = cameraRoot.position;
            Vector3 direction = Quaternion.Euler(lookRotation.x, lookRotation.y, 0f) * Vector3.forward;

            if (!Physics.Raycast(origin, direction, out RaycastHit hit, interactionDistance, interactionMask, QueryTriggerInteraction.Ignore))
                return;

            CarryableItem item = hit.collider.GetComponentInParent<CarryableItem>();

            if (item == null) return;

            if (item.Size == ItemSize.Large)
            {
                print("대형 이삿짐은 두 명이 필요합니다.");
                return;
            }

            if (!item.TryPickup(Object)) return;

            HeldItem = item.Object;

            item.Follow(holdPoint);

            print($"{item.ItemName} 들기 성공");
        }

        // 물건 내려놓기
        private bool TryDrop()
        {
            if (HeldItem == null) return false;

            CarryableItem item = HeldItem.GetComponent<CarryableItem>();

            if (item == null)
            {
                HeldItem = null;
                return false;
            }

            Vector3 origin = new Vector3(transform.position.x, holdPoint.position.y, transform.position.z);
            Vector3 direction = holdPoint.position - origin;

            // 플레이어와 배치 위치 사이의 벽 확인
            if (Physics.Raycast(origin, direction.normalized, direction.magnitude, interactionMask, QueryTriggerInteraction.Ignore))
            {
                print("앞에 장애물이 있습니다.");
                return false;
            }

            // 내려놓을 바닥 감지
            Vector3 dropOrigin = holdPoint.position + Vector3.up * 0.3f;

            if (!Physics.Raycast(dropOrigin, Vector3.down, out RaycastHit hit, 3f, interactionMask, QueryTriggerInteraction.Ignore))
            {
                print("내려놓을 수 있는 바닥이 없습니다.");
                return false;
            }

            Quaternion rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);

            if (!item.TryPlace(hit.point, rotation, interactionMask))
            {
                print("물건을 내려놓을 공간이 부족합니다.");
                return false;
            }

            HeldItem = null;

            print($"{item.ItemName} 내려놓기 성공");

            return true;
        }

        // 운반 중 접속을 종료했을 때 처리
        public void ReleaseOnDisconnect()
        {
            if (!HasStateAuthority || HeldItem == null) return;

            if (TryDrop()) return;

            CarryableItem item = HeldItem.GetComponent<CarryableItem>();

            if (item != null) item.ResetToOriginalPosition();

            HeldItem = null;
        }
    }
}