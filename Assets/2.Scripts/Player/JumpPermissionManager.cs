using Unity.Netcode;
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

    private int nextRefillPlayer;
    private int lastJumpFrame = -1;

    public int PlayerCount => playerCount;
    public int NextRefillPlayerIndex => nextRefillPlayer;

    private void Awake()
    {
        if (playerJump == null)
            playerJump = GetComponent<PlayerJump>();
    }

    public override void OnNetworkSpawn()
    {
        if (IsServer)
            ResetPermissions();
    }

    private void Update()
    {
        if (!IsSpawned || !IsServer || Keyboard.current == null)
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

    public bool TryUsePermission(int playerIndex)
    {
        if (!IsSpawned || !IsServer || playerJump == null ||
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

    public void OnPlayerLanded()
    {
        if (!IsServer)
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
                int candidate = nextRefillPlayer;
                nextRefillPlayer = (nextRefillPlayer + 1) % playerCount;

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

        Debug.Log($"Landed. Refilled permissions: {FormatPermissions()}, next refill: {GetPlayerLetter(nextRefillPlayer)}");
    }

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

    public int GetTotalPermissions()
    {
        int total = 0;
        for (int i = 0; i < playerCount; i++)
            total += GetPermissionCount(i);
        return total;
    }

    [ContextMenu("Player Count/2 Players (Q/W)")]
    private void SetTwoPlayers() => ConfigurePlayerCount(2);

    [ContextMenu("Player Count/3 Players (Q/W/E)")]
    private void SetThreePlayers() => ConfigurePlayerCount(3);

    [ContextMenu("Player Count/4 Players (Q/W/E/R)")]
    private void SetFourPlayers() => ConfigurePlayerCount(4);

    private void ConfigurePlayerCount(int count)
    {
        playerCount = Mathf.Clamp(count, 2, 4);
        if (IsSpawned && IsServer)
            ResetPermissions();
#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(this);
#endif
        Debug.Log($"Jump test player count set to {playerCount}.");
    }

    private void ResetPermissions()
    {
        if (!IsServer)
            return;

        SetPermissionCount(0, 0);
        SetPermissionCount(1, 0);
        SetPermissionCount(2, 0);
        SetPermissionCount(3, 0);

        nextRefillPlayer = 0;
        for (int i = 0; i < stageJumpCount; i++)
        {
            int recipient = i % playerCount;
            SetPermissionCount(recipient, GetPermissionCount(recipient) + 1);
            nextRefillPlayer = (recipient + 1) % playerCount;
        }

        Debug.Log($"Jump permissions initialized ({playerCount} players, J={stageJumpCount}): {FormatPermissions()}. Next refill: {GetPlayerLetter(nextRefillPlayer)}");
    }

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

    private static string GetPlayerLetter(int index) => ((char)('A' + index)).ToString();

    private void OnValidate()
    {
        playerCount = Mathf.Clamp(playerCount, 2, 4);
        stageJumpCount = Mathf.Clamp(stageJumpCount, 1, 4);
    }
}


