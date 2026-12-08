using System;

namespace JumpJumpJumpJump.ChapterB
{
    // 스테이지에서 제공한 규칙이 없으면 공용 조작과 권한 계산을 사용합니다.
    internal interface IStageRules
    {
        void ResetForAttempt();
        string GetStatus(LabGamePhase phase, int localSlot);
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
        int GetCapacity(int playerCount, int slot);
        JumpPlayerColor GetRecoveryRecipient(JumpPlayerColor defaultRecipient);
    }
}
