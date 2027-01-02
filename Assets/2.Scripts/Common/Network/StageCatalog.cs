using System;
using System.Collections.Generic;
using JumpJumpJumpJump.Audio;
using UnityEngine;

namespace JumpJumpJumpJump.Networking
{
    // 스테이지 ID와 실제 씬의 연결을 한 곳에서 관리합니다.
    [CreateAssetMenu(menuName = "JumpJumpJumpJump/Stage Catalog")]
    public sealed class StageCatalog : ScriptableObject
    {
        public enum BgmMode { Inherit, Override, Silent }

        [Serializable]
        public sealed class Stage
        {
            [SerializeField, Tooltip("씬 이름이 바뀌어도 유지할 스테이지 식별자")]
            private string id;
            [SerializeField, Tooltip("Build Profiles의 Scene List에 등록한 씬 이름")]
            private string sceneName;
            [SerializeField] private string displayName;
            [SerializeField] private Sprite thumbnail;
            [SerializeField] private bool requiresFourPlayers;
            public bool SupportsParty(int count)
            {
                if (!requiresFourPlayers || count == 4) return true;
#if UNITY_EDITOR || DEVELOPMENT_BUILD || JJJJ_DIRECT_TEST
                // Multiplayer Play Mode can run a smaller party on one machine.
                return count == 2 || count == 3;
#else
                return false;
#endif
            }
            [SerializeField] private BgmMode bgmMode;
            [SerializeField] private AudioClip bgm;
            [SerializeField] private StageAudioProfile audioProfile;

            public string Id => id;
            public string SceneName => sceneName;
            public string DisplayName => displayName;
            public Sprite Thumbnail => thumbnail;
            public StageAudioProfile AudioProfile => audioProfile;

            internal AudioClip ResolveBgm(AudioClip chapterBgm) => bgmMode switch
            {
                BgmMode.Silent => null,
                BgmMode.Override when bgm => bgm,
                _ => chapterBgm
            };
        }

        [Serializable]
        public sealed class Chapter
        {
            [SerializeField] private string chapterName;
            [SerializeField] private AudioClip defaultBgm;
            [SerializeField] private Stage[] stages = Array.Empty<Stage>();

            public string Name => chapterName;
            public AudioClip DefaultBgm => defaultBgm;
            public IReadOnlyList<Stage> Stages => stages;
        }

        [SerializeField, Tooltip("새 프로필에서 처음 선택할 수 있는 스테이지의 ID")]
        private string firstStageId = "C01_S01";
        [SerializeField] private Chapter[] chapters = Array.Empty<Chapter>();
        [SerializeField] private AudioClip menuBgm;
        [SerializeField] private AudioClip lobbyBgm;
        [SerializeField] private AudioClip stageSelectionBgm;
        [SerializeField, Range(0f, 1f)] private float bgmBaseVolume = 1f;
        [SerializeField, Tooltip("Temporary BGM clips available only in Editor and Development builds.")]
        private AudioClip[] testOnlyBgms = Array.Empty<AudioClip>();

        public string FirstStageId => firstStageId;
        public IReadOnlyList<Chapter> Chapters => chapters;
        public float BgmBaseVolume => Mathf.Clamp01(bgmBaseVolume);

        public AudioClip ResolveBgm(string sceneName, bool inRoom)
        {
            AudioClip clip;
            if (TryFindScene(sceneName, out Chapter chapter, out Stage stage))
                clip = stage.ResolveBgm(chapter.DefaultBgm);
            else if (sceneName == "02_StageSelect" && stageSelectionBgm) clip = stageSelectionBgm;
            else clip = inRoom && lobbyBgm ? lobbyBgm : menuBgm;

            if (clip && !GameAudioCatalog.AllowTestAudio && Array.IndexOf(testOnlyBgms, clip) >= 0)
                return null;
            return clip;
        }

        public StageAudioProfile GetAudioProfile(string sceneName)
            => TryFindScene(sceneName, out _, out Stage stage) ? stage.AudioProfile : null;

        private bool TryFindScene(string sceneName, out Chapter chapter, out Stage stage)
        {
            foreach (Chapter candidate in chapters)
            {
                if (candidate == null) continue;
                foreach (Stage item in candidate.Stages)
                {
                    if (item == null || item.SceneName != sceneName) continue;
                    chapter = candidate;
                    stage = item;
                    return true;
                }
            }
            chapter = null;
            stage = null;
            return false;
        }

        // UI가 넘긴 식별자로 카탈로그에 등록된 씬을 찾습니다.
        public bool TryGetStage(string stageId, out Stage stage)
        {
            if (!string.IsNullOrWhiteSpace(stageId))
            {
                foreach (var candidate in GetOrderedStages())
                {
                    if (candidate.Id != stageId) continue;
                    stage = candidate;
                    return true;
                }
            }

            stage = null;
            return false;
        }

        // 시작 스테이지부터 이어서 깬 범위와 그다음 한 스테이지를 엽니다.
        internal int GetUnlockedStageCount(StageProgressStore progress, bool unlockAll = false)
        {
            int count = 0;
            foreach (var stage in GetStagesFromFirst())
            {
                count++;
                if (!unlockAll && (progress == null || !progress.HasCleared(stage.Id))) break;
            }
            return count;
        }

        // 한 방의 해금 범위를 같은 카탈로그 순서로 해석합니다.
        internal bool IsStageUnlocked(string stageId, int unlockedCount)
        {
            foreach (var stage in GetStagesFromFirst())
            {
                if (unlockedCount-- <= 0) break;
                if (stage.Id == stageId) return true;
            }
            return false;
        }

        // 자동 진행은 지금 스테이지와 같은 챕터 안에서만 다음 항목을 찾습니다.
        internal bool TryGetNextStageInChapter(string stageId, out Stage nextStage)
        {
            if (!string.IsNullOrWhiteSpace(stageId))
            {
                foreach (var chapter in chapters)
                {
                    if (chapter == null) continue;
                    bool found = false;
                    foreach (var stage in chapter.Stages)
                    {
                        if (stage == null || string.IsNullOrWhiteSpace(stage.Id)) continue;
                        if (found)
                        {
                            nextStage = stage;
                            return true;
                        }
                        found = stage.Id == stageId;
                    }
                    if (found) break;
                }
            }
            nextStage = null;
            return false;
        }

        private IEnumerable<Stage> GetStagesFromFirst()
        {
            bool started = false;
            foreach (var stage in GetOrderedStages())
            {
                started |= stage.Id == firstStageId;
                if (started) yield return stage;
            }
        }

        private IEnumerable<Stage> GetOrderedStages()
        {
            foreach (var chapter in chapters)
            {
                if (chapter == null) continue;
                foreach (var stage in chapter.Stages)
                    if (stage != null && !string.IsNullOrWhiteSpace(stage.Id)) yield return stage;
            }
        }
    }
}
