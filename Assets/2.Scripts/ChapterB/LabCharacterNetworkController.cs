using System.Collections.Generic;
using JumpJumpJumpJump.Networking;
using JumpJumpJumpJump.Audio;
using TMPro;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.InputSystem;

namespace JumpJumpJumpJump.ChapterB
{
    public enum LabGamePhase : byte
    {
        Loading, Playing, WaitingForConnection, WaitingForPlayers, LoadFailed, Disconnected,
        Retrying, Cleared, WaitingForStageSetup
    }

    // 기존 방 정보와 팀원의 이동·권한 기능을 연결하며 점프 누르기·떼기를 호스트에 전달합니다.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkObject), typeof(PlayerMove), typeof(LabJumpPermissionManager))]
    public sealed class LabCharacterNetworkController : NetworkBehaviour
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
        internal bool IsFallRetry => Phase == LabGamePhase.Retrying
            && fallRetry.Value;
        private readonly NetworkVariable<LabGamePhase> phase = new NetworkVariable<LabGamePhase>(LabGamePhase.Loading);
        private readonly NetworkVariable<uint> inputWindow = new NetworkVariable<uint>(0);
        private readonly SharedJumpInputGate inputGate = new SharedJumpInputGate();
        private readonly List<ulong> roster = new List<ulong>();
        private readonly Dictionary<ulong, double> heartbeats = new Dictionary<ulong, double>();
        private readonly Dictionary<ulong, bool> hostReachable = new Dictionary<ulong, bool>();
        private RoomConnection connection;
        private PlayerMove movement;
        private PlayerJump jump;
        private LabJumpPermissionManager permissions;
        private NetworkTransform networkTransform;
        private Rigidbody2D body;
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
        private bool localPressed;
        private bool menuPauseObserved;
        private bool attemptSoundPending, hasPlayedStartSound;

        public LabGamePhase Phase => phase.Value;
        public int LocalPlayerSlot => connection == null ? -1 : FindLocalSlot();
        public string Status => GetStatus();
        internal bool GameplayEnabled => gameplayEnabled;
        private bool CanRetryStageCore => IsSpawned && IsServer && connection
            && connection.IsGameReady && connection.Players.Count >= 2
            && (phase.Value == LabGamePhase.Playing || phase.Value == LabGamePhase.Cleared);
        public bool CanRetryStage => CanRetryStageCore && !connection.IsMenuPaused;
        internal bool CanRetryStageFromPause => CanRetryStageCore && connection.CanUseHostPauseActions;

        // 스폰 전에 이동과 권한 처리를 잠가 먼저 로딩한 호스트의 단독 진행을 막습니다.
        private void Awake()
        {
            movement = GetComponent<PlayerMove>();
            jump = GetComponent<PlayerJump>();
            permissions = GetComponent<LabJumpPermissionManager>();
            networkTransform = GetComponent<NetworkTransform>();
            body = GetComponent<Rigidbody2D>();
            stageRules = GetComponent<IStageRules>();
            stageRoleRules = GetComponent<IStageRoleRules>();
            initialPosition = transform.position;
            initialRotation = transform.rotation;
            initialScale = transform.localScale;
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
                if (phase.Value == LabGamePhase.Retrying && Time.timeAsDouble >= retryAt)
                    RestartStage();
                else if (phase.Value == LabGamePhase.Cleared && Time.timeAsDouble >= continueAt
                    && connection.CanReturnToStageSelection && AllPlayersResponsive(now))
                {
                    continueAt = double.PositiveInfinity;
                    connection.ContinueAfterStageClear();
                }
                else if (phase.Value == LabGamePhase.Playing || phase.Value == LabGamePhase.WaitingForConnection)
                    SetPhase(AllPlayersResponsive(now) ? LabGamePhase.Playing : LabGamePhase.WaitingForConnection);
            }

            ApplyGameplayState();
            if (statusText) statusText.text = Status;
            Keyboard keyboard = Keyboard.current;
            if (!Application.isFocused || keyboard == null) return;
            if (phase.Value == LabGamePhase.WaitingForStageSetup)
            {
                if (keyboard.spaceKey.wasPressedThisFrame && connection && !connection.IsMenuPaused && connection.IsGameReady && LocalPlayerSlot >= 0)
                    SubmitStageSetupRpc(inputWindow.Value);
                return;
            }
            if (!gameplayEnabled) return;
            if (keyboard.spaceKey.wasPressedThisFrame)
            {
                int slot = FindLocalSlot();
                // 호스트가 실제 잔량과 체공 상태를 검사하며 입력을 예약하지 않습니다.
                if (slot >= 0)
                {
                    localPressed = true;
                    SendLocalInput(true);
                }
            }
            if (keyboard.spaceKey.wasReleasedThisFrame && localPressed)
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
            if (!CanResolveStage()) return false;
            BeginRetry(causeSound == SoundIds.Fall);
            if (!string.IsNullOrEmpty(causeSound)) permissions.PlayApprovedEffect(causeSound);
            permissions.PlayApprovedEffect(SoundIds.StageFail);
            return true;
        }

        public bool TryClearStage()
        {
            if (!CanResolveStage()) return false;
            SetPhase(LabGamePhase.Cleared);
            RecordStageClearRpc(connection.ActiveStageId ?? string.Empty);
            continueAt = Time.timeAsDouble + clearTransitionDelaySeconds;
            permissions.PlayApprovedEffect(SoundIds.StageClear);
            return true;
        }

        private bool CanResolveStage()
            => IsSpawned && IsServer && gameplayEnabled && phase.Value == LabGamePhase.Playing;

        // 클라이언트가 주장한 슬롯 대신 NGO가 제공하는 실제 발신자 ID를 검사합니다.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void SubmitJumpInputRpc(uint sequence, uint window, bool pressed, RpcParams rpcParams = default)
        {
            if (!IsServer || !gameplayEnabled || phase.Value != LabGamePhase.Playing || !connection || !connection.IsGameReady
                || !AllPlayersResponsive(Time.realtimeSinceStartupAsDouble)) return;
            if (!inputGate.TryAccept(rpcParams.Receive.SenderClientId, sequence, window,
                inputWindow.Value, pressed, out int slot)) return;
            if (pressed)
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
            SetPhase(LabGamePhase.Retrying);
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
                if (!connection || !connection.IsInRoom) SetPhase(LabGamePhase.Disconnected);
                else if (connection.State == RoomState.Playing && !connection.IsGameReady) SetPhase(LabGamePhase.LoadFailed);
                else if (connection.IsGameReady && (!started || !RosterMatches()))
                {
                    // 연결 종료를 확인한 참가자의 홀드는 이전 슬롯 기준으로 끊습니다.
                    for (int slot = 0; slot < roster.Count; slot++)
                        if (!IsStillInRoom(roster[slot])) jump.ReleaseJumpForPlayer(slot);
                    if (phase.Value != LabGamePhase.Cleared && phase.Value != LabGamePhase.Retrying)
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
            bool samePlayers = stageRoleRules != null && RosterMatches();
            progressSaveFailed = false;
            SetPhase(LabGamePhase.Loading);
            roster.Clear();
            foreach (RoomPlayer player in connection.Players) roster.Add(player.ClientId);
            inputGate.SetPlayers(roster);
            AdvanceInputWindow();
            if (roster.Count < 2)
            {
                SetPhase(LabGamePhase.WaitingForPlayers);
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
            stageRules?.ResetForAttempt();
            if (!permissions.InitializeOnlineGame(roster.Count))
            {
                SetPhase(LabGamePhase.LoadFailed);
                return;
            }
            started = true;
            attemptSoundPending = true;
            if (stageRoleRules?.NeedsSelection == true) SetPhase(LabGamePhase.WaitingForStageSetup);
            else SetPhase(AllPlayersResponsive(now) ? LabGamePhase.Playing : LabGamePhase.WaitingForConnection);
        }

        // 참가 슬롯은 실제 발신자로 확인하고, 호스트에 먼저 도착한 요청 한 건만 확정합니다.
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void SubmitStageSetupRpc(uint window, RpcParams rpcParams = default)
        {
            if (!IsServer || stageRoleRules == null || phase.Value != LabGamePhase.WaitingForStageSetup
                || window != inputWindow.Value || !connection || connection.IsMenuPaused || !connection.IsGameReady || !RosterMatches()) return;
            int slot = roster.IndexOf(rpcParams.Receive.SenderClientId);
            if (slot < 0 || !stageRoleRules.TrySelect(slot) || !permissions.InitializeOnlineGame(roster.Count)) return;
            SetPhase(AllPlayersResponsive(Time.realtimeSinceStartupAsDouble)
                ? LabGamePhase.Playing : LabGamePhase.WaitingForConnection);
        }

        // 권한 회복·재시작 전에 보낸 지연 입력을 무효화합니다.
        private void AdvanceInputWindow()
        {
            if (!IsServer || !IsSpawned) return;
            uint next = unchecked(inputWindow.Value + 1);
            inputWindow.Value = next == 0 ? 1 : next;
        }

        // 대기 진입 시 과거 입력을 지우고 서버가 결정한 진행 단계를 동기화합니다.
        private void SetPhase(LabGamePhase value)
        {
            if (phase.Value == value) return;
            if (value != LabGamePhase.Playing)
            {
                AdvanceInputWindow();
                inputGate.ClearPressed();
            }
            phase.Value = value;
            ApplyGameplayState();
            if (value == LabGamePhase.Playing && attemptSoundPending)
            {
                attemptSoundPending = false;
                permissions.PlayApprovedEffect(hasPlayedStartSound ? SoundIds.StageRestart : SoundIds.StageStart);
                hasPlayedStartSound = true;
            }
        }

        // 진행 단계 수신 시 각 PC의 물리와 입력 허용 상태를 반영합니다.
        private void OnPhaseChanged(LabGamePhase previous, LabGamePhase current)
        {
            ApplyGameplayState();
        }

        // 서버의 시작 신호와 로컬 연결·인원 정보가 모두 준비된 경우에만 플레이합니다.
        private void ApplyGameplayState()
        {
            bool ready = IsSpawned && connection && connection.IsInRoom && connection.IsGameReady
                && phase.Value == LabGamePhase.Playing && IsHostResponsive(Time.realtimeSinceStartupAsDouble)
                && permissions.PlayerCount == connection.Players.Count;
            // 메뉴를 열어도 핀볼 등 스테이지에서 관리하는 물리 속도를 덮어쓰지 않습니다.
            if (ready != movementAllowed)
            {
                movementAllowed = ready;
                movement.SetGameplayEnabled(ready);
            }
            bool enabled = ready && !connection.IsMenuPaused;
            if (enabled == gameplayEnabled) return;
            gameplayEnabled = enabled;
            if (!enabled) localPressed = false;
            jump.SetGameplayEnabled(enabled && permissions.UsesDefaultJump);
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
            if (phase.Value == LabGamePhase.Playing && !IsHostResponsive(Time.realtimeSinceStartupAsDouble))
                return "Waiting for the host connection to recover...";
            string stageStatus = stageRules?.GetStatus(phase.Value, LocalPlayerSlot);
            if (stageStatus != null) return stageStatus;
            return phase.Value switch
            {
                LabGamePhase.Playing => "Press Space to jump.",
                LabGamePhase.WaitingForStageSetup => "Waiting for stage setup.",
                LabGamePhase.WaitingForConnection => "Waiting for a player connection to recover...",
                LabGamePhase.WaitingForPlayers => "At least 2 players are required. Gameplay is paused.",
                LabGamePhase.LoadFailed => "Scene loading did not complete. Gameplay is paused.",
                LabGamePhase.Disconnected => "The room connection has ended.",
                LabGamePhase.Retrying => "Retrying the stage...",
                LabGamePhase.Cleared => progressSaveFailed
                    ? "Stage cleared, but progress could not be saved."
                    : "Stage cleared!",
                _ => "Waiting for all players to load..."
            };
        }

        // 네트워크 오브젝트가 사라질 때 현재 씬의 알림과 입력을 정리합니다.
        public override void OnNetworkDespawn()
        {
            Cleanup();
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
