using System;
using System.Threading.Tasks;
using JumpJumpJumpJump.Audio;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace JumpJumpJumpJump.Networking
{
    // 직접 만든 Canvas의 버튼·입력창·문구만 연결하는 UI 어댑터입니다.
    public sealed class RoomMenuController : MonoBehaviour
    {
        [SerializeField, Tooltip("현재 사용할 직접 연결 또는 Steam 방 연결 컴포넌트")]
        private RoomConnection connection;
        [SerializeField, Tooltip("이 스크립트가 붙은 오브젝트는 타이틀·방 패널 밖에 둡니다")]
        private GameObject titlePanel;
        [SerializeField] private GameObject roomPanel;
        [SerializeField] private RoomSettingsPanel settingsView;
        [SerializeField, Tooltip("타이틀에서 방 코드 또는 개발용 호스트 주소를 입력")]
        private TMP_InputField connectionInput;
        [SerializeField, Tooltip("방 화면에 방 코드 또는 접속 주소를 표시")]
        private TMP_Text connectionInfoText;
        [SerializeField, Tooltip("PlayerListPanel의 이름 Text 4개를 위에서부터 순서대로 연결")]
        private TMP_Text[] playerNameTexts = new TMP_Text[4];
        [SerializeField] private GameObject[] playerAvatars = new GameObject[4];
        [SerializeField] private Image[] playerBadges = new Image[4];
        [SerializeField] private Sprite[] playerShapes = new Sprite[4];
        [SerializeField] private TMP_Text connectionInfoHeading;
        [SerializeField] private TMP_Text connectionInfoHelp;
        [SerializeField] private TMP_Text statusText;
        [SerializeField] private Button createButton;
        [SerializeField] private Button joinButton;
        [SerializeField] private Button leaveButton;
        [SerializeField] private Button quitButton;
        [SerializeField] private Button copyButton;
        [SerializeField] private Button inviteFriendsButton;
        [SerializeField, Tooltip("호스트가 전원을 챕터·스테이지 선택 화면으로 이동시키는 버튼")]
        private Button startButton;
        [SerializeField] private Button unlockAllStagesButton;
        private Button colorOption;
        private TMP_Text colorOptionLabel;
        private RectTransform roomSettings;
        private TMP_Text unlockAllStagesLabel;
        private TMP_Text copyLabel;
        private TMP_FontAsset[] playerNameFonts;
        private TMP_FontAsset systemNameFont;
        private bool checkedSystemNameFont;

        private void Awake()
        {
            if (unlockAllStagesButton)
            {
                Transform card = unlockAllStagesButton.transform.parent;
                roomSettings = card.Find("SettingsButton") as RectTransform;
                colorOption = Instantiate(unlockAllStagesButton, card);
                colorOption.name = "Color Assignment";
                ((RectTransform)colorOption.transform).anchoredPosition = new Vector2(188, -292);
                colorOptionLabel = colorOption.GetComponentInChildren<TMP_Text>(true);
                colorOption.onClick = new Button.ButtonClickedEvent();
                colorOption.onClick.AddListener(() => (connection as NgoRoomConnection)?.ToggleColorAssignment());
                UISoundEmitter.Attach(colorOption);
            }
            if (playerNameTexts == null) return;
            playerNameFonts = new TMP_FontAsset[playerNameTexts.Length];
            for (int i = 0; i < playerNameTexts.Length; i++)
            {
                TMP_Text label = playerNameTexts[i];
                if (!label) continue;
                playerNameFonts[i] = label.font;
                // 닉네임의 태그나 줄바꿈 표기를 텍스트 그대로 표시합니다.
                label.richText = false;
                label.parseCtrlCharacters = false;
                label.textWrappingMode = TextWrappingModes.NoWrap;
                label.overflowMode = TextOverflowModes.Ellipsis;
            }
        }

        private void OnEnable()
        {
            // 게임에서 돌아온 로비는 씬에 저장된 복제본 대신 유지 중인 방에 연결합니다.
            var session = RoomReturnController.Instance;
            if (session && session.Connection) connection = session.Connection;

            // Inspector에는 버튼 참조만 지정하고 클릭 함수는 코드에서 연결합니다.
            BindButton(createButton, OnCreateRoomClicked);
            BindButton(joinButton, OnJoinRoomClicked);
            BindButton(leaveButton, OnLeaveRoomClicked);
            BindButton(quitButton, OnQuitClicked);
            BindButton(copyButton, OnCopyConnectionInfoClicked);
            BindButton(inviteFriendsButton, OnInviteFriendsClicked);
            BindButton(startButton, OnStartGameClicked);
            BindButton(unlockAllStagesButton, OnUnlockAllStagesClicked);
            UISoundEmitter.Attach(connectionInput, suppressHover: true);
            if (copyButton) copyLabel = copyButton.GetComponentInChildren<TMP_Text>(true);
            if (unlockAllStagesButton) unlockAllStagesLabel = unlockAllStagesButton.GetComponentInChildren<TMP_Text>(true);
            if (connection) connection.Changed += Refresh;
            Refresh();
        }

        private void OnDisable()
        {
            // 비활성화할 때 이 컨트롤러가 등록한 실행 중 이벤트만 해제합니다.
            if (createButton) createButton.onClick.RemoveListener(OnCreateRoomClicked);
            if (joinButton) joinButton.onClick.RemoveListener(OnJoinRoomClicked);
            if (leaveButton) leaveButton.onClick.RemoveListener(OnLeaveRoomClicked);
            if (quitButton) quitButton.onClick.RemoveListener(OnQuitClicked);
            if (copyButton) copyButton.onClick.RemoveListener(OnCopyConnectionInfoClicked);
            if (inviteFriendsButton) inviteFriendsButton.onClick.RemoveListener(OnInviteFriendsClicked);
            if (startButton) startButton.onClick.RemoveListener(OnStartGameClicked);
            if (unlockAllStagesButton) unlockAllStagesButton.onClick.RemoveListener(OnUnlockAllStagesClicked);
            if (connection) connection.Changed -= Refresh;
        }

        private void BindButton(Button button, UnityAction callback)
        {
            if (!button) return;
            UISoundEmitter.Attach(button, button == leaveButton || button == quitButton, suppressHover: button == copyButton);

            // 다시 활성화되어도 같은 실행 중 이벤트를 중복 등록하지 않습니다.
            button.onClick.RemoveListener(callback);
            for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
            {
                // 이전에 Inspector로 연결한 같은 함수가 켜져 있으면 그대로 사용합니다.
                if (button.onClick.GetPersistentTarget(i) == this
                    && button.onClick.GetPersistentMethodName(i) == callback.Method.Name
                    && button.onClick.GetPersistentListenerState(i) != UnityEventCallState.Off)
                    return;
            }
            button.onClick.AddListener(callback);
        }

        public async void OnCreateRoomClicked() => await ExecuteAsync(() => connection.CreateRoomAsync());

        public async void OnJoinRoomClicked()
        {
            // 타이틀에서 Join을 누른 시점의 입력값으로 참여합니다.
            string address = connectionInput ? connectionInput.text : string.Empty;
            await ExecuteAsync(() => connection.JoinRoomAsync(address));
        }
        public async void OnLeaveRoomClicked() => await ExecuteAsync(() => connection.LeaveRoomAsync());
        public async void OnStartGameClicked() => await ExecuteAsync(() => connection.OpenStageSelectionAsync());

        public void OnUnlockAllStagesClicked()
        {
            if (connection && connection.TryUnlockAllStages()) ShowMessage("All stages unlocked for this room.");
        }

        public void OnQuitClicked()
        {
            // 에디터에서는 플레이를 멈추고 실행 파일에서는 게임을 종료합니다.
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        public void OnCopyConnectionInfoClicked()
        {
            if (!connection || !connection.IsInRoom) return;
            bool useCode = connection.UsesRoomCode;
            if (!connection.CanCopyConnectionInfo)
            {
                ShowMessage(useCode ? "No room code is available to copy." : "No connection address is available to copy.", true);
                return;
            }
            GUIUtility.systemCopyBuffer = connection.ConnectionInfo;
            ShowMessage(useCode ? "Room code copied." : "Connection address copied.");
        }

        public void OnInviteFriendsClicked()
        {
            if (!connection) return;
            if (connection.TryOpenInviteDialog(out string error)) UISoundEmitter.PlayLocal(SoundIds.UiPopup);
            else ShowMessage(error, true);
        }

        private void ShowMessage(string message, bool error = false)
        {
            if (statusText) statusText.text = message;
            if (error) UISoundEmitter.PlayLocal(SoundIds.UiError);
        }

        private async Task ExecuteAsync(Func<Task> action)
        {
            if (!connection) { Refresh(); return; }
            try { await action(); }
            catch (Exception exception)
            {
                // UI 이벤트에서 처리되지 않은 예외가 밖으로 전파되지 않게 합니다.
                if (this) ShowMessage("Unable to process the room request.", true);
                _ = exception;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                Debug.LogException(exception);
#endif
            }
        }

        internal void Refresh()
        {
            bool inRoom = connection && (connection.IsInRoom || connection.State == RoomState.Leaving);
            bool busy = connection && connection.IsBusy;
            bool useCode = connection && connection.UsesRoomCode;
            // 실제 입장 완료 후 방 화면을 열고, 나가기 완료 후 타이틀로 돌아갑니다.
            if (settingsView) settingsView.UpdateAvailability(busy);
            bool showingSettings = settingsView && settingsView.IsOpen;
            if (titlePanel) titlePanel.SetActive(!inRoom && !showingSettings);
            if (roomPanel) roomPanel.SetActive(inRoom && !showingSettings);
            if (settingsView) settingsView.SetPanelVisible(showingSettings);
            bool canEnter = connection && !busy && !inRoom && connection.IsNetworkStopped;
            if (createButton) createButton.interactable = canEnter;
            if (joinButton) joinButton.interactable = canEnter;
            if (quitButton) quitButton.interactable = !busy;
            if (connectionInput)
            {
                connectionInput.interactable = canEnter;
                if (connection && connectionInput.placeholder is TMP_Text placeholder)
                    placeholder.text = connection.JoinInputHint;
            }
            if (leaveButton) leaveButton.interactable = connection && !connection.IsBusy && connection.IsInRoom;
            if (copyButton) copyButton.interactable = connection && connection.CanCopyConnectionInfo;
            if (copyLabel) copyLabel.text = useCode ? "Copy Code" : "Copy";
            if (inviteFriendsButton)
            {
                inviteFriendsButton.gameObject.SetActive(useCode &&
                    (connection.State == RoomState.Hosting || connection.State == RoomState.Joined));
                inviteFriendsButton.interactable = connection && connection.CanInviteFriends;
            }
            if (startButton)
            {
                // 참가자에게는 시작 버튼을 숨기고, 실제 시작 권한도 연결 제공자가 검사합니다.
                startButton.gameObject.SetActive(connection && connection.State == RoomState.Hosting);
                startButton.interactable = connection && connection.CanOpenStageSelection;
            }
            if (unlockAllStagesButton)
            {
                unlockAllStagesButton.gameObject.SetActive(connection && connection.State == RoomState.Hosting && connection.IsLocalHost);
                unlockAllStagesButton.interactable = connection && connection.CanUnlockAllStages;
                if (unlockAllStagesLabel) unlockAllStagesLabel.text = connection && connection.AllStagesUnlockedForRoom
                    ? "All Stages Unlocked" : "Unlock All Stages";
            }
            if (connection) connection.ColorIcons = playerShapes;
            if (colorOption)
            {
                bool show = connection && connection.IsInRoom;
                colorOption.gameObject.SetActive(show);
                colorOption.interactable = show && connection.IsLocalHost && connection.State == RoomState.Hosting;
                colorOptionLabel.text = show && connection.AssignColorsByInput ? "Color Pick  ON" : "Color Pick  OFF";
                if (roomSettings) roomSettings.anchoredPosition = new Vector2(show ? -188 : 0, -292);
            }
            if (connectionInfoHeading) connectionInfoHeading.text = useCode ? "Room Code" : "Host address";
            if (connectionInfoHelp) connectionInfoHelp.text = useCode ? "Share this code with a teammate."
                : "Share the host address\nto invite a teammate.";
            if (connectionInfoText) connectionInfoText.text = !connection ? string.Empty
                : connection.CanCopyConnectionInfo ? connection.ConnectionInfo : useCode ? "Code unavailable" : "Address unavailable";
            if (playerNameTexts != null)
            {
                // 한 Text에 한 사람만 표시하고 비어 있는 자리는 이전 이름을 지웁니다.
                for (int i = 0; i < playerNameTexts.Length; i++)
                {
                    bool occupied = connection && i < connection.Players.Count;
                    if (i < playerAvatars.Length && playerAvatars[i]) playerAvatars[i].SetActive(occupied);
                    if (i < playerBadges.Length && playerBadges[i])
                    {
                        playerBadges[i].sprite = i < playerShapes.Length ? playerShapes[i] : null;
                        playerBadges[i].enabled = occupied && !connection.AssignColorsByInput && playerBadges[i].sprite;
                    }
                    if (!playerNameTexts[i]) continue;
                    if (!occupied)
                    {
                        playerNameTexts[i].text = string.Empty;
                        continue;
                    }
                    RoomPlayer player = connection.Players[i];
                    string name = player.DisplayName ?? (useCode ? $"Player {i + 1}" : player.IsHost ? "Host" : $"Client {i}");
                    TMP_Text label = playerNameTexts[i];
                    label.font = GetPlayerNameFont(playerNameFonts[i], name);
                    label.text = name + (player.IsLocal ? " (me)" : string.Empty);
                }
            }
            if (statusText) statusText.text = connection ? connection.Status : "Assign a room connection component.";
        }

        private TMP_FontAsset GetPlayerNameFont(TMP_FontAsset original, string name)
        {
            if (!original || original.HasCharacters(name)) return original;
            if (!checkedSystemNameFont)
            {
                // 기본 폰트에 한글이 없으면 운영체제에서 사용 가능한 한글 폰트를 찾습니다.
                checkedSystemNameFont = true;
                string[] installed = Font.GetOSInstalledFontNames();
                foreach (string family in new[] { "Malgun Gothic", "맑은 고딕", "Noto Sans CJK KR", "Apple SD Gothic Neo" })
                {
                    if (Array.IndexOf(installed, family) < 0) continue;
                    systemNameFont = TMP_FontAsset.CreateFontAsset(family, "Regular", 52);
                    if (systemNameFont) break;
                }
            }
            return systemNameFont ? systemNameFont : original;
        }

        private void OnDestroy()
        {
            if (systemNameFont) Destroy(systemNameFont);
        }
    }
}
