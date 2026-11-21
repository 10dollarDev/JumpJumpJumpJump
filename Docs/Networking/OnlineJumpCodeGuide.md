# 공유 캐릭터 온라인 연동 코드 읽기

이 문서는 기존 착지 보충 규칙의 구현 기록이다. JUMP-23의 현재 점프권·회복 규칙과 코드 읽는 순서는 [OnlineJumpSetup.md](OnlineJumpSetup.md)를 참고한다.

기준: 2026-11-17 develop 통합·공중 연속 점프·기본 권한 총량 배분 복원 후. 팀원의 가변 점프·코요테 타임·기본/일회성 권한 목록에 기존 온라인 연동과 총량 배분을 결합했다. 미사용 기본 권한은 공중에서도 사용하며 기본 권한을 우선 소비한다. Stage Jump Count는 기본값 4인 스테이지 전체 기본 권한 수다.

## 1. 이번 변경의 범위

| 구분 | 파일 | 역할 |
| --- | --- | --- |
| 신규 | Assets/2.Scripts/Network/SharedCharacterNetworkController.cs | 방 정보·로딩·입력·통신 확인과 팀원 기능을 연결 |
| 신규 | Assets/2.Scripts/Network/SharedJumpInputGate.cs | 호스트에서 입력 발신자·순번·누른 상태·입력 구간을 검사 |
| 수정 | Assets/2.Scripts/Network/RoomConnection.cs | 최소 2명 시작 조건과 전체 로딩 성공 여부 제공 |
| 수정 | Assets/2.Scripts/Network/DirectRoomConnection.cs | 전체 로딩 결과에 따라 게임 준비 여부 설정 |
| 수정 | Assets/2.Scripts/Player/JumpPermissionManager.cs | 팀원 권한 규칙, 실제 인원 초기화·동기화, 진행 잠금, 권한 갱신 이벤트 |
| 수정 | Assets/2.Scripts/Player/PlayerMove.cs | 물리 일시 정지·재개와 방향·속도 초기화 |
| 수정 | Assets/2.Scripts/Player/PlayerJump.cs | 점프·착지 처리 잠금과 이전 점프 상태 초기화 |

NetworkBehaviour 상속, IsServer 검사, NetworkTransform·NetworkRigidbody2D 사용과 팀원 최신 코드의 기본/일회성 NetworkList는 팀원이 작성한 기능이다. 온라인 연동에서는 방의 실제 참가 인원과 안전한 입력 전달·진행 상태를 연결한다.

자동 이동과 벽 반사, 팀원의 가변 점프·코요테 타임·낙하 중력 계산과 한 프레임 한 번의 점프 성공 조건을 유지했다. 사용자 요청으로 공중에서도 미사용 기본 권한을 허용하고, 이전처럼 설정한 총량을 인원에게 순환 배분하도록 복원했다. 총량4일 때 2명은 2/2, 3명은 2/1/1, 4명은 1/1/1/1이다. 기본 권한이 없으면 지상 첫 점프와 공중 추가 점프 모두 일회성 권한을 사용한다. 팀원 테스트 UI도 기본 권한은 미사용이면 활성, 일회성 권한은 기본 권한을 모두 쓴 뒤 지면 잠금이 없으면 활성으로 표시한다.

팀원이 수정한 단독 테스트 UI·원본 테스트 씬과 새 JumpPermissionPickup도 받아들였다. 온라인 씬에 테스트 OnGUI를 추가하지 않았다. RoomMenuController와 DirectTestBuildGuard는 변경하지 않았고 새 패키지를 설치하지 않았다.

## 2. 데이터가 담당하는 일

### 방 정보와 게임 진행 상태

| 데이터 | 의미 |
| --- | --- |
| RoomConnection.State | 방 연결과 씬 이동의 단계 |
| RoomConnection.Players | 현재 실제 연결된 참가자 목록. 각 PC에서 유지되던 기존 데이터 |
| RoomConnection.IsGameReady | 전체 게임 씬 로딩이 시간 초과 없이 성공했는지 여부 |
| SharedGamePhase / phase | 공유 캐릭터의 진행 단계. NetworkVariable로 호스트 결정을 전달 |
| gameplayEnabled | 현재 PC에서 이동·점프·권한 처리를 허용하는지 여부 |

SharedGamePhase는 Loading, Playing, WaitingForConnection, WaitingForPlayers, LoadFailed, Disconnected를 제공한다. 예를 들어 방의 State는 Playing이고 IsGameReady는 true여도, 통신 대기 중이면 phase는 WaitingForConnection이고 gameplayEnabled는 false다. 연결을 유지하면서 게임 처리를 멈출 수 있도록 나뉜다.

### 참가자와 권한

| 데이터 | 의미 |
| --- | --- |
| ClientId | NGO가 부여한 연결 식별자 |
| 슬롯 0/1/2/3 | 현재 참가자 목록 순서에 대응하는 A/B/C/D |
| roster | 호스트가 이번 시작·재시작에 적용한 참가자 ID 순서의 보관본 |
| synchronizedPlayerCount | 게임 권한 배분에 적용한 인원. NetworkVariable |
| stageJumpCount | Inspector의 Stage Jump Count. 전체 참가자가 나눌 기본 권한 총량, 1~4·기본값4 |
| nextRefillPlayer | 다음 착지 보충을 시작할 슬롯. NetworkVariable |
| basicPermissions | 참가자별 기본 권한의 소유자와 사용 여부를 담는 NetworkList |
| oneTimePermissions | 아이템으로 획득한 권한의 소유자·원본 아이템 ID를 담는 NetworkList |
| hasPerformedFirstJump / initialJumpLocked | 첫 점프 여부와 지면 조건 잠금을 동기화하는 NetworkVariable |
| LocalPlayerSlot | 현재 PC가 기존 Players 목록에서 차지하는 슬롯. 없으면 -1 |

ClientId와 슬롯은 다르다. ClientId가 2인 참가자가 이탈 후 재배분을 거쳐 B 슬롯인 1번을 담당할 수 있다. 새로운 참가자 목록 전송 체계를 만든 것은 아니다. 기존 Players를 읽어 게임에 사용할 순서를 보관하고 비교한다.

1명만 남아 대기할 때 JumpPermissionManager.PlayerCount는 마지막으로 적용했던 2~4명 값을 유지한다. 실제 연결 인원 표시는 RoomConnection.Players.Count를 읽는다.

### 입력과 통신 확인

| 데이터 | 의미 |
| --- | --- |
| localSequence / sequences | 각 PC가 보내는 누르기·떼기의 순번과 호스트가 참가자별로 마지막 기록한 순번 |
| inputWindow | 권한 보충·통신 대기·재시작 전의 늦은 입력을 구별하는 구간 번호. NetworkVariable |
| localPressed / pressedClients | 현재 누른 상태인지 기록. 키를 떼지 않은 반복 누르기 처리 방지 |
| heartbeats | 호스트가 각 참가자의 확인 요청을 마지막으로 받은 시각 |
| hostReachable | 참가자가 호스트의 응답을 최근에 받았다고 보고했는지 여부 |
| lastHostHeartbeat | 현재 참가자가 호스트의 확인 응답을 마지막으로 받은 시각 |

sequence는 입력의 순서이고, inputWindow는 입력이 발생한 권한·진행 구간이다. 예를 들어 권한 보충 전 구간 10에서 누른 입력이 보충 후 구간 11에 도착하면 새 권한을 소비시키지 않고 거절한다. 다음 보충까지 입력을 예약하는 방식이 아니다.

누르기는 권한 사용, 떼기는 가변 점프 종료로 전달한다. 입력 구간이 바뀌어도 기존 누르기의 떼기는 전달한다. 실제 상승을 끝낼 수 있는지는 PlayerJump가 현재 jumpButtonOwner와 발신 슬롯을 비교해 결정한다.

## 3. RoomConnection.cs

| 항목 | 구분 | 변경 내용 |
| --- | --- | --- |
| IsGameReady | 추가 속성 | 전체 게임 씬 로딩 성공 여부를 읽기용으로 제공 |
| SetGameReady(bool) | 추가 메서드 | 준비 여부가 바뀌면 저장하고 기존 Changed 이벤트로 알림 |
| CanStartGame | 수정 속성 | Hosting 조건에 실제 참가자 최소 2명 조건 추가 |
| SetState(...) | 수정 메서드 | Playing을 벗어나면 IsGameReady를 false로 초기화 |

Players, Changed, SetPlayers는 기존 기능이다. 이번에는 게임 컨트롤러도 기존 Changed 알림을 구독한다. SetGameReady는 부모 클래스의 protected 메서드이므로 이후 Steam 연결 제공자에서도 같은 규격을 사용할 수 있다.

## 4. DirectRoomConnection.cs

수정한 메서드는 OnSceneEvent다. 해당 게임 씬의 LoadEventCompleted를 받으면 기존처럼 RoomState.Playing을 적용하고, ClientsThatTimedOut에 참가자가 있는지 검사해 SetGameReady(!timedOut)를 추가 호출한다.

시간 초과가 있으면 상태 문구는 영어로 게임이 정지됐다고 안내하고 IsGameReady는 false다. 따라서 RoomState.Playing만 보고 캐릭터를 움직이지 않는다. Create·Join·Leave·IP 조회·승인·StartGameAsync의 기존 연결 방식은 이번에 바꾸지 않았다.

## 5. JumpPermissionManager.cs

### 추가 데이터와 공개 함수

| 항목 | 기능 |
| --- | --- |
| synchronizedPlayerCount | 실제 게임 인원을 참가자들에게 동기화 |
| onlineManaged | 온라인 컨트롤러가 초기화·입력을 담당하는지 표시 |
| gameplayEnabled | 권한 사용과 착지 보충 허용 여부 |
| PermissionsGranted | 최초 배분·착지 복원·일회성 아이템 획득 후 발생하는 C# 이벤트 |
| PrepareOnlineGame() | 온라인 모드를 설정하고 권한 사용을 잠금 |
| InitializeOnlineGame(count) | 스폰된 호스트에서 2~4명을 검사하고 인원 적용 후 ResetForStageRestart 호출 |
| SetGameplayEnabled(bool) | 권한 소비·착지 보충 허용 여부 변경 |

PermissionsGranted 자체가 네트워크로 전송되는 이벤트는 아니다. 호스트 컨트롤러가 이 이벤트를 받아 inputWindow를 갱신하고, 갱신된 NetworkVariable 값이 참가자들에게 전달된다.

### 기존 메서드의 변경

| 메서드·속성 | 변경 내용 |
| --- | --- |
| PlayerCount | 네트워크 스폰 후 동기화된 인원 반환. 스폰 전에는 Inspector 값 반환 |
| StageJumpCount | 스폰 후 기본 권한 목록의 수 반환. 사용한 권한도 포함되며 초기화 전에는 0일 수 있음 |
| NextRefillPlayerIndex | 다음 보충을 시작할 동기화된 참가자 슬롯 반환 |
| OnNetworkSpawn() | 단독 테스트만 즉시 배분. 온라인은 전체 로딩 완료 후 InitializeOnlineGame 호출을 기다림 |
| Update() | 온라인에서는 Q/W/E/R 차단. 에디터·Development Build에서만 컴파일 |
| TryUsePermission() | 진행 잠금과 첫 점프의 지면 조건 확인 후 기본 권한을 우선 사용. 없으면 지상 첫 점프·공중 추가 점프 모두 일회성 권한 사용. 성공한 참가자를 가변 점프 소유자로 전달 |
| TryGrantOneTimePermission() | 진행 잠금·중복 아이템 검사 후 일회성 권한 추가, PermissionsGranted 알림 |
| OnPlayerLanded() | 미사용 권한을 보존하고 사용한 수만 다음 슬롯부터 순환 보충. 개인 상한은 총량/인원의 올림. 입장 순 정렬·첫 점프 상태 초기화·알림 |
| ResetForStageRestart() | 남은 아이템 복원·두 권한 목록 초기화·설정 총량을 A부터 순환 배분·다음 보충 순서와 점프 상태 초기화 후 알림 |
| FixedUpdate() | 호스트가 플레이 중 첫 점프의 지면·코요테 타임 조건을 검사하여 잠금 동기화 |
| GetBasicPermissionOwner / IsBasicPermissionReserved | 기본 권한 표시 슬롯의 소유자·사용 상태 조회 |
| GetBasicOwnedCount / GetBasicActiveCount / GetBasicReservedCount | 참가자별 기본 권한 전체·미사용·사용 수 조회 |
| GetOneTimeCount / CanPlayerJumpNow | 참가자별 일회성 권한 수·현재 사용 가능 여부 조회 |
| FindActiveBasicPermission / FindOneTimePermission | 권한 소비 시 해당 참가자 권한의 목록 위치 검색 |
| RestoreAllOneTimePickups / RestorePickup | 재시작·일회성 권한 소비 시 원본 네트워크 아이템 복원 |
| ConfigurePlayerCount() | 온라인에서는 수동 변경 차단. 단독 호스트 인원 변경 시 동기화 값도 갱신 |
| SetTwoPlayers / SetThreePlayers / SetFourPlayers | 기존 테스트 메뉴. 관련 구현을 에디터에서만 컴파일 |

기본 권한에는 소유자와 IsReserved, 일회성 권한에는 소유자와 PickupNetworkObjectId가 있다. 두 구조체는 INetworkSerializable과 값 비교를 구현한다. ResetForStageRestart → TryUsePermission → OnPlayerLanded를 따라 읽고, 아이템은 JumpPermissionPickup.OnTriggerEnter2D → TryGrantOneTimePermission → RestorePickup을 이어 읽는다. 기본 점프 총량 설정은 이전과 같은 stageJumpCount이며, 02_Game의 PlayerMoveTestPlayer → JumpPermissionManager → Stage Jump Count에서 재생 전에 변경한다. NextRefillPlayerIndex도 복원했다. 이전 GetPermissionCount와 ResetPermissions의 역할은 현재 목록 조회와 ResetForStageRestart가 맡는다.

## 6. PlayerMove.cs

| 항목 | 구분 | 변경 내용 |
| --- | --- | --- |
| gameplayEnabled | 추가 필드 | 이동·벽 반사 처리 허용 여부 |
| originalSimulated | 추가 필드 | 최초 Rigidbody2D.simulated 설정 보관 |
| pausedVelocity / pausedAngularVelocity | 추가 필드 | 일시 정지 직전 속도·각속도 보관 |
| SetGameplayEnabled(bool) | 추가 메서드 | 정지 시 속도를 보관하고 simulated=false. 재개 시 원래 설정과 저장 속도를 복원하고 가로 이동 속도 적용 |
| ResetMovement() | 추가 메서드 | 호스트에서 최초 이동 방향으로 되돌리고 저장된 속도와 실제 속도 초기화 |
| EnsureBody() | 추가 메서드 | Rigidbody2D와 원래 설정을 한 번 확보. 다른 컴포넌트의 Awake에서 먼저 호출해도 대응 |
| Awake() | 수정 메서드 | 직접 GetComponent 대신 EnsureBody 호출 |
| OnNetworkSpawn() | 수정 메서드 | 이동 방향은 준비하되 gameplayEnabled일 때만 가로 속도 적용 |
| FixedUpdate / OnCollisionEnter2D | 수정 메서드 | gameplayEnabled일 때만 기존 이동·벽 반사 처리 |
| SetHorizontalVelocity() | 주석 추가 | 기존 세로 속도를 유지하며 가로 속도만 적용하는 로직 유지 |

물리를 멈추는 이유는 이동 함수의 실행만 막아도 중력에 의한 낙하는 계속될 수 있기 때문이다. 시작 위치로 되돌리는 처리는 네트워크 컨트롤러가 맡으며 ResetMovement는 방향과 속도를 맡는다.

## 7. PlayerJump.cs

| 항목 | 구분 | 변경 내용 |
| --- | --- | --- |
| gameplayEnabled | 추가 필드 | 점프와 착지 처리 허용 여부 |
| SetGameplayEnabled(bool) | 통합 함수 | 허용 여부 변경. 대기 진입 시 StopJumpHold(false)로 상승 속도를 자르지 않고 누르기 유지 해제 |
| ResetForStageRestart() | 팀원 함수 유지 | 누르기 소유자·세로 속도·접지 시간·중력 초기화 |
| FixedUpdate() | 통합 함수 | 대기 중에는 팀원의 접지·가변 점프·중력 갱신 중지 |
| TryJumpFromPermission(playerIndex) | 통합 함수 | 진행 잠금 확인 후 팀원의 점프 속도 적용·누르기 소유자 기록 |
| ReleaseJumpForPlayer(playerIndex) | 팀원 함수 유지 | 현재 소유자의 떼기만 허용하고 상승 종료 |
| CanStartInitialJump / IsGrounded | 통합 함수 | 지면·코요테 타임 검사. 상승 중 접지와 자기 몸·Trigger를 제외하여 아이템을 지면으로 오인하지 않음 |
| UpdateGroundState / UpdateJumpHold / StopJumpHold / UpdateGravity | 팀원 함수 유지 | 접지 전환·유지 가속·누르기 종료·낙하 중력 처리 |

일시 정지는 위치·속도·착지 주기·남은 권한을 유지하되 누르기 유지 상태는 해제한다. 재시작에서는 권한 관리자의 ResetForStageRestart가 점프의 같은 이름 함수를 호출한다. 온라인 컨트롤러에 별도 ResetJumpState 호출은 남겨두지 않는다.

## 8. SharedJumpInputGate.cs: 새 입력 검사 클래스

이 클래스는 MonoBehaviour나 NetworkBehaviour가 아니다. 호스트 컨트롤러가 직접 생성해서 사용하는 일반 C# 클래스다. 씬에 별도 컴포넌트로 붙이지 않는다.

| 메서드 | 기능 |
| --- | --- |
| SetPlayers(clientIds) | 현재 참가자 순서를 ClientId → A/B/C/D 슬롯으로 저장하고 이전 순번·누른 상태 정리 |
| ClearPressed() | 통신 대기 진입 시 누른 상태 정리. 순번 기록은 유지 |
| TryAccept(...) | 참가자 확인 → 중복·역순 순번 검사 → 떼기 처리 → 현재 구간 검사 → 새 누르기 확인 → 슬롯 반환 |

TryAccept의 true는 게임에 전달할 누르기 또는 떼기가 있다는 뜻이다. 떼기는 실제 누르기 기록을 제거한 경우에만 true와 발신 슬롯을 반환하며 입력 구간 일치는 요구하지 않는다. 새 누르기는 현재 구간 일치와 중복 누르기 여부를 모두 검사한다.

## 9. SharedCharacterNetworkController.cs: 새 연결 중심 클래스

게임 씬의 공유 캐릭터에 붙는다. 각 PC가 가진 컴포넌트 참조와 초기 위치·회전·크기를 보관하며, 실제 물리와 권한 판정은 호스트에서 수행한다.

### 전체 메서드 목록

| 메서드 | 실행 계기·역할 |
| --- | --- |
| Awake() | Unity 씬 초기화. 참조·초기 Transform 보관, 온라인 준비, 이동·점프·권한 잠금 |
| OnNetworkSpawn() | NGO 스폰. 기존 RoomConnection 확보, 방·진행 단계·권한 보충 이벤트 구독, 현재 상태 반영 |
| Update() | 참가자 확인 요청, 호스트의 통신 상태 판단, 실행 허용 적용, 선택 Text 갱신, Space 누르기·떼기 확인 |
| SendLocalInput(pressed) | 로컬 순번을 올리고 현재 inputWindow와 입력 상태를 호스트 RPC로 전달 |
| SubmitJumpInputRpc(...) | 호스트에서 실제 SenderClientId와 진행·통신·입력을 검사하고 누르기는 TryUsePermission, 떼기는 ReleaseJumpForPlayer 호출 |
| ReportHeartbeatRpc(canHearHost) | 참가자 → 호스트. 요청 도착 시각과 참가자의 호스트 응답 수신 여부 기록, 해당 참가자에게 확인 응답 |
| HostHeartbeatRpc(...) | 호스트 → 요청 참가자. 참가자가 마지막 호스트 응답 시각 갱신 |
| OnRoomChanged() | 기존 방 Changed 콜백. 종료·로딩 실패·최초 시작·명단 변경을 판단 |
| RosterMatches() | 이번 게임에 적용한 roster와 현재 Players의 수·ID 순서 비교 |
| RestartStage() | 최초 시작 또는 최종 이탈 후 현재 명단 적용, 초기 위치·물리·점프·권한 초기화. 2명 미만이면 대기 |
| AdvanceInputWindow() | 호스트가 오래 지연된 입력을 무효화할 새 구간 번호 발행 |
| SetPhase(value) | 호스트 진행 단계 갱신. 대기 진입 시 과거 입력 구간과 누른 상태 정리 |
| OnPhaseChanged(previous,current) | NetworkVariable 변경 콜백. 받은 진행 단계를 실행 허용에 반영 |
| ApplyGameplayState() | 스폰·방·로딩·진행 단계·호스트 응답·인원 일치 조건을 검사해 세 팀원 컴포넌트의 실행 허용 변경 |
| FindLocalSlot() | 기존 Players.IsLocal로 현재 PC의 슬롯 조회 |
| AllPlayersResponsive(now) | 호스트가 각 참가자의 최근 요청과 호스트 응답 수신 여부 검사 |
| IsHostResponsive(now) | 참가자가 마지막 호스트 응답 시각 검사. 호스트 자신은 true |
| OnApplicationFocus(focused) | 창 포커스를 잃었을 때 남아 있는 누른 상태 해제 입력 전달 |
| GetStatus() | 현재 상태에 맞는 영어 문구 제공 |
| OnNetworkDespawn() | NGO 스폰 해제 시 Cleanup과 SDK 기본 정리 호출 |
| OnDestroy() | 파괴 시에도 Cleanup과 SDK 기본 정리 호출 |
| Cleanup() | 방·단계·권한 이벤트 구독 해제, 이동·점프·권한 잠금과 로컬 입력 상태 정리 |

공개 속성은 Phase, LocalPlayerSlot, Status 세 개다. statusText는 직접 만든 TMP Text를 선택적으로 연결하는 필드이며 자동으로 UI를 만들지 않는다.

### Update를 읽는 순서

1. 네트워크 스폰 여부를 검사한다.
2. 참가자는 0.5초마다 확인 요청을 보낸다.
3. 호스트는 응답이 정상인지 판단해 Playing 또는 WaitingForConnection을 적용한다.
4. 현재 PC의 이동·점프·권한 허용 여부를 갱신한다.
5. 연결된 Text가 있으면 상태 문구를 갱신한다.
6. 플레이 허용·창 포커스·키보드 조건이 맞을 때만 Space를 처리한다.

통신 대기 중에도 2~3번은 계속 실행한다. 게임 처리 허용값을 꺼서 정지하므로 연결 회복을 감지할 수 있다. Space 입력은 발생 시 RPC로 보내며 0.5초마다 모아서 보내지 않는다.

### RestartStage를 읽는 순서

1. Loading 단계로 변경해 플레이를 잠근다.
2. 현재 Players를 roster와 입력 검사의 슬롯 배정에 적용한다.
3. 이전 입력 구간을 무효화한다.
4. 2명 미만이면 WaitingForPlayers로 바꾸고 반환한다. 이 경우 1인용 배분·위치 초기화를 진행하지 않는다.
5. 현재 참가자의 통신 확인 기록을 준비한다.
6. ResetMovement로 이동 방향과 속도를 초기화한다.
7. Rigidbody2D 위치·회전을 복원하고 NetworkTransform.Teleport로 초기 Transform을 적용한다.
8. InitializeOnlineGame → ResetForStageRestart로 설정한 기본 권한 총량을 현재 인원에게 배분하고 일회성 권한·아이템·점프 상태를 초기화한다.
9. 통신 상태에 따라 Playing 또는 WaitingForConnection을 적용한다.

이 함수는 처음 시작할 때도 사용한다. 현재 정적인 테스트 맵에서는 캐릭터를 초기화하며 씬을 다시 로딩하지 않는다. 이후 타이머·체크포인트·움직이는 장애물을 추가하면 그 초기화도 재시작 흐름에 연결해야 한다.

## 10. 추천 읽기 순서: 한 기능의 호출을 끝까지 따라가기

### 첫 번째: 게임 시작

```text
캐릭터 Awake → 온라인 준비·물리 잠금
캐릭터 OnNetworkSpawn → 방 Changed 구독
DirectRoomConnection.OnSceneEvent → SetGameReady(true)
RoomConnection.Changed → SharedCharacterNetworkController.OnRoomChanged
RestartStage → InitializeOnlineGame → ResetForStageRestart
SetPhase(Playing) → ApplyGameplayState → 각 SetGameplayEnabled(true)
```

이 흐름으로 왜 먼저 로딩한 호스트가 혼자 이동하지 않는지, 왜 Inspector 인원 대신 방 인원을 쓰는지 이해한다.

### 두 번째: Space 한 번

```text
현재 PC의 Update → FindLocalSlot → 누르기 전송
SendLocalInput → SubmitJumpInputRpc(호스트)
실제 SenderClientId 확인 → SharedJumpInputGate.TryAccept
JumpPermissionManager.TryUsePermission(slot)
PlayerJump.TryJumpFromPermission(slot) → 성공 시 기본 권한 사용 기록 또는 일회성 권한 소비
Space 떼기 → 같은 RPC와 입력 검사 → PlayerJump.ReleaseJumpForPlayer(slot)
NetworkTransform으로 위치 전달, NetworkList·NetworkVariable로 권한과 상태 전달
```

마지막 위치·권한 전송은 SDK가 담당한다. 컨트롤러가 매번 직접 참가자 위치를 계산해 전송하는 메서드를 새로 만든 것은 아니다. 호스트 자신의 입력도 같은 RPC 검사 경로로 처리한다.

다음으로 PlayerJump.FixedUpdate → OnPlayerLanded → PermissionsGranted → AdvanceInputWindow를 따라가면 착지 보충과 늦은 입력 처리가 연결된다.

### 세 번째: 잠깐 통신이 멈춘 경우

```text
ReportHeartbeatRpc 요청·HostHeartbeatRpc 응답
최근 응답 없음 → WaitingForConnection
ApplyGameplayState → 이동·점프·권한 잠금
기존 NGO 연결 안에서 응답 회복 → Playing → 저장 상태로 재개
```

기본 3초는 게임 일시 정지 판단 기준이다. 현재 UnityTransport의 최종 연결 종료 제한은 30초로 서로 다른 설정이다. 명시적 Leave는 통신 시간 초과를 기다리지 않고 최종 이탈로 반영될 수 있다.

### 네 번째: 최종 이탈

```text
기존 방 연결 이벤트 → RoomConnection.Players 갱신 → Changed
OnRoomChanged → RosterMatches가 false → RestartStage
남은 2~4명: 현재 순서로 슬롯 재배정·시작 상태 복원·권한 재배분
호스트만 남음: WaitingForPlayers로 정지 → DirectRoomConnection이 같은 방을 유지하며 로비로 이동
```

완전히 끊긴 참가자의 자동 재입장, 진행 중 신규 참가, 호스트 이전은 구현하지 않았다. 호스트 연결이 종료되면 기존 방 종료 처리를 따른다.

## 11. 읽을 때 확인할 네 가지

각 메서드마다 다음 질문에 답하면 된다.

1. 누가 실행하는가: 각 PC, 현재 입력 PC, 호스트, RPC를 받은 참가자 중 어디인가?
2. 무엇이 호출하는가: Unity 생명주기, NGO 스폰·RPC·NetworkVariable, 기존 C# 이벤트, 직접 함수 호출 중 무엇인가?
3. 무엇을 바꾸는가: 로컬 변수, 호스트의 검사 기록, NetworkVariable, Rigidbody2D 중 무엇인가?
4. 다음에 어떤 함수가 실행되는가: 다른 스크립트로 넘어가는 호출까지 따라간다.

NetworkVariable.Value는 네트워크로 전달할 상태이고, Dictionary·List·일반 bool은 자동으로 동기화되지 않는다. readonly NetworkVariable는 변수 객체 참조의 재대입을 막는 선언이며 Value 변경을 막는 선언은 아니다.

중단점은 처음에는 OnRoomChanged, RestartStage, SubmitJumpInputRpc, TryAccept, TryUsePermission, ApplyGameplayState에 두면 좋다. 한쪽을 중단점으로 오래 멈추면 다른 쪽에서는 확인 요청이 끊긴 것으로 판단할 수 있으므로 실제 통신 장애와 구분한다.

## 12. 씬·딜레이 설정·문서

- 02_Game: 바닥·좌우 벽·공유 캐릭터를 원본 단독 테스트에서 복사하고 온라인 컨트롤러를 연결했다. 같은 캐릭터의 PlayerJump 참조를 연결했다. 기존 카메라는 유지했다.
- 온라인 게임 씬에는 별도의 NetworkManager, 자동 StartHost, JumpPermissionTestUI를 넣지 않았다. 01_Room의 NetworkSystem이 씬 이동 후 유지된다.
- 2026-11-16 현재 01_Room의 Tick Rate는 30에서 50으로 변경되어 있다.
- 현재 02_Game의 Position Lerp Smoothing은 꺼져 있고 Interpolate는 켜져 있다. Position Max Interpolation Time은 0.1, Fixed Timestep은 0.02다. 이 설정값의 지연 감소량은 측정하지 않았다.
- 새 스크립트의 .meta 두 개는 Unity가 스크립트와 씬 참조를 식별하는 데 사용하는 파일이다.
- OnlineJumpSetup.md를 새로 작성하고 RoomCodeGuide.md·RoomSetup.md의 로딩 판정·인원 조건·게임 씬 안내를 갱신했다.
- 이 읽기 문서를 새로 작성했다. 임시 씬 준비·자동 검증 스크립트는 Assets에서 제거했고 Library의 검증 자료는 게임 빌드에 포함되지 않는다.

일반 게임 로직인 온라인 컨트롤러와 입력 검사는 이후 Steam에서도 사용할 부분이다. JJJJ_DIRECT_TEST로 제외되는 직접 연결 구현과 구분한다. Q/W/E/R 입력은 UNITY_EDITOR 또는 DEVELOPMENT_BUILD 조건이며, Inspector 인원 변경 메뉴는 UNITY_EDITOR 조건이다.

## 13. 검증 기록을 읽는 범위

2026-11-17 통합 시 실제 SDK를 참조한 C# 컴파일과 Unity 에디터 로그의 소스 재컴파일·NGO 코드 생성 성공을 확인했다. 이후 총량 배분 복원·아이템 Trigger 지면 오인 수정·일회성 권한의 지상 시작 허용 후 Library/NetworkingValidation/MergeChecks 대역 검증 352개와 에디터·개발·출시 조건 C# 컴파일을 확인했다. 별도 최소 프로젝트에서 실제 PlayerJump 소스와 Unity Physics2D 질의를 사용하는 물리 검사 5개도 통과했다. 이 물리 검사에서 네트워크 생명주기는 대역으로 처리했다. 실제 MPPM 여러 인스턴스·WAN·Steam은 다시 확인하지 않았다. Unity 재생을 종료하고 최신 스크립트 컴파일 후 테스트한다.

이전 고정 점프 구현 당시에는 166개 온라인 상태 대역 검사와 10개 로딩 준비 대역 검사, MPPM 2·3인 확인을 수행했다. 그때의 전체 권한 4개 배분 수치와 고정 점프 결과는 현재 팀원 규칙의 검증 기록으로 사용하지 않는다.

이후 저장된 Tick Rate 50·Position Lerp Smoothing 꺼짐에 대한 FPS·RTT·체감 지연 개선 수치를 확인한 기록은 아니다. 실제 WAN 패킷 손실, Steam 경로, 최종 출시 플레이어 빌드는 별도 검수 대상이다.
