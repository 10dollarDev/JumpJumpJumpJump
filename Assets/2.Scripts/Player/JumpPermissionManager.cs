using System;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

public struct BasicJumpPermission : INetworkSerializable, IEquatable<BasicJumpPermission>
{
    public int PlayerIndex;
    public bool IsReserved;

    public BasicJumpPermission(int playerIndex, bool isReserved)
    {
        PlayerIndex = playerIndex;
        IsReserved = isReserved;
    }

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref PlayerIndex);
        serializer.SerializeValue(ref IsReserved);
    }

    public bool Equals(BasicJumpPermission other) =>
        PlayerIndex == other.PlayerIndex && IsReserved == other.IsReserved;

    public override bool Equals(object obj) =>
        obj is BasicJumpPermission other && Equals(other);

    public override int GetHashCode() => (PlayerIndex * 397) ^ IsReserved.GetHashCode();
}

public struct OneTimeJumpPermission : INetworkSerializable, IEquatable<OneTimeJumpPermission>
{
    public int PlayerIndex;
    public ulong PickupNetworkObjectId;

    public OneTimeJumpPermission(int playerIndex, ulong pickupNetworkObjectId)
    {
        PlayerIndex = playerIndex;
        PickupNetworkObjectId = pickupNetworkObjectId;
    }

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref PlayerIndex);
        serializer.SerializeValue(ref PickupNetworkObjectId);
    }

    public bool Equals(OneTimeJumpPermission other) =>
        PlayerIndex == other.PlayerIndex && PickupNetworkObjectId == other.PickupNetworkObjectId;

    public override bool Equals(object obj) =>
        obj is OneTimeJumpPermission other && Equals(other);

    public override int GetHashCode() =>
        (PlayerIndex * 397) ^ PickupNetworkObjectId.GetHashCode();
}

[RequireComponent(typeof(NetworkObject))]
[RequireComponent(typeof(PlayerJump))]
public class JumpPermissionManager : NetworkBehaviour
{
    [SerializeField, Range(2, 4)]
    private int playerCount = 2;

    [SerializeField]
    private PlayerJump playerJump;

    private readonly NetworkList<BasicJumpPermission> basicPermissions =
        new(null, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private readonly NetworkList<OneTimeJumpPermission> oneTimePermissions =
        new(null, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private readonly NetworkVariable<bool> hasPerformedFirstJump =
        new(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private readonly NetworkVariable<bool> initialJumpLocked =
        new(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private int lastJumpFrame = -1;

    public int PlayerCount => playerCount;
    public int StageJumpCount => playerCount;
    public bool HasPerformedFirstJump => hasPerformedFirstJump.Value;
    public bool IsInitialJumpLocked => initialJumpLocked.Value;
    public int OneTimePermissionCount => oneTimePermissions.Count;

    private void Awake()
    {
        if (playerJump == null)
            playerJump = GetComponent<PlayerJump>();
    }

    public override void OnNetworkSpawn()
    {
        if (!IsServer)
            return;

        ResetForStageRestart();
    }

    private void FixedUpdate()
    {
        if (!IsSpawned || !IsServer || hasPerformedFirstJump.Value)
            return;

        initialJumpLocked.Value = !playerJump.CanStartInitialJump();
    }

    private void Update()
    {
        if (!IsSpawned || !IsServer || Keyboard.current == null)
            return;

        Keyboard keyboard = Keyboard.current;
        ProcessPlayerInput(0, keyboard.qKey.wasPressedThisFrame, keyboard.qKey.wasReleasedThisFrame);
        ProcessPlayerInput(1, keyboard.wKey.wasPressedThisFrame, keyboard.wKey.wasReleasedThisFrame);
        if (playerCount >= 3)
            ProcessPlayerInput(2, keyboard.eKey.wasPressedThisFrame, keyboard.eKey.wasReleasedThisFrame);
        if (playerCount >= 4)
            ProcessPlayerInput(3, keyboard.rKey.wasPressedThisFrame, keyboard.rKey.wasReleasedThisFrame);
    }

    private void ProcessPlayerInput(int playerIndex, bool pressed, bool released)
    {
        if (pressed)
            TryUsePermission(playerIndex);

        if (released)
            playerJump.ReleaseJumpForPlayer(playerIndex);
    }

    public bool TryUsePermission(int playerIndex)
    {
        if (!IsSpawned || !IsServer || playerJump == null ||
            playerIndex < 0 || playerIndex >= playerCount ||
            lastJumpFrame == Time.frameCount ||
            initialJumpLocked.Value)
        {
            return false;
        }

        bool isFirstJumpThisLanding = !hasPerformedFirstJump.Value;
        if (isFirstJumpThisLanding && !playerJump.CanStartInitialJump())
            return false;

        int basicSlotIndex = -1;
        int oneTimeIndex = -1;
        if (isFirstJumpThisLanding)
        {
            basicSlotIndex = FindActiveBasicPermission(playerIndex);
            if (basicSlotIndex < 0)
                return false;
        }
        else
        {
            // Airborne jumps are granted only by collected one-time items.
            oneTimeIndex = FindOneTimePermission(playerIndex);
            if (oneTimeIndex < 0)
                return false;
        }

        if (!playerJump.TryJumpFromPermission(playerIndex))
            return false;

        if (isFirstJumpThisLanding)
        {
            hasPerformedFirstJump.Value = true;
            initialJumpLocked.Value = false;
        }

        if (basicSlotIndex >= 0)
        {
            // Each player has one basic jump opportunity per landing cycle.
            BasicJumpPermission permission = basicPermissions[basicSlotIndex];
            permission.IsReserved = true;
            basicPermissions[basicSlotIndex] = permission;
        }
        else
        {
            OneTimeJumpPermission permission = oneTimePermissions[oneTimeIndex];
            oneTimePermissions.RemoveAt(oneTimeIndex);
            RestorePickup(permission.PickupNetworkObjectId);
        }

        lastJumpFrame = Time.frameCount;
        return true;
    }

    public bool TryGrantOneTimePermission(int playerIndex, ulong pickupNetworkObjectId)
    {
        if (!IsSpawned || !IsServer || playerIndex < 0 || playerIndex >= playerCount)
            return false;

        for (int i = 0; i < oneTimePermissions.Count; i++)
        {
            if (oneTimePermissions[i].PickupNetworkObjectId == pickupNetworkObjectId)
                return false;
        }

        oneTimePermissions.Add(new OneTimeJumpPermission(playerIndex, pickupNetworkObjectId));
        return true;
    }

    public void OnPlayerLanded()
    {
        if (!IsServer)
            return;

        for (int i = 0; i < basicPermissions.Count; i++)
        {
            BasicJumpPermission permission = basicPermissions[i];
            if (permission.IsReserved)
            {
                permission.IsReserved = false;
                basicPermissions[i] = permission;
            }
        }

        // Keep the basic HUD in the players' entry order after every landing.
        for (int i = 1; i < basicPermissions.Count; i++)
        {
            BasicJumpPermission current = basicPermissions[i];
            int insertAt = i;
            while (insertAt > 0 && basicPermissions[insertAt - 1].PlayerIndex > current.PlayerIndex)
            {
                basicPermissions[insertAt] = basicPermissions[insertAt - 1];
                insertAt--;
            }

            basicPermissions[insertAt] = current;
        }

        hasPerformedFirstJump.Value = false;
        initialJumpLocked.Value = false;
    }

    public int GetBasicPermissionOwner(int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= basicPermissions.Count)
            return -1;

        return basicPermissions[slotIndex].PlayerIndex;
    }

    public bool IsBasicPermissionReserved(int slotIndex)
    {
        return slotIndex >= 0 && slotIndex < basicPermissions.Count &&
               basicPermissions[slotIndex].IsReserved;
    }

    public int GetBasicOwnedCount(int playerIndex)
    {
        int count = 0;
        for (int i = 0; i < basicPermissions.Count; i++)
        {
            if (basicPermissions[i].PlayerIndex == playerIndex)
                count++;
        }

        return count;
    }

    public int GetBasicActiveCount(int playerIndex)
    {
        int count = 0;
        for (int i = 0; i < basicPermissions.Count; i++)
        {
            BasicJumpPermission permission = basicPermissions[i];
            if (permission.PlayerIndex == playerIndex && !permission.IsReserved)
                count++;
        }

        return count;
    }

    public int GetBasicReservedCount(int playerIndex)
    {
        int count = 0;
        for (int i = 0; i < basicPermissions.Count; i++)
        {
            BasicJumpPermission permission = basicPermissions[i];
            if (permission.PlayerIndex == playerIndex && permission.IsReserved)
                count++;
        }

        return count;
    }

    public int GetOneTimeCount(int playerIndex)
    {
        int count = 0;
        for (int i = 0; i < oneTimePermissions.Count; i++)
        {
            if (oneTimePermissions[i].PlayerIndex == playerIndex)
                count++;
        }

        return count;
    }

    public bool CanPlayerJumpNow(int playerIndex)
    {
        if (playerIndex < 0 || playerIndex >= playerCount || initialJumpLocked.Value)
            return false;

        if (!hasPerformedFirstJump.Value)
            return playerJump != null &&
                   playerJump.CanStartInitialJump() &&
                   GetBasicActiveCount(playerIndex) > 0;

        return GetOneTimeCount(playerIndex) > 0;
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
            ResetForStageRestart();

#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(this);
#endif
    }

    public void ResetForStageRestart()
    {
        if (!IsSpawned || !IsServer)
            return;

        RestoreAllOneTimePickups();
        oneTimePermissions.Clear();
        basicPermissions.Clear();

        for (int i = 0; i < playerCount; i++)
        {
            basicPermissions.Add(new BasicJumpPermission(i, false));
        }

        hasPerformedFirstJump.Value = false;
        playerJump.ResetForStageRestart();
        initialJumpLocked.Value = !playerJump.CanStartInitialJump();
        lastJumpFrame = -1;
    }

    private int FindActiveBasicPermission(int playerIndex)
    {
        for (int i = 0; i < basicPermissions.Count; i++)
        {
            BasicJumpPermission permission = basicPermissions[i];
            if (permission.PlayerIndex == playerIndex && !permission.IsReserved)
                return i;
        }

        return -1;
    }

    private int FindOneTimePermission(int playerIndex)
    {
        for (int i = 0; i < oneTimePermissions.Count; i++)
        {
            if (oneTimePermissions[i].PlayerIndex == playerIndex)
                return i;
        }

        return -1;
    }

    private void RestoreAllOneTimePickups()
    {
        for (int i = 0; i < oneTimePermissions.Count; i++)
            RestorePickup(oneTimePermissions[i].PickupNetworkObjectId);
    }

    private void RestorePickup(ulong networkObjectId)
    {
        NetworkManager manager = NetworkManager.Singleton;
        if (manager == null ||
            !manager.SpawnManager.SpawnedObjects.TryGetValue(networkObjectId, out NetworkObject networkObject))
        {
            return;
        }

        if (networkObject.TryGetComponent(out JumpPermissionPickup pickup))
            pickup.RestoreOnServer();
    }

    private void OnValidate()
    {
        playerCount = Mathf.Clamp(playerCount, 2, 4);
    }
}
