using System;
using System.Globalization;
using Steamworks;
using UnityEngine;

namespace JumpJumpJumpJump.Networking
{
    // Steam API 초기화와 콜백을 게임 실행 동안 한 곳에서 관리합니다.
    internal sealed class SteamClientRuntime : MonoBehaviour
    {
        private static SteamClientRuntime instance;
        private bool initialized;
        private Callback<GameLobbyJoinRequested_t> inviteRequested;
        private Callback<GameRichPresenceJoinRequested_t> friendJoinRequested;
        private CSteamID pendingInvitation;

        internal static bool IsInitialized => instance && instance.initialized;

        // Domain Reload가 꺼진 에디터에서도 이전 Play Mode 인스턴스를 다시 사용하지 않습니다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRuntimeState() => instance = null;

        internal static bool TryGetLocalSteamId(out ulong steamId, out string error)
        {
            steamId = 0;
            if (!instance)
            {
                // 타이틀을 다시 불러와 NetworkSystem을 교체해도 Steam 연결은 한 번만 초기화합니다.
                var runtimeObject = new GameObject(nameof(SteamClientRuntime));
                DontDestroyOnLoad(runtimeObject);
                instance = runtimeObject.AddComponent<SteamClientRuntime>();
            }

            if (!instance.initialized)
            {
                try { instance.initialized = SteamAPI.Init(); }
                catch (DllNotFoundException) { }
                catch (EntryPointNotFoundException) { }
                if (!instance.initialized)
                {
                    error = "Could not start Steam. Open the Steam client, sign in, and check the test App ID.";
                    return false;
                }
                SteamNetworkingUtils.InitRelayNetworkAccess();
                instance.inviteRequested = Callback<GameLobbyJoinRequested_t>.Create(instance.OnSteamInvite);
                instance.friendJoinRequested = Callback<GameRichPresenceJoinRequested_t>.Create(instance.OnFriendJoin);
                instance.pendingInvitation = ReadLaunchInvitation();
            }

            if (!SteamUser.BLoggedOn())
            {
                error = "Steam is offline. Sign in to Steam and try again.";
                return false;
            }

            steamId = (ulong)SteamUser.GetSteamID();
            error = null;
            return true;
        }

        private void OnSteamInvite(GameLobbyJoinRequested_t request)
        {
            if (SteamRoomLobby.IsLobbyId(request.m_steamIDLobby)) pendingInvitation = request.m_steamIDLobby;
        }

        // Steam sends the connect string directly when the game is already running.
        private void OnFriendJoin(GameRichPresenceJoinRequested_t request)
        {
            var target = ParseLaunchInvitation(request.m_rgchConnect?.Split(' ', StringSplitOptions.RemoveEmptyEntries));
            if (SteamRoomLobby.IsLobbyId(target)) pendingInvitation = target;
        }

        internal static bool TryTakeInvitation(out CSteamID lobby)
        {
            lobby = instance ? instance.pendingInvitation : default;
            if (!SteamRoomLobby.IsLobbyId(lobby)) return false;
            instance.pendingInvitation = default;
            return true;
        }

        private static CSteamID ReadLaunchInvitation()
        {
            // Steam에서 초대를 수락하며 게임을 실행하는 경우도 같은 참가 흐름으로 처리합니다.
            SteamApps.GetLaunchCommandLine(out string launch, 4096);
            CSteamID lobby = ParseLaunchInvitation(launch?.Split(' ', StringSplitOptions.RemoveEmptyEntries));
            return SteamRoomLobby.IsLobbyId(lobby) ? lobby : ParseLaunchInvitation(Environment.GetCommandLineArgs());
        }

        internal static CSteamID ParseLaunchInvitation(string[] arguments)
        {
            if (arguments == null) return default;
            for (int i = 0; i + 1 < arguments.Length; i++)
            {
                if (arguments[i] != "+connect_lobby" || !ulong.TryParse(arguments[i + 1].Trim('"'),
                    NumberStyles.None, CultureInfo.InvariantCulture, out ulong id)) continue;
                var lobby = new CSteamID(id);
                if (SteamRoomLobby.IsLobbyId(lobby)) return lobby;
            }
            return default;
        }

        // Steam 소켓의 접속과 종료 알림이 NGO 폴링 전에 계속 전달됩니다.
        private void Update()
        {
            if (initialized) SteamAPI.RunCallbacks();
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
            inviteRequested?.Dispose();
            friendJoinRequested?.Dispose();
            if (initialized) SteamAPI.Shutdown();
        }
    }
}
