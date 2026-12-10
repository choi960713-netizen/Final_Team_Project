# AGENTS.md — 수상한 이삿짐 센터 (Haunted Movers)

## 1. 프로젝트와 작업 범위

- 5인 팀, 8주 개발 프로젝트. PC용 1~4인 3D 호러·협동 시뮬레이션 / 블랙 코미디. 현재 1인칭이며 추후 3인칭 병행 가능.
- Unity 6.3 LTS (최근 화면 기준 6000.3.20f1), URP, C#, Photon Fusion 2 Host Mode, Simple KCC, New Input System, Photon Voice, TextMeshPro, Animation Rigging. 정확한 설치 버전은 `ProjectSettings/ProjectVersion.txt`, `Packages/manifest.json`, `Packages/packages-lock.json` 및 설치된 Fusion 소스에서 확인한다.
- 사용자 담당: 플레이어, 이삿짐 운반/내구도, 배송 트럭, 관련 UI 및 설정. 주 작업 경로는 `Assets/_KTS/` (스크립트는 `Assets/_KTS/Script/`). 팀원 에셋과 컨트롤러는 다른 폴더에도 있다.
- 기본 게임 루프: 의뢰 → 건물 진입/탐색 → 이삿짐 운반 및 괴현상 → 트럭 적재 → 배송/수익.
- 사용자와 한국어로 대화하고, 코드 식별자는 영어로 작성한다. 설명은 실제 파일명, Hierarchy 경로, Inspector 항목과 테스트 방법 위주로 구체적으로 제공한다.

## 2. 작업 원칙 (중요)

- **현재 로컬 프로젝트가 최신 원본이다.** 이 문서의 진행 기록은 2026-12-09 대화 기준의 인수인계이며, 실제 파일과 다르면 파일을 확인하고 차이를 보고한다. 이전에 제공된 전체 교체 스크립트를 추측해서 복원하지 않는다.
- 작업 전 `git status --short`, 필요한 `git diff`와 대상 파일/참조를 확인한다. 사용자가 이미 수정한 내용과 팀원의 변경사항을 유지한다. 요청과 관련된 최소 범위만 수정한다.
- 기본적으로 `_KTS` 내부만 편집한다. `_HGD`, `_CSW`, `_JMG` 등 팀원 폴더는 분석용으로 읽을 수 있지만 수정은 사용자와 합의한 뒤 진행한다. 공유 Animator Controller, 모델, Prefab, Scene, ProjectSettings, 패키지 설정 변경도 영향 범위를 설명하고 승인받는다.
- 파일 삭제, 대규모 리팩터링, 패키지 추가/업데이트, 전체 씬/프리팹 재생성, 브랜치 전환, 커밋/푸시/리셋/강제 덮어쓰기는 요청 없이 하지 않는다. `.meta` 및 GUID, SerializeField 이름/타입, 연결된 Inspector 참조를 보존한다. 필드 이름 변경이 불가피하면 마이그레이션을 검토한다.
- Unity YAML(씬, 프리팹, 컨트롤러)은 직접 대량 수정하는 대신 가능한 경우 작은 Editor 도구나 Inspector 설정을 활용한다. Editor 도구는 Editor 폴더에 둔다. 실행 중인 Unity와 동일 프로젝트로 별도 batchmode 인스턴스를 동시에 실행하지 않는다.
- 기존 기능을 제거하는 임시 테스트를 영구 해결로 남기지 않는다. 원인 진단 → 작은 수정 → 테스트 순서로 진행한다. 근거 없이 Inspector 숫자를 반복 조절하거나 기존 로직 전체를 교체하지 않는다.
- `Library/`, `Temp/`, `Obj/`, `Logs/`, 빌드 출력, IDE 생성 파일은 소스 변경 대상으로 삼지 않는다. 비밀 키, 인증 정보, Photon App ID 등을 출력하거나 새로 커밋하지 않는다.

## 3. C# 및 네트워크 규칙

- 기존 `KTS` 네임스페이스와 클래스/API를 유지한다. 기존 코드 스타일에 맞춰 짧은 호출/조건은 불필요하게 줄바꿈하지 않고 기능별 한국어 주석을 사용한다. 일반 디버그 출력은 `Debug.Log()` 대신 `print()`를 선호한다. 매 프레임/틱 로그는 피한다.
- Fusion의 게임플레이 상태(운반자, 리듬 판정, 내구도, 수익, 배송)는 State Authority에서 확정한다. 기존 예측 이동 구조와 `FixedUpdateNetwork()`를 유지하고, 시각적 애니메이션/IK/UI는 `Render()` 또는 적절한 렌더 단계에서 처리한다.
- 입력은 기존 `GameplayInput`, `PlayerButton`, `PlayerInputHandler` 경로를 사용한다. 버튼 enum의 기존 값/순서를 바꾸지 않는다. 짧은 키 입력 누락, 메뉴 입력 차단, 재시뮬레이션 중 중복 처리에 주의한다.
- 네트워크 시간은 Fusion tick/`Runner.DeltaTime`/`TickTimer` 등 현재 프로젝트 API에 맞춘다. 각 클라이언트의 로컬 시간에 의존해 게임플레이 결과를 결정하지 않는다. Host만 랜덤 리듬 시작/결과를 확정한다.
- 기존 `[Networked]` 프로퍼티 변경은 네트워크 프리팹/Weaver 및 Host/Client 동일 빌드 필요성을 고려한다. 객체 Spawn/Despawn, 접속 종료, 캐릭터 변경, 프록시 렌더, Unity null 및 NetworkObject 유효성을 확인한다.
- 물리 충돌이 필요한 이삿짐은 기존 충돌 검사와 상태 권한을 유지한다. IK를 해결하려고 KCC 루트, 카메라, 충돌체 또는 네트워크 위치를 임의로 이동시키지 않는다.

## 4. 주요 코드 및 씬 구성 (실제 경로/필드 확인 필요)

| 파일/컴포넌트 | 담당 |
| --- | --- |
| `GameplayInput.cs`, `PlayerInputHandler.cs` | 이동/시점/버튼 수집, UI 열림 시 입력 차단 |
| `PlayerMovement.cs` | Simple KCC, 점프/앉기/달리기, 공동 이동, 상호작용 호출 |
| `PlayerInteraction.cs` | E키 Raycast, HeldItem, 운반 속도 및 해제 |
| `CarryableItem.cs` | 크기별 운반, 양쪽 잡기, solo/coop, 충돌/낙하/내구도, 리듬, 손 목표 제공 |
| `LargeCarryGrip.cs` | GrabA/GrabB 방향과 거리 판정 |
| `CarryRhythmUI.cs` | 각 로컬 플레이어의 리듬 UI와 결과 표시 |
| `PlayerAnimation.cs` | 네트워크 이동/운반 상태를 Animator로 전달, 하체 레이어 보정, Animator 교체 |
| `LargeCarryHandIK.cs` | 대형 운반 중 해당 Grab의 손 목표를 캐릭터 IK Target에 전달 |
| `LargeCarryAnimatorSetup.cs` | 기존 Carry 상태 내부 Blend Tree 설정용 Editor 도구 (있다면 재실행 전 확인) |
| `TruckDelivery.cs` | 적재 감지, 손상 반영 가격, 팀 수익, F키 배송 및 복귀 연출 |
| `NorthridgeTruckDrive.cs` | 팀원 차량 주행/문/바퀴 코드. 배송 연출과 이중 제어되지 않도록 주의 |
| `NetworkManager.cs`, `NetworkPlayerSpawner.cs` | Host/Client/Single 시작 및 플레이어 스폰 |
| `PlayerHUD.cs`, `InteractionHUD.cs`, `PlayerStatus.cs`, `PlayerFlashlight.cs` | HUD, 상호작용, 체력/손전등 |
| `GameOptionManager.cs`, `CharacterCabinet.cs`, `PlayerCharacterSelection.cs`, `PlayerEmote.cs` | 옵션, 캐릭터 선택, 이모트 |

기존 조작: WASD 이동, 마우스 시점, Space 점프, Shift 달리기, Ctrl 앉기 토글, E 잡기/내려놓기, F 손전등/트럭 단말기 문맥별 상호작용, G 캐릭터 변경, T 이모트, R 리듬 판정. 개발 테스트 F1 Host / F2 Client / F3 Single. 실제 입력 enum/바인딩을 확인한다.

플레이어는 네트워크 루트 `Player01` 아래 `CharacterModels/Player01`, `Player02`, `Player03` 모델과 `CameraRoot`, `HoldPoint`, `Voice` 등을 가진다. 로컬 1인칭 카메라에서는 본인 모델 Renderer를 숨기는 구조이므로 IK는 Scene 창 또는 다른 플레이어 화면에서 확인한다. 실제 활성 모델과 Animator 참조를 확인한다.

UI는 `GameplayUI` 아래 CharacterCanvas, EmoteCanvas, InteractionCanvas, OptionCanvas, TruckCanvas, UICanvas, RhythmCanvas 등을 사용한다. 기존 프리팹 연결과 전용 TMP 폰트(괴이이사체)를 유지한다.

## 5. 구현된 기능 및 유지해야 하는 동작

아래는 사용자 테스트에서 정상이라고 보고했거나 이전 작업에서 구현한 기능이다. 전체 회귀 테스트를 통과했다는 뜻은 아니다.

### 이삿짐 / 배송

- 소형·중형은 기존 1인 운반. 대형은 지정된 양쪽 끝(GrabA/GrabB)에서만 E키로 잡을 수 있으며 옆면이나 같은 끝 중복 잡기는 제한한다.
- 대형 혼자 운반: 잡은 쪽을 들어 올리고 반대쪽은 지면에 끌린다. 기본 속도 배율 0.15. 트레일러처럼 실제 이동에 따라 뒤쪽이 점차 방향을 맞추며, 제자리 시선 회전만으로 물건을 돌리지 않는다. 이 동작은 사용자 확인 완료.
- 대형 혼자 끌기 중 접지된 끝의 이동 거리에 따른 마찰 피해: 기본 1m당 내구도 1, 정지 시 없음, 소수 누적 손상을 내려놓아도 보존하도록 설계. 실제 코드 확인. 2인 운반 중 마찰 피해는 없음.
- 기존 안전 낙하 충격 임계값 8, 중력 20, 벽 충돌 피해 5 등은 Inspector 값이 우선이다. 정상적으로 내려놓을 때 불필요한 내구도 감소가 없어야 한다. 손상된 가격을 배송 수익에 반영한다.
- 2인 운반: 반대쪽 플레이어가 합류하며 공동 이동 속도 기본 0.65, 두 사람의 월드 이동 방향 일치 시 함께 이동. 한 명만 이동하거나 서로 당기면 제한, 반대 방향의 접선 이동은 공동 회전. 움직이려는 사람의 힘주는 상태(Straining)를 이후 IK 효과에 활용하도록 설계되어 있다. 정확한 프로퍼티명은 파일 확인.
- 최초 리듬: 두 사람이 각각 R키를 박자에 맞춰 3회 성공하면 들어 올린다. 준비 1.5초, 박자 0.6초, 판정 ±0.15초가 초기값. 실패/시간 초과 시 둘 다 운반 해제 및 기존 낙하 처리.
- 운반 유지 리듬: 실제 공동 이동/회전 시간 기준 10~20초 랜덤 발생, 정지 시 카운트 정지, 판정 중 이동/점프 제한, 성공 시 기존 위치/높이 유지, 실패 시 떨어뜨림. 사용자 테스트용으로 간격이 짧게 설정돼 있을 수 있으니 확인한다.
- 트럭: 실제 Northridge 모델, CargoZone, DispatchPoint, 기존 배송/UI/수익 사용. 배송 문 닫기 → 출발 → 대기 → 복귀 → 문 열기 연출 구현 이력. 경사로(RampHinge/LoadingRamp)는 사용하지 않기로 했으며 짐을 들고 점프할 수 있도록 변경한 이력이 있다. 대형의 공동 점프는 현재 코드 확인 후 필요하면 별도 작업으로 다룬다. 기존 소형·중형 점프를 임의로 막지 않는다.

### 기타 유지 대상

- 캐릭터 선택, 이모트, 손전등/배터리, 체력 HUD, 옵션(마우스 감도, 오디오, 화면, 마이크), Photon Voice 및 마이크 감도/장치 설정, 배송 팀 수익과 UI. 효과음은 나중에 다른 사운드 작업과 함께 추가한다.

## 6. 현재 작업: 대형 이삿짐 IK 및 운반 자세 (최우선)

### 최근 확인 사항

- `LargeBox`에 `GrabA`, `GrabB`가 있고 각각 `LeftHandTarget`, `RightHandTarget` 자식이 있다. Grab의 로컬 +Z는 물건 바깥을 향한다. 기존 테스트 Grab Distance 0.4, Grab Angle 45. 물건마다 스케일/크기가 다를 수 있다.
- Player01 모델(Animator가 있는 자식)에 Rig Builder, `CarryRig`, `LeftArmIK`, `RightArmIK`, 각 Two Bone IK Constraint와 Target/Hint가 연결됐다. Player02/03은 적용 여부를 확인해야 한다.
- Mixamo 왼팔: `mixamorig:LeftArm` → `mixamorig:LeftForeArm` → `mixamorig:LeftHand`. 오른팔: `mixamorig:RightArm` → `mixamorig:RightForeArm` → `mixamorig:RightHand`. Shoulder나 손가락 Bone을 Root/Tip으로 대체하지 않는다.
- `CarryRig` Weight는 기본 0, 대형 운반 중 1, 개별 Constraint Weight 1. Target Position Weight 1, Target Rotation Weight 0(손목 회전 보정 전), Hint Weight 1, Maintain Target Offset None. Animator Always Animate, applyRootMotion false가 기존 설정이다.
- `LargeCarryHandIK`는 네트워크 루트의 PlayerInteraction을 참조하며, 물건 쪽 HandTarget과 캐릭터 쪽 IKTarget은 서로 다른 Transform이다. 각자 올바른 잡기 끝을 참조해야 한다.
- 최근 Animator 화면에서 대형 혼자 운반 중 `IsCarrying=true`, `IsGrounded=true`, `CarryMode=0`, `MoveSpeed≈0`, Base Layer `Carry` 재생 표시를 확인했다. 기존 Carry 모션이 사용되는 것으로 판단. 현재는 손 접촉 위치/손목/몸 방향 보정이 남아 있다.
- **사용자 요구: 혼자 대형을 운반할 때에도 기존 CarryIdle/CarryWalk 느낌을 유지한다.** 일반 Idle에서 팔만 고정하는 테스트 방식은 최종안이 아니다. `PlayerMovement`의 `isCarrying` 조건에서 대형을 제외하지 않는다. 현재 CarryMode 0=기존 소형·중형 및 대형 solo, 2=대형 coop으로 사용하기로 했다. 모드 1은 전용 solo 클립 확보 전까지 사용하지 않는다. 실제 구현과 Animator의 Motion을 확인한다.
- 기존 Animator Base Layer는 Locomotion, Pickup, Carry, Jump, Fall, Crouch 등. CarryLowerBody 레이어는 Carry 상태에서 좌우/후진일 때 하체를 보정하고 Emote 레이어는 이모트용이다. 기존 상태와 전환을 보존한다. 공유 컨트롤러 경로는 최근 화면 기준 `Assets/_HGD/Animation/PlayerAni/Player01Animator.controller`.

### 실패했던 접근 / 피할 작업

- 팔이 거의 직선으로 펴지고 상체가 뒤로 젖혀진 상태에서 ElbowHint만 옮겨도 해결되지 않았다. 목표가 팔 길이 한계에 있으면 Hint만으로 굽힐 수 없다.
- IK Weight 0과 1 비교, IKTarget을 몸 쪽으로 수동 이동하는 테스트에서 팔꿈치가 굽혀질 수 있음을 확인했다. 단, 손을 실제 물건에서 떼는 것은 해결책이 아니다.
- `Solo Grip Pull In=0.08`로 물건을 플레이어 쪽으로 당겼을 때 캐릭터가 저절로 뒤로 이동하는 문제가 보고되었다. KCC 충돌이 원인일 가능성이 있으나 미확정. 현재는 0으로 유지한다. `Solo Min Grip Distance`는 기존 값(테스트 0.22)을 함부로 바꾸지 않는다.
- 캐릭터 모델의 local Z를 0.1 이동하는 테스트도 팔 문제를 충분히 해결하지 못했다. 기본 localPosition으로 복원하고, 임의 모델 오프셋을 영구적으로 두지 않는다. 스크린샷상 모델 스케일 1.8 및 Rig 스케일 약 0.5556은 실제 월드 변환을 확인할 이유가 된다. 무조건 Reset하지 않는다.
- 대형만 일반 Idle/Walk로 바꾸면 팔만 고정된 느낌이 되어 사용자가 원하지 않았다. 기존 Carry 모션 유지.

### 다음 작업 순서 및 완료 기준

1. **원인 진단부터**: 현재 `CarryableItem`, `LargeCarryGrip`, `LargeCarryHandIK`, `PlayerMovement`, `PlayerAnimation`, 활성 Animator/Rig 및 프리팹 참조를 확인한다. 양쪽 손별 실제 물건 HandTarget ↔ 캐릭터 IKTarget ↔ 손 Bone의 월드 위치 오차, UpperArm–ForeArm–Hand 길이 합과 목표까지 거리, 실제 Rig Weight/Constraint 설정, 타깃 갱신 순서, 모델 스케일 및 좌우 매핑을 비교한다. 필요하면 opt-in Gizmos/디버그 도구를 추가하고 매 프레임 로그는 피한다. 프로젝트에 없는 자료는 필요한 Inspector 화면/값을 구체적으로 안내한다.
2. **손 위치**: 목표가 물건 표면에 있고 양손이 자연스럽게 닿도록 조정. 물건의 로컬 좌표를 유지하고 월드 위치로 올바르게 변환한다. 팔이 완전히 펴지지 않도록 도달 범위를 평가한다. 물리적 위치를 바꿔야 하는 경우 진단 결과와 KCC/물건 충돌 및 멀티플레이 영향부터 설명한다. 사용자와 합의 전 운반 물리는 변경하지 않는다.
3. **손목 회전**: 캐릭터별 손 Bone 축/그립 자세에 맞춰 Rotation Offset과 Target Rotation Weight 조절. 손바닥과 물건 표면이 일치하고 손목이 꺾이지 않아야 한다. 손가락 포즈는 별도 필요시 작업.
4. **몸 방향**: 카메라/입력 시점과 시각 모델 방향을 분리해 대형 운반 중 모델이 해당 Grab/물건을 향하도록 보정. 트레일러 방식 물건 회전과 충돌체/KCC 예측 이동 유지. 애니메이션 MoveX/MoveY가 모델 방향과 일치하는지, 캐릭터 교체와 해제 시 원상 복귀하는지 확인한다. 시각 모델 회전과 IK 평가 순서도 검증한다.
5. **팔 부들부들 떨림**: 두 사람 중 이동하려는데 상대가 멈춘 경우 해당 플레이어만 힘주는 시각 효과 적용. 기존 네트워크 Straining 상태 재사용. 손 위치 Target은 흔들지 말고 팔꿈치 Hint, 필요 시 상체 자세에 작은 가산 효과를 적용한다. 초기 제안 12Hz, 월드 거리 0.025, 상체 약 2도는 조절용 시작값이지 확정값이 아니다. 정지/동기화 정상화/낙하/해제 시 효과를 부드럽게 원복한다. 리듬 대기 중과 공동 회전 중 잘못 발동하지 않도록 한다.
6. Player01에서 성공한 후 Player02/03에도 각자 Bone/Avatar/스케일에 맞게 설정. 공유 컨트롤러의 파라미터 지원 여부와 `SetCharacterAnimator` 연결 확인. 모든 캐릭터에 같은 숫자를 무조건 복사하지 않는다.
7. 효과음/먼지 연출은 후속 작업. **지금 효과음은 추가하지 않는다.**

## 7. 테스트 및 작업 보고

- 우선 Unity Console의 컴파일 오류를 확인한다. 실제 에디터/빌드 로그 접근이 가능할 때만 읽고, Fusion Weaver 오류도 함께 확인한다. Unity 실행/컴파일을 실제로 하지 않았으면 통과했다고 말하지 않는다.
- Single(F3): 일반 이동/점프/앉기 → 소형/중형 기존 운반 → 대형 양쪽 Grab, 옆면 거부 → solo 정지/곡선/회전/내구도/놓기 → IK 위치/해제/캐릭터 변경 확인.
- Host(F1)+Client(F2), 동일 버전: 반대편 합류, 리듬 최초 성공/실패, 방향 일치/불일치, 한 명만 이동, 공동 회전, 반복 리듬, 접속 종료, 물건 낙하 및 재획득, 다른 화면에서 손 접촉과 떨림 상태 확인. 필요 시 4인까지 회귀 테스트.
- 트럭 적재/배송 수익, 기존 HUD, 옵션/손전등/이모트, 메뉴 입력 차단도 관련 변경 후 회귀 검증한다.
- 완료 보고는 한국어로: 실제 수정 파일 목록, 핵심 변경/이유, Inspector 작업(있는 경우 정확한 경로/값), 실행한 검증 및 결과, 실행하지 못한 검증/남은 위험. 변경 사항은 `git diff`로 점검한다.

