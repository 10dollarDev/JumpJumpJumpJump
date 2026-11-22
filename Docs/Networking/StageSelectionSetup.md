# 챕터와 스테이지 선택 연동

`01_Room`의 호스트가 Start를 누르면 전원이 `02_StageSelect`로 이동한다. 선택 중에도 같은 방과 참가자 목록을 유지한다. 호스트가 챕터 버튼을 누르면 참가자에게도 같은 챕터의 스테이지 목록이 표시된다. 호스트가 `1-1`을 확정하면 전원이 `C01_S01`로 이동한다. 실제 플레이는 전원 로딩 완료 이후부터 시작한다.

새 기록에서는 카탈로그에 지정한 첫 스테이지만 열린다. 첫 스테이지부터 연속으로 클리어한 범위와 그다음 스테이지를 선택할 수 있다. 챕터는 안에 열린 스테이지가 하나 이상 있을 때 해금된다. 선행 스테이지를 건너뛰고 클리어한 기록도 저장되며, 이후 선행 스테이지를 깨면 기존 기록까지 해금에 반영된다.

골에 도착하면 호스트가 스테이지 ID를 전원에게 보내고 각 PC가 자기 파일에 기록한다. Steam 모드에서는 `Application.persistentDataPath/Saves/<SteamID64>/progress.json`, IP 테스트 모드에서는 `Application.persistentDataPath/Saves/DirectTest/progress.json`을 사용한다. 같은 PC의 IP 테스트 인스턴스는 같은 로컬 파일을 사용한다. 서로 다른 기록으로 검수할 때는 각자 다른 PC나 다른 Steam 계정을 사용한다. 선택 화면의 자물쇠와 선택 가능 범위는 해당 방 호스트의 기록을 기준으로 맞춘다.

Windows에서 저장 폴더는 `%USERPROFILE%\AppData\LocalLow\100DollarDev\JumpX4\Saves`다. 해당 계정이나 IP 테스트 프로필에 새 파일이 아직 없으면, 방을 만들거나 참가할 때 이전 `DefaultCompany\JumpX4\Saves`의 같은 프로필 기록을 새 위치에 복사한다.

클리어 뒤 기본 2초가 지나면 호스트가 같은 챕터의 다음 스테이지로 전원을 이동시킨다. 챕터 마지막 스테이지에서는 선택 화면으로 돌아간다. `C01_S01`과 `C01_S02`에는 호스트가 전원을 선택 화면으로 돌려보낼 수 있는 **Stage Select** 버튼이 연결되어 있다. 다음 스테이지의 씬을 열 수 없는 경우에도 선택 화면으로 돌아간다.

골은 `StageTrigger`의 **Reached Goal**을 켜서 연결한다. 현재 1-1에는 골이 배치되어 있고, 1-2에서 실제 골 도착으로 자동 복귀를 테스트하려면 해당 스테이지에도 골을 연결한다.

## 연결된 설정

- `01_Room`의 **NetworkSystem > NgoRoomConnection**에 **Stage Catalog**와 **Stage Selection Scene Name**(`02_StageSelect`)이 연결되어 있다.
- `02_StageSelect`의 `StageSelectionMenu`는 열린 챕터 번호와 호스트가 해금한 스테이지 범위를 참가자에게 전달한다.
- `Assets/4.Resources/StageCatalog.asset`의 **Chapters[0] > Stages[0]**은 ID `C01_S01`과 씬 `C01_S01`을 연결한다. 스테이지 씬을 교체할 때는 **Scene Name**을 바꾸고 ID를 유지한다.
- 공용 Scene List에 `01_Room`, `02_StageSelect`, `C01_S01`, `C01_S02`가 활성화되어 있다. 별도 Scene List를 쓰는 Build Profile에도 필요한 씬을 등록한다.

## 선택 UI 연결

`02_StageSelect`의 모든 챕터가 한 스테이지 패널을 공유한다. 현재 씬에는 **ChapterPanel**, 공용 **Chapter1StagePanel**, 챕터 버튼 네 개와 스테이지 버튼 네 개가 연결되어 있다. 버튼을 누르면 그 순번을 현재 선택한 챕터의 스테이지 ID로 해석한다.

```text
02_StageSelect
├─ StageSelectionMenu   ← 이미 배치됨
├─ Main Camera          ← 이미 배치됨
├─ EventSystem          ← 이미 배치됨
└─ Canvas               ← 직접 만들 UI
   ├─ ChapterPanel
   │  └─ Chapter1Button ~ Chapter4Button
   ├─ Chapter1StagePanel  ← 챕터마다 재사용
   │  └─ Stage1Button ~ Stage4Button
   ├─ BackToChaptersButton
   ├─ BackToLobbyButton
   ├─ LeaveRoomButton
   └─ StatusText
```

`StageSelectionMenuController`의 Inspector에 아래 참조를 연결한다. 버튼의 **On Click** 목록은 비워 둔다. 코드의 `OnEnable()`이 클릭 함수를 등록한다.

| Inspector 필드 | 연결할 UI |
|---|---|
| Chapter Panel | `ChapterPanel` |
| Chapter Buttons | `Chapter1Button`부터 챕터 순서대로 네 개 |
| Stage Panel | 모든 챕터가 사용하는 `Chapter1StagePanel` |
| Stage Buttons | `Stage1Button`부터 스테이지 순번대로 네 개 |
| Back To Chapters Button | `BackToChaptersButton`. 호스트가 전원의 챕터 목록을 다시 연다. |
| Back To Lobby Button | `BackToLobbyButton`. 호스트가 같은 방을 유지하며 전원을 로비로 돌려보낸다. |
| Leave Room Button | `LeaveRoomButton`. 참가자는 본인 연결을 끝내고, 호스트는 방을 닫는다. |
| Chapter Title Text, Status Text | 선택적인 TMP Text. 챕터 이름과 현재 영어 안내를 표시한다. |

챕터·스테이지 버튼의 바로 아래에 이름이 `LockImage` 또는 `LockIcon`인 UI Image를 배치하고 **Source Image**에 `Assets/4.Resources/LockImage.png`를 넣는다. 컨트롤러가 활성화될 때 Image와 TMP 텍스트를 찾아 보관하고, Image의 **Raycast Target**을 끄고 색상의 알파를 100%로 맞춘다. 잠긴 버튼에는 자물쇠를, 해금된 버튼에는 텍스트를 표시한다. 카탈로그에 아직 등록되지 않은 챕터나 스테이지 순번도 잠긴 상태로 표시된다.

## 코드 읽는 순서

1. `RoomMenuController.OnStartGameClicked()`가 `RoomConnection.OpenStageSelectionAsync()`를 호출한다.
2. `NgoRoomConnection.LoadRoomScene()`은 로딩부터 새 참가를 잠근다. `OnSceneEvent()`에서 전원 완료를 확인해 `SelectingStage`로 바꾼다.
3. `StageSelectionMenuController.SelectChapter()`가 서버만 쓸 수 있는 `selectedChapter`에 값을 넣는다. 각 PC에서 이 값이 바뀌면 `Refresh()`가 공용 패널에서 현재 챕터의 해금과 자물쇠를 갱신한다.
4. `SelectStage()`가 스테이지 ID를 보낸다. `NgoRoomConnection.StartGameAsync()`가 호스트·정원·해금을 확인하고 ID를 기억한 뒤 카탈로그의 씬을 연다.
5. `SharedCharacterNetworkController.ResolveStageTrigger()`가 클리어를 확정하면 `RecordStageClearRpc()`가 전원에게 ID를 보내고 `StageProgressStore`가 각자 저장한다.

## Multiplayer Play Mode 확인

1. UI 참조를 연결한 뒤 `01_Room`을 실행한다. 한 PC에서 두 인스턴스를 쓸 때는 `127.0.0.1:7777`로 참가한다.
2. 호스트가 Start를 누르면 둘 다 `02_StageSelect`에 도착한다. 호스트가 Chapter 1을 누르면 참가자에게도 `1-1` 화면이 열리고, 참가자 버튼은 비활성화되어야 한다.
3. 새 기록으로 호스트가 스테이지 목록을 열면 `1-1`이 열리고 `1-2`에 자물쇠가 보여야 한다. `1-1`을 클리어하면 같은 방에서 둘 다 `1-2`로 넘어간다. 호스트가 **Stage Select**로 돌아가면 양쪽 모두 `1-2`의 자물쇠가 사라져야 한다.
4. 선택 화면에서 참가자가 Leave Room을 누른다. 참가자는 타이틀로, 호스트만 남으면 호스트는 로비로 돌아간다. 다시 참가한 뒤 호스트가 선택 화면에서 방을 나가면 양쪽이 타이틀로 돌아온다.

에디터·개발·출시 조건의 C# 컴파일과 연결 상태 검사 44개를 통과했다. 별도 검증 프로젝트의 Unity 빌드 세 개를 로컬 UDP로 연결해 선택 씬 로딩, 챕터 표시 동기화, 참가자 권한 제한, 잠긴 스테이지 제한, 로비 복귀와 재참가, `1-1` 씬 이동을 확인했다. 이 검증에서는 실제 선택 씬과 카탈로그를 가져오고 버튼은 검증 프로젝트에만 연결했다.

클리어 기록 연동은 별도 Windows 빌드 두 개를 로컬 UDP로 실행해 검증했다. 서로 다른 로컬 기록에서 호스트의 잠금 표시가 일치하고, 클리어가 각각의 파일에 남으며, 방을 다시 만든 뒤 `1-2`와 다음 챕터가 해금되는지 확인했다. 골과 함정 동작은 검증 코드가 공유 캐릭터의 판정 함수를 호출했다. 다음 챕터와 자물쇠 Image 연결은 검증용 씬에 추가했다.
