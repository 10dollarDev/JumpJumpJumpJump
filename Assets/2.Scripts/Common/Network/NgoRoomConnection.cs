using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Netcode.Transports;
using Steamworks;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using JumpJumpJumpJump.UI;
#if JJJJ_DIRECT_TEST
using System.Net;
using System.Net.Sockets;
using Unity.Netcode.Transports.UTP;
using UnityEngine.Networking;
#endif

namespace JumpJumpJumpJump.Networking
{
    // Steam과 개발용 직접 연결에 동일한 방 상태, 승인, 씬 전환을 적용합니다.
    [RequireComponent(typeof(NetworkManager))]
    public sealed class NgoRoomConnection : RoomConnection
    {
        private const int MaxPlayers = 4;
        private const string SteamRosterMessage = "Room.SteamRoster";
        private const string PauseRequestMessage = "Room.MenuPauseRequest";
        private const string ColorOptionMessage = "Room.ColorOption";
        private const string PauseStateMessage = "Room.MenuPauseState";
        private const ulong NoPauseOwner = ulong.MaxValue;
#if JJJJ_DIRECT_TEST
        private const ushort DefaultPort = 7777;
        [SerializeField, Tooltip("개발 중 Steam 대신 로컬 또는 IP 직접 연결을 사용")]
        private bool useDirectIpForTesting;
        [SerializeField, Range(1, 65535), Tooltip("호스트가 사용할 UDP 포트")]
        private int hostPort = DefaultPort;
        private UnityTransport directTransport;
        private UnityWebRequest publicIpRequest;
#endif
        [SerializeField, Tooltip("호스트만 남았을 때 돌아갈 Scene List의 로비 씬 이름")]
        private string lobbySceneName = "01_Room";
        [SerializeField, Tooltip("전원이 챕터와 스테이지를 선택할 Scene List의 씬 이름")]
        private string stageSelectionSceneName = "02_StageSelect";
        private readonly HashSet<ulong> admittedClients = new HashSet<ulong>();
        private readonly HashSet<ulong> connectedPlayers = new HashSet<ulong>();
        private readonly Dictionary<ulong, ulong> playerSteamIds = new Dictionary<ulong, ulong>();
        private NetworkManager manager;
        private SteamNetworkingSocketsTransport steamTransport;
        private SteamRoomLobby steamLobby;
        private Callback<PersonaStateChange_t> personaChanged;
        private ulong localSteamId;
        private NetworkSceneManager networkScenes;
        private string loadingSceneName;
        private bool lobbyReturnPending;
        private bool fullTeamStage;
        internal override bool NeedsTeamRegroup => fullTeamStage && State == RoomState.Playing
            && manager && manager.IsHost && connectedPlayers.Count < MaxPlayers;
        private bool destroyed;
        private bool stopping;
        private string connectionError;
        // 이전 연결 흐름의 비동기 결과를 무효화하는 현재 세대 번호입니다.
        private int roomVersion;

        public override string JoinInputHint => UsesDirectIp ? "Host IPv4:port" : "Room code";
        public override bool UsesRoomCode => !UsesDirectIp;
        public override bool CanInviteFriends => UsesRoomCode && steamLobby?.IsInLobby == true &&
            (State == RoomState.Hosting && IsLocalHost && steamLobby.IsOpen && admittedClients.Count < MaxPlayers
             || State == RoomState.Joined && Players.Count < MaxPlayers);
        protected override string IdleStatus => UsesDirectIp ? base.IdleStatus
            : "Create a room or enter a room code to join.";

        private bool UsesDirectIp
        {
            get
            {
#if JJJJ_DIRECT_TEST
                return useDirectIpForTesting;
#else
                return false;
#endif
            }
        }

        private bool CanLoadRoomScene => !destroyed && !stopping && manager && manager.IsHost
            && manager.IsListening && !manager.ShutdownInProgress && networkScenes != null;

        // 승인 후 아직 입장 완료 전인 참가자가 있으면 선택 화면 진입을 잠시 기다립니다.
        public override bool CanOpenStageSelection => base.CanOpenStageSelection && CanLoadRoomScene
            && admittedClients.IsSubsetOf(connectedPlayers);
        public override bool CanStartGame => base.CanStartGame && CanLoadRoomScene;
        public override bool CanReturnToStageSelection => base.CanReturnToStageSelection && CanLoadRoomScene;
        public override bool CanReturnToLobby => base.CanReturnToLobby && CanLoadRoomScene;

        internal override bool CanUseHostPauseActions => base.CanUseHostPauseActions && CanUseMenuPause && manager.IsHost;
        internal override bool CanReturnToStageSelectionFromPause => CanUseHostPauseActions && CanLoadRoomScene
            && Catalog && IsStageUnlocked(Catalog.FirstStageId)
            && !string.IsNullOrWhiteSpace(stageSelectionSceneName)
            && ResolveSceneLoadingState(stageSelectionSceneName.Trim()) == RoomState.LoadingStageSelection
            && Application.CanStreamedLevelBeLoaded(stageSelectionSceneName.Trim())
            && !SceneManager.GetSceneByName(stageSelectionSceneName.Trim()).isLoaded;

        // Only a host stage action may release another player's pause. Normal Resume still requires the owner.
        internal override bool TryReleasePauseForHostAction()
        {
            if (!CanUseHostPauseActions || !MenuPauseOwner.HasValue) return false;
            AcceptMenuPause(MenuPauseOwner.Value, false);
            return !IsMenuPaused;
        }

        // 실패 상태로 바뀌었더라도 NGO의 종료가 끝나기 전에는 새 접속을 허용하지 않습니다.
        public override bool IsNetworkStopped => !manager || !(manager.IsListening || manager.ShutdownInProgress
            || manager.IsServer || manager.IsClient);

        // 네트워크 컴포넌트를 확보하고 연결 설정과 SDK 알림 함수를 등록합니다.
        private void Awake()
        {
            manager = GetComponent<NetworkManager>();
            manager.NetworkConfig.ConnectionApproval = true;
            // 양쪽 모두 네트워크 시작 전에 켜야 연결 설정과 씬 동기화가 일치합니다.
            manager.NetworkConfig.EnableSceneManagement = true;
            manager.ConnectionApprovalCallback = ApproveConnection;
            manager.OnClientDisconnectCallback += OnDisconnected;
            manager.OnConnectionEvent += OnConnectionChanged;
            manager.OnTransportFailure += OnTransportFailure;
            manager.OnClientStopped += OnStopped;
            manager.OnServerStopped += OnStopped;
            Changed += SyncGuestJoin;
        }

        private void SyncGuestJoin()
        {
            steamLobby?.UpdateGuestJoin(State == RoomState.Joined && Players.Count < MaxPlayers);
        }

        private void Start()
        {
            // 타이틀에서도 Steam을 시작해야 방에 들어가기 전에 초대 콜백을 받을 수 있습니다.
            if (UsesRoomCode) SteamClientRuntime.TryGetLocalSteamId(out _, out _);
        }

        // 씬과 연결 알림이 처리된 뒤 호스트만 남았는지 확인하고 새 씬을 요청합니다.
        private void Update()
        {
            if (UsesRoomCode && SteamClientRuntime.TryTakeInvitation(out CSteamID invitedLobby)
                && steamLobby?.Matches(invitedLobby) != true)
            {
                if (!IsBusy && !IsInRoom && IsNetworkStopped) _ = ConnectAsync(null, invitedLobby);
                else if (State == RoomState.Hosting || State == RoomState.Joined)
                    SetState(State, "Leave the current room before accepting another Steam invite.", ConnectionInfo, playErrorSound: true);
            }
            if (!lobbyReturnPending) return;
            lobbyReturnPending = false;
            if (!CanLoadRoomScene || !CanAutoReturnToLobby || (connectedPlayers.Count != 1 && !NeedsTeamRegroup)
                || !connectedPlayers.Contains(manager.LocalClientId)) return;
            LoadRoomScene(lobbySceneName, RoomState.ReturningToLobby);
        }

        private bool CanAutoReturnToLobby => State == RoomState.Playing || State == RoomState.SelectingStage
            || State == RoomState.StageSelectionFailed;

        // 접속 대상 없이 공통 연결 함수를 호출해 호스트로 방을 엽니다.
        public override Task CreateRoomAsync() => ConnectAsync(null);

        // 현재 연결 방식에서 받을 수 있는 주소로 호스트 참가를 요청합니다.
        public override Task JoinRoomAsync(string connectionInfo)
        {
            if (IsBusy || IsInRoom || destroyed) return Task.CompletedTask;
            return ConnectAsync(connectionInfo ?? string.Empty);
        }

        public override bool TryOpenInviteDialog(out string error)
        {
            if (!CanInviteFriends) return base.TryOpenInviteDialog(out error);
            if (!steamLobby.CanSendInvites)
            {
                error = "Check your Steam connection or share the room code.";
                return false;
            }
            // Steam can report an enabled overlay even when its invite page fails to render.
            SteamFriendInvitePanel.Open(this, steamLobby);
            error = null;
            return true;
        }

        // 호스트 또는 참가자를 시작하고 실제 연결 완료를 기다리며 실패를 정리합니다.
        private async Task ConnectAsync(string target, CSteamID invitation = default)
        {
            if (IsBusy || IsInRoom || destroyed) return;
            if (!IsNetworkStopped)
            {
                SetState(RoomState.Failed, "Please wait for the previous connection to close.");
                return;
            }

            bool isHost = target == null && !SteamRoomLobby.IsLobbyId(invitation);
            int version = ++roomVersion;
#if JJJJ_DIRECT_TEST
            CancelPublicIpLookup();
#endif
            SetState(RoomState.Connecting, "Connecting...");
            connectionError = null;
            admittedClients.Clear();
            connectedPlayers.Clear();
            SetPlayers(Array.Empty<RoomPlayer>());
            try
            {
                string connectionInfo = string.Empty;
                string hostStatus = "Steam room created. Copy the room code or invite a friend.";
#if JJJJ_DIRECT_TEST
                if (UsesDirectIp)
                {
                    if (!TryPrepareDirectTransport(target, out connectionInfo, out hostStatus, out string error))
                        throw new SteamRoomLobby.RequestException(error);
                }
                else
#endif
                {
                    if (!SteamClientRuntime.TryGetLocalSteamId(out ulong localId, out string error))
                        throw new SteamRoomLobby.RequestException(error);
                    steamLobby = new SteamRoomLobby();
                    ulong hostId = 0;
                    if (!isHost) (hostId, connectionInfo) = await steamLobby.JoinAsync(target, invitation, localId);
                    if (destroyed || version != roomVersion) return;
                    PrepareSteamTransport(localId, hostId);
                }

                bool started = isHost ? manager.StartHost() : manager.StartClient();
                if (!started) throw new InvalidOperationException("네트워크를 시작하지 못했습니다.");
                if (isHost) manager.CustomMessagingManager.RegisterNamedMessageHandler(PauseRequestMessage, ReceivePauseRequest);
                else
                {
                    manager.CustomMessagingManager.RegisterNamedMessageHandler(PauseStateMessage, ReceivePauseState);
                    manager.CustomMessagingManager.RegisterNamedMessageHandler(ColorOptionMessage, ReceiveColorOption);
                }
                if (localSteamId != 0)
                {
                    personaChanged = Callback<PersonaStateChange_t>.Create(OnPersonaChanged);
                    if (!isHost) manager.CustomMessagingManager.RegisterNamedMessageHandler(SteamRosterMessage, ReceiveSteamRoster);
                }
                networkScenes = manager.SceneManager;
                networkScenes.OnSceneEvent += OnSceneEvent;
                await WaitForConnectionAsync(isHost);
                if (destroyed || version != roomVersion) return;
                if (isHost && steamLobby != null)
                {
                    connectionInfo = await steamLobby.CreateAsync(localSteamId, MaxPlayers);
                    if (destroyed || version != roomVersion) return;
                    if (connectionError != null || !manager.IsListening || !steamLobby.SetJoinable(true, admittedClients.Count < MaxPlayers))
                        throw new SteamRoomLobby.RequestException("Unable to open the Steam room. Please try again.");
                }
                SetState(isHost ? RoomState.Hosting : RoomState.Joined,
                    isHost ? hostStatus : "Joined the room.", connectionInfo);
#if JJJJ_DIRECT_TEST
                if (isHost && UsesDirectIp)
                    await ResolvePublicConnectionInfoAsync(version, directTransport.ConnectionData.Port);
#endif
            }
            catch (Exception exception)
            {
                if (destroyed || version != roomVersion) return;
                bool stopped = await StopNetworkAsync();
                if (destroyed) return;
                SetState(RoomState.Failed, !stopped ? "Disconnecting is taking longer than expected. Please try again shortly."
                    : connectionError ?? (exception as SteamRoomLobby.RequestException)?.Message ?? (UsesDirectIp
                        ? "Connection failed. Check the host address, port forwarding, and firewall."
                        : "Steam connection failed. Check that the host's room is open and both players are online."));
                // 자세한 오류는 에디터와 개발 빌드에만 기록합니다.
                _ = exception;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (exception is not SteamRoomLobby.RequestException) Debug.LogException(exception, this);
#endif
            }
        }

        // Steam을 초기화한 뒤 매 세션에 새 Transport를 사용해 이전 연결 이벤트와 분리합니다.
        private void PrepareSteamTransport(ulong localId, ulong hostId)
        {
            localSteamId = localId;
            steamTransport = gameObject.AddComponent<SteamNetworkingSocketsTransport>();
            steamTransport.ConnectToSteamID = hostId;
            manager.NetworkConfig.NetworkTransport = steamTransport;
            LoadProgressProfile(localId.ToString(CultureInfo.InvariantCulture));
        }

#if JJJJ_DIRECT_TEST
        // 개발용 UDP Transport를 준비하고 호스트 포트 또는 참가 주소를 적용합니다.
        private bool TryPrepareDirectTransport(string value, out string connectionInfo, out string hostStatus, out string error)
        {
            connectionInfo = string.Empty;
            hostStatus = $"Room created. Port: {hostPort}. Checking public IP...";
            error = null;
            IPEndPoint target = null;
            if (value == null && (hostPort < 1 || hostPort > 65535))
            {
                error = "Host port must be between 1 and 65535.";
                return false;
            }
            if (value != null && !TryParseAddress(value, out target))
            {
                error = "Enter an IPv4 address and port, e.g. 127.0.0.1:7777.";
                return false;
            }

            if (!directTransport && !TryGetComponent(out directTransport))
            {
                directTransport = gameObject.AddComponent<UnityTransport>();
                directTransport.HeartbeatTimeoutMS = 500;
                directTransport.MaxConnectAttempts = 60;
                directTransport.DisconnectTimeoutMS = 30000;
            }
            directTransport.UseWebSockets = false;
            directTransport.UseEncryption = false;
            var data = directTransport.ConnectionData;
            data.ClientBindPort = 0;
            directTransport.ConnectionData = data;
            // 호스트는 모든 IPv4 인터페이스에서 수신하고 명시한 설정을 실행 인자보다 우선합니다.
            directTransport.SetConnectionData(true, target?.Address.ToString() ?? "127.0.0.1",
                (ushort)(target?.Port ?? hostPort), "0.0.0.0");
            manager.NetworkConfig.NetworkTransport = directTransport;
            LoadProgressProfile("DirectTest");
            connectionInfo = target?.ToString() ?? string.Empty;
            return true;
        }

        // 열린 호스트의 공인 IPv4를 조회해 접속 주소를 표시하며 조회 실패 시 방은 유지합니다.
        private async Task ResolvePublicConnectionInfoAsync(int version, ushort port)
        {
            if (!IsCurrentHost(version)) return;
            // IPv4 전용 ipify API를 사용하며 게임 데이터나 별도 인증 정보를 전송하지 않습니다.
            using var request = UnityWebRequest.Get("https://api.ipify.org");
            publicIpRequest = request;
            request.timeout = 8;
            request.redirectLimit = 0;
            try
            {
                var operation = request.SendWebRequest();
                double deadline = Time.realtimeSinceStartupAsDouble + 8;
                while (!operation.isDone)
                {
                    if (!IsCurrentHost(version)) { request.Abort(); return; }
                    if (Time.realtimeSinceStartupAsDouble >= deadline)
                    {
                        request.Abort();
                        throw new TimeoutException("공인 IP 조회 시간이 초과되었습니다.");
                    }
                    await Task.Yield();
                }
                if (!IsCurrentHost(version)) return;
                if (request.result != UnityWebRequest.Result.Success)
                    throw new InvalidOperationException("공인 IP 조회 요청에 실패했습니다.");
                string address = request.downloadHandler.text.Trim();
                if (!TryParseAddress($"{address}:{port}", out var target))
                    throw new FormatException("공인 IP 응답이 IPv4 형식이 아닙니다.");
                SetState(RoomState.Hosting, $"Room created. Port: {port}.", target.ToString());
            }
            catch (Exception exception)
            {
                if (!IsCurrentHost(version)) return;
                // 주소 조회 실패로 이미 열린 방과 참가자 연결을 종료하지 않습니다.
                SetState(RoomState.Hosting, $"Could not retrieve the public IP. The room is still open. Port: {port}.", playErrorSound: true);
                _ = exception;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                Debug.LogException(exception, this);
#endif
            }
            finally
            {
                if (publicIpRequest == request) publicIpRequest = null;
            }
        }

        // 조회를 시작한 세대와 현재 상태가 일치하는 호스트인지 확인합니다.
        private bool IsCurrentHost(int version) => !destroyed && version == roomVersion
            && State == RoomState.Hosting;

        // 진행 중인 공인 IP 확인용 HTTP 요청만 중단합니다.
        private void CancelPublicIpLookup()
        {
            // 이전 방의 늦은 응답이 새 방의 주소를 덮어쓰지 않도록 요청을 중단합니다.
            var request = publicIpRequest;
            publicIpRequest = null;
            request?.Abort();
        }
#endif

        // 실제 연결 완료·실패를 확인하며 최대 20초 동안 기다립니다.
        private async Task WaitForConnectionAsync(bool isHost)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + 20;
            while (!destroyed)
            {
                if (connectionError != null) throw new InvalidOperationException(connectionError);
                if (isHost ? manager.IsHost && manager.IsListening : manager.IsConnectedClient) return;
                if (Time.realtimeSinceStartupAsDouble >= deadline)
                    throw new TimeoutException("네트워크 연결 시간이 초과되었습니다.");
                await Task.Yield();
            }
        }

        // 호스트가 입장 요청을 받으면 방 상태와 예약된 자리를 검사해 승인 여부를 정합니다.
        private void ApproveConnection(NetworkManager.ConnectionApprovalRequest request,
            NetworkManager.ConnectionApprovalResponse response)
        {
            ulong clientId = request.ClientNetworkId;
            if (UsesRoomCode && clientId != NetworkManager.ServerClientId && State == RoomState.Hosting)
            {
                // Steam 로비 참가 알림과 소켓 연결이 도착하는 순서는 PC마다 다를 수 있습니다.
                response.Pending = true;
                _ = ApproveSteamMemberAsync(clientId, response);
                return;
            }
            CompleteApproval(clientId, response, UsesDirectIp || clientId == NetworkManager.ServerClientId);
        }

        private async Task ApproveSteamMemberAsync(ulong clientId, NetworkManager.ConnectionApprovalResponse response)
        {
            int version = roomVersion;
            ulong steamId = manager.GetTransportIdFromClientId(clientId);
            double deadline = Time.realtimeSinceStartupAsDouble + 3;
            while (!destroyed && version == roomVersion && State == RoomState.Hosting
                && steamId != ulong.MaxValue && manager.GetTransportIdFromClientId(clientId) == steamId)
            {
                if (steamLobby?.ContainsMember(steamId) == true)
                {
                    CompleteApproval(clientId, response, true);
                    return;
                }
                if (Time.realtimeSinceStartupAsDouble >= deadline) break;
                await Task.Yield();
            }
            CompleteApproval(clientId, response, false);
        }

        private void CompleteApproval(ulong clientId, NetworkManager.ConnectionApprovalResponse response, bool eligible)
        {
            // 접속 완료 전에도 자리를 예약해 동시 참여로 정원을 넘지 않게 합니다.
            bool accepting = State == RoomState.Connecting || State == RoomState.Hosting;
            response.Approved = eligible && accepting && (admittedClients.Contains(clientId)
                || admittedClients.Count < MaxPlayers);
            response.CreatePlayerObject = false;
            response.Pending = false;
            response.Reason = response.Approved ? string.Empty : !eligible && accepting
                ? "Join this room with its room code or a Steam invite."
                : "The room is full, closing, or the game has already started.";
            if (response.Approved && admittedClients.Add(clientId))
            {
                if (admittedClients.Count == MaxPlayers) steamLobby?.UpdateFriendJoin(false);
                NotifyChanged();
            }
        }

        // 로비에서 시작하거나 게임에서 나올 때 참가자 전원을 선택 씬으로 이동시킵니다.
        public override Task OpenStageSelectionAsync()
        {
            if (!CanOpenStageSelection && !CanReturnToStageSelection) return Task.CompletedTask;
            if (!Catalog || !IsStageUnlocked(Catalog.FirstStageId))
            {
                SetState(State, "Assign a Stage Catalog with a valid first stage.", ConnectionInfo, playErrorSound: true);
                return Task.CompletedTask;
            }
            LoadRoomScene(stageSelectionSceneName, RoomState.LoadingStageSelection);
            return Task.CompletedTask;
        }

        // 호스트만 카탈로그에 등록된 열린 스테이지를 확정할 수 있습니다.
        public override Task StartGameAsync(string stageId)
        {
            if (!CanStartGame) return Task.CompletedTask;
            if (!IsStageUnlocked(stageId) || !Catalog.TryGetStage(stageId, out var stage))
            {
                SetState(State, "This stage is locked or unavailable.", ConnectionInfo, playErrorSound: true);
                return Task.CompletedTask;
            }
            if (!stage.SupportsParty(connectedPlayers.Count))
            {
                SetState(State, "This stage requires four players.", ConnectionInfo, playErrorSound: true);
                return Task.CompletedTask;
            }
            LoadRoomScene(stage.SceneName, RoomState.LoadingGame, stage.Id);
            return Task.CompletedTask;
        }

        // 선택 화면의 호스트가 방을 유지한 채 전원을 로비로 돌려보냅니다.
        public override Task ReturnToLobbyAsync()
        {
            if (CanReturnToLobby) LoadRoomScene(lobbySceneName, RoomState.ReturningToLobby);
            return Task.CompletedTask;
        }

        // 같은 챕터의 다음 스테이지를 열고, 챕터가 끝났거나 열 수 없으면 선택 화면으로 돌아갑니다.
        internal override void ContinueAfterStageClear()
        {
            if (!CanReturnToStageSelection || !IsGameReady || NeedsTeamRegroup) return;
            if (Catalog && Catalog.TryGetNextStageInChapter(ActiveStageId, out var next)
                && next.SupportsParty(connectedPlayers.Count)
                && IsStageUnlocked(next.Id) && LoadRoomScene(next.SceneName, RoomState.LoadingGame, next.Id)) return;
            _ = OpenStageSelectionAsync();
        }

        // 로딩을 요청하기 전에 방 상태를 바꿔 중복 요청과 새 참가를 막습니다.
        private bool LoadRoomScene(string sceneName, RoomState loadingState, string stageId = null)
        {
            sceneName = sceneName?.Trim();
            RoomState previousState = State;
            if (string.IsNullOrWhiteSpace(sceneName) || ResolveSceneLoadingState(sceneName) != loadingState
                || !Application.CanStreamedLevelBeLoaded(sceneName) || SceneManager.GetSceneByName(sceneName).isLoaded)
            {
                SetState(previousState, "Check the destination scene name and add it to the Scene List.", ConnectionInfo, playErrorSound: true);
                return false;
            }

            string previousStageId = ActiveStageId;
            bool previousFullTeam = fullTeamStage;
            // Only a confirmed departure breaks a four-player D run. Heartbeat stalls can recover in place.
            fullTeamStage = connectedPlayers.Count == MaxPlayers
                && stageId != null && stageId.StartsWith("CD_", StringComparison.Ordinal);
            bool previousReady = IsGameReady;
            string failure;
            SetActiveStage(stageId);
            SetState(loadingState, GetSceneLoadingStatus(loadingState), ConnectionInfo);
            if (previousState == RoomState.Hosting) steamLobby?.SetJoinable(false);
            try
            {
                // 한 번의 NGO 씬 전환으로 호스트와 연결된 참가자 전원이 이동합니다.
                var result = networkScenes.LoadScene(sceneName, LoadSceneMode.Single);
                if (result == SceneEventProgressStatus.Started) return true;
                failure = $"Could not load the scene ({result}). Please try again.";
            }
            catch (Exception exception)
            {
                failure = "Unable to load the scene. Check the Scene List and try again.";
                _ = exception;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                Debug.LogException(exception, this);
#endif
            }
            // 로딩 요청이 거절되면 방과 현재 스테이지의 준비 상태를 함께 복원합니다.
            SetActiveStage(previousStageId);
            fullTeamStage = previousFullTeam;
            if (previousState == RoomState.Hosting) steamLobby?.SetJoinable(true, admittedClients.Count < MaxPlayers);
            SetState(previousState, failure, ConnectionInfo, previousReady, playErrorSound: true);
            return false;
        }

        // 참가자도 같은 씬 이름을 기준으로 로비·선택 화면·실제 스테이지를 구분합니다.
        private RoomState ResolveSceneLoadingState(string sceneName)
        {
            if (sceneName == lobbySceneName?.Trim()) return RoomState.ReturningToLobby;
            if (sceneName == stageSelectionSceneName?.Trim()) return RoomState.LoadingStageSelection;
            return RoomState.LoadingGame;
        }

        private static string GetSceneLoadingStatus(RoomState state) => state switch
        {
            RoomState.ReturningToLobby => "Returning to the lobby...",
            RoomState.LoadingStageSelection => "Loading chapter and stage selection...",
            _ => "Loading game scene..."
        };

        // 호스트와 참가자 모두 전체 로딩 완료 이후에 다음 방 상태로 진행합니다.
        private void OnSceneEvent(SceneEvent sceneEvent)
        {
            if (destroyed || stopping || !IsInRoom || sceneEvent.LoadSceneMode != LoadSceneMode.Single) return;
            if (sceneEvent.SceneEventType == SceneEventType.Load)
            {
                roomVersion++;
#if JJJJ_DIRECT_TEST
                CancelPublicIpLookup();
#endif
                loadingSceneName = sceneEvent.SceneName;
                RoomState loadingState = ResolveSceneLoadingState(loadingSceneName);
                SetState(loadingState, GetSceneLoadingStatus(loadingState), ConnectionInfo);
                if (loadingState == RoomState.LoadingStageSelection && sceneEvent.ClientId == manager.LocalClientId)
                    RoomCloudWipe.Begin(this, sceneEvent.SceneName, sceneEvent.AsyncOperation);
                return;
            }

            if (sceneEvent.SceneEventType != SceneEventType.LoadEventCompleted
                || sceneEvent.SceneName != loadingSceneName) return;
            loadingSceneName = null;
            bool timedOut = sceneEvent.ClientsThatTimedOut?.Count > 0;
            switch (State)
            {
                case RoomState.LoadingStageSelection:
                    SetState(timedOut ? RoomState.StageSelectionFailed : RoomState.SelectingStage,
                        timedOut ? "Some players could not load the selection screen. Return to the lobby and try again."
                            : manager.IsHost ? "Choose a chapter and stage." : "Waiting for the host to choose a stage.",
                        ConnectionInfo);
                    break;
                case RoomState.LoadingGame:
                    SetState(RoomState.Playing, timedOut ? "Some players could not load the scene. Gameplay is paused."
                        : "All players loaded the game scene.", ConnectionInfo, playErrorSound: timedOut);
                    SetGameReady(!timedOut);
                    break;
                case RoomState.ReturningToLobby:
                    if (timedOut)
                    {
                        _ = CloseAfterLobbyTimeoutAsync();
                        return;
                    }
                    bool roomOpened = !manager.IsHost || steamLobby == null || steamLobby.SetJoinable(true, admittedClients.Count < MaxPlayers);
                    SetState(manager.IsHost ? RoomState.Hosting : RoomState.Joined, roomOpened
                        ? "Returned to the lobby. Waiting for players..." : "Could not reopen the Steam room to new players.",
                        ConnectionInfo, playErrorSound: !roomOpened);
#if JJJJ_DIRECT_TEST
                    // 직접 연결의 주소 조회가 취소됐다면 로비에서 다시 조회합니다.
                    if (manager.IsHost && UsesDirectIp && string.IsNullOrWhiteSpace(ConnectionInfo))
                        _ = ResolvePublicConnectionInfoAsync(roomVersion, directTransport.ConnectionData.Port);
#endif
                    break;
            }

            // 선택 씬이나 스테이지를 불러오는 중 마지막 참가자가 나간 경우에도 확인합니다.
            if (manager.IsHost && CanAutoReturnToLobby) lobbyReturnPending = true;
        }

        // 로비 동기화에 실패하면 씬 콜백이 끝난 뒤 현재 세션을 정리합니다.
        private async Task CloseAfterLobbyTimeoutAsync()
        {
            await Task.Yield();
            if (destroyed || stopping || State != RoomState.ReturningToLobby) return;
            connectionError = "Some players could not load the lobby. The room was closed.";
            await CloseAsync(true);
        }

        // 현재 네트워크 씬 관리자의 알림 구독과 로딩 중 씬 정보를 정리합니다.
        private void UnsubscribeSceneEvents()
        {
            // 종료된 세션의 씬 알림이 다음 방 상태를 바꾸지 않게 구독을 정리합니다.
            if (networkScenes != null) networkScenes.OnSceneEvent -= OnSceneEvent;
            networkScenes = null;
            loadingSceneName = null;
            lobbyReturnPending = false;
        }

        // 나갈 수 있는 상태에서 사용자 요청에 따른 정상 종료 흐름을 시작합니다.
        public override Task LeaveRoomAsync()
        {
            if (IsBusy || destroyed || State == RoomState.Idle) return Task.CompletedTask;
            return CloseAsync(false);
        }

        // 조회 취소·나가기 표시·통신 종료를 묶어 처리한 뒤 대기 또는 실패 상태로 전환합니다.
        private async Task CloseAsync(bool failed)
        {
            roomVersion++;
#if JJJJ_DIRECT_TEST
            CancelPublicIpLookup();
#endif
            SetState(RoomState.Leaving, "Disconnecting...");
            bool stopped = await StopNetworkAsync();
            if (destroyed) return;
            SetState(failed || !stopped ? RoomState.Failed : RoomState.Idle,
                !stopped ? "Disconnecting is taking longer than expected. Please try again shortly."
                    : failed ? connectionError ?? "Disconnected from the room. Create or join a room to reconnect." : "You left the room.");
        }

        // SDK의 네트워크를 종료하고 최대 5초 기다린 뒤 내부 참가자 집합을 정리합니다.
        private async Task<bool> StopNetworkAsync()
        {
            stopping = true;
            try
            {
                ClearMenuPause();
                CloseSteamLobby();
                ClearSteamRoster();
                UnsubscribeSceneEvents();
                if (!manager) return true;
                if (manager.IsListening || manager.IsClient || manager.IsServer || manager.ShutdownInProgress)
                    manager.Shutdown();
                double deadline = Time.realtimeSinceStartupAsDouble + 5;
                while (!destroyed && !IsNetworkStopped)
                {
                    if (Time.realtimeSinceStartupAsDouble >= deadline) return false;
                    await Task.Yield();
                }
                if (steamTransport && !destroyed)
                {
                    // 커뮤니티 Transport가 종료 후 0.1초 뒤에 예약한 세션 정리를 마칠 시간을 둡니다.
                    double cleanupAfter = Time.timeAsDouble + 0.1;
                    while (!destroyed && Time.timeAsDouble <= cleanupAfter
                        && Time.realtimeSinceStartupAsDouble < deadline)
                        await Task.Yield();
                    manager.NetworkConfig.NetworkTransport = null;
                    Destroy(steamTransport);
                    steamTransport = null;
                }
                return true;
            }
            finally { stopping = false; admittedClients.Clear(); connectedPlayers.Clear(); }
        }

        private void CloseSteamLobby()
        {
            steamLobby?.Close();
            steamLobby = null;
        }

        // NGO의 참가·퇴장 알림으로 실제 연결된 플레이어 목록과 본인·방장 표시를 갱신합니다.
        private void OnConnectionChanged(NetworkManager source, ConnectionEventData data)
        {
            if (stopping || destroyed || (!IsInRoom && State != RoomState.Connecting)) return;
            // 새 참가자는 기존 참가자 목록도 받고, 이후 입장·퇴장 이벤트로 갱신합니다.
            bool connected = data.EventType == ConnectionEvent.ClientConnected || data.EventType == ConnectionEvent.PeerConnected;
            if (connected)
            {
                connectedPlayers.Add(data.ClientId);
                if (data.PeerClientIds.IsCreated)
                    foreach (ulong id in data.PeerClientIds) connectedPlayers.Add(id);
            }
            else if (connectedPlayers.Remove(data.ClientId) && manager.IsHost && CanAutoReturnToLobby)
            {
                // 최종 퇴장으로 명단이 바뀐 경우에만 다음 프레임의 로비 복귀를 검사합니다.
                lobbyReturnPending = true;
            }

            if (!connected && manager.IsHost && MenuPauseOwner == data.ClientId) AcceptMenuPause(data.ClientId, false);

            if (localSteamId != 0 && manager.IsHost)
            {
                if (connected)
                {
                    // 호스트는 Steam 소켓이 확인한 상대 계정과 NGO 참가자 ID를 연결합니다.
                    ulong steamId = data.ClientId == manager.LocalClientId ? localSteamId
                        : manager.GetTransportIdFromClientId(data.ClientId);
                    RememberSteamId(data.ClientId, steamId);
                }
                else playerSteamIds.Remove(data.ClientId);
                BroadcastSteamRoster();
            }
            PublishPlayers();
            if (manager.IsHost && State == RoomState.Hosting && AssignColorsByInput)
                BroadcastColorOption();
        }

        internal void ToggleColorAssignment()
        {
            if (!IsLocalHost || State != RoomState.Hosting) return;
            SetColorAssignment(!AssignColorsByInput);
            BroadcastColorOption();
        }

        private void BroadcastColorOption()
        {
            using var writer = new FastBufferWriter(sizeof(bool), Allocator.Temp);
            writer.WriteValueSafe(AssignColorsByInput);
            manager.CustomMessagingManager.SendNamedMessageToAll(ColorOptionMessage, writer);
        }

        private void ReceiveColorOption(ulong sender, FastBufferReader reader)
        {
            if (sender != NetworkManager.ServerClientId || !reader.TryBeginRead(sizeof(bool))) return;
            reader.ReadValue(out bool enabled);
            SetColorAssignment(enabled);
        }

        internal override void RequestMenuPause(bool pause)
        {
            if (!CanUseMenuPause) return;
            if (manager.IsHost)
            {
                AcceptMenuPause(manager.LocalClientId, pause);
                return;
            }

            using var writer = new FastBufferWriter(sizeof(int) + sizeof(bool), Allocator.Temp);
            writer.WriteValueSafe(SceneManager.GetActiveScene().buildIndex);
            writer.WriteValueSafe(pause);
            manager.CustomMessagingManager.SendNamedMessage(PauseRequestMessage, NetworkManager.ServerClientId, writer);
        }

        private bool CanUseMenuPause => !destroyed && !stopping && manager && manager.IsListening
            && !manager.ShutdownInProgress && State == RoomState.Playing && IsGameReady;

        private void ReceivePauseRequest(ulong sender, FastBufferReader reader)
        {
            if (!CanUseMenuPause || !manager.IsHost || !reader.TryBeginRead(sizeof(int) + sizeof(bool))) return;
            reader.ReadValue(out int sceneIndex);
            reader.ReadValue(out bool pause);
            if (sceneIndex == SceneManager.GetActiveScene().buildIndex) AcceptMenuPause(sender, pause);
        }

        // 호스트가 먼저 도착한 요청 한 건을 확정하고, 메뉴를 연 사람만 재개할 수 있게 합니다.
        private void AcceptMenuPause(ulong sender, bool pause)
        {
            if (!CanUseMenuPause || !manager.IsHost) return;
            if (pause ? IsMenuPaused || !connectedPlayers.Contains(sender) : MenuPauseOwner != sender) return;

            double now = manager.ServerTime.Time;
            ulong? owner = pause ? sender : (ulong?)null;
            double startedAt = pause ? now : 0;
            double total = CompletedPauseTime + (pause ? 0 : Math.Max(0, now - PauseStartedAt));
            ApplyMenuPause(owner, startedAt, total);

            using var writer = new FastBufferWriter(sizeof(int) + sizeof(ulong) + 2 * sizeof(double), Allocator.Temp);
            writer.WriteValueSafe(SceneManager.GetActiveScene().buildIndex);
            writer.WriteValueSafe(owner ?? NoPauseOwner);
            writer.WriteValueSafe(startedAt);
            writer.WriteValueSafe(total);
            manager.CustomMessagingManager.SendNamedMessageToAll(PauseStateMessage, writer);
        }

        private void ReceivePauseState(ulong sender, FastBufferReader reader)
        {
            if (!CanUseMenuPause || sender != NetworkManager.ServerClientId
                || !reader.TryBeginRead(sizeof(int) + sizeof(ulong) + 2 * sizeof(double))) return;
            reader.ReadValue(out int sceneIndex);
            if (sceneIndex != SceneManager.GetActiveScene().buildIndex) return;
            reader.ReadValue(out ulong owner);
            reader.ReadValue(out double startedAt);
            reader.ReadValue(out double total);
            ApplyMenuPause(owner == NoPauseOwner ? (ulong?)null : owner, startedAt, total);
        }

        private void BroadcastSteamRoster()
        {
            // 새 참가자도 먼저 들어온 사람들의 계정 ID를 받을 수 있도록 현재 명단을 보냅니다.
            using var writer = new FastBufferWriter(sizeof(byte) + playerSteamIds.Count * 2 * sizeof(ulong), Allocator.Temp);
            writer.WriteValueSafe((byte)playerSteamIds.Count);
            foreach (var player in playerSteamIds)
            {
                writer.WriteValueSafe(player.Key);
                writer.WriteValueSafe(player.Value);
            }
            manager.CustomMessagingManager.SendNamedMessageToAll(SteamRosterMessage, writer);
        }

        private void ReceiveSteamRoster(ulong sender, FastBufferReader reader)
        {
            if (sender != NetworkManager.ServerClientId || localSteamId == 0 || stopping || destroyed
                || !reader.TryBeginRead(sizeof(byte))) return;
            reader.ReadValue(out byte count);
            if (count > MaxPlayers || !reader.TryBeginRead(count * 2 * sizeof(ulong))) return;

            playerSteamIds.Clear();
            for (int i = 0; i < count; i++)
            {
                reader.ReadValue(out ulong clientId);
                reader.ReadValue(out ulong steamId);
                RememberSteamId(clientId, steamId);
            }
            PublishPlayers();
        }

        private void RememberSteamId(ulong clientId, ulong steamId)
        {
            var account = new CSteamID(steamId);
            if (!account.IsValid() || !account.BIndividualAccount()) return;
            playerSteamIds[clientId] = steamId;
            // 친구로 등록되지 않은 참가자의 닉네임도 Steam에서 비동기로 받아옵니다.
            if (steamId != localSteamId) SteamFriends.RequestUserInformation(account, true);
        }

        private void OnPersonaChanged(PersonaStateChange_t change)
        {
            if (!destroyed && !stopping && (change.m_ulSteamID == localSteamId
                || playerSteamIds.ContainsValue(change.m_ulSteamID))) PublishPlayers();
        }

        private void ClearSteamRoster()
        {
            if (localSteamId != 0 && manager) manager.CustomMessagingManager?.UnregisterNamedMessageHandler(SteamRosterMessage);
            personaChanged?.Dispose();
            personaChanged = null;
            playerSteamIds.Clear();
            localSteamId = 0;
        }

        private void PublishPlayers()
        {
            var ids = new List<ulong>(connectedPlayers);
            ids.Sort();
            var players = new RoomPlayer[ids.Count];
            for (int i = 0; i < ids.Count; i++)
                players[i] = new RoomPlayer(ids[i], ids[i] == NetworkManager.ServerClientId,
                    ids[i] == manager.LocalClientId, GetSteamName(ids[i]));
            SetPlayers(players);
        }

        private string GetSteamName(ulong clientId)
        {
            if (localSteamId == 0) return null;
            string name;
            if (clientId == manager.LocalClientId) name = SteamFriends.GetPersonaName();
            else if (playerSteamIds.TryGetValue(clientId, out ulong steamId)) name = SteamFriends.GetFriendPersonaName(new CSteamID(steamId));
            else return null;

            name = name?.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ').Trim();
            return string.IsNullOrEmpty(name) || string.Equals(name, "[unknown]", StringComparison.OrdinalIgnoreCase) ? null : name;
        }

        // 연결이 끊긴 참가자의 예약 자리를 반환하고 본인 연결이 끊겼으면 방을 정리합니다.
        private void OnDisconnected(ulong clientId)
        {
            bool released = admittedClients.Remove(clientId);
            // 일반 참가자의 퇴장은 호스트 방을 유지하고 해당 자리만 반환합니다.
            if (stopping || destroyed) return;
            if (released)
            {
                if (State == RoomState.Hosting && admittedClients.Count == MaxPlayers - 1)
                    steamLobby?.UpdateFriendJoin(true);
                NotifyChanged();
            }
            if (clientId != manager.LocalClientId) return;
            connectionError = string.IsNullOrWhiteSpace(manager.DisconnectReason)
                ? "The host closed the room or the connection was lost." : manager.DisconnectReason;
            if (IsInRoom) _ = CloseAsync(true);
        }

        // 전송 계층의 실패를 기록하고 입장한 방의 비정상 종료를 요청합니다.
        private void OnTransportFailure()
        {
            if (stopping || destroyed) return;
            connectionError = UsesDirectIp ? "Network error. Check the host address, port, and firewall."
                : "Steam network error. Check your Steam connection and try again.";
            if (IsInRoom) _ = CloseAsync(true);
        }

        // 현재 PC의 서버·참가자 역할이 종료됐다는 SDK 알림으로 남아 있는 방 상태를 정리합니다.
        private void OnStopped(bool wasHost)
        {
            // 외부에서 NetworkManager가 종료된 경우에도 UI가 연결 상태로 남지 않게 합니다.
            if (stopping || destroyed) return;
            connectionError = connectionError ?? "The room connection has ended.";
            if (IsInRoom) _ = CloseAsync(true);
            else NotifyChanged();
        }

#if JJJJ_DIRECT_TEST
        // 숫자 IPv4와 선택 입력된 포트를 검증해 접속 대상 주소로 변환합니다.
        private static bool TryParseAddress(string value, out IPEndPoint target)
        {
            target = null;
            if (string.IsNullOrWhiteSpace(value)) return false;
            string[] parts = value.Trim().Split(':');
            if (parts.Length > 2) return false;
            string host = parts[0].Trim();
            // 축약 주소·도메인·IPv6는 제외하고 네 구간의 IPv4만 허용합니다.
            if (!IPAddress.TryParse(host, out var address) || address.AddressFamily != AddressFamily.InterNetwork
                || address.ToString() != host) return false;
            byte first = address.GetAddressBytes()[0];
            if (first == 0 || first >= 224) return false;
            ushort port = DefaultPort;
            if (parts.Length == 2 && (!ushort.TryParse(parts[1].Trim(), NumberStyles.None,
                CultureInfo.InvariantCulture, out port) || port == 0)) return false;
            target = new IPEndPoint(address, port);
            return true;
        }
#endif

        // 오브젝트가 파괴될 때 조회와 모든 SDK 알림 구독을 해제하고 남은 통신을 종료합니다.
        private void OnDestroy()
        {
            destroyed = true;
            Changed -= SyncGuestJoin;
            roomVersion++;
            ClearMenuPause();
#if JJJJ_DIRECT_TEST
            CancelPublicIpLookup();
#endif
            CloseSteamLobby();
            ClearSteamRoster();
            UnsubscribeSceneEvents();
            if (!manager) return;
            manager.OnClientDisconnectCallback -= OnDisconnected;
            manager.OnConnectionEvent -= OnConnectionChanged;
            manager.OnTransportFailure -= OnTransportFailure;
            manager.OnClientStopped -= OnStopped;
            manager.OnServerStopped -= OnStopped;
            manager.ConnectionApprovalCallback -= ApproveConnection;
            if (manager.IsListening) manager.Shutdown();
        }
    }
}
