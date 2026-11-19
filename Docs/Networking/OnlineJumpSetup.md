# 공유 캐릭터 온라인 조작 연동

스크립트별 변경 메서드와 추천 읽기 순서는 [OnlineJumpCodeGuide.md](OnlineJumpCodeGuide.md)에 정리했다.

게임 중 나간 PC의 타이틀 복귀·종료 사유 표시·재접속과 게임 나가기 버튼 연결은 [TitleReturnSetup.md](TitleReturnSetup.md)를 참고한다.

## 이번 작업의 동작

방의 `RoomConnection.Players`를 그대로 읽어 실제 2~4명의 순서에 A/B/C/D 권한을 배정한다. 별도의 참가자 목록을 다시 전송하지 않는다. 전원이 게임 씬을 로딩한 뒤 호스트가 권한을 초기화하고 공유 캐릭터의 자동 이동을 허용한다.

2026-11-17 develop 통합 후에는 팀원의 최신 가변 점프·코요테 타임·권한 규칙을 사용한다. 각 PC는 Space 누르기와 떼기를 호스트에 보낸다. 호스트는 NGO의 실제 발신자 ID로 슬롯을 찾고 누르기는 `TryUsePermission`, 떼기는 `ReleaseJumpForPlayer`로 전달한다. 한 프레임에 한 번만 점프에 성공하는 조건은 유지한다.

기본 권한은 Inspector의 Stage Jump Count로 설정한 총량을 실제 참가자에게 나눈다. 기본값은 4개이며 2명은 A:2/B:2, 3명은 A:2/B:1/C:1, 4명은 각자 1개다. 1~4개로 설정할 수 있고 나머지는 A부터 순서대로 배분한다. 첫 점프와 공중 점프 모두 해당 참가자의 미사용 기본 권한을 먼저 사용한다. 기본 권한이 없으면 아이템으로 얻은 일회성 권한으로 지상 첫 점프와 공중 추가 점프 모두 가능하다. 첫 점프의 지면·코요테 타임 조건은 권한 종류와 관계없이 유지한다. 착지하면 미사용 기본 권한은 보존하고, 부족한 수만 다음 참가자부터 순환 보충한다. 개인 보충 상한은 총량/인원의 올림값이다. 일회성 권한은 사용하거나 스테이지를 재시작할 때 원래 아이템을 복원한다.

## 변경한 스크립트

| 파일 | 변경 내용 |
| --- | --- |
| RoomConnection.cs | 최소 2명 시작 조건, 전체 씬 로딩 성공을 나타내는 IsGameReady 추가 |
| DirectRoomConnection.cs | LoadEventCompleted의 시간 초과가 없을 때만 IsGameReady 활성화 |
| SharedCharacterNetworkController.cs | 로딩 대기, 실제 인원 초기화, Space RPC, 통신 확인, 정지·회복·재시작 연결 |
| SharedJumpInputGate.cs | 발신자 슬롯 확인, 중복·역순·키 반복·이전 권한 구간의 지연 입력 차단 |
| JumpPermissionManager.cs | 팀원의 기본·일회성 NetworkList 유지, 실제 참가 인원 동기화, 온라인 초기화·진행 잠금·권한 갱신 이벤트 연결 |
| PlayerMove.cs | SetGameplayEnabled / ResetMovement 추가. 일시 정지 중 속도를 보관하고 물리를 멈춤 |
| PlayerJump.cs | 팀원의 가변 점프·코요테 타임 유지, SetGameplayEnabled로 대기 중 처리와 누르기 유지 정리 |

## 씬 설정

`Assets/1.Scenes/Network/02_Game.unity`에는 기존 단독 테스트의 바닥·좌우 벽·공유 캐릭터가 연결되어 있다. 팀원이 변경한 `Assets/Tests/PlayerMoveSpriteTest.unity`와 아이템·테스트 UI도 유지했다. 온라인 씬에 NetworkManager·자동 StartHost·JumpPermissionTestUI는 추가하지 않는다. NetworkSystem은 01_Room에서 유지된다.

캐릭터의 컴포넌트:

- Rigidbody2D, BoxCollider2D, SpriteRenderer
- NetworkObject, NetworkTransform, NetworkRigidbody2D
- PlayerMove, PlayerJump, JumpPermissionManager
- SharedCharacterNetworkController

NetworkTransform은 서버 권한 방식으로 위치를 전송한다. 기본·일회성 권한은 NetworkList, 참가 인원·다음 보충 순서·첫 점프 여부·초기 점프 잠금·진행 단계는 NetworkVariable로 전송한다. JumpPermissionManager의 Player Jump에는 같은 캐릭터의 PlayerJump가 연결되어 있다. Player Count는 온라인에서 실제 방 인원으로 덮어쓴다. StageJumpCount 속성은 호스트가 배분한 기본 권한 목록의 수를 반환한다. 목록에는 사용한 권한도 포함되므로 남은 권한 수와 다르며, 초기화 전에는 0일 수 있다.

기본 점프 총량 설정: 재생을 종료한 상태에서 02_Game 씬의 PlayerMoveTestPlayer를 선택하고, JumpPermissionManager 컴포넌트의 **Stage Jump Count**를 변경한 뒤 씬을 저장한다. 필드 이름은 이전과 같은 `stageJumpCount`다. 씬에 저장한 값을 사용하므로 테스트 전 Inspector에서 확인한다. Player Count는 온라인에서 실제 참가 인원으로 결정되므로 점프 총량 조절에 사용하지 않는다. 총량 설정은 다음 게임 시작·스테이지 초기화 때 적용한다.

아이템을 테스트하려면 팀원 테스트 씬의 JumpItem_PlayerA/B를 참고하여 게임 씬에 SpriteRenderer·Trigger Collider2D·NetworkObject·JumpPermissionPickup을 가진 오브젝트를 배치한다. Player Index는 현재 A/B/C/D 슬롯인 0~3으로 설정한다. 처음부터 씬에 배치한 NetworkObject는 별도 동적 생성 프리팹 등록 없이 NGO 씬 전환으로 동기화된다. PlayerJump의 지면 검사는 아이템을 포함한 모든 Trigger를 제외하므로 아이템 복원·재접촉으로 착지 보충이 발생하지 않는다.

현재 02_Game의 캐릭터에는 필요한 컴포넌트가 연결되어 있으므로 다시 배치할 필요가 없다. 이후 다른 게임 씬을 만들 때 위 컴포넌트를 공유 캐릭터 하나에 함께 배치하고 Player Jump 참조를 연결한다. NetworkSystem을 게임 씬에 중복 배치하지 않는다.

## 직접 만들어 연결할 UI

게임 씬에 상태 문구를 표시하고 싶다면 Canvas와 TMP Text를 직접 만든다. 캐릭터의 SharedCharacterNetworkController에서 **Status Text**에 그 Text를 연결한다. 연결하지 않아도 게임 로직은 동작한다. 상태 문구는 영어다. 새 UI나 OnGUI는 코드에서 만들지 않는다.

권한 UI는 같은 캐릭터의 JumpPermissionManager에서 아래 값을 읽으면 된다.

- `PlayerCount`: 마지막으로 게임에 적용한 2~4명의 권한 배분 인원. 1명만 남아 대기 중이면 이전 값이 유지된다. 실제 연결 인원 표시는 `RoomConnection.Players.Count`를 사용한다.
- `StageJumpCount`, `GetBasicPermissionOwner(slot)`, `IsBasicPermissionReserved(slot)`: 기본 권한의 수·소유자·이번 착지 주기의 사용 여부
- `GetBasicActiveCount(player)`, `GetBasicReservedCount(player)`: 참가자별 미사용·사용한 기본 권한 수
- `OneTimePermissionCount`, `GetOneTimeCount(player)`: 남은 일회성 권한 수
- `NextRefillPlayerIndex`: 다음 착지 보충을 시작할 참가자 슬롯
- `HasPerformedFirstJump`, `IsInitialJumpLocked`: 이번 착지 주기의 첫 점프 여부와 지면 조건 잠금
- SharedCharacterNetworkController의 `LocalPlayerSlot`: 현재 PC의 슬롯, 아직 없으면 -1
- `Phase`, `Status`: 현재 진행 단계와 영어 상태 문구

## 통신이 잠시 끊기는 경우

참가자가 0.5초 간격으로 확인 요청을 보내면 호스트가 그 참가자에게 응답한다. 마지막 응답 후 기본 3초가 지나거나 참가자가 호스트 응답을 받지 못한다고 보고하면 호스트가 플레이를 멈춘다. **Connection Wait Seconds**는 게임의 일시 정지 판단 시간이며 NGO의 최종 연결 종료 제한 시간이 아니다.

NGO 연결이 유지된 동안 응답이 돌아오면 기존 위치·속도·남은 권한을 유지해 재개한다. 가변 점프의 누르기 유지는 대기 진입 시 해제하여 놓친 떼기 입력이 회복 후 이어지지 않게 한다. 정지 시 상승 속도를 강제로 자르지는 않는다. NGO가 연결 종료를 확정해 방 명단이 바뀌면 설정한 기본 권한 총량을 남은 2~4명에게 다시 나누고 시작 위치·이동 방향·속도·점프 상태·일회성 권한과 아이템을 초기화한다. 현재 테스트 스테이지에서는 캐릭터를 초기화하며 게임 씬을 다시 로딩하지 않는다. 추후 스테이지에 움직이는 장애물·체크포인트·타이머가 추가되면 이 재시작 흐름에 해당 초기화를 연결해야 한다.

1명만 남으면 게임을 멈춘다. 플레이 도중 신규 참가와 완전히 끊긴 클라이언트의 자동 재입장은 지원하지 않는다. 호스트 연결이 종료되면 기존 방 종료 처리를 사용하며 호스트 이전은 구현하지 않는다.

권한이 없는 동안의 입력은 다음 보충까지 저장하지 않는다. 누르기·떼기 순번과 입력 구간 번호로 중복·역순·오래 지연된 입력을 검사한다. 권한 사용 가능 여부는 호스트가 판정한다. 아이템 획득 전의 지연 입력도 새 일회성 권한을 소비하지 않도록 구간을 갱신한다. 기존 누르기의 떼기는 구간이 바뀌어도 전달하여 상승 유지를 끝낸다. 호스트도 같은 검증 경로를 사용한다.

## 실행 방법

1. 패키지 추가 설치는 없다. 기존 NGO, Unity Transport, Input System, Multiplayer Play Mode를 사용한다.
2. `JJJJ_DIRECT_TEST`를 유지하고 01_Room에서 실행한다. 같은 PC의 가상 플레이어는 `127.0.0.1:7777`로 Join한다.
3. 2~4명이 방에 들어오면 호스트의 Start가 활성화된다. [선택 화면](StageSelectionSetup.md)으로 이동한 뒤 호스트가 Chapter 1과 `1-1`을 선택한다.
4. 전원 02_Game 로딩 후 캐릭터 하나가 자동 이동한다. 총량 4개·2명일 때 A와 B가 착지 전 각각 두 번씩 기본 권한으로 점프하는지 확인한다. Space를 뗐다 다시 눌러야 다음 입력으로 처리한다. 자신의 기본 권한을 모두 쓴 뒤에는 일회성 권한이 있어야 추가 점프가 가능하다. Space를 짧게/길게 누르는 가변 점프와 떼기도 확인한다. 다른 참가자의 떼기가 현재 점프 소유자의 상승을 끝내면 안 된다. Q/W/E/R는 온라인에서 동작하지 않는다.
5. 3명 이상으로 시작해 한 참가자를 종료하면 남은 인원으로 위치·권한이 초기화되는지 확인한다. 호스트만 남으면 로비의 방 화면으로 돌아가고 같은 주소로 다시 참가할 수 있다.
6. 잠깐의 패킷 손실과 최종 이탈은 구분해서 검수한다. 단순히 창 포커스를 바꾸는 것은 통신 중단이 아니다. 응답 회복 전 NGO가 연결을 종료하면 재개 대신 이탈 정책이 적용된다.

Q/W/E/R 단독 입력은 `UNITY_EDITOR || DEVELOPMENT_BUILD`에서만 컴파일된다. 임시 씬 준비·자동 검증 스크립트는 작업 후 Assets에서 제거했다. Docs·Library 검증 자료는 실행 파일에 포함되지 않는다. 현재 직접 연결 테스트 씬은 개발용이다. 출시할 때는 실제 스테이지를 Scene List에 등록하고 기존 단독 테스트 씬도 제외한다. Steam 출시에는 기존 안내대로 직접 연결 기호와 제공자를 교체해야 한다.

## 2026-11-17 충돌 통합 후 검증

- 설치된 실제 SDK DLL로 에디터·Development Build·출시 조건 C# 컴파일을 확인했다.
- 최신 소스 저장 이후 Unity 에디터 로그에서 Assembly-CSharp 재컴파일·NGO 코드 생성·어셈블리 갱신 성공을 확인했다.
- 수정 전 아이템 Trigger를 지면으로 인정하는 경우와, 지상에서 A의 일회성 권한만으로 시작하지 못하는 경우를 회귀 검사로 재현했다. 수정 후 Library/NetworkingValidation/MergeChecks의 대역 검증 352개를 통과했다. 총량1~4 × 인원2~4 배분·공중 소비·개인 상한·착지 보충, 부분 소비 후 남은 권한 보존과 보충 순환, 3→2 재배분, 기본 권한 우선 소비, 가변 점프·떼기·코요테 타임, 아이템 중복 획득 방지·반복 재획득당 한 번 소비, Trigger 접촉 시 보충 차단, A 일회성·B 기본 권한의 지상 시작, 통신 대기·회복·종료와 입력 순환을 검사한다.
- 별도 최소 Unity 프로젝트에서 실제 PlayerJump 소스와 Physics2D 질의를 사용한 물리 검사 5개가 통과했다. 기존 조건의 Trigger 오인, 수정 후 Trigger 제외, 자기 몸 제외, 일반 지면 인식, 상승 중 접지 제외를 확인했다. 이 물리 검사는 네트워크 생명주기를 대역으로 처리하므로 MPPM·UDP 통신 검증과 구분한다. 검증 프로젝트와 결과는 게임 빌드에 포함되지 않는 Library/NetworkingValidation 아래에만 보관했다.
- 연속 점프 수정 후 실제 SDK를 참조한 에디터·Development Build·출시 조건 C# 컴파일을 다시 확인했다. 이전 Unity 재컴파일 로그와 구분하며, 실행 중인 에디터에서는 재생을 종료하고 최신 스크립트 컴파일이 끝난 뒤 테스트한다.
- 이번 통합 후 실제 MPPM 여러 인스턴스와 WAN·Steam 경로는 다시 실행하지 않았다. 위 실행 방법으로 짧게/길게 누르기와 아이템 사용을 추가 검수한다.

## 일회성 아이템 회귀 테스트

1. Stage Jump Count=1, 참가자 2명, Player Index=0인 A 아이템으로 시작한다.
2. A의 기본 점프 후 아이템을 획득하고 일회성 점프를 사용한다. 실제 지면에 착지하지 않은 채 복원된 아이템을 다시 획득하면 일회성 권한은 하나만 생겨야 한다. 한 번 소비한 뒤 재획득·실제 착지가 없다면 다음 점프는 거절한다.
3. A에게 일회성 권한이 남아 있고, 착지 보충으로 B에게 기본 권한이 배정된 상태에서는 A와 B 둘 다 지상 첫 점프를 시작할 수 있다. A로 시작하면 A의 일회성 권한만, B로 시작하면 B의 기본 권한만 하나 소비한다.
4. 아이템 Trigger에만 닿아서는 HasPerformedFirstJump나 기본 권한·다음 보충 순서가 바뀌면 안 된다. 실제 지면에 착지했을 때의 기본 권한 보충은 정상 동작해야 한다.

## 이전 고정 점프 구현 당시 검증 기록

아래는 팀원 최신 규칙 통합 전의 기록이다. 이전 4개 순환 배분 수치나 고정 점프 결과를 현재 규칙의 검증으로 해석하지 않는다.

- 실제 설치 DLL로 에디터·개발·출시 조건의 C# 컴파일 확인.
- Unity 에디터의 NGO RPC 코드 생성 완료 확인.
- Library의 대역 검증 166개 통과: 2~4명 × J=1~4 배분·소비·보충, 발신자·중복·역순·지연 입력 검사, 로딩 잠금, 양방향 통신 확인, 기존 연결 회복, 3→2 재시작, 2→1 대기, 종료 정리.
- 전체 로딩 성공·실패, 최소 인원 시작 조건, 종료 시 준비 초기화 대역 검증 10개 추가 통과.
- Multiplayer Play Mode 2개 인스턴스에서 전원 씬 전환, 호스트·참가자별 Space 이벤트 → 실제 RPC → 권한 소비·고정 점프·착지 보충을 확인했다. 자동 조작 도구의 키 주입 대신 Unity Input System의 키 이벤트를 사용했다.
- NGO 연결을 유지하고 참가자의 확인 요청 업데이트만 5초 중단해 정지·회복을 확인했다. 최종 이탈 후 1명만 남으면 정지하는 동작도 확인했다. 실제 인터넷 패킷 손실을 재현한 검증은 아니다.
- Multiplayer Play Mode 3개 인스턴스에서 A:2/B:1/C:1 배분 후, 최종 이탈 때 A:2/B:2로 재배분하고 남은 참가자의 슬롯도 갱신해 플레이를 이어가는 것을 확인했다.
- 대역 검증은 실제 UDP 전송·WAN 장애·출시 빌드 실행을 대체하지 않는다.
