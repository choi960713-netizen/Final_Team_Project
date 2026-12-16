namespace MJS
{
    // 아이템 종류. 핫바 / 월드 아이템 / 상점이 모두 이 enum 하나를 공유한다.
    // : byte → 네트워크로 보낼 때 1바이트면 충분하므로 용량을 아낀다.
    // 0(None)은 "빈칸"으로 예약. 새 아이템은 뒤에 추가만 하고 순서/값은 바꾸지 않는다.
    public enum ItemId : byte
    {
        None = 0,
        Meat = 1,
        Battery = 2,
    }
}