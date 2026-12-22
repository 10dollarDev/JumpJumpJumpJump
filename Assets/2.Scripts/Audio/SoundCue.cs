using System;
using UnityEngine;

namespace JumpJumpJumpJump.Audio
{
    [Serializable]
    public sealed class SoundCue
    {
        [SerializeField] private AudioClip clip;
        [SerializeField, Range(0.1f, 3f)] private float pitch = 1f;
        [SerializeField, Range(0f, 1f)] private float volume = 1f;

        public AudioClip Clip => clip;
        public float Pitch => Mathf.Clamp(pitch, 0.1f, 3f);
        public float Volume => Mathf.Clamp01(volume);
    }

    // IDs are stable asset keys. Additional effects can be registered without changing this class.
    public static class SoundIds
    {
        public const string PersonalRecovery = "System.PersonalRecovery";
        public const string TeamRecovery = "System.TeamRecovery";
        public const string StageStart = "System.StageStart";
        public const string StageRestart = "System.StageRestart";
        public const string StageFail = "System.StageFail";
        public const string StageClear = "System.StageClear";
        public const string Hit = "System.Hit";
        public const string Fall = "System.Fall";
        public const string Collision = "System.Collision";
        public const string Success = "System.Success";
        public const string Incorrect = "System.Incorrect";
        public const string Warning = "System.Warning";
        public const string UiSelect = "UI.Select";
        public const string UiClick = "UI.Click";
        public const string UiCancel = "UI.Cancel";
        public const string UiPopup = "UI.Popup";
        public const string UiError = "UI.Error";
    }
}
