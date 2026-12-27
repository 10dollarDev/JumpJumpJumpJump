using System;
using JumpJumpJumpJump.Audio;
using Unity.Netcode;
using UnityEngine;
using JumpBalances = JumpPermissionManager.JumpBalances;

namespace JumpJumpJumpJump.ChapterB
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetworkObject), typeof(PlayerJump))]
    public sealed class LabJumpPermissionManager : NetworkBehaviour
    {
        private PlayerJump playerJump;

        // 참가 인원과 전체 잔량을 한 상태로 보내 전원 회복의 중간 결과가 보이지 않게 합니다.
        private readonly NetworkVariable<JumpBalances> balances =
            new(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        // 참가자들은 각자 접지를 판정하는 대신 호스트의 점프 가능 상태를 표시합니다.
        private readonly NetworkVariable<bool> jumpAvailable = new(false);
        private IStagePermissionAction permissionAction;
        private IStagePermissionDistribution permissionDistribution;
        private bool gameplayEnabled;
        private int lastJumpFrame = -1;

        public int PlayerCount => IsSpawned ? balances.Value.PlayerCount : 0;
        internal bool UsesDefaultJump => permissionAction == null;
        public bool IsJumpAvailable => IsSpawned && gameplayEnabled && jumpAvailable.Value;
        public event Action JumpStateChanged;
        public event Action PermissionsGranted;

        private void Awake()
        {
            playerJump = GetComponent<PlayerJump>();
            permissionAction = GetComponent<IStagePermissionAction>();
            permissionDistribution = GetComponent<IStagePermissionDistribution>();
        }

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

        private void OnBalancesChanged(JumpBalances previous, JumpBalances current) => JumpStateChanged?.Invoke();

        private void OnJumpAvailabilityChanged(bool previous, bool current) => JumpStateChanged?.Invoke();

        private void NotifyJumpStateChanged() => JumpStateChanged?.Invoke();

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
            bool available = CanModify() && (permissionAction?.CanUsePermission
                ?? (playerJump && playerJump.CanJumpFromCurrentState()));
            if (jumpAvailable.Value != available) jumpAvailable.Value = available;
        }

        // 호스트에서 승인한 동작이 실제로 시작된 경우에만 잔량 1개를 차감합니다.
        public bool TryUsePermission(int playerIndex)
        {
            if (!CanModify() || playerIndex < 0 || playerIndex >= PlayerCount
                || (lastJumpFrame == Time.frameCount && permissionAction?.AllowMultipleUsesPerFrame != true)) return false;

            JumpBalances current = balances.Value;
            int remaining = current.Get(playerIndex);
            if (remaining <= 0) return false;
            bool used = permissionAction?.TryUsePermission(playerIndex)
                ?? (playerJump && playerJump.TryJumpFromPermission(playerIndex));
            if (!used) return false;

            current.Set(playerIndex, remaining - 1);
            lastJumpFrame = Time.frameCount;
            balances.Value = current;
            if (permissionAction == null) PlayApprovedActionSound(playerIndex);
            return true;
        }

        // Role-specific controllers can report a confirmed replacement action using actualJump = false.
        public void PlayApprovedActionSound(int slot, string role = "", bool actualJump = true)
        {
            if (!IsSpawned || !IsServer || slot < 0 || slot >= PlayerCount) return;
            PlayApprovedActionSoundRpc(slot, role ?? string.Empty, actualJump,
                AudioManager.AuthoritySetId(gameObject.scene.name));
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void PlayApprovedActionSoundRpc(int slot, string role, bool actualJump, string setId)
            => AudioManager.ReceiveApprovedAction(gameObject.scene.name, slot, role, actualJump, setId);

        public void PlayApprovedEffect(string id)
        {
            if (!IsSpawned || !IsServer || string.IsNullOrEmpty(id)) return;
            PlayApprovedEffectRpc(AudioManager.ResolveApprovedEffectId(id));
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void PlayApprovedEffectRpc(string id) => AudioManager.PlayEffect(id);

        public void PlayApprovedVisibleEffect(string id, Bounds bounds)
        {
            if (!IsSpawned || !IsServer || string.IsNullOrEmpty(id)) return;
            PlayApprovedVisibleEffectRpc(id, bounds.center, bounds.size);
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void PlayApprovedVisibleEffectRpc(string id, Vector3 center, Vector3 size)
            => AudioManager.PlayVisibleEffect(id, center, size);

        // 개인 회복은 1개, 전원 회복은 모두 상한까지 채웁니다. 가득 차도 아이템은 획득합니다.
        public bool TryRecover(bool wholeTeam, JumpPlayerColor color)
        {
            if (!CanModify()) return false;

            JumpBalances current = balances.Value;
            JumpBalances recovered = current;
            if (wholeTeam)
            {
                recovered = GetStartingBalances(current.PlayerCount);
            }
            else
            {
                int recipient = (int)ResolveRecoveryRecipient(color);
                int capacity = GetCapacity(recipient);
                if (capacity == 0) return false;
                recovered.Set(recipient, Mathf.Min(current.Get(recipient) + 1, capacity));
            }

            if (!recovered.Equals(current))
            {
                // 획득 전에 보낸 누르기가 새 점프권을 소비하지 않게 입력 구간을 먼저 바꿉니다.
                PermissionsGranted?.Invoke();
                balances.Value = recovered;
                PlayApprovedEffect(wholeTeam ? SoundIds.TeamRecovery : SoundIds.PersonalRecovery);
            }
            return true;
        }

        private bool CanModify() => gameplayEnabled && IsSpawned && IsServer && PlayerCount >= 2;

        // 아이템에 표시하는 색과 실제 지급 슬롯에 같은 인원수·역할 규칙을 적용합니다.
        internal JumpPlayerColor ResolveRecoveryRecipient(JumpPlayerColor color)
        {
            JumpPlayerColor recipient = JumpPermissionManager.ResolveRecoveryColor(color, PlayerCount);
            return permissionDistribution?.GetRecoveryRecipient(recipient) ?? recipient;
        }

        public int GetRemainingCount(int playerIndex) => IsSpawned ? balances.Value.Get(playerIndex) : 0;

        public int GetCapacity(int playerIndex) => GetCapacity(PlayerCount, playerIndex);

        private int GetCapacity(int count, int playerIndex)
            => permissionDistribution?.GetCapacity(count, playerIndex)
                ?? JumpPermissionManager.GetStartingCapacity(count, playerIndex);

        private JumpBalances GetStartingBalances(int count) => new()
        {
            PlayerCount = count,
            Red = GetCapacity(count, 0),
            Blue = GetCapacity(count, 1),
            Yellow = GetCapacity(count, 2),
            Green = GetCapacity(count, 3)
        };

        // 새 시도나 역할 선택을 마치면 현재 참가 인원과 규칙으로 권한을 초기화합니다.
        internal bool InitializeOnlineGame(int count)
        {
            if (!IsSpawned || !IsServer || count < 2 || count > 4) return false;
            lastJumpFrame = -1;
            playerJump.ResetForStageRestart();
            PermissionsGranted?.Invoke();
            balances.Value = GetStartingBalances(count);
            UpdateJumpAvailability();

            foreach (var pickup in FindObjectsByType<LabJumpPermissionPickup>(FindObjectsSortMode.None))
            {
                if (pickup.gameObject.scene == gameObject.scene) pickup.ResetForAttempt(this);
            }
            return true;
        }
    }
}
