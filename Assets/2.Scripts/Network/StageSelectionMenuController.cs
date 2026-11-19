using System;
using System.Collections.Generic;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace JumpJumpJumpJump.Networking
{
    // 직접 만든 선택 UI를 연결하고 호스트가 펼친 챕터를 모든 참가자에게 표시합니다.
    [RequireComponent(typeof(NetworkObject))]
    public sealed class StageSelectionMenuController : NetworkBehaviour
    {
        [Serializable]
        private sealed class ChapterView
        {
            public Button chapterButton;
            public GameObject stagePanel;
            [Tooltip("카탈로그의 이 챕터 스테이지 순서대로 연결")]
            public Button[] stageButtons = Array.Empty<Button>();
        }

        [SerializeField] private GameObject chapterPanel;
        [SerializeField, Tooltip("카탈로그의 챕터 순서대로 연결")]
        private ChapterView[] chapterViews = Array.Empty<ChapterView>();
        [SerializeField] private Button backToChaptersButton;
        [SerializeField] private Button backToLobbyButton;
        [SerializeField] private Button leaveRoomButton;
        [SerializeField] private TMP_Text chapterTitleText;
        [SerializeField] private TMP_Text statusText;

        // -1은 챕터 목록입니다. 한 빌드의 모든 PC가 같은 카탈로그 순서를 사용합니다.
        private readonly NetworkVariable<int> selectedChapter = new(-1,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        private readonly List<(Button Button, UnityAction Action)> bindings = new();
        private RoomReturnController session;
        private RoomConnection room;

        private bool CanChoose => IsSpawned && IsServer && room && room.CanStartGame;

        private void OnEnable()
        {
            session = RoomReturnController.Instance;
            room = session ? session.Connection : null;
            if (session) session.Changed += Refresh;
            selectedChapter.OnValueChanged += OnChapterChanged;

            for (int chapterIndex = 0; chapterIndex < chapterViews.Length; chapterIndex++)
            {
                var view = chapterViews[chapterIndex];
                if (view == null) continue;
                int chapter = chapterIndex;
                Bind(view.chapterButton, () => SelectChapter(chapter));
                for (int stageIndex = 0; stageIndex < view.stageButtons.Length; stageIndex++)
                {
                    int stage = stageIndex;
                    Bind(view.stageButtons[stageIndex], () => SelectStage(chapter, stage));
                }
            }
            Bind(backToChaptersButton, () => SelectChapter(-1));
            Bind(backToLobbyButton, OnBackToLobbyClicked);
            Bind(leaveRoomButton, OnLeaveRoomClicked);
            Refresh();
        }

        private void OnDisable()
        {
            if (session) session.Changed -= Refresh;
            selectedChapter.OnValueChanged -= OnChapterChanged;
            foreach (var binding in bindings)
                if (binding.Button) binding.Button.onClick.RemoveListener(binding.Action);
            bindings.Clear();
        }

        public override void OnNetworkSpawn() => Refresh();
        public override void OnNetworkDespawn() => Refresh();

        // Inspector에서는 버튼 참조만 연결하고 클릭 함수는 실행 중에 등록합니다.
        private void Bind(Button button, UnityAction action)
        {
            if (!button) return;
            button.onClick.AddListener(action);
            bindings.Add((button, action));
        }

        private void OnChapterChanged(int previous, int current) => Refresh();

        private StageCatalog.Chapter GetChapter(int chapterIndex)
        {
            if (!room || !room.Catalog || chapterIndex < 0 || chapterIndex >= room.Catalog.Chapters.Count)
                return null;
            return room.Catalog.Chapters[chapterIndex];
        }

        private bool HasUnlockedStage(StageCatalog.Chapter chapter)
        {
            if (chapter == null) return false;
            foreach (var stage in chapter.Stages)
                if (stage != null && room.IsStageUnlocked(stage.Id)) return true;
            return false;
        }

        // 호스트가 챕터를 펼치거나 닫으면 각 참가자의 화면도 같이 바뀝니다.
        private void SelectChapter(int chapterIndex)
        {
            if (!CanChoose || (chapterIndex != -1 && !HasUnlockedStage(GetChapter(chapterIndex)))) return;
            selectedChapter.Value = chapterIndex;
        }

        // 클릭한 스테이지의 ID만 연결 컴포넌트에 전달해 시작 권한을 다시 검사합니다.
        private void SelectStage(int chapterIndex, int stageIndex)
        {
            if (!CanChoose || selectedChapter.Value != chapterIndex) return;
            var chapter = GetChapter(chapterIndex);
            if (chapter == null || stageIndex < 0 || stageIndex >= chapter.Stages.Count) return;
            var stage = chapter.Stages[stageIndex];
            if (stage != null) _ = room.StartGameAsync(stage.Id);
        }

        private void OnBackToLobbyClicked()
        {
            if (room && room.CanReturnToLobby) _ = room.ReturnToLobbyAsync();
        }

        private void OnLeaveRoomClicked()
        {
            if (session && session.CanLeaveGame) _ = session.ReturnToTitleAsync();
        }

        // 화면은 전원에게 표시하고, 호스트에게만 열린 챕터와 스테이지 조작을 허용합니다.
        private void Refresh()
        {
            int chapterIndex = selectedChapter.Value;
            bool canChoose = CanChoose;
            bool isHost = room && room.IsLocalHost;
            var currentChapter = GetChapter(chapterIndex);
            if (chapterPanel) chapterPanel.SetActive(currentChapter == null);
            if (chapterTitleText) chapterTitleText.text = currentChapter?.Name ?? string.Empty;

            for (int i = 0; i < chapterViews.Length; i++)
            {
                var view = chapterViews[i];
                if (view == null) continue;
                var chapter = GetChapter(i);
                if (view.chapterButton) view.chapterButton.interactable = canChoose && HasUnlockedStage(chapter);
                if (view.stagePanel) view.stagePanel.SetActive(i == chapterIndex && currentChapter != null);
                for (int j = 0; j < view.stageButtons.Length; j++)
                {
                    var stage = chapter != null && j < chapter.Stages.Count ? chapter.Stages[j] : null;
                    if (view.stageButtons[j]) view.stageButtons[j].interactable = canChoose && i == chapterIndex
                        && stage != null && room.IsStageUnlocked(stage.Id);
                }
            }
            if (backToChaptersButton)
            {
                backToChaptersButton.gameObject.SetActive(isHost && currentChapter != null);
                backToChaptersButton.interactable = canChoose;
            }
            if (backToLobbyButton)
            {
                backToLobbyButton.gameObject.SetActive(isHost);
                backToLobbyButton.interactable = room && room.CanReturnToLobby;
            }
            if (leaveRoomButton) leaveRoomButton.interactable = session && session.CanLeaveGame;
            if (statusText) statusText.text = session ? session.Status : "Start from the title scene to connect.";
        }
    }
}
