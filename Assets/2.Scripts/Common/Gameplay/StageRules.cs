using System;

namespace JumpJumpJumpJump.Networking
{
    // 네 색이 모두 필요한 스테이지입니다. 색 배정을 끈 2·3인 방에서도 남는 색을 F 키에 자동으로 나눕니다.
    internal interface ITwoPlayerJumpTest { }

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
