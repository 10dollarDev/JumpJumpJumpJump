using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using JumpJumpJumpJump.Audio;
using UnityEngine;

namespace JumpJumpJumpJump.Networking
{
    // UI와 게임 로직이 통신 방식에 관계없이 확인하는 방 상태입니다.
    public enum RoomState
    {
        Idle, Connecting, Hosting, Joined, Leaving, Failed, LoadingGame, Playing, ReturningToLobby,
        LoadingStageSelection, SelectingStage, StageSelectionFailed
    }

    // 연결 식별자와 로비에 표시할 플레이어 정보를 함께 전달합니다.
    public readonly struct RoomPlayer
    {
        public ulong ClientId { get; }
        public bool IsHost { get; }
        public bool IsLocal { get; }
        public string DisplayName { get; }

        public RoomPlayer(ulong clientId, bool isHost, bool isLocal, string displayName = null)
        {
            ClientId = clientId;
            IsHost = isHost;
            IsLocal = isLocal;
            DisplayName = displayName;
        }
    }

    // 직접 연결과 Steam 구현이 공유할 방 생성·참여·종료 규격입니다.
    public abstract class RoomConnection : MonoBehaviour
    {
        [SerializeField, Tooltip("챕터와 스테이지 ID를 실제 씬 이름에 연결하는 목록")]
        private StageCatalog stageCatalog;

        internal bool AssignColorsByInput { get; private set; }
        internal Sprite[] ColorIcons { get; set; }

        internal void SetColorAssignment(bool enabled)
        {
            if (AssignColorsByInput == enabled) return;
            AssignColorsByInput = enabled;
            NotifyChanged();
        }

        public StageCatalog Catalog => stageCatalog;
        public RoomState State { get; private set; } = RoomState.Idle;
        private string status;
        protected virtual string IdleStatus => "Create a room or enter a host address to join.";
        public string Status => status ?? IdleStatus;
        public virtual string JoinInputHint => "Host address";
        public virtual bool UsesRoomCode => false;
        public virtual bool CanInviteFriends => false;
        public virtual bool TryOpenInviteDialog(out string error)
        {
            error = "Steam invites are unavailable in this room.";
            return false;
        }
        public string ConnectionInfo { get; private set; } = string.Empty;
        public bool IsGameReady { get; private set; }
        internal string ActiveStageId { get; private set; }
        internal virtual bool NeedsTeamRegroup => false;
        internal bool HasClearedStage(string stageId) => progress != null && progress.HasCleared(stageId);
        internal int UnlockedStageCount => stageCatalog ? stageCatalog.GetUnlockedStageCount(progress, AllStagesUnlockedForRoom) : 0;
        public bool AllStagesUnlockedForRoom { get; private set; }
        public bool CanUnlockAllStages => State == RoomState.Hosting && IsLocalHost && stageCatalog && !AllStagesUnlockedForRoom;
        private StageProgressStore progress;
        private double pauseStartedAt;
        private double completedPauseTime;
        private float timeScaleBeforePause;
        internal ulong? MenuPauseOwner { get; private set; }
        internal bool IsMenuPaused => MenuPauseOwner.HasValue;
        internal bool IsLocalPauseOwner => IsMenuPaused && Array.Exists(players,
            player => player.IsLocal && player.ClientId == MenuPauseOwner.Value);
        // 씬 복귀와 새 접속 전에 통신 제공자의 실제 종료 완료 여부를 확인합니다.
        public virtual bool IsNetworkStopped => !IsBusy && !IsInRoom;
        public bool IsBusy => State == RoomState.Connecting || State == RoomState.Leaving
            || State == RoomState.LoadingGame || State == RoomState.ReturningToLobby
            || State == RoomState.LoadingStageSelection;
        public bool IsInRoom => State == RoomState.Hosting || State == RoomState.Joined || IsInSessionScene;
        // 선택 또는 플레이 화면에서 연결이 끝난 PC는 타이틀 씬으로 복귀해야 합니다.
        public bool IsInSessionScene => State == RoomState.LoadingStageSelection || State == RoomState.SelectingStage
            || State == RoomState.StageSelectionFailed || State == RoomState.LoadingGame
            || State == RoomState.Playing || State == RoomState.ReturningToLobby;
        public bool IsLocalHost => Array.Exists(players, player => player.IsLocal && player.IsHost);
        public virtual bool CanOpenStageSelection => State == RoomState.Hosting && players.Length >= 2 && IsLocalHost;
        public virtual bool CanReturnToStageSelection => State == RoomState.Playing && !IsMenuPaused && players.Length >= 2 && IsLocalHost;
        public virtual bool CanStartGame => State == RoomState.SelectingStage && players.Length >= 2 && IsLocalHost;
        public virtual bool CanReturnToLobby => IsLocalHost
            && (State == RoomState.SelectingStage || State == RoomState.StageSelectionFailed);
        private RoomPlayer[] players = Array.Empty<RoomPlayer>();
        public IReadOnlyList<RoomPlayer> Players => players;
        public bool CanCopyConnectionInfo => IsInRoom && !IsBusy && !string.IsNullOrWhiteSpace(ConnectionInfo);

        // UI는 초기 상태를 먼저 읽고, 이후 변경 알림을 구독합니다.
        public event Action Changed;
        public abstract Task CreateRoomAsync();
        public abstract Task JoinRoomAsync(string connectionInfo);
        public abstract Task LeaveRoomAsync();
        // 호스트 권한과 현재 방 단계에 따라 전체 참가자의 씬 전환을 요청합니다.
        public abstract Task OpenStageSelectionAsync();
        public abstract Task StartGameAsync(string stageId);
        public abstract Task ReturnToLobbyAsync();
        internal abstract void ContinueAfterStageClear();

        internal virtual void RequestMenuPause(bool pause) { }

        internal virtual bool CanUseHostPauseActions => State == RoomState.Playing && IsGameReady
            && IsMenuPaused && IsLocalHost && Players.Count >= 2;
        internal virtual bool CanReturnToStageSelectionFromPause => false;
        internal virtual bool TryReleasePauseForHostAction() => false;

        // NGO 통신은 실제 시간으로 유지하고, 스테이지 타이머만 정지 시간을 제외합니다.
        internal double GetStageTime(double networkTime) => (IsMenuPaused ? pauseStartedAt : networkTime) - completedPauseTime;

        protected double CompletedPauseTime => completedPauseTime;
        protected double PauseStartedAt => pauseStartedAt;

        protected void ApplyMenuPause(ulong? owner, double startedAt, double totalPausedTime)
        {
            UpdateMenuPause(owner, startedAt, totalPausedTime);
            NotifyChanged();
        }

        protected void ClearMenuPause() => UpdateMenuPause(null, 0, 0);

        private void UpdateMenuPause(ulong? owner, double startedAt, double totalPausedTime)
        {
            if (owner.HasValue && !IsMenuPaused)
            {
                timeScaleBeforePause = Time.timeScale;
                Time.timeScale = 0f;
            }
            else if (!owner.HasValue && IsMenuPaused)
                Time.timeScale = timeScaleBeforePause;

            MenuPauseOwner = owner;
            pauseStartedAt = startedAt;
            completedPauseTime = totalPausedTime;
        }

        // 호스트는 이 PC에서 읽은 진행도로 실제 시작을 승인합니다.
        public bool IsStageUnlocked(string stageId)
            => stageCatalog && stageCatalog.IsStageUnlocked(stageId, UnlockedStageCount);

        // 방을 유지하는 동안만 선택 범위를 확장하며 개인 클리어 기록은 그대로 사용합니다.
        public bool TryUnlockAllStages()
        {
            if (!CanUnlockAllStages) return false;
            AllStagesUnlockedForRoom = true;
            NotifyChanged();
            return true;
        }

        protected void LoadProgressProfile(string profileFolder)
        {
            string dataPath = Application.persistentDataPath;
            string relativePath = Path.Combine("Saves", profileFolder, "progress.json");
            string path = Path.Combine(dataPath, relativePath);

            // 회사 폴더가 바뀐 PC에서도 같은 계정의 이전 클리어 기록을 이어서 읽습니다.
            var companyFolder = string.IsNullOrEmpty(dataPath) ? null : Directory.GetParent(dataPath);
            string legacyPath = companyFolder?.Parent != null && companyFolder.Name == Application.companyName
                ? Path.Combine(companyFolder.Parent.FullName, "DefaultCompany", Application.productName, relativePath)
                : null;
            progress = new StageProgressStore(path, legacyPath);
        }

        // 선택에서 확정된 ID를 기록해 씬 파일명이 바뀌어도 같은 진행도를 사용합니다.
        protected void SetActiveStage(string stageId) => ActiveStageId = stageId;

        internal bool TryRecordLocalClear(string stageId)
            => stageCatalog && stageCatalog.TryGetStage(stageId, out _)
                && progress != null && progress.TryRecordClear(stageId);

        // 새 타이틀의 연결 컴포넌트에 직전 세션의 종료 사유를 한 번 복원합니다.
        public void RestoreTitleNotice(string message, bool failed)
        {
            if (IsBusy || IsInRoom || !IsNetworkStopped) return;
            SetState(failed ? RoomState.Failed : RoomState.Idle,
                string.IsNullOrWhiteSpace(message) ? IdleStatus : message, playErrorSound: false);
        }

        // 입장 승인 대기처럼 상태 값이 같아도 버튼 권한이 달라지면 UI를 갱신합니다.
        protected void NotifyChanged() => Changed?.Invoke();

        // 씬 로딩 결과와 실제 게임 시작 가능 여부를 별도로 전달합니다.
        protected void SetGameReady(bool ready)
        {
            if (IsGameReady == ready) return;
            IsGameReady = ready;
            NotifyChanged();
        }

        protected void SetPlayers(RoomPlayer[] value)
        {
            players = value ?? Array.Empty<RoomPlayer>();
            NotifyChanged();
        }

        // 접속 정보는 연결된 방에서 표시하고 실패·종료 시 지웁니다.
        protected void SetState(RoomState state, string status, string connectionInfo = "", bool? gameReady = null,
            bool? playErrorSound = null)
        {
            bool announceError = playErrorSound ?? ((state == RoomState.Failed || state == RoomState.StageSelectionFailed)
                && (State != state || this.status != status));
            State = state;
            this.status = status;
            ConnectionInfo = connectionInfo;
            IsGameReady = state == RoomState.Playing && (gameReady ?? IsGameReady);
            if (state != RoomState.Playing) ClearMenuPause();
            if (state != RoomState.LoadingGame && state != RoomState.Playing) ActiveStageId = null;
            if (state == RoomState.Idle || state == RoomState.Failed)
            {
                players = Array.Empty<RoomPlayer>();
                AllStagesUnlockedForRoom = false;
                AssignColorsByInput = false;
            }
            if (announceError) UISoundEmitter.PlayLocal(SoundIds.UiError);
            NotifyChanged();
        }
    }
}
