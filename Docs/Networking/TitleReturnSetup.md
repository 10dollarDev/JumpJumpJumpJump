# 연결 종료 후 타이틀 복귀

기준: JUMP-20-연결-종료-타이틀-복귀. 기존 공유 캐릭터 연동 이후, 게임에서 종료된 PC가 타이틀로 돌아가 새 방을 생성하거나 참가하는 흐름을 추가했다.

## 동작

- 게임 중 본인이 나가기: 통신 종료 완료 → 타이틀 복귀 → `You left the room.` 표시.
- 호스트 종료·연결 최종 이탈·전송 실패: 본인의 통신 종료 완료 후 타이틀로 복귀하고 종료 사유 표시.
- 다른 참가자만 이탈: 두 명 이상이 남으면 스테이지를 재시작하고 권한을 재배분한다. 호스트만 남으면 연결을 유지한 채 로비의 방 화면으로 돌아간다. 로딩이 완료되면 같은 방 주소로 다시 참가할 수 있다.
- 기존 NGO 연결이 유지되는 일시적인 통신 대기는 게임 씬에 유지한다. 최종 종료가 확정된 뒤 복귀한다.
- 게임 씬 로딩 중 최종 연결 종료도 복귀 대상이다. 타이틀에서의 참가 거절·접속 실패·일반적인 로비 퇴장은 타이틀을 다시 로딩하지 않는다.
- 게임 로딩을 이미 시작했다면 현재 타이틀이 보여도 복귀 씬 전환을 예약한다. 먼저 요청한 게임 씬이 늦게 활성화되어 종료된 PC가 게임 화면에 남는 것을 방지한다.
- 게임 진행 중 새 참가와 완전히 이탈한 참가자의 재입장은 기존 승인 조건대로 거절한다. 타이틀로 돌아온 뒤 다른 대기 중인 방에 참가하거나 새 방을 생성한다.
- 프로그램이 충돌하여 종료된 PC에는 복귀 화면을 띄울 수 없다. 앱이 실행 중인 연결 종료를 처리하는 기능이다. 호스트 이전은 추가하지 않았다.

## 이미 연결한 부분

`Assets/1.Scenes/Network/01_Room.unity`의 기존 **NetworkSystem**에 `RoomReturnController`를 추가하고 다음을 연결했다.

- Connection: 같은 NetworkSystem의 DirectRoomConnection.
- Title Scene Name: `01_Room`.

기존 RoomMenuController의 Status Text가 종료 사유를 표시한다. 이 Text는 Canvas 아래에서 타이틀·방 화면에 공통으로 사용한다. 기존 TitlePanel, RoomPanel, Create / Join 버튼 참조를 사용한다.

Build Profiles의 Scene List에는 기존처럼 01_Room과 02_Game이 활성화되어 있다. 다른 타이틀 씬으로 바꾸면 Title Scene Name과 Scene List를 함께 변경한다. 직접 연결 테스트는 JJJJ_DIRECT_TEST와 기존 패키지를 사용하며 새 패키지를 설치하지 않았다.

DirectRoomConnection의 Lobby Scene Name(현재 `01_Room`)은 호스트만 남았을 때 돌아갈 씬이다. 이 경우 현재 NetworkSystem과 방 주소를 유지하며 RoomMenuController가 기존 연결을 다시 사용한다. 타이틀이나 로비 씬을 분리하면 각각의 이름을 설정한다.

## 게임 나가기 UI를 직접 연결하는 방법

자동 연결 종료 복귀는 위 설정으로 동작한다. 게임에서 사용자가 직접 나갈 버튼은 아래처럼 만든다.

1. 재생을 종료하고 **02_Game** 씬을 연다.
2. Canvas와 **Leave Game** Button을 직접 만든다. 게임 UI 입력을 받을 EventSystem과 InputSystemUIInputModule도 확인한다.
3. Canvas 또는 항상 활성화된 게임 UI 관리 오브젝트에 **GameSessionMenuController**를 추가한다.
4. **Leave Game Button**에 만든 버튼을 연결한다. Button의 On Click에는 함수를 추가하지 않는다. 코드에서 중복을 검사하고 리스너를 연결한다.
5. 필요하면 별도의 TMP Text를 만들고 **Status Text**에 연결한다. 복귀 중 안내와 설정 오류를 영어로 표시한다. 공유 캐릭터 진행 상태 Text와 별도의 Text를 사용한다.
6. 씬을 저장하고 01_Room에서 실행한다. 게임 씬의 컨트롤러가 유지 중인 RoomReturnController.Instance를 찾으므로 다른 씬의 NetworkSystem을 Inspector에 끌어다 넣지 않는다.

UI·OnGUI·새 Canvas를 런타임 코드에서 생성하지 않는다. 게임 씬을 단독 실행하여 세션이 없으면 버튼을 비활성화하고 `Start from the title scene to connect.`를 표시한다.

## 왜 NetworkSystem을 교체하는가

기존 NetworkSystem은 DontDestroyOnLoad로 게임 씬까지 유지된다. 그 상태에서 01_Room을 바로 로딩하면 씬에 저장된 새 NetworkSystem과 겹칠 수 있다.

이번 복귀는 다음 순서로 처리한다.

```text
로컬 세션 종료 요청 또는 최종 종료 감지
→ RoomConnection.IsNetworkStopped 확인
→ 타이틀 비동기 로딩 시작, allowSceneActivation=false
→ 타이틀 로딩 준비 완료
→ 종료 사유를 로컬 임시 보관
→ 이전 NetworkSystem 파괴와 NGO Singleton 정리 완료 대기
→ allowSceneActivation=true
→ 새 타이틀 NetworkSystem.Awake
→ 종료 사유를 새 RoomConnection에 복원
→ 기존 RoomMenuController가 타이틀·문구·버튼 상태 갱신
```

임시 종료 사유는 해당 PC의 씬 전환에만 사용하며 네트워크로 전송하지 않는다. 새 타이틀에서 한 번 소비하고, 새 Play 실행 때도 초기화한다. NGO 종료가 끝나기 전에는 새 접속을 허용하지 않는다.

잘못된 타이틀 설정이나 로딩 시작 실패에서는 이전 NetworkSystem을 파괴하지 않고 오류를 표시한다. 자동 복귀가 매 프레임 실패 요청을 반복하지 않게 한 번만 시도하며, 게임 나가기 버튼으로 수동 재시도할 수 있다.

## 변경 파일과 읽기 순서

| 파일 | 확인할 메서드·속성 | 역할 |
| --- | --- | --- |
| RoomConnection.cs | IsNetworkStopped, RestoreTitleNotice | 통신 제공자 공통 종료 완료 규격과 새 타이틀의 사유 복원 |
| DirectRoomConnection.cs | IsNetworkStopped, CloseAsync, StopNetworkAsync, OnStopped | NGO 실제 종료 확인, 원래 종료 사유 보존, 늦은 종료 완료 알림 |
| RoomReturnController.cs | Awake / OnEnable | 유지할 세션과 기존 방 상태 연결, 새 타이틀의 안내 복원 |
| RoomReturnController.cs | OnConnectionChanged / TryAutoReturn / Update | 게임에 들어갔던 로컬 세션의 최종 종료만 감지 |
| RoomReturnController.cs | ReturnToTitleAsync | 정상·실패 종료의 공통 정리와 씬 전환, 중복 요청 잠금 |
| RoomReturnController.cs | SetStatus / OnDisable / OnDestroy / OnApplicationQuit / ResetRuntimeState | UI 알림과 구독·인스턴스·실행 간 임시 상태 정리, 앱 종료 중 복귀 요청 차단 |
| GameSessionMenuController.cs | OnEnable / BindLeaveButton / ResolveSession | 직접 만든 버튼과 현재 세션 연결 |
| GameSessionMenuController.cs | OnLeaveGameClicked / Refresh / Update / OnDisable | 나가기 요청, 진행 중 버튼 잠금, 세션 교체·종료 정리 |
| RoomMenuController.cs | Refresh | 실제 통신 종료 완료 후에만 Create / Join 활성화 |

공유 캐릭터·점프·아이템의 계산은 이 브랜치에서 변경하지 않았다. 이전 문서인 OnlineJumpCodeGuide.md는 해당 게임플레이 연동의 읽기 안내다.

## 직접 검수할 순서

1. MPPM 2개 인스턴스로 01_Room에서 Create / Join한다. 같은 PC의 참가 주소는 `127.0.0.1:7777`을 사용한다.
2. 게임 시작 후 일반 참가자가 Leave Game을 누른다. 나간 참가자는 타이틀과 정상 퇴장 안내를 보고, 호스트는 로비의 방 화면과 본인 이름을 확인한다. 같은 주소로 다시 참가해 게임을 시작한다.
3. 3명으로 시작해 참가자 한 명만 나간다. 나간 PC는 타이틀, 남은 2명은 기존 스테이지 재시작·권한 재배분을 유지하는지 확인한다.
4. 호스트가 Leave Game을 누르거나 호스트 앱을 종료한다. 실행 중인 참가자들은 최종 연결 종료 처리 후 타이틀로 돌아오고 종료 사유를 확인한다.
5. 돌아온 타이틀에서 Create로 새 방을 만들고 다른 참가자가 Join한다. 같은 과정을 반복해 NetworkManager·NetworkSystem이 중복되지 않는지 확인한다.
6. 타이틀에서 진행 중인 게임에 Join하여 거절되는 경우, 현재 타이틀을 재로딩하지 않고 오류와 재시도 버튼을 유지하는지 확인한다.
7. 게임 중 잠깐의 응답 중단은 기존 연결 회복 정책대로 게임 씬에서 대기해야 한다. 네트워크 종료가 확정되기 전에는 타이틀로 복귀하지 않는다.

## 검증 기록

- 설치된 실제 SDK를 참조한 에디터·Development Build·출시 조건 C# 컴파일 통과.
- 신규 타이틀 복귀 대역 검증 38개 통과: 정상·실패·로딩 중 종료, 다른 참가자 이탈 무시, 종료 지연, 사유 복원, Create / Join 재사용, 중복 클릭, 시스템 파괴·씬 활성화 순서, 잘못된 씬·로딩 예외와 재시도, 앱 종료 중 복귀 차단, 타이틀에서 진행 중인 게임 로딩 뒤의 복귀 예약.
- 기존 직접 연결·UI·씬 시작 대역 검증 132개와 전체 로딩 준비 검증 10개 통과. 이전 검증 자료의 한국어 이름 기대값과 1인 시작 조건을 현재 코드의 영문 이름·최소 2인 조건에 맞췄다.
- 기존 공유 캐릭터·권한·아이템·통신 대기 대역 검증 352개 통과.
- 별도 최소 Unity 프로젝트에서 실제 NGO 호스트·UDP·씬 로딩·버튼 콜백을 사용한 27개 검사 통과. 정상 퇴장과 외부 Shutdown으로 두 번의 게임→타이틀 복귀, 이전 Singleton 정리, 새 NetworkManager 하나만 생성, 종료 사유·버튼·패널 복원, 같은 포트로 호스트 재생성, 참가 클라이언트 시작·중단과 이후 재생성을 확인했다. 실제 StartGameAsync 직후 로딩 중에 종료해도 지연된 게임 로딩 뒤에 새 타이틀로 복귀하는 경우도 확인했다.
- 위 실제 실행 검사는 로컬 호스트 한 프로세스의 생명주기 검사다. 두 번의 일반 왕복에서는 최소 2인 시작 버튼 대신 NGO 씬 매니저를 직접 호출했다. 로딩 중 종료 검사에서는 시작 조건용 참가자 목록만 2명으로 설정하고 실제 StartGameAsync를 호출했다. 실제 MPPM 2·3인 재접속 성공과 WAN·Steam 통신은 위 수동 검수 순서로 별도 확인한다.
- 별도 Windows 테스트 빌드 세 프로세스에서 실제 UDP로 연결해 3→2명일 때 게임 씬 유지와 참가 거절, 2→1명일 때 로비 복귀와 기존 NetworkManager 유지, 같은 주소 재참가, 두 번째 게임 시작, 호스트 퇴장 시 타이틀 복귀를 확인했다.
- 검증 코드·대역·별도 프로젝트는 Library/NetworkingValidation에 두어 게임 빌드에 포함되지 않는다. 제품 프로젝트에 임시 검증 컴포넌트나 UI를 추가하지 않았다.
