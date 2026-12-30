using System;

namespace JumpJumpJumpJump.Networking
{
    internal interface IStageJumpInput
    {
        bool CanAcceptJump { get; }
        void QueueJumpInput(int slot, bool pressed);
    }

    internal interface IStageRules
    {
        void ResetForAttempt();
        string GetStatus(SharedGamePhase phase, int localSlot);
    }

    internal interface IStageRoleRules
    {
        bool NeedsSelection { get; }
        void ResetSelection();
        bool TrySelect(int slot);
        bool TryHandleSpacePress(int slot);
    }

    internal interface IStagePermissionAction
    {
        bool CanUsePermission { get; }
        bool AllowMultipleUsesPerFrame { get; }
        bool TryUsePermission(int slot);
    }

    internal interface IStagePermissionDistribution
    {
        event Action DistributionChanged;
        JumpPermissionManager.JumpBalances StartingBalances(int count);
        JumpPlayerColor RecoveryRecipient(JumpPlayerColor color);
    }

    internal interface IStageColorHints
    {
        string RoleFor(JumpPlayerColor color);
    }
}
