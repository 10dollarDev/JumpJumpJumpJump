# JumpJumpJumpJump 공용 기능 분석

> **네 색이 모두 필요한 스테이지의 2·3인 처리** — 점프 입력은 `PlayerColorAssignment`가 참가자와 키(Space·F)를 네 색에 연결합니다. 방 옵션 `Color Pick`을 켜면 시작할 때 누른 순서대로 색을 정합니다. 옵션을 꺼도 `ITwoPlayerJumpTest`를 구현한 스테이지(새 C-1~C-4, C-1(이전), C-3(이전))는 2·3인 방에서 점프권 4개로 시작하고 색을 자동으로 나눕니다. 2인은 1P가 Space 빨강·F 노랑, 2P가 Space 파랑·F 초록이고, 3인은 1P가 Space 빨강·F 초록, 2P가 Space 파랑, 3P가 Space 노랑입니다. 4인은 각자 Space만 씁니다. 화면 안내는 `LocalKeyHint`가 실제 배정에서 만듭니다. 발신자와 키 권한은 호스트가 검사합니다.

> **사용 범위** 2026-12-28 제공된 정적 분석본. 아래 17개 씬은 분석 당시의 기록이다. 신규 스테이지 제작 기준은 루트 AGENTS.md를 따른다. 기존 인원별 분배는 구현 이력이며 현재 기획은 4인 전용이다. 기존 C-1~4 설명은 개편 전 기준이다.
>
> **C-1 개편 시 확인** 오답은 권한 소모 없이 질문 유지, 정답은 공용 점프 1회 소비 후 회상 진입. 회상 도중 R 또는 실패 시 해당 회상 처음으로 돌아가고 이전 회상 완료 기록은 유지한다. 응답자만 0개인 시작 잔량을 복원한다. RestartStageSection의 실제 복원 범위와 슬롯별 차감 전 검증 경로를 확인한다. CoursePhysics.Bind의 허용 콜백 자체는 슬롯 인수를 받지 않으므로 호출부까지 확인한다. 이 내용은 요구사항이며 구현 완료 기록이 아니다.

**Chapter C의 신규 스테이지는 기존 캐릭터 이동, 점프, 점프권, 멀티플레이 입력, HUD를 재사용하고 스테이지 기믹만 추가할 수 있습니다.** 현재 C-1~C-4도 모두 이 구조입니다. 네 씬의 기본 점프 수치는 같지만, 경사 접지, 점프 재입력 제한, 강제 이동, 자동 반동이 달라 구간별 조작감에는 차이가 있습니다.

정식 17개 스테이지가 모두 `SharedCharacter.prefab`을 참조하지만, **실제 입력으로 `PlayerJump`를 실행하는 스테이지는 13개**입니다. 그중 11개는 프리팹의 기본 점프 수치를 쓰고, B-1과 B-4는 씬에서 별도 수치를 적용합니다. A-4는 자체 점프 물리, B-2는 중력 반전, B-3은 장치 발사, B-5는 퀴즈 입력을 사용합니다.

분석 범위는 `StageCatalog`와 `EditorBuildSettings`에 등록된 Chapter 1, A, B, C의 17개 스테이지입니다. Chapter D는 카탈로그에 등록되어 있고 스테이지가 0개입니다. `Farm_Four_Floors_PreviewRoom`은 별도 카탈로그로 C01_S04를 여는 테스트 로비입니다. `Stage01_01.unity`는 플레이어와 낙사 로직이 연결되지 않은 블록아웃이며, 미등록 바이너리 복구 씬은 정식 스테이지 집계에서 제외했습니다. Unity를 실행하지 않고 C# 실행 경로, 씬·프리팹 직렬화 값, 런타임 덮어쓰기를 대조했습니다. 아래 가속도는 설정에서 계산한 값이며 실제 플레이 계측값은 아닙니다. [StageCatalog.asset](../Assets/4.Resources/StageCatalog.asset) · [EditorBuildSettings.asset](../ProjectSettings/EditorBuildSettings.asset) · [Farm Four Floors 프리뷰 카탈로그](../Assets/1.Scenes/Network/FarmFourFloors/Farm_Four_Floors_PreviewCatalog.asset)

## 1. 공용 스크립트와 작동 구조

| 기능 | 공용 스크립트와 실제 동작 |
| --- | --- |
| 이동·방향 전환 | `PlayerMove`가 호스트 물리 틱마다 가로 속도를 유지합니다. 진행 방향 앞쪽의 벽 접촉에서 방향을 뒤집습니다. 스테이지는 `SetCourseTravel`로 방향과 속도 배율을 지정할 수 있고, 경사 추종이나 방향 제어 위임도 사용할 수 있습니다. |
| 점프·가변 점프·연속 점프 | `PlayerJump`가 세로 속도를 초기 점프 속도로 설정합니다. `JumpHold`는 마지막으로 승인된 점프의 입력 슬롯을 보관합니다. 상승 중 그 슬롯이 Space를 놓거나 최대 홀드 시간에 도달하면 상승 속도를 줄입니다. 착지 전에는 이전 점프 또는 `Bounce`로 시작된 체공 상태에서 추가 점프가 가능합니다. 발판에서 걸어 떨어지기만 한 경우는 공중 점프 조건을 충족하지 않습니다. |
| 점프권 소비·회복 | `JumpPermissionManager`가 호스트에서 승인과 차감을 처리합니다. 팀 총 4개를 2인 `2/2`, 3인 `2/1/1`, 4인 `1/1/1/1`로 배분합니다. B-1·B-4는 조작 담당을 배분에서 제외합니다. 일반 경로는 유효한 슬롯·잔량·점프 가능 상태를 확인해 승인된 동작에만 1개를 소비하며 기본적으로 렌더 프레임당 한 번 승인합니다. 착지는 체공 상태를 해제하고, 회복은 픽업·기믹·재시작에서 처리합니다. |
| 지형 충돌·피격 | `Rigidbody2D`와 물리 Collider가 지형을 처리합니다. `PlayerJump.IsGrounded()`는 활성 비트리거 접점, 지면 레이어 마스크, `normal.y > 0.5`를 검사하고 기본적으로 상승 중 접점을 제외합니다. 원형 프리팹 경로에서는 자식 `Terrain Collider`가 지형을 맡고 루트 원형 Trigger가 피격·공용 픽업을 맡습니다. 루트 원형을 제거한 씬은 활성 비트리거 Box를 사용합니다. `StageOutcomeTrigger`는 접촉 진입과 유지에서 실패·클리어를 요청합니다. |
| 입력·멀티플레이 | `SharedCharacterNetworkController`가 각 PC의 `Keyboard.current`에서 Space 누름·해제를 읽어 호스트 RPC로 보냅니다. `SharedJumpInputGate`가 실제 발신자, 참가 슬롯, 입력 순번, 유효 구간과 중복 누름을 검사합니다. 이후 공용 점프, 역할 조작 또는 스테이지 입력으로 전달합니다. 캐릭터 위치는 `NetworkTransform`·`NetworkRigidbody2D`, 잔량·가능 상태·진행 단계와 특수 기믹 상태는 `NetworkVariable` 등으로 동기화합니다. |
| 점프권 HUD | `JumpPermissionHud`가 `JumpPermissionManager.JumpStateChanged`를 구독해 슬롯별 상한·잔량과 호스트의 점프 가능 상태를 표시합니다. B-2에서는 같은 HUD가 반전권과 반전 가능 상태를 표시하고, B-3에서는 점프 가능 상태가 항상 꺼집니다. B-5는 퀴즈 전용 HUD를 사용합니다. |
| 카메라 | `StageCameraFollow`가 대상 위치의 축별 추적과 오프셋을 처리합니다. 내부 `Tracking`은 C-1·C-2의 보간 추적에 쓰입니다. `StageCameraBounds`는 씬별 화면 범위, 높이 추적, 낙사 시 카메라 고정과 시각 연출을 처리합니다. |
| 사망·재시작·체크포인트 | `SharedCharacterNetworkController`가 실패를 확정하고 `Retrying`을 거쳐 시작 위치와 방향, 물리, 점프권, 픽업을 초기화합니다. `IStageRules.ResetForAttempt()` 또는 `StageStateChanged`로 기믹도 초기화할 수 있습니다. 공용 구간 재배치 API인 `RestartStageSection`은 A-3에서 사용합니다. 정식 17개 씬에서 사망 후 마지막 체크포인트로 돌아가는 공용 저장·복원 흐름은 확인되지 않았습니다. |
| 스테이지 진입·클리어 | `StageSelectionMenuController`와 `StageCatalog`가 선택·해금·씬을 연결하고 `NgoRoomConnection`이 참가자 전원을 로드합니다. 공용 캐릭터 컨트롤러는 로딩과 참가자 상태를 확인한 뒤 플레이를 열고, 클리어를 각 PC의 `StageProgressStore`에 기록합니다. 이후 같은 챕터의 다음 스테이지 또는 선택 화면으로 이동합니다. |
| 사운드 | 자동 생성되는 `AudioManager`가 `GameAudioCatalog`, `StageCatalog`, `JumpSoundSet`, `StageAudioProfile`을 읽어 BGM과 효과음을 재생합니다. 승인된 점프·기믹은 `JumpPermissionManager`가 RPC로 전파합니다. Chapter B는 스테이지별 오디오 프로필을 연결하고, C-2 늑대 발소리와 C-4 수레 이동음은 전용 상태를 공용 루프 API에 전달합니다. |

[PlayerMove.cs](../Assets/2.Scripts/Common/Player/PlayerMove.cs) · [PlayerJump.cs](../Assets/2.Scripts/Common/Player/PlayerJump.cs) · [JumpPermissionManager.cs (line 184)](../Assets/2.Scripts/Common/Player/JumpPermissionManager.cs) · [JumpPermissionPickup.cs (line 76)](../Assets/2.Scripts/Common/Player/JumpPermissionPickup.cs) · [SharedCharacterNetworkController.cs (line 220)](../Assets/2.Scripts/Common/Gameplay/SharedCharacterNetworkController.cs) · [StageRules.cs](../Assets/2.Scripts/Common/Gameplay/StageRules.cs) · [AudioManager.cs](../Assets/2.Scripts/Common/Audio/AudioManager.cs)

## 2. 전체 스테이지별 공용 기능 사용 현황

17개 모두 공용 방·입력 전송·진행 상태·사운드 재생 경로를 사용합니다. 아래 표는 그 위에서 **실제 이동·점프를 누가 결정하는지**, 그리고 씬별로 어떤 판정·표시가 추가되는지를 구분합니다.

| 스테이지 | 이동·점프 | 점프권·HUD | 지형·피격·실패·클리어 | 카메라 |
| --- | --- | --- | --- | --- |
| **1-1** `C01_S01` | 공용 이동·점프, 씬의 Box 사용 | 공용 개인·팀 픽업과 HUD | Unity 지형, 공용 가시·낙사·골 Trigger | 공용 Follow + Bounds |
| **1-2** `C01_S02` | 공용 이동·점프, 원형 분리 | 공용 개인·팀 픽업과 HUD | Unity 지형, 공용 골 Trigger. 별도 낙사 Trigger 연결 없음 | 공용 세로 Follow + Bounds |
| **1-3** `C01_S03` | 공용 이동·점프, 씬의 Box 사용 | 공용 개인 픽업과 HUD | Unity 지형, 공용 낙사·골 Trigger | 공용 Bounds의 전방 오프셋·높이 추적 |
| **1-4** `C01_S04` | 공용 이동·점프, 원형 분리 | 공용 픽업·HUD, 층 착지·턴 구간 회복 제어 추가 | 공용 가시·낙사·골 Trigger + `FarmFourFloorsCourse` 발사체 판정  | 전용 `StageDirectionCamera` + 공용 Bounds |
| **A-1** `CA_S01_Parcel` | 공용 점프, `ParcelLoadingCourse`가 복귀 방향·속도 제어 | 공용 잔량·HUD, 기믹에서 팀 회복 | Unity 지형 + 전용 상자 투척·충돌·적재·결승선 판정 | 고정 씬 카메라 |
| **A-2** `CA_S02_Burger` | 공용 이동·점프, 주문 대기 중 일시 정지 | 공용 잔량·HUD, 주문 제출 구간 팀 회복 | 전용 재료 발판·제출·낙사·시간·출구 판정, 결과는 공용 처리 | `BurgerKitchenPresentation` 가로 추적 + 공용 Bounds 낙사 처리 |
| **A-3** `CA_S03_WindowCleaning`  | 공용 점프, 벽에서 X 위치 고정 및 창 전환 시 강제 재배치 | 공용 잔량·HUD, 전용 얼룩·회복 판정 | 전용 창별 청소·시간 판정, 구간 재배치는 공용 API | 고정 씬 카메라 |
| **A-4** `CA_S04_Conveyor` | `ConveyorCourse`·`ConveyorStage` 자체 120Hz 이동·점프 | 전용 잔량 소비·회복을 공용 매니저에 게시, 공용 HUD | 전용 화물 상단·옆면·출구선·시간 판정, 결과는 공용 처리 | 고정 씬 카메라 |
| **B-1** `CB_S01_Shutter` | 공용 이동·점프에 씬 수치 적용, 담당자는 셔터 전환 | 공용 역할별 배분·픽업·HUD + `LabRoleHud` | `LabShutterStage`가 셔터·가시·층 통과·출구 판정, 닫히는 셔터에서 위치 보정 | 공용 Follow + Bounds |
| **B-2** `CB_S02_GravityRelay` | `LabGravityStage`가 가로 속도·중력 방향·스프링 제어 | 공용 잔량으로 반전권 소비, 공용 픽업·HUD | Unity 바닥·천장 접촉 + 전용 가시·레이저·톱·투사체·게이트·출구 판정 | 공용 Follow + Bounds |
| **B-3** `CB_S03_ColorLink` | `LabColorLinkStage` 자체 120Hz 이동·발사, Space는 색상 전환 | 색상 전환에 점프권 소비 없음, 공용 HUD의 점프 가능 상태는 꺼짐 | 전용 발판·벽·리프트·스프링·제트·가시·출구 판정 | 공용 Follow + Bounds |
| **B-4** `CB_S04_RotationChamber` | 공용 점프에 씬 수치 적용, 이동 방향과 벽 회전은 `LabRotationChamberStage`가 결정 | 공용 역할별 배분·팀 픽업·HUD + `LabRoleHud`, 보스 피격 시 회복 | Unity 일방통행 발판 + 전용 버튼·전선·레이저·보스 판정 | `LabRoleHud`가 전투실 화면 크기 보정 |
| **B-5** `CB_S05_BrainTest` | 캐릭터 고정, `LabBrainTestStage`가 Space를 답안으로 처리 | 점프권 소비 없음, `BrainTestConsole`의 `LabBrainTestHud` | 전용 문제·정오답·라운드 재도전, 최종 통과는 공용 클리어 | 고정 카메라와 전용 퀴즈 UI |
| **C-1(이전)** `CC_S01_RiddleDungeon` | 공용 이동·점프 + 경사 접지·NPC 연출 제어 | 공용 소비·HUD, 던전 상태에서 공용 회복 호출 | Unity 지형 + `C1DungeonRun`의 대사·화살·문·함정·결과 판정 | 전용 초점 계산 + 공용 `Tracking` |
| **C-2(이전)** `CC_S02_WolfPatrol` | 공용 이동·점프 + 계단 구간 강제 이동 | 공용 소비·HUD, 전용 수집 조건에서 공용 픽업 헬퍼 호출 | Unity 지형 + `C2RedesignedRun`의 늑대·다리·낙사·출구 판정 | 전용 초점 계산 + 공용 `Tracking`·Bounds |
| **C-3(이전)** `CC_S03_RisingLava` | 공용 이동·점프 + 부하 밟기 반동. 벽 방향 전환만 `C3RaidRun`이 처리 | 공용 소비·HUD, 맵 전환 때 `PublishStageBalances`, 회복 과일·속성 발판에서 `RecoverMissing` | Unity 지형 + `C3RaidRun`의 부하·화살·과녁·속성벽·독안개 판정. 팀 체력 0은 공용 실패, 세 번째 공격 성공은 공용 클리어 | `C3RaidView` 초점 계산 + 공용 `Tracking` |
| **C-4(이전)** `CC_S04_BossChase` | 공용 이동·점프 + 수레 탑승·가속·레일 발사 | 공용 소비·HUD, 레일 조건에서 공용 회복 | Unity 레일 접촉 + `C4EscapeRun`의 용암·붕괴·추격·도착 판정 | `C4EscapeView` 수레 카메라 + 공용 Bounds |
| **새 C-4** `CC_S04_CostRaid` | C-3과 같은 공용 이동·점프. 벽 방향 전환만 `CoursePhysics.TurnAtWall`이 처리 | 공용 소비·HUD, 맵 시작·추락 뒤·공격 선택 앞에서 `PublishStageBalances`, 회복 과일에서 `RecoverMissing` | Unity 지형 + `C3CostRun`의 코스트·스위치·철퇴·화살·속성·추락 판정과 `C3CostWolves`의 신전 늑대. 팀 체력 0이나 4턴 초과는 공용 실패, 보스 체력 0은 공용 클리어 | `C3CostView` 초점 계산 + 공용 `Tracking`, 맵 시작 때만 전체 화면 |
| **새 C-1** `CC_S01_SwordDungeon` | 공용 이동·점프. 벽 방향 전환도 공용 기본 동작 | 공용 소비·HUD, 던전에 들어갈 때 `PublishStageBalances`, 회복 과일에서 `CollectOnce` | Unity 지형 + `C1SwordStageController`의 대사·스위치·철퇴·가시·추락·검·문 판정 | `C1SwordView` 초점 계산 + 공용 `Tracking` |
| **새 C-2** `CC_S02_BowCart` | 공용 이동·점프 + 수레 속도와 저절로 뜨는 레일 | 공용 소비·HUD, 점프권 0개로 시작, 회복 6개에서 `CollectOnce` | Unity 레일 접촉 + `C2BowRun`의 과녁·길 바뀜·바위·마주 오는 수레·쫓아오는 용암·추락·도착 판정 | `C2BowView` 수레 카메라 |
| **새 C-3** `CC_S03_StaffWolves` | 공용 이동·점프. 계단에서만 `Guide`로 길을 따라가고, 벽 방향 전환은 `CoursePhysics.TurnAtWall`이 처리 | 공용 소비·HUD, 점프권 4개로 시작, 불·얼음 발판에서 두 색씩 `RecoverMissing`(발판마다 4초 대기) | Unity 지형 + `C3StaffRun`의 늑대·속성·첫 발판 문·다리·무너지는 바닥·지팡이·도착 판정 | 공용 `Tracking` |

C-1(이전)~C-4(이전)은 새 C-1~C-3과 헷갈리지 않도록 씬 폴더 `ChapterC Before`와 카탈로그의 임시 챕터 `ChapterC Before`로 옮겼습니다. 씬 이름·ID·규칙은 그대로이고 스크립트와 그림은 새 스테이지가 일부를 함께 쓰므로 옮기지 않았습니다. 카탈로그의 Chapter C는 새 C-1, 새 C-2, 새 C-3, 새 C-4(예전 이름 C-3B) 순서입니다. 새 C-4의 씬은 `CC_S04_CostRaid`이고, 클리어 기록을 유지하려고 ID는 `CC_S03_CostRaid`를 그대로 씁니다. 아래에서 `새`가 붙지 않은 C-1~C-4는 이전 스테이지를 뜻합니다.

B-3·B-4는 진행도 등록 시 씬 이름과 ID를 구분해야 합니다. Color Link는 씬 `CB_S03_ColorLink`에 ID `CB_S07_ColorLink`, Rotation Chamber는 씬 `CB_S04_RotationChamber`에 ID `CB_S03_RotationChamber`를 사용합니다. [StageCatalog.asset (line 55)](../Assets/4.Resources/StageCatalog.asset)

## 3. 점프 물리와 Inspector 차이

`PlayerJump.cs`의 초기값은 **초속 8, 홀드 가속 12, 최대 0.30초, 하강 중력 배율 1.6, 해제 배율 0.55**입니다. `SharedCharacter.prefab`에는 **7, 18, 0.35초, 1.4, 0.55**가 직렬화되어 있습니다. 프로젝트 중력은 `Y = −9.81`, Unity 고정 틱은 `0.02초`입니다.

공용 Rigidbody2D의 기본 설정은 Dynamic, Simulated 켜짐, 질량 `1`, 선형 감쇠 `0`, 각 감쇠 `0.05`, 중력 스케일 `2`, Discrete 충돌 검출, Rigidbody 보간 없음, Z 회전 고정입니다. NGO `NetworkTransform` 보간은 별도로 켜져 있습니다. 아래 표의 가속도는 **아래 방향 크기**이며, 홀드 중에는 중력에서 상승 보조 가속을 뺀 값입니다. [SharedCharacter.prefab (line 297)](../Assets/3.Prefabs/Chapter01/Common/SharedCharacter.prefab) · [Physics2DSettings.asset](../ProjectSettings/Physics2DSettings.asset) · [TimeManager.asset](../ProjectSettings/TimeManager.asset)

| 적용 대상 | 실제 시작 속도·가속도 | 홀드·해제 | 공중 추가 입력·착지·소비 | Rigidbody2D 및 실행 차이 |
| --- | --- | --- | --- | --- |
| **1-1~1-4, A-1~A-3, C-1~C-4** | 초속 `7`. 상승 중력 `19.62`, 홀드 보조 `18`로 홀드 중 순감속 `1.62`. 하강 `27.47` | 최대 `0.35초`. 점프를 시작한 슬롯의 해제 또는 시간 만료 시 양의 Y 속도 `×0.55` | `PlayerJump` 체공 상태와 지면 접점 판정. 공용 매니저가 승인 시 1개 차감. Chapter C는 스테이지 허용 조건 추가 | 기본값 상속. C-1은 씬에서 Continuous, C-4는 시작 코드에서 Continuous. Collider·경사·강제 이동 차이는 아래 참조 |
| **B-1** | 초속 `16`. 상승 중력 `42`, 홀드 보조 `24.8`, 순감속 `17.2`, 하강 `58.4` | `0.30초`, 해제·만료 `×0.55` | 공용 착지·연속 점프·소비. 셔터 담당자의 Space는 셔터 전환 | Dynamic, 중력 스케일 `4.2813454`, Continuous. 이동 `7.6`, 왼쪽 시작, 전용 Box |
| **B-4** | 초속 `17.28`. 상승 중력 `34`, 홀드 보조 `13.6`, 순감속 `20.4`, 하강 `46.8` | `0.28초`, 해제·만료 `×0.63` | 공용 착지·연속 점프·소비. 방향 담당자의 Space는 좌우 반전. 일방통행 발판을 사용 | Dynamic, 중력 스케일 `3.465851`, Continuous, 전용 Box. 전용 코드가 가로 속도 `6.72`와 방향을 덮어씀 |
| **A-4** | 초속 `460px/s` → `4.60` 유닛/s. 홀드 상승 중 `650px/s²` → `6.50`, 일반 상승·하강 `1270px/s²` → `12.70` | 최대 `21/120초 = 0.175초`. 해당 입력 슬롯이 놓으면 홀드만 종료하고, 세로 속도는 즉시 곱셈하지 않음 | 처리할 화물이 남았고 지면에 있거나 상승 중일 때, 또는 화물 밟기 연쇄 상태에서 자체 잔량 1개 소비. 낙하 중 화물 윗면 교차를 계산해 종류별로 자동 반동 | 프리팹 Dynamic 설정은 남아 있으나 공용 이동의 `simulated`가 꺼진 상태에서 자체 120Hz 계산 결과를 `transform.position`에 기록 |
| **B-2** | Space로 새 초속을 부여하는 대신 기존 Y 속도 `×0.60` 후 중력 반전. 가속도 크기 `26.9824`, 일반 세로 속도 상한 `20.8896`. 스프링은 위로 `26.7648`, 가속도 크기 `34.3808` | 홀드·해제 동작 없음 | 현재 중력 방향의 바닥·천장 지지 접촉 또는 `Relay` 상태에서 반전 승인 시 1개 소비. 일반 자유낙하와 스프링 비행 중에는 반전 제한. 스프링 발사 자체는 무소비 | Dynamic, 씬 스케일 `2.7504995`, Continuous. 런타임에 전용 코드가 부호와 스프링 중력을 적용. 전용 Box |
| **B-3** | 장치별 발사 벡터. 씬의 수직 발사 초속은 약 `17.27~42.90`, 수평 제트의 초기 Y는 `0`. 자체 중력은 기본 약 `57.90` 유닛/s², 한 발사기는 `×0.32142857`, 수평 활공 중 `0` | 홀드·해제 동작 없음 | 색·장치 진입 및 발판 조건으로 발사. 전용 코드가 발판 높이 교차로 착지 판정. 색상 전환·자동 발사에 점프권 미소비 | Kinematic, 중력 `0`, Rigidbody Interpolate, Continuous, Trigger Box. 120Hz로 계산하고 `body.position` 강제 기록. 씬에 남은 `PlayerJump`의 `17.28 / 13.6 / 0.28 / 1.37647 / 0.63` 값은 플레이에 사용되지 않음 |
| **B-5** | 점프 동작 없음 | 해당 없음 | Space는 답안 처리, 점프권 미소비 | `PlayerMove`·`PlayerJump` 비활성, 이동 속도 `0`, 중력 `0`, 모든 축 고정 |

[ConveyorCourse.cs (line 124)](../Assets/2.Scripts/ChapterA/Stage04/ConveyorCourse.cs) · [ConveyorStage.cs (line 59)](../Assets/2.Scripts/ChapterA/Stage04/ConveyorStage.cs) · [B-1 씬 오버라이드 (line 9668)](../Assets/1.Scenes/Network/ChapterB/CB_S01_Shutter.unity) · [LabGravityStage.cs (line 188)](../Assets/2.Scripts/ChapterB/Stage02/LabGravityStage.cs) · [LabColorLinkStage.cs (line 238)](../Assets/2.Scripts/ChapterB/Stage03/LabColorLinkStage.cs) · [B-4 씬 오버라이드 (line 764)](../Assets/1.Scenes/Network/ChapterB/CB_S04_RotationChamber.unity)

### 같은 점프 수치에서도 체감이 달라지는 곳

- **Chapter 1과 A** — 1-1·1-3·A-1~A-4는 루트 원형을 제거하고 로컬 `1×1` Box를 추가합니다. 캐릭터 XY 스케일은 보통 `0.65`, A-1은 `1.2`, A-3은 `0.55`라 실제 접촉 폭과 발 위치가 다릅니다. 1-2·1-4와 Chapter C는 로컬 반경 `0.55`의 지형 원형과 `0.452591`의 상호작용 원형을 사용합니다. A-1은 복귀 때 가로 이동을 `2.5배`로 올려 같은 점프에도 수평 도달거리가 달라집니다. A-2는 주문 대기 중 물리를 일시 정지하고, A-3은 특정 창에서 벽에 닿은 후 바닥에 올 때까지 X를 고정합니다. [SharedCharacter.prefab](../Assets/3.Prefabs/Chapter01/Common/SharedCharacter.prefab) · [ParcelLoadingCourse.cs (line 240)](../Assets/2.Scripts/ChapterA/Stage01/ParcelLoadingCourse.cs) · [WindowCleaningCourse.cs](../Assets/2.Scripts/ChapterA/Stage03/WindowCleaning/WindowCleaningCourse.cs)
- **C-1** — `FollowGroundSlope`와 `AllowUphillContact`를 켭니다. 매에게 잡힌 동안 점프를 막고 지형 Collider를 끈 채 좌표를 유도합니다. 떨어진 높이에 배치된 구역으로 진입할 때 `Place`로 이동합니다. `C1DungeonMovement`는 공용 점프 수치로 매 연출 높이를 계산하며, 일반 플레이어 궤적은 `PlayerJump`와 Unity 물리가 결정합니다. [C1DungeonStageController.cs (line 74)](../Assets/2.Scripts/ChapterC/Stage01/C1DungeonStageController.cs) · [C1DungeonRun.cs (line 420)](../Assets/2.Scripts/ChapterC/Stage01/C1DungeonRun.cs)
- **C-2** — 평상시 공용 접지와 점프를 사용합니다. 계단에서는 점프를 막고 지형 Collider를 꺼 `Guide`로 위치를 단계적으로 쓰며, 도착하면 `Resume`·`Place`로 물리를 복원합니다. 늑대는 별도 이동 모델을 사용합니다. [C2RedesignedRun.cs (line 429)](../Assets/2.Scripts/ChapterC/Stage02/C2RedesignedRun.cs)
- **C-3** — `AllowUphillContact`를 켜 발판 모서리에 걸쳐 착지한 순간에도 점프를 받습니다. `CourseControlsDirection`을 켜고, 활성 접점이 있는 막힌 벽에서만 `Travel`로 돌아섭니다. 공용 기본 동작은 통과 중인 얇은 발판의 옆면에서도 방향을 바꾸기 때문입니다. 부하 밟기는 `Bounce`를 쓰고 점프권을 소비하지 않습니다. 맵을 옮기거나 다시 시작할 때 `SetStageSectionPaused`로 이전 입력을 버린 뒤 `Place`합니다. 이동·점프 수치는 프리팹 값 그대로입니다. [C3RaidStageController.cs](../Assets/2.Scripts/ChapterC/Stage03/C3RaidStageController.cs) · [C3RaidRun.cs](../Assets/2.Scripts/ChapterC/Stage03/C3RaidRun.cs)
- **C-4** — 승인 점프 사이에 `0.11초` 제한을 두고, 수레 탑승 후 추격이 시작되기 전에는 입력 점프를 막습니다. 탑승 시 `Place`, 이후 경사 접지와 속도 배율을 적용합니다. 레일 지지와 천장·옆면 접촉은 `CoursePhysics.Support`로 읽으며, 발사 레일은 점프권 없이 `Bounce(17.2)`를 실행합니다. [C4EscapeRun.cs (line 130)](../Assets/2.Scripts/ChapterC/Stage04/C4EscapeRun.cs)
- **새 C-4** — 점프 수치와 접지는 C-3(이전)과 같습니다. 공격 선택 때 코스트가 모자란 색은 `TryHandleSpacePress`에서 점프권을 쓰기 전에 거절합니다. 추락하면 `SetStageSectionPaused`로 이전 입력을 버리고 마지막 안전 지점에서 이어 갑니다. 추락하거나 다치면 그 맵에서 모은 코스트의 절반을 잃고(홀수면 하나를 더 남김), 이미 먹은 코스트는 다시 나오지 않습니다. 철창에서 내려온 코스트는 사라지지 않고 정해진 높이(`endHeight`)에서 먹을 때까지 기다립니다. 보스는 4턴 안에 쓰러뜨려야 하며(주먹으로 시작하는 첫 턴은 세지 않음) 넘기면 `TryFailStage`로 전체를 다시 시작합니다. 맵마다 코스트는 안전 4개, 위험 4개, 매우 위험 4개입니다. 영역이 똑같은 화살 줄은 함께 쏩니다. 회복 열매는 모두 전원 회복이며 강철 5개, 화살 6개, 신전 3개입니다. 신전에는 철퇴 없이 늑대 7마리가 있습니다. 속성 발판의 판정은 그림 위치(`body`)를 따라가므로 씬에서 옮기면 함께 움직입니다. 속도·도약·크기는 새 C-3 늑대와 같고, 병아리가 영역(`wake`)에 들어설 때까지 가만히 서 있다가 달립니다. 반대 속성을 두르고 부딪히면 속성을 쓰고 쓰러져 그 맵에서는 일어나지 않습니다. 다친 뒤에는 앞에 남은 늑대만 처음 자리로 돌아가고, 지나왔거나 다시 시작하는 자리에서 6칸 안에 서 있던 늑대는 치웁니다. 코스트 12개를 모으는 길이 이 개수로 이어지는지 시뮬레이션으로 확인했으므로 열매나 지형을 옮기면 다시 확인합니다.
- **새 C-1** — 점프 수치와 접지는 프리팹 값 그대로입니다. 대화·낙하·귀환 동안의 입력은 `TryHandleSpacePress`에서 점프권을 쓰기 전에 버립니다. 철퇴는 C-4의 `C3CostLayout.Ball`을 함께 쓰고 던전에 들어온 뒤의 시계로만 움직여 재시작해도 박자가 같습니다. 닿으면 실패입니다. 문지기의 첫 대화는 한 번만 진행하고, 실패하거나 R을 누르면 던전 입구에서 점프권 4개로 다시 시작합니다. 무기 획득 스테이지의 입력·재시작·자리 이동은 `WeaponStageController`가 함께 맡고, 2·3인 임시 입력은 C-1과 같은 `ITwoPlayerJumpTest`를 씁니다. [WeaponStageController.cs](../Assets/2.Scripts/ChapterC/WeaponStageController.cs) · [C1SwordStageController.cs](../Assets/2.Scripts/ChapterC/Stage01Sword/C1SwordStageController.cs)
- **새 C-2** — C-4와 같은 수레 규칙(승인 점프 사이 `0.11초`, 경사 접지, 속도 배율, 무소비 `Bounce`)을 등반 없이 씁니다. 저절로 뜨는 레일의 세기는 레일마다 따로 두며, 첫 레일은 `14`, 빨간 길 끝은 `9`입니다. 속도는 길마다 정해 두지 않고 기울기로만 정해집니다. 평지 `560`을 기준으로 내리막에서 빨라지고 오르막에서 느려집니다(`325`~`900`). 과녁을 맞히면 내리막길이, 놓치면 오르막길이 이어집니다. 점프했다가 내려앉으면 그 길의 속도의 72%까지 느려지고 연달아 뛰어도 더 느려지지 않으며, 과녁을 맞혔거나 저절로 뜬 비행은 줄지 않습니다. 용암 파도는 `524`로 쫓아오되 `620`보다 멀어지지 않으며 `36` 안으로 들어오면 실패입니다. 과녁 하나를 놓치면 겨우 벗어나고 연달아 놓치면 잡히도록 Unity에서 맞춘 값이므로 속도·거리·길 모양을 바꾸면 함께 확인합니다. 용암 웅덩이는 구간마다 높이가 다르며 `Course.LavaAt`이 그 자리의 높이를 알려 줍니다. 휜 레일에서는 수레의 접점이 한두 틱씩 끊겨 점프 입력이 거절될 수 있으므로, 레일에 수직으로 살짝 누르고(`RailPress`) 짧은 끊김은 이어진 것으로 봅니다(`RailGrace`). 언덕이 뾰족하게 꺾이면 수레가 떠서 속도를 얻지 못하므로 빠르게 지나는 꺾임은 여러 점으로 완만하게 둡니다. 레일은 길마다 이어진 `EdgeCollider2D` 하나를 써서 이음매에서 튀지 않습니다. 첫 레일에 내리기 전 입력은 점프권을 쓰기 전에 버립니다. 과녁은 떠 있는 동안 같은 색 점프로 몸이 닿아야 맞고 점프권은 회복하지 않습니다. 바뀌는 길의 레일·바위·수레·회복은 그 길이 열려 있을 때만 판정하고, 레일은 `EdgeCollider2D`를 켜고 꺼서 바꿉니다. 마지막은 회복 없이 점프 네 번을 잇는 용암 구간입니다. 중간 저장은 없습니다. [C2BowRun.cs](../Assets/2.Scripts/ChapterC/Stage02Bow/C2BowRun.cs) · [C2BowHazards.cs](../Assets/2.Scripts/ChapterC/Stage02Bow/C2BowHazards.cs)
- **새 C-3** — 점프 수치와 접지는 프리팹 값 그대로입니다. 8층이며 한 층에 가시를 여러 개 둘 수 있습니다. 늑대의 달리기는 C-2 늑대 순찰의 규칙을 복사해 쓰며 원본은 바꾸지 않았고, 새 배치의 늑대는 자기 층에만 머뭅니다. 불과 얼음 늑대 모두 가시·턱·무너진 바닥·앞의 늑대를 뛰어넘고 층의 끝 벽에서만 돌아서며, 다리가 없는 구덩이에서만 예외로 돌아섭니다. `Lane`이 있는 늑대는 선반 위의 정해진 사이만 오갑니다. 얇은 선반은 병아리만 오르내리고, 단단한 턱에서는 병아리가 돌아섭니다. 회복은 속성 발판에서만 하고 늑대를 기절시켜도 회복하지 않습니다. 속성은 마지막에 밟은 발판 것 하나만 두르고, 반대 속성의 늑대(5초 기절)에 닿으면 사라집니다. 첫 늑대는 시작부터 쫓아오고, 나머지는 가만히 서 있다가 병아리가 그 층에 들어서면 달립니다(1층의 얼음 늑대는 첫 발판을 밟으면). 첫 발판을 밟으면 1층의 문이 열립니다. 지팡이를 얻으면 한 번도 기절시키지 않은 늑대가 마지막 층으로 모여듭니다. 빠르게 착지하면 한 틱 동안 바닥에 파묻혀 옆으로 거의 나아가지 못하므로, 좁은 자리의 여유를 이만큼 더 두고 추락은 바닥이 없는 자리에서만 판정합니다. 지팡이의 빛은 바닥부터 천장까지 이어져 지나치면 반드시 얻고, 지팡이 없이는 출구가 반응하지 않습니다. 중간 저장은 없습니다. [C3StaffRun.cs](../Assets/2.Scripts/ChapterC/Stage03Staff/C3StaffRun.cs) · [C3StaffWolves.cs](../Assets/2.Scripts/ChapterC/Stage03Staff/C3StaffWolves.cs)

실행 코드에서 `Physics2D.Simulate()`나 별도 Unity 물리 씬을 사용하는 경로는 발견되지 않았습니다. 별도 플레이어 적분을 실행하는 곳은 A-4와 B-3입니다. A-3의 `Physics2D.SyncTransforms()`는 구간 이동 직후 Collider 위치를 동기화하는 호출입니다.

## 4. 중복 구현과 공통화 우선순위

| 우선순위  | 대상 | 공통화 범위와 기존 스테이지 영향 |
| --- | --- | --- |
| **1** | 신규 Chapter C의 기본 캐릭터 설정 | `SharedCharacter`의 기본 점프·스케일·Collider를 기준으로 재사용할 수 있습니다. B-1·B-4까지 같은 수치로 바꾸면 착지 지점, 발판 간격, 셔터·레이저 타이밍이 달라집니다. 기존 두 씬의 수치는 별도 튜닝으로 취급하는 것이 적절합니다. |
| **2** | B-2·B-4의 가로 속도·벽 방향 전환 | 두 전용 스크립트가 `PlayerMove`와 별도로 가로 속도와 벽 접촉을 처리합니다. 방향과 배율 전달은 기존 `SetCourseTravel`로 공통화 후보입니다. 적용 시 B-2의 천장 이동·투사체 반응과 B-4의 바깥 벽 전용 반전·일방통행 발판 통과를 검증해야 합니다. |
| **3** | 착지·회복·구간 복원·카메라 추적 | `IsGrounded`, `CoursePhysics`, `JumpPermissionPickup`, `StageCameraFollow.Tracking`을 재사용할 수 있습니다. 단, C-4의 레일 식별과 B-2의 방향성 지지면은 각 스테이지에 필요합니다. 공용 Trigger 픽업은 잔량이 가득 차도 획득될 수 있고, C의 `CollectOnce` 경로는 실제 회복이 있을 때 수집 처리합니다. 이를 합치면 재등장·획득 타이밍이 바뀝니다. |
| **4** | A-4·B-3의 독자 물리와 B-5 특수 입력 | A-4의 화물 밟기·웨이브 타이밍, B-3의 색상별 발판·제트·리프트, B-5의 답안 입력은 전용 구현이 필요합니다. 특히 A-4에서 공용 점프를 그대로 쓰면 홀드 시간·해제 방식·공중 연쇄 조건이 함께 바뀝니다. 공통화 범위는 입력 전송, HUD, 잔량 표현, 결과 보고, 사운드부터 잡는 편이 적절합니다. |

## 5. 신규 Chapter C 제작 시 재사용 기준

1. **캐릭터는 `SharedCharacter.prefab`을 씬에 배치합니다.** 같은 루트의 `PlayerMove`, `PlayerJump`, `JumpPermissionManager`, `SharedCharacterNetworkController`, `Rigidbody2D`, `NetworkObject`, `NetworkTransform`, `NetworkRigidbody2D`를 사용합니다. `PlayerJump.hitCollider`는 루트 원형, `terrainCollider`는 자식 `Terrain Collider`에 연결합니다. 공용 컨트롤러가 `GetComponent`로 스테이지 규칙을 찾으므로, 입력·진행 훅을 사용하는 전용 `NetworkBehaviour`는 이 루트에 붙입니다. [SharedCharacter.prefab](../Assets/3.Prefabs/Chapter01/Common/SharedCharacter.prefab) · [SharedCharacterNetworkController.Awake (line 99)](../Assets/2.Scripts/Common/Gameplay/SharedCharacterNetworkController.cs)
2. **점프 입력은 공용 경로에 맡기고 기믹만 연결합니다.** 호스트 스폰 시 `CoursePhysics.Bind(allowed, approved)`로 점프 허용 조건과 승인 후 동작을 연결하고 디스폰 시 `Unbind()`로 해제합니다. 평상시 `Feet`, `Grounded`, `Direction`, `Support()`를 읽어 기믹을 판단할 수 있습니다. 연출 구간은 `Travel`, `Place`, `Guide`, `Resume`을 사용하고, 자동 발사나 밟기 보상에는 `PlayerJump.Bounce(speed)`를 사용합니다. 일반 점프를 스테이지 코드에서 `TryJumpFromPermission`으로 직접 호출하면 공용 잔량 차감 경로를 우회합니다. `CoursePhysics`와 이 확장 API들은 현재 런타임 어셈블리 내부용입니다. [CoursePhysics.cs](../Assets/2.Scripts/ChapterC/CoursePhysics.cs) · [JumpPermissionManager.TryUsePermission (line 184)](../Assets/2.Scripts/Common/Player/JumpPermissionManager.cs) 얇은 발판을 통과할 때 돌아서지 않아야 하면 `PlayerMove.CourseControlsDirection`을 켜고 틱마다 `TurnAtWall()`을 부릅니다. 막힌 벽에서만 방향을 바꿉니다.
3. **HUD·회복·결과는 기존 컴포넌트를 연결합니다.** `JumpPermissionHud.prefab`의 `permissionManager`를 씬 캐릭터의 매니저에 지정하고 `StageMenuCanvas.prefab`을 사용합니다. 표준 접촉 회복은 `SquareJumpRecovery`·`TeamJumpRecovery`, 단순 골·낙사·가시는 `StageGoal`·`StageFallZone`·`FarmSpikesWithMarker`를 재사용할 수 있습니다. 기믹형 회복은 `TryRecover`, `TryCollect`, `CollectOnce`를, 상태형 결과는 `TryClearStage`, `TryFailStage`, `ReportStageResult`를 사용합니다. 새 시도의 전용 상태는 `IStageRules.ResetForAttempt()` 또는 Chapter C의 `StageStateChanged`와 `CoursePhysics.ResetForLoading()`으로 초기화합니다. [JumpPermissionHud.prefab](../Assets/3.Prefabs/Chapter01/UI/JumpPermissionHud.prefab) · [StageMenuCanvas.prefab](../Assets/3.Prefabs/Chapter01/UI/StageMenuCanvas.prefab) · [회복 프리팹 폴더](../Assets/3.Prefabs/Chapter01/Recovery) · [결과 Trigger 프리팹 폴더](../Assets/3.Prefabs/Chapter01/Triggers)
4. **카메라·사운드·씬 등록은 기존 진입 흐름에 붙입니다.** 일반 추적은 `StageCameraFollow.target`에 캐릭터 Transform을, `StageCameraBounds.player`에 캐릭터 루트를 연결합니다. 구간별 구도가 필요하면 C-1·C-2처럼 전용 초점 계산만 작성하고 `Tracking`을 재사용할 수 있습니다. 호스트가 확정한 기믹 효과음은 `PlayApprovedEffect` 또는 `PlayApprovedVisibleEffect`를 사용합니다. 향후 씬을 제작할 때는 `StageCatalog`의 Chapter C에 고유 ID·정확한 씬 이름을 등록하고 Build Settings에 포함하면 기존 로비 진입·클리어·해금 경로가 연결됩니다. [StageCameraFollow.cs](../Assets/2.Scripts/Common/Camera/StageCameraFollow.cs) · [StageCameraBounds.cs](../Assets/2.Scripts/Common/Camera/StageCameraBounds.cs) · [NgoRoomConnection.cs (line 446)](../Assets/2.Scripts/Common/Network/NgoRoomConnection.cs)

기존 스크립트, 씬, 프리팹, Inspector 설정 및 리소스는 수정하지 않았습니다. Chapter C 신규 제작도 진행하지 않았습니다.
