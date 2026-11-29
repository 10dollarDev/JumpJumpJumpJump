using System;

namespace JumpJumpJumpJump.ChapterB
{
    public enum LabPhase : byte { Neutral, Red, Blue }
    public enum LabPieceKind : byte { Platform, Wall, Shutter, Spike }

    // HTML의 좌표와 120Hz 규칙으로 판정합니다. 그림과 NGO 동기화는 씬 컴포넌트가 담당합니다.
    internal sealed class LabShutterSimulation
    {
        internal readonly struct Box
        {
            internal readonly double Left, Right, Top, Bottom;
            internal readonly int Floor, ShutterBit;
            internal readonly LabPieceKind Kind;
            internal readonly LabPhase Color;
            internal readonly bool Entry;

            internal Box(double left, double right, double top, double bottom, int floor,
                LabPieceKind kind, LabPhase color, bool entry = false, int shutterBit = 0)
            {
                Left = left; Right = right; Top = top; Bottom = bottom; Floor = floor;
                Kind = kind; Color = color; Entry = entry; ShutterBit = shutterBit;
            }
        }

        internal enum Outcome : byte { Running, Fell, Spikes, SkippedShutter, WrongStairs, Cleared }

        internal const double StepSeconds = 1.0 / 120;
        private const double HorizontalSpeed = 205;
        internal const double HalfWidth = 12, Height = 25;
        private readonly Box[] solids, spikes;
        private readonly int[] required;
        private readonly double[] floorStarts;
        private readonly double left, right, startX, startY, exitX, exitY;
        private int passed, owner, lastJumpTick;
        private double velocityY, hold;
        private bool jumpedInAir;

        internal double X { get; private set; }
        internal double Y { get; private set; }
        internal int Direction { get; private set; }
        internal int Floor { get; private set; }
        internal int Tick { get; private set; }
        internal LabPhase Phase { get; private set; }
        internal bool Grounded { get; private set; }
        internal bool Rising => velocityY < 0;
        internal Outcome Result { get; private set; }
        internal bool CanJump => Result == Outcome.Running && (Grounded || jumpedInAir);

        internal LabShutterSimulation(Box[] solids, Box[] spikes, double[] floorStarts,
            double left, double right, double startX, double startY, double exitX, double exitY)
        {
            this.solids = solids; this.spikes = spikes; this.floorStarts = floorStarts;
            this.left = left; this.right = right; this.startX = startX; this.startY = startY;
            this.exitX = exitX; this.exitY = exitY;
            required = new int[floorStarts.Length];
            foreach (var box in solids)
                if (box.Kind == LabPieceKind.Shutter) required[box.Floor] |= box.ShutterBit;
            Reset();
        }

        internal void Reset()
        {
            X = startX; Y = startY; Direction = -1; Floor = 0; Tick = 0;
            Phase = LabPhase.Red; Grounded = true; Result = Outcome.Running;
            passed = 0; owner = -1; lastJumpTick = -1; velocityY = 0;
            hold = 0; jumpedInAir = false;
        }

        internal bool TryJump(int slot)
        {
            if (!CanJump || lastJumpTick == Tick) return false;
            lastJumpTick = Tick;
            owner = slot; hold = 0; Grounded = false; jumpedInAir = true; velocityY = -400;
            return true;
        }

        internal void Release(int slot)
        {
            if (owner == slot) StopHold(true);
        }

        internal void StopHold(bool cut)
        {
            if (cut && velocityY < 0) velocityY *= .55;
            owner = -1;
        }

        internal void SwitchPhase()
        {
            Phase = Phase == LabPhase.Red ? LabPhase.Blue : LabPhase.Red;
            // 닫히는 셔터와 겹친 경우 진입 방향 반대쪽으로 밀어내고 방향을 반전합니다.
            foreach (var box in solids)
            {
                if (box.Floor != Floor || box.Kind != LabPieceKind.Shutter || !Active(box)
                    || !Overlaps(box, X) || !OverlapsVertically(box)) continue;
                Reflect(box);
                break;
            }
            if (Grounded && !HasSupport()) Grounded = false;
        }

        internal void Step()
        {
            if (Result != Outcome.Running) return;
            Tick++;
            double oldX = X;
            MoveHorizontally(oldX);
            if (Grounded && !HasSupport()) Grounded = false;
            if (!Grounded) MoveVertically();
            if (Result != Outcome.Running) return;

            RecordShutters(oldX);
            foreach (var box in spikes)
            {
                if (box.Floor != Floor || !Active(box) || !OverlapsVertically(box)) continue;
                if (X + HalfWidth - 3 > box.Left && X - HalfWidth + 3 < box.Right)
                {
                    Result = Outcome.Spikes; return;
                }
            }

            // 아래층에 다시 착지해 구간을 건너뛰는 경로를 막습니다.
            double lowest = floorStarts[Floor];
            foreach (var box in solids)
                if (box.Kind == LabPieceKind.Platform && box.Floor == Floor && (Overlaps(box, X) || Overlaps(box, oldX)))
                    lowest = Math.Max(lowest, box.Top);
            if (Y > lowest + 28) Result = Outcome.Fell;
            else if (Floor == floorStarts.Length - 1 && Grounded && At(Y, exitY) && X <= exitX)
                Result = PassedFloor ? Outcome.Cleared : Outcome.SkippedShutter;
        }

        private void MoveHorizontally(double oldX)
        {
            X += Direction * HorizontalSpeed * StepSeconds;
            if (X < left + HalfWidth) { X = left + HalfWidth; Direction = 1; }
            if (X > right - HalfWidth) { X = right - HalfWidth; Direction = -1; }
            foreach (var box in solids)
            {
                if (!Participates(box) || !OverlapsVertically(box)) continue;
                bool rightHit = Direction > 0 && oldX + HalfWidth <= box.Left && X + HalfWidth >= box.Left;
                bool leftHit = Direction < 0 && oldX - HalfWidth >= box.Right && X - HalfWidth <= box.Right;
                if (!rightHit && !leftHit) continue;
                Reflect(box);
                break;
            }
        }

        private void MoveVertically()
        {
            if (owner >= 0)
            {
                hold += StepSeconds;
                if (hold >= .3 || velocityY >= 0) StopHold(hold >= .3);
                else velocityY -= 620 * StepSeconds;
            }
            velocityY += (velocityY > 0 ? 1460 : 1050) * StepSeconds;
            double nextY = Y + velocityY * StepSeconds;
            Box? collision = null;
            if (velocityY >= 0)
            {
                foreach (var box in solids)
                {
                    if (box.Kind != LabPieceKind.Platform || !Participates(box) || !Overlaps(box, X)
                        || Y > box.Top || nextY < box.Top) continue;
                    if (collision == null || box.Top < collision.Value.Top) collision = box;
                }
                if (collision is Box floor)
                {
                    if (floor.Floor > Floor)
                    {
                        if (!floor.Entry || !PassedFloor) { Result = Outcome.WrongStairs; return; }
                        Floor = floor.Floor;
                    }
                    Y = floor.Top; velocityY = 0; Grounded = true; jumpedInAir = false;
                    StopHold(false);
                    return;
                }
            }
            else
            {
                foreach (var box in solids)
                {
                    if (!Participates(box) || !Overlaps(box, X) || Y - Height < box.Bottom
                        || nextY - Height > box.Bottom) continue;
                    if (collision == null || box.Bottom > collision.Value.Bottom) collision = box;
                }
                if (collision is Box ceiling)
                {
                    Y = ceiling.Bottom + Height; velocityY = 0; StopHold(false); return;
                }
            }
            Y = nextY;
        }

        private void RecordShutters(double oldX)
        {
            int routeDirection = Floor == 1 ? 1 : -1;
            foreach (var box in solids)
            {
                if (box.Kind != LabPieceKind.Shutter || box.Floor != Floor || Active(box) || !OverlapsVertically(box)) continue;
                // 캐릭터 전체가 진행 방향으로 열린 셔터를 넘어야 통과로 인정합니다.
                double edge = routeDirection > 0 ? box.Right + HalfWidth : box.Left - HalfWidth;
                if ((oldX - edge) * routeDirection <= 0 && (X - edge) * routeDirection > 0)
                    passed |= box.ShutterBit;
            }
        }

        private void Reflect(Box box)
        {
            X = Direction > 0 ? box.Left - HalfWidth : box.Right + HalfWidth;
            Direction *= -1;
        }

        private bool HasSupport()
        {
            foreach (var box in solids)
                if (box.Kind == LabPieceKind.Platform && box.Floor == Floor && Active(box)
                    && At(box.Top, Y) && Overlaps(box, X)) return true;
            return false;
        }
        private bool PassedFloor => (passed & required[Floor]) == required[Floor];
        private bool Active(Box box) => box.Color == LabPhase.Neutral || box.Color == Phase;
        private bool Participates(Box box) => box.Floor >= Floor && box.Floor <= Floor + 1 && Active(box);
        private static bool Overlaps(Box box, double x) => x + HalfWidth > box.Left && x - HalfWidth < box.Right;
        private bool OverlapsVertically(Box box) => Y > box.Top && Y - Height < box.Bottom;
        private static bool At(double a, double b) => Math.Abs(a - b) < .001;
    }
}
