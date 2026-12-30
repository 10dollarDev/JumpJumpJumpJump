using System;
using System.Collections.Generic;
using System.IO;
using JumpJumpJumpJump.Networking;
using UnityEngine;

namespace JumpJumpJumpJump.Audio
{
    [CreateAssetMenu(menuName = "JumpJumpJumpJump/Audio/Game Audio Catalog")]
    public sealed class GameAudioCatalog : ScriptableObject
    {
        // Local Spacewar builds use the test catalog even without Development Build.
        private static readonly Lazy<bool> LocalTestBuild = new(IsLocalTestBuild);
        internal static bool AllowTestAudio => Application.isEditor || Debug.isDebugBuild || LocalTestBuild.Value;

        private static bool IsLocalTestBuild()
        {
#if UNITY_STANDALONE_WIN
            try
            {
                string path = Path.Combine(Application.dataPath, "..", "steam_appid.txt");
                return File.Exists(path) && File.ReadAllText(path).Trim() == "480";
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                Debug.LogWarning($"Could not read the local audio test App ID: {error.Message}");
            }
#endif
            return false;
        }

        [Serializable]
        private sealed class Entry
        {
            public string id;
            public SoundCue cue = new();
            [Tooltip("Temporary sound for Editor and Development builds only.")]
            public bool testOnly;
        }

        [SerializeField, Tooltip("Used when no room-specific StageCatalog is available.")]
        private StageCatalog stageCatalog;
        [SerializeField] private string defaultJumpSetId;
        [SerializeField, Tooltip("Optional temporary default for Editor and Development builds.")]
        private string testJumpSetId;
        [SerializeField, Tooltip("Scenes in which temporary test-only audio may play.")]
        private string[] testSceneNames = Array.Empty<string>();
        [SerializeField] private JumpSoundSet[] jumpSets = Array.Empty<JumpSoundSet>();
        [SerializeField] private Entry[] effects = Array.Empty<Entry>();

        public StageCatalog DefaultStageCatalog => stageCatalog;
        public IReadOnlyList<JumpSoundSet> JumpSets => jumpSets;
        public string DefaultJumpSetId
        {
            get
            {
                if (AllowTestAudio && FindJumpSet(testJumpSetId))
                    return testJumpSetId;
                return defaultJumpSetId ?? string.Empty;
            }
        }

        public JumpSoundSet FindJumpSet(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (JumpSoundSet set in jumpSets)
                if (set && set.IsAvailable && string.Equals(set.Id, id, StringComparison.Ordinal)) return set;
            return null;
        }

        internal string GetSetIdForScene(string selectedId, string sceneName)
        {
            JumpSoundSet selected = FindJumpSet(selectedId);
            if (selected && (!selected.IsTestOnly || Array.IndexOf(testSceneNames, sceneName) >= 0))
                return selected.Id;
            JumpSoundSet fallback = FindJumpSet(defaultJumpSetId);
            return fallback && !fallback.IsTestOnly ? fallback.Id : string.Empty;
        }

        public SoundCue FindEffect(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (Entry entry in effects)
                if (entry != null && (!entry.testOnly || AllowTestAudio)
                    && string.Equals(entry.id, id, StringComparison.Ordinal)) return entry.cue;
            return null;
        }
    }
}
