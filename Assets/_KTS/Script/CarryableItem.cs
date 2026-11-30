using Fusion;
using UnityEngine;

namespace KTS
{
    public enum ItemSize
    {
        Small,
        Medium,
        Large
    }

    [RequireComponent(typeof(NetworkObject))]
    [RequireComponent(typeof(NetworkTransform))]
    [RequireComponent(typeof(BoxCollider))]
    public class CarryableItem : NetworkBehaviour
    {
        [Header("Item Information")]
        [SerializeField] private string itemName = "Box";
        [SerializeField] private ItemSize itemSize = ItemSize.Small;
        [SerializeField] private float weight = 5f;
        [SerializeField] private int value = 100;

        [Networked] public NetworkObject Carrier { get; private set; }
        [Networked] public NetworkBool IsCarried { get; private set; }

        private BoxCollider itemCollider;
        private Vector3 originalPosition;
        private Quaternion originalRotation;

        public string ItemName => itemName;
        public ItemSize Size => itemSize;
        public float Weight => weight;
        public int Value => value;

        public float SpeedMultiplier => itemSize switch
        {
            ItemSize.Small => 1f,
            ItemSize.Medium => 0.65f,
            ItemSize.Large => 0.45f,
            _ => 1f
        };

        private void Awake()
        {
            itemCollider = GetComponent<BoxCollider>();
        }

        public override void Spawned()
        {
            originalPosition = transform.position;
            originalRotation = transform.rotation;

            UpdateCollider();
        }

        // 물건 들기
        public bool TryPickup(NetworkObject player)
        {
            if (!HasStateAuthority || IsCarried || player == null) return false;

            // 대형 물건은 추후 협동 운반으로 구현
            if (itemSize == ItemSize.Large) return false;

            Carrier = player;
            IsCarried = true;

            UpdateCollider();

            return true;
        }

        // 운반 위치 이동
        public void Follow(Transform holdPoint)
        {
            if (!HasStateAuthority || !IsCarried || holdPoint == null) return;

            transform.SetPositionAndRotation(holdPoint.position, holdPoint.rotation);
        }

        // 물건 내려놓기
        public bool TryPlace(Vector3 groundPosition, Quaternion rotation, LayerMask collisionMask)
        {
            if (!HasStateAuthority || !IsCarried) return false;

            Vector3 halfSize = Vector3.Scale(itemCollider.size * 0.5f, transform.lossyScale);
            Vector3 center = groundPosition + Vector3.up * (halfSize.y + 0.03f);

            // 다른 물체와 겹치는지 확인
            if (Physics.CheckBox(center, halfSize * 0.98f, rotation, collisionMask, QueryTriggerInteraction.Ignore))
                return false;

            Vector3 offset = rotation * Vector3.Scale(itemCollider.center, transform.lossyScale);

            Release(center - offset, rotation);

            return true;
        }

        // 접속 종료 등으로 정상적인 배치가 불가능한 경우
        public void ResetToOriginalPosition()
        {
            if (!HasStateAuthority) return;

            Release(originalPosition, originalRotation);
        }

        private void Release(Vector3 position, Quaternion rotation)
        {
            transform.SetPositionAndRotation(position, rotation);

            Carrier = null;
            IsCarried = false;

            UpdateCollider();
            Physics.SyncTransforms();
        }

        private void UpdateCollider()
        {
            if (itemCollider != null)
                itemCollider.enabled = !IsCarried;
        }

        public override void Render()
        {
            UpdateCollider();
        }
    }
}