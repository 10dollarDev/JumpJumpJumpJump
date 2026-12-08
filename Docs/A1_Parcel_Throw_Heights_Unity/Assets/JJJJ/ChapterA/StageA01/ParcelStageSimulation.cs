using System;

namespace JJJJ.ChapterA.StageA01
{
    public enum ParcelEvent
    {
        None, Launched, Refilled, Empty, Passive, Center, Front, Back, Far, Dropped, Loaded, Departed, Cleared
    }

    public enum ParcelThrowHeight
    {
        Regular, Low, High
    }

    // Positions are in reference-layout units. The preview converts 100 layout units to one world unit.
    public sealed class ParcelStageSimulation
    {
        public const double Step = 1.0 / 120.0;
        public const double Left = 60, Right = 754, Goal = 848, RefillEnd = 86;
        public const double BedLeft = 683, BedRight = 753, BedHeight = 74;
        public const double BoxHalf = 15, HeadHalf = 12, HeadHeight = 32;
        public const int JumpLimit = 4, LoadTarget = 3;

        private const double RunSpeed = 174, JumpSpeed = 412, RunnerGravity = 1120, BoxGravity = 520;
        private static readonly double Drag = 1 - Math.Exp(-7 * Step);

        public double X { get; private set; } = Left;
        public double Y { get; private set; }
        public double BoxX { get; private set; }
        public double BoxY { get; private set; }
        public int Direction { get; private set; } = 1;
        public int JumpsLeft { get; private set; } = JumpLimit;
        public int Loaded { get; private set; }
        public int Frame { get; private set; }
        public bool HasBox { get; private set; }
        public bool Cleared { get; private set; }
        public ParcelEvent LastEvent { get; private set; }
        public double DepartureTime { get; private set; } = -1;

        public int BoxFrame { get; private set; }
        public ParcelThrowHeight CurrentHeight => throwOrder[Math.Min(Loaded, throwOrder.Length - 1)];

        public double Time => Frame * Step;
        private readonly ParcelThrowHeight[] throwOrder;

        private double runnerVy, boxVx, boxVy, boxDrift, boxAge;
        private bool onRefill = true, usedAirJump;

        public ParcelStageSimulation(ParcelThrowHeight[] order)
        {
            if (order == null || order.Length == 0)
                throw new ArgumentException("At least one launch height is required.", nameof(order));
            throwOrder = (ParcelThrowHeight[])order.Clone();
        }

        public void Tick(bool jump)
        {
            if (Cleared) return;
            LastEvent = ParcelEvent.None;
            if (Frame++ == 0) Launch();

            double oldX = X;
            double oldHead = Y + HeadHeight;
            if (Y == 0) usedAirJump = false;
            if (jump && (Y == 0 || (runnerVy > 0 && !usedAirJump)))
            {
                if (JumpsLeft > 0)
                {
                    if (Y > 0) usedAirJump = true;
                    runnerVy = JumpSpeed;
                    JumpsLeft--;
                }
                else LastEvent = ParcelEvent.Empty;
            }

            double headSpeed = runnerVy;
            runnerVy -= RunnerGravity * Step;
            Y = Math.Max(0, Y + runnerVy * Step);
            if (Y == 0) runnerVy = 0;

            bool reachedLauncher = false;
            X += Direction * RunSpeed * Step;
            if (X >= Right && DepartureTime < 0)
            {
                X = Right;
                Direction = -1;
            }
            else if (X <= Left)
            {
                X = Left;
                Direction = 1;
                reachedLauncher = true;
            }

            bool insideRefill = X <= RefillEnd;
            bool nextBoxReady = !HasBox && DepartureTime < 0;
            if (insideRefill && (!onRefill || reachedLauncher) && nextBoxReady && JumpsLeft < JumpLimit)
            {
                JumpsLeft = JumpLimit;
                LastEvent = ParcelEvent.Refilled;
            }
            onRefill = insideRefill;
            if (reachedLauncher && nextBoxReady)
            {
                Launch();
                return;
            }

            if (DepartureTime >= 0 && X >= Goal)
            {
                Cleared = true;
                LastEvent = ParcelEvent.Cleared;
            }

            if (!HasBox) return;
            BoxFrame++;
            double oldBoxX = BoxX;
            double oldBottom = BoxY - BoxHalf;
            boxAge += Step;
            boxVx += (boxDrift - boxVx) * Drag;
            BoxX += boxVx * Step;
            boxVy -= BoxGravity * Step;
            BoxY += boxVy * Step;
            double bottom = BoxY - BoxHalf;

            if (oldBottom >= BedHeight && bottom <= BedHeight && boxVy < 0)
            {
                double fraction = (oldBottom - BedHeight) / (oldBottom - bottom);
                double crossing = oldBoxX + (BoxX - oldBoxX) * fraction;
                if (crossing - BoxHalf >= BedLeft && crossing + BoxHalf <= BedRight)
                {
                    Loaded++;
                    HasBox = false;
                    LastEvent = ParcelEvent.Loaded;
                    if (Loaded == LoadTarget)
                    {
                        DepartureTime = Time;
                        LastEvent = ParcelEvent.Departed;
                    }
                    return;
                }
            }

            double top = Y + HeadHeight;
            double oldGap = oldBottom - oldHead;
            double gap = bottom - top;
            if (boxAge > 0.08 && oldGap >= 0 && gap <= 0 && oldGap > gap)
            {
                // Interpolate the crossing of the two rectangular faces before testing overlap.
                double fraction = oldGap / (oldGap - gap);
                double offset = oldBoxX + (BoxX - oldBoxX) * fraction -
                                (oldX + (X - oldX) * fraction);
                if (Math.Abs(offset) <= HeadHalf + BoxHalf)
                    Bounce(offset, headSpeed, top);
            }

            if (BoxY < -34 || BoxX > 960)
            {
                HasBox = false;
                LastEvent = ParcelEvent.Dropped;
            }
        }

        private void Launch()
        {
            HasBox = true;
            BoxX = 33;
            switch (CurrentHeight)
            {
                case ParcelThrowHeight.Low: BoxY = 64; break;
                case ParcelThrowHeight.High: BoxY = 247; break;
                default: BoxY = 106; break;
            }
            BoxFrame = 0;
            boxVx = boxDrift = 244;
            boxVy = 37;
            boxAge = 0;
            LastEvent = ParcelEvent.Launched;
        }

        private void Bounce(double offset, double headSpeed, double top)
        {
            boxAge = 0;
            BoxY = top + BoxHalf + 1;
            double distance = Math.Abs(offset);
            double edge = Math.Max(0, (distance - 4) / 23);
            bool ahead = offset * Direction > 0;
            double lift = Math.Max(0, Math.Min(headSpeed / 150, 1));
            double strongLift = 255 - edge * (ahead ? 90 : 145);
            boxVy = 75 + lift * (strongLift - 75);
            boxVx = Direction * (250 + edge * (ahead ? 115 : -148));
            boxDrift = Direction * (159 + edge * (ahead ? -55 : 75));

            if (lift < 0.5)
            {
                int away = offset == 0 ? -Direction : Math.Sign(offset);
                boxVx = boxDrift = Direction * RunSpeed + away * 112;
                LastEvent = ParcelEvent.Passive;
            }
            else if (distance <= 4) LastEvent = ParcelEvent.Center;
            else if (distance <= 20) LastEvent = ahead ? ParcelEvent.Front : ParcelEvent.Back;
            else
            {
                boxDrift = Direction * RunSpeed + Math.Sign(offset) * 135;
                LastEvent = ParcelEvent.Far;
            }
        }
    }
}
