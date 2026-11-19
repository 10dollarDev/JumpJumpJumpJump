#if JJJJ_DIRECT_TEST
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.SceneManagement;

namespace JumpJumpJumpJump.Networking
{
    // Cloud·VPN·Steam 없이 IP와 포트로 연결하는 개발용 구현입니다.
    [RequireComponent(typeof(NetworkManager), typeof(UnityTransport))]
    public sealed class DirectRoomConnection : RoomConnection
    {
        private const int MaxPlayers = 4;
        private const ushort DefaultPort = 7777;
        [SerializeField, Range(1, 65535), Tooltip("호스트가 사용할 UDP 포트")]
        private int hostPort = DefaultPort;
        [SerializeField, Tooltip("호스트만 남았을 때 돌아갈 Scene List의 로비 씬 이름")]
        private string lobbySceneName = "01_Room";
        [SerializeField, Tooltip("전원이 챕터와 스테이지를 선택할 Scene List의 씬 이름")]
        private string stageSelectionSceneName = "02_StageSelect";
        private readonly HashSet<ulong> admittedClients = new HashSet<ulong>();
        private readonly HashSet<ulong> connectedPlayers = new HashSet<ulong>();
        private NetworkManager manager;
        private UnityTransport transport;
        private NetworkSceneManager networkScenes;
        private string loadingSceneName;
        private bool lobbyReturnPending;
        private bool destroyed;
        private bool stopping;
        private string connectionError;
        // 이전 연결 흐름의 비동기 결과를 무효화하는 현재 세대 번호입니다.
        private int roomVersion;
        private UnityWebRequest publicIpRequest;

        private bool CanLoadRoomScene => !destroyed && !stopping && manager && manager.IsHost
            && manager.IsListening && !manager.ShutdownInProgress && networkScenes != null;

        // 승인 후 아직 입장 완료 전인 참가자가 있으면 선택 화면 진입을 잠시 기다립니다.
        public override bool CanOpenStageSelection => base.CanOpenStageSelection && CanLoadRoomScene
            && admittedClients.IsSubsetOf(connectedPlayers);
        public override bool CanStartGame => base.CanStartGame && CanLoadRoomScene;
        public override bool CanReturnToLobby => base.CanReturnToLobby && CanLoadRoomScene;

        // 실패 상태로 바뀌었더라도 NGO의 종료가 끝나기 전에는 새 접속을 허용하지 않습니다.
        public override bool IsNetworkStopped => !manager || !(manager.IsListening || manager.ShutdownInProgress
            || manager.IsServer || manager.IsClient);

        // 네트워크 컴포넌트를 확보하고 연결 설정과 SDK 알림 함수를 등록합니다.
        private void Awake()
        {
            manager = GetComponent<NetworkManager>();
            transport = GetComponent<UnityTransport>();
            manager.NetworkConfig.NetworkTransport = transport;
            manager.NetworkConfig.ConnectionApproval = true;
            // 양쪽 모두 네트워크 시작 전에 켜야 연결 설정과 씬 동기화가 일치합니다.
            manager.NetworkConfig.EnableSceneManagement = true;
            manager.ConnectionApprovalCallback = ApproveConnection;
            manager.OnClientDisconnectCallback += OnDisconnected;
            manager.OnConnectionEvent += OnConnectionChanged;
            manager.OnTransportFailure += OnTransportFailure;
            manager.OnClientStopped += OnStopped;
            manager.OnServerStopped += OnStopped;
        }

        // 씬과 연결 알림이 처리된 뒤 호스트만 남았는지 확인하고 새 씬을 요청합니다.
        private void Update()
        {
            if (!lobbyReturnPending) return;
            lobbyReturnPending = false;
            if (!CanLoadRoomScene || !CanAutoReturnToLobby || connectedPlayers.Count != 1
                || !connectedPlayers.Contains(manager.LocalClientId)) return;
            LoadRoomScene(lobbySceneName, RoomState.ReturningToLobby);
        }

        private bool CanAutoReturnToLobby => State == RoomState.Playing || State == RoomState.SelectingStage
            || State == RoomState.StageSelectionFailed;

        // 접속 대상 없이 공통 연결 함수를 호출해 호스트로 방을 엽니다.
        public override Task CreateRoomAsync() => ConnectAsync(null);

        // 입력한 IPv4와 포트를 검사한 뒤 해당 호스트에 참가를 요청합니다.
        public override Task JoinRoomAsync(string connectionInfo)
        {
            if (IsBusy || IsInRoom || destroyed) return Task.CompletedTask;
            // 입력창에 명시한 주소만 사용하며 빈 입력으로는 연결하지 않습니다.
            if (!TryParseAddress(connectionInfo, out var target))
            {
                SetState(RoomState.Failed, "Enter an IPv4 address and port, e.g. 127.0.0.1:7777.");
                return Task.CompletedTask;
            }
            return ConnectAsync(target);
        }

        // 호스트 또는 참가자를 시작하고 실제 연결 완료를 기다리며 실패를 정리합니다.
        private async Task ConnectAsync(IPEndPoint target)
        {
            if (IsBusy || IsInRoom || destroyed) return;
            if (manager.IsListening || manager.ShutdownInProgress)
            {
                SetState(RoomState.Failed, "Please wait for the previous connection to close.");
                return;
            }
            if (target == null && (hostPort < 1 || hostPort > 65535))
            {
                SetState(RoomState.Failed, "Host port must be between 1 and 65535.");
                return;
            }

            bool isHost = target == null;
            ushort port = isHost ? (ushort)hostPort : (ushort)target.Port;
            int version = ++roomVersion;
            // 새 연결 전에 이전 공인 IP 조회만 취소하며 게임 연결 요청을 취소하지는 않습니다.
            CancelPublicIpLookup();
            SetState(RoomState.Connecting, "Connecting...");
            connectionError = null;
            admittedClients.Clear();
            connectedPlayers.Clear();
            SetPlayers(Array.Empty<RoomPlayer>());
            try
            {
                // 웹소켓 대신 UDP로 게임 데이터를 통신합니다.
                transport.UseWebSockets = false;
                // 개발용 직접 연결에서는 전송 계층 암호화를 사용하지 않습니다.
                transport.UseEncryption = false;
                // 접속 설정을 복사해 참가자의 로컬 포트를 자동 배정하도록 변경합니다.
                var data = transport.ConnectionData;
                data.ClientBindPort = 0;
                transport.ConnectionData = data;
                // 호스트는 모든 IPv4 인터페이스에서 수신하고 입력한 주소·포트를 우선합니다.
                // 첫 true는 실행 인자의 -ip·-port보다 이 함수에 전달한 값을 우선한다는 뜻입니다.
                transport.SetConnectionData(true, isHost ? "127.0.0.1" : target.Address.ToString(),
                    port, "0.0.0.0");
                bool started = isHost ? manager.StartHost() : manager.StartClient();
                if (!started) throw new InvalidOperationException("네트워크를 시작하지 못했습니다.");
                networkScenes = manager.SceneManager;
                networkScenes.OnSceneEvent += OnSceneEvent;
                await WaitForConnectionAsync(isHost);
                if (destroyed) return;
                // 방은 먼저 열고 공인 IPv4는 별도로 조회합니다.
                SetState(isHost ? RoomState.Hosting : RoomState.Joined,
                    isHost ? $"Room created. Port: {port}. Checking public IP..." : "Joined the room.",
                    isHost ? string.Empty : target.ToString());
                if (isHost) await ResolvePublicConnectionInfoAsync(version, port);
            }
            catch (Exception exception)
            {
                if (destroyed || version != roomVersion) return;
                bool stopped = await StopNetworkAsync();
                if (destroyed) return;
                SetState(RoomState.Failed, !stopped ? "Disconnecting is taking longer than expected. Please try again shortly."
                    : connectionError ?? "Connection failed. Check the host address, port forwarding, and firewall.");
                // 자세한 오류는 에디터와 개발 빌드에만 기록합니다.
                _ = exception;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                Debug.LogException(exception, this);
#endif
            }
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
                SetState(RoomState.Hosting, $"Could not retrieve the public IP. The room is still open. Port: {port}.");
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
            // 접속 완료 전에도 자리를 예약해 동시 참여로 정원을 넘지 않게 합니다.
            bool accepting = State == RoomState.Connecting || State == RoomState.Hosting;
            // 입장 가능한 단계이면서, 이미 예약한 참가자이거나 새 자리가 남아 있으면 승인합니다.
            response.Approved = accepting && (admittedClients.Contains(request.ClientNetworkId)
                || admittedClients.Count < MaxPlayers);
            response.CreatePlayerObject = false;
            response.Pending = false;
            response.Reason = response.Approved ? string.Empty : "The room is full, closing, or the game has already started.";
            if (response.Approved && admittedClients.Add(request.ClientNetworkId)) NotifyChanged();
        }

        // 로비의 시작 버튼은 참가자 전원을 먼저 선택 씬으로 이동시킵니다.
        public override Task OpenStageSelectionAsync()
        {
            if (!CanOpenStageSelection) return Task.CompletedTask;
            if (!Catalog || !IsStageUnlocked(Catalog.FirstStageId))
            {
                SetState(State, "Assign a Stage Catalog with a valid first stage.", ConnectionInfo);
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
                SetState(State, "This stage is locked or unavailable.", ConnectionInfo);
                return Task.CompletedTask;
            }
            LoadRoomScene(stage.SceneName, RoomState.LoadingGame);
            return Task.CompletedTask;
        }

        // 선택 화면의 호스트가 방을 유지한 채 전원을 로비로 돌려보냅니다.
        public override Task ReturnToLobbyAsync()
        {
            if (CanReturnToLobby) LoadRoomScene(lobbySceneName, RoomState.ReturningToLobby);
            return Task.CompletedTask;
        }

        // 로딩을 요청하기 전에 방 상태를 바꿔 중복 요청과 새 참가를 막습니다.
        private void LoadRoomScene(string sceneName, RoomState loadingState)
        {
            sceneName = sceneName?.Trim();
            RoomState previousState = State;
            if (string.IsNullOrWhiteSpace(sceneName) || ResolveSceneLoadingState(sceneName) != loadingState
                || !Application.CanStreamedLevelBeLoaded(sceneName) || SceneManager.GetSceneByName(sceneName).isLoaded)
            {
                SetState(previousState, "Check the destination scene name and add it to the Scene List.", ConnectionInfo);
                return;
            }

            SetState(loadingState, GetSceneLoadingStatus(loadingState), ConnectionInfo);
            try
            {
                // 한 번의 NGO 씬 전환으로 호스트와 연결된 참가자 전원이 이동합니다.
                var result = networkScenes.LoadScene(sceneName, LoadSceneMode.Single);
                if (result != SceneEventProgressStatus.Started)
                    SetState(previousState, $"Could not load the scene ({result}). Please try again.", ConnectionInfo);
            }
            catch (Exception exception)
            {
                SetState(previousState, "Unable to load the scene. Check the Scene List and try again.", ConnectionInfo);
                _ = exception;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                Debug.LogException(exception, this);
#endif
            }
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
                CancelPublicIpLookup();
                loadingSceneName = sceneEvent.SceneName;
                RoomState loadingState = ResolveSceneLoadingState(loadingSceneName);
                SetState(loadingState, GetSceneLoadingStatus(loadingState), ConnectionInfo);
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
                        : "All players loaded the game scene.", ConnectionInfo);
                    SetGameReady(!timedOut);
                    break;
                case RoomState.ReturningToLobby:
                    if (timedOut)
                    {
                        _ = CloseAfterLobbyTimeoutAsync();
                        return;
                    }
                    SetState(manager.IsHost ? RoomState.Hosting : RoomState.Joined,
                        "Returned to the lobby. Waiting for players...", ConnectionInfo);
                    // 처음 선택 화면에 빨리 들어가 주소 조회가 취소됐다면 로비에서 다시 조회합니다.
                    if (manager.IsHost && string.IsNullOrWhiteSpace(ConnectionInfo))
                        _ = ResolvePublicConnectionInfoAsync(roomVersion, transport.ConnectionData.Port);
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
            CancelPublicIpLookup();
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
                return true;
            }
            finally { stopping = false; admittedClients.Clear(); connectedPlayers.Clear(); }
        }

        // NGO의 참가·퇴장 알림으로 실제 연결된 플레이어 목록과 본인·방장 표시를 갱신합니다.
        private void OnConnectionChanged(NetworkManager source, ConnectionEventData data)
        {
            if (stopping || destroyed || (!IsInRoom && State != RoomState.Connecting)) return;
            // 새 참가자는 기존 참가자 목록도 받고, 이후 입장·퇴장 이벤트로 갱신합니다.
            if (data.EventType == ConnectionEvent.ClientConnected || data.EventType == ConnectionEvent.PeerConnected)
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

            var ids = new List<ulong>(connectedPlayers);
            ids.Sort();
            var players = new RoomPlayer[ids.Count];
            for (int i = 0; i < ids.Count; i++)
                players[i] = new RoomPlayer(ids[i], ids[i] == NetworkManager.ServerClientId,
                    ids[i] == manager.LocalClientId);
            SetPlayers(players);
        }

        // 연결이 끊긴 참가자의 예약 자리를 반환하고 본인 연결이 끊겼으면 방을 정리합니다.
        private void OnDisconnected(ulong clientId)
        {
            bool released = admittedClients.Remove(clientId);
            // 일반 참가자의 퇴장은 호스트 방을 유지하고 해당 자리만 반환합니다.
            if (stopping || destroyed) return;
            if (released) NotifyChanged();
            if (clientId != manager.LocalClientId) return;
            connectionError = string.IsNullOrWhiteSpace(manager.DisconnectReason)
                ? "The host closed the room or the connection was lost." : manager.DisconnectReason;
            if (IsInRoom) _ = CloseAsync(true);
        }

        // 전송 계층의 실패를 기록하고 입장한 방의 비정상 종료를 요청합니다.
        private void OnTransportFailure()
        {
            if (stopping || destroyed) return;
            connectionError = "Network error. Check the host address, port, and firewall.";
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

        // 오브젝트가 파괴될 때 조회와 모든 SDK 알림 구독을 해제하고 남은 통신을 종료합니다.
        private void OnDestroy()
        {
            destroyed = true;
            roomVersion++;
            CancelPublicIpLookup();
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
#endif
