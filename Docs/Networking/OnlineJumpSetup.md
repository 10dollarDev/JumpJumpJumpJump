# 공유 캐릭터 온라인 조작 연동

스크립트별 변경 메서드와 추천 읽기 순서는 [OnlineJumpCodeGuide.md](OnlineJumpCodeGuide.md)에 정리했다.

## 이번 작업의 동작

방의 `RoomConnection.Players`를 그대로 읽어 실제 2~4명의 순서에 A/B/C/D 권한을 배정한다. 별도의 참가자 목록을 다시 전송하지 않는다. 전원이 게임 씬을 로딩한 뒤 호스트가 권한을 초기화하고 공유 캐릭터의 자동 이동을 허용한다.

각 PC는 Space를 새로 누를 때 자신의 입력만 호스트에 보낸다. 호스트는 NGO의 실제 발신자 ID로 슬롯을 찾고 기존 `TryUsePermission`을 호출한다. 점프 속도, 벽 반사, 착지 보충 알고리즘과 한 프레임에 한 번만 성공하는 기존 규칙을 유지한다. 키를 오래 누르는 가변 점프는 이번 범위에 포함하지 않았다.

## 변경한 스크립트

| 파일 | 변경 내용 |
| --- | --- |
| RoomConnection.cs | 최소 2명 시작 조건, 전체 씬 로딩 성공을 나타내는 IsGameReady 추가 |
| DirectRoomConnection.cs | LoadEventCompleted의 시간 초과가 없을 때만 IsGameReady 활성화 |
| SharedCharacterNetworkController.cs | 로딩 대기, 실제 인원 초기화, Space RPC, 통신 확인, 정지·회복·재시작 연결 |
| SharedJumpInputGate.cs | 발신자 슬롯 확인, 중복·역순·키 반복·이전 권한 구간의 지연 입력 차단 |
| JumpPermissionManager.cs | PrepareOnlineGame / InitializeOnlineGame / SetGameplayEnabled 추가, 참가 인원·다음 보충 순서 동기화, 권한 보충 이벤트 추가 |
| PlayerMove.cs | SetGameplayEnabled / ResetMovement 추가. 일시 정지 중 속도를 보관하고 물리를 멈춤 |
| PlayerJump.cs | SetGameplayEnabled / ResetJumpState 추가. 대기 중 점프·착지 보충 중지 |

## 씬 설정

`Assets/1.Scenes/Network/02_Game.unity`에는 기존 단독 테스트의 바닥·좌우 벽·공유 캐릭터를 복사해 연결했다. `Assets/Tests/PlayerMoveSpriteTest.unity` 원본은 수정하지 않았다. 온라인 씬에 NetworkManager·자동 StartHost·JumpPermissionTestUI는 추가하지 않는다. NetworkSystem은 01_Room에서 유지된다.

캐릭터의 컴포넌트:

- Rigidbody2D, BoxCollider2D, SpriteRenderer
- NetworkObject, NetworkTransform, NetworkRigidbody2D
- PlayerMove, PlayerJump, JumpPermissionManager
- SharedCharacterNetworkController

NetworkTransform은 기존 설정의 서버 권한 방식으로 위치를 전송한다. 권한 수·참가 인원·다음 보충 순서·진행 단계는 NetworkVariable로 전송한다. JumpPermissionManager의 Player Jump에는 같은 캐릭터의 PlayerJump가 연결되어 있다. Player Count는 온라인에서 실제 방 인원으로 덮어쓴다. Stage Jump Count는 이번 스테이지의 전체 점프 권한 수이며 현재 4다.

현재 02_Game의 캐릭터에는 필요한 컴포넌트가 연결되어 있으므로 다시 배치할 필요가 없다. 이후 다른 게임 씬을 만들 때 위 컴포넌트를 공유 캐릭터 하나에 함께 배치하고 Player Jump 참조를 연결한다. NetworkSystem을 게임 씬에 중복 배치하지 않는다.

## 직접 만들어 연결할 UI

게임 씬에 상태 문구를 표시하고 싶다면 Canvas와 TMP Text를 직접 만든다. 캐릭터의 SharedCharacterNetworkController에서 **Status Text**에 그 Text를 연결한다. 연결하지 않아도 게임 로직은 동작한다. 상태 문구는 영어다. 새 UI나 OnGUI는 코드에서 만들지 않는다.

권한 UI는 같은 캐릭터의 JumpPermissionManager에서 아래 값을 읽으면 된다.

- `PlayerCount`: 마지막으로 게임에 적용한 2~4명의 권한 배분 인원. 1명만 남아 대기 중이면 이전 값이 유지된다. 실제 연결 인원 표시는 `RoomConnection.Players.Count`를 사용한다.
- `GetPermissionCount(0~3)`: A/B/C/D의 남은 권한
- `NextRefillPlayerIndex`: 다음 착지 보충 시작 슬롯
- SharedCharacterNetworkController의 `LocalPlayerSlot`: 현재 PC의 슬롯, 아직 없으면 -1
- `Phase`, `Status`: 현재 진행 단계와 영어 상태 문구

## 통신이 잠시 끊기는 경우

참가자가 0.5초 간격으로 확인 요청을 보내면 호스트가 그 참가자에게 응답한다. 마지막 응답 후 기본 3초가 지나거나 참가자가 호스트 응답을 받지 못한다고 보고하면 호스트가 플레이를 멈춘다. **Connection Wait Seconds**는 게임의 일시 정지 판단 시간이며 NGO의 최종 연결 종료 제한 시간이 아니다.

NGO 연결이 유지된 동안 응답이 돌아오면 기존 위치·속도·점프 상태·남은 권한을 유지해 재개한다. NGO가 연결 종료를 확정해 방 명단이 바뀌면 남은 2~4명으로 권한을 다시 배분하고 시작 위치·이동 방향·속도·점프 상태를 초기화한다. 현재 테스트 스테이지에서는 캐릭터를 초기화하며 게임 씬을 다시 로딩하지 않는다. 추후 스테이지에 움직이는 장애물·체크포인트·타이머가 추가되면 이 재시작 흐름에 해당 초기화를 연결해야 한다.

1명만 남으면 게임을 멈춘다. 플레이 도중 신규 참가와 완전히 끊긴 클라이언트의 자동 재입장은 지원하지 않는다. 호스트 연결이 종료되면 기존 방 종료 처리를 사용하며 호스트 이전은 구현하지 않는다.

권한이 없는 동안의 입력은 다음 보충까지 저장하지 않는다. 누르기·떼기 순번과 입력 구간 번호로 중복·역순·오래 지연된 입력을 검사한다. 호스트도 같은 검증 경로를 사용한다.

## 실행 방법

1. 패키지 추가 설치는 없다. 기존 NGO, Unity Transport, Input System, Multiplayer Play Mode를 사용한다.
2. `JJJJ_DIRECT_TEST`를 유지하고 01_Room에서 실행한다. 같은 PC의 가상 플레이어는 `127.0.0.1:7777`로 Join한다.
3. 2~4명이 방에 들어오면 호스트의 Start가 활성화된다. 한 명일 때는 시작할 수 없다.
4. 전원 02_Game 로딩 후 캐릭터 하나가 자동 이동한다. 각 창을 선택하고 Space를 눌러 자신의 권한이 소비되는지 확인한다. Q/W/E/R는 온라인에서 동작하지 않는다.
5. 3명 이상으로 시작해 한 참가자를 종료하면 남은 인원으로 위치·권한이 초기화되는지 확인한다. 2명 중 한 명이 나가면 남은 캐릭터가 정지해야 한다.
6. 잠깐의 패킷 손실과 최종 이탈은 구분해서 검수한다. 단순히 창 포커스를 바꾸는 것은 통신 중단이 아니다. 응답 회복 전 NGO가 연결을 종료하면 재개 대신 이탈 정책이 적용된다.

Q/W/E/R 단독 입력·상세 권한 로그는 `UNITY_EDITOR || DEVELOPMENT_BUILD`에서만 컴파일된다. 임시 씬 준비·자동 검증 스크립트는 작업 후 Assets에서 제거했다. Docs·Library 검증 자료는 실행 파일에 포함되지 않는다. 현재 직접 연결 테스트 씬은 개발용이다. 출시할 때는 실제 스테이지를 Scene List에 등록하고 기존 단독 테스트 씬도 제외한다. Steam 출시에는 기존 안내대로 직접 연결 기호와 제공자를 교체해야 한다.

## 검증 범위

- 실제 설치 DLL로 에디터·개발·출시 조건의 C# 컴파일 확인.
- Unity 에디터의 NGO RPC 코드 생성 완료 확인.
- Library의 대역 검증 166개 통과: 2~4명 × J=1~4 배분·소비·보충, 발신자·중복·역순·지연 입력 검사, 로딩 잠금, 양방향 통신 확인, 기존 연결 회복, 3→2 재시작, 2→1 대기, 종료 정리.
- 전체 로딩 성공·실패, 최소 인원 시작 조건, 종료 시 준비 초기화 대역 검증 10개 추가 통과.
- Multiplayer Play Mode 2개 인스턴스에서 전원 씬 전환, 호스트·참가자별 Space 이벤트 → 실제 RPC → 권한 소비·고정 점프·착지 보충을 확인했다. 자동 조작 도구의 키 주입 대신 Unity Input System의 키 이벤트를 사용했다.
- NGO 연결을 유지하고 참가자의 확인 요청 업데이트만 5초 중단해 정지·회복을 확인했다. 최종 이탈 후 1명만 남으면 정지하는 동작도 확인했다. 실제 인터넷 패킷 손실을 재현한 검증은 아니다.
- Multiplayer Play Mode 3개 인스턴스에서 A:2/B:1/C:1 배분 후, 최종 이탈 때 A:2/B:2로 재배분하고 남은 참가자의 슬롯도 갱신해 플레이를 이어가는 것을 확인했다.
- 대역 검증은 실제 UDP 전송·WAN 장애·출시 빌드 실행을 대체하지 않는다.
