using System;
using UnityEngine;

namespace JumpJumpJumpJump.Audio
{
    public enum JumpSoundPolicy { Default, Disabled, Override }
    public enum JumpSoundSlot { Any = -1, Red = 0, Blue = 1, Yellow = 2, Green = 3 }

    [CreateAssetMenu(menuName = "JumpJumpJumpJump/Audio/Stage Audio Profile")]
    public sealed class StageAudioProfile : ScriptableObject
    {
        [Serializable]
        public sealed class Rule
        {
            [SerializeField] private JumpSoundSlot slot = JumpSoundSlot.Any;
            [SerializeField, Tooltip("Empty matches any role. Pass the current authoritative role when reporting the action.")]
            private string role;
            [SerializeField] private JumpSoundPolicy policy;
            [SerializeField] private SoundCue replacement = new();

            internal int MatchPriority(int playerSlot, string currentRole)
            {
                bool specificSlot = slot != JumpSoundSlot.Any;
                bool specificRole = !string.IsNullOrEmpty(role);
                if (specificSlot && (int)slot != playerSlot) return -1;
                if (specificRole && !string.Equals(role, currentRole, StringComparison.Ordinal)) return -1;
                return (specificRole ? 2 : 0) + (specificSlot ? 1 : 0);
            }

            internal JumpSoundPolicy Policy => policy;
            internal SoundCue Replacement => replacement;
        }

        [SerializeField] private JumpSoundPolicy defaultPolicy;
        [SerializeField] private SoundCue defaultReplacement = new();
        [SerializeField, Tooltip("Replacement sounds are temporary and can play only in Editor and Development builds.")]
        private bool testOnly;
        [SerializeField, Tooltip("Role + slot takes priority over role, slot, then stage. First rule wins on a tie.")]
        private Rule[] rules = Array.Empty<Rule>();

        internal bool CanPlayReplacement => !testOnly || Application.isEditor || Debug.isDebugBuild;

        public JumpSoundPolicy Resolve(int slot, string role, out SoundCue replacement)
        {
            int priority = -1;
            JumpSoundPolicy policy = defaultPolicy;
            replacement = defaultReplacement;
            foreach (Rule rule in rules)
            {
                if (rule == null) continue;
                int match = rule.MatchPriority(slot, role);
                if (match <= priority) continue;
                priority = match;
                policy = rule.Policy;
                replacement = rule.Replacement;
            }
            return policy;
        }
    }
}
