using System;

namespace JumpJumpJumpJump.ChapterC
{
    internal sealed class C2MazeRun
    {
        internal const double StepSeconds = 1.0 / 120;
        internal const int FirstFloorY = 115;
        private const int Gravity = 1850;
        private const int JumpSpeed = 670;
        private const int PursuitWolf = 3;
        private const int PursuitStartFloor = 4;
        private const int StayOnFloor = -2;

        internal readonly struct Floor
        {
            internal readonly double West, East, GapLeft, GapRight, Y, EastY, LeftWall, RightWall;
            internal readonly bool ExitRight;

            internal Floor(double west, double east, double gapLeft, double gapRight,
                double y, double eastY, double leftWall, double rightWall, bool exitRight)
            {
                West = west;
                East = east;
                GapLeft = gapLeft;
                GapRight = gapRight;
                Y = y;
                EastY = eastY;
                LeftWall = leftWall;
                RightWall = rightWall;
                ExitRight = exitRight;
            }
        }

        internal sealed class CourseLayout
        {
            internal Floor[] Floors;
            internal (double X, double Top, double Bottom, double HalfWidth)[] Crates;
            internal (double Left, double Right, double Top, double Bottom)[] Pits;
            internal (double WestX, double EastX, double WestY, double EastY)[] Plates;
            internal (double Left, double Right, double Y)[] Bridges;
            internal (double X, double Y, int Floor, JumpPlayerColor Color)[] Refills;
            internal (double X, double Y)[] Spawns;
            internal (double X, double Y)[][] MainStairs, BranchStairs;
            internal (double X, double Y) Exit;
        }

        internal static bool ReturnOnEast(int floor) => floor is 4 or 6 or 8 or 10 or 12;

        private static readonly (int Floor, int Direction, int WolfMask)[] SideStairs =
        {
            (0,-1,15), (1,1,15), (2,-1,15), (6,1,10), (8,1,5), (10,1,9), (12,1,6)
        };
        private static readonly int[] DeepSpeeds = { 318, 252, 307, 248 };

        internal enum Outcome : byte { Playing, Wolf, Spikes, Fall, Cleared }

        internal sealed class Runner
        {
            internal double X, Y, Velocity;
            internal int Floor, Direction, Speed;
            internal bool Grounded = true, Out, OpeningRun;
            internal bool OnStair, Turned;
            internal int Side = -1;
            internal double StairProgress, Lift, LiftSpeed;
            internal int LastCrate = -1;
            internal int NextPursuitTurn;
            internal Runner(double x, double y, int floor, int dir, int speed)
            {
                X = x; Y = y; Floor = floor; Direction = dir; Speed = speed;
            }
        }

        private readonly int[] remaining = new int[4];
        private readonly int[] capacity = new int[4];
        private readonly CourseLayout map;
        private readonly int players;
        private readonly int[] playerStairs;
        internal readonly Runner Player;
        internal readonly Runner[] Wolves;
        internal static readonly (int Floor, int Direction, int Speed)[] WolfStarts =
            { (0, 1, 235), (0, -1, 207), (2, 1, 156), (3, -1, 151) };
        internal int Tick { get; private set; }
        internal Outcome Result { get; private set; }
        internal event Action PersonalRecoveryGranted;
        internal ushort Bridges { get; private set; }
        internal ulong UsedRefills { get; private set; }
        internal int LastFloorEntrySide { get; private set; } = -1;
        internal bool CanJump => Result == Outcome.Playing && Array.Exists(remaining, n => n > 0);

        internal C2MazeRun(int players, CourseLayout map)
        {
            this.players = players;
            this.map = map;
            playerStairs = new int[map.Floors.Length];
            Array.Fill(playerStairs, StayOnFloor);
            Player = Spawn(0, 0, 1, 245);
            Wolves = new Runner[WolfStarts.Length];
            for (int i = 0; i < Wolves.Length; ++i)
            {
                var w = WolfStarts[i];
                Wolves[i] = Spawn(i + 1, w.Floor, w.Direction, w.Speed);
            }
            Wolves[0].OpeningRun = true;
            for (int i = 0; i < players; ++i)
                remaining[i] = capacity[i] = JumpPermissionManager.GetStartingCapacity(players, i);
        }

        private Runner Spawn(int index, int floor, int direction, int speed)
        {
            var spawn = map.Spawns[index];
            return new Runner(spawn.X, spawn.Y, floor, direction, speed)
            {
                Grounded = Math.Abs(spawn.Y - GroundY(spawn.X, floor)) < .01
            };
        }

        internal int Remaining(int slot) => remaining[slot];

        internal bool Jump(int slot)
        {
            if (Result != Outcome.Playing || slot < 0 || slot >= remaining.Length || remaining[slot] == 0) return false;
            --remaining[slot];
            if (Player.OnStair) Player.LiftSpeed = JumpSpeed;
            else
            {
                Player.Velocity = -JumpSpeed;
                Player.Grounded = false;
            }
            return true;
        }

        internal void Step()
        {
            if (Result != Outcome.Playing) return;
            ++Tick;
            UpdateBridges();
            for (int i = 0; i < Wolves.Length; ++i)
            {
                Runner w = Wolves[i];
                if (w.Out) continue;
                if (i == PursuitWolf && (w.Floor >= PursuitStartFloor || Player.Floor >= PursuitStartFloor))
                {
                    MovePursuitWolf(w);
                    continue;
                }
                if (w.OpeningRun)
                {
                    if (w.Floor == 0 && w.X < 780) w.Speed = 400;
                    else { w.OpeningRun = false; w.Speed = 235; }
                }
                if (w.Floor >= 5) w.Speed = DeepSpeeds[i];
                Move(w, i);
            }

            Move(Player, -1);
            if (Result != Outcome.Playing) return;
            CollectRefills();

            foreach (Runner wolf in Wolves)
            {
                if (!wolf.Out && Math.Abs(wolf.X - Player.X) < 29 &&
                    Player.Y > wolf.Y - 31 && Player.Y - 33 < wolf.Y - 4)
                {
                    Result = Outcome.Wolf;
                    return;
                }
            }
            if (Player.Floor == map.Floors.Length - 1 && Math.Abs(Player.X - map.Exit.X) < 14 &&
                Player.Y >= map.Exit.Y - 28 && Player.Y <= map.Exit.Y + 35) Result = Outcome.Cleared;
        }

        private void MovePursuitWolf(Runner wolf)
        {
            int floorsBehind = Player.Floor - wolf.Floor;
            if (floorsBehind < 0)
            {
                Move(wolf, PursuitWolf, StayOnFloor);
                return;
            }

            if (floorsBehind > 0)
            {
                int stair = playerStairs[wolf.Floor];
                if (stair == StayOnFloor || floorsBehind > 1) stair = NearestStair(wolf);
                if (!wolf.OnStair)
                {
                    wolf.Direction = stair < 0
                        ? (map.Floors[wolf.Floor].ExitRight ? 1 : -1)
                        : (wolf.X < map.BranchStairs[stair][0].X ? 1 : -1);
                }
                wolf.Speed = floorsBehind > 1 ? 515 : 395;
                Move(wolf, PursuitWolf, stair);
                return;
            }

            double offset = Player.X - wolf.X;
            double distance = Math.Abs(offset);
            if (!wolf.OnStair && distance > 65 && Tick >= wolf.NextPursuitTurn && Math.Sign(offset) != wolf.Direction)
            {
                wolf.Direction = Math.Sign(offset);
                wolf.NextPursuitTurn = Tick + 48;
            }
            wolf.Speed = distance > 330 ? 325 : distance > 145 ? 265 : 221;
            Move(wolf, PursuitWolf, StayOnFloor);
        }

        private int NearestStair(Runner wolf)
        {
            int stair = -1;
            double shortest = Math.Abs(wolf.X - map.MainStairs[wolf.Floor][0].X);
            for (int i = 0; i < SideStairs.Length; ++i)
            {
                if (SideStairs[i].Floor != wolf.Floor) continue;
                double distance = Math.Abs(wolf.X - map.BranchStairs[i][0].X);
                if (distance >= shortest) continue;
                stair = i;
                shortest = distance;
            }
            return stair;
        }

        private void CollectRefills()
        {
            for (int i = 0; i < map.Refills.Length; ++i)
            {
                var refill = map.Refills[i];
                ulong bit = 1UL << i;
                if ((UsedRefills & bit) != 0 || Player.Floor != refill.Floor ||
                    Math.Abs(Player.X - refill.X) >= 23 || Math.Abs(Player.Y - 15 - refill.Y) >= 38) continue;

                int slot = (int)JumpPermissionManager.ResolveRecoveryColor(refill.Color, players);
                if (remaining[slot] >= capacity[slot]) continue;
                ++remaining[slot];
                UsedRefills |= bit;
                PersonalRecoveryGranted?.Invoke();
            }
        }

        private void UpdateBridges()
        {
            ushort next = 0;
            for (int i = 0; i < map.Bridges.Length; ++i)
            {
                var bridge = map.Bridges[i];
                var plates = map.Plates[i];
                bool occupied = (Bridges & (1 << i)) != 0 && Player.Floor == i && Player.Grounded &&
                    Player.X >= bridge.Left && Player.X <= bridge.Right && Math.Abs(Player.Y - bridge.Y) < .01;
                foreach (Runner wolf in Wolves)
                {
                    if (wolf.Out || wolf.Floor != i || !wolf.Grounded) continue;
                    bool onBridge = wolf.X >= bridge.Left && wolf.X <= bridge.Right && Math.Abs(wolf.Y - bridge.Y) < .01;
                    bool onWest = wolf.X >= plates.WestX - 27 && wolf.X <= bridge.Left && Math.Abs(wolf.Y - plates.WestY) <= 16;
                    bool onEast = wolf.X <= plates.EastX + 27 && wolf.X >= bridge.Right && Math.Abs(wolf.Y - plates.EastY) <= 16;
                    occupied |= onBridge || onWest || onEast;
                }
                if (occupied) next |= (ushort)(1 << i);
            }
            Bridges = next;
        }

        private double GroundY(double x, int floor)
        {
            Floor f = map.Floors[floor];
            if (x < f.West || x > f.East) return double.PositiveInfinity;
            if (x <= f.GapLeft) return f.Y;
            if (x >= f.GapRight) return f.EastY;
            if (floor >= map.Bridges.Length) return double.PositiveInfinity;
            var bridge = map.Bridges[floor];
            return (Bridges & (1 << floor)) != 0 && x >= bridge.Left && x <= bridge.Right ? bridge.Y : double.PositiveInfinity;
        }


        private void MoveOnStair(Runner actor, bool isPlayer)
        {
            actor.StairProgress = Math.Min(3, actor.StairProgress + StepSeconds * actor.Speed / 52);
            int i = Math.Min(2, (int)actor.StairProgress);
            double f = actor.StairProgress - i;
            var points = actor.Side < 0 ? map.MainStairs[actor.Floor] : map.BranchStairs[actor.Side];
            var from = points[i];
            var to = points[i + 1];
            if (actor.Lift > 0 || actor.LiftSpeed > 0)
            {
                actor.LiftSpeed -= Gravity * StepSeconds;
                actor.Lift = Math.Max(0, actor.Lift + actor.LiftSpeed * StepSeconds);
            }
            actor.X = from.X + (to.X - from.X) * f;
            actor.Y = from.Y + (to.Y - from.Y) * f - actor.Lift;
            if (i >= 1 && actor.Side < 0 && !actor.Turned)
            {
                actor.Direction *= -1;
                actor.Turned = true;
            }

            if (actor.StairProgress < 3) return;
            int side = actor.Side;
            actor.OnStair = false;
            actor.Grounded = actor.Lift == 0 && Math.Abs(actor.Y - GroundY(actor.X, actor.Floor + 1)) < .01;
            actor.Velocity = actor.Grounded ? 0 : -actor.LiftSpeed;
            EnterFloor(actor, actor.Floor + 1, isPlayer, side);
        }

        private void EnterFloor(Runner actor, int floor, bool isPlayer, int side)
        {
            actor.Floor = floor;
            if (!isPlayer) return;
            LastFloorEntrySide = side;
        }

        private static void StartStair(Runner actor, int side)
        {
            actor.OnStair = true;
            actor.Side = side;
            actor.Turned = false;
            actor.StairProgress = actor.Lift = actor.LiftSpeed = 0;
        }

        private void Move(Runner actor, int wolf, int? pursuitStair = null)
        {
            bool isPlayer = wolf < 0;
            if (actor.OnStair) { MoveOnStair(actor, isPlayer); return; }

            double previousX = actor.X, previousY = actor.Y;
            int floor = actor.Floor;
            Floor f = map.Floors[floor];
            bool last = floor == map.Floors.Length - 1;
            actor.X += actor.Direction * actor.Speed * StepSeconds;
            double minX = f.LeftWall + 9, maxX = f.RightWall - 9;
            if (pursuitStair == StayOnFloor)
            {
                minX = Math.Max(minX, f.West + 1);
                maxX = Math.Min(maxX, f.East - 1);
                if (last)
                {
                    if (previousX >= f.GapRight && actor.X < f.GapRight + 1)
                    {
                        actor.X = f.GapRight + 1;
                        return;
                    }
                    if (previousX <= f.GapLeft && actor.X > f.GapLeft - 1)
                    {
                        actor.X = f.GapLeft - 1;
                        return;
                    }
                }
            }
            if (actor.X < minX || actor.X > maxX)
            {
                actor.X = Math.Clamp(actor.X, minX, maxX);
                actor.Direction *= -1;
            }

            if (isPlayer && floor < map.Crates.Length && map.Crates[floor].HalfWidth > 0)
            {
                var box = map.Crates[floor];
                if (Math.Abs(actor.X-box.X) <= box.HalfWidth + 12 && actor.Y - 30 <= box.Bottom &&
                    actor.Y >= box.Top && actor.LastCrate != floor)
                {
                    actor.Direction *= -1;
                    actor.X = previousX;
                    actor.LastCrate = floor;
                }
                if (actor.LastCrate >= 0 && Math.Abs(actor.X-map.Crates[actor.LastCrate].X) > map.Crates[actor.LastCrate].HalfWidth + 20) actor.LastCrate = -1;
            }

            if (!last && pursuitStair is null or -1 &&
                (f.ExitRight ? actor.X > map.MainStairs[floor][0].X : actor.X < map.MainStairs[floor][0].X) &&
                actor.Y >= map.MainStairs[floor][0].Y - 1)
            {
                if (isPlayer) playerStairs[floor] = -1;
                StartStair(actor, -1);
                return;
            }
            if (actor.Grounded)
            {
                for (int i = 0; i < SideStairs.Length; ++i)
                {
                    var stair = SideStairs[i];
                    bool canUseStair = pursuitStair.HasValue ? pursuitStair == i :
                        stair.Direction == actor.Direction && (isPlayer || (stair.WolfMask & (1 << wolf)) != 0);
                    if (stair.Floor != floor || !canUseStair || Math.Abs(actor.Y - map.BranchStairs[i][0].Y) > 12 ||
                        (previousX - map.BranchStairs[i][0].X)*actor.Direction > 0 || (actor.X - map.BranchStairs[i][0].X)*actor.Direction <= 0) continue;
                    if (isPlayer) playerStairs[floor] = i;
                    actor.Direction = stair.Direction;
                    StartStair(actor, i);
                    return;
                }
                if (Math.Abs(GroundY(actor.X, floor) - actor.Y) < .01) return;
                actor.Grounded = false;
                actor.Velocity = 0;
            }

            actor.Velocity += Gravity * StepSeconds;
            actor.Y += actor.Velocity * StepSeconds;
            if (actor.Velocity < 0) return;
            var pit = map.Pits[floor];
            if (pit.Right > pit.Left && actor.Y >= pit.Top && previousY <= pit.Bottom &&
                actor.X+10 > pit.Left && actor.X-10 < pit.Right)
            {
                if (isPlayer) Result = Outcome.Spikes;
                else actor.Out = true;
                return;
            }

            for (int i = floor; i < map.Floors.Length; ++i)
            {
                double y = GroundY(actor.X, i);
                if (previousY > y || actor.Y < y) continue;
                if (i > floor) EnterFloor(actor, i, isPlayer, -1);
                actor.Y = y;
                actor.Grounded = true;
                actor.Velocity = 0;
                return;
            }
            if (isPlayer && actor.Y > map.Floors[^1].Y + 140) Result = Outcome.Fall;
        }
    }
}
