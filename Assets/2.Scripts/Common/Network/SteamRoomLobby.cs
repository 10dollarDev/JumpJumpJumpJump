using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Steamworks;

namespace JumpJumpJumpJump.Networking
{
    // Steam 로비로 방을 찾고, 실제 게임 연결은 기존 Steam 소켓을 사용합니다.
    internal sealed class SteamRoomLobby
    {
        private const string CodeKey = "jjjj_room_code_v1";
        private const string HostKey = "jjjj_room_host_v1";
        private const string CodeAlphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";
        private const int CodeLength = 8;

        private CSteamID lobby;
        private bool ownsLobby;
        private bool disposed;

        internal bool IsInLobby => IsLobbyId(lobby);
        internal bool IsOpen { get; private set; }
        internal bool Matches(CSteamID id) => IsInLobby && lobby == id;

        internal sealed class RequestException : Exception
        {
            internal RequestException(string message) : base(message) { }
        }

        internal async Task<string> CreateAsync(ulong localId, int capacity)
        {
            LobbyCreated_t result = await WaitForResult<LobbyCreated_t>(
                SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypePrivate, capacity), "Unable to create a Steam room.");
            var created = new CSteamID(result.m_ulSteamIDLobby);
            if (result.m_eResult != EResult.k_EResultOK || !IsLobbyId(created))
                throw new RequestException("Unable to create a Steam room. Please try again.");

            TrackLobby(created, true);
            string code = GenerateCode();
            // 방 코드와 원래 호스트를 기록한 뒤에만 검색으로 찾을 수 있게 합니다.
            if (!SteamMatchmaking.SetLobbyJoinable(lobby, false)
                || !SteamMatchmaking.SetLobbyData(lobby, HostKey, localId.ToString(CultureInfo.InvariantCulture))
                || !SteamMatchmaking.SetLobbyData(lobby, CodeKey, code)
                || !SteamMatchmaking.SetLobbyType(lobby, ELobbyType.k_ELobbyTypePublic))
                throw new RequestException("Unable to publish the room code. Please try again.");
            return code;
        }

        internal async Task<(ulong HostId, string Code)> JoinAsync(string input, CSteamID invitation, ulong localId)
        {
            bool byInvitation = IsLobbyId(invitation);
            string requestedCode = null;
            if (!byInvitation && !TryNormalizeCode(input, out requestedCode))
                throw new RequestException("Enter the 8-character room code.");

            CSteamID target = byInvitation ? invitation : await FindLobbyAsync(requestedCode);
            if (disposed) throw new OperationCanceledException();
            LobbyEnter_t result = await WaitForResult<LobbyEnter_t>(
                SteamMatchmaking.JoinLobby(target), "Unable to join the Steam room.");
            var response = (EChatRoomEnterResponse)result.m_EChatRoomEnterResponse;
            if (response != EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess)
                throw new RequestException(response == EChatRoomEnterResponse.k_EChatRoomEnterResponseFull
                    ? "The room is full." : "Unable to join the room. It may be closed or the game may have started.");

            TrackLobby(new CSteamID(result.m_ulSteamIDLobby), false);
            var host = SteamMatchmaking.GetLobbyOwner(lobby);
            string storedHost = SteamMatchmaking.GetLobbyData(lobby, HostKey);
            if (!host.IsValid() || !host.BIndividualAccount()
                || storedHost != ((ulong)host).ToString(CultureInfo.InvariantCulture)
                || !TryNormalizeCode(SteamMatchmaking.GetLobbyData(lobby, CodeKey), out string code)
                || (!byInvitation && code != requestedCode))
                throw new RequestException("This room has expired or belongs to a different game build.");
            if ((ulong)host == localId) throw new RequestException("Use a different Steam account to join the host.");
            return ((ulong)host, code);
        }

        private static async Task<CSteamID> FindLobbyAsync(string code)
        {
            SteamMatchmaking.AddRequestLobbyListStringFilter(CodeKey, code, ELobbyComparison.k_ELobbyComparisonEqual);
            SteamMatchmaking.AddRequestLobbyListDistanceFilter(ELobbyDistanceFilter.k_ELobbyDistanceFilterWorldwide);
            SteamMatchmaking.AddRequestLobbyListResultCountFilter(2);
            LobbyMatchList_t result = await WaitForResult<LobbyMatchList_t>(
                SteamMatchmaking.RequestLobbyList(), "Unable to look up the room code. Please try again.");
            if (result.m_nLobbiesMatching == 0)
                throw new RequestException("Room not found. Check the code and ask the host to stay in the lobby.");
            if (result.m_nLobbiesMatching > 1)
                throw new RequestException("More than one room matched this code. Ask the host to send a Steam invite.");
            return SteamMatchmaking.GetLobbyByIndex(0);
        }

        internal bool SetJoinable(bool joinable, bool hasSpace = true)
        {
            bool updated = ownsLobby && IsInLobby && SteamMatchmaking.SetLobbyJoinable(lobby, joinable);
            IsOpen = updated && joinable;
            UpdateFriendJoin(IsOpen && hasSpace);
            return updated;
        }

        // Every member advertises the same lobby. Only its owner can change admission.
        internal void UpdateGuestJoin(bool canJoin)
        {
            if (!ownsLobby) UpdateFriendJoin(canJoin);
        }

        internal void UpdateFriendJoin(bool hasSpace)
        {
            if (!SteamClientRuntime.IsInitialized) return;
            string connect = hasSpace && (IsOpen || !ownsLobby) && IsInLobby && !disposed
                ? "+connect_lobby " + ((ulong)lobby).ToString(CultureInfo.InvariantCulture)
                : null;
            if (!SteamFriends.SetRichPresence("connect", connect))
                UnityEngine.Debug.LogWarning("Steam could not update the friends list join action.");
        }

        internal bool ContainsMember(ulong steamId)
        {
            if (!IsInLobby) return false;
            int count = SteamMatchmaking.GetNumLobbyMembers(lobby);
            for (int i = 0; i < count; i++)
                if ((ulong)SteamMatchmaking.GetLobbyMemberByIndex(lobby, i) == steamId) return true;
            return false;
        }

        internal bool CanSendInvites
        {
            get
            {
                if (disposed || !IsInLobby || !SteamClientRuntime.IsInitialized || !SteamUser.BLoggedOn()) return false;
                var local = SteamUser.GetSteamID();
                // Only the host sets IsOpen. A guest can invite while still a member of the same host's lobby.
                if (ownsLobby) return IsOpen && SteamMatchmaking.GetLobbyOwner(lobby) == local;
                var owner = SteamMatchmaking.GetLobbyOwner(lobby);
                return owner.IsValid() && SteamMatchmaking.GetLobbyData(lobby, HostKey) ==
                    ((ulong)owner).ToString(CultureInfo.InvariantCulture) && ContainsMember((ulong)local);
            }
        }

        internal bool TryInvite(CSteamID friend)
        {
            if (!CanSendInvites || !friend.IsValid() || friend == SteamUser.GetSteamID() ||
                SteamFriends.GetFriendRelationship(friend) != EFriendRelationship.k_EFriendRelationshipFriend ||
                ContainsMember((ulong)friend)) return false;
            int limit = SteamMatchmaking.GetLobbyMemberLimit(lobby);
            if (limit > 0 && SteamMatchmaking.GetNumLobbyMembers(lobby) >= limit) return false;
            return SteamMatchmaking.InviteUserToLobby(lobby, friend);
        }

        internal void Close()
        {
            disposed = true;
            if (!IsInLobby || !SteamClientRuntime.IsInitialized) return;
            if (ownsLobby) SetJoinable(false);
            else UpdateFriendJoin(false);
            SteamMatchmaking.LeaveLobby(lobby);
            lobby = default;
        }

        private void TrackLobby(CSteamID id, bool isHost)
        {
            if (!IsLobbyId(id)) throw new RequestException("Steam returned an invalid room.");
            if (disposed)
            {
                // 씬이나 세션이 사라진 뒤 완료된 요청도 로비에 남겨두지 않습니다.
                if (SteamClientRuntime.IsInitialized) SteamMatchmaking.LeaveLobby(id);
                throw new OperationCanceledException();
            }
            lobby = id;
            ownsLobby = isHost;
        }

        internal static bool IsLobbyId(CSteamID id) => id.IsValid() && id.IsLobby();

        internal static bool TryNormalizeCode(string input, out string code)
        {
            code = input?.Trim().ToUpperInvariant();
            if (code?.Length != CodeLength) return false;
            foreach (char character in code)
                if (CodeAlphabet.IndexOf(character) < 0) return false;
            return true;
        }

        internal static string GenerateCode()
        {
            var bytes = new byte[CodeLength];
            using var random = RandomNumberGenerator.Create();
            random.GetBytes(bytes);
            var chars = new char[CodeLength];
            for (int i = 0; i < chars.Length; i++) chars[i] = CodeAlphabet[bytes[i] % CodeAlphabet.Length];
            return new string(chars);
        }

        private static async Task<T> WaitForResult<T>(SteamAPICall_t call, string error) where T : struct
        {
            if (call == SteamAPICall_t.Invalid) throw new RequestException(error);
            var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var result = CallResult<T>.Create((value, ioFailure) =>
            {
                if (ioFailure) completion.TrySetException(new RequestException(error));
                else completion.TrySetResult(value);
            });
            result.Set(call);
            return await completion.Task;
        }
    }
}
