using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    // The published course geometry also defines the surfaces used by the host simulation.
    internal sealed class C4MinecartRun
    {
        internal const int StepsPerSecond = 120;
        internal const float StepSeconds = 1f / StepsPerSecond;
        internal const float StartX = .84f, StartY = -2.4f, BoardingX = 5.45f, BoardingY = 4.75f, ExitX = 239f;
        internal const float WaveStart = -4.75f, LeftWall = -.43f, RightWall = 7.23f;
        internal const float ShaftCenter = (LeftWall + RightWall) * .5f;
        internal const float ShelfRise = 1.62f, ShaftBottom = StartY - 5f;
        internal const float RoofLeft = 48.4f, RoofRight = 57.8f, RoofBottom = -1.98f;
        internal const float RockWarningLead = 6.5f, RockDropSeconds = .92f;
        internal const int RelayRail = 4;
        private const int ClimbGraceSteps = 12, RelayBufferSteps = 17;
        private const float ClimbSpeed = 3.8f, Gravity = 21f, CartBody = 1.1f;

        internal enum Failure : byte { None, ShaftLava, MissedCart, Fall, Wave, Boulder, Jet, Roof }

        internal readonly struct Shelf
        {
            internal readonly float Left, Right, Y;
            internal Shelf(float left, float right, float y) => (Left, Right, Y) = (left, right, y);
            internal bool Contains(float x) => x >= Left && x <= Right;
        }

        internal static readonly Shelf[] Shelves =
        {
            new(-.73f, 3.88f, StartY), new(2.68f, 7.57f, StartY + ShelfRise), new(-.74f, 4.64f, StartY + 2 * ShelfRise),
            new(2.70f, 7.58f, StartY + 3 * ShelfRise), new(-.72f, 4.51f, StartY + 4 * ShelfRise)
        };

        internal static readonly Vector2[][] Rails =
        {
            new Vector2[] { new(BoardingX, BoardingY), new(8,4.53f), new(13,3), new(21,.55f), new(29,-1.25f), new(37,-1.65f) },
            new Vector2[] { new(44.1f,-4.1f), new(54,-4.1f), new(66,-4.1f), new(79,-4.28f), new(91,-4.15f), new(100,-4.55f), new(111,-6.7f), new(121,-6.7f) },
            new Vector2[] { new(125.7f,-6.74f), new(138,-6.74f), new(150,-6.74f), new(159,-6.1f), new(165,-4.8f), new(178,-2.65f) },
            new Vector2[] { new(183,-2.8f), new(195.5f,-.97f), new(204,-.45f) },
            new Vector2[] { new(209.25f,-.95f), new(213.9f,-.31f) },
            new Vector2[] { new(217.35f,-.83f), new(229,-.4f), new(241,1.8f) }
        };

        internal readonly struct Trap
        {
            internal readonly float X, Lead, Size;
            internal Trap(float x, float lead, float size) => (X, Lead, Size) = (x, lead, size);
        }

        internal static readonly Trap FirstRock = new(65, 16.8f, .55f);
        internal static readonly Trap SecondRock = new(87, 17.2f, .57f);
        internal static readonly Trap LastRock = new(158, 16.7f, .55f);
        internal static readonly Trap FirstVent = new(112.5f, 12.2f, 1.04f);
        internal static readonly Trap SecondVent = new(142.7f, 12.2f, 1.12f);
        internal const float FirstRailRefill = 117.5f, LastRailRefill = 192f;

        internal int Tick { get; private set; }
        internal float Time => Tick * StepSeconds;
        internal int PlayerCount { get; }
        internal float X { get; private set; } = StartX;
        internal float Y { get; private set; } = StartY;
        internal float Speed { get; private set; } = ClimbSpeed;
        internal float Slope { get; private set; }
        internal float WaveX { get; private set; } = WaveStart;
        internal int Direction { get; private set; } = 1;
        internal int ShelfReached { get; private set; }
        internal int Ground { get; private set; }
        internal int LastRail { get; private set; }
        internal int BoardTick { get; private set; } = -1;
        internal int ShaftRock { get; private set; } = -1;
        internal int RockA { get; private set; } = -1;
        internal int RockB { get; private set; } = -1;
        internal int RockC { get; private set; } = -1;
        internal int VentA { get; private set; } = -1;
        internal int VentB { get; private set; } = -1;
        internal int Recovered { get; private set; }
        internal int Presses { get; private set; }
        internal int Launches { get; private set; }
        internal int RelayLandingTick { get; private set; } = -1;
        internal int RelayJumpTick { get; private set; } = -1;
        internal float RelayLandingX { get; private set; }
        internal Failure Failed { get; private set; }
        internal bool Cleared { get; private set; }
        internal bool Riding => BoardTick >= 0;
        internal bool CanJump => (Ground >= 0 || !Riding && Tick <= climbGraceUntil) && Failed == Failure.None && !Cleared;
        internal bool CanBufferRelay => Riding && Ground < 0 && LastRail == RelayRail - 1 && verticalSpeed < 0
            && X >= Rails[RelayRail][0].x - Speed * RelayBufferSteps * StepSeconds && X < Rails[RelayRail][^1].x
            && Y <= RailHeight(RelayRail, X, out _) - verticalSpeed * RelayBufferSteps * StepSeconds + .18f;
        internal int RelaySlot
        {
            get
            {
                if (!Riding || X < Rails[RelayRail - 1][^1].x - 3.1f || RelayJumpTick >= 0) return -1;
                // Before takeoff, look past the slot likely to take the first jump.
                int from = LastRail == RelayRail - 1 && Ground >= 0 ? NextSlot(lastLaunchSlot) : lastLaunchSlot;
                return NextSlot(from);
            }
        }

        private readonly int[] stock = new int[4];
        private readonly int[] used = new int[4];
        private float verticalSpeed, jumpAge;
        private int holder = -1, lastLaunchSlot = -1, climbGraceUntil = -1, relayInput = -1, relayInputExpires;
        private bool relayInputHeld;

        internal C4MinecartRun(int players)
        {
            PlayerCount = players;
            Refill();
        }

        internal int Stock(int slot) => stock[slot];
        internal int Used(int slot) => used[slot];

        internal void Input(int slot, bool pressed)
        {
            if (!pressed)
            {
                if (holder == slot) ReleaseHold();
                if (relayInput == slot) relayInputHeld = false;
                return;
            }
            if (slot < 0 || slot >= PlayerCount || Failed != Failure.None || Cleared) return;
            Presses++;
            used[slot]++;
            if (stock[slot] == 0) return;
            if (CanJump) Launch(slot, true);
            else if (CanBufferRelay && (relayInput < 0 || Tick > relayInputExpires))
            {
                relayInput = slot;
                relayInputExpires = Tick + RelayBufferSteps;
                relayInputHeld = true;
            }
        }

        private void Launch(int slot, bool held)
        {
            bool boardingJump = ShelfReached == Shelves.Length - 1 && Y >= Shelves[^1].Y - .16f;
            stock[slot]--;
            Launches++;
            lastLaunchSlot = slot;
            if (Riding && Ground == RelayRail && RelayJumpTick < 0) RelayJumpTick = Tick;
            holder = held ? slot : -1;
            Ground = -1;
            climbGraceUntil = -1;
            verticalSpeed = Riding ? 7.85f + Mathf.Max(0, Slope * 2.7f) : boardingJump ? 7.7f : 9.1f;
            jumpAge = 0;
        }

        internal void ReleaseHold() => holder = -1;

        internal void ClearInput()
        {
            ReleaseHold();
            relayInput = -1;
        }

        internal void Step()
        {
            if (Failed != Failure.None || Cleared) return;
            Tick++;
            if (Riding) MoveCart();
            else MoveClimber();
        }

        private void MoveClimber()
        {
            X += Direction * ClimbSpeed * StepSeconds;
            bool aboveBoardingOpening = ShelfReached == Shelves.Length - 1 && Ground < 0 && Y >= BoardingY + .1f;
            float rightLimit = aboveBoardingOpening ? BoardingX + 1.95f : RightWall;
            if (X >= rightLimit || X <= LeftWall)
            {
                Direction = X >= rightLimit ? -1 : 1;
                X = Mathf.Clamp(X, LeftWall, rightLimit);
            }

            if (Ground >= 0 && !Shelves[Ground].Contains(X))
            {
                Ground = -1;
                climbGraceUntil = Tick + ClimbGraceSteps;
            }
            if (Ground < 0)
            {
                float previousY = Y;
                MoveAir();
                if (verticalSpeed <= 0)
                {
                    if (ShelfReached == Shelves.Length - 1 && X >= BoardingX - .13f && X <= BoardingX + 1.68f
                        && Direction > 0 && Crossed(previousY, BoardingY + .3f))
                    {
                        BoardTick = Tick;
                        Ground = LastRail = 0;
                        X = Mathf.Max(X, BoardingX);
                        Y = RailHeight(0, X, out float slope);
                        Slope = slope;
                        Speed = 6.4f;
                        CollectRefill(2);
                        ReleaseHold();
                        return;
                    }
                    for (int i = Shelves.Length - 1; i >= 0; i--)
                    {
                        Shelf shelf = Shelves[i];
                        if (!shelf.Contains(X) || !Crossed(previousY, shelf.Y)) continue;
                        Land(i, shelf.Y);
                        ShelfReached = Mathf.Max(ShelfReached, i);
                        if (ShelfReached >= 2) CollectRefill(1);
                        if (ShelfReached >= 3 && ShaftRock < 0) ShaftRock = Tick;
                        break;
                    }
                }
            }

            if (Y < ShaftLavaAt(Time) + .06f)
                Failed = ShelfReached == Shelves.Length - 1 ? Failure.MissedCart : Failure.ShaftLava;
            if (TryShaftRock(Tick, ShaftRock, out Vector2 falling) && HitsRock(falling, .32f, .8f, .29f))
                Failed = Failure.Boulder;
        }

        private void MoveCart()
        {
            float rideAge = (Tick - BoardTick) * StepSeconds;
            if (Ground >= 0)
                Speed = Mathf.Clamp(Speed + ((9.7f - Speed) * .88f - Slope * 5.5f) * StepSeconds, 6.9f, 13.2f);
            WaveX += (9.25f + Mathf.Min(rideAge * .075f, .9f)) * StepSeconds;
            X += Speed * StepSeconds;

            if (Ground >= 0 && X <= Rails[Ground][^1].x)
            {
                Y = RailHeight(Ground, X, out float slope);
                Slope = slope;
            }
            else
            {
                if (Ground >= 0)
                {
                    Ground = -1;
                    verticalSpeed = Mathf.Min(0, Speed * Slope);
                    jumpAge = 0;
                }
                float previousY = Y;
                MoveAir();
                TryLandCart(previousY);
            }

            if (X >= RockAStart) RockA = Arm(RockA);
            if (X >= RockBStart) RockB = Arm(RockB);
            if (X >= RockCStart) RockC = Arm(RockC);
            if (X >= FirstVent.X - FirstVent.Lead) VentA = Arm(VentA);
            if (X >= SecondVent.X - SecondVent.Lead) VentB = Arm(VentB);
            if (X >= FirstRailRefill && Ground >= 0) CollectRefill(3);
            if (X >= LastRailRefill && Ground >= 0) CollectRefill(4);

            if (Y < -10.8f) Failed = Failure.Fall;
            else if (X - WaveX < .53f) Failed = Failure.Wave;
            else if (X > RoofLeft && X < RoofRight && Y + CartBody > RoofBottom) Failed = Failure.Roof;
            else if (RockHit(FirstRock, RockA) || RockHit(SecondRock, RockB) || RockHit(LastRock, RockC)) Failed = Failure.Boulder;
            else if (VentHit(FirstVent, VentA) || VentHit(SecondVent, VentB)) Failed = Failure.Jet;
            else if (X >= ExitX && Ground == Rails.Length - 1) Cleared = true;
        }

        internal static float RockStart(Trap rock) => rock.X - rock.Lead;
        private static float RockAStart => RockStart(FirstRock);
        private static float RockBStart => RockStart(SecondRock);
        private static float RockCStart => RockStart(LastRock);
        private int Arm(int started) => started >= 0 ? started : Tick;

        private void MoveAir()
        {
            float gravity = holder >= 0 && jumpAge < .18f ? 14.2f : Gravity;
            Y += verticalSpeed * StepSeconds - gravity * StepSeconds * StepSeconds * .5f;
            verticalSpeed -= gravity * StepSeconds;
            jumpAge += StepSeconds;
        }

        private bool Crossed(float previousY, float height) => previousY >= height - .04f && Y <= height;

        private void TryLandCart(float previousY)
        {
            if (verticalSpeed > 0) return;
            for (int i = LastRail; i < Rails.Length; i++)
            {
                Vector2[] rail = Rails[i];
                if (X < rail[0].x || X > rail[^1].x) continue;
                float surface = RailHeight(i, X, out float slope);
                if (!Crossed(previousY, surface)) return;
                Land(i, surface);
                LastRail = i;
                Slope = slope;
                if (i == RelayRail && RelayLandingTick < 0)
                {
                    RelayLandingTick = Tick;
                    RelayLandingX = X;
                    if (relayInput >= 0 && Tick <= relayInputExpires && stock[relayInput] > 0)
                        Launch(relayInput, relayInputHeld);
                    relayInput = -1;
                }
                return;
            }
        }

        private void Land(int surface, float y)
        {
            Ground = surface;
            Y = y;
            verticalSpeed = 0;
            climbGraceUntil = -1;
            ReleaseHold();
        }

        private bool RockHit(Trap rock, int at) => TryRock(rock, Tick, at, out Vector2 pose, out _)
            && HitsRock(pose, rock.Size, CartBody, .43f);

        private bool HitsRock(Vector2 pose, float radius, float bodyHeight, float bodyWidth) =>
            Mathf.Abs(X - pose.x) < radius + bodyWidth && Y < pose.y + radius - .08f && Y + bodyHeight > pose.y - radius + .06f;

        private bool VentHit(Trap vent, int at)
        {
            if (Mathf.Abs(X - vent.X) >= .81f) return false;
            float jet = Jet(vent, Tick, at);
            return jet > .14f && Y < GroundY(vent.X) + jet - .08f;
        }

        internal static float ShaftLavaAt(float time) => StartY - 2.18f + time * .65f;

        internal static bool TryShaftRock(int tick, int start, out Vector2 pose)
        {
            float age = Age(tick, start);
            pose = new Vector2(7.46f - age * .22f, 6.9f - age * age * 2.85f);
            return age is >= 0 and <= 2.45f;
        }

        internal static float Age(int tick, int at) => at < 0 ? -1 : (tick - at) * StepSeconds;

        internal static bool TryRock(Trap rock, int tick, int start, out Vector2 pose, out float roll)
        {
            float age = Age(tick, start);
            float descent = Mathf.Clamp01(age / RockDropSeconds);
            roll = Mathf.Max(0, age - RockDropSeconds);
            float x = rock.X + 3.9f - descent * 1.55f - roll * 2.52f;
            float bounce = roll < .28f ? Mathf.Sin(roll * Mathf.PI / .28f) * .16f : 0;
            pose = new Vector2(x, GroundY(x) + rock.Size + (1 - descent * descent) * 4.35f + bounce);
            return age is >= 0 and <= 5.25f;
        }

        internal static float Jet(Trap vent, int tick, int start)
        {
            float age = Age(tick, start);
            return vent.Size * Mathf.Clamp01((age - .54f) * 8f) * Mathf.Clamp01((1.69f - age) * 6.3f);
        }

        internal static float GroundY(float x)
        {
            for (int i = 0; i < Rails.Length; i++)
                if (x >= Rails[i][0].x && x <= Rails[i][^1].x) return RailHeight(i, x, out _);
            return -9.8f;
        }

        internal static float RailHeight(int index, float x, out float slope)
        {
            Vector2[] points = Rails[index];
            for (int i = 1; i < points.Length; i++)
            {
                Vector2 from = points[i - 1], to = points[i];
                if (x > to.x && i < points.Length - 1) continue;
                slope = (to.y - from.y) / (to.x - from.x);
                return from.y + (Mathf.Clamp(x, from.x, to.x) - from.x) * slope;
            }
            slope = 0;
            return points[^1].y;
        }

        private void CollectRefill(int step)
        {
            if (Recovered >= step) return;
            Recovered = step;
            Refill();
        }

        private void Refill()
        {
            for (int i = 0; i < stock.Length; i++) stock[i] = JumpPermissionManager.GetStartingCapacity(PlayerCount, i);
        }

        private int NextSlot(int after)
        {
            for (int offset = 1; offset <= PlayerCount; offset++)
            {
                int slot = (after + offset) % PlayerCount;
                if (stock[slot] > 0) return slot;
            }
            return -1;
        }
    }
}
