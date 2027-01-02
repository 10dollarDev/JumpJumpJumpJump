using System;
using System.Collections.Generic;
using JumpJumpJumpJump.Audio;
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
        [SerializeField] private GameObject chapterPanel;
        [SerializeField, Tooltip("카탈로그의 챕터 순서대로 연결")]
        private Button[] chapterButtons = Array.Empty<Button>();
        [Header("Chapter pages (scene-authored)")]
        [SerializeField] private GameObject chapterPageOne;
        [SerializeField] private GameObject chapterPageTwo;
        [SerializeField] private Button nextChapterPageButton;
        [SerializeField] private Button previousChapterPageButton;
        [SerializeField] private Image chapterPageOneDot;
        [SerializeField] private Image chapterPageTwoDot;
        [SerializeField, Tooltip("선택한 챕터의 스테이지를 표시하는 공용 패널")]
        private GameObject stagePanel;
        [SerializeField] private GridLayoutGroup stageGrid;
        [SerializeField, Tooltip("씬에 미리 배치한 스테이지 카드. 카탈로그의 스테이지 순서대로 연결")]
        private StageSelectionCard[] stageCards = Array.Empty<StageSelectionCard>();
        [SerializeField] private Button playButton;
        [SerializeField] private Button backToChaptersButton;
        [SerializeField] private Button backToLobbyButton;
        [SerializeField] private Button leaveRoomButton;
        [SerializeField] private TMP_Text chapterTitleText;
        [SerializeField] private TMP_Text statusText;
        [SerializeField] private TMP_FontAsset stageSelectionKoreanFont;

        // -1은 챕터 목록입니다. 한 빌드의 모든 PC가 같은 카탈로그 순서를 사용합니다.
        private readonly NetworkVariable<int> selectedChapter = new(-1,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        private readonly NetworkVariable<int> selectedStage = new(-1,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        private readonly NetworkVariable<int> selectedChapterPage = new(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        // 호스트 기록으로 열린 범위만 공유하며 각 참가자의 파일은 로컬에 둡니다.
        private readonly NetworkVariable<int> unlockedStageCount = new(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        // One bit per visible card. A room unlock override never grants a clear.
        private readonly NetworkVariable<int> clearedCards = new(0);
        private readonly List<(Button Button, UnityAction Action)> bindings = new();
        private (GameObject LockIcon, TMP_Text Label, TMP_FontAsset Font)[] chapterButtonVisuals;
        private RoomReturnController session;
        private RoomConnection room;

        private bool CanChoose => IsSpawned && IsServer && room && room.CanStartGame;

        private void OnEnable()
        {
            session = RoomReturnController.Instance;
            room = session ? session.Connection : null;
            if (session) session.Changed += Refresh;
            selectedChapter.OnValueChanged += OnSelectionChanged;
            selectedStage.OnValueChanged += OnSelectionChanged;
            selectedChapterPage.OnValueChanged += OnSelectionChanged;
            unlockedStageCount.OnValueChanged += OnSelectionChanged;
            clearedCards.OnValueChanged += OnSelectionChanged;

            chapterButtonVisuals = BindSelectionButtons(chapterButtons, SelectChapter);
            Bind(nextChapterPageButton, () => SelectChapterPage(1));
            Bind(previousChapterPageButton, () => SelectChapterPage(0));
            for (int i = 0; i < stageCards.Length; i++)
                if (stageCards[i]) BindCard(stageCards[i], i);
            Bind(playButton, OnPlayClicked);
            Bind(backToChaptersButton, () => SelectChapter(-1));
            Bind(backToLobbyButton, OnBackToLobbyClicked);
            Bind(leaveRoomButton, OnLeaveRoomClicked);
            Refresh();
        }

        private void OnDisable()
        {
            if (session) session.Changed -= Refresh;
            selectedChapter.OnValueChanged -= OnSelectionChanged;
            selectedStage.OnValueChanged -= OnSelectionChanged;
            selectedChapterPage.OnValueChanged -= OnSelectionChanged;
            unlockedStageCount.OnValueChanged -= OnSelectionChanged;
            clearedCards.OnValueChanged -= OnSelectionChanged;
            foreach (var binding in bindings)
                if (binding.Button) binding.Button.onClick.RemoveListener(binding.Action);
            bindings.Clear();
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer && room) unlockedStageCount.Value = room.UnlockedStageCount;
            Refresh();
        }

        public override void OnNetworkDespawn() => Refresh();

        // Inspector에서는 버튼 참조만 연결하고 클릭 함수는 실행 중에 등록합니다.
        private void Bind(Button button, UnityAction action)
        {
            if (!button) return;
            UISoundEmitter.Attach(button, button == backToChaptersButton || button == backToLobbyButton || button == leaveRoomButton || button == previousChapterPageButton);
            button.onClick.AddListener(action);
            bindings.Add((button, action));
        }

        // 활성화할 때 버튼 문구와 직계 자물쇠 Image를 한 번씩 찾아 둡니다.
        private (GameObject LockIcon, TMP_Text Label, TMP_FontAsset Font)[] BindSelectionButtons(Button[] buttons, Action<int> select)
        {
            var visuals = new (GameObject LockIcon, TMP_Text Label, TMP_FontAsset Font)[buttons.Length];
            for (int i = 0; i < buttons.Length; i++)
            {
                Button button = buttons[i];
                if (!button) continue;
                int index = i;
                Bind(button, () => select(index));
                visuals[i].Label = button.GetComponentInChildren<TMP_Text>(true);
                if (visuals[i].Label) visuals[i].Font = visuals[i].Label.font;

                Transform child = button.transform.Find("LockIcon");
                if (!child) child = button.transform.Find("LockImage");
                if (!child || !child.TryGetComponent<Image>(out var icon)) continue;
                icon.raycastTarget = false;
                // 스프라이트의 외곽 투명도는 두고 Image의 색상 투명도만 최대치로 맞춥니다.
                Color tint = icon.color;
                tint.a = 1f;
                icon.color = tint;
                visuals[i].LockIcon = child.gameObject;
            }
            return visuals;
        }

        private void OnSelectionChanged(int previous, int current) => Refresh();

        private void SelectChapterPage(int page)
        {
            if (!CanChoose || selectedChapter.Value != -1 || page < 0 || page > 1) return;
            selectedChapterPage.Value = page;
        }

        private void RefreshChapterPages(bool canChoose)
        {
            bool second = selectedChapterPage.Value == 1;
            if (chapterPageOne) chapterPageOne.SetActive(!second);
            if (chapterPageTwo) chapterPageTwo.SetActive(second);
            if (nextChapterPageButton) nextChapterPageButton.interactable = canChoose && !second;
            if (previousChapterPageButton) previousChapterPageButton.interactable = canChoose && second;
            Color32 active = new(255, 245, 223, 255);
            Color32 inactive = new(151, 180, 126, 255);
            if (chapterPageOneDot) chapterPageOneDot.color = second ? inactive : active;
            if (chapterPageTwoDot) chapterPageTwoDot.color = second ? active : inactive;
        }

        private StageCatalog.Chapter GetChapter(int chapterIndex)
        {
            if (!room || !room.Catalog || chapterIndex < 0 || chapterIndex >= room.Catalog.Chapters.Count)
                return null;
            return room.Catalog.Chapters[chapterIndex];
        }

        private static StageCatalog.Stage GetStage(StageCatalog.Chapter chapter, int stageIndex)
            => chapter != null && stageIndex >= 0 && stageIndex < chapter.Stages.Count
                ? chapter.Stages[stageIndex] : null;

        private bool HasUnlockedStage(StageCatalog.Chapter chapter)
        {
            if (chapter == null) return false;
            foreach (var stage in chapter.Stages)
                if (IsStageUnlocked(stage)) return true;
            return false;
        }

        private bool IsStageUnlocked(StageCatalog.Stage stage)
            => IsSpawned && stage != null && room.Catalog.IsStageUnlocked(stage.Id, unlockedStageCount.Value);

        // 호스트가 챕터를 펼치거나 닫으면 각 참가자의 화면도 같이 바뀝니다.
        private void SelectChapter(int chapterIndex)
        {
            if (!CanChoose) return;
            var chapter = GetChapter(chapterIndex);
            if (chapterIndex != -1 && !HasUnlockedStage(chapter)) return;
            int firstUnlocked = -1;
            int clears = 0;
            if (chapter != null)
            {
                for (int i = 0; i < chapter.Stages.Count; i++)
                {
                    var stage = chapter.Stages[i];
                    if (stage == null) continue;
                    if (i < 32 && room.HasClearedStage(stage.Id)) clears |= 1 << i;
                    if (firstUnlocked < 0 && IsStageUnlocked(stage)) firstUnlocked = i;
                }
            }
            clearedCards.Value = clears;
            selectedStage.Value = firstUnlocked;
            selectedChapter.Value = chapterIndex;
        }

        // 호스트가 선택한 카드 테두리를 참가자에게도 표시합니다.
        private void SelectStage(int stageIndex)
        {
            if (!CanChoose) return;
            var stage = GetStage(GetChapter(selectedChapter.Value), stageIndex);
            if (IsStageUnlocked(stage)) selectedStage.Value = stageIndex;
        }

        private void OnPlayClicked()
        {
            if (!CanChoose) return;
            var stage = GetStage(GetChapter(selectedChapter.Value), selectedStage.Value);
            if (IsStageUnlocked(stage)) _ = room.StartGameAsync(stage.Id);
        }

        private void BindCard(StageSelectionCard card, int index) => Bind(card.Button, () => SelectStage(index));

        private void RefreshCards(StageCatalog.Chapter chapter, bool canChoose)
        {
            if (!stageGrid) return;
            int count = Mathf.Min(chapter?.Stages.Count ?? 0, stageCards.Length);
            int columns = count <= 4 ? 2 : 3;
            stageGrid.constraintCount = columns;
            stageGrid.cellSize = columns == 2 ? new Vector2(565f, 300f) : new Vector2(486f, 300f);
            int rows = Mathf.CeilToInt((float)count / columns);
            float height = rows * (stageGrid.cellSize.y + stageGrid.spacing.y) - stageGrid.spacing.y;
            var content = (RectTransform)stageGrid.transform;
            float viewportHeight = ((RectTransform)content.parent).rect.height;
            content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(viewportHeight, height + 12f));

            for (int i = 0; i < count; i++)
            {
                var card = stageCards[i];
                if (!card) continue;
                var stage = chapter.Stages[i];
                card.gameObject.SetActive(stage != null);
                if (stage == null) continue;
                bool hasTitle = !string.IsNullOrWhiteSpace(stage.DisplayName);
                string title = hasTitle ? stage.DisplayName : $"{selectedChapter.Value + 1}-{i + 1}";
                if (!stage.SupportsParty(room.Players.Count)) title += " [4P]";
                if (i < 32 && (clearedCards.Value & (1 << i)) != 0) title += " <size=70%>[CLEAR]</size>";
                card.Show(title,
                    stage.Thumbnail, IsStageUnlocked(stage), i == selectedStage.Value, canChoose,
                    hasTitle && stageSelectionKoreanFont && stageSelectionKoreanFont.HasCharacters(stage.DisplayName)
                        ? stageSelectionKoreanFont : null);
            }
            for (int i = count; i < stageCards.Length; i++)
                if (stageCards[i]) stageCards[i].gameObject.SetActive(false);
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
            if (!isActiveAndEnabled) return;
            bool canChoose = CanChoose;
            bool isHost = room && room.IsLocalHost;
            var currentChapter = GetChapter(selectedChapter.Value);
            if (chapterPanel) chapterPanel.SetActive(currentChapter == null);
            if (stagePanel) stagePanel.SetActive(currentChapter != null);
            if (chapterTitleText) chapterTitleText.text = currentChapter?.Name ?? string.Empty;
            RefreshChapterPages(canChoose && currentChapter == null);

            for (int i = 0; i < chapterButtons.Length; i++)
            {
                if (!chapterButtons[i]) continue;
                var chapter = GetChapter(i);
                chapterButtons[i].gameObject.SetActive(chapter != null);
                if (chapter != null) RefreshChapterButton(i, chapter, canChoose);
            }
            RefreshCards(currentChapter, canChoose);
            if (playButton)
            {
                playButton.gameObject.SetActive(isHost && currentChapter != null);
                var selected = GetStage(currentChapter, selectedStage.Value);
                playButton.interactable = canChoose && IsStageUnlocked(selected) && selected.SupportsParty(room.Players.Count);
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

        private void RefreshChapterButton(int index, StageCatalog.Chapter chapter, bool canChoose)
        {
            bool comingSoon = chapter.Stages.Count == 0;
            bool unlocked = HasUnlockedStage(chapter);
            chapterButtons[index].interactable = canChoose && unlocked;
            var visual = chapterButtonVisuals[index];
            if (visual.Label)
            {
                visual.Label.enabled = true;
                visual.Label.font = comingSoon && !visual.LockIcon && stageSelectionKoreanFont ? stageSelectionKoreanFont : visual.Font;
                visual.Label.text = comingSoon && !visual.LockIcon ? $"{chapter.Name}\n<size=55%>준비 중</size>" :
                    unlocked || visual.LockIcon ? chapter.Name : $"{chapter.Name}\n<size=55%>Locked</size>";
            }
            if (visual.LockIcon) visual.LockIcon.SetActive(!unlocked);
        }
    }
}
