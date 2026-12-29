# 서관 공통 이벤트와 스토리 퀘스트

MainScene의 West Wing Story를 선택한다. 한 Runner에 관리자 하나를 둔다. Maid Room Story의 Memo Text에서 메모 본문을 수정한다. Read Seconds는 메모 표시 시간, Lock Seconds는 복도 문 최대 잠금 시간이다. 침대와 바구니는 Maid.Return까지 이동할 수 없다. 항아리와 집사 청소 연동은 아래 침묵의 대가 항목을 참고한다.

## Inspector 설정 순서

1. Story Quest Manager의 Events에 고유 ID를 추가한다. 대소문자가 구분된다. 별도 선행 조건을 Requires에 입력하면 모두 완료돼야 한다. 최대 64개다.
2. Quests에 제목과 시작 이벤트 ID를 입력하고 Steps에 완료 이벤트 ID와 플레이어에게 보여줄 목표를 순서대로 추가한다. 시작 이벤트는 단계에 다시 넣지 않는다. 한 퀘스트의 마지막 ID를 다음 퀘스트의 시작 ID로 사용하면 바로 이어진다. 순서와 무관한 연출은 Events에만 등록한다.
3. 컴포넌트 메뉴에서 **스토리 설정 검사**를 실행한다. 배열을 복제하면 중복된 ID를 수정한다. 같은 단계 ID를 두 퀘스트에 넣으면 양쪽 선행 조건을 모두 요구하므로 개별 단계에는 별도 ID를 쓴다.
4. 이벤트 ID나 목록 순서를 바꿀 때는 Play Mode를 종료하고 Host와 Client에 같은 씬과 스크립트를 배포한다. 진행도는 해당 세션용이며 새 게임에서는 초기화된다.

## 이벤트를 발생시키는 세 가지 방법

- **구역 진입**은 씬의 빈 오브젝트에 Story Event Trigger를 추가하고 관리자를 드래그한 다음 ID와 로컬 중심 및 크기를 지정한다. Scene 창에서 녹색 박스를 확인한다. 별도 Collider는 필요 없다. Host가 플레이어 발 위치를 검사한다. 선행 조건 충족 시 이미 안에 있어도 실행한다. 반복은 전원이 나갔다가 재진입해야 한다. 구역은 관리자가 Spawn될 때 씬에서 수집한다.
- **바라보고 E**는 기존 상호작용 레이어에 있는 일반 Collider 또는 그 부모에 같은 컴포넌트를 추가한다. 관리자, ID, E키 안내를 설정한다. 기존 빈손 E 입력과 사거리 및 시야 판정을 쓴다. 장식용 메모처럼 별도 조사 대상을 권장한다. 같은 물체의 운반 입력보다 먼저 처리된다.
- **외부 호출**은 동료의 성공 UnityEvent에 관리자 오브젝트를 드래그하고 StoryQuestManager.Signal(string)을 선택한 다음 정적 문자열 인수에 ID를 입력한다. 실행자 정보가 필요하면 Story Event Trigger에 ID를 넣고 FireFor(GameObject)에 플레이어 루트를 전달한다. Fire()는 실행자 없이 요청한다. Host에서 발생하는 성공 콜백만 연결한다.

## 이벤트를 받는 쪽

| Inspector 항목 | 연결할 기능 |
|---|---|
| Host 판정 | AI 시작, 게임 규칙 변경. 전달 값은 실행자 플레이어 루트이며 외부 시스템 신호라면 null일 수 있다. |
| 전체 일회성 연출 | 현재 접속자의 소리, 흔들림, 애니메이션. 중간 접속자에게 과거 연출은 재생되지 않는다. |
| 실행자 개인 연출 | 메모 UI, 개인 시야 연출. 플레이어가 전달된 경우만 실행한다. |
| 지속 상태 적용 | 최초 로딩과 상태 변경 시 bool을 받는다. 열린 서랍이나 배수 완료 표시 등 재적용 가능한 함수에 연결한다. 시작 시 false도 전달된다. |

반복 허용은 재발생 시에도 첫 완료 기록을 유지한다. 지속 상태는 최초 완료 이후 true로 남으므로 촛불의 현재 점등 여부나 청소 중인지 등 되돌릴 수 있는 상태는 담당 NetworkBehaviour에서 별도로 관리한다. 같은 결과를 Host와 전체 연출에 이중 등록하지 않는다.

## 서관 연결표

| 이벤트 순서 | 담당 기능 |
|---|---|
| Maid.Enter → Maid.Note → Maid.Uniform | 숙소 진입, 메모 조사, 유니폼 획득. 복도 문은 유니폼 획득 전 숙소에 처음 진입한 플레이어에게만 잠긴다. 각자 진입 시점부터 Lock Seconds가 지나면 개인 잠금이 풀린다. 팀이 유니폼을 얻으면 모두 해제되며 이후에는 잠기지 않는다. 공유 문의 기존 열림 상태는 유지된다. |
| Laundry.Tub → Laundry.Drain → Laundry.Wash → Maid.Return | 욕조 조사, 머리카락 제거 성공, 세탁 완료, 침대 반납. 실패 시 Drain을 보내지 않는다. |
| Dining.Solved → Dining.Diary | 식기 정답 확정, 하인 일기장 조사 |
| Butler.Ledger → Butler.UpstairsKey → Butler.Appear | 장부, 열쇠, 퇴실. Butler Room Story가 퇴실을 판정하고 AI를 생성한다. |
| Vase.Broken → Butler.KeyStolen | 파손과 청소는 아래 API로 알린다. 탈취 성공은 ButlerRoomStory가 판정한다. |
| Storage.Open → Storage.Loot | 실제 창고 개방 및 귀중품 획득 확정 |
| Butler.Cleaning, Candle.Out | 반복 가능한 보조 연출. 파손 위치나 촛불별 상태는 담당 시스템에서 전달한다. |

## 코드 예시

```csharp
// Fusion NetworkBehaviour의 Host에서 미니게임 성공을 확정한 뒤 호출
var story = KTS.StoryQuestManager.For(Runner);
if (story != null && story.TrySignal("Laundry.Drain", player.gameObject))
    print("배수구 제거 성공 기록");
```

CanSignal(id)는 선행 단계와 완료 여부를 검사한다. 최종 승인 여부는 TrySignal의 반환값으로 확인한다. 게임 조건과 실제 입력 검증은 호출자가 담당한다. 클라이언트에서 직접 호출하면 진행되지 않는다. HostEvent(string, GameObject)와 Presentation(string, PlayerRef)을 구독할 수 있다. 구독은 Despawn 시 해제한다. 중간 접속이나 늦은 구독 시 IsComplete(id)를 조회한다.

## 통합 테스트

1. Host에서 숙소 안으로 진입하고 Tab을 누른다. 왼쪽에 끝나지 않은 세탁 0/6과 메모 목표가 보인다. 오른쪽 배송 의뢰는 기존대로 진행한다.
2. Host의 Test Event ID에 Laundry.Wash를 먼저 입력하고 컴포넌트 메뉴에서 **테스트 이벤트 실행 (Host)**을 선택한다. 거절돼야 한다.
3. 빈손으로 침대를 보고 E를 누르면 메모가 표시되고 1/6이 된다. 빨래 바구니에서 E를 누르면 2/6이 된다. MaidRoomStory.UniformHolder는 소지 플레이어의 NetworkObject다. 사망 또는 퇴장 시 다른 플레이어가 바구니에서 다시 얻을 수 있다. 재실행해도 한 번만 기록된다. 순서대로 Maid.Return까지 진행하면 마지막 식사가 시작된다.
4. 진행 중 Client를 새로 연결해 같은 목표와 지속 상태를 확인한다. 과거 개인 연출이 재생되지 않아야 한다.
5. 테스트 메뉴는 Editor 전용이며 실제 성공 콜백을 실행하므로 테스트 세션에서만 사용한다.

## 1층 욕실
West Wing Story의 Maid Room Story에서 Tub은 1F_Bathroom의 RE_Bathtub_CopperBateau 루트 Transform이다.
Inspection Text는 조사 결과, Drain Seconds와 Wash Seconds는 각각 머리카락 제거와 세탁에 필요한 초 단위 시간이다.
유니폼 소지자가 빈손으로 욕조를 보고 E를 누른다. 조사 연출 후 E를 2초간 눌러 머리카락을 제거한다. 깨끗한 물이 차면 다시 4초간 누른다. Inspect Delay(3초)와 Refill Delay(10.2초)는 LaundryTubFX의 연출 시간에 맞춘다.
도중에 시선을 돌리거나 E를 놓으면 현재 단계의 시간만 초기화된다. 완료 후 UniformWashed로 세탁 여부를 읽을 수 있다.
Laundry.Tub, Laundry.Drain, Laundry.Wash는 Host에서 자동으로 발생한다. 연출 담당자는 해당 이벤트에 연결하고 중복 호출하지 않는다.

## 유니폼 반납
세탁 후 유니폼 소지자가 빈손으로 숙소 침대를 바라보고 E를 누른다. Host가 Maid.Return을 한 번 기록하고 유니폼 소지 상태와 가구 이동 제한을 해제한다.
팀 전체의 끝나지 않은 세탁이 완료되고 Tab에 마지막 식사 0/2가 표시된다. 세탁 후 소지자가 사망하거나 퇴장했다면 빨래 바구니에서 다시 챙겨 반납한다.

## 마지막 식사
MainScene → West Wing Story → Dining Room Story에서 Table과 Drawer는 하인 전실의 TeaTable과 Dresser_Tallboy다. 두 가구는 일기장 발견까지 들거나 밀 수 없다.
Maid.Return 후 소파 쪽에서 식탁을 바라본다. E로 두 자리를 차례로 선택하면 교환된다. 같은 자리를 선택하면 취소되며 8초가 지나도 선택이 풀린다.
소파에서 보아 왼쪽부터 포크, 접시, 나이프 순서가 되면 Host가 Dining.Solved를 기록한다. Clue는 표시 문구만 변경한다. Table Top은 식탁 중심 기준 식기 높이, Spacing은 식기 중심 간격이다.
높은 서랍장에서 E를 누르면 Dining.Diary가 기록되고 집사의 비밀이 시작된다. Diary Text와 Read Seconds로 일기장 본문과 표시 시간을 설정한다. 여러 장인 경우 마우스 우클릭으로 넘긴다.

## 집사의 비밀
MainScene → West Wing Story → Butler Room Story에서 Desk는 1층 집사 숙소의 RollTopLedger 책상, Key Drawer는 1층 욕실의 거울 달린 세면대 루트다.
Ledger Text의 빈 줄은 페이지 구분이고 각 페이지 첫 줄은 제목이다. Read Seconds는 페이지 표시 시간이다.
Dining.Diary 이후 빈손으로 책상에서 E를 누르면 Butler.Ledger가 기록되고 팀에 장부가 열린다. 마우스 우클릭으로 다음 장을 읽는다.

### 문서 보관함

I를 누르면 마우스 포인터가 활성화된다. 팀이 조사한 메이드의 메모, 하인의 일기장, 집사의 비밀 장부를 왼쪽 목록에서 선택한다. 문서 내용은 기존 Inspector 본문을 사용한다. 마우스 우클릭으로 다음 장을 읽고 마지막 장에서는 첫 장으로 돌아간다. 이전 장과 다음 장 버튼도 사용할 수 있다.

I, Esc 또는 닫기 버튼으로 게임에 복귀한다. 처음 조사했을 때의 미리보기와 달리 보관함에서는 시간 제한이 없다. 열람 중 내 이동과 상호작용은 차단되지만 게임은 계속 진행된다. 다른 팀원의 선택과 페이지에는 영향을 주지 않는다.
세면대 서랍에서 E를 누르면 Butler.UpstairsKey가 기록된다. 실제 소지자는 ButlerRoomStory.UpstairsKeyHolder로 확인한다. 사망·퇴장 시 세면대에서 다시 얻을 수 있다. 재획득은 스토리 이벤트를 반복하지 않는다.
Butler.Appear는 별도의 퇴실 이벤트다. 2층 열쇠와 물품창고 열쇠(Butler.KeyStolen)를 구분한다.

## 집사 등장 및 AI 연결
MainScene의 West Wing Story → Butler Room Story에서 설정한다. 열쇠 소지자가 숙소와 욕실의 공통 영역(청록색) 안에 있다가 복도 또는 세탁실 출구(노란색)에 들어가면 Host가 Butler.Appear를 한 번 기록한다. 내부 문 통과나 동료의 퇴실은 제외한다.
Corridor Spawn과 Laundry Spawn은 각 출구의 등장 위치(빨간색)이며 모두 West Wing Story 로컬 좌표다. NavMesh 위의 빈 곳으로 지정한다.
- Butler Ai Prefab을 비워 두면 각 화면에 Appearance Model과 Idle Controller로 대기 모델만 표시한다. 이동, 공격, 충돌은 없다.
- 실제 AI는 Fusion 프리팹 목록에 등록한 루트 NetworkObject와 NetworkTransform이 있는 프리팹을 Butler Ai Prefab에 넣는다. 프리팹의 AI는 Spawned에서 State Authority만 순찰을 시작하고 원격에서는 애니메이션을 동기화한다. 생성 성공 시 임시 모델은 표시되지 않는다.
- 기존 Story Quest Manager → Butler.Appear → onHost(GameObject)는 퇴실한 플레이어를 받는다. 이 이벤트는 AI 생성 전에 호출되므로 여기서 두 번째 생성기를 호출하지 않는다. 생성 후에는 ButlerRoomStory.SpawnedButler를 조회한다. 추가 연출은 onEveryone, 중도 접속 상태 복원은 onState에 연결한다.
- 테스트할 때 새 세션에서 열쇠 없이 퇴실, 획득 후 내부 이동, 동료 먼저 퇴실, 소지자 퇴실, 재진입과 재퇴실을 확인한다. 다른 출구는 새 세션에서 검증한다.

## 침묵의 대가 · 팀원 연동

MainScene → West Wing Story → Butler Room Story에서 설정한다. Butler Ai Prefab에 등록한 NetworkObject가 청소 주체다. 모든 호출은 Host에서 실행한다. 아래 API가 스토리 이벤트를 보내므로 Vase.Broken, Butler.Cleaning, Butler.KeyStolen을 따로 Signal하지 않는다.

### 함정 담당
항아리가 실제로 깨진 순간 제거 전에 월드 좌표를 한 번 전달한다. Host에서 실행되는 UnityEvent<Vector3>가 있다면 ReportVaseBroken을 Dynamic Vector3로 연결해도 된다.

~~~csharp
if (HasStateAuthority)
{
    var manager = KTS.StoryQuestManager.For(Runner);
    if (manager && manager.TryGetComponent(out KTS.ButlerRoomStory quest))
        quest.ReportVaseBroken(transform.position);
}
~~~

### 귀신 담당
집사 프리팹의 순찰 스크립트가 KTS.IButlerVaseListener를 구현하면 다음 메서드로 파손 위치가 전달된다. 이동 중 새 사건을 받으면 최신 위치와 번호를 사용한다. Inspector의 On Vase Broken Host(Vector3)로 받는 경우에는 quest.VaseIncident로 번호를 얻는다. 두 경로 중 하나만 사용한다.

~~~csharp
private KTS.ButlerRoomStory theftQuest;
private int currentIncident;
public void InvestigateVase(KTS.ButlerRoomStory quest, Vector3 position, int incident)
{
    theftQuest = quest;
    currentIncident = incident;
    // 기존 AI의 이동 목적지를 position으로 설정
}
~~~

파편에 도착해 몸을 숙일 때 루트 NetworkObject와 청소 시간을 초 단위로 전달한다. 집사 루트의 로컬 +Z가 정면이다. 아래는 코루틴 예시다.

~~~csharp
int incident = currentIncident;
if (theftQuest.BeginCleaning(GetComponentInParent<Fusion.NetworkObject>(), incident, 6f))
{
    // 이 시점에 청소 모션 시작
    yield return new WaitForSeconds(6f);
    theftQuest.EndCleaning(incident);
}
~~~

추격 전환 등으로 청소가 끊길 때도 EndCleaning을 호출한다. 시간 만료나 파편으로부터 Cleaning Radius(기본 2.5m)를 벗어나면 자동 종료된다. 실제 청소 여부는 IsCleaning을 사용한다. IsComplete("Butler.Cleaning")은 과거 이력이다.

### 플레이 및 검사
- 빈손으로 집사 뒤쪽 좌우 55도, 거리 1.6m 안에서 허리(루트 높이 +1.05m)를 조준한다. E를 새로 눌러 2초 유지한다. 청소 시간은 탈취 시간보다 길게 둔다.
- Host가 동시 시도 중 한 명만 승인한다. 성공 시 StorageKeyHolder가 물품창고 열쇠 소지자다. HasStorageKey(playerObject)로 확인한다. UpstairsKeyHolder와 별개다.
- 창고를 열기 전에 소지자가 사망 또는 이탈하면 집사를 다시 유인해 재획득한다. Butler.KeyStolen은 중복 발생하지 않는다.
- Editor Host에서 임시 집사가 등장한 후 Butler Room Story 컴포넌트 메뉴의 "테스트 - 임시 집사 항아리 파괴 및 청소 15초 (Host)"를 실행한다. 실제 AI 이동과 애니메이션 없이 15초 동안 판정만 재현하며 현 세션의 퀘스트가 진행된다. 앞/뒤, 가림, 입력 해제, 동시 시도, 시간 초과를 확인한다.

## 감춰진 재산
MainScene → West Wing Story → Butler Room Story → Hidden Wealth. Storage Doors는 저택 문 관리자, Storage Leaves는 1F_UtilityStorage의 옆문 Door_1F_10과 복도 양문 Door_1F_22_L, Door_1F_22_R이다.
실제 물품창고 열쇠 소지자가 빈손으로 E를 누르면 해당 문을 열고 열쇠를 사용한다. Storage.Open 이후 두 출입구 모두 팀원이 일반 문처럼 사용할 수 있다. 두 번째 문이 자동으로 열리지는 않는다.
Valuables는 씬의 CarryableItem 배열이다. 팀원 누구든 하나를 실제로 들어 올리면 Storage.Loot가 한 번 발생한다. 밀기, 단순 조준, 픽업 준비, 리듬게임 대기, 완전 파손품은 제외한다.
1F_UtilityStorage의 MediciUrn(중형)과 TravelCases(대형)만 각각 Value 2400, 3600으로 지정했다. 가격은 각 씬 오브젝트의 Carryable Item에서 조정한다. 수익은 기존의 내구도 반영 배송 계산을 따른다.
테스트 시 2층 열쇠만으로 열리지 않는지, 동료가 먼저 열 수 없는지, 소지자가 열고 다른 팀원이 귀중품을 들어도 진행되는지 확인한다. Host 테스트 메뉴에서 Butler.KeyStolen 신호만 실행하면 실제 소지자는 생기지 않으므로 위 청소 테스트에서 직접 획득한다.

## 고정 유인 항아리
MainScene → West Wing Story → Butler Lure Vase는 집사 숙소 복도에 배치한 고정 소품이다. 위치를 옮기면 유인 지점도 따라간다. 파란색 +Z 방향으로 1.2m 떨어진 곳에서 임시 집사가 항아리를 바라보므로 뒤에 플레이어 공간을 남겨 둔다.
집사 등장 후 소형 이삿짐을 들고 좌클릭을 유지해 조준한 뒤 놓는다. 6m 안에서 고정 항아리를 직접 조준하면 투척 궤적을 보정한다. 최초 충돌이 항아리로 예상되면 명중 안내가 표시된다. Host가 실제 접촉을 확인해야 파손된다. 투척 직후 이미 겹친 경우와 벽에 맞은 뒤 항아리 위에 떨어지는 경우도 포함한다. E키, 예측 궤적, 일반 낙하로는 깨지지 않는다. 이 소품에는 별도 파괴 스크립트나 CarryableItem을 붙이지 않는다. 운반용 항아리와 창고 귀중품은 그대로 둔다.
AI가 없으면 Stand In Delay(2초) 뒤 임시 집사가 파편 앞에 나타나 Stand In Cleaning(12초) 동안 탈취를 허용한다. 실제 AI 사용 시에는 BeginCleaning/EndCleaning을 사용한다. AI Arrival Timeout(25초) 내에 청소가 시작되지 않거나 청소 후 열쇠를 얻지 못하면 Vase Retry Delay(5초) 뒤 항아리가 복원된다.
