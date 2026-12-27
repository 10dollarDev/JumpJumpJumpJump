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

        public const string Launch = "Gimmick.Launch";
        public const string Rebound = "Gimmick.Rebound";
        public const string Departure = "Gimmick.Departure";
        public const string Order = "Gimmick.Order";
        public const string Collect = "Gimmick.Collect";
        public const string Clean = "Gimmick.Clean";
        public const string CleanPartial = "Gimmick.CleanPartial";
        public const string Slide = "Gimmick.Slide";
        public const string Stomp = "Gimmick.Stomp";
        public const string Button = "Gimmick.Button";
        public const string Gate = "Gimmick.Gate";
        public const string Spring = "Gimmick.Spring";
        public const string Jet = "Gimmick.Jet";
        public const string Laser = "Gimmick.Laser";
        public const string BossHit = "Gimmick.BossHit";
        public const string Enrage = "Gimmick.Enrage";
        public const string RoundPassed = "Gimmick.RoundPassed";
        public const string Npc = "Gimmick.Npc";
        public const string WolfApproach = "Gimmick.WolfApproach";
        public const string WolfFootsteps = "Gimmick.WolfFootsteps";
        public const string CartTravel = "Gimmick.CartTravel";
    }
}
