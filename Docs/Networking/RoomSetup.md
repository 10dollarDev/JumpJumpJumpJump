# Steam 및 직접 연결로 방 생성·참여하기

게임 중 나가기·최종 연결 종료 후 타이틀 복귀와 게임 버튼 연결은 [TitleReturnSetup.md](TitleReturnSetup.md)를 참고한다.
로비의 Start 이후 챕터·스테이지 선택 UI는 [StageSelectionSetup.md](StageSelectionSetup.md)를 참고한다.

## 현재 구현

- 기본 모드에서는 Steam 로비의 8자리 방 코드와 Steam 친구 초대를 사용한다. 참가 후 실제 게임 연결은 NGO와 SteamNetworkingSockets가 담당한다.
- 직접 연결 모드에서는 NGO + UnityTransport로 IPv4와 UDP 포트를 사용한다. 방장은 HTTPS로 ipify에 공인 IPv4를 조회한다.
- 방 생성·참여·나가기, 최대 4명 제한, 연결 실패·끊김 안내를 제공한다.
- 동시 참여도 호스트가 자리를 예약해 정원 초과를 막는다. 참가자 이탈 시 자리를 반환한다.
- 실제 연결된 플레이어 목록과 본인·방장 표시를 제공한다. 공유 캐릭터 온라인 조작은 [OnlineJumpSetup.md](OnlineJumpSetup.md)에 정리했다. 닉네임·색상은 후속 범위다.
- 방장 전용 Start 버튼으로 NGO의 네트워크 씬 전환을 요청한다. 참가자 전원이 같은 게임 씬으로 이동하며 기존 네트워크 연결을 유지한다.
- 한 씬과 Canvas 안에서 타이틀·방 패널을 전환한다. 타이틀 Join 아래에서 방 코드나 개발용 주소를 입력한다. Quit은 게임 종료, Leave는 방 나가기다.
- StatusText의 상태·오류·복사 안내는 영어로 표시한다. 코드 주석과 Inspector 안내는 한국어를 유지한다.
- `NgoRoomConnection`이 방 상태와 NGO 씬 전환을 담당한다. `SteamClientRuntime`이 Steam API 초기화, 콜백 처리, 종료를 담당한다.

## 패키지 변경

| 패키지 | 버전 | 처리 |
| --- | --- | --- |
| Netcode for GameObjects | 2.14.0 | 유지 |
| Unity Transport | 2.7.4 | NGO의 의존성으로 설치 |
| Steamworks.NET | 2025.165.0 | Steam API C# 래퍼 |
| SteamNetworkingSockets Transport | 1.0.1 | Steam P2P 전송과 NGO 연결 |

Multiplayer Services만 필요로 하던 Authentication, Services Core, QoS, Wire, Deployment, Deployment API도 패키지 잠금 파일에서 정리했다. Unity가 프로젝트 변경을 감지하면 Package Manager에서 제거 결과를 반영한다. 작업 중이면 완료될 때까지 기다린다.

사용자가 설치한 Multiplayer Play Mode와 다른 패키지는 유지했다. 남는 패키지의 잠금 버전은 유지하고 의존성 깊이를 갱신했다. 두 개발자는 Packages/manifest.json과 Packages/packages-lock.json을 함께 공유한다.

Services에 기존 Cloud 연결 경고가 남아 있어도 직접 연결 코드에서는 해당 서비스를 호출하지 않는다. Cloud 프로젝트를 새로 만들거나 연결할 필요는 없다.

## 로컬 IP로 테스트

1. Unity에서 패키지 정리와 컴파일이 끝나는지 확인한다.
2. Edit > Project Settings > Player > Other Settings > Script Compilation > Scripting Define Symbols에 `JJJJ_DIRECT_TEST`를 추가한다. 기존 `JJJJ_RELAY_TEST`가 있다면 제거한다.
3. `01_Room > NetworkSystem > NgoRoomConnection`에서 **Use Direct Ip For Testing**을 켠다. 양쪽 모두 같은 연결 방식을 선택한다.
4. 실행 파일은 Development Build로 만든다. DirectTestBuildGuard가 직접 연결 기호를 켠 일반 빌드를 차단한다.
5. Player Settings에서 Run In Background를 켜고 에디터의 백그라운드 실행 설정도 확인한다.

공용 Scene List에 01_Room, 02_StageSelect, C01_S01을 등록했다. 01_Room의 Enable Scene Management를 사용한다. UI는 사용자가 직접 추가·배치한다.

## 씬과 UI 연결

하나의 Canvas 안에 TitlePanel과 RoomPanel 두 개를 만든다. RoomMenuController를 붙인 오브젝트와 NetworkSystem은 패널 바깥에 둔다. 컨트롤러가 패널의 자식이면 패널을 숨길 때 이벤트 구독과 화면 전환까지 멈출 수 있다.

```text
01_Room
├─ NetworkSystem
│  ├─ NetworkManager
│  ├─ NgoRoomConnection
│  └─ RoomReturnController     ← 게임 종료 후 로컬 타이틀 복귀
├─ RoomMenu                    ← RoomMenuController, 항상 활성화
├─ Canvas
│  ├─ TitlePanel
│  │  ├─ CreateButton          ← 방 생성
│  │  ├─ JoinButton            ← 입력한 방 코드 또는 주소로 참여
│  │  ├─ ConnectionInput       ← Join 아래의 방 코드 또는 주소 입력 TMP_InputField
│  │  └─ QuitButton            ← 게임 종료
│  ├─ RoomPanel
│  │  ├─ PlayerListPanel
│  │  │  ├─ PlayerNameText1     ← 첫 번째 이름 TMP_Text
│  │  │  ├─ PlayerNameText2     ← 두 번째 이름 TMP_Text
│  │  │  ├─ PlayerNameText3     ← 세 번째 이름 TMP_Text
│  │  │  └─ PlayerNameText4     ← 네 번째 이름 TMP_Text
│  │  ├─ ConnectionInfoText    ← 방 코드 또는 접속 주소 TMP_Text
│  │  ├─ CopyButton            ← 방 코드 또는 접속 주소 복사
│  │  ├─ InviteFriendsButton   ← Steam 친구 초대
│  │  ├─ StartButton           ← 호스트에게만 표시하는 게임 시작 버튼
│  │  └─ LeaveButton           ← 방 나가기
│  └─ StatusText               ← 어느 화면에서도 보이는 TMP_Text
└─ EventSystem                 ← InputSystemUIInputModule
```

### 화면 흐름

- 타이틀 Create: 연결 준비 후 실제 호스트 시작이 완료되면 RoomPanel을 표시한다.
- 타이틀 입력창에 코드를 적는 동안에는 연결하지 않는다.
- 타이틀 Join: 버튼을 누르는 시점에 입력한 방 코드 또는 개발용 주소를 읽는다. 성공하면 RoomPanel, 실패하면 타이틀에서 오류와 재시도를 제공한다.
- 타이틀 Quit: 실행 파일을 종료한다. 에디터에서는 Play 모드만 종료한다.
- 방 Leave: 연결 종료 완료 후 타이틀로 복귀한다. 종료 중에는 방 화면을 유지하며 중복 조작을 막는다.
- 방 Start: 최소 2명이 입장한 방장만 사용할 수 있다. 승인 후 입장 완료 전인 참가자가 있으면 시작을 기다리고, 시작 후에는 추가 입장을 거절한다. 씬 이동 중에는 시작·복사·나가기 버튼을 잠근다.
- 방 플레이어 목록: 호스트·기존 참가자·새 참가자의 NGO 연결 이벤트로 갱신한다. 방장과 본인을 구분한다. 현재 참가자 이름은 기본 표시명이며 슬롯 색상과 닉네임은 후속 범위다.

### NetworkSystem

- NetworkSystem에 `NetworkManager`, `NgoRoomConnection`, `RoomReturnController`를 붙인다. `RoomReturnController`의 **Connection**은 `NgoRoomConnection`, **Title Scene Name**은 `01_Room`이다. 현재 씬에 연결되어 있다.
- `NgoRoomConnection`이 Create 또는 Join을 처리할 때 해당 Transport를 `NetworkManager`에 지정한다.
- Player Prefab은 None으로 두고 Enable Scene Management를 켠다. 직접 연결의 Host Port 기본값은 7777이다.
- 시작·종료와 Connection Approval은 이 컴포넌트만 담당한다. Inspector의 수동 Start 버튼과 섞어 쓰지 않는다.
- NetworkSystem은 Hierarchy의 최상위 오브젝트로 둔다. 이 오브젝트 하나가 타이틀에서 선택 화면과 게임 씬까지 연결을 유지한다.

### RoomMenuController Inspector

| 필드 | 연결 대상 |
| --- | --- |
| Connection | NetworkSystem의 NgoRoomConnection |
| Title Panel | TitlePanel |
| Room Panel | RoomPanel |
| Connection Input | TitlePanel에서 Join 아래에 배치한 ConnectionInput TMP_InputField |
| Connection Info Text | RoomPanel의 ConnectionInfoText TMP_Text |
| Player Name Texts | Size 4로 두고 PlayerListPanel의 이름 Text 4개를 Element 0~3에 순서대로 연결 |
| Status Text | Canvas의 공통 StatusText TMP_Text |
| Create Button | TitlePanel의 CreateButton |
| Quit Button | TitlePanel의 QuitButton |
| Join Button | TitlePanel의 JoinButton |
| Copy Button | RoomPanel의 CopyButton |
| Invite Friends Button | RoomPanel의 InviteFriendsButton |
| Leave Button | RoomPanel의 LeaveButton |
| Start Button | RoomPanel에 직접 추가한 StartButton |

타이틀의 ConnectionInput을 한 줄의 Standard 형식으로 둔다. 연결 방식에 따라 Placeholder에 `Room code` 또는 `Host IPv4:port`가 표시된다. `InviteFriendsButton`은 Inspector에서 Button 참조만 연결하고 On Click은 비워 둔다. 한글을 표시할 TMP Font Asset을 텍스트에 지정한다.

PlayerListPanel은 이름 Text를 묶는 배치용 부모다. 스크립트에는 패널 대신 Text 4개를 순서대로 연결한다. 현재 표시명은 Host·Client 1~3이며 본인에는 (me)를 붙인다. 빈 자리의 Text는 빈 문자열로 지워 이전 이름이 남지 않게 한다. 닉네임과 Steam 이름은 이후 구현한다.

편집 중에는 패널들을 필요에 따라 열어 배치한다. 실행 시 컨트롤러가 알맞은 패널만 활성화한다. Controller와 StatusText를 패널 안으로 넣지 않는다.

### 버튼과 입력 이벤트

RoomMenuController의 버튼 필드에 각 Button 참조만 지정한다. 각 Button 컴포넌트의 On Click은 비워 두어도 된다. 컨트롤러가 활성화될 때 아래 클릭 함수를 코드에서 자동 등록하고, 비활성화될 때 자신이 등록한 이벤트를 해제한다. 반복 활성화로 이벤트가 누적되지 않으며, 이전에 Inspector에서 같은 컨트롤러의 같은 함수를 연결해 둔 경우에는 자동 이벤트를 추가하지 않아 중복 실행을 피한다. 다른 기능의 On Click 이벤트는 지우지 않는다.

| 버튼 | 함수 |
| --- | --- |
| 타이틀 Create | OnCreateRoomClicked() |
| 타이틀 Join | OnJoinRoomClicked() |
| 타이틀 Quit | OnQuitClicked() |
| 방 Copy | OnCopyConnectionInfoClicked() |
| 방 Leave | OnLeaveRoomClicked() |
| 방 Start | OnStartGameClicked() |

OnGUI와 자동 Canvas 생성은 사용하지 않는다. 패널·UI는 직접 만들고 Inspector에 참조를 지정하며, 버튼 클릭 이벤트는 코드에서 자동 등록한다.

### 방장 시작 버튼과 챕터 선택으로 이동

1. Play 모드를 종료한 뒤 RoomPanel 아래에 UI Button을 만들고 이름을 StartButton, 표시 문구를 Start Game으로 지정한다.
2. RoomMenuController의 Start Button에 이 Button을 연결한다. Button의 On Click은 비워 둔다.
3. [선택 화면 연결 방법](StageSelectionSetup.md)에 따라 `02_StageSelect`의 패널과 버튼을 연결한다.
4. Multiplayer Play Mode에서 한 플레이어는 Create, 다른 플레이어는 `127.0.0.1:7777`로 Join한다. 두 이름이 표시된 뒤 호스트에게만 Start가 보이는지 확인한다.
5. 호스트가 Start를 누르면 두 플레이어가 `02_StageSelect`로 이동한다. 호스트가 `1-1`을 선택하면 둘 다 `C01_S01`을 연다. Hierarchy의 DontDestroyOnLoad 아래 기존 NetworkSystem으로 연결을 유지한다.

씬 전환은 `RoomConnection.OpenStageSelectionAsync()`와 `StartGameAsync(stageId)`를 통해 요청한다. 실제 전환은 호스트의 `NetworkManager.SceneManager.LoadScene(..., LoadSceneMode.Single)`이 담당한다.

LoadingGame 상태는 네트워크 씬 전환 시작부터 전체 완료 알림까지 유지한다. 호스트 한 명의 LoadComplete만으로 전체 완료를 처리하지 않는다. LoadEventCompleted의 시간 초과 목록이 비어 있을 때만 상태에 All players loaded the game scene.을 표시한다. 이는 씬 로딩 완료 상태이며 캐릭터 생성·준비 확인·게임 진행 로직은 별도로 연결한다.

### Connection Info와 Copy

ConnectionInfoText는 다른 사람이 참여할 때 사용할 `IP:포트`를 표시하는 TMP_Text다. 입력창이 아니다. Copy는 이 문자열 자체만 클립보드에 복사한다.

- 방장은 방 생성 후 `https://api.ipify.org`에 GET 요청을 보내 공인 IPv4를 확인하고 Host Port를 붙인다. API 계정이나 키, 추가 패키지는 필요하지 않다.
- 조회 중에는 Copy를 비활성화한다. 실패·잘못된 응답·8초 시간 초과가 발생해도 방과 참가자 연결은 유지하고 상태 안내를 표시한다. 다시 조회하려면 방을 나갔다가 생성한다.
- 방 나가기·씬 종료 시 조회 요청을 중단한다. 이전 방의 늦은 응답은 새 방 정보를 덮어쓰지 않는다.
- 참가자는 타이틀에서 입력했던 호스트 주소를 표시하고 복사한다. 자신의 공인 IP를 별도로 조회하지 않는다.
- 별도 게임 데이터나 인증 정보를 조회 서비스에 보내지 않는다. HTTP 접속에 필요한 IP와 일반 요청 정보는 해당 서비스에서 처리한다.

외부 조회는 주소 확인이며 포트를 열거나 통신사 CGNAT을 우회하지 않는다. 공유기 외부 UDP 포트는 Host Port와 동일하게 설정한다. 예를 들어 Host Port 7777이면 외부 7777 → 내부 7777을 사용한다.

공식 API 안내: https://www.ipify.org/

공인 IP로 같은 PC나 같은 공유기에서 접속하면 NAT loopback 지원 여부에 따라 실패할 수 있다. 같은 PC 검수는 타이틀 Input에 127.0.0.1:7777, 같은 공유기는 호스트 내부 IPv4:7777을 직접 입력한다. 자동 표시·Copy 주소는 다른 공유기의 참가자에게 전달하는 용도다.

## 같은 PC·같은 공유기에서 먼저 확인

1. 에디터 타이틀에서 Create를 누른다. 방 화면 첫 이름 칸에 방장 (나)가 보이고, 잠시 후 ConnectionInfoText에 공인 IP:7777이 표시되는지 확인한다. 게임 포트 7777은 상태 문구에도 표시된다.
2. 같은 PC의 Development Build에서는 타이틀 입력창에 127.0.0.1:7777을 직접 입력하고 Join을 누른다. 이 검수에서는 자동 표시된 공인 IP를 사용하지 않는다.
3. 실제 NGO 연결 후 양쪽 방 화면에서 이름 Text 두 칸이 채워지고 나머지 두 칸은 비어 있는지 확인한다. 연결 대기는 최대 20초다.
4. 나가기, 같은 주소로 다시 참여, 호스트 종료 후 참가자의 끊김 안내를 확인한다.
5. 같은 공유기의 다른 PC에서는 입력창에 호스트 내부 IPv4를 적는다. 예를 들어 호스트 IP가 192.168.0.10이면 `192.168.0.10:7777`이다.
6. 같은 PC에서도 클라이언트 송신 포트는 자동 배정되므로 여러 개발 빌드가 같은 호스트 포트에 참여할 수 있다. 두 호스트를 띄울 때는 서로 다른 Host Port가 필요하다.

숫자 IPv4만 지원한다. 포트를 생략하면 7777을 사용한다. 도메인·IPv6·축약 IP·수신 전용 주소·멀티캐스트 주소는 거절한다. 포트는 1~65535 범위다.

## 다른 공유기의 PC에서 연결

호스트 쪽에서 아래 작업을 한다. 실제 IP는 각 환경에서 확인해야 하며 아래 주소는 예시다.

1. Windows 네트워크 설정 또는 ipconfig에서 호스트 내부 IPv4와 기본 게이트웨이를 확인한다.
2. 공유기 관리자 화면에서 호스트 PC의 내부 IP를 DHCP 주소 예약으로 고정한다.
3. 포트 포워딩 규칙을 만든다. 기본 설정 예시는 아래와 같다.

| 설정 | 예시 |
| --- | --- |
| 프로토콜 | UDP |
| 외부 포트 | 7777 |
| 대상 내부 IP | 192.168.0.10 |
| 내부 포트 | 7777 |

4. Windows 방화벽에서 테스트 게임 또는 해당 UDP 포트의 인바운드 통신을 허용한다. 방화벽 전체를 끄지 않는다.
5. 공유기의 인터넷/WAN 정보에서 공인 IPv4를 확인하고 자동 조회 결과와 비교한다.
6. 호스트가 방을 열면 공인 IP 조회 완료 후 표시되는 주소를 Copy로 복사해 외부 참가자에게 전달한다. 참가자는 타이틀 입력창에 붙여 넣고 Join을 누른다. 외부 UDP 포트와 내부 포트는 Host Port와 동일하게 설정한다.
7. 외부 접속 검수는 실제 다른 공유기의 PC에서 진행한다. 같은 공유기에서 공인 IP로 접속하면 공유기의 NAT loopback 지원 여부 때문에 결과가 달라질 수 있다.

통신사 CGNAT이거나 상위 공유기가 있는 이중 NAT 환경에서는 공유기 한 대의 설정만으로 연결되지 않을 수 있다. WAN 주소와 통신사 공인 IP 제공 여부, 상위 공유기 설정을 확인한다. 공인 IP가 고정 IP일 필요는 없지만 변경되면 새 주소를 전달해야 한다. 이 구현은 NAT 우회·UPnP·자동 포트 개방을 수행하지 않는다.

참고:

- Unity 직접 연결과 NAT 제약: https://github.com/Unity-Technologies/com.unity.multiplayer.docs/blob/main/docs/relay/relay.md
- 공유기 포트 포워딩 조건: https://www.tp-link.com/sg/support/faq/785/

## Steam으로 두 PC 테스트

1. `01_Room > NetworkSystem > NgoRoomConnection`의 **Use Direct Ip For Testing**이 꺼져 있는지 확인하고 같은 Windows Development Build를 두 PC에서 사용한다.
2. Steam에 각자 다른 계정으로 로그인한다. 로컬 실행용 `steam_appid.txt`를 각 빌드의 실행 파일 옆에 두고 양쪽에 같은 App ID를 적는다. 게임의 App ID가 준비되기 전 개발 연결 시험에는 Valve 예제의 `480`을 사용한다.
3. 호스트가 **Create Room → Copy Code**를 누르고 코드를 팀원에게 전달한다. 팀원은 `Room code`에 붙여 넣고 **Join Room**을 누른다.
4. 팀원이 나간 뒤 호스트가 **Invite Friends**로 Steam 오버레이를 열고 초대를 보낸다. 팀원이 게임을 켠 상태에서 수락해 같은 방에 들어오는지 확인한다. 게임이 꺼져 있을 때 수락하는 테스트는 JumpX4 App ID로 Steam에서 실행할 수 있는 빌드에서 진행한다.
5. 호스트가 **Start → Chapter 1 → 1-1**로 넘어가 양쪽에서 로딩과 점프를 확인한다. 챕터 선택·플레이 중에는 새로 참가할 수 없고, 호스트가 로비로 돌아오면 같은 코드를 다시 사용할 수 있다.

직접 실행하는 테스트용 `steam_appid.txt`는 Git에서 제외한다. Steam에 올리는 빌드는 앱에서 발급받은 App ID를 사용하며, 업로드 폴더는 `steam_appid.txt` 없이 준비한다. 출시 빌드의 Standalone Scripting Define Symbols에서 `JJJJ_DIRECT_TEST`를 빼면 IPv4·공인 IP 조회 코드가 컴파일에서 제외된다.

[Steamworks 초기화와 테스트용 App ID](https://partner.steamgames.com/doc/sdk/api#initialization_and_shutdown) · [Steam Datagram Relay](https://partner.steamgames.com/doc/features/multiplayer/steamdatagramrelay)

## 검수할 항목

- 호스트와 참가자 역할을 바꿔 같은 PC·같은 공유기·다른 공유기에서 연결한다.
- 총 4명 연결, 여러 명 동시 참여, 5번째 참여 거절, 한 명 퇴장 후 새 참가자 참여를 확인한다.
- 빈 입력, 잘못된 IPv4·포트, 열리지 않은 포트, 방화벽 차단, 호스트 종료, 통신 끊김, 실패 뒤 재시도를 확인한다.
- Unity·NGO·Transport 버전, 실행 환경, 인원수, 재현 절차와 결과를 기록한다.
- 공동 씬 전환은 구현했다. 호스트 이전·완전히 종료된 연결의 자동 재접속·진행 중 합류는 구현하지 않았다. 기존 연결 회복과 최종 이탈 후 스테이지 초기화는 온라인 조작 안내를 따른다.

## 이번 변경 기록

- RelayRoomConnection을 DirectRoomConnection으로 교체하고 Cloud 인증·Relay 호출을 제거했다.
- 접속 정보 규격과 UI 필드 이름을 직접 연결·Steam 양쪽에 사용할 수 있게 변경했다.
- TitlePanel의 Join 아래에 ConnectionInput을 배치한다. Join 클릭 시 입력한 주소로 연결한다.
- RoomMenuController가 버튼 클릭 이벤트를 자동 등록·해제한다. Button의 On Click에 함수를 수동 연결할 필요가 없다.
- Start Button과 Game Scene Name 필드를 추가했다. 호스트의 시작 요청은 NGO 네트워크 씬 전환으로 전체 참가자에게 전달한다.
- 01_Room의 네트워크 씬 관리를 켜고 공용 Scene List를 01_Room → 02_Game 순서로 등록했다. NetworkSystem은 씬 이동 후에도 유지한다.
- 방 화면은 PlayerListPanel의 이름 Text 4개, 자동 조회 ConnectionInfoText, Copy, Leave로 구성한다. ShareAddressInput과 주소 편집 코드는 제거했다.
- 방 생성 시 ipify HTTPS 조회로 공인 IPv4를 표시하며 조회 실패로 방을 닫지 않는다.
- NGO 입장·퇴장 이벤트를 공통 RoomPlayer 목록으로 제공한다. 목록 표시에는 방장·본인 구분을 반영한다.
- 테스트 빌드 가드를 DirectTestBuildGuard로 교체했다.
- Multiplayer Services와 해당 SDK만 요구하는 의존성을 정리하고 설치된 Transport 버전을 명시했다.
- UI·추가 게임 씬·공유기·방화벽은 사용자가 직접 설정한다. 실제 외부 PC 연결은 설정 이후 검수해야 한다.

## 방 연결 구현 당시 검증 기록

- 설치된 Unity 6000.3.28f1, NGO 2.14.0, Transport 2.7.4의 실제 DLL을 참조해 에디터·개발·일반 빌드 조건의 C# 컴파일을 통과했다. Unity 전체 플레이어 빌드를 생성한 결과는 아니다.
- 입력·정원·연결 종료, 참가자 이름 네 칸, 패널 전환, Quit·Copy, 공인 IP 조회, 호스트 시작 권한·로딩 완료·중복 요청·실패 복구·시작 버튼 이벤트를 포함한 130개 대역 검증을 통과했다.
- 시작 버튼은 사용자가 RoomPanel에 배치하고 참조를 지정한 뒤 실제 Multiplayer Play Mode에서 동반 씬 전환을 확인해야 한다. 대역 검증과 DLL 컴파일은 실제 Unity 씬 로딩을 대신하지 않는다.
- 대역 검증은 실제 UDP 송수신과 외부 PC 통신을 대체하지 않는다. 실제 연결은 위 절차로 별도 검수해야 한다.

이후 추가한 최소 2명 시작 조건·전체 로딩 성공 판정·공유 캐릭터 조작의 현재 검증 결과는 [OnlineJumpSetup.md](OnlineJumpSetup.md)에 정리했다.
