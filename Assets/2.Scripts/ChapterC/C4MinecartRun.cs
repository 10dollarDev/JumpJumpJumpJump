using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    // The published course geometry also defines the surfaces used by the host simulation.
    internal sealed class C4MinecartRun
    {
        internal const int StepsPerSecond = 120;
        internal const float StepSeconds = 1f / StepsPerSecond;
        internal const float StartX = .84f, StartY = -3.32f, BoardingX = 5.45f, BoardingY = 4.75f, ExitX = 252f;
        internal const float WaveStart = -4.75f, LeftWall = -.43f, RightWall = 7.23f;
        internal const float ShaftCenter = (LeftWall + RightWall) * .5f;
        internal const float ShelfRise = 1.85f, ShaftBottom = StartY - 5f;
        internal const float ShaftRefillX = 1.72f, ShaftRefillY = StartY + 2f * ShelfRise + .45f;
        internal const float RoofLeft = 48.4f, RoofRight = 57.8f, RoofBottom = -1.98f;
        internal const float SecondRoofLeft = 92.1f, SecondRoofRight = 96.7f, SecondRoofBottom = -2.56f;
        internal const float RockWarningLead = 6.5f, RockDropSeconds = .92f;
        internal const float StalactiteTrackStart = 66f, StalactiteTrackEnd = 91f;
        internal const float StalactiteClearance = 1.45f, StalactiteCeiling = 7.05f, StalactiteFallTime = .46f;
        internal const int RelayRail = 4;
        internal const float DoubleGapTakeoff = 204f, DoubleGapLanding = 215.2f;
        internal const float TripleGapTakeoff = 223.8f, TripleGapLanding = 243.2f;
        internal const float LoopStart = 25f, LoopExit = 29f;
        internal const float LoopTakeoff = 32f, LoopReturnJoin = 24f, LoopLavaGate = 20.6f;
        private const float LoopTakeoffY = -1.4f;
        internal const float LoopBoostSpeed = 14.6f;
        internal const int UpperBranch = 6, LowerBranch = 7;
        internal const float UpperBranchLeft = 105.2f, UpperBranchMerge = 114.6f, UpperBranchEnd = 120.6f;
        internal const float LowerBranchLeft = 158.4f, ForkMerge = 183f;
        internal const float UpperGapLeft = 157.2f, UpperGapRight = 163f;
        internal const float LowerRockCue = 98.2f, RecoveryRockCue = 143.2f;
        internal const float CloseWaveDistance = 5.4f, WaveContactDistance = .53f;
        internal const float MaxCartSpeed = 13.2f;
        internal const float FirstSurgeCue = 125.8f, LastSurgeCue = 226f;
        internal const float SurgeHalfWidth = .72f, SurgeStartOffset = 7.7f;
        private const float CartContactHalfWidth = .43f;
        internal const float SurgeJumpGap = 5.2f;
        private const int RailEdgeGraceSteps = 18, ShaftRefillRespawnSteps = 3 * StepsPerSecond;
        private const float ClimbSpeed = 3.8f, Gravity = 21f, CartBody = 1.1f;
        private const float RailCruiseSpeed = 10.85f, MinRailSpeed = 6.9f;
        private const float DownhillAcceleration = 14f, UphillResistance = 13.5f;
        private const float CartJumpSpeed = 9.55f, CartGravity = 27.5f, CartHeldGravity = 19.5f;
        private const float ClimbBodyHeight = .79f, ClimbHalfWidth = .25f, ShelfDepth = .46f;
        private const float ClimbFootHalfWidth = .22f;
        private const float LoopRadius = 2.65f, LoopLength = 17.2f;

        internal enum Failure : byte { None, ShaftLava, MissedCart, Fall, Wave, Boulder, Jet, Roof, Loop, Surge, Stalactite }
        internal event System.Action<bool> RecoveryGranted;

        internal readonly struct Shelf
        {
            internal readonly float Left, Right, Y, Depth;
            internal Shelf(float left, float right, float y, float depth = ShelfDepth) =>
                (Left, Right, Y, Depth) = (left, right, y, depth);
            internal bool SupportsFeet(float x) => x + ClimbFootHalfWidth > Left && x - ClimbFootHalfWidth < Right;
        }

        internal static readonly Shelf[] Shelves =
        {
            new(-.73f, 2.93f, StartY), new(4.18f, 7.57f, StartY + ShelfRise), new(-.74f, 2.98f, StartY + 2 * ShelfRise),
            new(4.27f, 7.58f, StartY + 3 * ShelfRise), new(-.72f, 3.15f, StartY + 4 * ShelfRise)
        };
        internal static readonly Shelf[] ShaftCrates =
        {
            CrateAtShelfEdge(Shelves[1], Shelves[1].Left + .18f),
            CrateAtShelfEdge(Shelves[2], Shelves[2].Right - .64f - .18f)
        };

        private static Shelf CrateAtShelfEdge(Shelf shelf, float left)
        {
            const float width = .64f, height = .54f;
            return new Shelf(left, left + width, shelf.Y + height, height);
        }

        internal static readonly Vector2[][] Rails =
        {
            new Vector2[] { new(BoardingX, BoardingY), new(8,4.53f), new(13,3), new(21,.55f), new(29,-1.25f), new(LoopTakeoff,LoopTakeoffY) },
            new Vector2[] { new(44.1f,-4.1f), new(54,-4.1f), new(StalactiteTrackStart,-4.1f), new(72,-3.05f),
                new(79,-4.25f), new(88,-5.35f), new(StalactiteTrackEnd,-4.15f), new(100,-4.55f), new(111,-6.7f), new(121,-6.7f) },
            new Vector2[] { new(125.7f,-6.74f), new(138,-6.74f), new(150,-6.74f), new(159,-6.1f), new(165,-4.8f), new(178,-2.65f), new(ForkMerge,-2.8f) },
            new Vector2[] { new(183,-2.8f), new(195.5f,-.97f), new(DoubleGapTakeoff,-.45f) },
            new Vector2[] { new(DoubleGapLanding,-.78f), new(218,-.42f), new(TripleGapTakeoff,-.42f) },
            new Vector2[] { new(TripleGapLanding,-.64f), new(247,-.4f), new(254,1.8f) }
        };

        internal static readonly Vector2[] LoopReturnTrack =
        {
            new(LoopTakeoff, LoopTakeoffY), new(34.5f, -2.05f), new(34.6f, -2.97f),
            new(33.6f, -3.75f), new(23.6f, -3.75f), new(22.25f, -3.15f),
            new(21.85f, -2.16f), new(22.25f, -1.1f), new(LoopReturnJoin, -.125f)
        };

        internal static readonly Vector2[] RecoveryTrack =
        {
            new(LowerBranchLeft, -7.8f), new(163f, -9.1f), new(166f, -9.45f),
            new(172f, -7.3f), new(178f, -4.6f), new(ForkMerge, -2.8f)
        };

        internal readonly struct Trap
        {
            internal readonly float X, Lead, Size;
            internal Trap(float x, float lead, float size) => (X, Lead, Size) = (x, lead, size);
        }

        internal static readonly Trap FirstRock = new(65, 16.8f, .55f);
        internal static readonly Trap EarlyStalactite = new(77.2f, 8.2f, .28f);
        internal static readonly Trap LateStalactite = new(88.3f, 9f, .25f);
        internal const float LowerRockRadius = .82f, RecoveryRockRadius = .52f;
        internal static readonly Trap FirstVent = new(112.5f, 12.2f, 1.04f);
        internal static readonly Trap SecondVent = new(147.5f, 12.2f, 1.12f);
        internal static readonly (float Landing, int LandingRail, float Approach, int ApproachRail)[] RailRefills =
        {
            (47.9f, 1, 58.1f, 1),
            (97.4f, 1, 103.1f, 1),
            (116.4f, UpperBranch, 130f, 2),
            (140.5f, 2, 143.1f, 2),
            (184.3f, 3, 197.7f, 3)
        };

        internal static int RefillRowCount => RailRefills.Length + 2;
        internal static int RefillCount(int row, int players) => row < RailRefills.Length ? players : 2 + row - RailRefills.Length;
        internal static uint RefillBit(int row, int position) => 1u << (row * 4 + position);

        internal static int GapJumpSlot(int jumps, int position, int players)
            => jumps == 2 ? position : (players - 2 + position) % players;

        internal static (float X, int Rail, int Slot) RailRefill(int row, int position, int players)
        {
            if (row == RailRefills.Length)
                return (DoubleGapTakeoff - 3.6f + position * 1.25f, RelayRail - 1, GapJumpSlot(2, position, players));
            if (row == RailRefills.Length + 1)
                return (TripleGapTakeoff - 3.8f + position * 1.25f, RelayRail, GapJumpSlot(3, position, players));

            int landingCount = (players + 1) / 2;
            var refill = RailRefills[row];
            int slot = (row + position) % players;
            return position < landingCount
                ? (refill.Landing + position * 1.25f, refill.LandingRail, slot)
                : (refill.Approach + (position - landingCount) * 1.25f, refill.ApproachRail, slot);
        }

        internal int Tick { get; private set; }
        internal float Time => Tick * StepSeconds;
        internal int PlayerCount { get; }
        internal float X { get; private set; } = StartX;
        internal float Y { get; private set; } = StartY;
        internal float Speed { get; private set; } = ClimbSpeed;
        internal float Slope { get; private set; }
        internal bool Looping => loopProgress >= 0f && !loopPassed && !LoopMissed;
        internal bool LoopMissed { get; private set; }
        internal bool LoopReturning => returnSegment > 0;
        internal bool LoopBoosted => loopPassed && LastRail == 0;
        internal float CartAngle => Looping ? LoopAngle(loopProgress) : Ground < 0 ? 0f : Mathf.Atan(Slope) * Mathf.Rad2Deg;
        internal float WaveX { get; private set; } = WaveStart;
        internal int Direction { get; private set; } = 1;
        internal int ShelfReached { get; private set; }
        internal int Ground { get; private set; }
        internal int LastRail { get; private set; }
        internal int BoardTick { get; private set; } = -1;
        internal int ShaftRock { get; private set; } = -1;
        internal int ShaftRefillReadyTick { get; private set; }
        internal int FirstSurgeTick { get; private set; } = -1;
        internal int MergeSurgeTick { get; private set; } = -1;
        internal int LastSurgeTick { get; private set; } = -1;
        internal int RockA { get; private set; } = -1;
        internal int EarlyStalactiteTick { get; private set; } = -1;
        internal int LateStalactiteTick { get; private set; } = -1;
        internal int LowerRockTick { get; private set; } = -1;
        internal int RecoveryRockTick { get; private set; } = -1;
        internal int VentA { get; private set; } = -1;
        internal int VentB { get; private set; } = -1;
        internal uint CollectedRefills { get; private set; }
        internal int Presses { get; private set; }
        internal int Launches { get; private set; }
        internal int RelayLandingTick { get; private set; } = -1;
        internal int RelayJumpTick { get; private set; } = -1;
        internal float RelayLandingX { get; private set; }
        internal Failure Failed { get; private set; }
        internal bool Cleared { get; private set; }
        internal bool Riding => BoardTick >= 0;
        internal bool CanJump => !LoopReturning && (Ground >= 0 || airborneFromJump || Riding && Tick <= railEdgeGraceUntil)
            && Failed == Failure.None && !Cleared;
        internal int CartAirJumps { get; private set; }
        internal int LastCartJumpTick { get; private set; } = -1;

        private readonly int[] stock = new int[4];
        private readonly int[] used = new int[4];
        private float verticalSpeed, jumpAge, loopProgress = -1f, returnTravel;
        private int returnSegment;
        private int holder = -1, railEdgeGraceUntil = -1;
        private bool loopPassed, airborneFromJump;

        internal C4MinecartRun(int players)
        {
            PlayerCount = players;
            Refill();
        }

        internal int Stock(int slot) => stock[slot];
        internal int Used(int slot) => used[slot];

        internal bool Input(int slot, bool pressed)
        {
            if (!pressed)
            {
                if (holder == slot) ReleaseHold();
                return false;
            }
            if (slot < 0 || slot >= PlayerCount || Failed != Failure.None || Cleared) return false;
            Presses++;
            used[slot]++;
            if (stock[slot] == 0 || !CanJump) return false;
            Launch(slot);
            return true;
        }

        private void Launch(int slot)
        {
            bool boardingJump = ShelfReached == Shelves.Length - 1 && Y >= Shelves[^1].Y - .16f;
            if (Looping)
            {
                LoopMissed = true;
                verticalSpeed = 4.2f;
            }
            else if (Riding) verticalSpeed = CartJumpSpeed + (airborneFromJump ? 0f : Mathf.Max(0f, Slope * 1.5f));
            else verticalSpeed = boardingJump ? 8.25f : 9.1f;
            stock[slot]--;
            if (Riding)
            {
                CartAirJumps++;
                LastCartJumpTick = Tick;
                if (Ground == RelayRail && RelayJumpTick < 0) RelayJumpTick = Tick;
            }
            airborneFromJump = true;
            railEdgeGraceUntil = -1;
            Launches++;
            holder = slot;
            Ground = -1;
            jumpAge = 0;
        }

        internal void ReleaseHold() => holder = -1;

        internal void Step()
        {
            if (Failed != Failure.None || Cleared) return;
            Tick++;
            if (Riding) MoveCart();
            else MoveClimber();
        }

        private void MoveClimber()
        {
            float previousX = X;
            float nextX = X + Direction * ClimbSpeed * StepSeconds;
            int surfaces = Shelves.Length + ShaftCrates.Length;
            for (int i = 0; i < surfaces; i++)
            {
                Shelf shelf = ClimbSurface(i);
                if (Y >= shelf.Y - .015f || Y + ClimbBodyHeight <= shelf.Y - shelf.Depth) continue;
                float edge = Direction > 0 ? shelf.Left - ClimbHalfWidth : shelf.Right + ClimbHalfWidth;
                if ((edge - X) * Direction < 0f || (nextX - edge) * Direction < 0f) continue;
                nextX = edge;
                Direction *= -1;
                break;
            }
            X = nextX;
            bool aboveBoardingOpening = ShelfReached == Shelves.Length - 1 && Ground < 0 && Y >= BoardingY + .1f;
            float rightLimit = aboveBoardingOpening ? BoardingX + 1.95f : RightWall;
            if (X >= rightLimit || X <= LeftWall)
            {
                Direction = X >= rightLimit ? -1 : 1;
                X = Mathf.Clamp(X, LeftWall, rightLimit);
            }

            if (Ground >= 0 && !ClimbSurface(Ground).SupportsFeet(X)) Ground = -1;
            if (Ground < 0)
            {
                float previousY = Y;
                MoveAir();
                if (verticalSpeed > 0f)
                {
                    for (int i = 0; i < surfaces; i++)
                    {
                        Shelf shelf = ClimbSurface(i);
                        float underside = shelf.Y - shelf.Depth;
                        float previousHead = previousY + ClimbBodyHeight;
                        if (X + ClimbHalfWidth <= shelf.Left || X - ClimbHalfWidth >= shelf.Right ||
                            previousHead > underside + .01f || Y + ClimbBodyHeight < underside) continue;
                        Y = underside - ClimbBodyHeight;
                        verticalSpeed = 0f;
                        ReleaseHold();
                        break;
                    }
                }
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
                        airborneFromJump = false;
                        // Carry the shaft delay into the chase. A slow climb leaves less headroom.
                        WaveX = X - Mathf.Clamp(14.55f - (Time - 7.5f) * .78f, 5.2f, 15.15f);
                        Refill();
                        ReleaseHold();
                        return;
                    }
                    for (int i = surfaces - 1; i >= 0; i--)
                    {
                        Shelf shelf = ClimbSurface(i);
                        if (!Crossed(previousY, shelf.Y)) continue;
                        float contactX = Mathf.Lerp(previousX, X, Mathf.InverseLerp(previousY, Y, shelf.Y));
                        if (!shelf.SupportsFeet(contactX) || !shelf.SupportsFeet(X)) continue;
                        Land(i, shelf.Y);
                        if (i < Shelves.Length)
                        {
                            ShelfReached = Mathf.Max(ShelfReached, i);
                            if (ShelfReached >= 3 && ShaftRock < 0) ShaftRock = Tick;
                        }
                        break;
                    }
                }
            }

            if (Tick >= ShaftRefillReadyTick && Mathf.Abs(X - ShaftRefillX) <= .63f &&
                Y <= ShaftRefillY + .3f && Y + ClimbBodyHeight >= ShaftRefillY - .3f)
            {
                Refill();
                ShaftRefillReadyTick = Tick + ShaftRefillRespawnSteps;
            }

            if (Y < ShaftLavaAt(Time) + .06f)
                Failed = ShelfReached == Shelves.Length - 1 ? Failure.MissedCart : Failure.ShaftLava;
            if (TryShaftRock(Tick, ShaftRock, out Vector2 falling) && HitsRock(falling, .32f, .8f, .29f))
                Failed = Failure.Boulder;
        }

        private static Shelf ClimbSurface(int i) => i < Shelves.Length ? Shelves[i] : ShaftCrates[i - Shelves.Length];

        private void MoveCart()
        {
            AdvanceWave();
            if (LoopReturning)
            {
                MoveLoopReturn();
                return;
            }
            if (Ground >= 0)
            {
                float slopeAcceleration = -Slope * (Slope < 0f ? DownhillAcceleration : UphillResistance);
                float acceleration = (RailCruiseSpeed - Speed) * .88f + slopeAcceleration;
                Speed = Mathf.Clamp(Speed + acceleration * StepSeconds,
                    MinRailSpeed, LoopBoosted ? LoopBoostSpeed : MaxCartSpeed);
            }
            if (!loopPassed && !LoopMissed && Ground == 0 && (Looping || X + Speed * StepSeconds >= LoopStart))
            {
                MoveLoop();
                if (WaveHasReachedCart()) Failed = Failure.Wave;
                return;
            }
            X += Speed * StepSeconds;
            if (!loopPassed && Ground < 0 && X >= LoopStart) LoopMissed = true;
            if (LoopMissed && X >= LoopTakeoff)
            {
                X = LoopTakeoff;
                if (Ground < 0 && Y > LoopReturnTrack[0].y) MoveAir();
                if (Ground >= 0 || Y <= LoopReturnTrack[0].y)
                {
                    Land(0, LoopReturnTrack[0].y);
                    returnSegment = 1;
                    returnTravel = 0f;
                }
                return;
            }

            if (Ground == UpperBranch && X >= UpperBranchEnd) Ground = LastRail = 1;
            if ((Ground == LowerBranch || Ground == 2) && X >= ForkMerge) Ground = LastRail = 3;
            if (Ground >= 0 && OnCartRail(Ground, X))
            {
                Y = CartSurface(Ground, X, Tick, BoardTick, out float slope);
                Slope = slope;
            }
            else
            {
                if (Ground >= 0)
                {
                    Ground = -1;
                    // Allow the first jump for 0.15 s after the cart rolls off a broken rail.
                    railEdgeGraceUntil = Tick + RailEdgeGraceSteps;
                    verticalSpeed = Mathf.Min(0, Speed * Slope);
                    jumpAge = 0;
                }
                float previousY = Y;
                MoveAir();
                TryLandCart(previousY);
            }

            if (X >= RockAStart) RockA = Arm(RockA);
            if (X >= RockStart(EarlyStalactite)) EarlyStalactiteTick = Arm(EarlyStalactiteTick);
            if (X >= RockStart(LateStalactite)) LateStalactiteTick = Arm(LateStalactiteTick);
            if (X >= LowerRockCue) LowerRockTick = Arm(LowerRockTick);
            if (X >= RecoveryRockCue) RecoveryRockTick = Arm(RecoveryRockTick);
            if (X >= FirstSurgeCue) FirstSurgeTick = Arm(FirstSurgeTick);
            if (X >= ForkMerge) MergeSurgeTick = Arm(MergeSurgeTick);
            if (X >= LastSurgeCue) LastSurgeTick = Arm(LastSurgeTick);
            if (X >= FirstVent.X - FirstVent.Lead) VentA = Arm(VentA);
            if (X >= SecondVent.X - SecondVent.Lead) VentB = Arm(VentB);
            if (Ground >= 0) CollectRailRefills();

            if (Y < -10.8f) Failed = Failure.Fall;
            else if (WaveHasReachedCart()) Failed = Failure.Wave;
            else if (SurgeHits(FirstSurgeCue, FirstSurgeTick) || SurgeHits(ForkMerge, MergeSurgeTick) ||
                SurgeHits(LastSurgeCue, LastSurgeTick)) Failed = Failure.Surge;
            else if (X > RoofLeft && X < RoofRight && Y + CartBody > RoofBottom ||
                X > SecondRoofLeft && X < SecondRoofRight && Y + CartBody > SecondRoofBottom) Failed = Failure.Roof;
            else if (StalactiteHits(EarlyStalactite, EarlyStalactiteTick) ||
                StalactiteHits(LateStalactite, LateStalactiteTick)) Failed = Failure.Stalactite;
            else if (RockHit(FirstRock, RockA) ||
                ForkRockHit(true, 0, LowerRockTick) || ForkRockHit(true, 1, LowerRockTick) ||
                ForkRockHit(false, 0, RecoveryRockTick)) Failed = Failure.Boulder;
            else if (VentHit(FirstVent, VentA) || VentHit(SecondVent, VentB)) Failed = Failure.Jet;
            else if (X >= ExitX && Ground == Rails.Length - 1) Cleared = true;
        }

        private void AdvanceWave()
        {
            float downhill = Mathf.InverseLerp(24f, 46f, WaveX);
            float finale = Mathf.InverseLerp(177f, 213f, WaveX);
            float surge = Mathf.Sin(Age(Tick, BoardTick) * 1.55f);
            float speed = Mathf.Lerp(Mathf.Lerp(8.38f, 9.79f, downhill), 10.65f, finale);
            if (LastRail > 0) speed += 2.5f * Mathf.InverseLerp(11.5f, 19.5f, X - WaveX);
            WaveX += (speed + .32f * surge) * StepSeconds;
            if (!loopPassed) WaveX = Mathf.Min(WaveX, LoopLavaGate);
        }

        private bool WaveHasReachedCart() => X - WaveX < WaveContactDistance;

        private bool SurgeHits(float cue, int at) =>
            TrySurge(cue, Tick, at, out float x, out float height) &&
            Mathf.Abs(X - x) < SurgeHalfWidth + CartContactHalfWidth && Y < SurgeContactTop(X, height);

        internal static float SurgeContactTop(float x, float height) => WaveSurface(x) + height - .04f;

        internal static bool TrySurge(float cue, int tick, int start, out float x, out float height)
        {
            float age = Age(tick, start);
            x = cue - SurgeStartOffset + age * 18.8f;
            height = 1.08f * Mathf.Clamp01(age / .23f) * Mathf.Clamp01((1.48f - age) / .24f);
            return age >= 0f && age < 1.48f;
        }

        private void MoveLoop()
        {
            loopProgress = loopProgress < 0f ? (X + Speed * StepSeconds - LoopStart) / LoopLength :
                loopProgress + Speed * StepSeconds / LoopLength;
            loopProgress = Mathf.Clamp01(loopProgress);
            Vector2 pose = LoopPose(loopProgress);
            X = pose.x;
            Y = pose.y;
            Slope = 0f;
            loopPassed = loopProgress >= 1f;
            if (loopPassed)
            {
                Speed = LoopBoostSpeed;
                RailHeight(0, LoopExit, out float slope);
                Slope = slope;
            }
        }

        private void MoveLoopReturn()
        {
            Speed = 10.5f;
            returnTravel += Speed * StepSeconds;
            while (returnSegment < LoopReturnTrack.Length)
            {
                Vector2 from = LoopReturnTrack[returnSegment - 1];
                Vector2 to = LoopReturnTrack[returnSegment];
                float dx = to.x - from.x;
                float dy = to.y - from.y;
                float length = Mathf.Sqrt(dx * dx + dy * dy);
                if (returnTravel < length)
                {
                    float progress = returnTravel / length;
                    X = Mathf.Lerp(from.x, to.x, progress);
                    Y = Mathf.Lerp(from.y, to.y, progress);
                    Slope = dy / dx;
                    return;
                }
                returnTravel -= length;
                returnSegment++;
            }
            returnSegment = 0;
            LoopMissed = false;
            loopProgress = -1f;
            X = LoopReturnJoin;
            float y = RailHeight(0, X, out float slope);
            Slope = slope;
            Land(0, y);
            Refill();
        }

        internal static Vector2 LoopPose(float progress)
        {
            float radians = progress * 2f * Mathf.PI;
            float baseY = Mathf.Lerp(RailHeight(0, LoopStart, out _), RailHeight(0, LoopExit, out _), progress);
            return new Vector2(Mathf.Lerp(LoopStart, LoopExit, progress) + LoopRadius * Mathf.Sin(radians),
                baseY + LoopRadius * (1f - Mathf.Cos(radians)));
        }

        internal static float LoopAngle(float progress)
        {
            float radians = progress * 2f * Mathf.PI;
            float rise = RailHeight(0, LoopExit, out _) - RailHeight(0, LoopStart, out _);
            float tangent = 2f * Mathf.PI * LoopRadius;
            return Mathf.Atan2(rise + tangent * Mathf.Sin(radians),
                LoopExit - LoopStart + tangent * Mathf.Cos(radians)) * Mathf.Rad2Deg;
        }

        internal static float RockStart(Trap rock) => rock.X - rock.Lead;
        private static float RockAStart => RockStart(FirstRock);
        private int Arm(int started) => started >= 0 ? started : Tick;

        private void MoveAir()
        {
            bool held = holder >= 0 && jumpAge < .18f;
            float gravity = Riding ? (held ? CartHeldGravity : CartGravity) : (held ? 14.2f : Gravity);
            Y += verticalSpeed * StepSeconds - gravity * StepSeconds * StepSeconds * .5f;
            verticalSpeed -= gravity * StepSeconds;
            jumpAge += StepSeconds;
        }

        private bool Crossed(float previousY, float height) => previousY >= height - .04f && Y <= height;

        private void TryLandCart(float previousY)
        {
            if (verticalSpeed > 0) return;
            if ((LastRail == 1 && TryLandBranch(UpperBranch, previousY)) ||
                (LastRail == 2 && TryLandBranch(LowerBranch, previousY))) return;
            for (int i = LastRail; i < Rails.Length; i++)
            {
                if (!OnCartRail(i, X)) continue;
                float surface = CartSurface(i, X, Tick, BoardTick, out float slope);
                if (!Crossed(previousY, surface)) return;
                Land(i, surface);
                LastRail = i;
                Slope = slope;
                if (i == RelayRail && RelayLandingTick < 0)
                {
                    RelayLandingTick = Tick;
                    RelayLandingX = X;
                }
                return;
            }
        }

        private bool TryLandBranch(int rail, float previousY)
        {
            if (!OnCartRail(rail, X)) return false;
            float surface = CartSurface(rail, X, Tick, BoardTick, out float slope);
            if (!Crossed(previousY, surface)) return false;
            Land(rail, surface);
            Slope = slope;
            return true;
        }

        private static bool OnCartRail(int rail, float x)
        {
            if (rail == UpperBranch) return x >= UpperBranchLeft && x < UpperBranchEnd;
            if (rail == LowerBranch) return x >= LowerBranchLeft && x < ForkMerge;
            if (rail == 2 && x > UpperGapLeft && x < UpperGapRight) return false;
            return x >= Rails[rail][0].x && x <= Rails[rail][^1].x;
        }

        private void Land(int surface, float y)
        {
            Ground = surface;
            Y = y;
            verticalSpeed = 0;
            airborneFromJump = false;
            CartAirJumps = 0;
            railEdgeGraceUntil = -1;
            ReleaseHold();
        }

        private bool RockHit(Trap rock, int at) => TryRock(rock, Tick, at, out Vector2 pose, out _)
            && HitsRock(pose, rock.Size, CartBody, .43f);

        internal static Vector2 StalactiteTip(Trap rock, int tick, int at)
        {
            float fall = Mathf.Clamp01(Age(tick, at) / StalactiteFallTime);
            return new Vector2(rock.X, GroundY(rock.X) + Mathf.Lerp(5.2f, StalactiteClearance, fall * fall));
        }

        private bool StalactiteHits(Trap rock, int at)
        {
            if (at < 0 || Mathf.Abs(X - rock.X) >= StalactiteTrackHalfWidth(rock)) return false;
            return Y + CartBody > StalactiteTip(rock, Tick, at).y;
        }

        internal static float StalactiteTrackHalfWidth(Trap rock) => rock.Size + .43f;

        private bool ForkRockHit(bool lower, int index, int at) =>
            TryForkRock(lower, index, Tick, at, out Vector2 pose, out _) &&
            HitsRock(pose, lower ? LowerRockRadius : RecoveryRockRadius, CartBody, .43f);

        internal static bool TryForkRock(bool lower, int index, int tick, int at, out Vector2 pose, out float roll)
        {
            float age = Age(tick, at) - index * .32f;
            if (!lower)
            {
                float descent = Mathf.Clamp01(age / .45f);
                roll = Mathf.Max(0f, age - .45f);
                float recoveryX = 165.8f - roll * 7.6f;
                float fall = Mathf.Max(0f, (LowerBranchLeft - recoveryX) / 7.6f);
                float height = RecoveryRockRadius + (1f - descent * descent) * .85f - 12f * fall * fall;
                pose = new Vector2(recoveryX, TrackHeight(RecoveryTrack, recoveryX, out _) + height);
                return age >= 0f && fall < .65f;
            }
            float drop = Mathf.Clamp01(age / .65f);
            roll = Mathf.Max(0f, age - .65f);
            float x = 115.8f - roll * 6.3f;
            pose = new Vector2(x, GroundY(x) + LowerRockRadius + (1f - drop * drop) * .72f);
            return age >= 0f && x >= 106f;
        }

        private bool HitsRock(Vector2 pose, float radius, float bodyHeight, float bodyWidth) =>
            Mathf.Abs(X - pose.x) < radius + bodyWidth && Y < pose.y + radius - .08f && Y + bodyHeight > pose.y - radius + .06f;

        private bool VentHit(Trap vent, int at)
        {
            if (Mathf.Abs(X - vent.X) >= .81f) return false;
            float jet = Jet(vent, Tick, at);
            return jet > .14f && Y < GroundY(vent.X) + jet - .08f;
        }

        internal static float ShaftLavaAt(float time) => StartY - 2.18f + time * .72f;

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
            float x = rock.X + 3.9f - descent * 1.55f - roll * 3.25f;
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

        internal static float WaveSurface(float x)
        {
            if (x < BoardingX) return BoardingY;
            if (x >= UpperGapLeft && x < LowerBranchLeft)
                return Mathf.Lerp(GroundY(UpperGapLeft), RecoveryTrack[0].y, Mathf.InverseLerp(UpperGapLeft, LowerBranchLeft, x));
            if (x >= LowerBranchLeft && x < ForkMerge) return CartSurface(LowerBranch, x, 0, -1, out _);
            for (int i = 1; i < Rails.Length; i++)
            {
                Vector2 left = Rails[i - 1][^1], right = Rails[i][0];
                if (x > left.x && x < right.x) return Mathf.Lerp(left.y, right.y, Mathf.InverseLerp(left.x, right.x, x));
            }
            return GroundY(x);
        }

        internal static float RailHeight(int index, float x, out float slope) => TrackHeight(Rails[index], x, out slope);

        private static float TrackHeight(Vector2[] points, float x, out float slope)
        {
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

        internal static float LiftOffset(int tick, int boardTick)
            => boardTick < 0 ? 0f : .46f * Mathf.Sin(Age(tick, boardTick) * 2.05f);

        internal static float CartSurface(int rail, float x, int tick, int boardTick, out float slope)
        {
            if (rail == LowerBranch) return TrackHeight(RecoveryTrack, x, out slope);
            if (rail == UpperBranch)
            {
                const float offset = 1.83f;
                float baseHeight = RailHeight(1, x, out slope);
                if (x > UpperBranchMerge && x < UpperBranchEnd) slope -= offset / (UpperBranchEnd - UpperBranchMerge);
                return baseHeight + offset * (1f - Mathf.InverseLerp(UpperBranchMerge, UpperBranchEnd, x));
            }
            float height = RailHeight(rail, x, out slope);
            return rail == RelayRail ? height + LiftOffset(tick, boardTick) : height;
        }

        private void CollectRailRefills()
        {
            for (int row = 0; row < RefillRowCount; row++)
            {
                for (int position = 0; position < RefillCount(row, PlayerCount); position++)
                {
                    var refill = RailRefill(row, position, PlayerCount);
                    uint bit = RefillBit(row, position);
                    if (Ground != refill.Rail || (CollectedRefills & bit) != 0 || Mathf.Abs(X - refill.X) > .55f)
                        continue;
                    int slot = refill.Slot;
                    if (stock[slot] >= JumpPermissionManager.GetStartingCapacity(PlayerCount, slot)) continue;
                    stock[slot]++;
                    CollectedRefills |= bit;
                    RecoveryGranted?.Invoke(false);
                }
            }
        }

        private void Refill()
        {
            bool recovered = false;
            for (int i = 0; i < stock.Length; i++)
            {
                int capacity = JumpPermissionManager.GetStartingCapacity(PlayerCount, i);
                recovered |= stock[i] < capacity;
                stock[i] = capacity;
            }
            if (recovered) RecoveryGranted?.Invoke(true);
        }

    }
}
