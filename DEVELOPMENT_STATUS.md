# 수상한 이삿짐 센터 개발 현황

[작업 규칙](AGENTS.md) · [검증과 다음 작업](TODO.md)

기준은 2026-12-09의 `_KTS` 브랜치, 코드 커밋 `4af9917d`다. 아래는 소스·프리팹과 작업 기록을 정리한 인수인계다. 실제 플레이 검증 여부는 TODO를 함께 본다.

## 다른 PC에서 시작하기

1. 원래 PC에서 Unity 씬과 프리팹을 저장한다. GitHub Desktop에서 세 문서와 필요한 변경 파일을 확인하고 같은 브랜치에 커밋한 뒤 Push origin을 실행한다. 문서 커밋의 짧은 해시를 기록한다.
2. 새 PC에 Git과 Git LFS를 설치하고 저장소에 접근할 수 있는 계정으로 로그인한다. GitHub Desktop으로 같은 저장소를 Clone하고 `_KTS`를 선택한다. 이미 복제했다면 로컬 변경을 먼저 확인하고 Fetch 및 Pull한다. 팀이 이후 다른 브랜치로 통합했다면 문서 커밋이 포함된 브랜치를 사용한다.
3. 저장소 루트에서 아래 명령으로 확인한다. FBX 등은 LFS 대상이다. 다운로드 오류가 있으면 Unity로 열기 전에 저장소와 LFS 접근 권한을 확인한다.

```powershell
git status -sb
git log -3 --oneline
git lfs install --local
git lfs pull
git lfs status
```

4. Unity Hub에서 `ProjectSettings/ProjectVersion.txt`에 적힌 **6000.3.20f1**을 설치한다. 이후 버전이 바뀌면 파일을 우선한다. `Assets`, `Packages`, `ProjectSettings`가 함께 있는 루트를 연다. 패키지 복원과 최초 임포트가 끝날 때까지 기다린다. 기존 PC의 Library나 Temp를 가져오지 않는다.
5. Console에 빨간 오류가 있으면 첫 오류부터 확인한다. Fusion과 Voice는 팀의 기존 설정을 사용한다. 누락된 인증 정보는 팀의 안전한 전달 경로로 확인한다. 키를 문서나 채팅에 붙이지 않는다.
6. Codex에서 같은 저장소 루트를 열고 아래 문장으로 시작한다. 대화 기록이 없어도 된다.

> AGENTS.md, DEVELOPMENT_STATUS.md, TODO.md를 순서대로 읽고 현재 브랜치와 최신 변경을 확인해 줘. 팀원 파일은 유지하고, 우선 옵션창 5개 탭의 임포트와 스크롤 검증부터 이어가자.

Git으로 옮겨지는 범위는 커밋하고 푸시한 파일이다. 개인 옵션·키 바인딩, 테스트 프로필과 경험치 저장에 쓰는 PlayerPrefs, 실행 중인 Fusion 세션, 개인 다운로드 폴더의 기획 PDF는 자동 복원되지 않는다. 새 PC에서 XP가 0으로 보이면 먼저 로컬 프로필과 Host 저장 위치를 확인한다.

## 직전 작업 — 게임 설정

`Assets/_KTS/Prefabs/UI/OptionCanvas.prefab`을 Prefab Mode로 열고 루트 GameOptionManager의 **옵션 페이지 미리보기**에서 원하는 페이지를 고른다. Hierarchy에서 Rect Transform을 조절하고 저장한다. 미리보기 활성 상태도 저장되므로 마무리할 때 첫 탭으로 돌아간다.

| 인덱스 | 탭 | OptionPanel 아래 구성 |
| --- | --- | --- |
| 0 | 조작 / 키 설정 | Controls Scroll → Viewport → Content → ControlPanel, KeysPanel |
| 1 | 오디오 | SoundPanel 안에 EffectsPanel 포함 |
| 2 | 음성 채팅 | VoicePanel 안에 TeamVoicePanel 포함 |
| 3 | 그래픽 | DisplayPanel 안에 DetailPanel 포함 |
| 4 | 접근성 / HUD | Accessibility Scroll → Viewport → Content → AccessibilityPanel, HudPanel |

첫 탭과 마지막 탭은 세로 ScrollRect를 사용한다. 제목·탭·하단 버튼은 본문 밖에 둔다. `GameOptionManager.cs`가 열기·확정·저장·종료를, `OptionArchiveView.cs`가 선택 색과 페이지 번호를, `OptionExtensions.cs`와 `GameKeys.cs`가 추가 옵션과 키 변경을, `HudVoiceOptions.cs`가 HUD·색각·팀원 음량을 담당한다. 편집기 도구는 `Editor/OptionPagePreview.cs`다.

이전 오디오·팀원 안내문 수정 중 남은 문자열 때문에 Unity가 프리팹을 읽지 못했다. 두 잔여 문자열을 제거했다. 5개 탭 전환 당시 SharpYaml로 문서 1,588개를 읽고 내부 참조를 검사했다. Unity 재임포트와 플레이는 별도 확인 대상이다. 과거 Unity Connect 403 로그는 프리팹 구문 오류와 분리해서 조사한다.

## 조작과 플레이어

이하 스크립트 이름은 `Assets/_KTS/Script/` 기준이다. 기본 키는 `GameKeys.cs`와 저장값을 대조한다.

- WASD 이동, Shift 달리기, Ctrl 앉기, Space 점프. F5 시점 전환, 3인칭 휠 거리 조절, Alt 자유 시점과 손전등 방향. E 상호작용, F 손전등·배송, G 캐비닛, T 이모트, R 리듬, V 음성, Tab 의뢰, I 문서 보관함, 우클릭 문서 넘기기, Esc 옵션.
- 입력은 GameplayInput → PlayerInputHandler → PlayerMovement·PlayerInteraction을 추적한다. PlayerAnimation, PlayerCharacterSelection, CharacterCabinet, FirstPersonHands, PlayerFlashlight에서 모델·시점 전환을 확인한다. 1인칭은 본인 손 표시와 자기 그림자, 3인칭은 전신을 확인한다.
- PlayerStatus, DeathView, GameOverCanvas는 사망·관전·전원 재시작 투표 관련 코드다. NetworkManager와 NetworkPlayerSpawner에서 게임 모드, 스폰, 세션 종료를 확인한다.

## 운반·배송·경험치

- CarryableItem, CarryContacts, LargeCarryGrip, LargeCarryHandIK, CarryRhythmUI가 핵심이다. 작은 짐은 좌클릭 유지로 궤적을 보고 놓으면 던진다. 중형·대형은 좌클릭으로 밀기 자세를 잡고 W로 민다. 맨손 장난 타격은 체력 피해가 없어야 한다. PackingBox는 소형 물품 포장용이다.
- 대형은 혼자 뒤로 끌 때 트레일러처럼 방향을 맞추고 마찰 피해를 적용한다. 2인은 최초 리듬 성공 후 동시에 들고 공동 이동·회전한다. 유지 리듬 성공 시 Pickup을 반복하지 않는다. 운반 중 점프는 기존 허용 조건과 팔 자세를 보존한다.
- `Prefabs/Box`의 가구 하위 폴더는 Small 15개, Medium 29개, Large 19개다. ItemSpawnPoint와 RoomItemPool에서 위치·후보를, ItemOutline에서 강조를 확인한다. MainScene의 고정 배치와 랜덤 후보를 구분한다. FurniturePrefabBuilder 재실행 전 개별 가구 보정값을 비교한다.
- TruckDelivery는 적재·출발·복귀·수익·보너스를 처리한다. 소·중·대 1/2/3점, 코드 기본값은 10/15/20점에서 3/4/5%다. 씬 오버라이드를 우선한다. DeliveryScoreboard는 배송 결과를 표시한다.
- `Prefabs/Truck.prefab`의 XP는 소·중·대 30/60/120, 팀과 개인 40/60, 개인 내부와 외부 80/20이다. ContributionZone의 Spawn Region, Area, Next를 실제 경로에 맞춰 연결한다. 반복 왕복을 제외한 새 진행도와 공동 운반 분배를 확인한다. 마지막 적재 자체에 가산하지 않는다. DeliveryExperience는 출발 시 기록을 보존하고 성공 시 정산한다. Debug Experience는 로그용이며 기본 꺼짐이다.
- 레벨 담당자는 PlayerStatus의 TotalExperience, SessionExperience, TeamExperience, PersonalExperience와 ExperienceChanged 이벤트를 사용한다. UI 활성화 시 현재 값을 먼저 읽고 구독 해제를 짝지어 처리한다. ExperienceStore는 개발용 로컬 저장이다. PlayerRef를 장기 계정으로 사용하지 않는다.

## 저택 진행과 팀원 연결

OperatorQuest의 팀 배송 의뢰와 StoryQuestManager의 저택 스토리는 별도 흐름이다. 의뢰 목표는 전체·크기별 배송, 성공 횟수, 수익, 특정 물품별 수량을 지원한다. 수락 후 Tab, 완료 보상, 입구 안내를 확인한다. EntranceBarricade는 판자별 E 길게 누르기, DocumentInventory는 획득 문서 다시 읽기와 관련된다.

**공통 이벤트** — StoryQuestManager에서 ID, requires, 진행 순서를 확인한다. 최대 64개이며 완료 상태를 비트로 관리한다. 진행 중 같은 빌드의 이벤트 순서를 임의 변경하지 않는다. TrySignal과 IsComplete로 판정 흐름을 확인한다. onHost는 권한 처리, onEveryone은 전체 연출, onActor는 실행자 연출, onState는 상태 반영용이다. StoryEventTrigger와 StoryQuestHUD도 확인한다. 소음은 ReportNoise, ReportTrapNoise, HostNoise 경로를 추적한다.

### 서관 — MainScene에 저장된 주요 이벤트 ID

| 구간 | 흐름 | 먼저 볼 코드 |
| --- | --- | --- |
| 메이드 | Maid.Enter → Maid.Note → Maid.Uniform → Laundry.Tub → Laundry.Drain → Laundry.Wash → Maid.Return | MaidRoomStory, DocumentInventory |
| 마지막 식사 | Dining.Start → Dining.Solved → Dining.Diary | DiningRoomStory |
| 집사의 비밀 | Butler.Ledger → Butler.UpstairsKey → 구역 이탈 후 Butler.Appear | ButlerRoomStory |
| 침묵의 대가 | 소형 투척으로 Vase.Broken → Butler.Cleaning 중 뒤에서 E 유지 → Butler.KeyStolen | ButlerKeyTheft, 팀원 JMG_GhostButlerPatrol |
| 감춰진 재산 | Storage.Open → Storage.Loot | StorageQuest |

표는 플레이 순서 요약이다. 실제 선행 조건은 씬과 스크립트에서 확인한다. 메이드 숙소 문 잠금은 개인 연출이며 공유 문을 모두에게 강제로 닫지 않는다. 욕조는 MainScene의 1F_Bathroom 배치를 확인한다. 집사는 기존 귀신 및 선임 메이드와 구분하고, 순찰점·추격 구역·항아리 네 곳의 청소 목적지를 확인한다.

### 동관 — EastWingStory와 연동 지점

1. 만찬장 필수 짐 10개의 개별 식별자와 운반 진행에 따른 귀부인 단계 변화.
2. 고개 숙인 하인 — ServantAlert의 소음 경계와 AI 전달.
3. 좁아지는 연결홀 — ArmorHallController의 갑옷 이동과 주방 복귀 단계.
4. 공포의 요리장 — KitchenEncounter, ReportChefSight, ReportKitchenTrap 및 ReportKitchenTrapBy.
5. 천장의 메이드 — CeilingMaidRescue, 5초 구조 기회, E 또는 손전등, 솔로 자력 구조.
6. 욕심쟁이 우후훗 — PantryLoot와 SackMesh, 고가 물품, 저주 포대 운반 감속 및 떨어뜨릴 때 소음.
7. 식자재실에서 만찬장 복귀 — DiningLadyEntrance와 DiningLadyAmbush의 의자·식탁 연출, 귀부인 등장, 탈출 및 완료 판정.

동관 ID는 EastWingStory의 상수와 등록 코드를 함께 확인한다. 씬의 수동 이벤트 목록만으로 누락을 단정하지 않는다. AI·함정 담당이 머지하면 대상 오브젝트 활성 상태, 직렬화 참조, 실제 Host 이벤트 수신을 각각 확인한다.

## 2층 1단계 — 공포이벤트 기획서 v0.3 기준

MainScene → West Wing Story → StoryQuestManager에서 설정한다. SecondFloorQuest.cs와 FloorPatrol.cs는 같은 컴포넌트의 부분 클래스다. 2단계 동관 입구·화장실·여가실과 숙소 락픽은 아래와 같이 배치했다. 이후 구역과 팀원 연출은 미연결이다. v0.1에서 개인 아이템과 단계 enum이 바뀌었으므로 이전 테스트용 Inspector 선택값은 다시 확인한다.

- 기존 첫 배송 의뢰 수락 뒤 오퍼레이터에게 다시 E를 눌러 출입 열쇠를 받는다. 선행 이벤트 ID를 지정하면 해당 1층 이벤트 완료가 추가로 필요하다. 2층 잠금 문에는 실제 MansionDoorInteract 문짝 본을 지정한다. 양문은 한 쪽만 넣고, MainScene 중앙홀은 랜덤 생성기에서 문을 읽으므로 floorGates에 중복 등록하지 않는다.
- 단계 순서는 Inactive → Entry → SearchQuarters → MeetBoy → FollowBoy → West → Portraits → LastPortrait → FindMasterKey → MasterRoom → HallReady다. Entry 문을 연 후 하인 숙소에서 Lockpick을 줍고 Bathroom 개방 후 BoyEncountered()를 거쳐 Lounge를 열 수 있다. 여가실 안에서 락픽 소지자가 도련님을 바라보고 E로 수락하면 Host에서 AcceptBoyRequest()를 호출한다. 강화는 전달·사망 후에도 같은 락픽에 유지된다.
- 개인 아이템 배치는 Lockpick, Toy(기존 선택 의뢰), CarvingTool(선택 나이프), UpperHallKey(서재), HallKey(주인 방)만 지정한다. 다른 열쇠는 진행 보상이다. I → 퀘스트 아이템에서 전달·드롭하며 E로 회수한다. 출입구 종류는 Entry, Bathroom, Lounge, West, UpperHall, InnerRoom, Bedroom, Master, LowerHall이다.
- Required Portraits는 대형을 제외한 목표 수다. Required Notes에는 마지막 쪽지도 포함한다. 둘 다 임시 1이며 0부터 연속 인덱스를 사용한다. Host에서 일반 처리 확정 시 RecordFloorPortrait(index, actor, defaced), 대형은 FinishLargePortrait(actor, defaced)를 호출한다. 적재는 false, 나이프 훼손은 true다. 훼손 대형은 InspectRuinedPortrait(actor), 적재 대형은 오퍼레이터에게 E로 주인의 방 열쇠를 받는다. ReadFloorNote로 전부 기록한 뒤 오퍼레이터에게 말을 걸어 BasementClue를 얻는다. 4쪽 표와 9·12쪽 설명이 달라 후자를 적용했다.
- 중앙홀 첫 개방부터 300~480초 대기하고 마지막 60초·30초 및 출몰·종료 시 세 번, 180초 순찰의 150초 시점에 두 번, ReportPatrolKill 호출 시 한 번의 신호를 보낸다. onBell은 횟수 전달용이며 실제 사운드는 별도다. onPatrolHost는 AI 두 마리 제어, onPatrolView는 상태 연출에 사용한다. 감시 중 UpperHall 잠금과 기존 해제 상태 복귀를 확인한다. 훼손당 단축량은 미정이라 기본 0이다.
- ReportFloorPortraitDamage는 2층 운반 중 실제 충돌 손상 시 호출한다. PristineShipment는 달성 판정 전용이다. 미정 보상은 지급하지 않는다. 씬과 AI가 호출할 수 있는 공통 로직까지 작성했다. Unity 재임포트·Fusion Weaver·플레이 검증은 별도다.

## 2층 2단계 — MainScene 동관 경로

- 첫 배송 의뢰를 받고 다시 E를 누르면 오퍼레이터가 개인 출입 열쇠를 지급한다. 완료 보고가 있으면 먼저 처리한다. 1층 집사 스토리의 UpstairsKeyHolder와 별개다.
- West Wing Story → StoryQuestManager의 floorGates는 기존 MansionDoorInteract.doorRigRoot와 그룹 이름을 사용한다. Door_1F_14는 동관 계단 입구 양문, Door_2F_08은 2F_SouthRestroom, Door_2F_01은 2F_RecreationRoom 양문이다. 최초 개방은 빈손으로 해당 소지자가 E를 누른다. 잠금 해제는 팀 공유다. 다른 계단은 기존 설정을 유지한다.
- 2층 4단계 MainScene 서관은 복도가 개방형이다. Door_2F_13~18 및 Door_2F_06, 07을 West로 등록했다. 강화 락픽 소지자가 문마다 최초 해제하면 팀에 공유된다. 첫 서관 문 개방 후 서재 탐색을 안내한다.
- Mansion_Interior_Props_Root → 2F_ServantQuarters1 → Quest - Basic Lockpick은 카펫 중앙의 고정 위치다. 계단 문 해제 후 임시 금색 큐브가 표시된다. 락픽 하나로 두 문을 연다.
- MainScene에서 waitForBoyEncounter 활성화. West Wing Story > 2F - Boy Encounter 아래 9개 지점을 사용한다. 화장실 첫 조우와 경유지 접근은 Host가 거리와 시야로 확인한다. 8번 도착 후 여가실 문을 열고 9번에서 의뢰를 수락하면 강화 락픽으로 변경되고 West 단계가 시작된다.
- BoyEncounter.cs 기본 연출은 소년 모델과 GhostBoy 컨트롤러를 사용한다. 전투 AI는 비활성 상태로 유지한다. 안내 AI 연결 시 externalBoyMovement를 켜고 onBoyPointHost로 목적지를 받아 Host에서 접근한 플레이어로 TryAdvanceBoy(actor)를 호출한다. AI가 모델도 표시한다면 externalBoyVisual 설정과 onBoyPointView, onBoyHiddenView를 확인한다. 수락 시 onBoyAcceptedHost가 발생한다.
- C# 컴파일, 씬 YAML 파싱, 문짝 5개 FBX 이름 대조, 주변 가구·스폰 지점 거리를 정적으로 검사했다. Unity 플레이 및 멀티플레이는 미확인이다.
- 2층 5단계 MainScene에서 West 단계에 작업실 Quest - Carving Knife(선택)와 서재 Quest - Upper Hall Key를 생성한다. 기존 E 획득 및 I 전달·드롭을 사용하며 중앙홀 문 연결은 6단계를 참조한다.

## 2층 6단계 — 랜덤 중앙홀
- MainScene InteriorMap의 maxExteriorDoors만 1로 재정의한다. CSW_GridMapGenerator.GeneratedWalls와 ReadGeneratedDoors()로 생성 완료 후 문 위치와 연결된 방 번호를 읽는다. DoorWall 치수는 5 × 10 × 1, 개구부는 3.75 × 3.54m 기준이다.
- StoryQuestManager의 Upper Hall Map과 Hall Door Wood를 사용한다. Room Needs Pick 배열은 생성 번호 1~8 순서다. 기본 2·4·6·8번은 강화 락픽이 필요하며 입구 직결 방은 예외다. 같은 방의 여러 문은 동시에 열린다. 세 방향은 각각 서재 열쇠로 해제하고 최초 개방 시 Portraits로 진행한다. 순찰 동안 외부만 차단하고 끝나면 종전 개방 상태로 복원한다. 모든 피어는 같은 버전을 사용한다.

## 2층 7단계 — 중앙홀 일반 초상화
- MainScene에서 Portraits 진입 시 Host가 InteriorMap의 방 1~8에 중형 FramedPortrait를 하나씩 생성한다. CSW_GridMapGenerator.TryGetRoomRect는 GeneratedWalls 로컬 X/Z 경계를 읽는다. 해당 인스턴스만 PortraitRoom 번호와 최대 내구도를 받는다. Hall Portrait Prefab은 중형, Required Portraits는 8로 유지한다.
- E로 운반해 트럭에 내려놓고 적재 검사에 통과하거나, 나이프 소지자가 빈손으로 X를 5초 유지하면 처리된다. X는 고정 키다. 시선 이탈·거리 초과·입력 해제 시 취소한다. 훼손 완료 시 가치와 내구도를 0으로 만들고 Despawn한다. 원본 적재 시 퀘스트만 확정하며 배송 정산은 기존 출발 절차를 따른다. 방별 중복 집계는 FloorPortraits로 차단한다.
- 2층 손상은 onPortraitCollision에 운반자를 전달한다. 실제 귀신 AI 연결은 별도다. 8개 처리 시 LastPortrait 및 부인의 침실 열쇠 지급. 소형과 마지막 대형은 후속 단계다.

## 2층 8단계 — 부인의 침실
- MainScene에서 Door_2F_02와 연결문 Door_2F_11은 Bedroom으로 묶여 있다. 일반 초상화 8점 처리 후 부인의 침실 열쇠 소지자가 한쪽을 열면 팀 잠금이 해제된다. 침실의 Cargo_RE_Portrait_MourningLady만 대형으로 전환하고 양손 그립을 추가했다.
- 빈손 E 조사 시 Host가 1~2명 생존 시 1마리, 3~4명 시 2마리로 확정한다. 2명 이하로 줄면 두 번째 귀신이 사라진다. 1.3초 연출 뒤 다시 E로 운반하고 9단계에서 실제 배송 성공 시점에 원본 처리를 확정한다.
- LadyBedroomEncounter.cs에서 Portrait Ghost AI가 비어 있으면 Ghost01 모델 연출만 유지한다. Fusion 등록 프리팹은 NetworkTransform과 Host AI 제어가 필요하다. IPortraitGhost.BeginPortraitHunt(target,index) 또는 On Portrait AI Host(생성 인스턴스, 대상)를 사용한다. JMG_Ghost01Patrol 사용 시 어댑터가 없으면 등장 지점을 순찰점으로 제공한다. On Portrait Encounter Host(조사자, 수량)는 최초 조사 1회 알림이다.

## 2층 9단계 — 저택 주인의 방 열쇠
- MainScene의 StoryQuestManager에서 Bedroom Cut Seconds는 20초다. 등장 연출 종료 후 나이프 소지자가 빈손으로 X를 연속 유지하면 대형 그림을 훼손한다. 내구도와 가치가 0이 되고 베인 자국을 표시한다. 그림은 조사용으로 남으며 밀기·운반·배송 대상에서 제외된다. E로 조사한 플레이어에게 열쇠를 지급한다.
- 원본은 TruckDelivery.TryDispatch에서 수익과 경험치 확정 뒤 Despawn 전에 CommitBedroomDelivery로 처리한다. FinalLoaded는 배송 성공을 뜻한다. 충돌 손상은 무손상 보상 판정에만 영향을 주며 의도적인 훼손과 구분한다. 오퍼레이터에게 E로 요청한 플레이어가 열쇠를 받는다. 두 경로 모두 MasterRoom으로 전환하며 주인 방 문 배치는 후속 작업이다.
