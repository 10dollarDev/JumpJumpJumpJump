using Unity.Netcode;
using System;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(NetworkObject))]
[RequireComponent(typeof(PlayerJump))]
public class JumpPermissionManager : NetworkBehaviour
{
    [SerializeField, Range(2, 4)]
    private int playerCount = 2;

    [SerializeField, Range(1, 4)]
    private int stageJumpCount = 4;

    [SerializeField]
    private PlayerJump playerJump;

    private readonly NetworkVariable<int> playerACount = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private readonly NetworkVariable<int> playerBCount = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private readonly NetworkVariable<int> playerCCount = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private readonly NetworkVariable<int> playerDCount = new(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private readonly NetworkVariable<int> synchronizedPlayerCount = new(2);
    private readonly NetworkVariable<int> nextRefillPlayer = new(0);
    private bool onlineManaged;
    private bool gameplayEnabled = true;
    private int lastJumpFrame = -1;

    public int PlayerCount => IsSpawned ? synchronizedPlayerCount.Value : playerCount;
    public int NextRefillPlayerIndex => nextRefillPlayer.Value;
    public event Action PermissionsGranted;

    // 온라인 연동 컴포넌트가 초기화와 입력을 맡도록 기존 단독 테스트 입력을 중지합니다.
    public void PrepareOnlineGame()
    {
        onlineManaged = true;
        gameplayEnabled = false;
    }

    // 호스트가 실제 참가 인원을 적용하고 스테이지 최초 권한을 다시 배분합니다.
    public bool InitializeOnlineGame(int count)
    {
        if (!IsSpawned || !IsServer || count < 2 || count > 4) return false;
        playerCount = count;
        synchronizedPlayerCount.Value = count;
        lastJumpFrame = -1;
        ResetPermissions();
        return true;
    }

    // 로딩·통신 대기 중 권한 소비와 착지 보충을 함께 잠급니다.
    public void SetGameplayEnabled(bool enabled) => gameplayEnabled = enabled;

    // 같은 공유 캐릭터의 점프 기능을 찾아 권한 소비와 연결합니다.
    private void Awake()
    {
        if (playerJump == null)
            playerJump = GetComponent<PlayerJump>();
    }

    // 단독 테스트는 즉시 초기화하고 온라인은 전체 로딩 완료 신호를 기다립니다.
    public override void OnNetworkSpawn()
    {
        if (IsServer && !onlineManaged)
        {
            synchronizedPlayerCount.Value = playerCount;
            ResetPermissions();
        }
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    // 기존 단독 테스트 씬에서만 Q/W/E/R 입력을 사용합니다.
    private void Update()
    {
        if (onlineManaged || !gameplayEnabled || !IsSpawned || !IsServer || Keyboard.current == null)
            return;

        Keyboard keyboard = Keyboard.current;
        if (playerCount >= 2 && keyboard.qKey.wasPressedThisFrame)
            TryUsePermission(0);
        if (playerCount >= 2 && keyboard.wKey.wasPressedThisFrame)
            TryUsePermission(1);
        if (playerCount >= 3 && keyboard.eKey.wasPressedThisFrame)
            TryUsePermission(2);
        if (playerCount >= 4 && keyboard.rKey.wasPressedThisFrame)
            TryUsePermission(3);
    }
#endif

    // 호스트만 해당 슬롯의 권한을 소비하고 고정 점프를 한 번 실행합니다.
    public bool TryUsePermission(int playerIndex)
    {
        if (!gameplayEnabled || !IsSpawned || !IsServer || playerJump == null ||
            playerIndex < 0 || playerIndex >= playerCount ||
            lastJumpFrame == Time.frameCount ||
            GetPermissionCount(playerIndex) <= 0)
        {
            return false;
        }

        if (!playerJump.TryJumpFromPermission())
            return false;

        SetPermissionCount(playerIndex, GetPermissionCount(playerIndex) - 1);
        lastJumpFrame = Time.frameCount;
        return true;
    }

    // 착지 후 부족한 권한을 기존 순환 배분 규칙과 개인 상한에 따라 보충합니다.
    public void OnPlayerLanded()
    {
        if (!gameplayEnabled || !IsServer)
            return;

        int missing = stageJumpCount - GetTotalPermissions();
        if (missing <= 0)
            return;

        int personalCap = Mathf.CeilToInt((float)stageJumpCount / playerCount);
        while (missing > 0)
        {
            bool assigned = false;
            for (int checkedPlayers = 0; checkedPlayers < playerCount; checkedPlayers++)
            {
                int candidate = nextRefillPlayer.Value;
                nextRefillPlayer.Value = (nextRefillPlayer.Value + 1) % playerCount;

                if (GetPermissionCount(candidate) >= personalCap)
                    continue;

                SetPermissionCount(candidate, GetPermissionCount(candidate) + 1);
                missing--;
                assigned = true;
                break;
            }

            if (!assigned)
                break;
        }

        PermissionsGranted?.Invoke();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        Debug.Log($"Landed. Refilled permissions: {FormatPermissions()}, next refill: {GetPlayerLetter(nextRefillPlayer.Value)}");
#endif
    }

    // 동기화된 A/B/C/D 중 지정한 슬롯의 남은 권한을 읽습니다.
    public int GetPermissionCount(int playerIndex)
    {
        return playerIndex switch
        {
            0 => playerACount.Value,
            1 => playerBCount.Value,
            2 => playerCCount.Value,
            3 => playerDCount.Value,
            _ => 0
        };
    }

    // 현재 게임에 배정된 참가자의 남은 권한을 합산합니다.
    public int GetTotalPermissions()
    {
        int total = 0;
        for (int i = 0; i < PlayerCount; i++)
            total += GetPermissionCount(i);
        return total;
    }

#if UNITY_EDITOR
    [ContextMenu("Player Count/2 Players (Q/W)")]
    private void SetTwoPlayers() => ConfigurePlayerCount(2);

    [ContextMenu("Player Count/3 Players (Q/W/E)")]
    private void SetThreePlayers() => ConfigurePlayerCount(3);

    [ContextMenu("Player Count/4 Players (Q/W/E/R)")]
    private void SetFourPlayers() => ConfigurePlayerCount(4);

    // 에디터의 기존 단독 테스트 메뉴에서만 인원수를 바꿉니다.
    private void ConfigurePlayerCount(int count)
    {
        if (onlineManaged) return;
        playerCount = Mathf.Clamp(count, 2, 4);
        if (IsSpawned && IsServer)
        {
            synchronizedPlayerCount.Value = playerCount;
            ResetPermissions();
        }
        UnityEditor.EditorUtility.SetDirty(this);
        Debug.Log($"Jump test player count set to {playerCount}.");
    }
#endif

    // 스테이지의 전체 권한을 A부터 순환 배분하고 다음 보충 순서를 정합니다.
    private void ResetPermissions()
    {
        if (!IsServer)
            return;

        SetPermissionCount(0, 0);
        SetPermissionCount(1, 0);
        SetPermissionCount(2, 0);
        SetPermissionCount(3, 0);

        nextRefillPlayer.Value = 0;
        for (int i = 0; i < stageJumpCount; i++)
        {
            int recipient = i % playerCount;
            SetPermissionCount(recipient, GetPermissionCount(recipient) + 1);
            nextRefillPlayer.Value = (recipient + 1) % playerCount;
        }

        PermissionsGranted?.Invoke();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        Debug.Log($"Jump permissions initialized ({playerCount} players, J={stageJumpCount}): {FormatPermissions()}. Next refill: {GetPlayerLetter(nextRefillPlayer.Value)}");
#endif
    }

    // 호스트가 지정한 슬롯의 동기화 권한 값을 변경합니다.
    private void SetPermissionCount(int playerIndex, int value)
    {
        switch (playerIndex)
        {
            case 0: playerACount.Value = value; break;
            case 1: playerBCount.Value = value; break;
            case 2: playerCCount.Value = value; break;
            case 3: playerDCount.Value = value; break;
        }
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    // 개발 로그에 각 슬롯의 권한을 읽기 쉬운 문자열로 표시합니다.
    private string FormatPermissions()
    {
        string result = "";
        for (int i = 0; i < playerCount; i++)
        {
            if (i > 0)
                result += " / ";
            result += $"{GetPlayerLetter(i)}:{GetPermissionCount(i)}";
        }
        return result;
    }

    // 슬롯 번호를 개발 로그의 A/B/C/D 표시로 변환합니다.
    private static string GetPlayerLetter(int index) => ((char)('A' + index)).ToString();
#endif

    // 인스펙터 값이 현재 기획의 인원·권한 범위를 벗어나지 않게 제한합니다.
    private void OnValidate()
    {
        playerCount = Mathf.Clamp(playerCount, 2, 4);
        stageJumpCount = Mathf.Clamp(stageJumpCount, 1, 4);
    }
}


