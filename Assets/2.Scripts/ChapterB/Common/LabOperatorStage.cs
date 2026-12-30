using System;
using JumpJumpJumpJump.Networking;
using Unity.Netcode;

namespace JumpJumpJumpJump.ChapterB
{
    // B-1과 B-4에서 입력 키와 무관하게 배정된 색으로 역할을 결정한다.
    public abstract class LabOperatorStage : NetworkBehaviour, IStageRoleRules,
        IStagePermissionDistribution, IStageColorHints
    {
        private const int AwaitingSelection = -1;
        private const int PairedOperators = -2;
        private readonly NetworkVariable<int> operatorSlot = new(AwaitingSelection);

        protected SharedCharacterNetworkController character;
        protected JumpPermissionManager permissions;
        protected bool FixedRoles => operatorSlot.Value == PairedOperators;
        protected int OperatorSlot => operatorSlot.Value;
        public event Action DistributionChanged;

        protected virtual void Awake()
        {
            character = GetComponent<SharedCharacterNetworkController>();
            permissions = GetComponent<JumpPermissionManager>();
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            operatorSlot.OnValueChanged += OnOperatorChanged;
        }

        public override void OnNetworkDespawn()
        {
            operatorSlot.OnValueChanged -= OnOperatorChanged;
            base.OnNetworkDespawn();
        }

        private void OnOperatorChanged(int previous, int current) => DistributionChanged?.Invoke();

        bool IStageRoleRules.NeedsSelection => OperatorSlot == AwaitingSelection;

        void IStageRoleRules.ResetSelection()
        {
            operatorSlot.Value = character.ColorAssignmentEnabled ? PairedOperators : AwaitingSelection;
        }

        bool IStageRoleRules.TrySelect(int slot)
        {
            if (OperatorSlot != AwaitingSelection) return false;
            operatorSlot.Value = slot;
            OnOperatorSelected();
            return true;
        }

        protected virtual void OnOperatorSelected() { }

        bool IStageRoleRules.TryHandleSpacePress(int slot)
        {
            var color = (JumpPlayerColor)slot;
            bool operates = FixedRoles ? color is JumpPlayerColor.Red or JumpPlayerColor.Blue : slot == OperatorSlot;
            if (!operates) return false;
            if (character.IsStageGameplayRunning) Operate(color);
            return true;
        }

        protected abstract void Operate(JumpPlayerColor color);
        protected abstract string RedAction { get; }
        protected abstract string BlueAction { get; }

        string IStageColorHints.RoleFor(JumpPlayerColor color) => color switch
        {
            JumpPlayerColor.Red => RedAction,
            JumpPlayerColor.Blue => BlueAction,
            _ => "점프 2회"
        };

        JumpPermissionManager.JumpBalances IStagePermissionDistribution.StartingBalances(int count)
        {
            if (!FixedRoles || count != 4) return JumpPermissionManager.GetStartingBalances(count, OperatorSlot);
            return new JumpPermissionManager.JumpBalances { PlayerCount = 4, Yellow = 2, Green = 2 };
        }

        JumpPlayerColor IStagePermissionDistribution.RecoveryRecipient(JumpPlayerColor color)
        {
            if (FixedRoles)
            {
                return color switch
                {
                    JumpPlayerColor.Red => JumpPlayerColor.Yellow,
                    JumpPlayerColor.Blue => JumpPlayerColor.Green,
                    _ => color
                };
            }
            if ((int)color != OperatorSlot) return color;
            return color == JumpPlayerColor.Red ? JumpPlayerColor.Blue : JumpPlayerColor.Red;
        }
    }
}
