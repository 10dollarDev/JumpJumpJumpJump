using System;
using JumpJumpJumpJump.Audio;
using JumpJumpJumpJump.Networking;
using Unity.Netcode;
using UnityEngine;

// 참가자의 입장 슬롯과 개인 회복 오브젝트에 같은 색 순서를 사용합니다.
public enum JumpPlayerColor { Red, Blue, Yellow, Green }

[RequireComponent(typeof(NetworkObject), typeof(PlayerJump))]
public class JumpPermissionManager : NetworkBehaviour
{
    internal struct JumpBalances : INetworkSerializable, IEquatable<JumpBalances>
    {
        public int PlayerCount;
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

        public int Total => Red + Blue + Yellow + Green;

        public bool TrySpend(int slot)
        {
            if ((uint)slot >= PlayerCount || Get(slot) <= 0) return false;
            Set(slot, Get(slot) - 1);
            return true;
        }

        public bool TryRefill(int slot, int? maximum = null)
        {
            if ((uint)slot >= PlayerCount) return false;
            if (Get(slot) >= (maximum ?? GetStartingCapacity(PlayerCount, slot))) return false;
            Set(slot, Get(slot) + 1);
            return true;
        }

        public bool RefillAll()
        {
            var full = GetStartingBalances(PlayerCount);
            if (Equals(full)) return false;
            this = full;
            return true;
        }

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
            serializer.SerializeValue(ref Red);
            serializer.SerializeValue(ref Blue);
            serializer.SerializeValue(ref Yellow);
            serializer.SerializeValue(ref Green);
        }

        public bool Equals(JumpBalances other) => PlayerCount == other.PlayerCount
            && Red == other.Red && Blue == other.Blue && Yellow == other.Yellow && Green == other.Green;

        public override bool Equals(object obj) => obj is JumpBalances other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(PlayerCount, Red, Blue, Yellow, Green);
    }

    public const int TeamJumpCapacity = 4;
    private static readonly Color[] PlayerColors =
    {
        new(1f, 0.28f, 0.28f), new(0.28f, 0.62f, 1f),
        new(1f, 0.83f, 0.18f), new(0.28f, 0.86f, 0.48f)
    };

    private int playerCount;

    [SerializeField]
    private PlayerJump playerJump;

    // 참가 인원과 전체 잔량을 한 상태로 보내 전원 회복의 중간 결과가 보이지 않게 합니다.
    private readonly NetworkVariable<JumpBalances> balances =
        new(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    // 참가자들은 각자 접지를 판정하는 대신 호스트의 점프 가능 상태를 표시합니다.
    private readonly NetworkVariable<bool> jumpAvailable = new(false);
    private IStagePermissionAction permissionAction;
    private IStagePermissionDistribution permissionDistribution;
    private IStageJumpInput stageJumpInput;
    private bool gameplayEnabled = true;
    private int lastJumpFrame = -1;

    public int PlayerCount => IsSpawned ? balances.Value.PlayerCount : 0;
    public bool IsJumpAvailable => gameplayEnabled && IsSpawned && jumpAvailable.Value;
    internal bool UsesDefaultJump => permissionAction == null;
    private bool HasBalanceAuthority => IsSpawned && IsServer;
    public event Action JumpStateChanged;
    public event Action JumpVisualApproved;
    public event Action PermissionsGranted;

    private void Awake()
    {
        if (!playerJump) playerJump = GetComponent<PlayerJump>();
        stageJumpInput = GetComponent<IStageJumpInput>();
        permissionAction = GetComponent<IStagePermissionAction>();
        permissionDistribution = GetComponent<IStagePermissionDistribution>();
    }

    // 온라인 초기화는 전원 로딩이 끝난 뒤 실제 참가 인원으로 실행합니다.
    public void PrepareOnlineGame() => gameplayEnabled = false;

    public override void OnNetworkSpawn()
    {
        balances.OnValueChanged += OnBalancesChanged;
        jumpAvailable.OnValueChanged += OnJumpAvailabilityChanged;
        if (permissionDistribution != null) permissionDistribution.DistributionChanged += NotifyJumpStateChanged;
        JumpStateChanged?.Invoke();
    }

    public override void OnNetworkDespawn()
    {
        balances.OnValueChanged -= OnBalancesChanged;
        jumpAvailable.OnValueChanged -= OnJumpAvailabilityChanged;
        if (permissionDistribution != null) permissionDistribution.DistributionChanged -= NotifyJumpStateChanged;
        JumpStateChanged?.Invoke();
    }

    private void NotifyJumpStateChanged() => JumpStateChanged?.Invoke();

    private void OnBalancesChanged(JumpBalances previous, JumpBalances current) => JumpStateChanged?.Invoke();

    private void OnJumpAvailabilityChanged(bool previous, bool current) => JumpStateChanged?.Invoke();

    public bool InitializeOnlineGame(int count)
    {
        if (!IsSpawned || !IsServer || count < 2 || count > 4) return false;
        playerCount = count;
        ResetForStageRestart();
        return true;
    }

    // 통신 대기, 재시도, 클리어 상태에서는 점프와 회복을 잠급니다.
    public void SetGameplayEnabled(bool enabled)
    {
        if (gameplayEnabled == enabled) return;
        gameplayEnabled = enabled;
        if (HasBalanceAuthority) UpdateJumpAvailability();
        else JumpStateChanged?.Invoke();
    }

    private void FixedUpdate()
    {
        if (HasBalanceAuthority && gameplayEnabled) UpdateJumpAvailability();
    }

    // 값이 달라질 때만 보내므로 이동 중에도 동일한 상태를 반복 전송하지 않습니다.
    private void UpdateJumpAvailability()
    {
        bool available = CanModify() && (stageJumpInput != null
            ? stageJumpInput.CanAcceptJump : permissionAction?.CanUsePermission ?? (playerJump && playerJump.CanJumpFromCurrentState()));
        if (jumpAvailable.Value != available) jumpAvailable.Value = available;
    }

    internal void PublishStageBalances(JumpBalances next)
    {
        if (!CanModify() || next.PlayerCount != PlayerCount) return;
        if (!next.Equals(balances.Value)) balances.Value = next;
        UpdateJumpAvailability();
    }

    // 호스트에서 본인 점프가 실제로 시작된 경우에만 잔량 1개를 차감합니다.
    public bool TryUsePermission(int playerIndex)
    {
        if (!CanModify() || stageJumpInput != null || playerIndex < 0 || playerIndex >= PlayerCount
            || (lastJumpFrame == Time.frameCount && permissionAction?.AllowMultipleUsesPerFrame != true)) return false;

        JumpBalances current = balances.Value;
        if (!current.TrySpend(playerIndex)) return false;
        bool used = permissionAction?.TryUsePermission(playerIndex)
            ?? (playerJump && playerJump.TryJumpFromPermission(playerIndex));
        if (!used) return false;

        lastJumpFrame = Time.frameCount;
        balances.Value = current;
        if (permissionAction == null) PlayApprovedActionSound(playerIndex);
        return true;
    }

    // Stage simulations may call this once, after confirming an action. Role is the server's current role.
    public void PlayApprovedActionSound(int slot, string role = "", bool actualJump = true)
    {
        if (!HasBalanceAuthority || slot < 0 || slot >= PlayerCount) return;
        string setId = AudioManager.AuthoritySetId(gameObject.scene.name);
        PlayApprovedActionSoundRpc(slot, role ?? string.Empty, actualJump, setId);
    }

    [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
    private void PlayApprovedActionSoundRpc(int slot, string role, bool actualJump, string setId)
        => ReceiveApprovedAction(slot, role, actualJump, setId);

    private void ReceiveApprovedAction(int slot, string role, bool actualJump, string setId)
    {
        if (actualJump) JumpVisualApproved?.Invoke();
        AudioManager.ReceiveApprovedAction(gameObject.scene.name, slot, role, actualJump, setId);
    }

    // Use after a stage or system event has been confirmed by the authority.
    public void PlayApprovedEffect(string id)
    {
        if (!HasBalanceAuthority || string.IsNullOrEmpty(id)) return;
        PlayApprovedEffectRpc(id);
    }

    [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
    private void PlayApprovedEffectRpc(string id) => AudioManager.PlayEffect(id);

    public void PlayApprovedVisibleEffect(string id, Bounds bounds)
    {
        if (!HasBalanceAuthority || string.IsNullOrEmpty(id)) return;
        PlayApprovedVisibleEffectRpc(id, bounds.center, bounds.size);
    }

    [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
    private void PlayApprovedVisibleEffectRpc(string id, Vector3 center, Vector3 size)
        => AudioManager.PlayVisibleEffect(id, center, size);

    // 공용 픽업은 상한 상태에서도 획득하며, 실제 잔량이 바뀐 경우에만 이벤트를 보냅니다.
    internal int RemainingJumps => balances.Value.Total;

    internal bool RecoverMissing(int slot)
    {
        if (slot >= 0 && balances.Value.Get(slot) >= GetCapacity(slot)) return false;
        if (slot < 0 && balances.Value.Equals(GetStartingBalances(PlayerCount, OperatorSlot))) return false;
        return TryRecover(slot < 0, (JumpPlayerColor)Mathf.Max(0, slot));
    }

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
            int recipient = (int)ResolveRecoveryRecipient(color);
            int capacity = GetCapacity(recipient);
            if (capacity == 0) return false;
            recovered.TryRefill(recipient, capacity);
        }

        if (recovered.Equals(current)) return true;

        // 획득 전에 보낸 누르기가 새 점프권을 소비하지 않게 입력 구간을 먼저 바꿉니다.
        PermissionsGranted?.Invoke();
        balances.Value = recovered;
        PlayApprovedEffect(wholeTeam ? SoundIds.TeamRecovery : SoundIds.PersonalRecovery);
        return true;
    }

    private bool CanModify() => gameplayEnabled && HasBalanceAuthority && PlayerCount >= 2;

    // 아이템에 표시하는 색과 실제 지급 슬롯에 같은 인원수·역할 규칙을 적용합니다.
    internal JumpPlayerColor ResolveRecoveryRecipient(JumpPlayerColor color)
    {
        JumpPlayerColor recipient = JumpPermissionManager.ResolveRecoveryColor(color, PlayerCount);
        int selected = OperatorSlot;
        if ((int)recipient != selected) return recipient;
        return selected == 0 ? JumpPlayerColor.Blue : JumpPlayerColor.Red;
    }

    public int GetRemainingCount(int playerIndex) => IsSpawned ? balances.Value.Get(playerIndex) : 0;

    private int OperatorSlot => permissionDistribution?.OperatorSlot ?? -1;

    public int GetCapacity(int playerIndex) => CapacityFor(PlayerCount, playerIndex, OperatorSlot);

    // 역할 조작자는 제외하고 남은 슬롯에 점프권 네 개를 차례대로 나눕니다.
    private static int CapacityFor(int count, int slot, int selected)
    {
        if (count < 2 || count > 4 || slot < 0 || slot >= count || slot == selected) return 0;
        if (selected < 0 || selected >= count) return GetStartingCapacity(count, slot);
        if (count == 2) return TeamJumpCapacity;
        return GetStartingCapacity(count - 1, slot > selected ? slot - 1 : slot);
    }

    // 예를 들어 3인에서 순서대로 네 개를 나누면 빨강만 두 개를 가집니다.
    public static int GetStartingCapacity(int count, int playerIndex)
    {
        if (count < 2 || count > 4 || playerIndex < 0 || playerIndex >= count) return 0;
        return TeamJumpCapacity / count + (playerIndex < TeamJumpCapacity % count ? 1 : 0);
    }

    public static JumpPlayerColor ResolveRecoveryColor(JumpPlayerColor color, int count)
    {
        if (count == 2 && color == JumpPlayerColor.Yellow) return JumpPlayerColor.Blue;
        if (count < 4 && color == JumpPlayerColor.Green) return JumpPlayerColor.Red;
        return color;
    }

    public static Color GetPlayerColor(JumpPlayerColor color)
    {
        int index = (int)color;
        return index >= 0 && index < PlayerColors.Length ? PlayerColors[index] : Color.white;
    }

    internal static JumpBalances GetStartingBalances(int count, int excludedSlot = -1) => new()
    {
        PlayerCount = count,
        Red = CapacityFor(count, 0, excludedSlot),
        Blue = CapacityFor(count, 1, excludedSlot),
        Yellow = CapacityFor(count, 2, excludedSlot),
        Green = CapacityFor(count, 3, excludedSlot)
    };

    // 착지에서는 이 함수를 호출하지 않습니다. 한 시도를 새로 시작할 때만 전체를 복구합니다.
    public void ResetForStageRestart() => ResetForStageRestart(false);

    // A course can use this reset for a genuine in-stage refill, separately from a new attempt.
    internal void ResetForStageRestart(bool playRecoverySound)
    {
        if (!HasBalanceAuthority) return;
        var previous = balances.Value;
        lastJumpFrame = -1;
        playerJump.ResetForStageRestart();
        PermissionsGranted?.Invoke();
        balances.Value = GetStartingBalances(playerCount, OperatorSlot);
        UpdateJumpAvailability();

        foreach (var pickup in FindObjectsByType<JumpPermissionPickup>(FindObjectsSortMode.None))
        {
            if (pickup.gameObject.scene == gameObject.scene) pickup.ResetForAttempt(this);
        }
        if (!playRecoverySound) return;
        for (int slot = 0; slot < PlayerCount; slot++)
        {
            if (balances.Value.Get(slot) <= previous.Get(slot)) continue;
            PlayApprovedEffect(SoundIds.TeamRecovery);
            break;
        }
    }
}
