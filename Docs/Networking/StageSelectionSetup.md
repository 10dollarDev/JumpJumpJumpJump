# 챕터와 스테이지 선택 연동

`01_Room`의 호스트가 Start를 누르면 전원이 `02_StageSelect`로 이동한다. 선택 중에도 같은 방과 참가자 목록을 유지한다. 호스트가 챕터 버튼을 누르면 참가자에게도 같은 챕터의 스테이지 목록이 표시된다. 호스트가 `1-1`을 확정하면 전원이 현재 `02_Game`으로 이동한다. 실제 플레이는 전원 로딩 완료 이후부터 시작한다.

이번 브랜치의 해금 규칙은 카탈로그의 첫 스테이지다. 개인별 클리어 저장, 클리어에 따른 해금, 다음 스테이지 자동 이동은 이후 작업에서 추가한다. 새 패키지를 설치할 필요가 없다.

## 연결된 설정

- `01_Room`의 **NetworkSystem > DirectRoomConnection**에 **Stage Catalog**와 **Stage Selection Scene Name**(`02_StageSelect`)을 연결했다. 로비의 Start Button을 그대로 사용한다.
- `02_StageSelect`에 **Main Camera**, **EventSystem**과 **StageSelectionMenu**를 배치했다. `StageSelectionMenu`의 `NetworkObject`는 열린 챕터 번호를 전달한다. 방 연결은 `01_Room`에서 유지되는 기존 `NetworkSystem`이 담당한다.
- `Assets/4.Resources/StageCatalog.asset`의 **Chapters[0] > Stages[0]**은 `C01_S01`과 `02_Game`을 연결한다. 스테이지 씬을 나중에 교체하려면 **Scene Name**만 바꾸고 ID는 유지한다.
- 공용 Scene List에 `01_Room`, `02_StageSelect`, `02_Game`이 활성화되어 있다. 별도 Scene List를 쓰는 Build Profile에도 세 씬을 등록한다.

## 선택 UI 연결

`02_StageSelect`에서 Canvas와 패널을 만든다. **ChapterPanel**과 **Chapter1StagesPanel**은 서로의 자식으로 두지 않고 Canvas 아래에 나란히 배치한다. `StageSelectionMenu`는 씬 루트에 둔다.

```text
02_StageSelect
├─ StageSelectionMenu   ← 이미 배치됨
├─ Main Camera          ← 이미 배치됨
├─ EventSystem          ← 이미 배치됨
└─ Canvas               ← 직접 만들 UI
   ├─ ChapterPanel
   │  └─ Chapter1Button
   ├─ Chapter1StagesPanel
   │  ├─ Stage1Button
   │  └─ BackToChaptersButton
   ├─ BackToLobbyButton
   ├─ LeaveRoomButton
   └─ StatusText
```

`StageSelectionMenuController`의 Inspector에 아래 참조를 연결한다. 버튼의 **On Click** 목록은 비워 둔다. 코드의 `OnEnable()`이 클릭 함수를 등록한다.

| Inspector 필드 | 연결할 UI |
|---|---|
| Chapter Panel | `ChapterPanel` |
| Chapter Views → Element 0 → Chapter Button | `Chapter1Button` |
| Chapter Views → Element 0 → Stage Panel | `Chapter1StagesPanel` |
| Chapter Views → Element 0 → Stage Buttons → Element 0 | `Stage1Button` |
| Back To Chapters Button | `BackToChaptersButton`. 호스트가 전원의 챕터 목록을 다시 연다. |
| Back To Lobby Button | `BackToLobbyButton`. 호스트가 같은 방을 유지하며 전원을 로비로 돌려보낸다. |
| Leave Room Button | `LeaveRoomButton`. 참가자는 본인 연결을 끝내고, 호스트는 방을 닫는다. |
| Chapter Title Text, Status Text | 선택적인 TMP Text. 챕터 이름과 현재 영어 안내를 표시한다. |

챕터나 스테이지를 더 연결할 때는 **Chapter Views**와 **Stage Buttons**의 순서를 카탈로그 순서에 맞춘다. 새 항목을 만들면 초기 해금 대상이 아닌 챕터와 스테이지는 비활성화된다.

## 코드 읽는 순서

1. `RoomMenuController.OnStartGameClicked()`가 `RoomConnection.OpenStageSelectionAsync()`를 호출한다.
2. `DirectRoomConnection.LoadRoomScene()`은 로딩부터 새 참가를 잠근다. `OnSceneEvent()`에서 전원 완료를 확인해 `SelectingStage`로 바꾼다.
3. `StageSelectionMenuController.SelectChapter()`가 서버만 쓸 수 있는 `selectedChapter`에 값을 넣는다. 각 PC에서 이 값이 바뀌면 `Refresh()`가 해당 스테이지 패널을 보여준다.
4. `SelectStage()`가 씬 이름 대신 스테이지 ID를 보낸다. `DirectRoomConnection.StartGameAsync()`가 호스트·정원·해금을 확인하고 카탈로그의 씬을 연다.
5. 선택 화면에서 연결이 최종 종료된 PC는 `RoomReturnController`로 타이틀에 복귀한다. 호스트만 남으면 `DirectRoomConnection`이 방을 유지한 채 로비로 복귀한다.

## Multiplayer Play Mode 확인

1. UI 참조를 연결한 뒤 `01_Room`을 실행한다. 한 PC에서 두 인스턴스를 쓸 때는 `127.0.0.1:7777`로 참가한다.
2. 호스트가 Start를 누르면 둘 다 `02_StageSelect`에 도착한다. 호스트가 Chapter 1을 누르면 참가자에게도 `1-1` 화면이 열리고, 참가자 버튼은 비활성화되어야 한다.
3. Back To Lobby로 전원이 같은 방으로 돌아가는지 확인한 뒤 다시 Start한다. `1-1`을 누르면 전원이 `02_Game`에 들어가서 조작할 수 있어야 한다.
4. 선택 화면에서 참가자가 Leave Room을 누른다. 참가자는 타이틀로, 호스트만 남으면 호스트는 로비로 돌아간다. 다시 참가한 뒤 호스트가 선택 화면에서 방을 나가면 양쪽이 타이틀로 돌아온다.

에디터·개발·출시 조건의 C# 컴파일과 연결 상태 검사 44개를 통과했다. 별도 검증 프로젝트의 Unity 빌드 세 개를 로컬 UDP로 연결해 선택 씬 로딩, 챕터 표시 동기화, 참가자 권한 제한, 잠긴 스테이지 제한, 로비 복귀와 재참가, `1-1` 씬 이동을 확인했다. 이 검증에서는 실제 선택 씬과 카탈로그를 가져오고 버튼은 검증 프로젝트에만 연결했다.
