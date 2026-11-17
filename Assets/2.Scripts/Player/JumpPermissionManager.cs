using System;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

// 참가자별 기본 점프 기회와 이번 착지 주기의 사용 여부를 동기화합니다.
public struct BasicJumpPermission : INetworkSerializable, IEquatable<BasicJumpPermission>
{
    public int PlayerIndex;
    public bool IsReserved;

    // 기본 권한의 소유자와 사용 상태를 지정합니다.
    public BasicJumpPermission(int playerIndex, bool isReserved)
    {
        PlayerIndex = playerIndex;
        IsReserved = isReserved;
    }

    // 기본 권한의 두 값을 같은 순서로 송수신합니다.
    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref PlayerIndex);
        serializer.SerializeValue(ref IsReserved);
    }

    // 소유자와 사용 상태가 같은 권한인지 비교합니다.
    public bool Equals(BasicJumpPermission other) =>
        PlayerIndex == other.PlayerIndex && IsReserved == other.IsReserved;

    // 객체 비교도 기본 권한의 값 비교를 사용합니다.
    public override bool Equals(object obj) =>
        obj is BasicJumpPermission other && Equals(other);

    // 값 비교에 사용한 두 값으로 해시를 만듭니다.
    public override int GetHashCode() => (PlayerIndex * 397) ^ IsReserved.GetHashCode();
}

// 아이템에서 얻은 추가 점프 권한과 원래 아이템의 식별자를 동기화합니다.
public struct OneTimeJumpPermission : INetworkSerializable, IEquatable<OneTimeJumpPermission>
{
    public int PlayerIndex;
    public ulong PickupNetworkObjectId;

    // 일회성 권한의 소유자와 복원할 아이템을 지정합니다.
    public OneTimeJumpPermission(int playerIndex, ulong pickupNetworkObjectId)
    {
        PlayerIndex = playerIndex;
        PickupNetworkObjectId = pickupNetworkObjectId;
    }

    // 소유자와 아이템 식별자를 같은 순서로 송수신합니다.
    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref PlayerIndex);
        serializer.SerializeValue(ref PickupNetworkObjectId);
    }

    // 소유자와 원본 아이템이 같은 권한인지 비교합니다.
    public bool Equals(OneTimeJumpPermission other) =>
        PlayerIndex == other.PlayerIndex && PickupNetworkObjectId == other.PickupNetworkObjectId;

    // 객체 비교도 일회성 권한의 값 비교를 사용합니다.
    public override bool Equals(object obj) =>
        obj is OneTimeJumpPermission other && Equals(other);

    // 소유자와 아이템 식별자로 해시를 만듭니다.
    public override int GetHashCode() =>
        (PlayerIndex * 397) ^ PickupNetworkObjectId.GetHashCode();
}

[RequireComponent(typeof(NetworkObject))]
[RequireComponent(typeof(PlayerJump))]
public class JumpPermissionManager : NetworkBehaviour
{
    [SerializeField, Range(2, 4)]
    private int playerCount = 2;

    [SerializeField, Range(1, 4), Tooltip("참가자 전체가 나눠 사용할 기본 점프 권한의 총개수")]
    private int stageJumpCount = 4;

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

    private readonly NetworkVariable<int> synchronizedPlayerCount = new(2);
    private readonly NetworkVariable<int> nextRefillPlayer = new(0);
    private bool onlineManaged;
    private bool gameplayEnabled = true;
    private int lastJumpFrame = -1;

    public int PlayerCount => IsSpawned ? synchronizedPlayerCount.Value : playerCount;
    public int StageJumpCount => IsSpawned ? basicPermissions.Count : stageJumpCount;
    public int NextRefillPlayerIndex => nextRefillPlayer.Value;
    public bool HasPerformedFirstJump => hasPerformedFirstJump.Value;
    public bool IsInitialJumpLocked => initialJumpLocked.Value;
    public int OneTimePermissionCount => oneTimePermissions.Count;
    public event Action PermissionsGranted;

    // 온라인에서는 실제 참가 인원과 전체 로딩 완료를 기다리고 단독 입력을 중지합니다.
    public void PrepareOnlineGame()
    {
        onlineManaged = true;
        gameplayEnabled = false;
    }

    // 호스트가 실제 방 인원을 적용하고 팀원의 새 권한 규칙으로 스테이지를 초기화합니다.
    public bool InitializeOnlineGame(int count)
    {
        if (!IsSpawned || !IsServer || count < 2 || count > 4) return false;
        playerCount = count;
        synchronizedPlayerCount.Value = count;
        ResetForStageRestart();
        return true;
    }

    // 로딩·연결 대기 중에는 권한 사용과 아이템 획득·착지 보충을 잠급니다.
    public void SetGameplayEnabled(bool enabled) => gameplayEnabled = enabled;

    // 같은 공유 캐릭터의 점프 컴포넌트를 확보합니다.
    private void Awake()
    {
        if (playerJump == null)
            playerJump = GetComponent<PlayerJump>();
    }

    // 단독 테스트만 즉시 초기화하고 온라인은 컨트롤러의 준비 완료 신호를 기다립니다.
    public override void OnNetworkSpawn()
    {
        if (!IsServer || onlineManaged)
            return;

        synchronizedPlayerCount.Value = playerCount;
        ResetForStageRestart();
    }

    // 호스트가 첫 점프의 지면·코요테 타임 조건을 검사해 잠금 상태를 동기화합니다.
    private void FixedUpdate()
    {
        if (!gameplayEnabled || !IsSpawned || !IsServer || hasPerformedFirstJump.Value)
            return;

        initialJumpLocked.Value = !playerJump.CanStartInitialJump();
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    // Q/W/E/R 누르기·떼기는 기존 단독 테스트에서만 사용합니다.
    private void Update()
    {
        if (onlineManaged || !gameplayEnabled || !IsSpawned || !IsServer || Keyboard.current == null)
            return;

        Keyboard keyboard = Keyboard.current;
        ProcessPlayerInput(0, keyboard.qKey.wasPressedThisFrame, keyboard.qKey.wasReleasedThisFrame);
        ProcessPlayerInput(1, keyboard.wKey.wasPressedThisFrame, keyboard.wKey.wasReleasedThisFrame);
        if (playerCount >= 3)
            ProcessPlayerInput(2, keyboard.eKey.wasPressedThisFrame, keyboard.eKey.wasReleasedThisFrame);
        if (playerCount >= 4)
            ProcessPlayerInput(3, keyboard.rKey.wasPressedThisFrame, keyboard.rKey.wasReleasedThisFrame);
    }

    // 단독 테스트의 누르기는 권한 사용으로, 떼기는 가변 점프 종료로 전달합니다.
    private void ProcessPlayerInput(int playerIndex, bool pressed, bool released)
    {
        if (pressed)
            TryUsePermission(playerIndex);

        if (released)
            playerJump.ReleaseJumpForPlayer(playerIndex);
    }
#endif

    // 호스트가 남은 기본 권한을 먼저 사용하고, 없으면 지상·공중 모두 일회성 권한을 사용합니다.
    public bool TryUsePermission(int playerIndex)
    {
        if (!gameplayEnabled || !IsSpawned || !IsServer || playerJump == null ||
            playerIndex < 0 || playerIndex >= playerCount ||
            lastJumpFrame == Time.frameCount ||
            initialJumpLocked.Value)
        {
            return false;
        }

        bool isFirstJumpThisLanding = !hasPerformedFirstJump.Value;
        if (isFirstJumpThisLanding && !playerJump.CanStartInitialJump())
            return false;

        // 착지 전이라도 해당 참가자의 미사용 기본 권한이 있으면 연속 점프에 사용합니다.
        int basicSlotIndex = FindActiveBasicPermission(playerIndex);
        int oneTimeIndex = -1;
        if (basicSlotIndex < 0)
        {
            // 기본 권한이 없으면 첫 점프도 일회성 권한으로 시작할 수 있습니다.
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
            // 기본 권한은 이번 착지 주기에서 사용한 상태로 기록합니다.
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

    // 같은 아이템의 중복 획득을 막고 해당 참가자에게 일회성 권한을 부여합니다.
    public bool TryGrantOneTimePermission(int playerIndex, ulong pickupNetworkObjectId)
    {
        if (!gameplayEnabled || !IsSpawned || !IsServer || playerIndex < 0 || playerIndex >= playerCount)
            return false;

        for (int i = 0; i < oneTimePermissions.Count; i++)
        {
            if (oneTimePermissions[i].PickupNetworkObjectId == pickupNetworkObjectId)
                return false;
        }

        oneTimePermissions.Add(new OneTimeJumpPermission(playerIndex, pickupNetworkObjectId));
        // 아이템 획득 전의 지연 입력이 새 권한을 소비하지 않도록 온라인에 알립니다.
        PermissionsGranted?.Invoke();
        return true;
    }

    // 착지하면 남은 기본 권한은 보존하고 사용한 수만 순환 보충한 뒤 알립니다.
    public void OnPlayerLanded()
    {
        if (!gameplayEnabled || !IsServer)
            return;

        int personalCap = Mathf.CeilToInt((float)basicPermissions.Count / playerCount);
        for (int i = 0; i < basicPermissions.Count; i++)
        {
            BasicJumpPermission permission = basicPermissions[i];
            if (!permission.IsReserved) continue;

            // 다음 참가자부터 검사하되 개인 상한에 도달한 참가자는 건너뜁니다.
            for (int checkedPlayers = 0; checkedPlayers < playerCount; checkedPlayers++)
            {
                int candidate = nextRefillPlayer.Value;
                nextRefillPlayer.Value = (candidate + 1) % playerCount;
                if (GetBasicActiveCount(candidate) >= personalCap) continue;

                basicPermissions[i] = new BasicJumpPermission(candidate, false);
                break;
            }
        }

        // 착지 후 기본 권한의 표시 순서를 참가자의 입장 순서로 유지합니다.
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
        PermissionsGranted?.Invoke();
    }

    // 표시할 기본 권한 슬롯의 소유자를 읽습니다.
    public int GetBasicPermissionOwner(int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= basicPermissions.Count)
            return -1;

        return basicPermissions[slotIndex].PlayerIndex;
    }

    // 이번 착지 주기에서 이미 사용한 기본 권한인지 읽습니다.
    public bool IsBasicPermissionReserved(int slotIndex)
    {
        return slotIndex >= 0 && slotIndex < basicPermissions.Count &&
               basicPermissions[slotIndex].IsReserved;
    }

    // 참가자가 가진 기본 권한의 전체 수를 셉니다.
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

    // 아직 사용하지 않은 기본 권한의 수를 셉니다.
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

    // 이번 착지 주기에서 사용한 기본 권한의 수를 셉니다.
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

    // 참가자가 획득하고 아직 소비하지 않은 일회성 권한의 수를 셉니다.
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

    // 진행·첫 점프의 지면 조건과 남은 기본·일회성 권한으로 사용 가능 여부를 검사합니다.
    public bool CanPlayerJumpNow(int playerIndex)
    {
        if (!gameplayEnabled || playerIndex < 0 || playerIndex >= PlayerCount || initialJumpLocked.Value)
            return false;

        if (!hasPerformedFirstJump.Value)
            return playerJump != null &&
                   playerJump.CanStartInitialJump() &&
                   (GetBasicActiveCount(playerIndex) > 0 || GetOneTimeCount(playerIndex) > 0);

        return GetBasicActiveCount(playerIndex) > 0 || GetOneTimeCount(playerIndex) > 0;
    }

#if UNITY_EDITOR
    // 단독 테스트의 참가 인원을 2명으로 설정합니다.
    [ContextMenu("Player Count/2 Players (Q/W)")]
    private void SetTwoPlayers() => ConfigurePlayerCount(2);

    // 단독 테스트의 참가 인원을 3명으로 설정합니다.
    [ContextMenu("Player Count/3 Players (Q/W/E)")]
    private void SetThreePlayers() => ConfigurePlayerCount(3);

    // 단독 테스트의 참가 인원을 4명으로 설정합니다.
    [ContextMenu("Player Count/4 Players (Q/W/E/R)")]
    private void SetFourPlayers() => ConfigurePlayerCount(4);

    // 온라인에서는 수동 변경을 막고 단독 테스트에서만 인원을 다시 적용합니다.
    private void ConfigurePlayerCount(int count)
    {
        if (onlineManaged) return;
        playerCount = Mathf.Clamp(count, 2, 4);
        if (IsSpawned && IsServer)
        {
            synchronizedPlayerCount.Value = playerCount;
            ResetForStageRestart();
        }

        UnityEditor.EditorUtility.SetDirty(this);
    }
#endif

    // 남은 아이템을 복원하고 설정한 총 기본 권한을 참가자에게 순환 배분합니다.
    public void ResetForStageRestart()
    {
        if (!IsSpawned || !IsServer)
            return;

        RestoreAllOneTimePickups();
        oneTimePermissions.Clear();
        basicPermissions.Clear();

        nextRefillPlayer.Value = 0;
        for (int i = 0; i < stageJumpCount; i++)
        {
            int recipient = i % playerCount;
            basicPermissions.Add(new BasicJumpPermission(recipient, false));
            nextRefillPlayer.Value = (recipient + 1) % playerCount;
        }

        hasPerformedFirstJump.Value = false;
        playerJump.ResetForStageRestart();
        initialJumpLocked.Value = !playerJump.CanStartInitialJump();
        lastJumpFrame = -1;
        PermissionsGranted?.Invoke();
    }

    // 참가자의 아직 사용하지 않은 기본 권한 위치를 찾습니다.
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

    // 참가자의 일회성 권한 중 먼저 획득한 권한 위치를 찾습니다.
    private int FindOneTimePermission(int playerIndex)
    {
        for (int i = 0; i < oneTimePermissions.Count; i++)
        {
            if (oneTimePermissions[i].PlayerIndex == playerIndex)
                return i;
        }

        return -1;
    }

    // 재시작 시 아직 남아 있는 일회성 권한의 원본 아이템들을 복원합니다.
    private void RestoreAllOneTimePickups()
    {
        for (int i = 0; i < oneTimePermissions.Count; i++)
            RestorePickup(oneTimePermissions[i].PickupNetworkObjectId);
    }

    // 일회성 권한을 사용하거나 초기화하면 해당 네트워크 아이템을 다시 표시합니다.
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

    // Inspector의 참가 인원과 기본 점프 총량을 기존 지원 범위 안으로 제한합니다.
    private void OnValidate()
    {
        playerCount = Mathf.Clamp(playerCount, 2, 4);
        stageJumpCount = Mathf.Clamp(stageJumpCount, 1, 4);
    }
}
