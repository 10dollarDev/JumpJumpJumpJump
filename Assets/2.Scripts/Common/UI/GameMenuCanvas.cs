using JumpJumpJumpJump.Audio;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace JumpJumpJumpJump.Networking
{
    // 프리팹에 배치한 Canvas 요소를 연결하고 방 상태에 따라 표시를 바꿉니다.
    public sealed class GameMenuCanvas : MonoBehaviour
    {
        [SerializeField] private Button openSettings, resume, pauseSettings, retry, stageSelect, closeSettings;
        [SerializeField] private Button previousMode, nextMode, previousResolution, nextResolution, applyDisplay;
        [SerializeField] private GameObject dimmer, pauseActions, pausedBanner, hostPauseActions, settingsPanel, restartHint;
        [SerializeField] private TMP_Text waitingMessage, displayMode, resolution;
        [SerializeField] private Slider[] volumeSliders;
        [SerializeField] private TMP_Text[] volumeValues;

        private static readonly FullScreenMode[] Modes =
            { FullScreenMode.Windowed, FullScreenMode.ExclusiveFullScreen, FullScreenMode.FullScreenWindow };
        private static readonly string[] ModeNames = { "창모드", "전체화면", "테두리 없는 창모드" };

        private RoomReturnController session;
        private string titleScene;
        private bool settingsOpen;
        private bool wasModal;
        private bool wasLocalPauseOwner;
        private Vector2Int[] resolutions;
        private int modeIndex, resolutionIndex;
        private TMP_FontAsset systemFont, waitingFont;
        private Button reassign;
        private ColorAssignmentPanel colorPanel;
        private SharedCharacterNetworkController character;

        private RoomConnection Room => session ? session.Connection : null;

        internal void Initialize(RoomReturnController owner, string title)
        {
            session = owner;
            titleScene = title;
            session.Changed += Refresh;
            SceneManager.activeSceneChanged += OnSceneChanged;
            BindSettingsControls();
            reassign = Instantiate(stageSelect, hostPauseActions.transform);
            reassign.name = "Reassign Colors";
            ((RectTransform)reassign.transform).anchoredPosition += Vector2.down * 94;
            var label = reassign.GetComponentInChildren<TMP_Text>(true);
            if (systemFont) label.font = systemFont;
            label.text = systemFont ? "색 재분배" : "Reassign Colors";
            reassign.onClick = new Button.ButtonClickedEvent();
            reassign.onClick.AddListener(() => { if (character) character.ReassignColors(); });
            OnSceneChanged(default, SceneManager.GetActiveScene());
        }

        private void BindSettingsControls()
        {
            waitingFont = waitingMessage.font;
            UISoundEmitter.Attach(openSettings);
            UISoundEmitter.Attach(resume, true);
            UISoundEmitter.Attach(pauseSettings);
            UISoundEmitter.Attach(retry);
            UISoundEmitter.Attach(stageSelect);
            UISoundEmitter.Attach(closeSettings, true);
            UISoundEmitter.Attach(previousMode);
            UISoundEmitter.Attach(nextMode);
            UISoundEmitter.Attach(previousResolution);
            UISoundEmitter.Attach(nextResolution);
            UISoundEmitter.Attach(applyDisplay);
            openSettings.onClick.AddListener(OpenSettings);
            resume.onClick.AddListener(Resume);
            pauseSettings.onClick.AddListener(OpenSettings);
            retry.onClick.AddListener(RetryFromPause);
            stageSelect.onClick.AddListener(SelectStageFromPause);
            closeSettings.onClick.AddListener(CloseSettings);
            previousMode.onClick.AddListener(() => CycleMode(-1));
            nextMode.onClick.AddListener(() => CycleMode(1));
            previousResolution.onClick.AddListener(() => CycleResolution(-1));
            nextResolution.onClick.AddListener(() => CycleResolution(1));
            applyDisplay.onClick.AddListener(ApplyDisplay);
            for (int i = 0; i < volumeSliders.Length; i++)
            {
                UISoundEmitter.Attach(volumeSliders[i]);
                int index = i;
                volumeSliders[i].onValueChanged.AddListener(value => ChangeVolume(index, value));
            }

            // 프로젝트 폰트에서 빠진 한글 글자는 설치된 시스템 글꼴로 표시합니다.
            string[] installedFonts = Font.GetOSInstalledFontNames();
            foreach (string family in new[] { "Malgun Gothic", "맑은 고딕", "Noto Sans CJK KR", "Apple SD Gothic Neo" })
            {
                if (System.Array.IndexOf(installedFonts, family) < 0) continue;
                systemFont = TMP_FontAsset.CreateFontAsset(family, "Regular", 52);
                if (systemFont) break;
            }
            if (!systemFont) return;
            foreach (TMP_Text label in GetComponentsInChildren<TMP_Text>(true))
            {
                // Keep the authored English pause typography; allow Korean names and settings to use the OS font.
                if (label.transform.IsChildOf(pauseActions.transform) || label.transform.IsChildOf(pausedBanner.transform)
                    || label.transform.IsChildOf(hostPauseActions.transform) || label == waitingMessage) continue;
                label.font = systemFont;
            }
        }

        private void OnSceneChanged(Scene previous, Scene current)
        {
            character = null;
            // D's floor counters occupy the top left. Keep the host shortcut above the crane rail.
            bool chapterD = current.name.StartsWith("CD_", System.StringComparison.Ordinal);
            var hint = (RectTransform)restartHint.transform;
            hint.anchorMin = hint.anchorMax = hint.pivot = new Vector2(chapterD ? 1 : 0, 1);
            hint.anchoredPosition = chapterD ? new Vector2(-32, -10) : new Vector2(32, -27);
            colorPanel?.Hide();
            CloseSettings();
            Refresh();
        }

        private void LateUpdate()
        {
            var room = Room;
            if (room && room.IsGameReady && !character)
                character = FindFirstObjectByType<SharedCharacterNetworkController>();
            if (!character || !character.IsSpawned || !room || !room.IsGameReady || room.IsMenuPaused)
            {
                colorPanel?.Hide();
                return;
            }

            bool assigning = character.Phase == SharedGamePhase.AssigningColors;
            bool showKeys = character.Phase == SharedGamePhase.Playing && character.Colors.Complete;
            if (!assigning && !showKeys)
            {
                colorPanel?.Hide();
                return;
            }

            colorPanel ??= new ColorAssignmentPanel(transform, systemFont ? systemFont : waitingFont);
            if (assigning) colorPanel.Show(room, character);
            else colorPanel.ShowKeys(room, character);
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (!session || !Application.isFocused || keyboard == null) return;
            RoomConnection room = Room;
            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                if (settingsOpen)
                {
                    UISoundEmitter.PlayLocal(SoundIds.UiCancel);
                    CloseSettings();
                }
                else if (room && room.IsLocalPauseOwner)
                {
                    UISoundEmitter.PlayLocal(SoundIds.UiCancel);
                    Resume();
                }
                else if (room && room.IsGameReady && !room.IsMenuPaused) room.RequestMenuPause(true);
                return;
            }
            if (keyboard.rKey.wasPressedThisFrame && room && room.IsLocalHost
                && room.IsGameReady && !room.IsMenuPaused && !settingsOpen)
                RestartActiveStage();
        }

        private static void RestartActiveStage() => FindRetryAction(false)?.Invoke();

        private static System.Action FindRetryAction(bool fromPause)
        {
            // 입력 시점에 현재 씬에서 찾아 로딩 이후 준비된 캐릭터까지 처리합니다.
            Scene stage = SceneManager.GetActiveScene();
            if (!stage.isLoaded) return null;
            foreach (GameObject root in stage.GetRootGameObjects())
            {
                var menu = root.GetComponentInChildren<GameSessionMenuController>();
                var shared = menu ? menu.RestartTarget : null;
                if (!shared || shared.gameObject.scene != stage)
                    shared = root.GetComponentInChildren<SharedCharacterNetworkController>();
                if (shared && (fromPause ? shared.CanRetryStageFromPause : shared.CanRetryStage))
                    return shared.RequestRetry;
            }
            return null;
        }

        private void RetryFromPause()
        {
            RoomConnection room = Room;
            if (!room || !room.CanUseHostPauseActions) return;
            System.Action restart = FindRetryAction(true);
            if (restart != null && room.TryReleasePauseForHostAction()) restart();
        }

        private void SelectStageFromPause()
        {
            RoomConnection room = Room;
            if (!room || !room.CanReturnToStageSelectionFromPause) return;
            if (room.TryReleasePauseForHostAction() && room.CanReturnToStageSelection)
                _ = room.OpenStageSelectionAsync();
        }

        private void Refresh()
        {
            if (!session) return;
            RoomConnection room = Room;
            bool title = SceneManager.GetActiveScene().name == titleScene;
            bool paused = room && room.IsMenuPaused;
            bool ownsPause = paused && room.IsLocalPauseOwner;
            if (ownsPause && !wasLocalPauseOwner) UISoundEmitter.PlayLocal(SoundIds.UiPopup);
            wasLocalPauseOwner = ownsPause;
            if (settingsOpen && !title && !ownsPause)
            {
                settingsOpen = false;
                PlayerPrefs.Save();
            }

            bool modal = paused || settingsOpen;
            if (modal != wasModal && EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
            wasModal = modal;
            // Title settings now live on the wooden sign in 01_Room.
            openSettings.gameObject.SetActive(false);
            restartHint.SetActive(room && room.IsGameReady && room.IsLocalHost && !paused);
            dimmer.SetActive(modal);
            bool showPause = paused && !settingsOpen;
            bool showHostActions = showPause && room.IsLocalHost;
            pausedBanner.SetActive(showPause);
            pauseActions.SetActive(showPause && ownsPause);
            hostPauseActions.SetActive(showHostActions);
            reassign.gameObject.SetActive(showHostActions && character && character.ColorAssignmentEnabled);
            reassign.interactable = showHostActions && room.CanUseHostPauseActions && character
                && character.Phase is SharedGamePhase.Playing or SharedGamePhase.WaitingForStageSetup or SharedGamePhase.AssigningColors;
            retry.interactable = showHostActions && room.CanUseHostPauseActions && FindRetryAction(true) != null;
            stageSelect.interactable = showHostActions && room.CanReturnToStageSelectionFromPause;
            settingsPanel.SetActive(settingsOpen);
            waitingMessage.gameObject.SetActive(showPause && !ownsPause);
            if (paused && !ownsPause)
            {
                string name = "player";
                bool ownerIsHost = false;
                for (int i = 0; i < room.Players.Count; i++)
                    if (room.Players[i].ClientId == room.MenuPauseOwner)
                    {
                        name = room.Players[i].DisplayName ?? $"Player {i + 1}";
                        ownerIsHost = room.Players[i].IsHost;
                        break;
                    }
                TMP_FontAsset statusFont = !ownerIsHost && systemFont ? systemFont : waitingFont;
                if (statusFont && waitingMessage.font != statusFont) waitingMessage.font = statusFont;
                waitingMessage.text = ownerIsHost ? "Waiting for host" : $"Waiting for {name}";
            }
        }

        private void OpenSettings()
        {
            if (!(SceneManager.GetActiveScene().name == titleScene || (Room && Room.IsLocalPauseOwner))) return;
            if (!settingsOpen) UISoundEmitter.PlayLocal(SoundIds.UiPopup);
            settingsOpen = true;
            resolutions = LocalGameSettings.GetResolutions();
            modeIndex = System.Array.IndexOf(Modes, LocalGameSettings.DisplayMode);
            resolutionIndex = LocalGameSettings.FindClosestResolution(LocalGameSettings.PreferredResolution, resolutions);
            for (int i = 0; i < volumeSliders.Length; i++)
            {
                float value = LocalGameSettings.GetVolume((GameAudioBus)i);
                volumeSliders[i].SetValueWithoutNotify(value);
                ShowVolume(i, value);
            }
            RefreshDisplayValues();
            Refresh();
        }

        private void CloseSettings()
        {
            if (!settingsOpen) return;
            settingsOpen = false;
            PlayerPrefs.Save();
            Refresh();
        }

        private void CycleMode(int direction)
        {
            modeIndex = (modeIndex + direction + Modes.Length) % Modes.Length;
            RefreshDisplayValues();
        }

        private void CycleResolution(int direction)
        {
            resolutionIndex = Mathf.Clamp(resolutionIndex + direction, 0, resolutions.Length - 1);
            RefreshDisplayValues();
        }

        private void RefreshDisplayValues()
        {
            displayMode.text = ModeNames[modeIndex];
            Vector2Int size = resolutions[resolutionIndex];
            resolution.text = $"{size.x} × {size.y}";
            previousResolution.interactable = resolutionIndex > 0;
            nextResolution.interactable = resolutionIndex < resolutions.Length - 1;
        }

        private void ApplyDisplay() => LocalGameSettings.SaveDisplay(Modes[modeIndex], resolutions[resolutionIndex]);

        private void ChangeVolume(int index, float value)
        {
            LocalGameSettings.SetVolume((GameAudioBus)index, value);
            ShowVolume(index, value);
        }

        private void ShowVolume(int index, float value) => volumeValues[index].text = $"{Mathf.RoundToInt(value * 100f)}%";

        private void Resume()
        {
            if (Room && Room.IsLocalPauseOwner) Room.RequestMenuPause(false);
        }

        private void OnDestroy()
        {
            if (session) session.Changed -= Refresh;
            SceneManager.activeSceneChanged -= OnSceneChanged;
            if (settingsOpen) PlayerPrefs.Save();
            if (systemFont) Destroy(systemFont);
        }
    }
}
