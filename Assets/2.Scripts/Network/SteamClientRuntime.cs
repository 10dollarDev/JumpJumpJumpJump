using Steamworks;
using UnityEngine;

namespace JumpJumpJumpJump.Networking
{
    // Steam API 초기화와 콜백을 게임 실행 동안 한 곳에서 관리합니다.
    internal sealed class SteamClientRuntime : MonoBehaviour
    {
        private static SteamClientRuntime instance;
        private bool initialized;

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
                instance.initialized = SteamAPI.Init();
                if (!instance.initialized)
                {
                    error = "Could not start Steam. Open the Steam client, sign in, and check the test App ID.";
                    return false;
                }
                SteamNetworkingUtils.InitRelayNetworkAccess();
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

        // Steam 소켓의 접속과 종료 알림이 NGO 폴링 전에 계속 전달됩니다.
        private void Update()
        {
            if (initialized) SteamAPI.RunCallbacks();
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
            if (initialized) SteamAPI.Shutdown();
        }
    }
}
