using System;
using System.Collections.Generic;
using JumpJumpJumpJump.Audio;
using TMPro;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace JumpJumpJumpJump.Networking
{
    public enum SharedGamePhase : byte
    {
        Loading, Playing, WaitingForConnection, WaitingForPlayers, LoadFailed, Disconnected,
        Retrying, Cleared, WaitingForStageSetup, AssigningColors
    }

    // 기존 방 정보와 팀원의 이동·권한 기능을 연결하며 점프 누르기·떼기를 호스트에 전달합니다.
    [RequireComponent(typeof(NetworkObject), typeof(PlayerMove), typeof(JumpPermissionManager))]
    public sealed class SharedCharacterNetworkController : NetworkBehaviour
    {
        [SerializeField, Min(2f), Tooltip("마지막 통신 확인 후 플레이를 멈출 때까지 기다릴 초")]
        private float connectionWaitSeconds = 3f;
        [SerializeField, Min(0f), Tooltip("사망 또는 재시도 요청 뒤 시작 지점으로 돌아가기 전 대기 시간")]
        private float retryDelaySeconds = 0.6f;
        [SerializeField, Min(0f), Tooltip("클리어 후 다음 스테이지 또는 선택 화면으로 이동하기 전 대기 시간")]
        private float clearTransitionDelaySeconds = 2f;
        [SerializeField, Tooltip("직접 만든 게임 상태 TMP Text를 선택적으로 연결")]
        private TMP_Text statusText;

        private enum RetryKind : byte { Restart, Fall, Hit }

        private readonly NetworkVariable<RetryKind> retryKind = new NetworkVariable<RetryKind>();
        internal bool IsFallRetry => Phase == SharedGamePhase.Retrying && retryKind.Value == RetryKind.Fall;
        internal bool IsDeathRetry => Phase == SharedGamePhase.Retrying && retryKind.Value != RetryKind.Restart;
        private readonly NetworkVariable<SharedGamePhase> phase = new NetworkVariable<SharedGamePhase>(SharedGamePhase.Loading);
        private readonly NetworkVariable<uint> inputWindow = new NetworkVariable<uint>(0);
        private NetworkList<byte> colorBindings;
        internal PlayerColorAssignment Colors { get; private set; }
        private readonly List<ulong> roster = new List<ulong>();
        private readonly Dictionary<ulong, double> heartbeats = new Dictionary<ulong, double>();
        private readonly Dictionary<ulong, bool> hostReachable = new Dictionary<ulong, bool>();
        private RoomConnection connection;
        private PlayerMove movement;
        private PlayerJump jump;
        private JumpPermissionManager permissions;
        private NetworkTransform networkTransform;
        private Rigidbody2D body;
        private IStageJumpInput stageJumpInput;
        private IStageRules stageRules;
        private IStageRoleRules stageRoleRules;
        private Vector3 initialPosition;
        private Quaternion initialRotation;
        private Vector3 initialScale;
        private double nextHeartbeat;
        private double lastHostHeartbeat;
        private double retryAt;
        private double continueAt = double.PositiveInfinity;
        private bool progressSaveFailed;
        private uint localSequence;
        private bool started;
        private bool gameplayEnabled;
        private bool movementAllowed;
        private bool menuPauseObserved;
        private bool stageSectionPaused;
        private bool attemptSoundPending, hasPlayedStartSound;

        public SharedGamePhase Phase => phase.Value;
        public int LocalPlayerSlot => Colors?.LocalSlot(false) ?? -1;
        public string Status => GetStatus();
        internal bool IsMenuPaused => connection && connection.IsMenuPaused;
        internal double StageClock => connection ? connection.GetStageTime(NetworkManager.ServerTime.Time) : NetworkManager.ServerTime.Time;
        private bool CanRetryStageCore => IsSpawned && IsServer && connection
            && connection.IsGameReady && connection.Players.Count >= 2
            && (phase.Value == SharedGamePhase.Playing || phase.Value == SharedGamePhase.Cleared);
        public bool CanRetryStage => CanRetryStageCore && !connection.IsMenuPaused;
        internal bool CanRetryStageFromPause => CanRetryStageCore && connection.CanUseHostPauseActions;
        public event Action StageStateChanged;
        public event Action LocalJumpPressed;
        internal bool IsStageGameplayRunning => gameplayEnabled;

        internal void SetStageSectionPaused(bool paused)
        {
            if (!IsSpawned || !IsServer || stageSectionPaused == paused) return;
            stageSectionPaused = paused;
            AdvanceInputWindow();
            Colors.ClearPressed();
            ApplyGameplayState();
        }

        internal void RestartStageSection(Vector3 position)
        {
            if (!IsSpawned || !IsServer || Phase != SharedGamePhase.Playing) return;
            Colors.ClearPressed();
            movement.ResetMovement();
            body.position = position;
            networkTransform.Teleport(position, initialRotation, initialScale);
            permissions.ResetForStageRestart(true);
        }

        // 스폰 전에 이동과 권한 처리를 잠가 먼저 로딩한 호스트의 단독 진행을 막습니다.
        private void Awake()
        {
            colorBindings = new NetworkList<byte>();
            movement = GetComponent<PlayerMove>();
            jump = GetComponent<PlayerJump>();
            permissions = GetComponent<JumpPermissionManager>();
            networkTransform = GetComponent<NetworkTransform>();
            body = GetComponent<Rigidbody2D>();
            stageJumpInput = GetComponent<IStageJumpInput>();
            stageRules = GetComponent<IStageRules>();
            stageRoleRules = GetComponent<IStageRoleRules>();
            initialPosition = transform.position;
            initialRotation = transform.rotation;
            initialScale = transform.localScale;
            permissions.PrepareOnlineGame();
            jump.SetGameplayEnabled(false);
            movement.SetGameplayEnabled(false);
        }

        // 유지 중인 NetworkSystem의 방 정보를 읽고 시작·권한·진행 상태 알림을 연결합니다.
        public override void OnNetworkSpawn()
        {
            attemptSoundPending = hasPlayedStartSound = false;
            connection = NetworkManager.GetComponent<RoomConnection>();
            Colors = new PlayerColorAssignment(connection, colorBindings);
            Colors.AssignmentRequested += (extra, start) => AssignColorRpc(inputWindow.Value, extra, start);
            Colors.SetupRequested += extra => SubmitStageSetupRpc(inputWindow.Value, extra);
            Colors.InputChanged += SendLocalInput;
            if (connection) connection.Changed += OnRoomChanged;
            phase.OnValueChanged += OnPhaseChanged;
            if (IsServer) permissions.PermissionsGranted += AdvanceInputWindow;
            lastHostHeartbeat = Time.realtimeSinceStartupAsDouble;
            OnRoomChanged();
            StageStateChanged?.Invoke();
        }

        // 연결 확인은 색 배정과 역할 선택 중에도 계속합니다.
        private void Update()
        {
            if (!IsSpawned) return;
            double now = Time.realtimeSinceStartupAsDouble;
            if (!IsServer && now >= nextHeartbeat && NetworkManager.IsConnectedClient)
            {
                nextHeartbeat = now + 0.5;
                ReportHeartbeatRpc(IsHostResponsive(now));
            }
            if (IsServer && started && connection && connection.IsGameReady && !connection.IsMenuPaused && roster.Count >= 2)
            {
                if (phase.Value == SharedGamePhase.Retrying && Time.timeAsDouble >= retryAt)
                    RestartStage();
                else if (phase.Value == SharedGamePhase.Cleared && Time.timeAsDouble >= continueAt
                    && connection.CanReturnToStageSelection && AllPlayersResponsive(now))
                {
                    continueAt = double.PositiveInfinity;
                    connection.ContinueAfterStageClear();
                }
                else if (phase.Value == SharedGamePhase.Playing || phase.Value == SharedGamePhase.WaitingForConnection)
                    SetPhase(AllPlayersResponsive(now) ? SharedGamePhase.Playing : SharedGamePhase.WaitingForConnection);
            }

            ApplyGameplayState();
            if (statusText) statusText.text = Status;
            if (Application.isFocused) Colors.PollInput(Phase, gameplayEnabled);
        }

        private void SendLocalInput(bool pressed, bool extra)
        {
            if (pressed) LocalJumpPressed?.Invoke();
            SubmitJumpInputRpc(++localSequence, inputWindow.Value, pressed, extra);
        }

        // 낙사와 가시가 같은 호스트 재시도 경로를 사용합니다.
        public bool TryFailStage() => TryFailStage(null);

        internal bool TryFailStage(string causeSound)
        {
            if (!CanResolveStage()) return false;
            BeginRetry(causeSound == SoundIds.Fall ? RetryKind.Fall :
                causeSound == SoundIds.Hit ? RetryKind.Hit : RetryKind.Restart);
            if (!string.IsNullOrEmpty(causeSound)) permissions.PlayApprovedEffect(causeSound);
            permissions.PlayApprovedEffect(SoundIds.StageFail);
            return true;
        }

        internal void ReportStageResult(bool cleared, string failureSound)
        {
            if (cleared) TryClearStage();
            else if (failureSound != null) TryFailStage(failureSound);
        }

        public bool TryClearStage()
        {
            if (!CanResolveStage()) return false;
            SetPhase(SharedGamePhase.Cleared);
            RecordStageClearRpc(connection.ActiveStageId ?? string.Empty);
            continueAt = Time.timeAsDouble + clearTransitionDelaySeconds;
            permissions.PlayApprovedEffect(SoundIds.StageClear);
            return true;
        }

        private bool CanResolveStage()
            => IsSpawned && IsServer && gameplayEnabled && phase.Value == SharedGamePhase.Playing;

        // 클라이언트가 주장한 슬롯 대신 NGO가 제공하는 실제 발신자 ID를 검사합니다.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void SubmitJumpInputRpc(uint sequence, uint window, bool pressed, bool extra, RpcParams rpcParams = default)
        {
            if (!IsServer || !gameplayEnabled || phase.Value != SharedGamePhase.Playing || !connection || !connection.IsGameReady
                || !AllPlayersResponsive(Time.realtimeSinceStartupAsDouble)) return;
            if (!Colors.TryResolveInput(rpcParams.Receive.SenderClientId, sequence, window,
                inputWindow.Value, pressed, extra, out int slot)) return;
            if (stageJumpInput != null) stageJumpInput.QueueJumpInput(slot, pressed);
            else if (pressed)
            {
                if (stageRoleRules?.TryHandleSpacePress(slot) != true) permissions.TryUsePermission(slot);
            }
            else if (permissions.UsesDefaultJump) jump.ReleaseJumpForPlayer(slot);
        }

        // R로 요청하는 수동 재시작은 호스트에서만 실행합니다.
        public void RequestRetry()
        {
            if (CanRetryStage) BeginRetry();
        }

        // 호스트에서 공유 캐릭터가 위험물이나 골에 닿았을 때만 진행 상태를 확정합니다.
        internal bool AcceptsStageTrigger(Collider2D other) => !jump || jump.AcceptsStageTrigger(other);

        // 호스트가 확정한 스테이지 ID를 그 판의 각 PC에서 자기 진행도에 기록합니다.
        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void RecordStageClearRpc(string stageId)
        {
            if (IsSpawned && connection && connection.IsInSessionScene)
                progressSaveFailed = !connection.TryRecordLocalClear(stageId);
        }

        private void BeginRetry(RetryKind kind = RetryKind.Restart)
        {
            retryKind.Value = kind;
            float delay = kind == RetryKind.Restart ? retryDelaySeconds
                : Mathf.Max(retryDelaySeconds, ChickDeathMotion.Duration);
            retryAt = Time.timeAsDouble + delay;
            SetPhase(SharedGamePhase.Retrying);
        }

        // 게임 입력이 잠긴 동안에도 참가자의 생존과 호스트 수신 상태를 확인합니다.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone, Delivery = RpcDelivery.Unreliable)]
        private void ReportHeartbeatRpc(bool canHearHost, RpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            if (!IsServer || !roster.Contains(sender)) return;
            heartbeats[sender] = Time.realtimeSinceStartupAsDouble;
            hostReachable[sender] = canHearHost;
            HostHeartbeatRpc(RpcTarget.Single(sender, RpcTargetUse.Temp));
        }

        // 요청한 참가자에게만 확인 응답을 돌려주어 왕복 통신의 회복을 확인합니다.
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server, Delivery = RpcDelivery.Unreliable)]
        private void HostHeartbeatRpc(RpcParams rpcParams = default)
            => lastHostHeartbeat = Time.realtimeSinceStartupAsDouble;

        // 전체 로딩 성공 후 시작하며, 최종 이탈로 명단이 바뀌면 남은 인원으로 재시작합니다.
        private void OnRoomChanged()
        {
            if (!IsSpawned) return;
            bool paused = connection && connection.IsMenuPaused;
            if (paused != menuPauseObserved)
            {
                menuPauseObserved = paused;
                // 메뉴를 여닫는 동안 지연된 점프 입력이 재개 직후 실행되지 않도록 합니다.
                AdvanceInputWindow();
                Colors.ClearPressed();
            }
            if (IsServer)
            {
                if (!connection || !connection.IsInRoom) SetPhase(SharedGamePhase.Disconnected);
                else if (connection.NeedsTeamRegroup) SetPhase(SharedGamePhase.WaitingForPlayers);
                else if (connection.State == RoomState.Playing && !connection.IsGameReady) SetPhase(SharedGamePhase.LoadFailed);
                else if (connection.IsGameReady && (!started || !RosterMatches()))
                {
                    // 연결 종료를 확인한 참가자의 홀드는 이전 슬롯 기준으로 끊습니다.
                    for (int slot = 0; slot < permissions.PlayerCount; slot++)
                    {
                        int seat = SeatForColor(slot);
                        if (seat >= 0 && seat < roster.Count && !IsStillInRoom(roster[seat]))
                            jump.ReleaseJumpForPlayer(slot);
                    }
                    if (phase.Value != SharedGamePhase.Cleared && phase.Value != SharedGamePhase.Retrying)
                        RestartStage();
                }
            }
            ApplyGameplayState();
        }

        // 기존 Players의 순서를 그대로 사용하며 새로운 참가자 목록 전송 체계를 만들지 않습니다.
        private bool RosterMatches()
        {
            if (roster.Count != connection.Players.Count) return false;
            for (int i = 0; i < roster.Count; i++)
                if (roster[i] != connection.Players[i].ClientId) return false;
            return true;
        }

        private bool IsStillInRoom(ulong clientId)
        {
            foreach (RoomPlayer player in connection.Players)
                if (player.ClientId == clientId) return true;
            return false;
        }

        // 위치·물리·점프·권한을 초기 상태로 되돌리고 현재 참가 인원을 적용합니다.
        private void RestartStage(bool reassign = false)
        {
            bool samePlayers = !reassign && RosterMatches();
            progressSaveFailed = false;
            stageSectionPaused = false;
            SetPhase(SharedGamePhase.Loading);
            roster.Clear();
            foreach (RoomPlayer player in connection.Players) roster.Add(player.ClientId);
            bool assign = Colors.PrepareStage(roster, samePlayers);
            AdvanceInputWindow();
            if (roster.Count < 2)
            {
                SetPhase(SharedGamePhase.WaitingForPlayers);
                return;
            }
            double now = Time.realtimeSinceStartupAsDouble;
            foreach (ulong clientId in roster)
            {
                if (!heartbeats.ContainsKey(clientId)) heartbeats[clientId] = now;
                if (!hostReachable.ContainsKey(clientId)) hostReachable[clientId] = true;
            }
            movement.ResetMovement();
            body.position = initialPosition;
            body.rotation = initialRotation.eulerAngles.z;
            networkTransform.Teleport(initialPosition, initialRotation, initialScale);
            // 같은 팀으로 재시도하는 동안에는 스테이지에서 정한 역할을 유지합니다.
            if (!samePlayers) stageRoleRules?.ResetSelection();
            if (assign)
            {
                started = true;
                SetPhase(SharedGamePhase.AssigningColors);
                return;
            }
            stageRules?.ResetForAttempt();
            if (!permissions.InitializeOnlineGame(ColorCount))
            {
                SetPhase(SharedGamePhase.LoadFailed);
                return;
            }
            started = true;
            attemptSoundPending = true;
            if (stageRoleRules?.NeedsSelection == true) SetPhase(SharedGamePhase.WaitingForStageSetup);
            else SetPhase(AllPlayersResponsive(now) ? SharedGamePhase.Playing : SharedGamePhase.WaitingForConnection);
        }

        // 참가 슬롯은 실제 발신자로 확인하고, 호스트에 먼저 도착한 요청 한 건만 확정합니다.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void SubmitStageSetupRpc(uint window, bool extra, RpcParams rpcParams = default)
        {
            if (!IsServer || stageRoleRules == null || phase.Value != SharedGamePhase.WaitingForStageSetup
                || window != inputWindow.Value || !connection || connection.IsMenuPaused || !connection.IsGameReady || !RosterMatches()) return;
            int slot = Colors.FindColor(roster.IndexOf(rpcParams.Receive.SenderClientId), extra);
            if (slot < 0 || !stageRoleRules.TrySelect(slot) || !permissions.InitializeOnlineGame(ColorCount)) return;
            SetPhase(AllPlayersResponsive(Time.realtimeSinceStartupAsDouble)
                ? SharedGamePhase.Playing : SharedGamePhase.WaitingForConnection);
        }

        // 순서제 스테이지에서 이전 차례에 보낸 입력이 새 블록을 떨어뜨리지 않게 한다.
        internal void BeginStageTurn()
        {
            if (!IsServer || !IsSpawned) return;
            AdvanceInputWindow();
            Colors.ClearPressed();
        }

        // 권한 회복·재시작 전에 보낸 지연 입력을 무효화합니다.
        private void AdvanceInputWindow()
        {
            if (!IsServer || !IsSpawned) return;
            uint next = unchecked(inputWindow.Value + 1);
            inputWindow.Value = next == 0 ? 1 : next;
        }

        // 대기 진입 시 과거 입력을 지우고 서버가 결정한 진행 단계를 동기화합니다.
        private void SetPhase(SharedGamePhase value)
        {
            if (phase.Value == value) return;
            if (value != SharedGamePhase.Playing)
            {
                AdvanceInputWindow();
                Colors.ClearPressed();
            }
            phase.Value = value;
            ApplyGameplayState();
            if (value == SharedGamePhase.Playing) PlayAttemptSound();
        }

        // Only an initialized attempt can announce a start; a network/pause resume cannot.
        private void PlayAttemptSound()
        {
            if (!attemptSoundPending) return;
            attemptSoundPending = false;
            permissions.PlayApprovedEffect(hasPlayedStartSound ? SoundIds.StageRestart : SoundIds.StageStart);
            hasPlayedStartSound = true;
        }

        // 진행 단계 수신 시 각 PC의 물리와 입력 허용 상태를 반영합니다.
        private void OnPhaseChanged(SharedGamePhase previous, SharedGamePhase current)
        {
            ApplyGameplayState();
            StageStateChanged?.Invoke();
        }

        // 서버의 시작 신호와 로컬 연결·인원 정보가 모두 준비된 경우에만 플레이합니다.
        private void ApplyGameplayState()
        {
            bool ready = IsSpawned && !stageSectionPaused && connection && connection.IsInRoom && connection.IsGameReady
                && phase.Value == SharedGamePhase.Playing && IsHostResponsive(Time.realtimeSinceStartupAsDouble)
                && permissions.PlayerCount == ColorCount;
            // 메뉴 정지는 시간만 멈춰 재개할 때 물리의 위치와 속도를 보존합니다.
            if (ready != movementAllowed)
            {
                movementAllowed = ready;
                movement.SetGameplayEnabled(ready && stageJumpInput == null);
            }
            bool enabled = ready && !connection.IsMenuPaused;
            if (enabled == gameplayEnabled) return;
            gameplayEnabled = enabled;
            if (!enabled) Colors.ResetLocalInput();
            jump.SetGameplayEnabled(enabled && stageJumpInput == null && permissions.UsesDefaultJump);
            permissions.SetGameplayEnabled(enabled);
        }

        internal int ColorCount => Colors?.ActiveColorCount ?? 0;
        internal int ExtraPlayerSlot => Colors?.LocalSlot(true) ?? -1;
        internal bool ColorAssignmentEnabled => Colors?.Enabled == true;
        internal string ColorRole(int slot) => (stageRoleRules as IStageColorHints)?.RoleFor((JumpPlayerColor)slot);
        internal int SeatForColor(int slot) => Colors?.SeatForColor(slot) ?? -1;

        internal void ReassignColors()
        {
            if (!IsServer || !ColorAssignmentEnabled || !connection.CanUseHostPauseActions
                || Phase is not (SharedGamePhase.Playing or SharedGamePhase.WaitingForStageSetup or SharedGamePhase.AssigningColors)) return;
            if (connection.TryReleasePauseForHostAction()) RestartStage(true);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void AssignColorRpc(uint window, bool extra, bool start, RpcParams rpcParams = default)
        {
            if (!IsServer || Phase != SharedGamePhase.AssigningColors || window != inputWindow.Value
                || !connection || !connection.IsGameReady || connection.IsMenuPaused || !RosterMatches()) return;
            ulong sender = rpcParams.Receive.SenderClientId;
            if (start)
            {
                if (sender == NetworkManager.ServerClientId && !extra && Colors.Complete)
                    RestartStage();
                return;
            }

            Colors.Claim(roster.IndexOf(sender), extra);
        }

        // 참가자 응답과 참가자 측 호스트 수신 여부를 함께 검사합니다.
        private bool AllPlayersResponsive(double now)
        {
            foreach (var player in connection.Players)
            {
                ulong clientId = player.ClientId;
                if (clientId != NetworkManager.LocalClientId
                    && (!heartbeats.TryGetValue(clientId, out double last) || now - last > connectionWaitSeconds
                        || !hostReachable.TryGetValue(clientId, out bool reachable) || !reachable)) return false;
            }
            return true;
        }

        // 클라이언트도 호스트의 마지막 응답이 오래되면 자신의 입력을 즉시 잠급니다.
        private bool IsHostResponsive(double now) => IsServer || now - lastHostHeartbeat <= connectionWaitSeconds;

        // 로컬 창 포커스를 잃으면 호스트에 떼기를 보내 가변 점프의 누르기 유지를 끝냅니다.
        private void OnApplicationFocus(bool focused)
        {
            if (!focused) Colors?.ResetLocalInput(IsSpawned && NetworkManager.IsConnectedClient);
        }

        // 화면은 직접 만든 Text에 연결할 수 있도록 영어 상태 문구를 제공합니다.
        private string GetStatus()
        {
            if (!connection || !connection.IsInRoom) return "The room connection has ended.";
            if (phase.Value == SharedGamePhase.Playing && !IsHostResponsive(Time.realtimeSinceStartupAsDouble))
                return "Waiting for the host connection to recover...";
            string stageStatus = stageRules?.GetStatus(phase.Value, LocalPlayerSlot);
            if (stageStatus != null) return stageStatus;
            return phase.Value switch
            {
                SharedGamePhase.Playing => "Press Space to jump.",
                SharedGamePhase.AssigningColors => string.Empty,
                SharedGamePhase.WaitingForStageSetup => "Waiting for stage setup.",
                SharedGamePhase.WaitingForConnection => "Waiting for a player connection to recover...",
                SharedGamePhase.WaitingForPlayers => "At least 2 players are required. Gameplay is paused.",
                SharedGamePhase.LoadFailed => "Scene loading did not complete. Gameplay is paused.",
                SharedGamePhase.Disconnected => "The room connection has ended.",
                SharedGamePhase.Retrying => "Retrying the stage...",
                SharedGamePhase.Cleared => progressSaveFailed
                    ? "Stage cleared, but progress could not be saved."
                    : "Stage cleared!",
                _ => "Waiting for all players to load..."
            };
        }

        // 네트워크 오브젝트가 사라질 때 현재 씬의 알림과 입력을 정리합니다.
        public override void OnNetworkDespawn()
        {
            Cleanup();
            StageStateChanged?.Invoke();
            base.OnNetworkDespawn();
        }

        // 파괴 경로에서도 이벤트 참조가 남지 않도록 SDK의 기본 정리와 함께 처리합니다.
        public override void OnDestroy()
        {
            Cleanup();
            base.OnDestroy();
        }

        // 현재 씬의 구독과 입력을 정리하고 물리를 멈춥니다.
        private void Cleanup()
        {
            if (connection) connection.Changed -= OnRoomChanged;
            phase.OnValueChanged -= OnPhaseChanged;
            if (permissions) permissions.PermissionsGranted -= AdvanceInputWindow;
            if (movement && body) movement.SetGameplayEnabled(false);
            if (jump) jump.SetGameplayEnabled(false);
            if (permissions) permissions.SetGameplayEnabled(false);
            gameplayEnabled = false;
            movementAllowed = false;
            menuPauseObserved = false;
            Colors = null;
        }
    }
}
