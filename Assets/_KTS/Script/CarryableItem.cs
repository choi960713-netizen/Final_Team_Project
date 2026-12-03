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

        [Header("Movement Settings")]
        [SerializeField] private float smallSpeed = 1f;
        [SerializeField] private float mediumSpeed = 0.5f;
        [SerializeField] private float largeSpeed = 0.35f;

        [Header("Durability Settings")]
        [SerializeField] private int maxDurability = 100;
        [SerializeField] private int wallDamage = 5;
        [SerializeField] private float safeImpactSpeed = 4.5f;
        [SerializeField] private float impactDamageMultiplier = 10f;

        [Header("Physics Settings")]
        [SerializeField] private float gravity = 20f;
        [SerializeField] private float maxFallSpeed = 25f;
        [SerializeField] private LayerMask obstacleMask = ~0;

        [Header("Cooperative Carry Settings")]
        [SerializeField] private float partnerWaitDistance = 2.5f;
        [SerializeField] private float liftHeight = 0.35f;
        [SerializeField] private float maxGripDrift = 1.4f;
        [SerializeField] private float maxHeightDifference = 0.7f;

        [Networked] public NetworkObject SecondCarrier { get; private set; }        
        [Networked] private Vector3 CarryOffset { get; set; }
        [Networked] private Vector3 StartSeparation { get; set; }
        [Networked] public NetworkObject Carrier { get; private set; }
        [Networked] public NetworkBool IsCarried { get; private set; }
        [Networked] public NetworkBool IsFalling { get; private set; }
        [Networked] public int Durability { get; private set; }
        [Networked] private float FallSpeed { get; set; }

        public bool IsWaitingForPartner => itemSize == ItemSize.Large && Carrier != null && !IsCarried;
        public bool IsCooperativeCarrying => itemSize == ItemSize.Large && IsCarried && Carrier != null && SecondCarrier != null;
        private BoxCollider itemCollider;
        private Vector3 originalPosition;
        private Quaternion originalRotation;

        private const float Skin = 0.015f;

        public string ItemName => itemName;
        public ItemSize Size => itemSize;
        public float Weight => weight;
        public int OriginalValue => value;
        public int MaxDurability => Mathf.Max(1, maxDurability);
        public float DurabilityRatio => Mathf.Clamp01((float)Durability / MaxDurability);
        public int Value => Mathf.RoundToInt(value * DurabilityRatio);
        public bool IsBroken => Durability <= 0;
        // 내구도 UI에 전달할 비율
        public float HudDurabilityRatio => Mathf.Clamp01(DurabilityRatio);

        // 배송 시 지급할 이삿짐 가격
        public int DeliveryPrice => Value;
        public float SpeedMultiplier => itemSize switch
        {
            ItemSize.Small => smallSpeed,
            ItemSize.Medium => mediumSpeed,
            ItemSize.Large => largeSpeed,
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

            if (HasStateAuthority)
            {
                Durability = MaxDurability;
                FallSpeed = 0f;
                IsFalling = false;
            }

            UpdateCollider();
        }

        // 물건 들기
        public bool TryPickup(NetworkObject player)
        {
            if (!HasStateAuthority || IsCarried || IsFalling || player == null) return false;

            // 대형 이삿짐 협동 운반
            if (itemSize == ItemSize.Large)
                return TryPickupLarge(player);

            // 소형 및 중형 이삿짐
            Carrier = player;
            IsCarried = true;
            FallSpeed = 0f;

            UpdateCollider();

            return true;
        }
        // 대형 이삿짐 잡기
        private bool TryPickupLarge(NetworkObject player)
        {
            if (Carrier == player || SecondCarrier == player) return false;

            // 첫 번째 운반자 등록
            if (Carrier == null)
            {
                Carrier = player;

                print($"{itemName} : 동료를 기다리는 중");

                return true;
            }

            // 세 번째 플레이어 참여 방지
            if (SecondCarrier != null) return false;

            // 첫 번째 운반자가 물건 근처에 있는지 확인
            if (!IsNearItem(Carrier))
            {
                BeginDrop();
                return false;
            }

            // 물건 들어 올리기
            Vector3 liftedPosition = transform.position + Vector3.up * liftHeight;

            if (!TryMoveTo(liftedPosition, transform.rotation))
            {
                print("이삿짐을 들어 올릴 공간이 부족합니다.");
                return false;
            }

            // 두 번째 운반자 등록
            SecondCarrier = player;

            Vector3 firstPosition = Carrier.transform.position;
            Vector3 secondPosition = SecondCarrier.transform.position;

            // 두 플레이어의 중간 위치 계산
            Vector3 center = (firstPosition + secondPosition) * 0.5f;

            CarryOffset = transform.position - center;
            StartSeparation = secondPosition - firstPosition;

            IsCarried = true;
            FallSpeed = 0f;

            UpdateCollider();

            print($"{itemName} : 2인 협동 운반 시작");

            return true;
        }

        // 플레이어가 이삿짐 근처에 있는지 확인
        private bool IsNearItem(NetworkObject player)
        {
            if (player == null || !player.IsValid) return false;

            Vector3 playerPosition = player.transform.position + Vector3.up * 1.6f;
            Vector3 closestPoint = itemCollider.ClosestPoint(playerPosition);

            return Vector3.Distance(playerPosition, closestPoint) <= partnerWaitDistance;
        }

        // 협동 운반 위치 갱신
        private void UpdateLargeCarry()
        {
            if (itemSize != ItemSize.Large) return;

            // 동료 대기 상태
            if (IsWaitingForPartner)
            {
                if (!IsNearItem(Carrier))
                {
                    BeginDrop();

                    print("이삿짐에서 너무 멀어져 운반이 취소되었습니다.");
                }

                return;
            }

            if (!IsCarried) return;

            // 운반자 이탈 확인
            if (Carrier == null || SecondCarrier == null)
            {
                BeginDrop();
                return;
            }

            Vector3 firstPosition = Carrier.transform.position;
            Vector3 secondPosition = SecondCarrier.transform.position;

            Vector3 separation = secondPosition - firstPosition;

            // 두 플레이어의 상대적인 거리 변화 확인
            Vector3 drift = separation - StartSeparation;

            float heightDifference = Mathf.Abs(drift.y);
            drift.y = 0f;

            if (drift.magnitude > maxGripDrift || heightDifference > maxHeightDifference)
            {
                BeginDrop();

                print("두 플레이어의 운반 위치가 너무 멀어졌습니다.");

                return;
            }

            // 두 플레이어의 중간 위치 계산
            Vector3 center = (firstPosition + secondPosition) * 0.5f;
            Vector3 targetPosition = center + CarryOffset;

            // 장애물 충돌 확인
            if (!TryMoveTo(targetPosition, transform.rotation))
            {
                BeginDrop(true);

                print("대형 이삿짐이 장애물에 충돌했습니다.");
            }
        }

        // 운반 중 이동 및 충돌 검사
        // 소형 및 중형 이삿짐 이동
        public bool Follow(Transform holdPoint)
        {
            if (!HasStateAuthority || !IsCarried || holdPoint == null) return false;

            return TryMoveTo(holdPoint.position, holdPoint.rotation);
        }

        // 공통 이동 및 충돌 검사
        private bool TryMoveTo(Vector3 position, Quaternion rotation)
        {
            Physics.SyncTransforms();

            Vector3 currentCenter = GetCenter(transform.position, transform.rotation);
            Vector3 targetCenter = GetCenter(position, rotation);

            Vector3 movement = targetCenter - currentCenter;
            float distance = movement.magnitude;

            Vector3 halfSize = GetHalfSize();

            // 이동 경로의 장애물 검사
            if (distance > 0.001f && FindObstacle(currentCenter, halfSize, movement.normalized, transform.rotation, distance, out _))
                return false;

            // 최종 위치의 장애물 검사
            Collider[] overlaps = Physics.OverlapBox(targetCenter, halfSize, rotation, obstacleMask, QueryTriggerInteraction.Ignore);

            foreach (Collider obstacle in overlaps)
            {
                if (IsObstacle(obstacle)) return false;
            }

            transform.SetPositionAndRotation(position, rotation);

            return true;
        }

        // 물건 떨어뜨리기
        public void BeginDrop(bool hitWall = false)
        {
            if (!HasStateAuthority) return;

            bool wasCarried = IsCarried;

            // 모든 운반자의 상태 해제
            ClearCarriers();

            IsCarried = false;
            IsFalling = wasCarried;
            FallSpeed = 0f;

            if (wasCarried && hitWall)
                ApplyDamage(wallDamage);

            UpdateCollider();
            Physics.SyncTransforms();
        }

        // 운반자 초기화
        private void ClearCarriers()
        {
            NetworkObject first = Carrier;
            NetworkObject second = SecondCarrier;

            Carrier = null;
            SecondCarrier = null;

            CarryOffset = Vector3.zero;
            StartSeparation = Vector3.zero;

            if (first != null && first.IsValid)
                first.GetComponent<PlayerInteraction>()?.ClearHeldItem(Object);

            if (second != null && second.IsValid)
                second.GetComponent<PlayerInteraction>()?.ClearHeldItem(Object);
        }

        // 네트워크 물리 처리
        public override void FixedUpdateNetwork()
        {
            if (!HasStateAuthority) return;

            // 대형 이삿짐 협동 운반 처리
            UpdateLargeCarry();

            if (!IsFalling) return;

            float deltaTime = Runner.DeltaTime;

            FallSpeed = Mathf.Min(FallSpeed + gravity * deltaTime, maxFallSpeed);

            float distance = FallSpeed * deltaTime;

            Physics.SyncTransforms();

            Vector3 center = GetCenter(transform.position, transform.rotation);
            Vector3 halfSize = GetHalfSize();

            // 낙하 중 바닥 및 장애물 충돌 검사
            if (FindObstacle(center, halfSize, Vector3.down, transform.rotation, distance + Skin, out RaycastHit hit))
            {
                float moveDistance = Mathf.Max(0f, hit.distance - Skin);

                transform.position += Vector3.down * moveDistance;

                HandleImpact(FallSpeed);

                FallSpeed = 0f;
                IsFalling = false;
            }
            else
            {
                transform.position += Vector3.down * distance;
            }

            // 맵 아래로 떨어졌을 경우 복구
            if (transform.position.y < -20f)
            {
                ResetToOriginalPosition();
            }
        }

        // 낙하 충격에 따른 데미지
        private void HandleImpact(float impactSpeed)
        {
            if (impactSpeed <= safeImpactSpeed) return;

            int damage = Mathf.CeilToInt((impactSpeed - safeImpactSpeed) * impactDamageMultiplier);

            ApplyDamage(damage);
        }

        // 내구도 감소
        public void ApplyDamage(int damage)
        {
            if (!HasStateAuthority || damage <= 0 || IsBroken) return;

            Durability = Mathf.Max(0, Durability - damage);

            print($"{itemName} 손상 : -{damage} / 남은 내구도 : {Durability}");

            if (IsBroken)
            {
                print($"{itemName} 파손되었습니다.");
            }
        }

        // 충돌체의 중심
        private Vector3 GetCenter(Vector3 position, Quaternion rotation)
        {
            return position + rotation * Vector3.Scale(itemCollider.center, transform.lossyScale);
        }

        // 충돌체의 절반 크기
        private Vector3 GetHalfSize()
        {
            Vector3 size = Vector3.Scale(itemCollider.size * 0.5f, transform.lossyScale);

            return new Vector3(
                Mathf.Max(0.005f, Mathf.Abs(size.x) - Skin),
                Mathf.Max(0.005f, Mathf.Abs(size.y) - Skin),
                Mathf.Max(0.005f, Mathf.Abs(size.z) - Skin)
            );
        }

        // 이동 경로의 가장 가까운 장애물 탐색
        private bool FindObstacle(Vector3 center, Vector3 halfSize, Vector3 direction, Quaternion rotation, float distance, out RaycastHit closestHit)
        {
            closestHit = default;

            RaycastHit[] hits = Physics.BoxCastAll(center, halfSize, direction, rotation, distance, obstacleMask, QueryTriggerInteraction.Ignore);

            float nearestDistance = float.PositiveInfinity;
            bool found = false;

            foreach (RaycastHit hit in hits)
            {
                if (!IsObstacle(hit.collider)) continue;
                if (hit.distance >= nearestDistance) continue;

                nearestDistance = hit.distance;
                closestHit = hit;
                found = true;
            }

            return found;
        }

        // 자기 자신의 Collider 및 플레이어 제외
        private bool IsObstacle(Collider obstacle)
        {
            if (obstacle == null) return false;
            if (obstacle.transform == transform || obstacle.transform.IsChildOf(transform)) return false;
            if (obstacle.GetComponentInParent<PlayerMovement>() != null) return false;

            return true;
        }

        // 초기 위치 복구
        public void ResetToOriginalPosition()
        {
            if (!HasStateAuthority) return;

            ClearCarriers();

            IsCarried = false;
            IsFalling = false;
            FallSpeed = 0f;

            transform.SetPositionAndRotation(originalPosition, originalRotation);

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