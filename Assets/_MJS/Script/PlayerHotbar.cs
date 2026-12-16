using Fusion;
using UnityEngine;
using UnityEngine.InputSystem;
using KTS;

namespace MJS
{
    // 플레이어마다 하나씩 붙는 "인벤토리(핫바)".
    // 역할 분담:
    //   데이터(칸별 종류/개수) : 호스트만 바꾸고, [Networked]라서 모든 피어가 읽는다.
    //   입력(1/2/3 키)        : 내 컴퓨터에서만 감지 → RPC로 호스트에 "n번 칸 써줘" 요청
    //   효과(회복/충전)       : 호스트가 검증 후 적용 (치트 방지)
    public class PlayerHotbar : NetworkBehaviour
    {
        public const int SlotCount = 3;

        [Header("Stack")]
        [SerializeField, Min(1)] private int maxStack = 5;           // 한 칸에 쌓을 수 있는 최대 개수

        [Header("Use Effect")]
        [SerializeField, Min(0)] private int healAmount = 2;          // 고기: 회복할 체력 칸 수
        [SerializeField, Range(0f, 100f)] private float batteryPercent = 50f; // 배터리: 충전 퍼센트

        // [Networked] 배열: 호스트가 값을 쓰면 모든 클라이언트에 자동으로 복제된다.
        // Capacity = 배열 크기. Fusion 2에서는 "=> default" 형태로 선언한다.
        // (컴파일 에러가 나면 메시지를 알려주세요. 문법만 맞추면 됩니다.)
        [Networked, Capacity(SlotCount)] private NetworkArray<byte> ItemTypes => default; // 칸별 종류(ItemId)
        [Networked, Capacity(SlotCount)] private NetworkArray<byte> Counts => default;    // 칸별 개수

        // =====================================================================
        // [읽기] UI나 다른 스크립트가 호출. 모든 피어에서 최신 값이 읽힌다.
        // =====================================================================
        public ItemId GetItem(int slot)
        {
            if (slot < 0 || slot >= SlotCount) return ItemId.None;   // 잘못된 번호 방어
            return (ItemId)ItemTypes[slot];
        }

        public int GetCount(int slot)
        {
            if (slot < 0 || slot >= SlotCount) return 0;
            return Counts[slot];
        }

        // =====================================================================
        // [호스트] 아이템 습득. 성공하면 true (호출한 쪽이 월드 아이템을 Despawn한다)
        // 규칙: 1) 같은 종류가 있고 꽉 차지 않은 칸 → 개수 +1
        //       2) 없으면 가장 앞의 빈 칸 → (종류, 1)
        //       3) 둘 다 없으면 실패
        // 같은 종류 검사를 "먼저" 하는 이유: 빈 칸 검사를 먼저 하면
        // 1번 칸에 고기가 있는데도 2번 칸에 새로 넣어버려서 쌓기가 깨진다.
        // =====================================================================
        public bool TryAdd(ItemId id)
        {
            // 데이터는 호스트만 바꾼다. None은 아이템이 아니므로 거부.
            if (!HasStateAuthority || id == ItemId.None) return false;

            // 1) 같은 종류 칸에 쌓기
            for (int i = 0; i < SlotCount; i++)
            {
                if ((ItemId)ItemTypes[i] == id && Counts[i] < maxStack)
                {
                    Counts.Set(i, (byte)(Counts[i] + 1));
                    return true;
                }
            }

            // 2) 빈 칸에 새로 넣기
            for (int i = 0; i < SlotCount; i++)
            {
                if ((ItemId)ItemTypes[i] == ItemId.None)
                {
                    ItemTypes.Set(i, (byte)id);
                    Counts.Set(i, 1);
                    return true;
                }
            }

            // 3) 가득 참
            return false;
        }

        // =====================================================================
        // [로컬] 매 프레임: 1/2/3 키 입력 감지
        // Update는 모든 피어에서 돌지만, HasInputAuthority 검사로 "내 플레이어"만 통과시킨다.
        // =====================================================================
        private void Update()
        {
            if (Object == null || !Object.IsValid || !HasInputAuthority) return;

            // 입력이 막힌 상태(포커스 없음, 커서 풀림, 메뉴 열림)에서는 무시한다.
            // 상점과 같은 조건이라, 메뉴에서 숫자를 눌러도 아이템이 쓰이지 않는다.
            if (!Application.isFocused || Cursor.lockState != CursorLockMode.Locked) return;
            if (EmoteMenu.IsOpen || CharacterCabinet.IsOpen || GameOptionManager.IsOpen) return;

            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            // "누르고 있는 중"이 아니라 "이번 프레임에 눌린 순간"에만 한 번 요청
            if (kb.digit1Key.wasPressedThisFrame) RPC_UseSlot(0);
            else if (kb.digit2Key.wasPressedThisFrame) RPC_UseSlot(1);
            else if (kb.digit3Key.wasPressedThisFrame) RPC_UseSlot(2);

            // ---- 테스트 전용: 월드 아이템이 생기기 전까지 임시로 아이템 넣기. 나중에 지울 것 ----
            if (kb.f5Key.wasPressedThisFrame) RPC_DebugAdd((byte)ItemId.Meat);
            if (kb.f6Key.wasPressedThisFrame) RPC_DebugAdd((byte)ItemId.Battery);
        }

        // =====================================================================
        // [RPC] 클라이언트 → 호스트: "n번 칸 아이템을 써주세요"
        // InputAuthority: 이 플레이어의 주인만 보낼 수 있다. (남의 핫바를 못 씀)
        // StateAuthority: 실행은 호스트에서만.
        // 칸 번호만 보낸다. 무슨 아이템인지는 호스트가 자기 데이터에서 읽는다.
        // =====================================================================
        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        private void RPC_UseSlot(int slot)
        {
            if (!HasStateAuthority) return;

            // 1) 조작된 번호, 빈 칸 방어
            if (slot < 0 || slot >= SlotCount) return;
            if (Counts[slot] <= 0) return;

            ItemId id = (ItemId)ItemTypes[slot];

            // 2) 효과 적용. 적용 못 했으면(체력 가득 등) 아이템을 소모하지 않는다.
            if (!TryApplyEffect(id)) return;

            // 3) 개수 -1, 0이 되면 빈 칸으로 되돌린다.
            byte left = (byte)(Counts[slot] - 1);
            Counts.Set(slot, left);
            if (left == 0) ItemTypes.Set(slot, (byte)ItemId.None);
        }

        // 종류별 효과. 상점 TryPurchase의 효과 부분과 같은 검사를 쓴다.
        private bool TryApplyEffect(ItemId id)
        {
            PlayerStatus status = GetComponent<PlayerStatus>();
            if (status == null || status.IsDead) return false;

            switch (id)
            {
                case ItemId.Meat:
                    if (status.Health >= status.MaxHealth) return false;   // 가득이면 거부
                    status.Heal(healAmount);
                    return true;

                case ItemId.Battery:
                    PlayerFlashlight flashlight = GetComponent<PlayerFlashlight>();
                    if (flashlight == null) return false;
                    if (flashlight.Battery >= flashlight.MaxBattery) return false;
                    flashlight.RechargeBattery(flashlight.MaxBattery * batteryPercent / 100f);
                    return true;
            }

            return false;
        }

        // ---- 테스트 전용 RPC. 나중에 지울 것 ----
        [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
        private void RPC_DebugAdd(byte id)
        {
            if (!HasStateAuthority) return;
            bool ok = TryAdd((ItemId)id);
            Debug.Log($"[Hotbar Debug] {(ItemId)id} 추가 {(ok ? "성공" : "실패(가득)")}");
        }
    }
}