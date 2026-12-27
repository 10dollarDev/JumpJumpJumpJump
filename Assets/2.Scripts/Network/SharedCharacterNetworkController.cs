using System;
using System.Collections.Generic;
using JumpJumpJumpJump.Audio;
using JumpJumpJumpJump.ChapterC;
using TMPro;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.InputSystem;

namespace JumpJumpJumpJump.Networking
{
    internal interface IStageJumpInput
    {
        bool CanAcceptJump { get; }
        void QueueJumpInput(int slot, bool pressed);
    }

    public enum SharedGamePhase : byte
    {
        Loading, Playing, WaitingForConnection, WaitingForPlayers, LoadFailed, Disconnected,
        Retrying, Cleared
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

        private readonly NetworkVariable<bool> fallRetry = new NetworkVariable<bool>();
        private bool localFallRetry;
        internal bool IsFallRetry => Phase == SharedGamePhase.Retrying
            && (localPlaytest ? localFallRetry : fallRetry.Value);
        private readonly NetworkVariable<SharedGamePhase> phase = new NetworkVariable<SharedGamePhase>(SharedGamePhase.Loading);
        private readonly NetworkVariable<uint> inputWindow = new NetworkVariable<uint>(0);
        private readonly SharedJumpInputGate inputGate = new SharedJumpInputGate();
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
        private Vector3 initialPosition;
        private Quaternion initialRotation;
        private Vector3 initialScale;
        private Vector3? checkpointPosition;
        private bool checkpointMovesRight;
        private double nextHeartbeat;
        private double lastHostHeartbeat;
        private double retryAt;
        private double continueAt = double.PositiveInfinity;
        private bool progressSaveFailed;
        private uint localSequence;
        private bool started;
        private bool gameplayEnabled;
        private bool movementAllowed;
        private bool localPressed;
        private bool menuPauseObserved;
        private bool stageSectionPaused;
        private bool attemptSoundPending, hasPlayedStartSound;
        private ChapterCLocalPlaytest localPlaytest;

        public SharedGamePhase Phase => localPlaytest ? localPlaytest.Phase : phase.Value;
        public int LocalPlayerSlot => connection == null ? -1 : FindLocalSlot();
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
        internal bool IsLocalPlaytest => localPlaytest;
        internal bool HasLocalCheckpoint => localPlaytest && localPlaytest.HasCheckpoint;

        internal void SetStageSectionPaused(bool paused)
        {
            if (!IsSpawned || !IsServer || stageSectionPaused == paused) return;
            stageSectionPaused = paused;
            AdvanceInputWindow();
            inputGate.ClearPressed();
            ApplyGameplayState();
        }

        internal void RestartStageSection(Vector3 position)
        {
            if (!IsSpawned || !IsServer || Phase != SharedGamePhase.Playing) return;
            inputGate.ClearPressed();
            movement.ResetMovement();
            body.position = position;
            networkTransform.Teleport(position, initialRotation, initialScale);
            permissions.ResetForStageRestart(true);
        }

        // 스폰 전에 이동과 권한 처리를 잠가 먼저 로딩한 호스트의 단독 진행을 막습니다.
        private void Awake()
        {
            movement = GetComponent<PlayerMove>();
            jump = GetComponent<PlayerJump>();
            permissions = GetComponent<JumpPermissionManager>();
            networkTransform = GetComponent<NetworkTransform>();
            body = GetComponent<Rigidbody2D>();
            stageJumpInput = GetComponent<IStageJumpInput>();
            localPlaytest = GetComponent<ChapterCLocalPlaytest>();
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
            if (connection) connection.Changed += OnRoomChanged;
            phase.OnValueChanged += OnPhaseChanged;
            if (IsServer) permissions.PermissionsGranted += AdvanceInputWindow;
            lastHostHeartbeat = Time.realtimeSinceStartupAsDouble;
            OnRoomChanged();
            StageStateChanged?.Invoke();
        }

        // 연결 대기 중에도 통신 확인을 계속 보내고, 허용된 동안 본인의 Space만 읽습니다.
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
            if (!gameplayEnabled || !Application.isFocused || Keyboard.current == null) return;
            if (Keyboard.current.spaceKey.wasPressedThisFrame)
            {
                int slot = FindLocalSlot();
                // 호스트가 실제 잔량과 체공 상태를 검사하며 입력을 예약하지 않습니다.
                if (slot >= 0)
                {
                    localPressed = true;
                    LocalJumpPressed?.Invoke();
                    SendLocalInput(true);
                }
            }
            if (Keyboard.current.spaceKey.wasReleasedThisFrame && localPressed)
            {
                localPressed = false;
                SendLocalInput(false);
            }
        }

        // 각 PC의 누르기·떼기와 순번을 같은 호스트 처리 경로로 보냅니다.
        private void SendLocalInput(bool pressed)
            => SubmitJumpInputRpc(++localSequence, inputWindow.Value, pressed);

        // 낙사와 가시가 같은 호스트 재시도 경로를 사용합니다.
        public bool TryFailStage() => TryFailStage(null);

        internal bool TryFailStage(string causeSound)
        {
            if (localPlaytest)
            {
                if (!localPlaytest.Resolve(false, retryDelaySeconds)) return false;
                localFallRetry = causeSound == SoundIds.Fall;
            }
            else
            {
                if (!CanResolveStage()) return false;
                BeginRetry(causeSound == SoundIds.Fall);
            }
            if (!string.IsNullOrEmpty(causeSound)) permissions.PlayApprovedEffect(causeSound);
            permissions.PlayApprovedEffect(SoundIds.StageFail);
            return true;
        }

        public bool TryClearStage()
        {
            if (localPlaytest)
            {
                if (!localPlaytest.Resolve(true, 0)) return false;
                permissions.PlayApprovedEffect(SoundIds.StageClear);
                return true;
            }
            if (!CanResolveStage()) return false;
            SetPhase(SharedGamePhase.Cleared);
            RecordStageClearRpc(connection.ActiveStageId ?? string.Empty);
            continueAt = Time.timeAsDouble + clearTransitionDelaySeconds;
            permissions.PlayApprovedEffect(SoundIds.StageClear);
            return true;
        }

        internal bool TrySetCheckpoint(Vector3 position, bool movingRight)
        {
            if (localPlaytest) return localPlaytest.SaveCheckpoint(position, movingRight);
            if (!CanResolveStage()) return false;
            checkpointPosition = position;
            checkpointMovesRight = movingRight;
            return true;
        }

        private bool CanResolveStage()
            => IsSpawned && IsServer && gameplayEnabled && phase.Value == SharedGamePhase.Playing;

        internal void InitializeLocalPlaytest(int players)
        {
            if (stageJumpInput == null)
            {
                body.bodyType = RigidbodyType2D.Dynamic;
                movement.SetSoloTestMode(true);
            }
            jump.EnableLocalPlaytest();
            permissions.InitializeLocalPlaytest(players);
        }

        internal void ResetLocalPlaytest(Vector3? checkpoint, bool movingRight)
        {
            localFallRetry = false;
            movement.ResetMovement(checkpoint.HasValue ? movingRight : null);
            transform.SetPositionAndRotation(checkpoint ?? initialPosition, initialRotation);
            body.position = checkpoint ?? initialPosition;
            body.rotation = initialRotation.eulerAngles.z;
            permissions.ResetForStageRestart();
            attemptSoundPending = true;
        }

        internal void RefreshLocalPlaytest()
        {
            gameplayEnabled = Phase == SharedGamePhase.Playing;
            bool physicsEnabled = gameplayEnabled && stageJumpInput == null;
            movement.SetGameplayEnabled(physicsEnabled);
            jump.SetGameplayEnabled(physicsEnabled);
            permissions.SetGameplayEnabled(gameplayEnabled);
            if (gameplayEnabled) PlayAttemptSound();
            if (statusText) statusText.text = Phase switch
            {
                SharedGamePhase.Cleared => "Cleared | R restart",
                SharedGamePhase.Retrying => "Retrying...",
                _ => "Local test | Space jump | R restart"
            };
            StageStateChanged?.Invoke();
        }

        internal bool SendLocalPlaytestJump(int slot, bool pressed)
        {
            if (!gameplayEnabled) return false;
            if (stageJumpInput != null)
            {
                stageJumpInput.QueueJumpInput(slot, pressed);
                return true;
            }
            if (pressed) return permissions.TryUsePermission(slot);
            jump.ReleaseJumpForPlayer(slot);
            return true;
        }

        // 클라이언트가 주장한 슬롯 대신 NGO가 제공하는 실제 발신자 ID를 검사합니다.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void SubmitJumpInputRpc(uint sequence, uint window, bool pressed, RpcParams rpcParams = default)
        {
            if (!IsServer || !gameplayEnabled || phase.Value != SharedGamePhase.Playing || !connection || !connection.IsGameReady
                || !AllPlayersResponsive(Time.realtimeSinceStartupAsDouble)) return;
            if (!inputGate.TryAccept(rpcParams.Receive.SenderClientId, sequence, window,
                inputWindow.Value, pressed, out int slot)) return;
            if (stageJumpInput != null) stageJumpInput.QueueJumpInput(slot, pressed);
            else if (pressed) permissions.TryUsePermission(slot);
            else jump.ReleaseJumpForPlayer(slot);
        }

        // R로 요청하는 수동 재시작은 호스트에서만 실행합니다.
        public void RequestRetry()
        {
            if (CanRetryStage) BeginRetry();
        }

        // 호스트에서 공유 캐릭터가 위험물이나 골에 닿았을 때만 진행 상태를 확정합니다.
        internal bool AcceptsStageTrigger(Collider2D other) => !jump || jump.AcceptsStageTrigger(other);

        public void ResolveStageTrigger(bool reachedGoal)
        {
            if (reachedGoal) TryClearStage();
            else TryFailStage();
        }

        // 호스트가 확정한 스테이지 ID를 그 판의 각 PC에서 자기 진행도에 기록합니다.
        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void RecordStageClearRpc(string stageId)
        {
            if (IsSpawned && connection && connection.IsInSessionScene)
                progressSaveFailed = !connection.TryRecordLocalClear(stageId);
        }

        private void BeginRetry(bool fell = false)
        {
            fallRetry.Value = fell;
            retryAt = Time.timeAsDouble + retryDelaySeconds;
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
                inputGate.ClearPressed();
            }
            if (IsServer)
            {
                if (!connection || !connection.IsInRoom) SetPhase(SharedGamePhase.Disconnected);
                else if (connection.State == RoomState.Playing && !connection.IsGameReady) SetPhase(SharedGamePhase.LoadFailed);
                else if (connection.IsGameReady && (!started || !RosterMatches()))
                {
                    // 연결 종료를 확인한 참가자의 홀드는 이전 슬롯 기준으로 끊습니다.
                    for (int slot = 0; slot < roster.Count; slot++)
                        if (!IsStillInRoom(roster[slot])) jump.ReleaseJumpForPlayer(slot);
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
        private void RestartStage()
        {
            bool resumeCheckpoint = phase.Value == SharedGamePhase.Retrying && checkpointPosition.HasValue;
            if (!resumeCheckpoint) checkpointPosition = null;
            Vector3 restartPosition = checkpointPosition ?? initialPosition;
            progressSaveFailed = false;
            stageSectionPaused = false;
            SetPhase(SharedGamePhase.Loading);
            roster.Clear();
            foreach (RoomPlayer player in connection.Players) roster.Add(player.ClientId);
            inputGate.SetPlayers(roster);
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
            movement.ResetMovement(resumeCheckpoint ? checkpointMovesRight : null);
            body.position = restartPosition;
            body.rotation = initialRotation.eulerAngles.z;
            networkTransform.Teleport(restartPosition, initialRotation, initialScale);
            if (!permissions.InitializeOnlineGame(roster.Count))
            {
                SetPhase(SharedGamePhase.LoadFailed);
                return;
            }
            started = true;
            attemptSoundPending = true;
            SetPhase(AllPlayersResponsive(now) ? SharedGamePhase.Playing : SharedGamePhase.WaitingForConnection);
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
                inputGate.ClearPressed();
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
                && permissions.PlayerCount == connection.Players.Count;
            // 메뉴 정지는 시간만 멈춰 재개할 때 물리의 위치와 속도를 보존합니다.
            if (ready != movementAllowed)
            {
                movementAllowed = ready;
                movement.SetGameplayEnabled(ready && stageJumpInput == null);
            }
            bool enabled = ready && !connection.IsMenuPaused;
            if (enabled == gameplayEnabled) return;
            gameplayEnabled = enabled;
            if (!enabled) localPressed = false;
            jump.SetGameplayEnabled(enabled && stageJumpInput == null);
            permissions.SetGameplayEnabled(enabled);
        }

        // 현재 PC의 슬롯은 이미 유지되는 방 참가자 목록에서 찾습니다.
        private int FindLocalSlot()
        {
            for (int i = 0; i < connection.Players.Count; i++)
                if (connection.Players[i].IsLocal) return i;
            return -1;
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
            if (focused || !localPressed) return;
            localPressed = false;
            if (IsSpawned && NetworkManager.IsConnectedClient) SendLocalInput(false);
        }

        // 화면은 직접 만든 Text에 연결할 수 있도록 영어 상태 문구를 제공합니다.
        private string GetStatus()
        {
            if (!connection || !connection.IsInRoom) return "The room connection has ended.";
            if (phase.Value == SharedGamePhase.Playing && !IsHostResponsive(Time.realtimeSinceStartupAsDouble))
                return "Waiting for the host connection to recover...";
            return phase.Value switch
            {
                SharedGamePhase.Playing => "Press Space to jump.",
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
            localPressed = false;
        }
    }
}
