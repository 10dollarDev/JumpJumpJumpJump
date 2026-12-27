namespace JumpJumpJumpJump.ChapterC
{
    // The draft simulations use downward-positive velocities. Their authored acceleration
    // already describes a fully held jump, so a release cuts only the remaining ascent.
    internal struct ChapterCJumpHold
    {
        private readonly double limit;
        private readonly double release;
        private int owner;
        private double elapsed;

        internal ChapterCJumpHold(PlayerJump jump)
        {
            limit = jump.MaxJumpHoldTime;
            release = jump.JumpReleaseVelocityMultiplier;
            owner = 0;
            elapsed = 0;
        }

        internal void Begin(int slot)
        {
            owner = slot + 1;
            elapsed = 0;
        }

        internal void Reset() => owner = 0;

        internal void Release(int slot, ref double verticalSpeed)
        {
            if (owner == 0 || owner != slot + 1) return;
            Reset();
            if (verticalSpeed < 0) verticalSpeed *= release;
        }

        internal void Step(ref double verticalSpeed, double seconds)
        {
            if (owner == 0) return;
            elapsed += seconds;
            if (verticalSpeed >= 0) Reset();
            else if (elapsed + 1e-8 >= limit) Release(owner - 1, ref verticalSpeed);
        }
    }
}
