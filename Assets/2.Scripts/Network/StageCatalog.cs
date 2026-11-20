using System;
using System.Collections.Generic;
using UnityEngine;

namespace JumpJumpJumpJump.Networking
{
    // 스테이지 ID와 실제 씬의 연결을 한 곳에서 관리합니다.
    [CreateAssetMenu(menuName = "JumpJumpJumpJump/Stage Catalog")]
    public sealed class StageCatalog : ScriptableObject
    {
        [Serializable]
        public sealed class Stage
        {
            [SerializeField, Tooltip("씬 이름이 바뀌어도 유지할 스테이지 식별자")]
            private string id;
            [SerializeField, Tooltip("Build Profiles의 Scene List에 등록한 씬 이름")]
            private string sceneName;

            public string Id => id;
            public string SceneName => sceneName;
        }

        [Serializable]
        public sealed class Chapter
        {
            [SerializeField] private string chapterName;
            [SerializeField] private Stage[] stages = Array.Empty<Stage>();

            public string Name => chapterName;
            public IReadOnlyList<Stage> Stages => stages;
        }

        [SerializeField, Tooltip("새 프로필에서 처음 선택할 수 있는 스테이지의 ID")]
        private string firstStageId = "C01_S01";
        [SerializeField] private Chapter[] chapters = Array.Empty<Chapter>();

        public string FirstStageId => firstStageId;
        public IReadOnlyList<Chapter> Chapters => chapters;

        // UI가 넘긴 식별자로 카탈로그에 등록된 씬을 찾습니다.
        public bool TryGetStage(string stageId, out Stage stage)
        {
            if (!string.IsNullOrWhiteSpace(stageId))
            {
                foreach (Chapter chapter in chapters)
                {
                    if (chapter == null) continue;
                    foreach (Stage candidate in chapter.Stages)
                    {
                        if (candidate?.Id != stageId) continue;
                        stage = candidate;
                        return true;
                    }
                }
            }

            stage = null;
            return false;
        }
    }
}
