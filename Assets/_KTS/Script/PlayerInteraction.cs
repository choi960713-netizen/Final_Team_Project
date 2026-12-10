using Fusion;
using HGD.Mansion;
using UnityEngine;
using UnityEngine.SceneManagement;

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

        public CarryableItem HeldCarryable => HeldItem != null ? HeldItem.GetComponent<CarryableItem>() : null;

        public bool IsLargeCarryActive
        {
            get
            {
                CarryableItem item = HeldCarryable;

                return item != null && item.Size == ItemSize.Large && item.IsCarried;
            }
        }

        // 운반 중 이동속도
        public float SpeedMultiplier
        {
            get
            {
                CarryableItem item = HeldCarryable;

                if (item == null) return 1f;

                return item.SpeedMultiplier;
            }
        }

        public void ProcessInput(GameplayInput input, NetworkButtons previousButtons)
        {
            if (!HasStateAuthority) return;
            if (cameraRoot == null || holdPoint == null) return;

            // 소형 및 중형 운반 처리
            if (HeldItem != null)
            {
                CarryableItem item = HeldCarryable;

                if (item == null)
                {
                    HeldItem = null;
                    return;
                }

                // 대형은 CarryableItem에서 별도로 이동 처리
                if (item.Size != ItemSize.Large)
                {
                    if (!item.Follow(holdPoint))
                    {
                        item.BeginDrop(true);
                        HeldItem = null;

                        print("장애물 충돌로 이삿짐을 떨어뜨렸습니다.");

                        return;
                    }
                }
            }

            // E키 상호작용
            if (!input.Buttons.WasPressed(previousButtons, PlayerButton.Interact)) return;
            bool hitSomething = TryRaycastInteraction(input.LookRotation, out RaycastHit hit);
            if (hitSomething && MansionDoorNetwork.TryInteract(hit.collider)) return;
            if (HeldItem != null)
                TryDrop();
            else if (hitSomething)
                TryPickup(hit.collider);
        }

        private bool TryRaycastInteraction(Vector2 lookRotation, out RaycastHit hit)
        {
            Vector3 origin = cameraRoot.position;
            Vector3 direction = Quaternion.Euler(lookRotation.x, lookRotation.y, 0f) * Vector3.forward;
            Physics.SyncTransforms();
            return gameObject.scene.GetPhysicsScene().Raycast(origin, direction, out hit,
                interactionDistance, interactionMask, QueryTriggerInteraction.Ignore);
        }

        // 물건 들기
        private void TryPickup(Collider target)
        {
            CarryableItem item = target.GetComponentInParent<CarryableItem>();

            if (item == null || item.IsFalling) return;

            if (!item.TryPickup(Object)) return;

            // 대형 이삿짐
            if (item.Size == ItemSize.Large)
            {
                HeldItem = item.Object;

                return;
            }

            // 소형 및 중형 이삿짐
            if (!item.Follow(holdPoint))
            {
                item.BeginDrop();

                print("물건을 들 공간이 부족합니다.");

                return;
            }

            HeldItem = item.Object;

            print($"{item.ItemName} 들기 성공");
        }

        // 물건 내려놓기
        private void TryDrop()
        {
            CarryableItem item = HeldCarryable;

            if (item != null)
            {
                item.BeginDrop();

                print($"{item.ItemName} 운반 해제");
            }

            HeldItem = null;
        }

        // 이삿짐에서 운반 상태를 해제할 때 호출
        public void ClearHeldItem(NetworkObject item)
        {
            if (!HasStateAuthority) return;

            if (HeldItem == item)
                HeldItem = null;
        }

        // 접속 종료 시 물건 내려놓기
        public void ReleaseOnDisconnect()
        {
            if (!HasStateAuthority) return;

            TryDrop();
        }
    }
}