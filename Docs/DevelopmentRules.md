# Past, Future — 개발 규칙

- 대상: 이 저장소에서 작업하는 사람과 AI 도구(Claude Code, Codex 등)
- 기준 문서: [Handover.md](Handover.md) (인수인계 v0.3 원본, 수정 금지)
- 1절은 Handover 5절 원문 그대로이다. 2절 이후는 M0(2026-11-25)에서 사용자 승인으로 정한 프로젝트 규칙이며, 근거 ADR을 함께 적는다.

## 1. AI 개발 지침 (Handover 5절 원문)

1. 모든 설명/오류 분석/작업 보고는 한국어, 코드/클래스/변수/함수/파일 및 기술 용어 원문 영어. 모르면 추정하지 말고 미확인으로 보고. GDD/Architecture/ADR을 먼저 읽고 실제 코드 및 git 상태 확인.
2. 요청 범위만 수정. 발견한 관계없는 버그·리팩터링·최적화는 제안과 영향만 보고, 사용자 승인 전 수정하지 않는다. 기존 코드 및 사용자의 미커밋 변경을 임의로 삭제/덮어쓰기 금지. 기존 로직 대체 시 diff/사유와 추적 가능한 변경 이력 남기기. 불필요한 주석 코드 누적은 지양하되 기존 로직 보존/주석 요구가 명시되면 따른다.
3. 공개 API, 저장 Schema/ID, 콘텐츠·확정 규칙 변경은 영향·호환성·테스트 계획 설명 후 승인. Domain no UnityEngine, Single Writer, WorldChangeSet, Knowledge scope, Scene/Entity 분리, 실제 타임루프/엔딩/저장 계약 유지.
4. 수정 전 baseline 테스트 확인, 수정 후 관련 테스트 및 회귀 추가. 테스트 실패 숨기기/조건 완화/Skip 남용/무관 실패 자동 수정 금지. 미실행은 미실행, 실제 통과 로그 없으면 성공 주장 금지.
5. 명시 요청 없는 force reset/force push/대규모 삭제/자동 커밋·푸시 금지. 실제 수정 파일/이유/테스트 실행 명령·결과/남은 문제 보고. ADR/미결정/인수인계 갱신. 사용자 승인 범위를 넘어서는 변경 전에 정지.

## 2. 문서 운영

- `Docs/Handover.md`는 인수인계 원본(`PastFuture_Final_Handover_v0.3_2026-11-24.md`, sha256 `0f3c9437…af9a`)의 사본이다. 내용을 고치지 않는다. 진행 상황과 새 결정은 아래 문서에 기록한다.
  - 진행 상황, 실제 실행 근거, 미결정: [ProjectStatus.md](ProjectStatus.md)
  - 새 결정: [ADR/](ADR/README.md) (ADR-563부터. 001~562는 Handover 부록 B)
- ADR 상태: Proposed / Accepted / PendingValidation / Validated / Superseded / Rejected. 기존 번호 재사용 금지. 원문이 없는 ADR-142~357에 제목이나 내용을 지어내지 않는다.
- 스토리·콘텐츠 ID와 확정 규칙은 GDD(Handover 부록 A)를, 기술 정책은 Handover 본문을 우선한다. 충돌하면 임의로 바꾸지 말고 ProjectStatus.md의 미결정 목록에 적는다.

## 3. 어셈블리와 계층 (ADR-479, ADR-480, ADR-563, ADR-568)

| Assembly | 경로 | 허용 참조 | 엔진 참조 |
|---|---|---|---|
| `PastFuture.Domain` | `Assets/PastFuture/Scripts/Domain/` | 없음 | 금지 |
| `PastFuture.Application` | `Assets/PastFuture/Scripts/Application/` | Domain | 금지 |
| `PastFuture.Infrastructure` | `Assets/PastFuture/Scripts/Infrastructure/` | Application, Domain | 허용 |
| `PastFuture.UnityAdapters` | `Assets/PastFuture/Scripts/UnityAdapters/` | Application, Domain | 허용 |
| `PastFuture.Presentation` | `Assets/PastFuture/Scripts/Presentation/` | Application, Domain, UnityAdapters | 허용 |
| `PastFuture.Bootstrap` | `Assets/PastFuture/Scripts/Bootstrap/` | 위 런타임 계층 전부 | 허용 |
| `PastFuture.Editor` | `Assets/Editor/` | 런타임 계층 (Editor 전용) | 허용 |
| `PastFuture.Tests.EditMode` | `Assets/Tests/EditMode/` | 런타임 계층 + NUnit/TestRunner (Editor 전용) | 허용 |
| `PastFuture.Tests.PlayMode` | `Assets/Tests/PlayMode/` | 런타임 계층 + NUnit/`UnityEngine.TestRunner` (Editor 전용 아님, `UNITY_INCLUDE_TESTS`) | 허용 |

- 금지: 아래 계층→위 계층 참조, Infrastructure↔UnityAdapters 상호 참조, UnityAdapters→Presentation 참조. 연결은 Bootstrap에서 한다.
- 모든 런타임 asmdef는 `autoReferenced: false`, 이름 참조(`useGUIDs` 미사용). Inspector에서 참조를 추가하면 GUID 형식으로 저장될 수 있으니 이름 형식으로 고친다.
- Unity 패키지 참조(Input System, AI Navigation, TextMeshPro, URP 등)는 실제로 쓰는 코드가 생길 때 추가한다.
- Json.NET(`com.unity.nuget.newtonsoft-json`)은 Infrastructure만 쓴다(`precompiledReferences: ["Newtonsoft.Json.dll"]`, ADR-588). Domain·Application은 `overrideReferences: true`로 precompiled 라이브러리를 받지 않는다. `ThirdPartyJson_IsUsedOnlyByInfrastructure`가 확인한다.
- 새 `PastFuture.*` asmdef를 추가하거나 참조를 바꾸면 `Assets/Tests/EditMode/Architecture/AssemblyBoundaryTests.cs`의 `AllowedProjectReferences`도 같은 변경에서 갱신한다. 이 표를 넓히는 것은 아키텍처 변경이므로 사용자 승인이 필요하다.
- 모든 게임 코드는 asmdef 안에 둔다. `Assets/` 바로 아래의 asmdef 없는 스크립트(Assembly-CSharp)를 만들지 않는다.

## 4. 이름 충돌 (ADR-564)

`PastFuture.*` 네임스페이스 안에서는 bare `Application`이 `PastFuture.Application` 네임스페이스로, bare `Editor`가 `PastFuture.Editor` 네임스페이스로 해석된다. Unity 타입은 항상 전체 이름으로 쓴다.

```csharp
var path = UnityEngine.Application.persistentDataPath;   // O
public sealed class FooInspector : UnityEditor.Editor { } // O
var path = Application.persistentDataPath;                // X (컴파일 오류)
```

## 5. 테스트

- 상태 표기: Passed / Failed / Skipped / Blocked / NotRun. 실행 로그가 없으면 NotRun이다.
- Handover에 대응하는 Test ID가 있는 테스트는 이름을 그 ID로 시작한다 (예: `UNITY_T001_...`). 원문에 의미가 없는 Test ID에 새 의미를 배정하지 않는다.
- 대응하는 Test ID가 없는 테스트는 접두사 없이 `대상_조건_기대결과` 형식으로 짓고, ProjectStatus.md 테스트 기록에 "Handover ID 없음"으로 적는다. 임시 ID를 만들지 않는다 (ADR-569).
- EditMode 실행 (Unity Editor가 같은 프로젝트를 열고 있으면 실패하므로 먼저 닫는다):

```bash
"/Applications/Unity/Hub/Editor/6000.3.29f1/Unity.app/Contents/MacOS/Unity" -batchmode -nographics -projectPath /Users/yujin/Projects/PastFuture -runTests -testPlatform EditMode -testResults TestResults/editmode.xml -logFile TestResults/editmode.log
```

- 결과는 `TestResults/`에 남고 Git에서 제외된다. 보고할 때는 XML의 total/passed/failed와 exit code를 함께 적는다.
- PlayMode 실행 (EditMode와 같이 Editor를 먼저 닫는다. 렌더링 검증이 들어갈 수 있으므로 `-nographics`를 쓰지 않는다, Handover 16-18, ADR-565):

```bash
"/Applications/Unity/Hub/Editor/6000.3.29f1/Unity.app/Contents/MacOS/Unity" -batchmode -projectPath /Users/yujin/Projects/PastFuture -runTests -testPlatform PlayMode -testResults TestResults/playmode.xml -logFile TestResults/playmode.log
```

- 입력 연결은 Input System의 `InputTestFixture`(가상 장치)로 테스트한다. `Packages/manifest.json`의 `testables`에 `com.unity.inputsystem`이 있어서, PlayMode 실행에 Input System 패키지 자체 테스트 4개(그중 2개는 패키지의 Ignore)가 함께 나온다. 결과를 보고할 때는 이 테스트를 구분한다 (ADR-572).
- PlayMode 테스트에서 `DontDestroyOnLoad`로 남는 객체(예: `GameBootstrapper`)는 `[UnityTearDown]`에서 파괴한다. 다음 테스트로 상태가 넘어가지 않게 한다.
- PlayMode 검사는 Player용으로도 컴파일되어야 한다. Editor 전용 기능이나 빌드 목록에 없는 장면만 쓰는 검사는 검사 전체를 `#if UNITY_EDITOR`로 감싼다 (ADR-636).
- 테스트가 internal 멤버를 봐야 하면 읽기 전용 접근자만 추가하고 `InternalsVisibleTo`로 연다. 테스트를 위해 동작을 바꾸지 않는다.
- 순수 .NET headless 실행 (Unity Editor가 열려 있어도 된다. SDK는 `Tools/Headless/global.json`이 10.0.x로 고정, ADR-570):

```bash
dotnet test /Users/yujin/Projects/PastFuture/Tools/Headless/PastFuture.Tests.Headless/PastFuture.Tests.Headless.csproj
```

- headless 프로젝트는 Domain/Application의 Unity 소스를 그대로 컴파일한다. 소스를 복사하지 않는다. 엔진 무관 asmdef를 새로 만들면 대응하는 `Tools/Headless/*.Headless.csproj`도 같은 변경에서 추가한다.
- `PastFuture.Infrastructure.Headless`는 Infrastructure의 `Persistence/**`만 컴파일한다(NuGet Newtonsoft.Json 13.0.2 = 패키지 3.2.1의 Json.NET, ADR-588). 그 폴더의 코드는 엔진을 참조하지 않는다.
- NUnit의 `Assume` 실패(Inconclusive)는 `dotnet test` 합계에 들어가지 않고 `건너뜀`/`Skipped` 줄로만 나온다. .NET으로 돌릴 때는 그 줄도 확인한다.
- M3 `NpcRoutineTests`는 EditMode의 같은 소스를 headless 프로젝트에서 링크해 실행한다(ADR-593). Unity NUnit 3와 headless NUnit 4 모두에서 컴파일되어야 한다.

## 6. Git

- 커밋과 push는 사용자가 요청할 때만 한다. 브랜치는 `main`; 짧은 `feat/`, `fix/`, `test/`, `content/`, `refactor/`, `experiment/`, `release/` 브랜치는 후보 (Handover 16-18).
- 한 커밋에 하나의 논리 변경. 메시지는 `type(scope): summary` 형식, 본문에 근거 ADR과 실제 실행한 검증을 적는다.
- `.meta` 파일은 항상 원본 파일과 함께 커밋한다. Unity가 만든 `.meta`를 손으로 만들거나 GUID를 바꾸지 않는다.
- 대형 바이너리는 `.gitattributes`의 LFS 규칙을 따른다. 이미지(`.png`, `.jpg` 포함)도 LFS 대상이다 (ADR-566).
- 제외 대상은 `.gitignore`에 정의되어 있다: `Library/`, `Temp/`, `Logs/`, `UserSettings/`, 빌드 출력, `TestResults/`, 실제 저장 데이터, 비밀 정보.

## 7. Manual DI와 Scope (ADR-569, Handover 16-1·16-17)

- 진입점: `Assets/PastFuture/Scenes/Bootstrap.unity`(Build 0번)의 `GameBootstrapper`가 `CompositionRoot`를 한 번 만들고, 파괴될 때 해제한다.
- 생성자 주입만 쓴다. Service Locator, DI 컨테이너, static singleton, 전역 가변 static을 쓰지 않는다. 예외는 `GameBootstrapper`의 감지용 static 하나이며 `SubsystemRegistration`에서 초기화한다.
- 수명이 있는 서비스는 `CompositionRoot`만 생성하고 연결한다. 생성 순서는 16-17의 Bootstrap Scene → App registry/save/profile → menu → Session → Loop → Scene → bindings → simulation을 따른다.
- MonoBehaviour는 의존성을 명시적 `Initialize(...)`로 받는다. `FindObjectOfType`, 싱글톤 `Instance` 같은 조회로 얻지 않는다. WorldState를 직접 쓰지 않는다 (ADR-484).
- 해제가 필요한 객체는 소유 `LifetimeScope`에 `Register`한다. 비동기 작업은 그 scope의 `Cancellation`을 받는다. scope를 해제하면 token 취소 → 자식 scope(최신 것부터) → 등록 항목(역순) 순서로 정리된다.
- `LifetimeScope`는 thread-safe가 아니다. main thread에서만 생성, 등록, 해제한다.
- Build 씬 목록은 `Assets/Editor/Build/BuildSceneList.cs`의 `ScenePaths`를 고친 뒤 batchmode로 적용한다 (Editor를 닫고 실행. Editor가 열려 있으면 메뉴 PastFuture/Build/Apply Build Scene List). `EditorBuildSettings.asset`을 손으로 고치지 않는다.

```bash
"/Applications/Unity/Hub/Editor/6000.3.29f1/Unity.app/Contents/MacOS/Unity" -batchmode -nographics -projectPath /Users/yujin/Projects/PastFuture -executeMethod PastFuture.Editor.Build.BuildSceneList.Apply -quit -logFile TestResults/buildscenes.log
```

## 7.1 M1 테스트 방 (ADR-572)

- `Assets/PastFuture/Scenes/Test/M1_TestRoom.unity`는 생성기가 만든다. 배치를 바꿀 때는 `Assets/Editor/Dev/M1TestSceneBuilder.cs`를 고치고 다시 생성한다. PlayMode 테스트의 좌표 가정도 함께 고친다.

```bash
"/Applications/Unity/Hub/Editor/6000.3.29f1/Unity.app/Contents/MacOS/Unity" -batchmode -nographics -quit -projectPath /Users/yujin/Projects/PastFuture -executeMethod PastFuture.Editor.Dev.M1TestSceneBuilder.Build -logFile TestResults/m1scene.log
```

- 같은 rig 안의 컴포넌트와 설정 에셋(입력 액션 등)은 serialized 필드로 연결할 수 있다. 수명 있는 서비스는 7절에 따라 `Initialize(...)`로 받는다.
- 이동·카메라는 실제 시간(`Time.deltaTime`) 기준이다. 게임 시계(20배)를 곱하지 않는다.

## 7.2 Entity binding (ADR-573)

- 월드 개체를 나타내는 GameObject에는 `EntityView`를 붙이고 `entityId`를 지정한다. 한 Entity에는 표현이 하나만 바인딩되고, 중복은 거부된다(UNITY_T024).
- 바인딩은 `SceneEntityBinder`가 씬을 로드할 때 한다. `EntityView`가 스스로 등록부를 찾지 않는다.
- 표현 쪽 콜백(물리·상호작용)은 `EntityBinding` token을 함께 전달하고, 받는 쪽은 `IsCurrent`로 확인한다. 이전 token은 무시한다(UNITY_T023).
- `EntityView`가 파괴되는 것은 바인딩 해제일 뿐 Entity의 사망이나 삭제가 아니다.
- 테스트 씬의 Entity ID는 TestFixture 범위(900,000~999,999)를 쓴다. 범위 전체는 7.7절(ADR-577).
- 입력 액션 에셋은 rig마다 `Instantiate`한 복사본을 쓴다. 공유 에셋을 직접 켜지 않는다.

## 7.3 물건 줍기·놓기 (ADR-574)

- 물건 배치(`InWorld`/`HeldBy`)는 `ItemInteractionService`를 통해서만 바꾼다. 줍기·놓기는 Player Command이고 다음 Tick에서 처리된다(7.9절). MonoBehaviour는 `Refresh`로 최종 결과를 확인한 뒤 표시하기만 한다.
- 줍기 요청에는 binding token과 관측 거리를 담는다. 거리 규칙은 처리기가 판단한다.
- 씬을 다시 불러와도 물건 상태는 유지된다. 처음 등록할 때만 `InWorld`가 된다.
- Editor에서 Bootstrap이 아닌 씬을 Play하면 `GameBootstrapper`가 자동으로 생성된다. Player 빌드와 PlayMode 테스트 실행 중에는 생성하지 않는다.

## 7.4 물리 결과 제출 (ADR-575)

- 물리 결과는 `PhysicsObservationReporter`가 `IPhysicsObservationSink`로 제출한다. 받은 쪽(`PhysicsObservationProcessor`)이 binding, episode, Domain 규칙을 검증한 뒤에 반영한다.
- 관측은 사실 보고일 뿐 결정이 아니다. adapter가 Domain 상태를 직접 바꾸지 않는다. 세계를 바꾸는 관측(물건 정지 위치)은 처리기가 PhysicsAdapter Command로 제출하고 phase 1에서 반영된다(ADR-579).
- 피해 같은 소비 규칙은 접촉 episode와 분리한다. 같은 episode 안에서 반복되는 콜백은 하나로 본다.
- 관측 기록은 크기를 제한한다(현재 256).

## 7.5 시간 배율 측정 (ADR-576)

- 게임 시간 배율을 `Time.timeScale`로 흉내 내지 않는다 (Handover 16-3). GameClock 전에는 "플레이 초 × 배율"로 환산만 한다.
- 이동 측정은 `TimeScaleMeasurementTests`(Category `Measurement`)가 60 FPS 고정 프레임으로 한다. 이동 속도나 테스트 방 경로를 바꾸면 이 테스트를 다시 실행하고 ADR-576 수치를 갱신한다.
- 측정 결과는 PlayMode 결과 XML의 test output에 `[TimeScale]` 줄로 남는다.

## 7.6 WorldState와 변경 (ADR-577)

- 회차의 실제 세계는 `RuntimeWorldState` 하나다. store(`Entities`, `Items`, `Ids`)는 읽기만 한다. 바꿀 때는 Command를 제출하고, 그 handler가 `CommandContext.BeginChange()`/`Commit(...)`으로 한 번 commit한다(7.9절, ADR-579). `SimulationCoordinator.Commit(...)` 직접 경로는 Command 처리 밖의 시스템 준비(현재 `RegisterWorldItem`)에만 쓴다. 예외: `InitialWorldBuilder`는 아직 활성화되지 않은 후보 세계에 직접 commit하고 `Validate`를 통과해야 회차를 시작한다(ADR-581). 회차 lifecycle 작업은 phase 0 `LifecycleContext.Commit`으로 바꾼다(7.9절). Application 서비스가 `RuntimeWorldState.Commit`을 직접 부르지 않는다. store의 변경 메서드는 `internal`이며 이를 넓히지 않는다.
- 새 상태를 추가할 때:
  - store는 `RuntimeWorldState` 안에 두고, 변경 메서드는 `internal`로 한다.
  - 규칙은 그 store의 operation 팩토리(예: `ItemOperations`)에 둔다.
  - operation은 먼저 검증하고, 위반이면 아무것도 바꾸지 않고 `WorldRuleViolation`을 돌려준다. 값을 바꿀 때마다 `RecordUndo`로 이전 값을 남긴다. 바뀐 것이 없으면 아무것도 기록하지 않는다(revision이 오르지 않는다).
  - 거부 사유가 새로 필요하면 `WorldRuleViolation`에 추가한다. 기존 값의 번호는 바꾸지 않는다.
- operation 안에서 `Commit`을 부르지 않는다(예외로 막는다).
- 동적 개체 ID는 `AllocateDynamicId()`로 같은 change set 안에서 받는다. 직접 숫자를 만들지 않는다.
- Domain은 `SessionId`를 스스로 만들지 않는다. 값은 호출하는 쪽이 넘긴다.
- 회차의 초기 세계는 정의(`SessionDefinition`)에서 매번 새로 만든다. 이전 세계를 고쳐 다음 회차로 쓰지 않는다. 초기 세계를 만드는 변경의 세계 이벤트는 전달되지 않는다.
- 능력 선택 상태는 `RuntimeWorldState.Abilities` 한 곳에 있고, 회차 lifecycle(`LoopLifecycle.Of(world)`)은 이 상태에서 계산한다. lifecycle 값을 따로 저장하지 않는다.

## 7.7 Entity ID 범위 (ADR-577)

| 범위 | 값 | 용도 |
|---|---|---|
| ContentFixed | 1 ~ 899,999 | 콘텐츠가 정하는 고정 개체 |
| TestFixture | 900,000 ~ 999,999 | 생성된 테스트 씬·fixture. 콘텐츠에 쓰지 않는다 |
| Dynamic | 1,000,000 ~ | 회차 중 생긴 개체. 그 회차의 `IdAllocator`만 준다 |

- 경계 값은 `EntityIdRanges` 한 곳에만 둔다. 다른 코드에 숫자를 다시 쓰지 않는다.
- 예외(ADR-605): 정식 정의 `MainScenarioContent`의 테스트 미스터리(`TestMysteryContent`, 주민 900501·쪽지 900511)는 정식 ID와 섞이지 않도록 일부러 TestFixture 범위를 쓴다. 정식 미스터리 콘텐츠로 바꿀 때 이 개체들을 제거하거나 ContentFixed로 옮기고 콘텐츠 버전을 올린다. 다른 TestFixture ID를 정식 정의에 넣지 않는다.
- 동적 ID는 회차 안에서만 유일하다. 회차를 넘는 기록은 `LoopEntityRef`를 쓴다.
- EditMode 단위 테스트의 작은 ID(10, 20 등)는 ContentFixed 범위로 해석된다. 실제 콘텐츠 ID와 섞이지 않도록 테스트 안에서만 쓴다.
- 정해진 콘텐츠 고정 ID (2026-12-05, ADR-581·582): 주인공 1, 시작 방 선택 물건 AB_001~009 = 101~109 (`MainScenarioContent`), 시작 방의 휴대폰 110·낡은 수첩 111(ADR-642). 그 밖의 ContentFixed 값은 아직 예약하지 않았다. 콘텐츠 ID 문자열(AB_xxx 등)과 고정 EntityId의 대응은 콘텐츠 정의 한 곳에만 둔다.
- 테스트 방 플레이어는 TestFixture 900001이다(`M1TestSceneBuilder.PlayerEntityId`, `DevelopmentContent.TestRoomPlayer`). 둘을 바꿀 때 같이 바꾼다.

## 7.8 게임 시간 (ADR-578)

- 게임 시각은 `GameTime`, 길이는 `GameDuration`(둘 다 long ms)으로만 다룬다. `float`/`double` 초나 `DateTime`으로 게임 시각을 저장하지 않는다.
- 시간을 올리는 것은 `SimulationCoordinator.Tick`뿐이다. `GameBootstrapper`가 `UnityEngine.Time.unscaledDeltaTime`을 넘긴다. `Time.timeScale`, `Time.fixedDeltaTime`, `Time.deltaTime`으로 게임 시간을 만들거나 바꾸지 않는다(UNITY_T010).
- 시간 배율은 `SimulationCoordinator.SetTimeScale`로만 바꾼다. 기본 20.0은 `GameClock.DefaultScale` 한 곳에 둔다.
- 시간을 멈춰야 하는 기능은 `Pause(reason)` token을 받아 들고, 끝나면 `Dispose`한다. 같은 이유 문자열을 여러 기능이 공유하지 않는다. Esc 커서 해제는 멈추지 않는다.
- pause와 hold를 구분한다(ADR-581). pause는 Command·경계 처리까지 멈춘다(메뉴 등). hold(`HoldTime(reason)`)는 시간만 멈추고 현재 시각의 Command·lifecycle 작업은 처리한다(회차 시작 07:00의 능력 선택). hold 중에는 실제 시간이 예산으로 쌓이지 않는다. 세계 상태를 따르는 hold는 상태가 바뀔 때마다 걸거나 푼다.
- 세계 변경은 처리 중인 경계의 시각(`ProcessingTime`, 경계 밖에서는 `Now`)으로 찍힌다. heartbeat 사이 이벤트 시각의 경계에서는 `Now`보다 뒤일 수 있다(ADR-580). 마지막 commit보다 이른 시각의 변경은 `TimeBehindWorld`로 거부된다. 과거 시각으로 change set을 만들지 않는다.

## 7.9 Command (ADR-579)

- 세계를 바꾸는 요청은 `SimulationCoordinator.Submit(...)`으로 큐에 넣는다. 돌려받는 것은 접수 결과(`CommandSubmission`)이지 완료가 아니다. 결과는 `TryGetReceipt`로 확인한다.
- 새 요청 종류를 추가할 때:
  - payload는 `ICommandPayload`를 구현한 불변 클래스로 하고, 값으로 비교한다(`Equals`가 fingerprint). `CommandType` 문자열은 `"영역.동작"` 형식이며 바꾸지 않는다(저장 대상).
  - handler(`ICommandHandler`)는 소유 서비스가 생성될 때 `RegisterHandler`로 등록한다. type 하나에 handler 하나만 둔다.
  - handler는 제출 뒤 바뀌었을 수 있는 것(binding, 배치 등)을 처리할 때 다시 검사한다. commit은 `CommandContext`로 한 번만 한다.
  - 거부 사유가 새로 필요하면 `CommandRejection`에 추가한다. 기존 값의 번호는 바꾸지 않는다.
- 물리 관측에서 나온 Command는 `CommandSource.PhysicsAdapter`(phase 1), 나머지는 phase 2에서 접수 순서대로 처리된다. 플레이어에게 우선권을 주지 않는다.
- 경계 처리 중(handler, 이벤트 구독자, 예정 이벤트)에 제출한 Command는 simulation 자체의 다음 경계(정확한 이벤트 시각 또는 heartbeat)에서 처리된다. Tick 시작의 frame pass는 경계 밖에서 제출된 Command만 처리한다(ADR-580). 같은 경계에서 바로 결과를 기대하지 않는다.
- handler·구독자 예외는 Faulted로 기록되고 처리는 계속된다. 예외는 Tick 끝에 `AggregateException`으로 한 번에 나온다(ADR-580).
- `CommandSource.Player`·`Npc` Command의 actor는 그 세계에 등록된 `EntityKind.Actor`여야 한다. 제출 때와 처리 때 확인하고, 아니면 `UnknownActor`로 거부한다. 다른 출처는 `EntityId.None`을 쓸 수 있다(ADR-581). 테스트 fixture는 Actor를 먼저 등록한다.
- 회차 lifecycle 작업(예: 능력 초기 효과)은 `ILifecycleWork`로 `RegisterLifecycleWork`에 등록하고 phase 0에서 실행된다. `HasWork`가 세계 상태로 할 일을 판단하므로 같은 작업이 두 번 실행되지 않게 상태로 막는다.
- 세계 이벤트가 필요하면 `SubscribeWorldEvents`로 구독하고, 받은 token은 소유 scope에서 해제한다. 구독자는 읽기와 Command 제출만 한다. 직접 commit하면 예외가 난다.
- 테스트에서는 `Tick(0)`이 대기 중인 Command를 처리한다(시간은 흐르지 않는다). PlayMode에서는 다음 프레임의 `GameBootstrapper.Update`가 처리하므로, 결과를 프레임 단위로 기다린다.

## 7.10 예정 이벤트 (ADR-580)

- 예정 이벤트는 세계 store(`RuntimeWorldState.Schedule`)에 있다. 등록·연기·취소는 `ScheduleOperations`를 change set에 넣어 다른 변경과 함께 commit한다. store를 직접 바꾸지 않는다.
- 일정 시각은 그 change의 시각보다 뒤여야 한다. "지금" 일어날 일은 같은 change set에 넣거나 Command로 낸다.
- 이벤트는 `(type, occurrence identity)`로 회차 안에서 하나다. 끝나거나 취소된 occurrence를 같은 key로 다시 걸지 않는다. 반복이 필요하면 occurrence identity를 바꾼다.
- 새 이벤트 type을 추가할 때:
  - handler(`IScheduledEventHandler`)는 소유 서비스가 생성될 때 `RegisterEventHandler`로 등록한다.
  - handler는 `context.Change`에 효과 operation을 더하기만 한다. 완료 표시와 commit은 coordinator가 한다.
  - payload는 `IScheduledEventPayload`를 구현한 불변 클래스로 한다(저장 대상).
- 같은 시각의 순서는 priority(작은 값 먼저) → 등록 순서이다. 플레이어나 특정 시스템에 우선권을 주는 값을 임의로 쓰지 않는다.
- 회차의 초기 예정 이벤트는 `LoopDefinition`의 `ScheduledEventDefinition` 목록으로 정의하고, `InitialWorldBuilder`가 07:00 초기 세계에 등록한다. 시각은 07:00보다 뒤여야 한다(EVT_001 "회차 시작"은 이벤트가 아니라 회차 lifecycle이 맡는다, ADR-581). GDD EVT_002~010은 원문 행만 `MainScenarioEvents`에 있고 일정에는 올리지 않았다(7.22절, ADR-599). 테스트 이벤트 type은 `Test.` 접두사를 쓴다.

## 7.11 Session·Loop와 능력 선택 (ADR-581, ADR-582)

- 세션은 `SessionRuntime`, 회차는 `LoopRuntime`(세계·simulation·능력 선택 서비스)이다. 회차는 `StartFirstLoop()`처럼 세션이 만든다. `LoopRuntime`을 직접 조립하지 않는다.
- 정식 정의는 `MainScenarioContent`(2026-12-09부터 Bootstrap·StartRoom의 시작 정의, 7.24절), 테스트 방 정의는 `DevelopmentContent.TestRoomStartup`(TestFixture, `AbilitySelectionPolicy.PreselectedTestOnly`로 AB_009를 미리 고름, 초기 효과 실행 안 함, ADR-583)이다. 테스트 전용 정책을 정식 콘텐츠에 쓰지 않는다.
- 능력 선택은 `Ability.Select` Command(payload: 선택 물건 EntityId)로만 한다. 회차마다 한 번이며, 고른 뒤에는 `AbilityAlreadySelected`로 거부된다.
- 능력 초기 효과는 `AbilitySelectionService.RegisterInitialEffect`로 능력마다 하나 등록한다. handler(`IInitialAbilityEffectHandler`)는 `context.Change`에 실제 물건·공간·정보 operation을 더하기만 한다. 완료 표시와 commit은 서비스가 하며 효과와 완료가 한 transaction이다. 효과가 없는 능력은 NoEffectDefined로 완료된다. 9개 능력 정의가 있다고 능력이 구현된 것으로 표시하지 않는다(Handover 3.1).

## 7.12 염력과 물리 효과 (ADR-583, ADR-584)

- 물건 질량은 Domain의 `ItemMass`(정수 gram)로 한 번만 선언한다(`ItemOperations.DeclareMass`, 씬 등록은 `RegisterWorldItem(item, mass)`). 다른 값을 다시 선언하면 `ItemMassConflict`이다. 질량 규칙은 Unity Rigidbody를 직접 읽지 않는다.
- 능력 사용(발동)은 `AbilityActivation`(세계 store `Activations`)으로 기록한다. 초기 효과는 사용이 아니며 사용 횟수를 늘리지 않는다(16-9).
- 염력 조작은 점유가 아니다. 조작 중인 물건은 InWorld이고 HeldBy가 없다. 물건 배치를 HeldBy로 바꿔 조작을 표현하지 않는다. 손으로 주우면 같은 transaction에서 조작이 끝나고, 조작 중에는 정지 위치를 기록하지 않는다.
- 염력 시작·종료는 `TelekinesisService`의 Player Command이다. 거리는 처리기가 adapter 관측으로 확인한다. adapter가 낼 수 있는 종료 이유는 Released·OutOfRange뿐이다.
- Unity 쪽은 세계의 진행 중인 발동을 따라 대상의 현재 view를 속도로 끈다(중력 끔, 충돌 켬, kinematic·부모 변경 금지). 게임 시계 배율이나 `Time.timeScale`을 쓰지 않는다.
- 초기 효과 등 한 번만 일어나야 하는 물리 현상은 `PhysicalEffectOperations.Request`(occurrence key)로 요청한다. `PhysicalEffectApplier`가 현재 view에 한 번 적용하고 `PhysicalEffectService.Complete`로 보고한다. Domain은 도착 위치를 정하지 않는다.
- 염력 입력은 F 키(`PastFutureControls` Interaction/Telekinesis)이다. 테스트 방에는 1.5 kg 상자와 20 kg 상자(900203)가 있고 Entity view는 5개이다. 배치를 바꾸면 PlayMode 테스트의 view 수와 좌표도 고친다(7.1절).
- 잠정 수치(8 m, 5 kg, 1개, adapter 값)는 상수 한 곳(`TelekinesisAbility`, `PlayerTelekinesis`, `ItemView`)에 둔다. 확정 수치로 표시하지 않는다.
- PlayMode 테스트는 namespace 알파벳순으로 실행된다. `PastFuture.Tests.PlayMode.Bootstrap`보다 앞에 오는 namespace에 씬을 바꾸는 fixture를 두지 않는다(`AutoBootstrapTests`가 러너 씬을 가정).

## 7.13 회차 종료·전환과 지식 계승 (ADR-585~587)

- 회차 종료는 세계의 `LoopState.Termination`으로만 정해진다. 주인공 사망은 `HealthOperations.ConfirmDeath`, 자발적 재시작은 `Loop.Restart` Command(`LoopTerminationService.Restart`)이다. 같은 경계에서는 사망이 이긴다. 종료된 세계는 더 진행하지 않는다.
- 재시작 확인·취소는 Presentation에만 둔다. 확정된 요청만 Command로 보낸다. 세계에 "질문 중" 상태를 만들지 않는다.
- Debug 사망은 `Debug.Death`(`CommandSource.Debug`만)이다. 정식 사망 원인으로 쓰지 않는다. 테스트 사고 이벤트 type은 `Test.FatalAccident`이다.
- 다음 회차는 `SessionRuntime.AdvanceToNextLoop()`으로만 만든다. Tick 밖에서 부른다. 새 세계는 항상 정의에서 새로 만든다(`ILoopWorldFactory`). 이전 세계를 reset·clone하지 않는다. 실패하면 같은 호출을 다시 한다(같은 TransitionId).
- 이전 회차의 서비스·Coordinator·binding을 새 회차에 쓰지 않는다. 회차 서비스는 `CompositionRoot`가 회차마다 만들고, view는 씬 재로드로 다시 binding한다. 회차마다 바뀌는 서비스를 MonoBehaviour 필드에 오래 들고 있지 않는다(`ScenePresentationInitializer`가 씬마다 넣는다).
- Player/Npc Command는 살아 있는 Actor만 낼 수 있다(`ActorDead`). 회차 범위의 handler·구독은 `SimulationCoordinator.Close()`로 해제된다. 새 회차 서비스에서 다시 등록한다.
- 지식은 `KnowledgeOperations.Learn`으로만 기록한다. 계승 지식(`PersistentKnowledgeStore`)은 읽기 전용이다. 현재 회차에서 확인한 것처럼 새 세계 `Knowledge`에 복사하지 않는다. 지금은 `Test.` key만 쓴다(실제 key는 M3).
- 회차 키(임시): F10 재시작 질문 → Y 확인 / N 취소, F9 Debug 사망(Editor/Development만). 메뉴·UI가 생기면 바꾼다.
- 회차 전환 PlayMode 테스트는 `PastFuture.Tests.PlayMode.Loops`에 둔다(7.12절 namespace 순서).

## 7.14 저장과 불러오기 (ADR-588~590)

- 저장은 `SessionSaveService`로만 한다. 안정 경계(`SessionRuntime.IsAtSafePoint`)에서만 capture한다. Tick 안이나 view 콜백 안에서 저장·불러오기를 하지 않는다. Unity에서는 요청(`ISaveLoadRequests`)만 하고 GameBootstrapper가 처리한다(불러오기는 Tick 전, 저장은 Tick 직후).
- 세계 store를 새로 만들거나 필드를 더하면 `WorldSnapshotData`·`WorldSnapshot`(Capture·Restore·Validate)에 같은 변경에서 더한다. 파생 상태(hold, 인덱스)는 저장하지 않고 다시 계산한다. 대기 Command·receipt·구독·pause는 저장하지 않는다.
- 저장 DTO 필드는 모두 필수이다(strict JSON). 기본값으로 채우지 않는다. 필드를 바꾸면 해당 `SchemaVersion`을 올려야 하고, 그 전 저장은 Unsupported가 된다(마이그레이션 틀은 아직 없음).
- payload가 있는 예정 이벤트 type을 만들면 `ScheduledEventPayloadCodecs.CreateDefault()`에 codec을 등록한다. 없으면 저장이 CaptureFailed가 된다.
- 불러오면 새 세션·새 `LoopRuntime`(ExecutionGeneration +1)이다. 이전 세션은 Dispose하고 binding을 비운 뒤 씬을 다시 불러온다. 실행 중인 세계에 스냅샷을 덮어쓰지 않는다.
- 저장 파일은 `FileSessionSaveStore`만 쓴다. 확정된 세대 파일을 고치거나 지우지 않는다(정리는 store가 한다). HEAD가 가리키는 세대가 손상되면 오래된 세대로 자동으로 내려가지 않는다.
- 저장 폴더(잠정): `persistentDataPath/Profiles/default/Sessions/<SessionId>/`. 테스트는 임시 폴더를 쓴다(EditMode는 store에 경로를 주고, PlayMode는 `GameBootstrapper.SavesRootOverride`, `PlayModeSaveFolder`).
- 저장 키(임시): F5 저장, F8 현재 세션의 HEAD 불러오기(Editor/Development만). 메뉴·UI가 생기면 바꾼다. PlayMode 저장 테스트는 `PastFuture.Tests.PlayMode.Persistence`에 둔다(7.12절 namespace 순서).

## 7.15 예측 sandbox와 시간 실험 (ADR-591, ADR-592)

- 예측은 `PredictionSandbox`로만 한다. 실제 세계를 복사해 별도 `LoopRuntime`에서 돌린다. 실제 세계·시계·Coordinator에 Tick·Commit·구독을 하지 않는다. 안정 경계에서만 부른다.
- raw 예측 결과(`PredictionResult`)는 데이터이며 세계·실제 지식에 넣지 않는다. AB_007의 허용 단편을 별도 세션 노트로 복사하는 규칙은 7.34절을 따른다. 결과를 쓰기 전에 `CheckFreshness`로 출처를 확인한다.
- 새 세계 규칙(Command handler 말고 lifecycle work·예정 이벤트 handler)은 `LoopRuntime` 생성자에서 등록한다. 그래야 sandbox도 같은 규칙으로 돈다. 다른 곳에서 등록하면 예측에 빠진다.
- 예측에서 내보낼 관찰 종류를 늘릴 때는 실제 사실이 새지 않는지 테스트를 같이 더한다(`PredictionSandboxTests`).
- AB_001 실험 코드(`LocalTimeExperimentTests`의 `LocalTimeControl`)는 테스트 전용이다. 제품 코드로 옮기지 않는다. 제품의 물체 정지는 7.36절을 따르며 감속은 아직 없다. `Time.timeScale`은 쓰지 않는다.
- 물리를 수동으로 진행하는 테스트(`SimulationMode.Script`)는 끝날 때 원래 모드로 되돌린다.

## 7.16 NPC 기본 일과와 논리 이동 (ADR-593)

- NPC 정의는 `LoopDefinition.Npcs`에 둔다. Actor는 `InitialActors`에 등록되어 있어야 하며 Actor·routine id를 중복하지 않는다. `InitialWorldBuilder`가 `NpcOperations.Initialize`로 초기 세계에 넣는다.
- 실제 상태는 `RuntimeWorldState.Npcs`가 소유한다. 위치는 `NpcState.PositionAt(GameTime)`로 읽는다. GameObject 위치나 프레임 누적 위치를 두 번째 권위 상태로 만들지 않는다.
- 신규 판단은 phase 5에서 `Npc.BeginRoutineStep` Command를 제출하고 다음 simulation 경계 phase 2에서 처리한다. frame pass는 신규 NPC 판단을 하지 않는다. 같은 NPC의 대기 Command를 중복 제출하지 않는다.
- 이미 시작된 이동·활동 완료는 phase 1의 `INpcSimulationWork`/`NpcActionContext`로 coordinator가 commit한다. 이는 7.6·7.9의 추가 경로이며 일반 서비스의 직접 commit이나 새 행동 시작 경로로 쓰지 않는다. heartbeat 사이에도 NPC 경계를 정확히 처리한다.
- 사망 시 이동 중단은 `HealthOperations.ConfirmDeath`와 같은 transaction이다. 다음 프레임의 view에서 멈추는 방식으로 구현하지 않는다. `Close()`는 NPC work도 제거한다.
- M3 1단계에서 세계 저장 스키마 2에 NPC 상태·이동 구간을 추가했다. 현재 버전과 지식·통신 추가 계약은 7.17절을 따른다.
- `NpcRoutineService`는 `LoopRuntime`에서 생성해 예측에도 연결한다. 예측 가정은 `NoPlayerCommands`이다(기존 NoCommands 변경). NPC 일과 Command는 sandbox 안에서 실행되며 내부 일과를 플레이어 관찰로 공개하지 않는다.
- `NpcRoutineTestContent`(NPC 900301·900302)는 명시적으로 고르는 fixture이다. Bootstrap에는 연결하지 않았다. 논리 경로·지속시간은 정식 도시의 이동 정책이 아니며 NavMesh·목격·Utility·관계·부상은 이후이다.

## 7.17 관찰·주장·메시지와 계승 지식 (ADR-594)

- `ObservationRecord`, `ClaimRecord`, 획득 `KnowledgeRecord`를 구분한다. 직접 관찰은 현재 NPC의 실제 자기 도착 위치뿐이다. 목격·TruthCatalog를 임의로 연결하지 않는다. `Knowledge.Assert`의 명시적 주장은 Unverified이며 진실 판정이 아니다.
- 구조화된 지식은 owner/claim 단위로 저장한다. 같은 key의 여러 출처·상충하는 주장과 공통 root를 유지한다. 기존 `TryGet(owner,key)`는 최초 획득이다. `KnowledgeOperations.Learn`은 legacy 테스트/debug key-only 경로(Unverified, ClaimId=0)이다. 실제 관찰·전달은 `ClaimOperations`/`CommunicationOperations`를 쓴다(7.13절의 추가 경로).
- NPC/플레이어는 `KnowledgeAgent.Reader`·`Inbox`·`Past`를 사용한다. 현재 claim view에는 private root·parent·원본 관찰을, 미열람 inbox에는 내용을 노출하지 않는다. facade의 Send/Read는 owner/world에 묶인 view만 받고 이전 회차·세대의 view를 거부한다. 관리용 store/snapshot을 UI 데이터로 쓰지 않는다.
- `Communication.Send`는 sender의 실제 획득을 검증하고 메시지와 미래 전달 이벤트를 같은 transaction에 넣는다. 전달은 지식을 주지 않는다. 수신자의 Read·Reported 주장·획득을 원자적으로 처리하며 재읽기는 no-op이다. 발신자가 전송 후 사망해도 전달하고, 수신자가 전달 전에 사망하면 Failed이다.
- 전달 payload는 `MessageDeliveryPayload`이며 기본 codec에 등록한다. 규칙은 `LoopRuntime`의 `KnowledgeService`에서 등록해 sandbox도 같은 관찰·전달을 실행한다. sandbox의 지식·메시지를 실제 세계로 가져오지 않는다.
- M3 2단계에서 세계 스키마 3·세션 스키마 2에 출처 graph·획득·메시지를 추가했다. 현재 버전과 NPC 판단·기억·관계 추가 계약은 7.18절을 따른다.
- 계승 지식은 origin session/loop의 값 사본이다. 주인공만 `Past`에서 읽으며 현재 확인으로 승격하지 않는다. NPC는 회차 전의 정보·수신함을 받지 않는다. 과거 claim/message id를 현재 참조로 쓰지 않는다.
- `KnowledgeChannel` 기존 1~4 값은 유지한다. temporal scope와 occurrence time, DirectObservation/Reported/Unverified를 분리하며 신뢰도 점수·belief·법적 입증을 지어내지 않는다.
- 현재 메시지는 논리적인 단일 주소 지정 채널이다. 실제 휴대폰·망 상태·목격·대화/읽기 AI·UI·관계·Utility는 후속이다. `KnowledgeFlowTests`도 headless에 같은 소스로 링크한다.

## 7.18 NPC 판단·경험 기억·방향별 신뢰 (ADR-595)

- `NpcRoutineDefinition.Social`은 선택적 불변 프로필이다. null은 기존 일과 동작을 유지한다. 목표·공개 규칙·초기 방향별 신뢰·utility·cooldown은 정의에 두고 실제 상태는 `RuntimeWorldState.NpcSocial`에 둔다. 수치는 현재 fixture용 잠정값이다.
- `NpcSocialDecisionService`는 본인의 KnowledgeAgent와 NpcSocialReader에서 아는 정보만 사용한다. 미열람 body·다른 사람의 기억/관계·숨은 실제 출처·TruthCatalog를 후보 판단에 쓰지 않는다. peer의 숨은 사망은 실제 시도 전 후보에서 걸러 알게 하지 않는다.
- phase 5에서 점수와 안정적인 동점 순서로 고른 뒤 Command를 제출한다. 이미 이동/활동 중이면 완료 후 판단하고 cooldown을 지킨다. 실행 시 생존·점유·시각·신뢰·본인의 획득·목표/응답 상태를 재검사한다. frame pass에 신규 판단을 넣지 않는다.
- 메시지의 `ReplyToMessageId`는 실제로 읽은 반대 방향의 기존 메시지만 참조한다. 전달·읽기·저장/복원에서 유지한다. 읽지 않은 답장과 관련 없는 정보는 협력 목표 완료나 신뢰 보상이 아니다.
- 실제 NPC 읽기와 같은 transaction에 경험 기억을, 해당 요청자의 답장 읽기에 목표 완료와 owner→peer 신뢰 변화를 넣는다. 반복 읽기·완료 후 추가 메시지는 보상을 반복하지 않는다. 응답 송신자는 자기 송신 경험만 기억한다. Reported를 진실/직접 확인으로 승격하지 않는다.
- NPC memory/goal/relationship은 `NpcSocialReader`로 owner 범위에서 조회한다. 관리용 검증 목록과 snapshot을 NPC 판단이나 UI에 전달하지 않는다. 사망 시 진행 중 목표는 Abandoned이며 새 회차에서는 기억·목표 진행·응답을 초기화하고 seed 신뢰로 돌아간다.
- M3 3단계에서 세계 스키마 4·세션 2에 이 상태를 추가했다. 현재 버전과 실제 화분 사고의 저장 계약은 7.19절을 따른다. mind/cooldown·목표·기억·관계·응답·reply 참조와 각 allocator를 함께 저장하고 실제 경험과 보상 연결을 검증한다.
- 동일 규칙은 LoopRuntime에서 연결되어 sandbox에서도 실행된다. 실제 mutable 상태를 공유하거나 private 경험을 예지 결과로 공개하지 않는다. 새 테스트 `NpcSocialTests`도 headless에 동일 소스로 링크한다.
- 기본 Bootstrap·정식 NPC/EVT는 그대로다. `NpcSocialTestContent`는 명시적 테스트 정의이다. 일반 감정·belief·목격·대화 UI·긴급 중단·물리 사고는 후속이다.

## 7.19 실제 화분 낙하·접촉 부상과 물리 checkpoint (ADR-596)

- `LoopDefinition.FallingHazards`는 명시적인 테스트 정의이며 초기 세계에서 물건·질량·body·낙하 예정 이벤트를 함께 만든다. 기본 Bootstrap·M1 씬·정식 NPC/EVT를 이 fixture로 바꾸지 않는다.
- 낙하 이벤트는 ReleaseRequested까지만 기록한다. 실제 낙하와 접촉은 `FallingHazardAdapter`가 실행하고 `FallingHazardObservation`을 PhysicsAdapter Command로 제출한다. 능력 발동·이벤트 완료만으로 부상이나 구조 성공을 만들지 않는다.
- 추가 물리 관측 경로는 session/loop/execution generation·확정 게임 시각·바인딩·화분별 순번·release event 원인을 접수/실행 때 검증한다. 기존 M1 PhysicsObservation 생성자와 일반 정지 위치 경로는 유지한다. 관측 순서와 시간·source/target·물건 배치를 다시 확인한다.
- 부상은 실제 유효 NPC 접촉과 잠정 충돌 기준으로만 적용하며 `(hazard, actor)`의 피해 원장과 위치/일과 중단을 같은 transaction에 넣는다. collider episode와 피해 소비는 분리한다. 반복 접촉·여러 collider·복원 후 재보고로 피해를 중복 적용하지 않는다. 사망·지식/목격·신뢰 변화로 자동 승격하지 않는다.
- 부상 NPC의 Command는 접수와 실행 때 ActorIncapacitated로 거부하며 일과/사회 operation도 재검증한다. 새 회차는 부상과 진행 상태를 초기 정의로 돌린다. 회복·병원·일정 override·약속 변경은 후속이다.
- 등록된 화분의 위치·unit quaternion·선속도·각속도·진행 상태를 세계가 저장한다. adapter는 현재 binding에서 이를 한 번 복원하고 실제 결과를 보고한다. GameClock 배율을 물리 속도/중력에 곱하지 않는다. NPC collider는 논리 PositionAt만 따라간다.
- 저장 서비스는 안정 경계에서 현재 adapter의 checkpoint를 제출/처리한 뒤 capture한다. 오래된 provider는 무시하며 capture 실패로 이전 저장을 덮어쓰지 않는다. snapshot/prediction의 복사 경로는 실제 adapter를 호출하지 않는다.
- 세계 스키마는 ADR-597에서 6으로, ADR-599에서 7로 올렸다(7.20·7.22). 새 payload codec과 Capture/Restore/Validate를 함께 유지한다.
- NoPhysics 예측에 물리 미결 결과가 있으면 PhysicsUnavailable로 표시한다. 실제 세계와 mutable 상태·provider를 공유하거나 피해/회피·사적 지식을 결과에 지어내지 않는다. 화면 밖/LOD 물리·별도 예측 물리 장면은 아직 없다.

## 7.20 치료·일정 override·약속·인과 trace (ADR-597)

- phase 3(상태 반응)은 `IStateReactionWork`로 등록하고 `StateReactionContext`로 phase 3에서 한 번만 commit한다. 지난 phase로 돌아가지 않으며 새 NPC 판단은 phase 5 Command로만 만든다. 새 규칙은 `LoopRuntime` 생성자에서 등록한다.
- 인과 기록은 `CausalTraceOperations.Record`를 효과와 같은 change set에 넣는다. occurrence key로 중복을 막고, 부모는 이미 확정된 이전 노드만 쓴다. trace는 관리/테스트용 실제 세계 기록이며 NPC 판단·플레이어 UI·지식 facade에 넘기지 않는다.
- 부상 NPC는 자기 부상에 대한 `CareRequestCommand`만 접수된다. 이송·치료는 시간이 걸리는 논리 행동이며 순간이동·예정 시각만의 자동 완치를 만들지 않는다. 회복은 치료 완료를 건강 모듈이 재검증한 뒤 기록하며 부상 이력은 지우지 않는다.
- 원래 `NpcRoutineDefinition`은 바꾸지 않고 회차 상태 `NpcScheduleOverride`로 복귀 단계의 출발점·이동 시간만 바꾼다. 놓친 약속이나 끝난 행동을 되돌리지 않는다.
- 약속 성립/불발은 실제 시각·위치·상태로만 판정한다. 상대의 부상·병원·미열람 내용을 다른 NPC에게 공개하지 않는다. 자료 전달은 기존 전송/전달/읽기 경로를 쓴다.
- 5단계 기준 세계 스키마 6, 세션 2, simulation/file format 1이었다. 7단계에서 세계 7이 되었다(7.22). 이전 세계·세션 1은 Unsupported이며 마이그레이션은 없다. 세션 복원 시 trace의 실행 순번이 loop ExecutionSequence보다 크면 거부한다.
- 목격·구조 신뢰·소문·일반 긴급 행동 중재는 아직 없다. 지어내지 말고 새 ADR로 제안한다.

## 7.21 전용 플레이 장면과 장면별 시작 정의 (ADR-598)

- 실행 중인 게임의 시작 정의는 `DevelopmentContent.StartupFor(활성 장면 이름)`이 정한다. `M3_CausalChain`은 `CausalChainPlayContent`(회차 시작 배율 1), Bootstrap·StartRoom은 정식 정의(7.24절), 그 밖은 M1 테스트 방이다. 새 테스트 장면에 다른 정의가 필요하면 여기에 장면 이름을 더하고 EditMode `DevelopmentStartupTests`도 갱신한다.
- 시작 배율은 새 회차를 시작할 때만 적용한다(`CompositionRoot.StartClock`). 불러온 회차는 저장된 배율을 유지한다. 게임 시간 배율에 `Time.timeScale`을 쓰지 않는다.
- 테스트 장면은 builder(`M1TestSceneBuilder`, `M3CausalChainSceneBuilder`)가 만든다. 손으로 고치지 말고 builder를 고친 뒤 Unity로 다시 생성한다. 장면의 Entity ID·위치는 해당 fixture 정의와 맞아야 한다. Build 목록에는 넣지 않는다.
- 화분처럼 `FallingHazardAdapter`가 있는 물체에는 `PhysicsObservationReporter`를 붙이지 않는다(물리 권한은 하나).
- `DebugWorldOverlay`/`DebugWorldReport`는 실제 세계를 읽기만 하는 Editor/Development 개발 도구다(F3, `Debug.isDebugBuild`). 게임 UI나 NPC·플레이어 지식 경로로 쓰지 않는다.
- PlayMode에서 장면을 Editor Play처럼 열 때는 장면을 Single로 연 뒤 `EditorPlayBootstrap.EnsureBootstrapper(testRunActive: false)`를 부른다(Bootstrap 장면을 먼저 열면 다른 정의가 된다). 게임 시간은 물리 낙하 구간 밖에서만 빨리 돌린다.

## 7.22 조건부 예정 사건과 정식 사건 정의 (ADR-599)

- 실제 세계 상태로 열리거나 미뤄지는 사건은 `ScheduledEventDefinition.Conditions`(`EventConditionPolicy`: 참여자 역할, 전제조건, 취소 조건, window, retry)로 정의한다. 조건은 `EventConditionDefinition`의 순수 읽기이며 믿음·관찰자 지식·TruthCatalog를 읽지 않는다. 새 조건 종류는 해당 상태를 가진 모듈의 사실만 읽게 추가하고 Unavailable/Error를 충족으로 보지 않는다.
- 평가는 phase 4에서 handler 전에 gate(`RegisterEventGate`, type당 하나)가 한다. 순서는 Error → Faulted, 취소 조건 충족 → Cancelled, 전제조건 모두 충족 → 실행, 그 밖에는 window 끝까지 retry 간격으로 연기, 끝나면 Expired. 평가 기록과 연기·완료·trace는 한 change이다. gate는 읽기만 하고 commit·Command 제출을 하지 않는다.
- gate는 `LoopRuntime` 생성자의 `ConditionalEventService`가 정의에서 등록한다(예측 sandbox 동일 규칙). 조건부 type의 정의는 회차 정의에 하나만 두고, 참여자는 주인공 또는 초기 Actor여야 한다.
- 취소·만료는 `Event.Conditions` trace로 남는다(부모는 막은 참여자의 최근 확정 노드). 대기는 trace를 쓰지 않는다. `TestTraceOnlyEffect`(성립 = `EventHeld` trace만)는 테스트 fixture 전용이다. 정식 사건에 효과 없는 성립을 기록하지 않는다.
- `ScheduledEventStatus`·`ScheduledEventOutcome`·`WorldRuleViolation`의 기존 번호는 바꾸지 않는다. 추가: Expired 5, ConditionCancelled 5·WindowExpired 6·ConditionFault 7, EventEvaluationMismatch 57.
- 현재 세계 스키마 7(`ScheduledEventData.LastEvaluation`), 세션 2, simulation/file format 1이다. 세계 1~6은 Unsupported, 마이그레이션 없음. 평가와 상태·결과가 맞지 않는 저장은 복원 검증에서 거부한다.
- 정식 콘텐츠 ID(2026-12-08 사용자 결정): NPC_0nn → EntityId nn(2~16, `MainScenarioCast`). NPC_004(실제 서이현)는 Actor로 만들지 않는다. 아직 메인 회차의 Actor가 아니다.
- `MainScenarioEvents`의 EVT_002~010은 GDD 10.4 행(ID·기본 시각·이름·변화 조건 예시 메모·이름이 적힌 참여자)이며 `Unauthored`이다. 장소·조건·효과가 작성되기 전에는 어떤 회차 일정에도 올리지 않는다. EVT_010 사고는 M4에서 정한다. 행을 바꾸면 `MainScenarioEventsTests`의 원문 대조 값도 함께 고친다.
- 새 테스트 `ConditionalEventTests`·`MainScenarioEventsTests`도 headless에 같은 소스로 링크한다. 공유 테스트에서 `Assert.Throws`는 NUnit 3/4 overload가 모호하므로 테스트 안의 `Throws<T>` helper를 쓴다.

## 7.23 목격 자극과 구조 신뢰 (ADR-600)

- 목격은 `PerceptionProfile`(반경·눈/몸 높이·AABB 가림막)이 있는 회차에서만 돈다. 판정은 그 시각 NPC 논리 위치의 눈 → 자극 위치 선분이 반경 안이고 가림막을 지나지 않는가이다. 시선 방향·소리·주의는 아직 없다. 같은 규칙이 예측 sandbox에서도 돈다(`LoopRuntime` 생성자의 `WitnessService`).
- 자극(`StimulusRecord`)은 그 사실을 쓰는 operation이 같은 change에서 기록한다(`FallingHazardOperations` 낙하·부상, `TelekinesisOperations.Begin` 이상 현상). 새로 볼 수 있는 현상을 추가하면 그 상태를 가진 operation에 자극 기록을 더하고, `PerceptionSnapshots` 검증과 테스트를 함께 고친다. MonoBehaviour나 Presentation이 자극·목격을 직접 쓰지 않는다.
- 목격 결과는 ADR-594 관찰 경로(DirectObservation)로만 남긴다. 관찰 값에 능력 이름·TruthCatalog를 넣지 않는다. 목격자는 현상과 "근처에 있던 행위자"만 안다.
- 구조 신뢰는 실제 결과(부상 없이 Settled)가 확정된 뒤, 낙하 중 이상 현상과 행위자를 모두 본 목격자마다 한 번만 준다. 기억 `RescueWitnessed`·신뢰·`RescuePerceived` trace는 한 change이며 복원 검증이 서로를 대조한다.
- 목격 판정의 행위자 위치는 염력 Command의 `ObservedActorPosition`을 쓴다(ADR-600 당시 세계 pose 미구현). 현재 플레이어 위치·자세의 세계 기록은 7.25절을 따른다. 다른 Command에서 행위자 위치가 필요하면 시점과 검증 범위를 ADR에 적는다.
- 장면의 가림막(`Witness_Wall`)은 builder가 만들고 content의 `OccluderBox`와 bounds가 같아야 한다(PlayMode 확인). 하나를 바꾸면 둘 다 바꾼다.
- ADR-600에서 세계 스키마 8(`PerceptionData`), 세계 1~7 Unsupported, 마이그레이션 없음으로 바꿨다. 현재 저장 형식은 7.25절을 따른다. `WorldEvent`·`WorldRuleViolation`·`NpcMemoryKind` 추가 번호: `PerceptionChanged` 36, `InvalidPerception` 58, `NpcMemoryKind.RescueWitnessed` 5. 기존 번호는 바꾸지 않는다.
- `WitnessTests`도 headless에 같은 소스로 링크한다.

## 7.24 시작 방과 능력 선택 (ADR-601)

- 실행 중인 게임의 시작 정의(`DevelopmentContent.StartupFor`): `Bootstrap` → 정식 정의(`MainScenarioContent`) + 다음 장면 `StartRoom`, `StartRoom` → 정식 정의, `M3_CausalChain` → `CausalChainPlayContent`, 그 밖 → M1 테스트 방. 장면 이름은 대소문자를 구분한다.
- 1단계 Build 목록은 0 Bootstrap, 1 StartRoom이었다(`BuildSceneList`). 현재 목록과 Additive 시작 흐름은 7.26절을 따른다. 테스트 장면은 넣지 않는다.
- 선택 물건 101~109의 질량은 콘텐츠 정의(`AbilityDefinition.SelectionItemMass`)가 초기 세계에서 선언한다. 1단계는 `StartRoomSceneBuilder`가 장면 Rigidbody 질량을 다시 적었고 3단계부터 동적 view가 세계 질량을 읽는다(7.26절). PlayMode 테스트가 view와 세계 질량의 일치를 확인한다. 질량을 바꾸면 `MainScenarioContent.Version`도 올린다.
- 이 빌드에서 고를 수 있는 능력은 `AbilityAvailability.IsPlayable`(Presentation)이 정한다. 지금은 AB_009뿐이다. 능력이 구현되면 여기에 더한다. 미구현 능력을 Domain 선택 규칙에서 막지 않는다(9개 선택 계약).
- 선택 대기 중에는 선택 물건을 줍지 않는다(`PlayerAbilitySelection.BlocksPickUp`). 선택 뒤에는 일반 물건이다.
- PlayMode 테스트의 Bootstrap 장면 시작 정의는 SetUpFixture `PlayModeStartup`이 `GameBootstrapper.BootstrapSceneStartupOverride`로 테스트 방에 둔다. 정식 시작 흐름을 확인하는 테스트(`StartRoomPlayModeTests`)만 SetUp에서 지우고 TearDown에서 되돌린다. override는 Bootstrap 장면에서만 적용된다.
- batchmode PlayMode에서 비동기 장면 로드와 물리(FixedUpdate) 결과는 프레임 수가 아니라 실제 시간으로 기다린다.
- 한글 UI는 OS 동적 글꼴(`AbilitySelectionPanel`)을 잠정으로 쓴다. 프로젝트 글꼴 에셋은 라이선스와 함께 정한다.
- 시작 방은 `StartRoomSceneBuilder`(메뉴 PastFuture/Scenes/Generate Start Room Scene)가 만든다. 손으로 고치지 말고 builder를 고친 뒤 다시 생성한다.

## 7.25 플레이어 위치·자세와 이동 관측 (ADR-602)

- `LoopDefinition.PlayerStart`는 명시적인 시작 자세이며 null인 논리 fixture에 장면 위치를 지어내지 않는다. ADR-602에서 MainScenarioContent·M1 테스트 방·CausalChainPlayContent가 각각 콘텐츠 v3이 됐다. 현재 버전은 7.26절을 따른다. 정의와 생성 장면의 시작 위치/방향을 함께 검증한다.
- `RuntimeWorldState.PlayerPose`는 현재 주인공의 초기/현재 위치·몸 yaw·시선 pitch·motor 속도와 관측 순번/확정 시각을 소유한다. NPC 위치는 기존 NpcState에 두며 복제하지 않는다. 입력·감도/FOV·Camera GameObject는 저장하지 않는다.
- `LoopRuntime.PlayerPoses`의 관측은 world/session/loop/execution generation·actor/binding·시각·순번·유한 값을 접수/실행 때 확인한 뒤 PhysicsAdapter Command로 phase 1에서 commit한다. 같은 binding의 대기 관측은 최신 값으로 병합한다. payload는 고정 batch id이며 이미 제출한 payload를 바꾸지 않는다.
- idle 동일 자세는 세계 revision을 바꾸지 않는다. callback 수신 순번/provider/대기 batch는 scoped service 상태이며 snapshot에 넣지 않는다. 새 실행 세대는 이전 관측을 거부한다. 사망/종료 뒤 실제 세계 위치를 더 갱신하지 않는다.
- `PlayerPoseReporter`는 현재 bound 주인공 rig에만 연결해 binding 때 한 번 복원하고 실제 이동/시점 결과를 보고한다. WorldState를 직접 쓰지 않는다. 속도·중력에 게임 배율을 곱하지 않는다. 새 회차는 정의의 시작 자세이다.
- 저장은 모든 Update의 이동·시점 입력 뒤 GameBootstrapper.LateUpdate에서 처리하고, 현재 pose provider를 다시 읽어 Command를 확정한 다음 capture한다. 불러오기는 Tick 전이다. 오래된 provider/해제가 현재 view를 덮어쓰지 않게 하고 capture 실패로 이전 저장을 덮어쓰지 않는다.
- CharacterController 재배치와 motor 속도·rig look state를 함께 복원한다. 다음 LateUpdate가 저장된 방향을 덮어쓰면 안 된다. Controller 내부 접촉·입력은 다음 실제 프레임에서 다시 계산한다.
- ADR-602에서 세계 스키마 9·세션 2로 바꿨다. 현재 형식은 7.26절을 따른다. 새 pose DTO의 Capture/Restore/Validate와 정의 일치 검증을 함께 유지한다.
- prediction은 pose 값 사본만 사용하고 실제 rig/provider에 접근하지 않는다. NoPlayerCommands/NoPhysics를 유지하며 pose 기록만으로 지식·목격·신뢰를 만들지 않는다. 지역 전환·streaming은 후속이다.

## 7.26 두 지역 Streaming과 물건 공간 상태 (ADR-603)

- Main은 PersistentGameplay(rig/light/UI)와 StartRoom/ResidentialLane 환경을 Additive로 구성한다. M1/M3는 기존 Single 흐름이다. Build 목록은 0 Bootstrap, 1 StartRoom, 2 PersistentGameplay, 3 ResidentialLane이며 생성기·BuildSceneList로만 바꾼다. 환경 root는 inactive로 저작하고 coordinator가 준비 후 활성화한다.
- Region 키/정의와 District·논리 위치·Scene handle을 구분한다. residency/handle/pin/request/임시 guard는 저장하지 않는다. 복원된 player/item 위치에서 필요한 표현을 다시 계산한다. 지역 unload가 Entity 사망/삭제/초기화나 원거리 논리 중단이 되면 안 된다.
- `RegionStreamingPolicy`: critical region 우선, Scene 작업 동시 1개, preload 8 m/해제 16 m/최소 2 실제초는 잠정값이다. 상태 전이와 현재 request capability를 검사한다. Faulted는 명시적 retry 전 자동 반복하지 않는다. 새로운 물리 대상/지역을 더하면 관심·pin·콜라이더 준비·관측·실패 검사를 함께 추가한다.
- CompositionRoot가 scoped host와 backend factory를 만든다. 이전 host runtime의 취소 불가능한 로드까지 해제한 뒤 다음 것을 구성한다. 첫 진입/F8/F9는 별도 restore hold를 사용하며 준비되거나 scope가 닫히면 반환한다. 선택 hold와 혼동하거나 token/handle을 snapshot에 넣지 않는다.
- Main 9개 선택 물건의 초기 공간/크기와 현재 pose·회전·선형/각속도·sleep은 기존 ItemPlacementStore에 통합한다. resting-position API는 같은 값의 projection이다. 중복 위치 DTO는 거부한다. 초기 공간 정의를 바꾸면 Main 콘텐츠 버전을 올리고 생성/표현/복원 테스트를 갱신한다. 다른 fixture에 임의 pose를 추가하지 않는다.
- 공간 관측은 ItemSpatialService의 phase 1 Command 경로로 world/세대/binding/시각/순번/placement를 재검증하고 병합한다. 저장/해제 전 provider checkpoint를 확정한다. actor가 든 물건/염력/움직이는 body는 필요한 실제 물리 지역을 pin하고, 정지 확인 전 추정으로 해제하지 않는다.
- 물건 view는 세계의 현재 위치/placement로 생성한다. 환경 Scene에 원래 위치 view를 다시 만들지 않는다. held body는 보간을 끄고 실제 손 Transform pose를 보고하며 놓을 때 보간 설정을 복구한다. 해제는 checkpoint→권한 해제/비활성화→view 제거→환경 해제 순서이다.
- 세계 v10, 세션 v2, simulation/file format v1이다. 세계 v1~v9·세션 v1은 Unsupported·마이그레이션 없음이다. Main 콘텐츠 v4, M1/CausalChainPlay 콘텐츠 v3이다. ItemData.Spatial의 Capture/Restore/Validate와 초기 정의 일치 검사를 유지한다. 일반 M1/M3 물건의 회전/속도 저장은 별도 승인 범위이다.
- prediction은 동일한 값 사본/규칙만 쓰고 scene backend·provider·pin·UI·실제 물리를 호출하지 않는다. NoPlayerCommands/NoPhysics와 관찰자 정보 경계를 유지한다.

## 7.27 HUD·노트·Session 메모와 노트 일시정지 (ADR-604)

- HUD·노트는 `PlayerHudReader`(주인공 시각·회차·능력·조작 여부·조준 대상 안내)와 `JournalWorkspace`(주인공 Reader/Past 열거·메모)만 읽는다. DebugWorldReport·CausalTraceStore·타인 지식·미열람 메시지 body·private provenance를 HUD/노트 공급원으로 쓰지 않는다. 정답 표시·자동 추리·남은 단서 수를 추가하지 않는다.
- 노트 정보는 `JournalSource` 값 사본(Session/Loop/owner/공개 값/발언자/획득 시각/검증/시간 범위)이다. 이전 회차 기록은 항상 "이전 회차의 기억 · 현재 회차 확인 아님"으로 표시한다. 메모는 "개인 메모 · 사실 확인 아님"이며 지식·claim·NPC 판단·관계·증거를 바꾸지 않는다.
- 메모는 Session 기록(`SessionRuntime.Journal`, 불변 `JournalState`)이다. 쓰기는 `JournalWorkspace.Apply` 하나로, owner thread·safe point·Session/Loop·UI 수명·예상 revision·요청 1회 소비를 검사한다. World Command·SimulationCoordinator.Tick·Knowledge.Assert로 처리하지 않는다. 상한 200개·제목 80·본문 2,000 UTF-16(잠정), 자동 절단 없음, ID 재사용 없음.
- 노트 열기는 `NotebookService.ProcessOpenRequest`가 frame checkpoint(PrepareSave) 뒤 safe point에서 활성화한다. 논리 시간은 전용 Pause token, 물리는 CompositionRoot 소유 `GameplayPauseAdapter`(Physics.simulationMode 이전 값 보존 → Script, 마지막 lease 해제 때 복구)로 멈춘다. Time.timeScale·fixedDeltaTime·GameClock 배율·Rigidbody kinematic/속도는 바꾸지 않는다. 새 물리 힘/관측/입력 adapter를 더하면 `IGameplayPauseState.IsPaused` 검사를 함께 추가한다.
- 노트 pause는 선택 hold·Streaming restore hold·다른 Pause와 별개 token이다. 닫을 때 다른 억제 이유를 풀지 않고, Streaming 차단·포커스 손실 시 커서를 강제로 다시 잡지 않는다. 노트 중 게임 action(E/F/F3/F5/F8/F9/F10 등)을 억제한다. Session/Loop 교체·scope 해제 때 panel·초안·token을 정리하고 이전 binding 요청을 거부한다.
- 세션 v3(journal 추가), 세계 v10, simulation module v2, file format v1이다. 세션 v1/v2는 Unsupported·마이그레이션 없음. journal은 새 회차에도 유지되고 다른 Session·prediction에는 공유하지 않는다. UI 상태·초안·탭·pause/물리 token은 저장하지 않는다.
- 세션 v4·세계 v11의 현재 형식은 7.28절을 따른다.

## 7.28 테스트 미스터리: 문서·증언·목격과 가설 (ADR-605)

- 조사는 `InvestigationService`의 Player Command(`Investigation.Talk` E, `Investigation.Read` R)와 phase 3 state reaction(`Investigation.Sighting`)으로만 세계를 바꾼다. 정의는 `LoopDefinition.Investigation`(없으면 모두 no-op)이다.
- 지식 출처: 문서는 작성자의 Historical claim을 주인공이 `Document`/`Reported`로, 증언은 NPC 자신의 `Unverified` 주장을 주인공이 `Communication`/`Reported`로, 목격은 주인공의 `Observation`/`DirectObservation`으로 얻는다. 메시지 없는 `Reported`는 조사 record(증언·문서)와 claim이 일치할 때만 유효하다(`KnowledgeSnapshots`). 이전 회차 지식도 같은 조건(남의 root claim, Communication/Document)만 허용한다(`PersistentClaimSnapshot`). 새 출처를 더하면 두 검증을 함께 고친다.
- 진실·거짓말·정답·미발견 단서 수를 HUD/노트/세계 어디에도 계산하거나 표시하지 않는다. 노트 증거는 주인공이 읽은 문서만, 소지 여부와 회차 구분으로 표시한다(`JournalWorkspace.Evidence`).
- 가설은 Session journal entry(Kind Hypothesis)다. 알고 있는 정보 2~4개 링크(생성 때 고정)와 플레이어 상태(검토 중/지지/기각)만 가진다. 세계·지식을 바꾸지 않는다. 메모↔가설 종류 변경은 Invalid다.
- NPC view는 `SliceStreamingHost`가 활성 지역의 현재 논리 위치에서 만들고 지역 해제·Host 종료 때 binding 해제 후 제거한다. 말 걸 NPC를 조준하면 `PlayerItemInteraction`이 E를 양보한다.
- 세계 v11(`InvestigationData`), 세션 v4(journal Kind/Status/Links), Main 콘텐츠 v5. 세계 v1~v10·세션 v1~v3 Unsupported·마이그레이션 없음. 새 버전을 올리면 SAVE_T047 사례(이전 버전 전부 + 다음 버전)를 갱신한다.
- 위반 번호 `InvalidInvestigation 61`·`InvestigationOutOfReach 62`·`TestimonyUnavailable 63`, 이벤트 `InvestigationChanged 39`. 기존 번호는 바꾸지 않는다. 대화/읽기 거리 2.5 m·목격 15 m·답하는 시각 07:31은 잠정값이다.

## 7.29 테스트 가게: 돈·근무·구매 (ADR-606)

- 돈은 원 단위 정수(`long`)이며 `RuntimeWorldState.Commerce`만 소유한다. 잔액 = 시작 잔액 + 원장 합이다. 돈을 옮길 때는 두 잔액·원장·(구매면) 소유자를 한 change에서 바꾼다. float를 쓰지 않는다.
- 세계를 바꾸는 경로는 `CommerceService`의 Player Command(`Commerce.StartWork`, `Commerce.Buy`)와 phase 3 state reaction `Commerce.Work`(급여·중단)뿐이다. 정의는 `LoopDefinition.Commerce`(없으면 모두 no-op)이다.
- 점원은 일과의 지정 step을 `Acting`하는 동안에만 가게에 있다. 팔리지 않은 상품은 줍기·염력 대상이 아니다(`ItemNotOwned`). 새 획득 경로를 만들면 같은 검사를 넣는다.
- HUD에는 주인공 잔액만 표시한다. 다른 계좌와 원장을 view에 노출하지 않는다.
- 세계 v12(`CommerceData`), 세션 v4, Main 콘텐츠 v6. 세계 v1~v11 Unsupported·마이그레이션 없음. 위반 번호 64~70, 이벤트 `CommerceChanged 40`. 시간·금액·가격·거리는 모두 잠정값이다.
- Main의 TestFixture ID 예외(7.7절)에 점원 900502·행인 900503·상품 900512를 더했다.
- 골목의 `Shop_Counter`는 `StartRoomSceneBuilder`가 만들고 `TestShopContent.CounterCentre/CounterSize`와 같아야 한다.
- (ADR-607 변경) 점원은 `CommerceDefinition.PostSteps`의 여러 step에 근무하고(Main은 Day 1~7), 급여는 게임일당 한 번이다. 하루 두 번 급여·급여 뒤 시작은 저장 검증에서 거부한다.

## 7.30 테스트 사고·엔딩 기록·개발용 빠른 진행 (ADR-607)

- `Test.Accident`와 `TestEnding.*`는 테스트 내용이다. EVT_010·END_001~012에 섞거나 그 ID로 바꾸지 않는다. 정식 사고·엔딩은 원문 조건이 정해진 뒤 새 ADR로 만든다.
- 엔딩 기록은 `EndingOperations.Record`로만 만든다(주인공·알려진 id·회차당 id 1회). 기록은 회차를 끝내지 않는다. 회차 종료는 기존 사망·재시작 경로뿐이다. 사망 엔딩은 그 사망과 같은 change에 넣는다.
- 이번 회차 기록은 세계(`RuntimeWorldState.Endings`, v13), 끝난 회차 기록은 세션(`SessionRuntime.ExperiencedEndings`, v5)이 가진다. 전환 commit에서만 옮긴다. 예측 sandbox의 기록은 실제 세계·세션에 합치지 않는다.
- 조건부 예정 사건이 취소·만료 때 세계를 바꿔야 하면 `IGatedEventFinishEffect`를 쓰고, 그 효과는 gate의 같은 commit에 들어간다. 서비스는 `LoopRuntime` 생성자에서 등록한다.
- 플레이어 위치 조건은 `ProtagonistWithin`처럼 기록된 `PlayerPose`만 읽는다. Presentation transform을 직접 읽지 않는다.
- 개발용 빠른 진행(F4)은 `GameClock` 배율만 바꾼다. `Time.timeScale`·경계 생략·직접 시각 설정을 쓰지 않는다. 멈춤 시각(Day 2 18:55)을 넘지 않고, 멈출 때 원래 배율로 돌린다. 저장 요청 전에 반드시 멈춘다. 정식 수면·시간 건너뛰기로 쓰지 않는다.
- 세계 v13·세션 v5·Main 콘텐츠 v7. 세계 v1~v12·세션 v1~v4 Unsupported·마이그레이션 없음. 위반 `InvalidEnding 71`·`EndingAlreadyRecorded 72`, 이벤트 `EndingRecorded 41`, 조건 `ProtagonistWithin 5`. 사고 지점 (0,0,-32)·반경 3 m·빠른 진행 1,200배·멈춤 18:55는 잠정값이다.

## 7.31 M4 통합 검증과 직접 플레이 (ADR-608)

- [두 회차 검사](ADR/ADR-608.md)는 `MainScenarioContent`와 실제 파일 저장소를 쓴다. T_016은 수동 저장, 전환 A(종료), C(다음 회차 시작), 생존 후 수동 저장 순서를 확인한다. A에서 재개하면 같은 전환을 완료하고 A를 다시 쓰지 않는다.
- [VerticalSliceTests](../Assets/Tests/EditMode/Loops/VerticalSliceTests.cs)는 EditMode와 headless가 공유한다. [VerticalSlicePlayModeTests](../Assets/Tests/PlayMode/Scenes/VerticalSlicePlayModeTests.cs)는 Bootstrap에서 시작해 게임 입력과 노트 표시를 확인한다. 가속 시 시계에 남은 처리 시간과 확정된 시각을 구분하고, NPC를 조준하기 전에 실제 위치가 반영됐는지 확인한다.
- 정식 사고 해결이나 증거 제출을 포함하지 않는 T_004·T_007은 Reduced로 표시한다. 테스트용 사고·자료로 정식 콘텐츠의 검증을 대체하지 않는다.
- QG_007은 [직접 플레이 기록표](M4Playtest.md)에 자유 플레이와 안내 후 재현을 구분해 기록한다. 자동 검사로는 재미와 반복 의향, 실제 한글 표시와 입력을 판정할 수 없다.

## 7.32 주인공 관찰 범위의 미래 예측 결과 (ADR-609)

- `PredictionSandbox.Predict`는 NPC 사망·내부 원인 key가 있는 개발용 실험 결과다. 플레이 화면·HUD·노트의 공급원으로 쓰지 않는다. 주인공용 계산은 같은 실행 경로의 `PredictForProtagonist`를 쓴다. 관찰자를 임의의 NPC로 지정하는 API를 추가하지 않는다.
- `ProtagonistPredictionResult`와 `PredictedKnowledgeFragment`는 불변 값 사본이다. 새 직접 관찰은 sandbox 주인공의 observer-scoped Reader에서만 얻고, 계산 시작 전에 이미 알고 있던 acquisition은 제외한다. 본인 사망은 시각과 결과만 한 번 반환한다. 원인 key·원거리 NPC 사망·타인의 관찰·미열람 body·private provenance·sandbox claim/observation ID와 live view를 내보내지 않는다.
- 단편의 Classification/Scope는 Predictive, Verification은 Unverified다. 예측 안에서 직접 봤다는 이유로 실제 세계의 DirectObservation으로 바꾸거나 실제 Knowledge에 편입하지 않는다. 별도 예지 노트의 저장·계승은 7.34절을 따른다. 단편이 비었다고 안전·조사 완료로 판정하지 않는다.
- Faulted/Refused에는 단편과 내부 예외 메시지를 반환하지 않는다. 부분 결과는 상태·실제 도달 시각·기존 NoPlayerCommands/NoPhysics/NoRandomStreams 가정을 유지한다. 주인공 결과와 개발용 결과의 Freshness는 같은 출처 검사이며 시간만 달라져도 TimeMoved다.
- ADR-609 단계는 읽기 전용 기반이다. 당시 플레이 가능한 능력은 AB_009뿐이고 세계 v13·세션 v5·Main v7·simulation module v2·file format v1을 유지했다. 실제 발동·초기 효과·UI와 현재 저장 형식은 7.33절을 따른다. 예측 정보의 노트 편입은 7.34절을 따른다.
- `ProtagonistPredictionTests` 24개와 기존 `PredictionSandboxTests` 9개는 headless에 같은 소스로 연결한다. 예측 단편의 내용·시각을 실제 관찰 결과와 대조하고 저장 바이트·시계/receipt/ID/일정·실제 지식과 세션의 불변성을 함께 검사한다.

## 7.33 AB_007 실제 발동·초기 효과·예지 안내 (ADR-610)

- `LoopRuntime`이 `PrecognitionService`와 AB_007 초기 효과를 등록한다. 종이 선택 완료의 기존 Applied 이벤트는 초기 예지 요청이며 직접 사용 횟수에 넣지 않는다. 로드된 완료 상태를 생성자에서 새 요청으로 만들지 않는다. sandbox는 같은 규칙을 등록하되 예지 계산을 재귀 실행하지 않는다.
- 직접 사용은 `Precognition.Activate` Player Command → `PrecognitionOperations` → 기존 Activation store 한 change다. 소유자·선택 완료·능력·살아 있는 actor·유효한 Command를 검사한다. 종료 이유 InstantUse(4)는 일회성 사용 시도의 종료이며 예측 성공 보장이 아니다. 같은 처리 경계 또는 미처리 요청의 중복 사용은 거부한다. 비용/쿨다운을 추가하지 않는 현 상태는 프로토타입 잠정안이다.
- 현재 프레임의 pose/item/hazard checkpoint와 발동 이력 commit을 마친 뒤 safe point에서 `PrecognitionPreviewService`가 주인공용 결과를 계산한다. 결과 생성 후 bookkeeping commit으로 source revision을 바꾸지 않는다. pending Command·노트 pause·streaming 준비 전에는 계산하지 않는다. checkpoint/계산 실패는 일반 안내로만 표시하며 내부 예외를 UI에 전달하지 않는다.
- 예지 UI는 읽기 전용이며 이동/게임 시간을 멈추지 않는다. F 재사용·Esc 안내 닫기, 당시 시각과 최대 10게임분·같은 위치 가정·물리 미계산·부분 결과·실제 미확인·stale를 표시한다. 노트/streaming/재시작 질문 중 입력을 억제한다. 노트의 Close가 pause를 먼저 해제할 수 있으므로 rig의 노트 입력 차단과 복귀 프레임도 함께 검사해 같은 Esc가 예지 안내까지 닫지 않게 한다.
- 결과와 표시 요청은 현재 loop/실행 세대의 임시 상태다. F8/F9·세션 교체·scope 종료에 폐기한다. 적용된 초기 효과와 직접 사용 횟수는 저장한다. 실제 Knowledge·계승 지식으로는 편입하지 않으며 별도 예지 노트·메모/가설 참조는 7.34절을 따른다. 동기 계산 중의 동시 저장은 발생하지 않으므로 저장 검사의 축소 사례는 Reduced로 표시한다.
- ADR-610 당시 세계 v14·Main v8, 세션 v5·simulation module v2·file format v1 유지. 현행 저장 버전은 7.36절을 따른다. 기존 Activation DTO의 Capture/Restore를 재사용하고 새 종료 이유의 actor/target/time/Command/능력을 Validate한다. 세계 v1~v13은 Unsupported·마이그레이션 없음(2026-12-15 승인)이며 SAVE_T047은 이전 전부와 다음 버전을 검사한다. 다른 능력·사건 ID와 패키지/asmdef/장면은 변경하지 않는다.

## 7.34 AB_007 예지 노트·출처 참조·저장·계승 (ADR-611)

- 실제 초기/직접 예지의 허용 단편만 계산 뒤 `JournalWorkspace.RecordPrediction`으로 불변 `PredictionNoteState`에 복사한다. raw sandbox와 실제 Knowledge·NPC 판단/관계·엔딩에는 편입하지 않는다. 빈/실패 결과는 기록하지 않는다.
- J “예지 기록”은 원래 Session/Loop/실행 세대/revision/시각·가정·horizon/도달 시각·상태를 보존하며 언제나 예측/미검증이다. 이전 실행·이전 회차·이전 상태를 구분하고 실제 관찰 후에도 자동 확인하지 않는다.
- 메모 출처·가설 2~4개 링크에 사용할 수 있으며 `JournalSource`의 예지 ID/index로 실제 정보와 구별한다. 가설 지지/기각은 플레이어 판단이다. 복원은 참조의 모든 공개 값이 원본 기록과 일치하는지 검사한다.
- owner thread·활성 scope·safe point에서만 기록/삭제한다. producer와 workspace의 세션/회차를 확인하고 source 중복을 막는다. 삭제한 기록을 예전 preview callback으로 되살리지 않는다. 참조 중 삭제는 거부하고 ID를 재사용하지 않는다.
- 상한은 200건·건당 64개 단편·값 2,000자다. 넘으면 batch 전체를 거부하고 UI로 알린다. 자동 절단/삭제하지 않는다. F5/F8·전환 A/C·다음 회차에서도 원본 기록/참조를 유지하며 실제 회차 종료 뒤의 예측 대상 시각도 허용한다.
- 세션 v6, 이전 세션 v1~v5 Unsupported(사용자 승인). ADR-611 당시 세계 v14·Main v8·simulation module v2·file format v1 유지(현행은 7.40절). DTO/SaveModules 분할/복원·검증을 함께 갱신한다. `PredictionJournalTests`는 같은 소스를 headless에 연결한다. 직접 조작감·한글/IME·Windows는 자동 검사와 구분한다.

## 7.35 AB_008 실제 바람·물리 보고·저장 (ADR-612)

- `LoopRuntime.Aerokinesis`가 초기 효과와 Player/PhysicsAdapter 명령을 등록한다. 선풍기 E의 초기 방사 바람과 F의 전방 돌풍을 구분하며 초기 효과는 사용 횟수에 넣지 않는다. 한 회차 한 능력·기존 ID를 보존한다.
- 잠정값은 전방 6 m/반각 30도/12 N·s, 초기 3.5 m/0.02 N·s, 물체당 속도 변화 상한 6 m/s다. 실제 질량과 거리 감쇠·가림막을 반영하며 유체/재질별 공기 저항 모델을 확정하지 않는다.
- `WindBurstStore`는 pending 1건·최근 32건·건당 최대 64대상을 보관하고 ID를 재사용하지 않는다. owner/선택/사망·방향/위치·현재 binding·실행 scope/중복/보고를 검사한다. 새 세대는 새 WindContext를 쓰고 이전 callback을 거부한다.
- adapter는 해당 PhysicsScene의 자유 동적 ItemView에만 즉시 충격량에 따른 속도 변화를 가한다. collider 중복을 합치고 벽 뒤/held/kinematic/NPC 몸을 직접 밀지 않는다. 대상/검사 buffer가 넘으면 전체를 거부하며 조용히 잘라 적용하지 않는다. 게임 시간 배율로 물리 힘을 곱하지 않는다.
- 적용 보고가 처리되기 전 재적용하지 않는다. 저장은 보고 처리 후 item/hazard의 현재 위치/속도를 checkpoint한다. pending은 로드 후 한 번, 완료는 재생하지 않는다. binding 소실은 중단 보고로 정리하며 교체 view에 힘을 다시 가하지 않는다.
- 실제 적용 현상만 Perception/목격·인과 trace로 연결하고, 실제 충돌은 기존 FallingHazard/Health/일정 경로를 따른다. 힘 적용 자체로 피해/구조 credit/지식/관계를 부여하지 않는다. sandbox pending 바람은 PhysicsUnavailable이며 실제 adapter에 접근하지 않는다.
- J·streaming·재시작 질문 중 입력/물리 적용을 억제하고 HUD에 처리 상태/적용 수·대상 없음·중단을 표시한다. ADR-612 당시 세계 v15·Main v9, 세션 v6·simulation v2·file format v1이다(현행은 7.40절). 기존 승인 정책대로 이전 세계 v1~v14/세션 v1~v5는 Unsupported·변환 없음이다. `AerokinesisTests`는 같은 소스를 headless에 연결하며 실제 물리는 PlayMode에서 검증한다.

## 7.36 AB_001 물체 정지·재개·저장 (ADR-613)

- 정지 여부와 만료는 `TimeStopStore`와 `TimeControlOperations`만 정한다. `TimeStopApplier`는 물체를 고정하고 그때의 위치·속도를 한 번 보고한다. adapter나 UI가 정지를 직접 시작하거나 끝내지 않는다.
- 동시에 하나만 멈춘다. 정지 중 받은 힘은 저장하지 않으며, 재개할 때는 보고된 속도만 되돌린다. 줍기로 끝난 정지는 속도를 되돌리지 않는다.
- 첫 효과(시계 자체의 정지)는 사용 횟수에 넣지 않고 플레이어가 해제할 수 없다.
- AB_001의 활성화는 `TimeControlOperations`로만 끝낸다. `TelekinesisOperations.End`는 이를 거부한다. `FallingHazardService.IsControlled`는 정지한 물체를 조종 중으로 보지 않는다.
- 물체를 움직이는 새 adapter는 `ItemView.IsTimeStopped`인 물체를 움직이거나 정착 완료로 보고하지 않는다.
- 게임 시각은 1초 단위로 진행되므로, 정확한 만료 경계를 검사할 때는 초 사이에서 시작하는 정지를 쓴다.
- 거리 8 m·60초·첫 효과 20초는 잠정값이다. 저장에 만료 시각이 들어가므로 지속 시간을 바꾸면 저장 호환성도 검토한다.
- ADR-613 당시 저장은 세계 v16·Main v10(현행은 7.40절), 세션 v6·simulation v2·file format v1이다. 이전 세계 v1~v15·세션 v1~v5는 변환 없이 거부한다(사용자 승인).

## 7.37 AB_002 투시·윤곽·목격 (ADR-614)

- 투시 여부와 만료는 `XRayVisionStore`와 `XRayOperations`만 정한다. UI는 켜고 끄는 Command만 보낸다.
- 화면의 윤곽(`PlayerXRay`, `XRayProbe`)은 표시일 뿐이다. 윤곽이 보였다는 이유로 지식·증거를 만들지 않는다. 지식은 `InvestigationOperations.CanSee`를 거친 목격만 만든다.
- 윤곽에 이름·문서 내용·진실을 표시하지 않는다. 투시로 문서를 읽거나 잠금·소유를 바꾸지 않는다.
- 거리와 두께 값은 `XRayAbility`에만 둔다. 두께는 시선이 지나는 구간을 합치며 겹친 구간은 한 번만 센다.
- 투시에서 볼 수 있어야 하는 새 NPC 장면은 `SightingDefinition`으로 추가한다. 인식 반경이 크면 투시 없이 문틈으로도 목격되므로 시작 방에서의 시선을 확인한다.
- 그리기를 바꾸면 대상 목록만 검사하지 말고 렌더링 결과(픽셀)로 확인한다.
- 거리 10 m·두께 0.5 m·120초·첫 효과 40초는 잠정값이다. 저장에 만료 시각이 들어가므로 지속 시간을 바꾸면 저장 호환성도 검토한다.
- ADR-614 당시 저장은 세계 v17·Main v11(현행은 7.40절), 세션 v6·simulation v2·file format v1이다. 이전 세계 v1~v16·세션 v1~v5는 변환 없이 거부한다(사용자 승인).

## 7.38 AB_004 기억 탐색 (ADR-615)

- 읽을 수 있는 것은 NPC가 이번 회차에 실제로 남긴 관찰(`ObservationRecord`)뿐이다. 진실 자료, 앞으로의 일정, 도착하지 못한 단계는 근거로 쓰지 않는다.
- 어떤 기억을 줄지는 `MemoryReadingOperations`만 정한다. UI는 조준한 NPC만 보낸다.
- 기억은 `KnowledgeVerification.Recalled`·`KnowledgeChannel.Ability`로 남긴다. 직접 관찰이나 증언으로 바꾸지 않는다. 노트에는 “타인의 기억”으로 표시한다.
- NPC의 지식·관계·일과를 바꾸지 않는다. 읽을 기억이 없거나 거부된 시도는 사용 횟수에 넣지 않는다.
- 문장에 정확한 시각을 쓰지 않는다. 발생 시각은 `MemoryReadingAbility.HazyTime`으로 시간 단위까지만 남긴다.
- 새 기억은 `MemoryDefinition`(NPC, 일과 단계, key, 문장)으로 추가한다. 정의가 없는 단계는 읽을 수 없다.
- 거리 2 m와 한 번에 1개는 잠정값이다.
- ADR-615 당시 저장은 세계 v18·Main v12(현행은 7.40절), 세션 v6·simulation v2·file format v1이다. 이전 세계 v1~v17·세션 v1~v5는 변환 없이 거부한다(사용자 승인).

## 7.39 AB_003 과거 관찰 (ADR-616)

- 잔상의 근거는 NPC가 이번 회차에 그 자리에 실제로 도착한 관찰(`ObservationRecord`)뿐이다. 과거 기록을 고치거나 새로 만들지 않는다.
- 무엇이 보이는지는 `RetrocognitionOperations`만 정한다. UI는 F 입력만 보낸다. 근처에 잔상이 있는지 화면으로 미리 알려 주지 않는다.
- 당사자가 아직 그 자리에 있으면 잔상이 없다.
- 지식은 `KnowledgeVerification.Afterimage`·`KnowledgeChannel.Ability`로 남긴다. 목격(`SightingRecord`)이나 직접 관찰로 만들지 않는다. 노트에는 “과거의 잔상 · 현재 목격 아님”으로 표시한다.
- 문장에 이유·속마음·정확한 시각을 쓰지 않는다. 보이는 사실만 쓴다.
- 화면의 형상(`PlayerRetrocognition`)은 저장된 기록에서 계산한다. collider가 없고, 벽이나 앞의 물체에 가려진다. 그리기를 바꾸면 픽셀로 확인한다.
- `Hidden/Internal-Colored`로 그리는 메시에는 정점 색을 직접 넣는다(`WhiteVertexMesh.CopyOf`, 읽기 가능한 메시만). 없으면 실행 상태에 따라 안 그려질 수 있다. 그리기 검사는 단독 실행만이 아니라 전체 실행에서도 통과해야 한다.
- 새 잔상은 `AfterimageDefinition`(NPC, 일과 단계, key, 문장)으로 추가한다.
- 거리 3 m와 표시 시간 120초(게임 시간)는 잠정값이다.
- ADR-616 당시 저장은 세계 v19·Main v13(현행은 7.40절), 세션 v6·simulation v2·file format v1이다. 이전 세계 v1~v18·세션 v1~v5는 변환 없이 거부한다(사용자 승인).

## 7.40 AB_006 투명화 (ADR-617)

- 투명 여부와 만료는 `InvisibilityStore`와 `InvisibilityOperations`만 정한다. UI는 켜고 끄는 Command만 보낸다.
- 투명화는 시각만 감춘다. 충돌, 위치, 들고 있는 물건, 발소리를 바꾸지 않는다.
- NPC가 주인공을 보는 새 규칙은 `world.Invisibility.IsActiveFor`를 확인한다. 소리로 아는 규칙은 확인하지 않는다.
- 발소리 거리와 속도는 `Footsteps`에만 둔다. NPC가 혼자라고 여기는지는 `InvestigationOperations.NoticesNobody`만 정한다.
- 혼자일 때의 행동은 `SightingDefinition`에 `awareness`(NPC가 주위를 살피는 범위)를 넣어 추가한다. 알아보는 거리는 발소리 거리 이내로 둔다. 다른 NPC가 그 범위에 계속 있으면 아무도 볼 수 없으므로 일과를 확인한다.
- 이 목격은 실제로 본 것이므로 직접 관찰로 남긴다. 문장에 이유나 진실 여부를 쓰지 않는다.
- 거리 3 m·5 m, 0.1 m/s, 120초·첫 효과 40초는 잠정값이다. 저장에 만료 시각이 들어가므로 지속 시간을 바꾸면 저장 호환성도 검토한다.
- ADR-617 당시 저장은 세계 v20·Main v14(현행은 7.41절), 세션 v6·simulation v2·file format v1이다. 이전 세계 v1~v19·세션 v1~v5는 변환 없이 거부한다(사용자 승인).

## 7.41 장치와 AB_005 전자기기 제어 (ADR-618)

- 장치의 스위치·전원·기록은 `DeviceStore`와 `DeviceOperations`만 정한다. `DeviceView`와 UI는 상태를 보여 주고 Command만 보낸다.
- 장치가 켜져 있는지는 `IsOn`이 아니라 `IsWorking`(스위치 + 전원)으로 확인한다. 전원을 끊어도 장치의 스위치 상태는 바꾸지 않는다.
- 차단기는 능력과 무관한 손 조작이다. AB_005로 차단기를 움직이거나, 전원 없는 장치를 쓰게 하지 않는다.
- CCTV는 NPC가 그 장소에 실제로 있고 전원이 들어와 있을 때만 기록한다. 일어나지 않은 일의 기록을 만들지 않는다. 새 기록이 있는지 UI로 미리 알리지 않는다.
- 읽은 기록은 `KnowledgeVerification.DeviceRecord`로 남긴다. 직접 관찰로 바꾸지 않는다. 문장에는 보이는 것만 쓰고 이유나 모순을 쓰지 않는다.
- 새 장치는 `DeviceDefinition`, 새 기록은 `RecordingDefinition`(카메라, NPC, 일과 단계, key, 문장)으로 추가한다. 장치 모형은 `SliceStreamingHost`가 지역과 함께 만들고 없앤다.
- 깜박임은 실제 시간으로 초당 3회를 넘기지 않는다(광과민 안전).
- 거리 8 m·2.5 m, 시야 8 m, 첫 효과 40초는 잠정값이다.
- ADR-618 당시 저장은 세계 v21·Main v15(현행은 7.42절), 세션 v6·simulation v2·file format v1이다. 이전 세계 v1~v20·세션 v1~v5는 변환 없이 거부한다(사용자 승인).

## 7.42 자료 제출과 입증 (ADR-619)

- 제출은 `InvestigationOperations.Submit`·`Report`만 한다. 손에 든 실제 자료와 이번 회차에 직접 들은 증언만 받는다. 목격, 이전 회차의 지식, 능력으로 안 것, 노트 내용은 근거로 받지 않는다.
- 낸 물건은 `ItemPlacement.SubmittedTo(조사원)`이다. 세계에도 손에도 없다. 물건의 위치를 다루는 코드는 `InWorld`·`HeldBy`·`SubmittedTo`를 모두 처리한다. “들고 있지 않으면 바닥에 있다”고 가정하지 않는다.
- 판단은 저장하지 않고 `CaseAssessment.Of`로 제출 기록에서 계산한다. 출처는 자료 수가 아니라 작성자 수로 센다.
- 조사원의 판단은 조사원의 주장이다. 정답이나 확인된 사실로 표시하지 않는다. 제출 전에 자료가 도움이 되는지 알려 주지 않는다.
- 사건은 `CaseDefinition`(조사원, 증언한 NPC, 어긋나는 자료, 필요한 출처 수, 판단 문장)으로 추가한다. 준비한 자료만으로 입증할 수 없는 정의는 거부된다. 능력 없이 얻을 수 있는 자료로 구성한다.
- 저장을 일부러 바꾸는 검사는 바꾼 값 자체가 유효해야 한다. 형식 오류로 거부되면 대조 검사를 확인한 것이 아니다.
- 거리 2.5 m와 출처 2개는 잠정값이다.
- ADR-619 당시 저장은 세계 v22·Main v16이다(현행은 7.43절). 이전 세계 v1~v21·세션 v1~v5는 변환 없이 거부한다(사용자 승인).

## 7.43 대체 자료 (ADR-620)

- 사건의 자료는 필요한 출처 수보다 작성자가 한 명 이상 많게 둔다. 자료 하나를 놓쳐도 능력 없이 입증할 수 있어야 한다.
- 자료를 더하면 `TestMysteryContent`의 문서 정의·사건 목록과 `MainScenarioContent.CreateSpatialItems`를 함께 바꾸고 Main 콘텐츠 버전을 올린다. 위치 정의가 없으면 화면에 나타나지 않는다.
- HUD는 조준한 자료의 이름을 보여 주지 않는다(`[R] 읽기`). 이름은 제출 안내에만 나온다.
- 현행 저장은 세계 v22·Main v17, 세션 v6·simulation v2·file format v1이다. Main v16 이하와 이전 세계 v1~v21·세션 v1~v5는 변환 없이 거부한다(사용자 승인).

## 7.44 추리 보드 (ADR-621)

- 보드는 `JournalWorkspace.TryCompare`가 만든 읽기 전용 결과만 그린다. 세계·지식·노트 기록을 바꾸지 않는다.
- 모순·일치·정답·독립성·남은 단서 수·추천 조합을 계산하거나 표시하지 않는다. 알리는 것은 겹치는 출처뿐이다.
- 시각을 새로 표시할 때는 `BoardTimeKind`를 따른다. 저장된 `OccurrenceTime`을 그대로 보여 주면 “언제인지 알 수 없다”는 기억의 시각이 드러난다.
- 정보를 말하거나 쓴 사람을 콘텐츠에 더하면 `InvestigationDefinition`의 `personNames`에도 이름을 넣는다.
- 새 정보 종류(`KnowledgeVerification`)를 더하면 `BoardCard.KindOf`와 노트의 `VerificationText`를 함께 고친다.
- 보드의 배치는 저장하지 않는다. 저장 버전은 7.43절과 같다.

## 7.45 점프 (ADR-622)

- 점프는 `PlayerMotor.RequestJump`로만 한다. Command를 만들지 않고, 세계에는 몸의 위치와 속도만 기록된다.
- 걷기는 되고 점프는 막아야 하는 화면을 더하면 `FirstPersonPlayerRig.IsAnswering`에 넣는다. 걷기까지 막는 화면은 `IsInputCaptured`로 막힌다.
- 수직 이동은 `PlayerMotorMath.VerticalDisplacement`를 쓴다. 뒤 속도만 곱하면 점프 높이가 프레임 수에 따라 달라진다.
- 땅에 섰는지는 `PlayerMotor.IsGrounded`로 본다. 점프 중 `CharacterController.isGrounded`는 모서리에 스쳐도 참이 된다.
- 몸의 움직임 검사는 `Time.captureDeltaTime`으로 프레임 수를 고정하고 여러 값으로 실행한다. batchmode의 빠른 프레임에서만 통과하는 경우가 있었다.
- 가구 높이를 정할 때 바닥에서 오를 수 있는 한계가 0.55 m임을 고려한다. 높이를 바꾸면 0.5 m 벤치와 0.75 m 책상 검사를 함께 확인한다.
- 점프는 저장 버전을 바꾸지 않았다(현행 버전은 7.47절).

## 7.46 CCTV 기록 카드 (ADR-623)

- 제출할 수 있는 것은 실제 물건뿐이다. AB_005로 읽어 안 것은 여전히 낼 수 없다. 기록물은 `RecordCardDefinition`의 카드 하나이고, 세계 생성 때 빈 카드로 등록한다. 실행 중에 물건을 새로 만들지 않는다.
- 카드에 담긴 claim의 `Speaker`는 사람이 아니라 **CCTV의 EntityId**다. 그래서 판단 규칙이 CCTV를 출처 1개로 센다. Speaker가 장치인 claim은 `DeviceStore.Copies`에 있는 것만 유효하다.
- 같은 `DeviceRecord`라도 AB_005로 읽은 것은 Ability 경로·Speaker가 본인이고, 카드에서 읽은 것은 Document 경로·Speaker가 CCTV다. 둘은 Key와 Value가 같아 보드에서 겹치는 정보로 나온다. 둘을 구분할 때 Key를 쓰지 않는다.
- 복사는 AB_005의 “읽음”을 바꾸지 않고 아무에게도 내용을 가르치지 않는다. 더 오래된 기록으로 되돌릴 수 없다.
- 덮어쓴 기록도 `Copies`에 남긴다. 이미 읽은 사람의 지식이 그 claim을 가리키기 때문이다.
- 사건에 쓸 기록은 `CaseDefinition.ContradictingRecords`에 Key로 적는다. 카드에 담길 수 없는 기록을 적으면 LoopDefinition이 거부한다.
- ADR-623 당시 저장은 세계 v23·Main v18이다(현행은 7.47절). 세션 v6·simulation v2·file format v1은 그대로다. 이전 세계 v1~v22와 Main v17 이하는 변환 없이 거부하고 파일은 지우지 않는다(사용자 승인).

## 7.47 전해 들은 증언 (ADR-624)

- 다른 사람의 증언을 옮기는 말은 `TestimonyDefinition`에 `heardFrom`(원래 말한 NPC)을 적어 추가한다. 옮기는 사람의 말이므로 claim의 `Speaker`는 옮긴 NPC다.
- 옮기는 NPC는 실제로 들은 뒤에만 안다. 전달은 `InvestigationOperations.Relay`만 하고 `InvestigationStore.Relays`에 남는다. 정의에 있다고 해서 NPC가 아는 것으로 처리하지 않는다.
- 증언 1개는 누구에게 몇 번 들었든 1개다. 조사원에게 알릴 말은 `FindStatement`로 고른다(본인에게 들은 말 우선). 전해 들은 말은 자료 출처로 세지 않는다.
- `AvailableUntil`부터는 대답하지 않는다. 대답이 끊기는 증언을 사건에 쓰면, 능력 없이 갈 수 있는 다른 경로를 함께 둔다.
- 화면에는 `PlayerHudReader.HearsayText`의 “○○에게 전해 들음 · 직접 들은 말 아님”을 쓴다. 원래 증언과 함께 보드에 놓으면 같은 정보로 알린다.
- 07:33 뒤에는 플레이어가 말을 걸지 않아도 주민의 증언 기록과 claim이 있다. 증언 기록이 있다는 것만으로 주인공이 들었다고 판단하지 않는다.
- 07:33·12:00과 전달 거리 5 m는 잠정값이다.
- 저장은 세계 **v24**·Main **v19**다. 세션 v6·simulation v2·file format v1은 그대로다. 이전 세계 v1~v23과 Main v18 이하는 변환 없이 거부하고 파일은 지우지 않는다(사용자 승인).

## 7.48 9개 능력 공통 계약과 일반 조사 경로 (ADR-625)

- 능력을 더하거나 바꾸면 `AbilityContractTests`의 `Attempt`(그 능력의 명령)와 `UseWhereItWorks`(성공하는 자리·시각)를 함께 고친다. 9×8 교차 거부, 선택 전 거부, 초기 효과 1회, 저장·다음 회차 초기화를 모두 같은 틀로 본다.
- 어댑터나 HUD가 끝내 주어야 하는 초기 효과(선풍기 첫 바람 보고, 종이 첫 예지 표시)는 테스트에서도 같은 순서로 끝낸다. 끝내지 않은 채 능력이 안 된다고 판단하지 않는다.
- 저장 검사는 capture한 바이트끼리만 비교하지 않는다. capture 자체가 빠뜨리면 양쪽이 똑같이 틀린다. 불러온 뒤 발동 기록(Id·대상·명령·상태·종료 이유)을 직접 비교한다.
- 사건이나 입증 규칙을 바꾸면 `GeneralRouteTests`로 9개 선택 × 증언·전해 들은 말·카드 경로를 모두 돌린다. 어떤 능력을 골라도 능력 없이 입증할 길이 남아야 한다(Handover 16-11).
- cost·cooldown·interrupt는 원문에 공통 정의가 없다. 값을 지어내지 않고 Blocked로 둔다.
- headless 결함 주입 사본을 `rsync -a`로 되돌리면 원본의 수정 시각도 돌아와 이전 주입으로 만든 DLL이 재사용될 수 있다. 주입마다 깨끗한 사본을 `--no-incremental`로 먼저 빌드하고, 주입 없이 통과하는지 확인한 뒤 주입한다.

## 7.49 도시 구역과 위치 조회 (ADR-627)

- 논리 District/Site(`CityDefinition`)와 표현 Region(`RegionDefinition`, streaming)은 따로 둔다. 같은 상자를 쓰더라도 Id를 섞지 않고, Site Id를 Scene 이름이나 Region Id로 쓰지 않는다.
- Site 상자는 모든 축에서 반열림 구간이다(Min 포함, Max 제외). 두 Site가 면을 공유할 수는 있지만 겹치면 안 된다. 경계 처리는 `SliceRegions.At`의 방/골목 경계와 맞춘다.
- `LocationRef`는 정의와 확정된 세계 위치에서 계산하며 세계에 저장하지 않는다. 그래서 구역을 더해도 세계 저장 버전은 바뀌지 않는다. 구역 정의가 세계 상태를 처음 만들게 되면(예: 시설 상태) 그때 저장 버전과 콘텐츠 버전을 다시 판단한다.
- `LoopDefinition`에 city가 있으면 플레이어 시작, 공간 물건, NPC 시작 위치와 일과 목적지가 모두 어떤 Site 안에 있어야 한다. 새 장소에 물건이나 NPC를 두려면 먼저 그 Site를 정의한다. Site 밖이면 추정하지 않고 거부한다.
- 구역 번호와 이름은 GDD 7.3을 따른다. `District.NN` 형식은 잠정이고, 원문에 장소가 없는 8개 구역은 이름만 둔다(Unauthored). 정식 장소·시설을 지어내지 않는다.
- 위치 조회(`LocationQueries`)는 플레이어에게 보이는 정보가 아니다. UI에 구역이나 NPC 위치를 보이려면 Knowledge를 거친다(Handover 16-11: 지도에 모든 NPC 위치를 실시간으로 공개하지 않는다).
- 테스트에서 게임 시간을 진행할 때 `Tick` 한 번은 최대 60초(heartbeat 상한)다. 그 이상은 나눠 부르고 `Simulation.Now`를 확인한다. 능력을 고른 직후 `Tick(0)`을 한 번 더 불러 시계 hold가 풀렸는지도 확인한다.

## 7.50 Site 사이 경로와 streaming 지역 추가 (ADR-628)

- 새 장소를 더할 때는 Site(논리), `SitePortal`(출입 지점), Region(표현), `RegionThreshold`(문 장벽)를 함께 정한다. Region 상자 하나가 여러 Site를 담을 수 있지만 Site 경계와 어긋나면 안 된다. `CityLocationTests`가 Site와 Region 상자를 대조한다.
- 걷는 시간은 `WalkingRoute.EstimateGameDuration(속도, 배율)`로 계산하고, 속도와 배율은 호출하는 쪽이 넘긴다. Domain에서 `MovementSettings`나 `GameClock.DefaultScale`을 참조하지 않는다.
- 경로는 Site 안을 직선으로 본다. Site 안에 벽이나 가구가 있으면 경로가 실제보다 짧다. 그런 Site는 나누거나 portal을 더한다.
- Region을 더하면 기존 streaming 정책 검사의 위치가 새 Region의 preload 거리(8 m) 안에 들어오는지 확인한다. 들어오면 요청 순서가 바뀐다. 검사의 의도를 지키는 위치로 옮기고 ADR에 적는다.
- 장면은 생성기로만 바꾼다. 골목·항구만 다시 만들 때는 `StartRoomSceneBuilder.BuildStreamingEnvironments`를 쓰고, 장면을 추가하면 `BuildSceneList`와 `DevelopmentContent.StartupFor`도 함께 고친다.
- PlayMode에서 실제 키로 걷는 검사는 NPC가 서 있는 자리를 피해서 출발한다. NPC collider(반지름 0.35 m)에 부딪히면 CharacterController가 옆으로 미끄러진다. 테스트 주민은 Day 1 07:10 전과 07:31 이후 거의 계속 (0, −33.5)에 서 있다.

## 7.51 시설: 영업·잠금·출입 허가 분리 (ADR-629)

- 시설의 영업 상태, 문 잠금, 문 열림은 `FacilityStore`에 따로 저장하고, 출입 허가는 저장하지 않고 계산한다(`FacilityOperations.Access`). 한 쪽을 바꾸는 규칙이 다른 쪽을 같이 바꾸지 않게 한다. 영업 시간은 잠금을 움직이지 않고, 문이 열려 있어도 출입 허가가 생기지 않는다.
- 영업 전환은 payload 없는 예정 사건(`Facility.Open`/`Facility.Close`)으로 정확한 시각에 바꾼다. occurrence는 시설 Id·날짜·열림/닫힘으로 정하므로 codec이 필요 없다. 전환은 초기 세계에서 모두 예약하고, `InitialWorldBuilder` 검증의 예약 개수에 포함한다.
- 잠금은 관리인이 실제로 그 단계(Acting)에 문 앞에 있을 때만 바뀌고, 방문 한 번에 한 번만 바뀐다(`LockChangedAt < keeper.StartedAt`). 이 조건이 없으면 플레이어가 안에서 푼 문을 관리인이 같은 단계 동안 계속 다시 잠근다. 관리인의 잠금 시각은 NPC 도착이 확정되는 heartbeat이고, 하루 일과가 진행될수록 몇 초씩 늦어진다. 테스트는 정확한 분이 아니라 `keeper.StartedAt`과 비교한다.
- 시설은 `EntityKind.Facility` entity다. 시설이 있는 정의에는 city가 있어야 하고, 시설의 Site와 출입문 portal이 그 city에 있어야 한다.
- 저장된 영업 상태는 그 회차에서 실제로 실행된 전환 사건과 맞아야 한다. `FacilityService`가 불러올 때 정의와 대조한다. 잠금과 문은 시작이 항상 잠김·닫힘이므로, 바뀐 횟수의 홀짝으로 세계 스냅샷 검증에서 확인한다.
- 문 view(`FacilityDoorView`)는 loop 상태만 보여 준다. 잠금은 그리지 않고, 바깥 안내에도 잠김 여부를 쓰지 않는다. 숨은 잠금은 시도해야 드러난다(Handover 16-8 재구성: "Query는 지각한 affordance만 보여 주고 숨은 잠금 … 유출 금지").
- 안에서는 잠긴 문을 풀 수 있다(갇히지 않게). 이것도 문 Command 하나로 처리하고, 잠금 변경 횟수에 들어간다.

## 7.52 NPC 걸음·생활 정의·LOD (ADR-630)

- city가 있는 정의에서 NPC 걸음은 `WalkingRoute`의 portal을 모서리로 지난다. 모서리는 걸음을 시작할 때 서비스가 계산해 `NpcState.Via`에 담고 세계 스냅샷에 저장한다. 위치는 출발·도착 시각과 모서리에서 계산하며 프레임마다 누적하지 않는다. NPC 위치는 항상 `state.PositionAt(time)`으로 읽고, 직선을 따로 계산하지 않는다.
- 일과 걸음은 모두 경로가 있어야 하고, pace가 있으면 상한보다 빠를 수 없다. 새 NPC를 더하거나 걸음을 바꾸면 `LoopDefinition`이 거부하지 않는지 먼저 본다. 보행 속도와 배율은 콘텐츠 값이며 Domain이 세션 배율이나 플레이어 이동 설정을 읽지 않는다.
- 반복되는 일과는 단계 목록을 손으로 쓰지 말고 생활 정의(`NpcWorkLife` 등)에서 만든다. 생성 결과는 기존 `NpcRoutineDefinition`이라 저장 구조가 바뀌지 않는다. 생성기는 늦은 날·짧은 날처럼 순서가 뒤집히는 경우를 거부하거나 맞춰야 한다.
- NPC LOD는 계산만 한다(`NpcSimulationLod`). 세계·규칙·저장은 LOD를 읽지 않는다. 몸(view)은 SLOD0인 동안에만 있고, 몸을 만들거나 지워도 NPC 상태는 바뀌지 않는다. 플레이어 위치(그래서 load된 지역)만 다른 두 실행이 같은 NPC·시설 결과를 내는지 `SameDay_…` 검사로 확인한다.
- 지역의 binding 수를 세는 PlayMode 검사는 NPC의 집이나 일과가 바뀌면 함께 바뀐다. 메시지에 무엇이 세어지는지 적어 둔다.

## 7.53 계좌·원장·급여 (ADR-631)

- 돈은 계좌(`AccountRecord`: Id·소유자·종류·시작 잔액)에만 있고, 거래(`LedgerTransaction`)로만 움직인다. 거래의 posting은 서로 다른 계좌를 한 번씩 이름 짓고 합이 0이어야 한다. 돈이 생기거나 사라지는 일은 외부(`External`) 계좌를 명시해서만 표현하고, 보통 계좌는 0 아래로 내려가지 않는다. 잔액을 직접 바꾸는 operation을 만들지 않는다.
- 모든 거래에 멱등 키가 있다. 같은 키가 같은 이동으로 다시 오면 아무것도 바꾸지 않고, 다른 이동이면 `LedgerKeyConflict`로 거부한다. 새 거래 종류를 만들 때 키를 무엇으로 할지(Command Id, 날짜, 계약 등) 먼저 정하고 ADR에 적는다. 플레이어 상점: 구매는 `Purchase:Command:{id}`, 급여는 `Wage:TestShop.Job:Day{n}`. NPC 급여: `Payroll:{계약}:Day{n}`.
- 계좌 Id는 회차 안에서 유일하다. 상점 계좌는 `CommerceDefinition.PlayerAccount`·`TillAccount`, 그 밖의 계좌와 고용 계약은 `EconomyDefinition`에 둔다. 소유자는 처음부터 있는 actor나 facility다.
- 고용 급여는 실제 근무 기록(`WorkShift`)에서 나온다. 근무 기록이 없는 날은 의무를 만들지 않고, 돈이 모자라면 거래 없이 의무가 미지급으로 남는다. 의무는 오래된 것부터 갚는다. 날짜만 지났다고 돈을 만들지 않는다.
- 세계 저장 검사는 원장 전체를 처음 잔액부터 다시 계산해 잔액·상품 소유·근무·의무와 대조한다. 정의에 따른 금액·계좌·계약 대조는 서비스 생성자(`CommerceService`·`PayrollService`)가 한다. 원장 형식을 바꾸면 두 곳을 함께 고친다.
- 같은 원장에 NPC 급여가 섞이므로, 플레이어 거래만 세는 검사는 종류(`LedgerKind`)로 걸러야 한다.

## 7.54 범죄·신고·경찰 (ADR-632)

- 실제 범죄(`CrimeRecord`), 목격(`CrimeWitnessRecord`), 신고(지연 메시지), 경찰 사건(`PoliceCase`), 출동(`DispatchRecord`)은 따로 기록한다. 경찰의 판단이나 행동으로 실제 범죄의 행위자·시각을 바꾸지 않는다. 경찰은 받은 신고와 자기 눈으로 본 것만 안다. 전역 수배·선악 점수를 만들지 않는다.
- 목격·신고는 실제 위치와 상태(살아 있음·의식)에서 나온다. 아무도 보지 않은 범죄는 신고되지 않는다. 신고는 기존 `Communication` 메시지로 보내고 읽는다. 새 전달 경로를 만들지 않는다.
- 출동하는 NPC는 `NpcRoutineStatus.Responding`이고 `NpcRoutineService`가 아니라 `CrimeService`가 움직인다. 돌아오면 떠났던 근무 단계를 원래 시각 그대로 잇는다(일과 검사가 그대로 통한다). NPC 상태를 새로 늘리면 일과 검사·저장 검사에서 함께 다룬다.
- 체포·구금·벌금은 7.55(ADR-633)를 따른다. 재판·수감은 아직 없다.

## 7.55 체포·구금·벌금 (ADR-633)

- 경찰은 받은 신고가 이름 지은 용의자를 자기 눈으로 본 뒤에만 체포한다. 주장·초능력 정보·실제 범죄 기록만으로 체포하지 않는다. 추격·수배를 만들 때는 새 ADR로 한다.
- 체포는 한 change다: 벌금 거래(지갑이 모자라면 거래 없이 미납 기록, 잔액을 음수로 만들지 않음), 구금 기록, 플레이어 이동, 사건 상태, 순경의 귀환. 일부만 반영되는 경로를 만들지 않는다.
- 세계가 플레이어 위치를 바꿀 때는 `PlayerPoseOperations.Relocate`만 쓴다. Presentation은 `Relocations` 변화를 보고 rig를 옮긴다. rig 위치를 MonoBehaviour에서 직접 정해 세계를 앞지르지 않는다.
- 버스에 탄 사람은 체포하지 않는다(ADR-634).
- 구금·석방은 회차를 끝내지 않는다. 새 회차는 초기 법적 상태(구금·벌금 없음)로 시작한다.
- NPC가 사람에게 다가가는 이동은 그 사람 자리에 겹치지 않게 앞에서 멈춘다(몸끼리 밀림 방지).

## 7.56 교통: 버스 (ADR-634)

- 버스의 위치는 시각표와 게임 시각에서 계산한다(`TransitDefinition.BusAt`). 위치를 저장하거나 MonoBehaviour가 정하지 않는다. 지연·도로 통제처럼 시각표와 달라지는 상태가 생기면 새 ADR로 상태와 저장을 정한다.
- 화면의 버스는 `TransitService.ShownBusPosition`으로 매 프레임 그린다(ADR-638). 이 값은 최대 1 heartbeat 앞서므로 규칙에는 쓰지 않는다.
- 탑승은 한 change다: 요금 거래(`Fare:Ride{n}`), 탑승 기록(`RideRecord`), 좌석으로 옮기기. 요금이 모자라면 아무것도 바뀌지 않는다.
- 탑승 중에는 세계가 승객을 옮긴다(`PlayerPoseOperations.Carry`). 몸의 관측은 시선만 바꾼다. 도착은 정확한 도착 시각에 `Relocate`로 정류장에 세운다. rig는 버스 view를 따라가기만 한다.
- 플레이어를 옮기는 새 규칙을 만들면 이동 횟수(`Relocations`)를 `TransitSnapshots.Validate`의 합(구금 + 승하차)에 더한다.
- 빠르게 이동하는 경우 도착지 Region은 출발할 때부터 pin한다(`SliceStreamingHost`). 8 m 앞 preload에만 기대지 않는다.
- 정류장끼리는 걸어서도 이어져야 한다(`LoopDefinition`이 검사). 돈이 없어 갇히는 배치를 만들지 않는다.

## 7.57 부하 측정과 통합 검증 (ADR-636)

- 속도 측정은 검사 결과를 실패로 만들지 않는다. 논리는 `Tools/Headless/PastFuture.Load.Headless`(Release), 화면은 `[Explicit]`인 `FrameLoadMeasurements`로 재고 장비·빌드·해상도를 함께 적는다.
- 화면 측정은 Player 창을 앞에 두고, `unfocusedFrames`가 0인 실행만 쓴다. 다른 무거운 실행과 동시에 재지 않는다.
- M6 시스템(돈·범죄·교통·NPC·저장)을 바꾸면 `CityIntegrationTests`를 함께 본다. 하루의 사건을 늘리면 이 검사의 하루에도 넣는다.

## 7.58 정식 콘텐츠 표와 장면을 기다리는 검사 (ADR-640, ADR-641)

- 정식 증거·미스터리·엔딩의 원문 행은 `MainScenarioCase`에 있고 `Docs/Handover.md`의 표와 같아야 한다. 정답이 들어 있으므로 `internal`을 유지한다. 원문에 없는 내용은 이 표에 넣지 않는다.
- PlayMode 검사는 장면 로딩을 프레임 수로 기다리지 않는다. 실제 시간으로 기다리고, 시간이 다 되면 그 자리에서 실패한다. 로딩 전후의 게임 시각이 같다고 가정하지 않는다.
- `CommerceStore`의 근무 목록을 바꿀 때는 계약별 색인을 함께 맞춘다.

## 7.59 물건 하나의 여러 기록과 정식 증거 문장 (ADR-642)

- 정식 증거의 본문은 사용자가 확정한 문장만 쓴다. 시작 방의 것은 `StartRoomRecordsContent`에 있고, 주인공이 알 수 없는 내용(정답)을 넣지 않는다.
- 한 물건에 기록이 여러 개면 증거 ID로 고른다. 이름·질량을 같게 하고 제출할 수 없게 한다. 저장된 자료는 물건이 아니라 물건과 증거 ID로 찾는다.
- 주인공이 작성자인 자료는 회차 전 기록뿐이며, 그 물건에서 읽어야만 안다.
- 능력을 고르는 동안에는 읽기만 되고 줍기는 되지 않는다.

## 7.60 정식 장소와 인물의 일과 (ADR-643)

- 정식 장소의 ID는 `Site.Test.`로 시작하지 않는다. 장소 하나는 지역 하나 안에 들어가야 한다.
- 문을 관리하지 않는 인물의 일과는 `NpcDailyLife`로 만든다. 시각을 손으로 계산하지 않는다.
- NPC는 경유점 사이를 직선으로 걷고 벽을 모른다. 경유점은 벽 면이 아니라 1 m 이상 안쪽에 두고, 가구를 걸음 밖에 둔다. `WestCityPlayModeTests`가 실제 장면에서 확인한다.
- 같은 길을 같은 시각에 걷는 인물은 몸이 겹치지 않게 집과 목적지를 정한다.
- 길을 더하면 기존 인물의 최단 경로가 바뀌지 않는지 확인한다.
- 원문에 없는 관계(예: 이준호가 주인공의 동료인지)는 적지 않는다.

## 7.61 정식 가게 (ADR-644)

- 주인이 문을 여는 가게는 `NpcWorkLife`와 `FacilityDefinition`으로 만든다. 정식 시설의 ID는 201부터 쓰고 테스트 번호를 쓰지 않는다.
- 문은 가게의 서쪽 벽에 둔다. `FacilityDoorView`는 z 방향 벽의 문만 그리고 동쪽(+x)으로 연다.
- 지역 상자는 서로 겹치지 않게 나눈다. ㄱ자로 이어지는 길은 지역을 나눈다.
- 시설은 여러 개다. 검사에서 목록의 첫 번째를 창고로 가정하지 말고 ID로 찾는다.

## 7.62 날마다 다른 일과 (ADR-645)

- 특정한 날만 다른 인물은 `NpcDailyLife`의 `otherDays`에 그날의 머무를 곳을 모두 적는다. 단계 번호는 `StepOn(day, stay)`로 구한다.
- 두 인물이 같은 시각에 같은 문으로 들어가지 않게 도착을 몇 분 벌린다.
- 일과·장소의 이름에는 겉으로 보이는 활동만 쓴다. 인물의 비밀이나 정답을 데이터 이름에도 적지 않는다.

## 7.63 정식 사건의 연락과 숨은 인물 (ADR-648)

- 인물이 다른 인물에게 보내는 소식은 `EventMessage`로 만든다. 받는 사람은 읽은 뒤에만 안다. 주인공에게 보내는 메시지는 만들지 않는다.
- 받지 않은 전화는 메시지로 만들지 않는다. `EventMemory`의 역할로 건 사람에게만 기억을 남긴다.
- 연락이 닿는지는 `EventConditionDefinition.Unreachable`로 계산한다. 따로 저장하거나 표시하지 않는다.
- 숨은 인물은 투시(10 m, 두께 0.5 m)로도 보이지 않는 자리에 둔다. 닫힌 건물이라도 벽이 얇으면 윤곽이 보인다. 실제 장면에서 PlayMode로 확인한다.

## 7.64 달리는 차와 정식 엔딩 기록 (ADR-649)

- 달리는 차는 `VehicleRunDefinition`으로 만든다. 위치는 출발 사건이 일어났는지와 게임 시각으로 계산하고 저장하지 않는다. 화면의 차(`CarView`)는 이 위치를 보여 주기만 한다.
- 차에 치였는지는 `EventConditionDefinition.Struck`이 규칙으로 정한다. Unity 충돌로 정하지 않는다. 달리는 동안 화면의 차에는 collider가 없다.
- 차도로 바로 나가는 문이나 지점을 새로 만들지 않는다. 지름길이 되어 다른 인물의 경로가 바뀐다.
- 정식 엔딩은 조건이 원문이나 승인된 ADR로 정해진 것만 `EndingCatalog`에 더한다. 지금은 END_001뿐이고 원인은 EVT_010이어야 한다. 저장을 불러올 때도 확인한다.
- 본편에는 테스트 사고가 없다. 테스트 엔딩의 규칙은 `TestAccidentLoop`로 검사한다.

## 7.65 없어지는 자료와 작성자 없는 자료 (ADR-650)

- 자료를 없애는 사건은 `EventConditionPolicy`의 `destroys`로 만든다. 첫 번째 참여자(NPC)가 없앤다. 없어진 물건은 `ItemPlacement.Destroyed`이고 그 회차에는 돌아오지 않는다. “제출함”을 빌려 쓰지 않는다.
- 없어진 물건의 목록은 그것을 없앤 사건의 결과와 같아야 한다. 저장을 불러올 때 `ConditionalEventService`가 확인한다.
- 물건이 제자리에 있는지는 `EventConditionDefinition.ItemMissing`으로 본다. 손에 든 물건은 그 장소 안에 서 있어도 제자리에 있는 것이 아니다.
- 누가 썼는지 단정하지 않을 자료는 `Author`를 `EntityId.None`으로 둔다. 출처는 그 자료 자신이 된다.
- 읽지 않은 자료가 없어진 것은 HUD, 노트, 보드에 알리지 않는다.
- 의료 구역 장면만 다시 만들 때는 `StartRoomSceneBuilder.BuildMedicalScene`을 쓴다.

## 7.66 대화 주제와 보관하는 물건 (ADR-651)

- 정식 인물의 대화는 `DialogueTopicDefinition`으로 만든다. 한 사람에게 최대 4개이고, 증언(`TestimonyDefinition`)이 있는 인물이나 조사원에게는 만들 수 없다.
- 고를 수 있는지는 `InvestigationOperations.CanAsk` 한 곳에서 판단한다. 아는 것은 이전 회차의 기억도 되지만, 보여 주기는 지금 손에 든 물건만 된다.
- 상대가 들은 것과 본 것은 그 인물의 지식으로 남는다. 상대는 이전 회차의 대화를 모른다.
- 대답에 인물의 이름을 쓰지 않는다. 플레이어가 아직 모르는 이름은 `personNames`에도 넣지 않고 “서점 주인”처럼 적는다.
- 인물이 보관하는 물건은 `ItemPlacement.KeptBy`다. 화면에 없고, 주제의 `puts`로만 내려놓는다. 저장을 불러올 때 대화 기록과 맞는지 확인한다.

## 7.67 증인에게 보여 주는 증거와 미결정 사실 (ADR-652)

- 이현의 사망 경위와 책임자는 미결정이다(GDD 3.1, 17.1). 자료와 대답에 정해진 것처럼 쓰지 않는다. 산의 자료에 책임자의 이름이 들어가면 `MountainCluesTests`가 실패한다.
- 닫힌 건물을 열 때는 장소(`SiteDefinition`), 1 m 밖의 출입 지점, 장면의 벽을 함께 바꾼다.

## 7.68 대화 주제의 수와 보관하는 물건 (ADR-653)

- 한 사람의 주제는 최대 8개다(`InvestigationDefinition.MaxTopicsPerNpc`). 늘리려면 `PastFutureControls.inputactions`의 `Choice` 키를 같은 수만큼 더하고 대화 칸이 넘치지 않는지 그림으로 본다.
- 한 사람이 물건을 여러 개 보관할 수 있다. 물건마다 내려놓는 주제는 하나이고, 내려놓을 자리가 서로 겹치지 않게 한다.
- 강태석은 의심만 한다(GDD 4.4). 그가 신원 조작이나 사망 경위를 아는 것처럼 쓰지 않는다.

## 7.69 가문 사람들이 아는 것 (ADR-654)

- 백서진은 아이의 죽음과 신원 조작을 모르고 불법 거래도 일부만 안다(GDD 4.4). 아는 것처럼 쓰지 않는다. 성별은 정해지지 않았으므로 드러내지 않는다.
- 거래를 이끈 사람은 자료에 적지 않는다. 책임자나 사람의 이름이 들어가면 `FamilyBusinessTests`가 실패한다.
- 저택의 거실에 가구를 더할 때는 세 사람이 서는 자리 (-509, 10), (-509, 6), (-511, 8)과 출입구 사이를 비워 둔다. EVT_005와 EVT_007이 여기서 일어난다.

## 8. Windows 빌드 (ADR-571)

- Mac에서는 Windows **Mono** Development Build만 만든다. Windows IL2CPP는 Windows 호스트가 필요하다.
- 필요 모듈: Unity 6000.3.29f1 Windows Build Support (Mono) (`unity install-modules --editor-version 6000.3.29f1 -m windows-mono`)
- 실행 (Editor를 닫고 실행. Editor가 열려 있으면 메뉴 PastFuture/Build/Windows Development Build). 출력은 `Builds/Windows/`이며 Git에서 제외된다:

```bash
"/Applications/Unity/Hub/Editor/6000.3.29f1/Unity.app/Contents/MacOS/Unity" -batchmode -nographics -quit -projectPath /Users/yujin/Projects/PastFuture -buildTarget StandaloneWindows64 -executeMethod PastFuture.Editor.Build.BuildWindows.Run -logFile TestResults/build-windows.log
```

- 빌드가 실패하면 exit 1이다. 보고할 때는 로그의 `[PastFuture.Editor.Build] Windows build ...` 줄과 exit code를 적는다.
- 빌드 뒤 `git status`를 확인한다. Unity가 `ProjectSettings/*.asset`이나 URP 설정 asset을 다시 저장할 수 있으며, 검토 없이 커밋하지 않는다.
- Mac에서 빌드가 성공한 것은 Windows에서 실행된다는 근거가 아니다. 실제 실행은 Windows 장비에서 따로 확인한다 (UNITY_T049).
