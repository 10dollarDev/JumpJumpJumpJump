# Unity 스크립트 통합 및 삭제 내역

정리 전 Git HEAD와 정리 후 작업 폴더의 스크립트 및 Unity .meta GUID를 비교했다. 게임 스크립트는 109개에서 78개로 줄었다. 기존 파일 31개가 사라졌고, 이름을 바꾼 2개는 현재 78개에 포함된다. [현재 스크립트 전체 목록](ScriptInventory.md)에서 폴더별 역할을 확인할 수 있다.

## 1. 기능을 합친 파일 7개

| 기존 파일 | 현재 담당 | 기존 기능의 처리 방식 |
|---|---|---|
| LabCharacterNetworkController.cs | [SharedCharacterNetworkController.cs](../Assets/2.Scripts/Common/Gameplay/SharedCharacterNetworkController.cs) · [PlayerMove.cs](../Assets/2.Scripts/Common/Player/PlayerMove.cs) · [PlayerJump.cs](../Assets/2.Scripts/Common/Player/PlayerJump.cs) | B의 공유 캐릭터 입력, 호스트 판정, 재시도와 클리어를 공통 흐름에 연결했다. 역할 선택과 특수 입력은 [StageRules.cs](../Assets/2.Scripts/Common/Gameplay/StageRules.cs) 를 통해 각 스테이지에 전달한다. |
| LabJumpPermissionManager.cs | [JumpPermissionManager.cs](../Assets/2.Scripts/Common/Player/JumpPermissionManager.cs) | 분배·차감·회복·네트워크 동기화를 담당한다. B1·B4에서 조작 담당자를 제외하는 분배 규칙도 지원한다. |
| LabJumpPermissionPickup.cs | [JumpPermissionPickup.cs](../Assets/2.Scripts/Common/Player/JumpPermissionPickup.cs) | B의 회복 프리팹이 공통 컴포넌트를 사용한다. 개인·전체 회복은 매니저가 처리한다. |
| LabJumpPermissionHud.cs | [JumpPermissionHud.cs](../Assets/2.Scripts/Common/Player/JumpPermissionHud.cs) | 색상별 남은 점프권을 공통 UI로 표시한다. |
| LabShutterHud.cs | [LabRoleHud.cs](../Assets/2.Scripts/ChapterB/Common/LabRoleHud.cs) | B1 역할 선택 화면을 B4와 공유한다. |
| ChapterCJumpHold.cs | [PlayerJump.cs](../Assets/2.Scripts/Common/Player/PlayerJump.cs) 안의 `JumpHold` | 점프한 사람, 누른 시간, 키를 놓았을 때 상승 속도 감소를 관리한다. |
| StageTrigger.cs | [StageOutcomeTrigger.cs](../Assets/2.Scripts/Common/Gameplay/StageOutcomeTrigger.cs) → [SharedCharacterNetworkController.cs](../Assets/2.Scripts/Common/Gameplay/SharedCharacterNetworkController.cs) | 기존 중복 파일을 제거했다. 골인과 사망 트리거의 호스트 판정은 기존 공통 경로가 맡는다. |

### 이름과 위치가 바뀐 파일 2개

| 이전 이름 | 현재 파일 | 변경 내용 |
|---|---|---|
| LabRotationChamberHud.cs | [LabRoleHud.cs](../Assets/2.Scripts/ChapterB/Common/LabRoleHud.cs) | B1·B4 역할 선택을 합쳤다. 회전 방 카메라 처리는 B4에서 사용한다. |
| LabStageRules.cs | [StageRules.cs](../Assets/2.Scripts/Common/Gameplay/StageRules.cs) | B 전용 인터페이스를 공통으로 확장했다. 역할, 특수 입력, 점프권 분배, 스테이지 진행 결과를 연결한다. |

## 2. 파일은 유지하고 중복 계산을 공통화한 곳

| 구간 | 현재 파일 | 각 스테이지가 계속 담당하는 기능 |
|---|---|---|
| A4 | [ConveyorCourse.cs](../Assets/2.Scripts/ChapterA/Stage04/ConveyorCourse.cs) · [ConveyorStage.cs](../Assets/2.Scripts/ChapterA/Stage04/ConveyorStage.cs) | 컨베이어의 구간별 물리 계산과 점프 순서 안내 |
| C1 | [C1DungeonRun.cs](../Assets/2.Scripts/ChapterC/Stage01/C1DungeonRun.cs) · [C1DungeonStageController.cs](../Assets/2.Scripts/ChapterC/Stage01/C1DungeonStageController.cs) | 대사와 함정 진행, 개인·전체 회복 아이템 획득 시점 |
| C2 | [C2RedesignedRun.cs](../Assets/2.Scripts/ChapterC/Stage02/C2RedesignedRun.cs) · [C2RedesignedStageController.cs](../Assets/2.Scripts/ChapterC/Stage02/C2RedesignedStageController.cs) | 늑대와 계단 판정, 색상별 회복 아이템 획득 |
| C3 | [C3RaidRun.cs](../Assets/2.Scripts/ChapterC/Stage03/C3RaidRun.cs) · [C3RaidStageController.cs](../Assets/2.Scripts/ChapterC/Stage03/C3RaidStageController.cs) | 회복 과일·속성 발판의 점프권 회복, 맵 전환 때 점프권 배분 |
| C4 | [C4EscapeRun.cs](../Assets/2.Scripts/ChapterC/Stage04/C4EscapeRun.cs) · [C4EscapeStageController.cs](../Assets/2.Scripts/ChapterC/Stage04/C4EscapeStageController.cs) | 수레 이동과 자동 도약, 개인·전체 회복 아이템 획득 |

점프권 수량 관련 버그는 [JumpPermissionManager.cs](../Assets/2.Scripts/Common/Player/JumpPermissionManager.cs) 의 `JumpBalances`에서 분배·차감·회복을 확인한다. 입력 전달은 [SharedCharacterNetworkController.cs](../Assets/2.Scripts/Common/Gameplay/SharedCharacterNetworkController.cs) 와 `SubmitJumpInputRpc`, 점프 유지와 해제는 [PlayerJump.cs](../Assets/2.Scripts/Common/Player/PlayerJump.cs) 의 `JumpHold`에서 확인한다. 챕터 C의 Run은 아이템 획득 시 JumpPermissionManager.RecoverMissing을 호출한다.

## 3. 챕터 C 구버전 19개

아래 표는 현재 같은 영역을 담당하는 코드의 위치를 보여준다. 구버전 전용 기믹은 사용처가 사라져 함께 정리했다.

| 구간 | 삭제한 파일 | 현재 담당 범위 |
|---|---|---|
| C1 진행 | C1CrackedMoonRun.cs, C1RuinStageController.cs | [C1DungeonRun.cs](../Assets/2.Scripts/ChapterC/Stage01/C1DungeonRun.cs) · [C1DungeonStageController.cs](../Assets/2.Scripts/ChapterC/Stage01/C1DungeonStageController.cs) 에서 현재 던전을 진행한다. |
| C1 배치와 연출 | C1RuinCourseArt.cs, C1RuinPresentation.cs | [C1DungeonLayout.cs](../Assets/2.Scripts/ChapterC/Stage01/C1DungeonLayout.cs) 이 씬 배치를 읽고 [C1DungeonStageController.cs](../Assets/2.Scripts/ChapterC/Stage01/C1DungeonStageController.cs) 가 연출을 갱신한다. |
| C1 안내 | DungeonNpcGuide.cs, NpcDialogueCue.cs | [C1DungeonDialogue.cs](../Assets/2.Scripts/ChapterC/Stage01/C1DungeonDialogue.cs) 와 대사 에셋에서 문구를 관리하고 [C1DungeonRun.cs](../Assets/2.Scripts/ChapterC/Stage01/C1DungeonRun.cs) 이 대사를 진행한다. |
| C1 회복 | C1JumpRefillPickup.cs | [C1DungeonRun.cs](../Assets/2.Scripts/ChapterC/Stage01/C1DungeonRun.cs) 에서 개인·전체 회복을 판정한다. 구버전 재생성 타이머는 폐기했다. |
| C2 | C2MazeRun.cs, C2WolfChaseDirector.cs, WolfPatrolController.cs | [C2RedesignedRun.cs](../Assets/2.Scripts/ChapterC/Stage02/C2RedesignedRun.cs) 이 추격·순찰을 계산하고 [C2RedesignedStageController.cs](../Assets/2.Scripts/ChapterC/Stage02/C2RedesignedStageController.cs) 가 화면과 네트워크 상태를 갱신한다. |
| C3 보스 | C3SentinelBossController.cs, C3Guardian*.cs 5개 | 석상 보스전은 폐기했다. 사본은 `Docs/Archive/C3_Guardian_Old.zip`에 있다. 현재 보스 토벌은 [C3RaidStageController.cs](../Assets/2.Scripts/ChapterC/Stage03/C3RaidStageController.cs) · [C3RaidRun.cs](../Assets/2.Scripts/ChapterC/Stage03/C3RaidRun.cs) · [C3RaidView.cs](../Assets/2.Scripts/ChapterC/Stage03/C3RaidView.cs) 가 담당한다. |
| C3 발판 | C3CrumblyPlatform.cs, C3MovingPlatform.cs | 예전 붕괴·이동 발판 동작은 폐기했다. 현재 맵 배치는 [C3RaidLayout.cs](../Assets/2.Scripts/ChapterC/Stage03/C3RaidLayout.cs) 에서 읽는다. |
| C3 회복 | C3JumpRefillReset.cs | [C3RaidRun.cs](../Assets/2.Scripts/ChapterC/Stage03/C3RaidRun.cs) 이 회복 과일과 속성 발판의 회복을 처리한다. |
| 용암 | RisingLavaController.cs | 구버전의 용암 상승 컴포넌트를 제거했다. 현재 탈출 구간의 용암 판정은 [C4EscapeRun.cs](../Assets/2.Scripts/ChapterC/Stage04/C4EscapeRun.cs) 에 있다. |
| C4 | C4LavaSurgeVisual.cs, C4MinecartRun.cs, C4MinecartStageController.cs | [C4EscapeRun.cs](../Assets/2.Scripts/ChapterC/Stage04/C4EscapeRun.cs) · [C4EscapeHazards.cs](../Assets/2.Scripts/ChapterC/Stage04/C4EscapeHazards.cs) · [C4EscapeStageController.cs](../Assets/2.Scripts/ChapterC/Stage04/C4EscapeStageController.cs) 가 수레 이동·위험물·연출을 담당한다. |
| C 공용 카메라 | ChapterCStageCamera.cs | C1·C2·C4는 각 StageController에서, C3는 [C3RaidView.cs](../Assets/2.Scripts/ChapterC/Stage03/C3RaidView.cs) 에서 카메라를 갱신한다. |

## 4. 테스트 및 빈 파일 5개

| 삭제한 파일 | 삭제한 용도 |
|---|---|
| ChapterCLocalPlaytest.cs | C1~C4 로컬 실행 |
| SoloJumpTestInput.cs | 혼자서 여러 플레이어의 점프 입력 테스트 |
| JumpPermissionTestUI.cs | 테스트용 점프권 표시 |
| PlayerMoveSpriteTestBootstrap.cs | 이동과 스프라이트 확인용 씬 초기화 |
| Test_PGY.cs | 빈 테스트 스크립트 |

함께 제거한 로컬 씬은 C1_LocalTest, C2_LocalTest, C3_LocalTest, C4_LocalTest, SoloJumpTest, PlayerMoveSpriteTest 총 6개다.

## 챕터 C 이동과 지형 판정

네 씬의 호스트에서 PlayerMove와 PlayerJump가 캐릭터를 움직인다. 지형을 수정할 때는 씬의 Collider2D와 단방향 발판의 PlatformEffector2D를 조정한다. CoursePhysics는 공용 캐릭터의 발 위치, 접촉 정보와 특수 이동 중 물리 상태를 관리한다.

Layout은 씬에 저장된 참조와 기믹 좌표를 읽는다. C2의 늑대 경로와 C4의 경사별 속도 계산에도 이 정보가 필요하다. Run은 C1 대사, C2 추격, C3 보스전, C4 수레 등 호스트의 진행 상태를 관리한다.

### 공통 처리와 스테이지별 설정

- C1·C2는 StageCameraFollow.Tracking으로 진행 방향을 따라간다. 재시작 직후 첫 위치에 즉시 맞추고 C1의 버튼방 경계와 장거리 이동 기준은 던전에서 지정한다.
- C1~C4는 로딩 시 CoursePhysics.ResetForLoading에서 진행 객체와 호스트 물리 상태, 동기화 프레임을 초기화한다. 각 스테이지는 실패 사유를 효과음으로 매핑하고 SharedCharacterNetworkController.ReportStageResult로 결과를 전달한다.
- JumpPermissionPickup은 접촉에 따른 지급과 중복 획득 방지를 담당한다. C1·C2는 씬 충돌체, C3는 보스전 원형 판정, C4는 수레 크기를 사용한다. C3의 재생성 시간과 C4의 탑승 경로 조건은 각 코스에서 관리한다.
- A4는 컨베이어 진행 시간에 입력을 맞추고 B1과 B4는 조작 담당자를 구분한다. 이 규칙은 각 코스에 남겨 둔다.
