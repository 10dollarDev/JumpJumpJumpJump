using System;
using JumpJumpJumpJump.ChapterB;
using Unity.Netcode;
using UnityEngine;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine.InputSystem;
#endif

// 참가자의 입장 슬롯과 개인 회복 오브젝트에 같은 색 순서를 사용합니다.
public enum JumpPlayerColor { Red, Blue, Yellow, Green }

[RequireComponent(typeof(NetworkObject), typeof(PlayerJump))]
public class JumpPermissionManager : NetworkBehaviour
{
    internal struct JumpBalances : INetworkSerializable, IEquatable<JumpBalances>
    {
        public int PlayerCount;
        public int OperatorSlotPlusOne;
        public int Red;
        public int Blue;
        public int Yellow;
        public int Green;

        public int Get(int index) => index switch
        {
            0 => Red,
            1 => Blue,
            2 => Yellow,
            3 => Green,
            _ => 0
        };

        public void Set(int index, int value)
        {
            switch (index)
            {
                case 0: Red = value; break;
                case 1: Blue = value; break;
                case 2: Yellow = value; break;
                case 3: Green = value; break;
            }
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref PlayerCount);
            serializer.SerializeValue(ref OperatorSlotPlusOne);
            serializer.SerializeValue(ref Red);
            serializer.SerializeValue(ref Blue);
            serializer.SerializeValue(ref Yellow);
            serializer.SerializeValue(ref Green);
        }

        public bool Equals(JumpBalances other) => PlayerCount == other.PlayerCount
            && OperatorSlotPlusOne == other.OperatorSlotPlusOne
            && Red == other.Red && Blue == other.Blue && Yellow == other.Yellow && Green == other.Green;

        public override bool Equals(object obj) => obj is JumpBalances other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(PlayerCount, OperatorSlotPlusOne, Red, Blue, Yellow, Green);
    }

    public const int TeamJumpCapacity = 4;
    private static readonly Color[] PlayerColors =
    {
        new(1f, 0.28f, 0.28f), new(0.28f, 0.62f, 1f),
        new(1f, 0.83f, 0.18f), new(0.28f, 0.86f, 0.48f)
    };

    [SerializeField, Range(2, 4), Tooltip("에디터 단독 테스트의 참가자 수")]
    private int playerCount = 2;
    [SerializeField]
    private PlayerJump playerJump;

    // 참가 인원과 전체 잔량을 한 상태로 보내 전원 회복의 중간 결과가 보이지 않게 합니다.
    private readonly NetworkVariable<JumpBalances> balances =
        new(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    // 참가자들은 각자 접지를 판정하는 대신 호스트의 점프 가능 상태를 표시합니다.
    private readonly NetworkVariable<bool> jumpAvailable = new(false);
    private bool onlineManaged;
    private LabShutterStage shutterStage;
    private LabGravityStage gravityStage;
    private int operatorSlot = -1;
    private bool gameplayEnabled = true;
    private int lastJumpFrame = -1;

    public int PlayerCount => IsSpawned ? balances.Value.PlayerCount : 0;
    public int OperatorSlot => IsSpawned ? balances.Value.OperatorSlotPlusOne - 1 : -1;
    public bool IsJumpAvailable => IsSpawned && gameplayEnabled && jumpAvailable.Value;
    public event Action JumpStateChanged;
    public event Action PermissionsGranted;

    private void Awake()
    {
        if (!playerJump) playerJump = GetComponent<PlayerJump>();
        shutterStage = GetComponent<LabShutterStage>();
        gravityStage = GetComponent<LabGravityStage>();
    }

    // 온라인 초기화는 전원 로딩이 끝난 뒤 실제 참가 인원으로 실행합니다.
    public void PrepareOnlineGame()
    {
        onlineManaged = true;
        gameplayEnabled = false;
    }

    public override void OnNetworkSpawn()
    {
        balances.OnValueChanged += OnBalancesChanged;
        jumpAvailable.OnValueChanged += OnJumpAvailabilityChanged;
        if (IsServer && !onlineManaged) ResetForStageRestart();
        JumpStateChanged?.Invoke();
    }

    public override void OnNetworkDespawn()
    {
        balances.OnValueChanged -= OnBalancesChanged;
        jumpAvailable.OnValueChanged -= OnJumpAvailabilityChanged;
        JumpStateChanged?.Invoke();
    }

    private void OnBalancesChanged(JumpBalances previous, JumpBalances current) => JumpStateChanged?.Invoke();

    private void OnJumpAvailabilityChanged(bool previous, bool current) => JumpStateChanged?.Invoke();

    public bool InitializeOnlineGame(int count, int phaseOperatorSlot = -1)
    {
        if (!IsSpawned || !IsServer || count < 2 || count > 4
            || phaseOperatorSlot < -1 || phaseOperatorSlot >= count) return false;
        playerCount = count;
        operatorSlot = phaseOperatorSlot;
        ResetForStageRestart();
        return true;
    }

    // 통신 대기, 재시도, 클리어 상태에서는 점프와 회복을 잠급니다.
    public void SetGameplayEnabled(bool enabled)
    {
        if (gameplayEnabled == enabled) return;
        gameplayEnabled = enabled;
        if (IsSpawned && IsServer) UpdateJumpAvailability();
        else JumpStateChanged?.Invoke();
    }

    private void FixedUpdate()
    {
        if (IsSpawned && IsServer && gameplayEnabled) UpdateJumpAvailability();
    }

    // 값이 달라질 때만 보내므로 이동 중에도 동일한 상태를 반복 전송하지 않습니다.
    private void UpdateJumpAvailability()
    {
        bool available = CanModify() && (gravityStage ? gravityStage.CanFlip
            : shutterStage ? shutterStage.CanJump : playerJump && playerJump.CanJumpFromCurrentState());
        if (jumpAvailable.Value != available) jumpAvailable.Value = available;
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    // 기존 단독 테스트의 Q/W/E/R 입력입니다.
    private void Update()
    {
        if (onlineManaged || !gameplayEnabled || !IsSpawned || !IsServer || Keyboard.current == null) return;
        Keyboard keyboard = Keyboard.current;
        ProcessPlayerInput(0, keyboard.qKey.wasPressedThisFrame, keyboard.qKey.wasReleasedThisFrame);
        ProcessPlayerInput(1, keyboard.wKey.wasPressedThisFrame, keyboard.wKey.wasReleasedThisFrame);
        if (playerCount >= 3) ProcessPlayerInput(2, keyboard.eKey.wasPressedThisFrame, keyboard.eKey.wasReleasedThisFrame);
        if (playerCount >= 4) ProcessPlayerInput(3, keyboard.rKey.wasPressedThisFrame, keyboard.rKey.wasReleasedThisFrame);
    }

    private void ProcessPlayerInput(int playerIndex, bool pressed, bool released)
    {
        if (pressed) TryUsePermission(playerIndex);
        if (released) playerJump.ReleaseJumpForPlayer(playerIndex);
    }
#endif

    // 호스트에서 본인 점프가 실제로 시작된 경우에만 잔량 1개를 차감합니다.
    public bool TryUsePermission(int playerIndex)
    {
        if (!CanModify() || playerIndex < 0 || playerIndex >= PlayerCount
            || (!gravityStage && lastJumpFrame == Time.frameCount)) return false;

        JumpBalances current = balances.Value;
        int remaining = current.Get(playerIndex);
        if (remaining <= 0) return false;
        bool jumped = gravityStage ? gravityStage.TryFlip(playerIndex)
            : shutterStage ? shutterStage.TryJump(playerIndex)
            : playerJump && playerJump.TryJumpFromPermission(playerIndex);
        if (!jumped) return false;

        current.Set(playerIndex, remaining - 1);
        lastJumpFrame = Time.frameCount;
        balances.Value = current;
        return true;
    }

    // 개인 회복은 1개, 전원 회복은 모두 상한까지 채웁니다. 가득 차도 아이템은 획득합니다.
    public bool TryRecover(bool wholeTeam, JumpPlayerColor color)
    {
        if (!CanModify()) return false;

        JumpBalances current = balances.Value;
        JumpBalances recovered = current;
        if (wholeTeam)
        {
            recovered = GetStartingBalances(current.PlayerCount, OperatorSlot);
        }
        else
        {
            int recipient = (int)ResolveRecoveryColor(color, current.PlayerCount, OperatorSlot);
            int capacity = GetCapacity(recipient);
            if (capacity == 0) return false;
            recovered.Set(recipient, Mathf.Min(current.Get(recipient) + 1, capacity));
        }

        if (!recovered.Equals(current))
        {
            // 획득 전에 보낸 누르기가 새 점프권을 소비하지 않게 입력 구간을 먼저 바꿉니다.
            PermissionsGranted?.Invoke();
            balances.Value = recovered;
        }
        return true;
    }

    private bool CanModify() => gameplayEnabled && IsSpawned && IsServer && PlayerCount >= 2;

    public int GetRemainingCount(int playerIndex) => IsSpawned ? balances.Value.Get(playerIndex) : 0;

    public int GetCapacity(int playerIndex) => GetStartingCapacity(PlayerCount, playerIndex, OperatorSlot);

    // 예를 들어 3인에서 순서대로 네 개를 나누면 빨강만 두 개를 가집니다.
    public static int GetStartingCapacity(int count, int playerIndex, int excludedSlot = -1)
    {
        if (count < 2 || count > 4 || playerIndex < 0 || playerIndex >= count || playerIndex == excludedSlot) return 0;
        if (excludedSlot < 0 || excludedSlot >= count)
            return TeamJumpCapacity / count + (playerIndex < TeamJumpCapacity % count ? 1 : 0);
        // 색 전환 담당을 건너뛰고 남은 참가자에게 기존 순서대로 네 개를 나눕니다.
        int jumperCount = count - 1;
        int jumperIndex = playerIndex > excludedSlot ? playerIndex - 1 : playerIndex;
        return TeamJumpCapacity / jumperCount + (jumperIndex < TeamJumpCapacity % jumperCount ? 1 : 0);
    }

    public static JumpPlayerColor ResolveRecoveryColor(JumpPlayerColor color, int count, int excludedSlot = -1)
    {
        if (count == 2 && color == JumpPlayerColor.Yellow) color = JumpPlayerColor.Blue;
        if (count < 4 && color == JumpPlayerColor.Green) color = JumpPlayerColor.Red;
        return (int)color == excludedSlot ? excludedSlot == 0 ? JumpPlayerColor.Blue : JumpPlayerColor.Red : color;
    }

    public static Color GetPlayerColor(JumpPlayerColor color)
    {
        int index = (int)color;
        return index >= 0 && index < PlayerColors.Length ? PlayerColors[index] : Color.white;
    }

    private static JumpBalances GetStartingBalances(int count, int excludedSlot) => new()
    {
        PlayerCount = count,
        OperatorSlotPlusOne = excludedSlot + 1,
        Red = GetStartingCapacity(count, 0, excludedSlot),
        Blue = GetStartingCapacity(count, 1, excludedSlot),
        Yellow = GetStartingCapacity(count, 2, excludedSlot),
        Green = GetStartingCapacity(count, 3, excludedSlot)
    };

    // 착지에서는 이 함수를 호출하지 않습니다. 한 시도를 새로 시작할 때만 전체를 복구합니다.
    public void ResetForStageRestart()
    {
        if (!IsSpawned || !IsServer) return;
        lastJumpFrame = -1;
        playerJump.ResetForStageRestart();
        PermissionsGranted?.Invoke();
        balances.Value = GetStartingBalances(playerCount, operatorSlot);
        UpdateJumpAvailability();

        foreach (var pickup in FindObjectsByType<JumpPermissionPickup>(FindObjectsSortMode.None))
        {
            if (pickup.gameObject.scene == gameObject.scene) pickup.ResetForAttempt(playerCount);
        }
    }

#if UNITY_EDITOR
    // 단독 테스트에서만 Inspector 메뉴로 참가 인원을 바꿀 수 있습니다.
    [ContextMenu("Player Count/2 Players (Q/W)")]
    private void SetTwoPlayers() => ConfigurePlayerCount(2);

    [ContextMenu("Player Count/3 Players (Q/W/E)")]
    private void SetThreePlayers() => ConfigurePlayerCount(3);

    [ContextMenu("Player Count/4 Players (Q/W/E/R)")]
    private void SetFourPlayers() => ConfigurePlayerCount(4);

    private void ConfigurePlayerCount(int count)
    {
        if (onlineManaged) return;
        playerCount = count;
        if (IsSpawned && IsServer) ResetForStageRestart();
        UnityEditor.EditorUtility.SetDirty(this);
    }
#endif
}
