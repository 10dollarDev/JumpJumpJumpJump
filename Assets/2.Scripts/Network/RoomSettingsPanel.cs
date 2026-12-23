using JumpJumpJumpJump.Audio;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace JumpJumpJumpJump.Networking
{
    // All controls and the wooden sign are authored in 01_Room.
    public sealed class RoomSettingsPanel : MonoBehaviour
    {
        [SerializeField] private RoomMenuController menu;
        [SerializeField] private GameObject panel;
        [SerializeField] private Button entrySettings, lobbySettings, back, applyDisplay;
        [SerializeField] private Button previousMode, nextMode, previousResolution, nextResolution;
        [SerializeField] private TMP_Text displayMode, resolution;
        [SerializeField] private Slider[] volumeSliders;
        [SerializeField] private TMP_Text[] volumeValues;

        private static readonly FullScreenMode[] Modes =
            { FullScreenMode.Windowed, FullScreenMode.ExclusiveFullScreen, FullScreenMode.FullScreenWindow };
        private static readonly string[] ModeNames = { "Windowed", "Fullscreen", "Borderless" };
        private Vector2Int[] resolutions;
        private int modeIndex, resolutionIndex;
        private bool available;
        internal bool IsOpen { get; private set; }

        private void Awake()
        {
            Bind(entrySettings, Open);
            Bind(lobbySettings, Open);
            Bind(back, Close, true);
            Bind(applyDisplay, ApplyDisplay);
            Bind(previousMode, () => CycleMode(-1));
            Bind(nextMode, () => CycleMode(1));
            Bind(previousResolution, () => CycleResolution(-1));
            Bind(nextResolution, () => CycleResolution(1));
            for (int i = 0; i < volumeSliders.Length; i++)
            {
                int index = i;
                UISoundEmitter.Attach(volumeSliders[i]);
                volumeSliders[i].onValueChanged.AddListener(value =>
                {
                    LocalGameSettings.SetVolume((GameAudioBus)index, value);
                    ShowVolume(index, value);
                });
            }
        }

        private static void Bind(Button button, UnityEngine.Events.UnityAction callback, bool cancel = false)
        {
            UISoundEmitter.Attach(button, cancel);
            button.onClick.AddListener(callback);
        }

        internal void UpdateAvailability(bool busy)
        {
            available = !busy;
            entrySettings.interactable = available;
            lobbySettings.interactable = available;
            if (busy && IsOpen) Dismiss();
        }

        internal void SetPanelVisible(bool visible) => panel.SetActive(visible);

        private void Open()
        {
            if (!available || IsOpen) return;
            IsOpen = true;
            resolutions = LocalGameSettings.GetResolutions();
            modeIndex = Mathf.Max(0, System.Array.IndexOf(Modes, LocalGameSettings.DisplayMode));
            resolutionIndex = LocalGameSettings.FindClosestResolution(LocalGameSettings.PreferredResolution, resolutions);
            for (int i = 0; i < volumeSliders.Length; i++)
            {
                float value = LocalGameSettings.GetVolume((GameAudioBus)i);
                volumeSliders[i].SetValueWithoutNotify(value);
                ShowVolume(i, value);
            }
            RefreshDisplay();
            UISoundEmitter.PlayLocal(SoundIds.UiPopup);
            if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
            menu.Refresh();
        }

        private void Update()
        {
            if (!IsOpen || !Application.isFocused || Keyboard.current == null ||
                !Keyboard.current.escapeKey.wasPressedThisFrame) return;
            UISoundEmitter.PlayLocal(SoundIds.UiCancel);
            Close();
        }

        private void Dismiss()
        {
            IsOpen = false;
            PlayerPrefs.Save();
            if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
        }

        private void Close()
        {
            if (!IsOpen) return;
            Dismiss();
            menu.Refresh();
        }

        private void CycleMode(int direction)
        {
            modeIndex = (modeIndex + direction + Modes.Length) % Modes.Length;
            RefreshDisplay();
        }

        private void CycleResolution(int direction)
        {
            resolutionIndex = Mathf.Clamp(resolutionIndex + direction, 0, resolutions.Length - 1);
            RefreshDisplay();
        }

        private void RefreshDisplay()
        {
            displayMode.text = ModeNames[modeIndex];
            Vector2Int size = resolutions[resolutionIndex];
            resolution.text = $"{size.x} x {size.y}";
            previousResolution.interactable = resolutionIndex > 0;
            nextResolution.interactable = resolutionIndex < resolutions.Length - 1;
        }

        private void ApplyDisplay() => LocalGameSettings.SaveDisplay(Modes[modeIndex], resolutions[resolutionIndex]);
        private void ShowVolume(int index, float value) => volumeValues[index].text = $"{Mathf.RoundToInt(value * 100f)}%";
        private void OnDestroy() { if (IsOpen) PlayerPrefs.Save(); }
    }
}
