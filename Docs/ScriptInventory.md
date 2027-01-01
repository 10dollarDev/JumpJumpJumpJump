# Unity 스크립트 목록

[삭제한 스크립트와 기존 기능의 이동 경로](ScriptMigration.md)

게임 프로젝트의 C# 파일 **80개**를 실제 폴더 순서로 정리했다. 파일명을 클릭하면 코드가 열린다. Unity 기본 예제와 `Docs`의 별도 설계 자료는 집계에서 제외했다.

| 폴더 | 파일 수 | 내용 |
|---|---:|---|
| [Common](#group0) | 39 | 캐릭터와 점프, 카메라, 네트워크, UI, 오디오, 빌드 검사 |
| [Chapter01](#group1) | 3 | 농장 연출과 4스테이지 코스·카메라 |
| [ChapterA](#group2) | 12 | 택배, 햄버거, 창문 청소, 컨베이어 |
| [ChapterB](#group3) | 5 | 역할 선택 UI, 셔터, 중력, 색상 연동, 회전 방 |
| [ChapterC](#group4) | 19 | 던전, 늑대 추격, 보스전, 수레 탈출 |
| [ChapterD · Stage04](#group5) | 2 | 브레인 테스트 |

## 조작과 진행을 수정할 때

| 수정할 기능 | 시작 파일 | 적용 범위 |
|---|---|---|
| 입력과 진행 | [`SharedCharacterNetworkController`](../Assets/2.Scripts/Common/Gameplay/SharedCharacterNetworkController.cs) · [`StageRules`](../Assets/2.Scripts/Common/Gameplay/StageRules.cs) | 참가자 입력, 연결·재시도·클리어는 공통에서 처리한다. 스테이지가 제공하는 역할·입력 규칙은 해당 스테이지에서 결정한다. |
| 점프권 | [`JumpPermissionManager`](../Assets/2.Scripts/Common/Player/JumpPermissionManager.cs) | 팀 총량, 인원별 배분, 조작 담당자 제외, 소모와 회복을 계산한다. 챕터 C는 공용 매니저에서 직접 점프권을 사용하고 회복한다. |
| 회복과 표시 | [`JumpPermissionPickup`](../Assets/2.Scripts/Common/Player/JumpPermissionPickup.cs) · [`JumpPermissionHud`](../Assets/2.Scripts/Common/Player/JumpPermissionHud.cs) | 물리 아이템과 HUD가 동일한 지급 대상을 사용한다. 챕터 C는 기믹 진행에 맞춰 아이템 획득 시점을 판정한다. |
| 점프 높이 | [`PlayerJump`](../Assets/2.Scripts/Common/Player/PlayerJump.cs) | JumpHold가 키를 누른 사람과 누른 시간을 관리한다. A4는 컨베이어 프레임에 맞춰 중력을 바꾸고 챕터 C는 PlayerMove와 PlayerJump로 이동하고 점프한다. |
| 챕터 B 역할 | [`LabShutterStage`](../Assets/2.Scripts/ChapterB/Stage01/LabShutterStage.cs) · [`LabRotationChamberStage`](../Assets/2.Scripts/ChapterB/Stage04/LabRotationChamberStage.cs) | B1과 B4는 조작 담당 슬롯을 알려 주고, 공용 관리자가 나머지 참가자에게 점프권을 나눈다. |
| 입력을 쓰는 특수 조작 | [`LabGravityStage`](../Assets/2.Scripts/ChapterB/Stage02/LabGravityStage.cs) · [`LabBrainTestStage`](../Assets/2.Scripts/ChapterD/Stage04/LabBrainTestStage.cs) | B2는 중력 전환, D4는 답 입력 규칙을 담당한다. |

파일을 이동할 때 Unity의 `.cs`와 `.cs.meta`를 함께 옮겨야 씬과 프리팹의 참조가 유지된다. 네트워크 컴포넌트가 바뀐 뒤에는 모든 참가자가 같은 버전으로 접속해야 한다.

<a id="group0"></a>

## 공통

### Audio (7)

`Assets/2.Scripts/Common/Audio`

| 파일 | 역할 |
|---|---|
| [AudioManager.cs](../Assets/2.Scripts/Common/Audio/AudioManager.cs) | 게임 시작 시 자동으로 생성되어 씬별 배경음과 승인된 점프·기믹·UI 효과음을 재생한다. |
| [GameAudioCatalog.cs](../Assets/2.Scripts/Common/Audio/GameAudioCatalog.cs) | 효과음 ID와 점프 사운드 세트를 실제 오디오 설정에 연결하고 씬별 세트를 조회한다. |
| [GameAudioChannel.cs](../Assets/2.Scripts/Common/Audio/GameAudioChannel.cs) | 기존 오디오 소스의 원래 음량에 BGM 또는 효과음 채널 설정을 반영한다. |
| [JumpSoundSet.cs](../Assets/2.Scripts/Common/Audio/JumpSoundSet.cs) | 플레이어별 점프 소리를 한 세트로 묶고 테스트 전용 세트의 사용 가능 여부를 판정한다. |
| [SoundCue.cs](../Assets/2.Scripts/Common/Audio/SoundCue.cs) | 오디오 클립·음량·피치 설정과 코드에서 재생을 요청할 때 쓰는 사운드 ID를 정의한다. |
| [StageAudioProfile.cs](../Assets/2.Scripts/Common/Audio/StageAudioProfile.cs) | 스테이지별 효과음과 점프 소리를 기본값으로 쓸지, 교체할지, 끌지 결정한다. |
| [UISoundEmitter.cs](../Assets/2.Scripts/Common/Audio/UISoundEmitter.cs) | 버튼과 선택 항목에 연결되어 마우스 진입·포커스·클릭에 맞춰 효과음을 재생한다. |

### Camera (2)

`Assets/2.Scripts/Common/Camera`

| 파일 | 역할 |
|---|---|
| [StageCameraBounds.cs](../Assets/2.Scripts/Common/Camera/StageCameraBounds.cs) | 카메라가 지정된 맵 경계를 벗어나지 않도록 보정하고 표시 영역을 편집기에서 보여 준다. |
| [StageCameraFollow.cs](../Assets/2.Scripts/Common/Camera/StageCameraFollow.cs) | 공용 캐릭터를 추적하고 C1·C2의 진행 방향 보정, 부드러운 이동과 재시작 시 위치 초기화를 처리한다. |

### Editor (1)

`Assets/2.Scripts/Common/Editor`

| 파일 | 역할 |
|---|---|
| [DirectTestBuildGuard.cs](../Assets/2.Scripts/Common/Editor/DirectTestBuildGuard.cs) | 배포 빌드에서 직접 연결 테스트 옵션이 켜져 있으면 빌드를 중단한다. |

### Gameplay (4)

`Assets/2.Scripts/Common/Gameplay`

| 파일 | 역할 |
|---|---|
| [SharedCharacterNetworkController.cs](../Assets/2.Scripts/Common/Gameplay/SharedCharacterNetworkController.cs) | 참가자별 Space 입력, 역할 선택, 재시작·실패·클리어와 통신 대기 상태를 호스트에서 동기화한다. |
| [SharedJumpInputGate.cs](../Assets/2.Scripts/Common/Gameplay/SharedJumpInputGate.cs) | 입력 송신자를 참가자 슬롯에 연결하고 중복 누름이나 오래된 요청을 걸러낸다. |
| [StageOutcomeTrigger.cs](../Assets/2.Scripts/Common/Gameplay/StageOutcomeTrigger.cs) | 공유 캐릭터가 목표·가시·낙사 구역에 닿으면 호스트에 클리어 또는 실패 판정을 요청한다. |
| [StageRules.cs](../Assets/2.Scripts/Common/Gameplay/StageRules.cs) | 스테이지의 시작·특수 입력·역할 지정·점프권 분배 및 진행 결과를 공용 코드에 연결할 인터페이스를 정의한다. |

### Network (8)

`Assets/2.Scripts/Common/Network`

| 파일 | 역할 |
|---|---|
| [LocalGameSettings.cs](../Assets/2.Scripts/Common/Network/LocalGameSettings.cs) | 화면 모드·해상도·전체 음량·BGM·효과음 설정을 로컬에 저장하고 변경을 알린다. |
| [NgoRoomConnection.cs](../Assets/2.Scripts/Common/Network/NgoRoomConnection.cs) | Netcode 방 생성·접속 승인·연결 종료와 Steam 또는 직접 연결 방식의 씬 이동을 처리한다. |
| [RoomConnection.cs](../Assets/2.Scripts/Common/Network/RoomConnection.cs) | 방 상태와 참가자 정보, 초대·접속·일시 정지·스테이지 이동에 필요한 공통 API를 정의한다. |
| [RoomReturnController.cs](../Assets/2.Scripts/Common/Network/RoomReturnController.cs) | 세션 종료나 연결 해제 시 방을 정리하고 타이틀로 돌아가 종료 사유를 전달한다. |
| [StageCatalog.cs](../Assets/2.Scripts/Common/Network/StageCatalog.cs) | 챕터·스테이지 ID를 씬과 연결하고 스테이지 BGM·오디오 설정을 조회한다. |
| [StageProgressStore.cs](../Assets/2.Scripts/Common/Network/StageProgressStore.cs) | 스테이지 클리어 기록을 저장하고 해금 여부를 판정할 때 읽어 온다. |
| [SteamClientRuntime.cs](../Assets/2.Scripts/Common/Network/SteamClientRuntime.cs) | Steam 클라이언트를 초기화하고 사용자 ID와 초대 수락·실행 시 전달받은 초대 정보를 관리한다. |
| [SteamRoomLobby.cs](../Assets/2.Scripts/Common/Network/SteamRoomLobby.cs) | Steam 로비를 생성·조회하고 멤버 확인, 참가 허용, 친구 초대와 퇴장을 처리한다. |

### Player (6)

`Assets/2.Scripts/Common/Player`

| 파일 | 역할 |
|---|---|
| [ChickAnimation.cs](../Assets/2.Scripts/Common/Player/ChickAnimation.cs) | 이동 속도나 네트워크 상태에 맞춰 병아리 본체의 동작과 달리기 프레임을 선택하고 스프라이트를 갱신한다. |
| [JumpPermissionHud.cs](../Assets/2.Scripts/Common/Player/JumpPermissionHud.cs) | 공용 점프권 관리자에서 각 참가자의 상한과 잔액을 읽어 HUD에 표시한다. |
| [JumpPermissionManager.cs](../Assets/2.Scripts/Common/Player/JumpPermissionManager.cs) | 개인 점프권 상한과 잔량, 소모·회복, 스테이지 입력 승인 및 네트워크 전파를 관리한다. |
| [JumpPermissionPickup.cs](../Assets/2.Scripts/Common/Player/JumpPermissionPickup.cs) | 접촉 판정과 개인·전체 점프권 지급을 연결하고 한 번 획득한 아이템의 중복 지급을 막는다. |
| [PlayerJump.cs](../Assets/2.Scripts/Common/Player/PlayerJump.cs) | 물리 캐릭터의 점프와 착지를 판정하고, 점프를 시작한 사람이 키를 뗀 시점에 맞춰 상승 속도를 조절한다. |
| [PlayerMove.cs](../Assets/2.Scripts/Common/Player/PlayerMove.cs) | 캐릭터를 자동으로 이동시키고 벽 충돌에 따라 방향을 바꾸며 이동 속도를 관리한다. |

### UI (11)

`Assets/2.Scripts/Common/UI`

| 파일 | 역할 |
|---|---|
| [GameMenuCanvas.cs](../Assets/2.Scripts/Common/UI/GameMenuCanvas.cs) | 게임 내 메뉴의 재시작·퇴장 버튼과 화면 모드, 해상도, 음량 설정을 연결한다. |
| [GameSessionMenuController.cs](../Assets/2.Scripts/Common/UI/GameSessionMenuController.cs) | 기존 씬에서 재시작할 공유 캐릭터와 상태 안내 UI를 게임 세션에 연결한다. |
| [RoomAmbientPresentation.cs](../Assets/2.Scripts/Common/UI/RoomAmbientPresentation.cs) | 로비와 스테이지 선택 화면의 타이틀·병아리·배경·버튼 애니메이션을 제어한다. |
| [RoomButtonMotionTarget.cs](../Assets/2.Scripts/Common/UI/RoomButtonMotionTarget.cs) | 버튼의 포인터 진입·이탈·누름·해제 상태를 기록해 화면 연출에 제공한다. |
| [RoomCloudWipe.cs](../Assets/2.Scripts/Common/UI/RoomCloudWipe.cs) | 로비에서 씬을 이동할 때 구름으로 화면을 덮고 다음 씬에서 걷어 낸다. |
| [RoomMenuController.cs](../Assets/2.Scripts/Common/UI/RoomMenuController.cs) | 로비에서 방 생성·코드 입장·친구 초대·시작·전체 해금 등 버튼 입력을 처리한다. |
| [RoomSettingsPanel.cs](../Assets/2.Scripts/Common/UI/RoomSettingsPanel.cs) | 로비 설정 창의 열기·닫기와 해상도, 화면 모드, 음량 변경을 처리한다. |
| [Stage01FarmPresentation.cs](../Assets/2.Scripts/Common/UI/Stage01FarmPresentation.cs) | 병아리의 동작별 모습과 참가자 배지, 배경의 위치·크기를 갱신한다. |
| [StageSelectionCard.cs](../Assets/2.Scripts/Common/UI/StageSelectionCard.cs) | 스테이지 선택 카드에 스테이지 정보와 선택·해금 상태를 표시한다. |
| [StageSelectionMenuController.cs](../Assets/2.Scripts/Common/UI/StageSelectionMenuController.cs) | 챕터 페이지·해금 상태·선택한 스테이지를 표시하고 방 참가자와 선택 및 시작을 동기화한다. |
| [WoodenSignTransition.cs](../Assets/2.Scripts/Common/UI/WoodenSignTransition.cs) | 로비의 나무 표지판에서 바뀌기 전후의 그림을 순차적으로 페이드한다. |

<a id="group1"></a>

## 기본 농장

### Common (1)

`Assets/2.Scripts/Chapter01/Common`

| 파일 | 역할 |
|---|---|
| [Stage01FarmEffects.cs](../Assets/2.Scripts/Chapter01/Common/Stage01FarmEffects.cs) | 농장 캐릭터의 점프·착지·회복·결과 이펙트와 반짝임을 재생한다. |

### Stage04 · 농장 4층 (2)

`Assets/2.Scripts/Chapter01/Stage04`

| 파일 | 역할 |
|---|---|
| [FarmFourFloorsCourse.cs](../Assets/2.Scripts/Chapter01/Stage04/FarmFourFloorsCourse.cs) | 농장 네 층의 발사체·낙하 지점·회복 아이템과 재시작 타이밍을 동기화한다. |
| [StageDirectionCamera.cs](../Assets/2.Scripts/Chapter01/Stage04/StageDirectionCamera.cs) | 캐릭터의 진행 방향이 바뀌면 카메라가 앞쪽을 비추는 거리를 부드럽게 전환한다. |

<a id="group2"></a>

## 챕터 A

### Stage01 · 택배 (2)

`Assets/2.Scripts/ChapterA/Stage01`

| 파일 | 역할 |
|---|---|
| [ParcelLoadingCourse.cs](../Assets/2.Scripts/ChapterA/Stage01/ParcelLoadingCourse.cs) | 상자 공급과 투척 궤적, 튕김·적재·복귀 과정 및 성공 여부를 네트워크로 관리한다. |
| [ParcelWorkwear.cs](../Assets/2.Scripts/ChapterA/Stage01/ParcelWorkwear.cs) | 병아리의 현재 동작에 맞춰 작업복과 모자의 스프라이트 및 위치를 맞춘다. |

### Stage02 · 햄버거 (4)

`Assets/2.Scripts/ChapterA/Stage02`

| 파일 | 역할 |
|---|---|
| [BurgerKitchenPresentation.cs](../Assets/2.Scripts/ChapterA/Stage02/BurgerKitchenPresentation.cs) | 조리 중인 재료와 접시, 주문 대기 상태를 화면에 표시하고 주방 카메라를 갱신한다. |
| [BurgerOrderCard.cs](../Assets/2.Scripts/ChapterA/Stage02/BurgerOrderCard.cs) | 현재 주문의 조합에 맞춰 주문서에 필요한 재료를 표시한다. |
| [BurgerShiftCourse.cs](../Assets/2.Scripts/ChapterA/Stage02/BurgerShiftCourse.cs) | 재료 발판 착지부터 주문 제출, 제한 시간, 출구 개방까지 햄버거 스테이지를 네트워크로 진행한다. |
| [BurgerStageRules.cs](../Assets/2.Scripts/ChapterA/Stage02/BurgerStageRules.cs) | 주문별 재료 수집과 제출 방향, 오답·낙하·시간 초과·출구 개방 규칙을 계산한다. |

### Stage03 · 창문 청소 (3)

`Assets/2.Scripts/ChapterA/Stage03`

| 파일 | 역할 |
|---|---|
| [WindowCleaningChickArt.cs](../Assets/2.Scripts/ChapterA/Stage03/WindowCleaningChickArt.cs) | 공용 병아리의 현재 자세에 맞춰 청소 앞치마와 도구의 위치·모양을 바꾼다. |
| [WindowCleaningCourse.cs](../Assets/2.Scripts/ChapterA/Stage03/WindowCleaningCourse.cs) | 창문 오염 제거와 창별 진행, 점프권 회복, 시간 제한과 결과를 동기화한다. |
| [WindowCleaningStage.cs](../Assets/2.Scripts/ChapterA/Stage03/WindowCleaningStage.cs) | 창문과 얼룩의 배치·접촉 범위, 청소 진행도와 시간 경과에 따른 상태 변화를 계산한다. |

### Stage04 · 컨베이어 (3)

`Assets/2.Scripts/ChapterA/Stage04`

| 파일 | 역할 |
|---|---|
| [ConveyorCourse.cs](../Assets/2.Scripts/ChapterA/Stage04/ConveyorCourse.cs) | 컨베이어의 웨이브·화물 분류·점수·실수·시간을 호스트에서 관리하고 화면에 반영한다. |
| [ConveyorLayout.cs](../Assets/2.Scripts/ChapterA/Stage04/ConveyorLayout.cs) | 컨베이어의 웨이브별 화물 배치와 참가 인원에 따른 회복 아이템 지급 순서를 정의한다. |
| [ConveyorStage.cs](../Assets/2.Scripts/ChapterA/Stage04/ConveyorStage.cs) | 화물 이동과 분류 결과, 점프권, 점프 높이 및 안내 점프 타이밍을 계산한다. |

<a id="group3"></a>

## 챕터 B

### Common (1)

`Assets/2.Scripts/ChapterB/Common`

| 파일 | 역할 |
|---|---|
| [LabRoleHud.cs](../Assets/2.Scripts/ChapterB/Common/LabRoleHud.cs) | B1·B4의 역할 선택 패널을 제어하고, B4에서는 회전 방 전체가 보이도록 카메라를 조정한다. |

### Stage01 · 셔터 (1)

`Assets/2.Scripts/ChapterB/Stage01`

| 파일 | 역할 |
|---|---|
| [LabShutterStage.cs](../Assets/2.Scripts/ChapterB/Stage01/LabShutterStage.cs) | 빨강·파랑 전환에 따라 발판과 벽을 바꾸고 층별 셔터 통과와 가시 충돌을 판정한다. |

### Stage02 · 중력 전환 (1)

`Assets/2.Scripts/ChapterB/Stage02`

| 파일 | 역할 |
|---|---|
| [LabGravityStage.cs](../Assets/2.Scripts/ChapterB/Stage02/LabGravityStage.cs) | 중력 방향과 진행 방향을 바꾸고 스프링·낙하 발판·투사체 충돌을 처리한다. |

### Stage03 · 색상 연동 (1)

`Assets/2.Scripts/ChapterB/Stage03`

| 파일 | 역할 |
|---|---|
| [LabColorLinkStage.cs](../Assets/2.Scripts/ChapterB/Stage03/LabColorLinkStage.cs) | 담당 색상 전환에 따라 장치와 발판을 활성화하고 충돌과 발사체를 판정한다. |

### Stage04 · 회전 방 (1)

`Assets/2.Scripts/ChapterB/Stage04`

| 파일 | 역할 |
|---|---|
| [LabRotationChamberStage.cs](../Assets/2.Scripts/ChapterB/Stage04/LabRotationChamberStage.cs) | 좌우 조작 역할을 배정하고 벽·버튼·회전 레이저 판정과 보스 피해를 처리한다. |

<a id="group4"></a>

## 챕터 C

| 파일 | 역할 |
|---|---|
| [CoursePhysics.cs](../Assets/2.Scripts/ChapterC/CoursePhysics.cs) | 캐릭터의 발 위치와 접촉 정보를 읽고 특수 이동 종료 및 재시작 시 물리 상태를 복원한다. 재시작 때 진행 객체와 동기화 프레임도 초기화한다. |
| [WeaponStageController.cs](../Assets/2.Scripts/ChapterC/WeaponStageController.cs) | 무기를 얻는 새 C-1~C-3이 함께 쓰는 입력 허용, 재시작, 자리 이동과 2·3인 안내를 맡는다. |

### Stage01 · 던전 (5)

`Assets/2.Scripts/ChapterC/Stage01`

| 파일 | 역할 |
|---|---|
| [C1DungeonDialogue.cs](../Assets/2.Scripts/ChapterC/Stage01/C1DungeonDialogue.cs) | NPC 대사와 문양·버튼 순서·갈림길 단서를 대사 에셋에서 읽고 기본 문구를 제공한다. |
| [C1DungeonLayout.cs](../Assets/2.Scripts/ChapterC/Stage01/C1DungeonLayout.cs) | 씬에 배치한 던전 구역·오브젝트·콜라이더를 스테이지 판정에 쓰는 좌표와 영역으로 변환한다. |
| [C1DungeonRun.cs](../Assets/2.Scripts/ChapterC/Stage01/C1DungeonRun.cs) | 승인된 점프에 따른 대사 진행, 매·화살·색 버튼·골렘·반대말·바위·마지막 문 판정을 계산한다. |
| [C1DungeonStageController.cs](../Assets/2.Scripts/ChapterC/Stage01/C1DungeonStageController.cs) | 던전 입력과 호스트 판정 결과를 동기화하고 NPC 대사·카메라·함정·회복 아이템을 갱신한다. |
| [GoblinWalkAnimator.cs](../Assets/2.Scripts/ChapterC/Stage01/GoblinWalkAnimator.cs) | 고블린의 이동 방향과 보폭에 따라 걷기 스프라이트를 바꾼다. |

### Stage01Sword · 문지기와 검 (3)

`Assets/2.Scripts/ChapterC/Stage01Sword`

| 파일 | 역할 |
|---|---|
| [C1SwordLayout.cs](../Assets/2.Scripts/ChapterC/Stage01Sword/C1SwordLayout.cs) | 문지기 앞과 던전의 배치, 스위치와 떨어지는 회복 과일·검의 위치를 계산한다. |
| [C1SwordStageController.cs](../Assets/2.Scripts/ChapterC/Stage01Sword/C1SwordStageController.cs) | 대화, 낙하, 던전, 귀환, 입장의 차례와 가시·추락·스위치·검 획득을 호스트에서 판정하고 동기화한다. |
| [C1SwordView.cs](../Assets/2.Scripts/ChapterC/Stage01Sword/C1SwordView.cs) | 동기화된 상태로 바닥 문·창살·새장·검·말풍선을 그리고 카메라를 맞춘다. |

### Stage02 · 늑대 추격 (3)

`Assets/2.Scripts/ChapterC/Stage02`

| 파일 | 역할 |
|---|---|
| [C2RedesignedLayout.cs](../Assets/2.Scripts/ChapterC/Stage02/C2RedesignedLayout.cs) | 씬의 층·계단·장애물·늑대·회복 아이템을 읽어 추격 경로와 충돌 영역을 구성한다. |
| [C2RedesignedRun.cs](../Assets/2.Scripts/ChapterC/Stage02/C2RedesignedRun.cs) | 계단 선택과 층 전환, 늑대 추격·순찰·추월, 발판 붕괴와 접촉 사망을 계산한다. |
| [C2RedesignedStageController.cs](../Assets/2.Scripts/ChapterC/Stage02/C2RedesignedStageController.cs) | 호스트의 미로 진행 결과를 동기화하고 플레이어·늑대·회복 아이템·카메라를 갱신한다. |

### Stage02Bow · 수레와 활 (5)

`Assets/2.Scripts/ChapterC/Stage02Bow`

| 파일 | 역할 |
|---|---|
| [C2BowHazards.cs](../Assets/2.Scripts/ChapterC/Stage02Bow/C2BowHazards.cs) | 뒤에서 무너지는 천장, 돌, 불덩이, 마주 오는 수레의 움직임과 충돌을 계산한다. |
| [C2BowLayout.cs](../Assets/2.Scripts/ChapterC/Stage02Bow/C2BowLayout.cs) | 씬의 레일·천장·돌·함정·과녁·회복·활 위치와 길이 열리는 조건을 읽어 코스를 구성한다. |
| [C2BowRun.cs](../Assets/2.Scripts/ChapterC/Stage02Bow/C2BowRun.cs) | 수레 가감속과 저절로 뜨는 레일, 색 과녁과 바뀌는 길, 회복, 도착을 호스트에서 판정한다. |
| [C2BowStageController.cs](../Assets/2.Scripts/ChapterC/Stage02Bow/C2BowStageController.cs) | 점프권 0개로 시작하는 수레 주행을 호스트에서 진행하고 상태와 효과음을 동기화한다. |
| [C2BowView.cs](../Assets/2.Scripts/ChapterC/Stage02Bow/C2BowView.cs) | 동기화된 상태로 수레·활·과녁·함정·무너지는 광산을 그리고 카메라를 맞춘다. |

### Stage03 · 보스 토벌 (4)

`Assets/2.Scripts/ChapterC/Stage03`

| 파일 | 역할 |
|---|---|
| [C3RaidLayout.cs](../Assets/2.Scripts/ChapterC/Stage03/C3RaidLayout.cs) | 맵 하나의 부하·철퇴·화살·과녁·속성벽·회복 과일 배치와 시간에 따른 위치를 계산한다. |
| [C3RaidRun.cs](../Assets/2.Scripts/ChapterC/Stage03/C3RaidRun.cs) | 맵 안의 피격, 밟기, 과녁, 속성, 회복과 벽 방향 전환을 호스트에서 판정한다. |
| [C3RaidStageController.cs](../Assets/2.Scripts/ChapterC/Stage03/C3RaidStageController.cs) | 행동 선택부터 맵, 실수, 공격, 승리까지의 차례와 팀 체력을 호스트에서 진행하고 동기화한다. |
| [C3RaidView.cs](../Assets/2.Scripts/ChapterC/Stage03/C3RaidView.cs) | 동기화된 상태로 맵·보스·공격 연출·행동 카드·체력을 그리고 카메라를 맞춘다. |

### Stage03Cost · 보스 토벌 코스트판 (4)

`Assets/2.Scripts/ChapterC/Stage03Cost`

| 파일 | 역할 |
|---|---|
| [C3CostLayout.cs](../Assets/2.Scripts/ChapterC/Stage03Cost/C3CostLayout.cs) | 맵 하나의 코스트·스위치·철퇴·화살·속성 발판·문·안전 지점 배치와 시간에 따른 위치를 계산한다. |
| [C3CostRun.cs](../Assets/2.Scripts/ChapterC/Stage03Cost/C3CostRun.cs) | 맵 안의 코스트 획득, 스위치, 피격, 속성, 회복과 벽 방향 전환을 호스트에서 판정한다. |
| [C3CostStageController.cs](../Assets/2.Scripts/ChapterC/Stage03Cost/C3CostStageController.cs) | 추격, 맵 보기, 코스트 모으기, 공격 선택, 승리의 차례와 체력을 호스트에서 진행하고 동기화한다. |
| [C3CostView.cs](../Assets/2.Scripts/ChapterC/Stage03Cost/C3CostView.cs) | 동기화된 상태로 맵·보스·공격·코스트 숫자·카드·체력을 그리고 카메라를 맞춘다. |

### Stage03Staff · 늑대와 지팡이 (5)

`Assets/2.Scripts/ChapterC/Stage03Staff`

| 파일 | 역할 |
|---|---|
| [C3StaffLayout.cs](../Assets/2.Scripts/ChapterC/Stage03Staff/C3StaffLayout.cs) | 씬의 층·계단·늑대·속성 발판·문·지팡이 위치를 읽어 코스를 구성한다. |
| [C3StaffRun.cs](../Assets/2.Scripts/ChapterC/Stage03Staff/C3StaffRun.cs) | 속성 발판, 첫 문, 다리, 무너지는 바닥, 계단, 지팡이와 출구를 호스트에서 판정한다. |
| [C3StaffStageController.cs](../Assets/2.Scripts/ChapterC/Stage03Staff/C3StaffStageController.cs) | 늑대 유적의 한 번의 시도를 호스트에서 진행하고 상태와 효과음을 동기화한다. |
| [C3StaffView.cs](../Assets/2.Scripts/ChapterC/Stage03Staff/C3StaffView.cs) | 동기화된 상태로 늑대·속성·발판·문·지팡이를 그리고 카메라를 맞춘다. |
| [C3StaffWolves.cs](../Assets/2.Scripts/ChapterC/Stage03Staff/C3StaffWolves.cs) | 늑대의 서성임, 달리기, 뛰어넘기, 계단 추격, 기절, 접촉과 마지막 층 집결을 계산한다. |

### Stage04 · 수레 탈출 (5)

`Assets/2.Scripts/ChapterC/Stage04`

| 파일 | 역할 |
|---|---|
| [C4EscapeHazards.cs](../Assets/2.Scripts/ChapterC/Stage04/C4EscapeHazards.cs) | 레일 붕괴와 낙석, 역주행 수레, 불꽃 등 수레 탈출 중 위험물의 발동과 충돌을 계산한다. |
| [C4EscapeLayout.cs](../Assets/2.Scripts/ChapterC/Stage04/C4EscapeLayout.cs) | 씬의 수직 통로와 레일 경로, 천장 높이, 회복 아이템 및 함정 위치를 읽어 코스를 구성한다. |
| [C4EscapeRun.cs](../Assets/2.Scripts/ChapterC/Stage04/C4EscapeRun.cs) | 용암 상승, 수레 탑승과 경사 가감속, 자동 도약, 천장 접촉 후 속도 보정과 탈출을 처리한다. |
| [C4EscapeStageController.cs](../Assets/2.Scripts/ChapterC/Stage04/C4EscapeStageController.cs) | 탈출 입력을 호스트에서 처리하고 수레·캐릭터·붕괴·장애물 상태와 효과음을 동기화한다. |
| [C4EscapeView.cs](../Assets/2.Scripts/ChapterC/Stage04/C4EscapeView.cs) | 등반과 탑승 상태에 맞춰 카메라, 캐릭터와 수레, 함정, 낙하 잔해를 그린다. |

<a id="group5"></a>

## 챕터 D

### Stage04 · 브레인 테스트 (2)

`Assets/2.Scripts/ChapterD/Stage04`

| 파일 | 역할 |
|---|---|
| [LabBrainTestHud.cs](../Assets/2.Scripts/ChapterD/Stage04/LabBrainTestHud.cs) | 기억할 색상과 참가자별 입력 상태, 남은 시간을 퀴즈 화면에 표시한다. |
| [LabBrainTestStage.cs](../Assets/2.Scripts/ChapterD/Stage04/LabBrainTestStage.cs) | 색상 시범·암기·입력·재도전 순서를 진행하고 참가자의 정답과 통과를 판정한다. |
