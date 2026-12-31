# AGENTS.md — 수상한 이삿짐 센터 (Haunted Movers)

먼저 [개발 현황](DEVELOPMENT_STATUS.md)과 [검증 목록](TODO.md)을 함께 읽는다.

## 1. 프로젝트와 작업 범위

- 5인 팀, 8주 개발 프로젝트. PC용 1~4인 3D 호러·협동 시뮬레이션 / 블랙 코미디. F5로 1인칭과 3인칭 전환.
- Unity 6.3 LTS (최근 화면 기준 6000.3.20f1), URP, C#, Photon Fusion 2 Host Mode, Simple KCC, New Input System, Photon Voice, TextMeshPro, Animation Rigging. 정확한 설치 버전은 `ProjectSettings/ProjectVersion.txt`, `Packages/manifest.json`, `Packages/packages-lock.json` 및 설치된 Fusion 소스에서 확인한다.
- 사용자 담당: 플레이어, 이삿짐 운반/내구도, 배송 트럭, 관련 UI 및 설정. 주 작업 경로는 `Assets/_KTS/` (스크립트는 `Assets/_KTS/Script/`). 팀원 에셋과 컨트롤러는 다른 폴더에도 있다.
- 기본 게임 루프: 의뢰 → 건물 진입/탐색 → 이삿짐 운반 및 괴현상 → 트럭 적재 → 배송/수익.
- 사용자와 한국어로 대화하고, 코드 식별자는 영어로 작성한다. 설명은 실제 파일명, Hierarchy 경로, Inspector 항목과 테스트 방법 위주로 구체적으로 제공한다.

## 2. 작업 원칙 (중요)

- **현재 로컬 프로젝트가 최신 원본이다.** 이 문서의 진행 기록은 2026-12-09 대화 기준의 인수인계이며, 실제 파일과 다르면 파일을 확인하고 차이를 보고한다. 이전에 제공된 전체 교체 스크립트를 추측해서 복원하지 않는다.
- 작업 전 `git status --short`, 필요한 `git diff`와 대상 파일/참조를 확인한다. 사용자가 이미 수정한 내용과 팀원의 변경사항을 유지한다. 요청과 관련된 최소 범위만 수정한다.
- 기본적으로 `_KTS` 내부만 편집한다. `_HGD`, `_MJS`, `_CSW`, `_JMG` 등 팀원 폴더는 분석용으로 읽을 수 있지만 수정은 사용자와 합의한 뒤 진행한다. 공유 Animator Controller, 모델, Prefab, Scene, ProjectSettings, 패키지 설정 변경도 영향 범위를 설명하고 승인받는다.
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

## 4. 인수인계와 작업 시작

- 저장소 루트에서 이 파일 → [개발 현황](DEVELOPMENT_STATUS.md) → [다음 작업](TODO.md) 순으로 읽는다. 사용자 최신 요청을 먼저 처리한다. 체크리스트는 검증 후보이며 전부 수정하라는 지시가 아니다.
- 새 PC에서는 아래 문서의 Git LFS 및 Unity 준비 절차를 따른다. 로컬 절대 경로, 대화 기록, 개인 PC의 PDF나 스크린샷을 전제로 작업하지 않는다. 기획 원문이 꼭 필요할 때만 다시 요청한다.
- 인수인계 기준은 `_KTS` 브랜치의 `4af9917d`(옵션)이다. 이 커밋으로 되돌리지 않는다. 현재 브랜치와 HEAD, 작업 트리, 씬의 프리팹 오버라이드를 먼저 확인한다. 머지 후 사라진 연결은 기존 GUID와 씬 인스턴스를 대조하고 팀원 기능을 보존한다.
- 통합 씬은 `Assets/MainScene.unity`, 개인 테스트 씬은 `Assets/_KTS/Scenes/_KTS.unity`다. 이하 담당 경로는 `Assets/_KTS/` 기준이다. 런타임 코드는 `Script/`, 제작 도구는 `Editor/`, 공유 UI는 `Prefabs/UI/`에서 찾는다.
- 기능 변경 시 확인한 사실은 개발 현황에, 확인하지 못한 조건과 재현 절차는 TODO에 남긴다. 설정 기본값과 실제 씬 값을 구분한다.

## 5. 유지할 동작과 주의점

- `Prefabs/Player01.prefab`은 네트워크 플레이어 루트다. `CharacterModels`의 Player01~04는 교체되는 모델이다. 선택된 모델의 Animator, 자체 본 및 Rig 참조를 확인하고 경험치·체력·음성은 루트에 유지한다.
- 대형 가구의 접근 방향은 `LargeCarryGrip`과 실제 충돌체로 확인한다. 과거의 양 끝에서만 접근 허용, 옆면 거부를 복원하지 않는다. 혼자 뒤로 끌기, 2인 합류 표시, 공동 회전, 최초 및 반복 리듬을 함께 점검한다.
- CarryIdle·CarryWalk·CarryLowerBody와 Snatch Pickup을 유지한다. 손 접촉 문제는 대상의 월드 좌표, 어깨~손목 가동거리, 손바닥 축, 상체 보정 순서, 모델별 스케일을 먼저 확인한다. ElbowHint만 바꾸거나 모델 Z를 0.1 이동하는 실험은 충분하지 않았다. 가구를 몸 쪽으로 당기면 KCC가 플레이어를 밀어낼 수 있다.
- 옵션창은 `Prefabs/UI/OptionCanvas.prefab`의 편집 가능한 5개 탭이다. 런타임에 레이아웃을 재생성하지 않는다. 탭 변경 시 `optionPages`, `sections`, 버튼의 `ShowPage(int)`, 미리보기, 페이지 번호를 함께 검증한다. TMP 한글 문구는 여러 줄로 직렬화될 수 있다.
- 스토리의 Host 판정과 개인 연출을 구분한다. 팀원 AI·함정 연동 시 기존 이벤트 ID와 Inspector 콜백을 확인하고 중복 생성이나 중복 보상을 피한다. 이전에 특정 팀원 파일의 한 함수에 받은 허용을 다른 변경에 확대하지 않는다.
- 레벨업·스탯·해금은 별도 담당 범위다. 추가 요청 없이 보상 체계를 확장하지 않는다.

## 6. 검증과 보고

- Unity Console과 Fusion Weaver 오류를 먼저 확인한다. 변경 범위에 따라 [테스트 목록](TODO.md)을 고른다. 개발 단축키는 F3 싱글, F1 Host, F2 Client다. Host와 Client는 같은 코드와 프리팹으로 실행한다.
- 정적 검사, C# 컴파일, Unity 임포트, 실제 플레이를 구분한다. 실행하지 않은 검증은 미확인으로 적는다. 작업 후 `git status --short`, `git diff --check`와 실제 변경 내용을 검토하고 새 파일 누락도 확인한다.
- 한국어로 수정 파일, 이유와 동작, Inspector 경로와 필요한 값, 실행한 검증 및 남은 위험을 보고한다.
