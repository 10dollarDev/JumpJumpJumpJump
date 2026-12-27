using System;
using JumpJumpJumpJump.Audio;
using JumpJumpJumpJump.Networking;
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
    private IStageJumpInput stageJumpInput;
    private bool gameplayEnabled = true;
    private int lastJumpFrame = -1;

    public int PlayerCount => localPlaytest || IsSpawned ? CurrentBalances.PlayerCount : 0;
    public bool IsJumpAvailable => gameplayEnabled && (localPlaytest ? localJumpAvailable : IsSpawned && jumpAvailable.Value);

    private bool localPlaytest, localJumpAvailable;
    private JumpBalances localBalances;
    internal bool HasBalanceAuthority => localPlaytest || (IsSpawned && IsServer);
    private JumpBalances CurrentBalances
    {
        get => localPlaytest ? localBalances : balances.Value;
        set
        {
            if (!localPlaytest) balances.Value = value;
            else if (!localBalances.Equals(value))
            {
                localBalances = value;
                JumpStateChanged?.Invoke();
            }
        }
    }

    internal void InitializeLocalPlaytest(int count)
    {
        localPlaytest = true;
        playerCount = count;
    }
    public event Action JumpStateChanged;
    public event Action JumpVisualApproved;
    public event Action PermissionsGranted;

    private void Awake()
    {
        if (!playerJump) playerJump = GetComponent<PlayerJump>();
        stageJumpInput = GetComponent<IStageJumpInput>();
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
            ? stageJumpInput.CanAcceptJump : playerJump && playerJump.CanJumpFromCurrentState());
        if (!localPlaytest)
        {
            if (jumpAvailable.Value != available) jumpAvailable.Value = available;
        }
        else if (localJumpAvailable != available)
        {
            localJumpAvailable = available;
            JumpStateChanged?.Invoke();
        }
    }

    internal void PublishStageBalances(int red, int blue, int yellow, int green)
    {
        if (!CanModify()) return;
        var next = CurrentBalances;
        next.Red = red;
        next.Blue = blue;
        next.Yellow = yellow;
        next.Green = green;
        if (!next.Equals(CurrentBalances)) CurrentBalances = next;
        UpdateJumpAvailability();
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
        if (!CanModify() || stageJumpInput != null || playerIndex < 0 || playerIndex >= PlayerCount
            || lastJumpFrame == Time.frameCount) return false;

        JumpBalances current = CurrentBalances;
        int remaining = current.Get(playerIndex);
        if (remaining <= 0 || !playerJump || !playerJump.TryJumpFromPermission(playerIndex)) return false;

        current.Set(playerIndex, remaining - 1);
        lastJumpFrame = Time.frameCount;
        CurrentBalances = current;
        PlayApprovedActionSound(playerIndex);
        return true;
    }

    // Stage simulations may call this once, after confirming an action. Role is the server's current role.
    public void PlayApprovedActionSound(int slot, string role = "", bool actualJump = true)
    {
        if (!HasBalanceAuthority || slot < 0 || slot >= PlayerCount) return;
        string setId = AudioManager.AuthoritySetId(gameObject.scene.name);
        if (localPlaytest)
            ReceiveApprovedAction(slot, role, actualJump, setId);
        else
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
        id = AudioManager.ResolveApprovedEffectId(id);
        if (localPlaytest) AudioManager.PlayEffect(id);
        else PlayApprovedEffectRpc(id);
    }

    [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
    private void PlayApprovedEffectRpc(string id) => AudioManager.PlayEffect(id);

    public void PlayApprovedVisibleEffect(string id, Bounds bounds)
    {
        if (!HasBalanceAuthority || string.IsNullOrEmpty(id)) return;
        if (localPlaytest) AudioManager.PlayVisibleEffect(id, bounds.center, bounds.size);
        else PlayApprovedVisibleEffectRpc(id, bounds.center, bounds.size);
    }

    [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
    private void PlayApprovedVisibleEffectRpc(string id, Vector3 center, Vector3 size)
        => AudioManager.PlayVisibleEffect(id, center, size);

    // 개인 회복은 1개, 전원 회복은 모두 상한까지 채웁니다. 가득 차도 아이템은 획득합니다.
    public bool TryRecover(bool wholeTeam, JumpPlayerColor color)
    {
        if (!CanModify()) return false;

        JumpBalances current = CurrentBalances;
        JumpBalances recovered = current;
        if (wholeTeam)
        {
            recovered = GetStartingBalances(current.PlayerCount);
        }
        else
        {
            int recipient = (int)ResolveRecoveryColor(color, current.PlayerCount);
            int capacity = GetCapacity(recipient);
            if (capacity == 0) return false;
            recovered.Set(recipient, Mathf.Min(current.Get(recipient) + 1, capacity));
        }

        if (recovered.Equals(current)) return false;

        if (!recovered.Equals(current))
        {
            // 획득 전에 보낸 누르기가 새 점프권을 소비하지 않게 입력 구간을 먼저 바꿉니다.
            PermissionsGranted?.Invoke();
            CurrentBalances = recovered;
            PlayApprovedEffect(wholeTeam ? SoundIds.TeamRecovery : SoundIds.PersonalRecovery);
        }
        return true;
    }

    private bool CanModify() => gameplayEnabled && HasBalanceAuthority && PlayerCount >= 2;

    public int GetRemainingCount(int playerIndex) => localPlaytest || IsSpawned ? CurrentBalances.Get(playerIndex) : 0;

    public int GetCapacity(int playerIndex) => GetStartingCapacity(PlayerCount, playerIndex);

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

    private static JumpBalances GetStartingBalances(int count) => new()
    {
        PlayerCount = count,
        Red = GetStartingCapacity(count, 0),
        Blue = GetStartingCapacity(count, 1),
        Yellow = GetStartingCapacity(count, 2),
        Green = GetStartingCapacity(count, 3)
    };

    // 착지에서는 이 함수를 호출하지 않습니다. 한 시도를 새로 시작할 때만 전체를 복구합니다.
    public void ResetForStageRestart() => ResetForStageRestart(false);

    // A course can use this reset for a genuine in-stage refill, separately from a new attempt.
    internal void ResetForStageRestart(bool playRecoverySound)
    {
        if (!HasBalanceAuthority) return;
        var previous = CurrentBalances;
        lastJumpFrame = -1;
        playerJump.ResetForStageRestart();
        PermissionsGranted?.Invoke();
        CurrentBalances = GetStartingBalances(playerCount);
        UpdateJumpAvailability();

        foreach (var pickup in FindObjectsByType<JumpPermissionPickup>(FindObjectsSortMode.None))
        {
            if (pickup.gameObject.scene == gameObject.scene) pickup.ResetForAttempt(playerCount, localPlaytest);
        }
        if (!playRecoverySound) return;
        for (int slot = 0; slot < PlayerCount; slot++)
        {
            if (CurrentBalances.Get(slot) <= previous.Get(slot)) continue;
            PlayApprovedEffect(SoundIds.TeamRecovery);
            break;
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
