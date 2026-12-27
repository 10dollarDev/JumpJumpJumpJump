using System;
using System.Collections.Generic;
using UnityEngine;

namespace JumpJumpJumpJump.Networking
{
    public enum GameAudioBus { Master = 0, Bgm = 1, Sfx = 2, Jump = 3, UI = 4 }

    internal static class LocalGameSettings
    {
        private const string DisplayModeKey = "Settings.DisplayMode";
        private const string WidthKey = "Settings.Width";
        private const string HeightKey = "Settings.Height";
        private static readonly string[] VolumeKeys =
            { "Settings.Master", "Settings.Bgm", "Settings.Sfx", "Settings.Jump", "Settings.UI" };

        internal static event Action AudioChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSubscriptions() => AudioChanged = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Load()
        {
            AudioListener.volume = GetVolume(GameAudioBus.Master);
            if (PlayerPrefs.HasKey(WidthKey) && PlayerPrefs.HasKey(HeightKey))
                ApplyDisplay(DisplayMode, PreferredResolution);
        }

        internal static FullScreenMode DisplayMode
        {
            get
            {
                var saved = (FullScreenMode)PlayerPrefs.GetInt(DisplayModeKey, (int)Screen.fullScreenMode);
                if (saved == FullScreenMode.Windowed || saved == FullScreenMode.ExclusiveFullScreen) return saved;
                return FullScreenMode.FullScreenWindow;
            }
        }

        internal static Vector2Int PreferredResolution => new(PlayerPrefs.GetInt(WidthKey, Screen.width),
            PlayerPrefs.GetInt(HeightKey, Screen.height));

        // 화면 설정에는 기기가 보고한 16:9 해상도만 남깁니다.
        internal static Vector2Int[] GetResolutions()
        {
            var resolutions = new SortedSet<int>();
            foreach (Resolution resolution in Screen.resolutions)
                if (IsWideResolution(resolution.width, resolution.height)) resolutions.Add(resolution.width);

            if (IsWideResolution(Screen.width, Screen.height)) resolutions.Add(Screen.width);
            if (resolutions.Count == 0) { resolutions.Add(960); resolutions.Add(1280); }

            var result = new Vector2Int[resolutions.Count];
            int index = 0;
            foreach (int width in resolutions) result[index++] = new Vector2Int(width, width * 9 / 16);
            return result;
        }

        internal static int FindClosestResolution(Vector2Int requested, Vector2Int[] resolutions)
        {
            int best = 0;
            for (int i = 1; i < resolutions.Length; i++)
                if (Mathf.Abs(resolutions[i].x - requested.x) < Mathf.Abs(resolutions[best].x - requested.x)) best = i;
            return best;
        }

        private static bool IsWideResolution(int width, int height) => width > 0 && height > 0 && 9L * width == 16L * height;

        private static void ApplyDisplay(FullScreenMode mode, Vector2Int requested)
        {
            Vector2Int[] options = GetResolutions();
            Vector2Int resolution = options[FindClosestResolution(requested, options)];
            Screen.SetResolution(resolution.x, resolution.y, mode);
        }

        internal static void SaveDisplay(FullScreenMode mode, Vector2Int resolution)
        {
            PlayerPrefs.SetInt(DisplayModeKey, (int)mode);
            PlayerPrefs.SetInt(WidthKey, resolution.x);
            PlayerPrefs.SetInt(HeightKey, resolution.y);
            ApplyDisplay(mode, resolution);
            PlayerPrefs.Save();
        }

        internal static float GetVolume(GameAudioBus bus) => Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKeys[(int)bus], 1f));

        internal static void SetVolume(GameAudioBus bus, float value)
        {
            PlayerPrefs.SetFloat(VolumeKeys[(int)bus], Mathf.Clamp01(value));
            if (bus == GameAudioBus.Master) AudioListener.volume = GetVolume(bus);
            AudioChanged?.Invoke();
        }
    }
}
