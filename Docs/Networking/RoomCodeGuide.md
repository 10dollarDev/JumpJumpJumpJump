# 방 생성·참가 코드 읽기 안내

기준: 2026-11-15 현재 프로젝트 코드. 이 문서는 기존 코드의 역할과 실행 순서를 설명하며 새로운 기능을 구현하지 않는다.

2026-11-17에 추가한 로컬 세션 종료·타이틀 복귀 컨트롤러와 종료 완료 규격은 [TitleReturnSetup.md](TitleReturnSetup.md)에 별도로 정리했다.
이 문서의 기존 씬 시작 코드는 챕터 선택 연동 이전 기준이다. 현재 `StartGameAsync()`는 씬 이름 대신 스테이지 ID를 받는다. 현재 흐름은 [StageSelectionSetup.md](StageSelectionSetup.md)를 참고한다.

## 1. 전체 구조

이 문서에서 설명하는 방 연결 스크립트는 네 개다. 추가된 공유 캐릭터 조작 스크립트와 사용법은 [OnlineJumpSetup.md](OnlineJumpSetup.md)를 참고한다.

| 스크립트 | 담당하는 일 | 배치 |
| --- | --- | --- |
| `RoomConnection` | 연결 방식이 공통으로 제공할 함수, 방 상태, 참가자 데이터, 변경 알림 | 별도 배치하지 않는다. DirectRoomConnection의 부모 클래스다. |
| `DirectRoomConnection` | IP 연결의 실제 생성·참가·승인·종료·씬 전환 | NetworkSystem |
| `RoomMenuController` | 버튼 입력을 연결 함수로 전달하고 화면을 현재 상태에 맞게 갱신 | 패널 바깥의 RoomMenu |
| `DirectTestBuildGuard` | 직접 연결 테스트 코드가 켜진 일반 빌드를 차단 | Editor 스크립트이므로 씬에 배치하지 않는다. |

NetworkSystem에는 SDK 컴포넌트인 NetworkManager와 UnityTransport도 있다. NetworkManager는 호스트·참가자·네트워크 씬을 관리하고, UnityTransport는 실제 UDP 통신을 담당한다. Multiplayer Play Mode는 여러 에디터 인스턴스를 실행하는 테스트 도구다.

```mermaid
flowchart LR
    UI[직접 만든 버튼과 화면] --> Menu[RoomMenuController]
    Menu -->|생성·참가 함수 호출| Direct[DirectRoomConnection / RoomConnection 상속]
    Direct --> Manager[NGO NetworkManager]
    Manager --> Transport[UnityTransport / UDP]
    Direct -->|상태 갱신과 Changed 알림| Menu
    Menu -->|패널·문구·목록 갱신| UI
```

`RoomConnection`과 `DirectRoomConnection`은 부모·자식 관계다. 같은 연결 객체가 부모의 공통 데이터를 가지고 자식의 실제 통신 함수를 실행한다.

## 2. RoomConnection: 공통 규격과 데이터

이 파일에는 RoomState, RoomPlayer, RoomConnection이 함께 들어 있다.

**RoomState: 현재 작업 단계**

| 값 | 의미 |
| --- | --- |
| Idle | 연결하지 않은 대기 상태 |
| Connecting | 호스트 또는 참가자 연결을 준비·대기 중 |
| Hosting | 방장으로 방에 입장한 상태 |
| Joined | 참가자로 방에 입장한 상태 |
| Leaving | 네트워크 종료를 기다리는 상태 |
| Failed | 연결 실패 또는 비정상 종료를 처리한 상태 |
| LoadingGame | 네트워크 게임 씬 전환 중 |
| Playing | 게임 씬 로딩 종료 알림을 처리한 상태 |

State는 프로그램이 판단할 값이고, Status는 사용자에게 보여줄 영어 문구다. Connecting은 Create와 Join 양쪽에서 사용한다.

**RoomPlayer: 한 참가자의 연결 정보**

- ClientId: NGO가 부여한 연결 식별자. Steam ID나 확정된 A/B/C/D 슬롯이 아니다.
- IsHost: 해당 참가자가 방장인지 나타낸다.
- IsLocal: 현재 이 코드를 실행하는 PC의 본인인지 나타낸다.

**RoomConnection: UI와 연결 구현이 공유할 약속**

| 항목 | 용도 |
| --- | --- |
| State / Status | 현재 단계와 표시 문구 |
| ConnectionInfo | 표시·복사할 접속 주소 |
| Players | 실제 연결된 참가자 목록을 UI에 읽기용으로 제공 |
| IsGameReady | 해당 게임 씬의 전체 로딩 성공 여부. 실제 이동·입력 시작 조건 |
| IsBusy | 연결·종료·게임 씬 로딩 중인지 검사 |
| IsInRoom | 방장·참가자·게임 로딩·게임 상태인지 검사 |
| CanStartGame | 시작 가능 여부. 자식 클래스가 실제 조건을 추가한다. |
| CanCopyConnectionInfo | 방 안이고 바쁘지 않으며 주소가 있는지 검사 |
| CreateRoomAsync / JoinRoomAsync / LeaveRoomAsync / StartGameAsync | 각 연결 구현이 제공해야 하는 작업 |
| SetState | 단계·문구·주소를 갱신하고 알림 발생. Idle·Failed에서는 참가자 목록도 비운다. |
| SetPlayers | 참가자 목록을 교체하고 알림 발생 |
| NotifyChanged / Changed | 단계가 그대로여도 화면 갱신이 필요함을 알림 |

abstract는 실제 작업 내용을 자식 클래스가 작성해야 한다는 뜻이다. UI의 connection 필드 타입이 RoomConnection이어도 실제로 DirectRoomConnection을 참조하면 자식의 함수가 실행된다.

Changed는 **현재 PC 내부의 C# 이벤트**다. 다른 PC로 데이터를 보내는 네트워크 메시지가 아니다. 각 PC가 NGO 연결 알림을 받아 자기 상태를 갱신하고, 자기 UI에 Changed를 보낸다.

나중에 Steam 제공자를 같은 규격으로 구현하면 UI의 호출 형태를 유지할 수 있다. Steam 제공자와 호환 Transport의 구현·설정은 별도로 필요하다.

## 3. RoomMenuController: 버튼 요청과 화면 갱신

이 스크립트는 Canvas나 버튼을 생성하지 않는다. 사용자가 만든 UI의 참조를 Inspector에서 받아 사용한다.

**Inspector 필드**

- connection: 현재 연결 제공자. 지금은 NetworkSystem의 DirectRoomConnection이다.
- titlePanel / roomPanel: 타이틀과 방 화면이다.
- connectionInput: Join을 누를 때 읽을 TMP 입력창이다.
- connectionInfoText: 방에서 보여줄 접속 주소 Text다. 입력창이 아니다.
- playerNameTexts: 플레이어 이름을 한 명씩 표시할 Text 네 개다.
- statusText: 상태·오류·복사 결과를 표시한다.
- 각 Button: 사용자가 배치한 버튼 참조다.
- gameSceneName: 시작할 게임 씬 이름. 현재 기본값은 02_Game이다.

**주요 함수**

| 함수 | 역할 |
| --- | --- |
| OnEnable | 버튼 이벤트 등록, Changed 구독, 최초 화면 갱신 |
| OnDisable | 자신이 등록한 버튼 이벤트와 Changed 구독 해제 |
| BindButton | 클릭 함수 자동 등록. 같은 실행 중 구독을 먼저 해제하고, Inspector에 이미 활성화된 같은 함수가 있으면 추가하지 않는다. |
| OnCreateRoomClicked | connection.CreateRoomAsync 호출 |
| OnJoinRoomClicked | 클릭한 시점의 입력 주소를 읽어 JoinRoomAsync 호출 |
| OnLeaveRoomClicked | LeaveRoomAsync 호출 |
| OnStartGameClicked | gameSceneName을 넘겨 StartGameAsync 호출 |
| OnQuitClicked | 에디터에서는 Play 종료, 실행 파일에서는 게임 종료 |
| OnCopyConnectionInfoClicked | 연결 제공자의 주소를 클립보드에 복사하고 결과 표시 |
| ExecuteAsync | 연결 참조 확인, 작업 실행, 처리되지 않은 예외의 UI 안내 |
| ShowMessage | statusText에 일시적인 안내 문구 표시 |
| Refresh | 패널, 버튼 조작 가능 여부, 주소, 이름, 상태 문구를 현재 데이터로 갱신 |

버튼 참조와 클릭 이벤트는 다른 개념이다. 현재 코드는 Inspector에 Button 참조만 지정하면 BindButton이 실행 중 클릭 이벤트를 연결한다. Button의 On Click 목록이 비어 있어도 동작한다.

```csharp
// 켜질 때 상태 변경 알림을 받도록 연결합니다.
if (connection) connection.Changed += Refresh;

// 현재 데이터를 화면에 한 번 반영합니다.
Refresh();
```

구독만 하고 최초 Refresh를 하지 않으면 다음 변경 알림이 올 때까지 이전 화면이 보일 수 있다. OnDisable에서 구독을 해제하는 것은 비활성 UI의 갱신과 불필요한 연결 유지를 막기 위해서다.

RoomMenu는 패널 바깥에 둔다. TitlePanel 안에 있으면 방 화면으로 바꾸기 위해 타이틀을 숨길 때 컨트롤러도 꺼져 이후 상태 알림을 받지 못한다.

현재 플레이어 이름은 목록 순서에 따른 임시 이름이다. 참가자 퇴장 후 번호가 바뀔 수 있으며, 확정된 입장 슬롯·색상·Steam 닉네임과는 별도다.

## 4. DirectRoomConnection: 실제 IP 연결

파일 전체가 JJJJ_DIRECT_TEST 조건 안에 있다. 이 기호가 등록된 컴파일에서만 클래스가 만들어진다.

**먼저 볼 데이터**

| 데이터 | 의미 |
| --- | --- |
| MaxPlayers / hostPort | 최대 4명, 기본 UDP 포트 7777 |
| manager / transport | 같은 오브젝트의 NetworkManager와 UnityTransport |
| networkScenes | 연결 시작 후 얻는 NGO의 NetworkSceneManager |
| admittedClients | 입장을 승인하고 자리를 예약한 연결 식별자 집합 |
| connectedPlayers | 실제 연결 완료된 참가자 식별자 집합 |
| connectionError | 연결 대기 중 감지한 실패 원인 |
| stopping | 정상 종료 처리 중 발생한 SDK 종료 이벤트의 재진입 방지 |
| destroyed | 오브젝트가 사라진 뒤 비동기 처리 중단 |
| roomVersion | 이전 방의 공인 IP 응답이 새 상태를 덮어쓰지 않게 구분하는 로컬 번호 |
| publicIpRequest | 취소해야 할 진행 중 공인 IP 조회 요청 |

HashSet은 같은 값을 중복 저장하지 않는 집합이다. 승인 목록과 실제 연결 목록을 나눠야 동시 접속 중 정원 예약과 입장 완료 표시를 구분할 수 있다. 최대 4명에는 방장도 포함된다.

**초기화와 연결**

| 함수 | 처리 내용 |
| --- | --- |
| Awake | SDK 컴포넌트 확보, Transport 지정, 입장 승인·씬 관리 활성화, 연결 관련 이벤트 구독 |
| CreateRoomAsync | ConnectAsync(null) 호출. null은 이 내부 함수에서 방장을 시작한다는 약속이다. |
| JoinRoomAsync | 빈 주소·형식 오류·중복 요청을 검사한 뒤 참가자 연결 요청 |
| TryParseAddress | 숫자 IPv4와 포트를 해석. 포트 생략 시 7777, 범위는 1~65535. 도메인·IPv6·축약 IP 등은 거절한다. |
| ConnectAsync | 연결 중복 검사, 상태 초기화, UDP 주소 설정, StartHost 또는 StartClient, 실제 연결 완료 대기, 성공·실패 처리 |
| WaitForConnectionAsync | SDK의 실제 연결 상태를 반복 확인. 연결 대기 제한은 20초다. |
| ApproveConnection | 방이 입장을 받는 단계인지와 예약 인원 검사. 승인 여부와 거절 이유 설정 |

ConnectAsync의 핵심 분기는 다음과 같다.

```csharp
// 내부 약속에 따라 null이면 방장, 주소가 있으면 참가자입니다.
bool isHost = target == null;

// SDK가 연결 시작을 받아들였는지 확인합니다.
bool started = isHost ? manager.StartHost() : manager.StartClient();

// 실제 연결 완료 여부는 별도로 기다립니다.
await WaitForConnectionAsync(isHost);
```

StartHost는 서버 역할과 본인 참가자 역할을 함께 시작한다. StartClient는 다른 호스트에 접속하는 참가자 역할을 시작한다. StartClient가 true를 반환했다고 이미 방에 입장한 것은 아니다.

호스트는 모든 IPv4 인터페이스에서 수신하도록 0.0.0.0을 사용한다. 참가자는 입력한 호스트 주소를 사용하며, 자신의 송신 포트는 자동 배정한다. 다른 PC의 참가자가 접속할 주소로 0.0.0.0을 사용하는 것은 아니다.

ApproveConnection의 CreatePlayerObject=false는 접속한 사람마다 캐릭터를 자동 생성하지 않겠다는 뜻이다. 공유 캐릭터 하나를 만드는 작업은 별도로 연결한다.

**참가자 목록과 연결 종료**

| 함수 | 처리 내용 |
| --- | --- |
| OnConnectionChanged | NGO의 참가·퇴장 이벤트를 받아 실제 참가자 집합 갱신, ClientId 정렬, RoomPlayer 목록 생성 |
| OnDisconnected | 예약 자리 반환. 자신의 연결이 끊긴 경우 방 종료 처리 요청 |
| OnTransportFailure | 통신 실패 기록. 이미 입장한 상태면 연결 정리 |
| OnStopped | 외부에서 NetworkManager가 종료된 경우 상태 정리 |
| LeaveRoomAsync | 정상 나가기 요청을 CloseAsync(false)로 전달 |
| CloseAsync | Leaving 상태, 조회 취소, 네트워크 종료 대기, Idle 또는 Failed 상태 적용 |
| StopNetworkAsync | 씬 이벤트 구독 해제, NetworkManager.Shutdown 호출, 최대 5초 종료 대기, 참가자 집합 정리 |
| OnDestroy | 비동기 작업 중단 표시, 조회 취소, SDK 이벤트 구독 해제, 남아 있는 네트워크 종료 |

일반 참가자 한 명이 나가면 호스트의 방은 유지된다. 호스트 연결이 사라진 참가자는 실패 상태로 정리된다. 정상 나가기는 Idle로 돌아간다.

NetworkSystem을 최상위 오브젝트로 배치하면 같은 오브젝트의 NetworkManager가 DontDestroyOnLoad를 적용한다. 그래서 게임 씬으로 이동해도 함께 붙은 연결 컴포넌트와 Transport가 유지된다. OnDestroy는 방 UI가 사라지는 것과 별개의 사건이다.

**공인 IP 확인과 복사**

| 함수 | 처리 내용 |
| --- | --- |
| ResolvePublicConnectionInfoAsync | HTTPS로 ipify에서 공인 IPv4 확인. 실제 시작한 호스트 포트와 결합해 표시. 최대 8초 대기 |
| IsCurrentHost | 오브젝트 생존, 방 번호, Hosting 상태를 확인해 조회 응답을 적용해도 되는지 판단 |
| CancelPublicIpLookup | 진행 중 조회를 중단해 이전 결과의 적용 방지 |

방은 공인 IP 확인 전에 먼저 열린다. 조회 실패도 이미 열린 방을 닫지 않는다. 참가자는 자신이 입력했던 호스트 주소를 표시하며 별도 공인 IP 조회를 하지 않는다.

공인 IP 조회는 접속 주소를 알아내는 기능이다. 공유기의 포트를 열거나 NAT를 우회하지 않는다.

- 같은 PC 테스트: 127.0.0.1:7777
- 같은 공유기 테스트: 호스트의 내부 IPv4:7777
- 다른 공유기 테스트: 호스트의 공인 IPv4:7777과 포트 포워딩·방화벽 설정

**게임 시작과 씬 전환**

| 함수·속성 | 처리 내용 |
| --- | --- |
| CanStartGame | Hosting이며 최소 2명이고 실제 호스트이며 승인 대기자가 모두 입장 완료했는지 확인 |
| StartGameAsync | 권한·씬 목록·이미 로드된 씬 검사 후 LoadingGame 적용, NGO의 LoadScene 요청 |
| OnSceneEvent | 호스트의 로딩 시작 알림으로 UI 조작 잠금. 해당 씬의 LoadEventCompleted를 받아 Playing 적용 |
| UnsubscribeSceneEvents | 종료된 세션의 씬 알림 구독 정리 |

StartGameAsync의 Task는 씬 전환 요청을 처리하면 완료된다. 전원 로딩 완료를 await로 기다리는 함수는 아니다. 실제 로딩 종료 알림은 OnSceneEvent에서 별도로 받는다.

일부 참가자의 로딩 시간 초과가 있어도 Playing 상태에 경고 문구를 넣으므로 Playing만으로 전원 성공을 보장하지 않는다. 추가한 IsGameReady는 전원 로딩 성공 때만 true가 된다. SharedCharacterNetworkController가 이 값을 확인하고 실제 이동·입력을 허용한다.

## 5. DirectTestBuildGuard: 테스트 빌드 보호

Unity가 빌드 전에 OnPreprocessBuild를 자동 호출한다. JJJJ_DIRECT_TEST가 켜져 있는데 Development Build가 아니면 BuildFailedException으로 빌드를 중단한다.

이 스크립트가 기호를 자동 삭제하거나 출시 코드를 자동 교체하는 것은 아니다.

| 컴파일 기호 | 결정되는 조건 |
| --- | --- |
| UNITY_EDITOR | Unity 에디터에서 컴파일할 때 Unity가 지정 |
| DEVELOPMENT_BUILD | 개발 빌드 조건에 따라 Unity가 지정 |
| JJJJ_DIRECT_TEST | 이 프로젝트에서 직접 등록한 IP 연결 테스트용 기호 |

출시 시 JJJJ_DIRECT_TEST를 제거하면 DirectRoomConnection은 컴파일되지 않는다. 그때 씬에 해당 컴포넌트가 남아 있지 않도록 출시용 연결 제공자와 씬 참조도 준비해야 한다. Editor 폴더의 빌드 가드와 Assets 밖의 설명 문서는 게임 런타임 코드에 포함되지 않는다.

## 6. 버튼 하나를 눌렀을 때의 순서

**Create**

1. RoomMenuController.OnCreateRoomClicked 호출.
2. ExecuteAsync가 연결 참조를 확인하고 CreateRoomAsync 실행.
3. DirectRoomConnection이 ConnectAsync(null) 실행.
4. Connecting 적용 → Changed → Refresh로 버튼 조작 잠금.
5. UnityTransport 설정 후 NetworkManager.StartHost 실행.
6. 입장 승인과 연결 알림으로 방장 예약·참가자 목록 갱신.
7. 호스트가 열린 상태를 확인하고 Hosting 적용 → 방 패널 표시.
8. 공인 IP 조회 완료 후 주소 표시와 Copy 활성화. 조회 실패 시 방 유지.

**Join**

1. RoomMenuController.OnJoinRoomClicked가 입력창의 현재 문자열을 읽음.
2. DirectRoomConnection.JoinRoomAsync가 주소 검사.
3. ConnectAsync가 Connecting 적용 후 StartClient 실행.
4. 호스트의 ApproveConnection이 자리와 방 상태를 확인.
5. 실제 연결 완료와 참가자 정보 수신을 기다림.
6. Joined 적용 → Changed → Refresh → 방 패널 표시.
7. 실패하면 네트워크 정리 후 Failed 적용 → 타이틀에서 안내·재시도.

**Leave**

1. LeaveRoomAsync → CloseAsync(false).
2. Leaving 상태로 중복 조작 잠금.
3. 조회 취소, Shutdown, 종료 완료 대기.
4. Idle 적용, 참가자·접속 정보 정리, 타이틀 표시.

## 7. 읽으면서 알아둘 C# 표현

| 표현 | 이 코드에서의 의미 |
| --- | --- |
| SerializeField | private 필드를 Inspector에서 지정·저장 가능하게 함 |
| RequireComponent | 같은 오브젝트에 필요한 컴포넌트를 선언 |
| abstract / override | 공통 규격 선언 / 자식의 실제 작업 구현 |
| virtual | 기본 동작을 제공하되 자식이 조건·동작을 바꿀 수 있음 |
| async / await | 시간이 걸리는 작업의 완료를 기다리며 실행 흐름을 이어감. 별도 스레드 생성과 같은 뜻은 아님 |
| Task.Yield | 실행 기회를 양보하며 Unity가 연결 이벤트 등 후속 작업을 처리할 수 있게 함 |
| Task.CompletedTask | 더 기다릴 작업 없이 완료된 Task 반환 |
| () => connection.CreateRoomAsync() | 지금 즉시 실행하는 대신 호출할 작업을 함수로 전달 |
| += / -= | 이벤트를 받을 함수를 등록 / 해제 |
| Changed?.Invoke() | 구독자가 있으면 변경 알림 호출 |
| #if / #endif | 조건에 해당하는 코드를 컴파일에 포함하거나 제외 |

UI 클릭 진입점은 Unity 버튼 이벤트에 맞춰 async void로 작성했고, 실제 연결 작업은 Task를 반환한다. 버튼 작업의 처리되지 않은 예외는 ExecuteAsync가 받는다.

## 8. 코드 읽기와 문제 추적 순서

1. RoomConnection의 State·Status·Changed·공통 함수 선언을 읽는다.
2. RoomMenuController의 OnCreateRoomClicked와 OnJoinRoomClicked를 읽는다.
3. DirectRoomConnection의 CreateRoomAsync → JoinRoomAsync → ConnectAsync → WaitForConnectionAsync를 따라간다.
4. SetState → NotifyChanged → Refresh로 화면이 바뀌는 경로를 확인한다.
5. ApproveConnection과 OnConnectionChanged로 승인과 입장 완료의 차이를 확인한다.
6. LeaveRoomAsync → CloseAsync → StopNetworkAsync로 종료를 따라간다.
7. 공인 IP 조회와 예외 처리를 읽고, 마지막으로 게임 씬 전환과 빌드 가드를 읽는다.

디버깅할 때는 다음 위치에서 중단점을 확인하면 된다.

- 버튼이 반응하지 않음: OnEnable의 BindButton, 해당 버튼의 클릭 함수.
- Connecting 상태: ConnectAsync의 시작 결과, WaitForConnectionAsync의 실제 연결 여부와 connectionError.
- 방이 가득 찼다고 나옴: 호스트의 ApproveConnection, admittedClients.Count.
- 이름이 갱신되지 않음: OnConnectionChanged → SetPlayers → Refresh.
- Copy 비활성화: ConnectionInfo, IsBusy, 공인 IP 조회 결과.
- 나가기 뒤 화면이 남음: StopNetworkAsync의 ShutdownInProgress와 CloseAsync의 최종 상태.
- Start 버튼이 비활성화됨: CanStartGame의 최소 2명 조건, 호스트 여부와 승인·연결 완료 집합.

이 문서는 방 연결 흐름을 설명한다. 공유 캐릭터·점프 입력 전달·현재 명단 순서의 슬롯 배정은 OnlineJumpSetup.md로 이어서 읽는다. 색상 배정은 후속 범위다.

## 9. roomVersion과 공인 IP 조회 취소

roomVersion은 이 컴포넌트가 가진 연결 흐름의 세대 번호다. 앱 버전이나 참가자에게 공유하는 방 코드가 아니다. 다른 PC의 roomVersion과 맞추는 용도로도 사용하지 않는다.

ConnectAsync에서 `int version = ++roomVersion`으로 새 번호를 만들고 해당 작업에 보관한다. 종료, 파괴, 게임 씬 로딩 시작에서도 번호를 증가시켜 이전 작업의 결과를 무효화한다.

예를 들어 1세대 방의 공인 IP를 조회하다가 방을 나가고 3세대 방을 열었다면, 늦게 끝난 1세대 조회는 현재 번호와 다르므로 적용하지 않는다. IsCurrentHost는 번호뿐 아니라 오브젝트 생존과 Hosting 상태도 함께 확인한다.

CancelPublicIpLookup은 공인 IP를 확인하려고 보낸 HTTP 요청을 Abort하는 함수다. 게임의 UDP 연결이나 새 Join 요청을 취소하는 함수가 아니다.

ConnectAsync 시작 시 이전 HTTP 요청을 먼저 중단하고, 새 호스트가 실제로 열린 뒤 필요하면 새 공인 IP 조회를 시작한다. 중단할 요청이 없으면 아무 일도 하지 않는다. 요청 중단과 세대 확인을 함께 사용해 이전 결과가 새 상태를 덮어쓰는 일을 막는다.

## 10. transport 설정 읽기

transport는 NetworkSystem에 붙은 UnityTransport 컴포넌트다. 아래 설명은 현재 설치된 NGO 2.14.0의 UnityTransport 구현을 기준으로 한다.

| 설정 | 의미 |
| --- | --- |
| UseWebSockets=false | 웹소켓을 사용하지 않고 UDP로 게임 데이터 통신 |
| UseEncryption=false | 이 개발용 직접 연결에서는 게임 통신의 전송 계층 암호화를 사용하지 않음 |
| ConnectionData | 접속 대상 주소·포트·호스트 수신 주소·참가자 로컬 포트를 담는 설정 묶음 |
| ClientBindPort=0 | 참가자 자신의 로컬 포트를 운영체제가 자동 배정. 여러 참가자가 같은 PC에서 같은 고정 포트를 차지하는 충돌을 방지 |

`var data = transport.ConnectionData`로 설정을 복사하고 ClientBindPort를 바꾼 뒤 `transport.ConnectionData = data`로 반영한다.

SetConnectionData에는 다음 인자를 전달한다.

| 인자 | 현재 코드의 값과 의미 |
| --- | --- |
| forceOverrideCommandLineArgs | true. 실행 시 전달된 -ip·-port 대신 이 함수의 주소·포트를 우선한다. IPv4 사용 여부를 나타내는 값이 아니다. |
| ipv4Address | 호스트 측 설정은 127.0.0.1, 참가자는 입력한 호스트 IPv4 |
| port | 호스트는 Host Port, 참가자는 입력한 호스트 포트 |
| listenAddress | 0.0.0.0. 호스트가 모든 IPv4 네트워크 인터페이스에서 접속을 받음 |

ClientBindPort는 참가자 자신의 포트이고, port는 호스트가 사용하는 포트다. 0.0.0.0은 호스트의 수신 범위이지 참가자가 입력할 목적지 주소가 아니다. 이 직접 연결 설정은 공유기 포트를 자동으로 열지 않는다. 공인 IP 조회의 HTTPS 요청은 게임 통신의 암호화 설정과 별개다.

## 11. ApproveConnection 조건의 괄호

실제 조건은 다음과 같다.

```csharp
// 입장을 받는 단계이고, 이미 예약한 ID이거나 새 자리가 남아 있어야 합니다.
response.Approved = accepting && (admittedClients.Contains(request.ClientNetworkId)
    || admittedClients.Count < MaxPlayers);
```

accepting은 Connecting 또는 Hosting 상태다. 괄호 안에는 AND가 아니라 OR가 있다.

- 새로운 ID: 아직 승인 목록에 없어도 정원이 4명 미만이면 승인한다.
- 이미 예약된 ID: 정원이 꽉 차도 같은 사람의 승인 확인이므로 추가 자리를 차지하지 않고 승인한다.
- LoadingGame·Playing·Leaving 등의 상태: 입장을 받지 않으므로 거절한다.

Connecting을 허용하는 것은 호스트 시작 중 본인 연결의 승인도 처리하기 위해서다. 승인 콜백은 호스트에서 실행한다. 현재 개발용 연결은 이 조건으로 승인하며 별도 계정·비밀번호 인증은 구현하지 않았다.

## 12. OnSceneEvent가 호출되는 시점

OnSceneEvent는 Unity가 이름만 보고 자동 호출하는 생명주기 함수가 아니다. `networkScenes.OnSceneEvent += OnSceneEvent`로 등록했기 때문에 NGO가 씬 관련 알림을 보낼 때 호출한다.

게임 시작 요청에서 네트워크 씬 로드를 시작하면 각 PC가 해당 단계의 알림을 받는다.

| 알림 | 뜻 | 현재 코드의 처리 |
| --- | --- | --- |
| Load | 네트워크 씬 로딩 시작 | 이전 조회 취소, 대상 씬 기록, LoadingGame 적용 |
| LoadComplete | 참가자 한 명의 로딩 완료 | 이 알림만으로 Playing으로 전환하지 않음 |
| LoadEventCompleted | 전체 로딩 결과 집계. 전원 완료 또는 일부 시간 초과 결과 포함 | 해당 씬이면 Playing과 성공·시간 초과 문구 적용 |

따라서 LoadEventCompleted가 왔다고 모두 성공했다고 단정하지 않고 ClientsThatTimedOut도 확인한다. 현재 메서드는 Single 모드의 관련 방 상태에서만 처리한다.

## 13. 종료 요청과 종료 알림의 차이

| 함수 | 종류 | 책임 |
| --- | --- | --- |
| LeaveRoomAsync | 사용자 요청 진입점 | 나갈 수 있는 상태인지 확인하고 CloseAsync(false) 호출 |
| CloseAsync | 전체 종료 흐름 | 세대 갱신, 조회 취소, Leaving 표시, StopNetworkAsync 대기, 최종 Idle·Failed 적용 |
| StopNetworkAsync | 실제 통신 정리 | SDK Shutdown, 종료 완료 대기, 씬 알림 구독과 참가자 집합 정리. 방 상태 값은 직접 변경하지 않음 |
| OnDisconnected | 참가자 연결 종료 알림 | 특정 ClientId의 예약 해제. 본인 연결이 끊긴 경우 비정상 종료 흐름 시작 |
| OnStopped | 현재 PC의 역할 종료 알림 | 현재 PC의 서버 또는 참가자 역할이 끝났을 때 남은 방 상태를 비정상 종료로 정리 |

정상 나가기는 다음 순서다.

```text
LeaveRoomAsync → CloseAsync(false) → StopNetworkAsync → Shutdown·종료 대기 → Idle
```

통신 정리 시간이 초과되면 정상 나가기 요청도 Failed로 끝난다. 본인 연결이 예기치 않게 끊긴 경우에는 OnDisconnected가 CloseAsync(true)를 시작한다. 다른 참가자 한 명의 이탈만으로 호스트의 방 전체를 종료하지 않는다.

연결 시도 자체가 실패한 경우에는 ConnectAsync가 StopNetworkAsync로 정리하고 Failed 상태를 직접 적용한다.

StopNetworkAsync는 처리 중 stopping=true로 표시한다. 자기 Shutdown 때문에 발생한 OnDisconnected·OnStopped 알림은 이 표시를 보고 재차 종료를 시작하지 않는다. 정상 종료를 실패로 표시하거나 같은 종료 흐름에 반복 진입하는 것을 막는다.

OnStopped의 wasHost는 종료된 현재 PC가 호스트였는지 나타내는 SDK 인자다. 현재 구현은 이 값으로 분기하지 않는다.
