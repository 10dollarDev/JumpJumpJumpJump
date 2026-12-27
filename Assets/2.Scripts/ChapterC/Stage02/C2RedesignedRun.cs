using JumpJumpJumpJump.Networking;
using System;
using UnityEngine;
using static JumpJumpJumpJump.ChapterC.C2RedesignedLayout;
namespace JumpJumpJumpJump.ChapterC
{
    // Host simulation in the draft's coordinates (Y points down). The scene supplies all geometry.
    internal sealed class C2RedesignedRun
    {
        internal static double StepSeconds => UnityEngine.Time.fixedDeltaTime;
        private const double StairSpeed = 520, Gravity = 1850, JumpSpeed = 670;
        private const double PlayerHalf = 12, PlayerHeight = 31, WolfHalf = 18, WolfHeight = 35;
        private const double ContactMargin = 2.5, WolfSpacing = WolfHalf * 2 + 3;
        private static int BridgeHoldTicks => (int)Math.Round(1 / StepSeconds);
        internal enum Outcome : byte { Playing, Wolf, Spikes, Fall, Cleared }
        internal readonly struct Area
        {
            internal readonly double Left, Right, Top, Bottom;
            internal Area(double left, double right, double top, double bottom)
            { Left = left; Right = right; Top = top; Bottom = bottom; }
            internal bool Exists => Right > Left;
            internal double Center => (Left + Right) * .5;
            internal bool Contains(double x) => Exists && x >= Left && x <= Right;
            internal bool Interior(double x) => x > Left && x < Right;
            internal bool Overlaps(double x, double half) => Exists && x + half > Left && x - half < Right;
        }

        internal readonly struct Solid
        {
            internal readonly SolidKind Kind;
            internal readonly Area Area;
            internal Solid(SolidKind kind, Area area) { Kind = kind; Area = area; }
        }

        internal sealed class Floor
        {
            internal readonly int Index;
            internal readonly double Left, Right, Y, Ceiling;
            internal readonly Area Spikes, Bridge, Collapse, Upper, Crate;
            internal readonly Solid[] Solids;
            internal Stair[] Down;
            internal Stair Return;
            internal Floor(int index, double left, double right, double y, double ceiling,
                Area spikes, Area bridge, Area collapse, Solid[] solids)
            {
                Index = index; Left = left; Right = right; Y = y; Ceiling = ceiling;
                Spikes = spikes; Bridge = bridge; Collapse = collapse; Solids = solids;
                foreach (Solid solid in solids)
                {
                    if (solid.Kind == SolidKind.Upper) Upper = solid.Area;
                    if (solid.Kind == SolidKind.Crate) Crate = solid.Area;
                }
            }
        }

        internal sealed class Stair
        {
            internal readonly int Id, From, To, Direction, ExitDirection;
            internal readonly StairKind Kind;
            internal readonly Vector2[] Points;
            internal readonly double[] Segments;
            internal readonly double Length;
            internal Stair(int id, int from, int to, StairKind kind, Vector2[] points)
            {
                Id = id; From = from; To = to; Kind = kind; Points = points;
                Direction = Math.Sign(points[1].x - points[0].x);
                ExitDirection = Math.Sign(points[^1].x - points[^2].x);
                Segments = new double[points.Length - 1];
                for (int i = 0; i < Segments.Length; i++)
                {
                    Vector2 d = points[i + 1] - points[i];
                    Segments[i] = Math.Sqrt(d.x * (double)d.x + d.y * (double)d.y);
                    if (Segments[i] <= 0) throw new InvalidOperationException("C2 stair has coincident points.");
                    Length += Segments[i];
                }
            }
        }

        internal readonly struct Refill
        {
            internal readonly int Floor;
            internal readonly JumpPlayerColor Color;
            internal readonly Area Trigger;
            internal Refill(int floor, JumpPlayerColor color, Area trigger)
            { Floor = floor; Color = color; Trigger = trigger; }
        }

        internal readonly struct WolfStart
        {
            internal readonly WolfKind Kind;
            internal readonly int Floor, Direction, First, Last, Travel;
            internal readonly double Speed;
            internal readonly bool Pursuer;
            internal readonly Vector2 Position;
            internal WolfStart(WolfLink link, Vector2 position)
            {
                Kind = link.kind; Floor = link.floor; Direction = link.direction; First = link.firstFloor;
                Last = link.lastFloor; Travel = link.travel; Speed = link.speed; Pursuer = link.pursuer; Position = position;
            }
        }

        internal sealed class Course
        {
            internal readonly Floor[] Floors;
            internal readonly Stair[] Stairs;
            internal readonly Vector2 Start;
            internal readonly Area Exit;
            internal readonly Refill[] Refills;
            internal readonly WolfStart[] Wolves;
            internal Course(Floor[] floors, Stair[] stairs, Vector2 start, Area exit, Refill[] refills, WolfStart[] wolves)
            { Floors = floors; Stairs = stairs; Start = start; Exit = exit; Refills = refills; Wolves = wolves; }
        }

        internal sealed class Runner
        {
            internal double X, Y, Velocity, Speed, BaseSpeed, Progress, YieldSpeed;
            internal int Floor, Direction, Stair = -1, First, Last, Travel, YieldUntil;
            internal WolfKind Kind;
            internal bool Grounded = true, Drop, Pursuer, OverWolf, Passing;
            internal bool OnFloor(int floor) => Floor == floor && Stair < 0 && !Drop;
        }

        private readonly struct Position
        {
            internal readonly double X, Y;
            internal Position(Runner r) { X = r.X; Y = r.Y; }
        }

        private readonly Course course;
        private readonly double playerSpeed;
        private readonly int[] bridgeUntil, collapseEntry;
        private readonly Stair[] route;
        private readonly Position[] wolfBefore, wolfMoved;
        internal readonly Runner Player;
        internal readonly Runner[] Wolves;
        internal int Tick { get; private set; }
        internal Outcome Result { get; private set; }
        internal ulong UsedRefills;
        internal ushort Bridges { get; private set; }
        internal ushort Armed { get; private set; }
        internal ushort Broken { get; private set; }
        internal CoursePhysics Actor;
        internal C2RedesignedLayout Layout;
        internal bool CanJump => Result == Outcome.Playing && Player.Stair < 0;
        internal C2RedesignedRun(Course course, double speed)
        {
            this.course = course;
            playerSpeed = speed;
            Player = new Runner { X = course.Start.x, Y = course.Start.y, Direction = 1, Speed = speed };
            Wolves = Array.ConvertAll(course.Wolves, w => new Runner
            {
                X = w.Position.x, Y = w.Position.y, Floor = w.Floor, Direction = w.Direction,
                Speed = w.Speed, BaseSpeed = w.Speed, Kind = w.Kind, First = w.First, Last = w.Last,
                Travel = w.Travel, Pursuer = w.Pursuer
            });
            bridgeUntil = new int[course.Floors.Length];
            collapseEntry = new int[course.Floors.Length];
            route = new Stair[course.Floors.Length];
            wolfBefore = new Position[Wolves.Length];
            wolfMoved = new Position[Wolves.Length];
        }

        private static void Leap(Runner actor)
        {
            actor.Velocity = -JumpSpeed;
            actor.Grounded = false;
            actor.Passing = false;
        }

        private static bool Has(ushort flags, int floor) => (flags & (1 << floor)) != 0;
        private static bool Crossed(double from, double to, double x)
            => from != to && Math.Min(from, to) <= x && Math.Max(from, to) >= x;
        internal void Step()
        {
            if (Result != Outcome.Playing) return;
            Tick++;
            Position playerBefore = new(Player);
            ObservePlayer();
            for (int i = 0; i < Wolves.Length; i++) wolfBefore[i] = new Position(Wolves[i]);
            UpdateBridges();
            for (int i = 0; i < Wolves.Length; i++)
            {
                Move(Wolves[i]);
                wolfMoved[i] = new Position(Wolves[i]);
            }
            SeparateWolves();
            MovePlayer(playerBefore.X);
            if (Result != Outcome.Playing) return;
            CollapseContacts();
            Collect();
            for (int i = 0; i < Wolves.Length; i++)
            {
                Position end = new(Wolves[i]), moved = wolfMoved[i];
                if (WolfContact(playerBefore, Player, wolfBefore[i], moved) ||
                    ((end.X != moved.X || end.Y != moved.Y) && WolfContact(playerBefore, Player, moved, end)))
                { Result = Outcome.Wolf; return; }
            }
            if (Player.OnFloor(course.Floors.Length - 1) && course.Exit.Contains(Player.X) &&
                Player.Y >= course.Exit.Top && Player.Y <= course.Exit.Bottom)
                Result = Outcome.Cleared;
        }

        private void BeginStair(Runner actor, Stair path, bool player)
        {
            actor.Stair = path.Id;
            actor.Progress = actor.Velocity = 0;
            actor.X = path.Points[0].x; actor.Y = path.Points[0].y;
            actor.Direction = path.Direction;
            actor.Grounded = true;
            if (player) route[path.From] = path;
            else actor.OverWolf = actor.Passing = false;
        }

        private void MoveStair(Runner actor)
        {
            Stair path = course.Stairs[actor.Stair];
            actor.Progress += StairSpeed * StepSeconds;
            if (actor.Progress >= path.Length)
            {
                actor.X = path.Points[^1].x; actor.Y = path.Points[^1].y;
                actor.Floor = path.To; actor.Direction = path.ExitDirection;
                actor.Stair = -1; actor.Progress = 0;
                if (actor.Floor == actor.Last && actor.Travel == 1) actor.Travel = -1;
                if (actor.Floor == actor.First && actor.Travel == -1) actor.Travel = 1;
                return;
            }
            double distance = actor.Progress;
            for (int i = 0; i < path.Segments.Length; i++)
            {
                double length = path.Segments[i];
                if (distance > length) { distance -= length; continue; }
                Vector2 a = path.Points[i], b = path.Points[i + 1];
                double t = distance / length;
                actor.X = a.x + (b.x - a.x) * t;
                actor.Y = a.y + (b.y - a.y) * t;
                actor.Direction = Math.Sign(b.x - a.x);
                return;
            }
        }

        private void UpdateBridges()
        {
            foreach (Floor f in course.Floors)
            {
                if (!f.Bridge.Exists) continue;
                bool wolfOn = false;
                foreach (Runner wolf in Wolves)
                    if (wolf.OnFloor(f.Index) && wolf.Grounded && wolf.X >= f.Bridge.Left - 58 && wolf.X <= f.Bridge.Right + 58)
                    { wolfOn = true; break; }
                if (wolfOn) bridgeUntil[f.Index] = Tick + BridgeHoldTicks;
                bool playerOn = Has(Bridges, f.Index) && Player.OnFloor(f.Index) && Player.Grounded && f.Bridge.Contains(Player.X);
                ushort bit = (ushort)(1 << f.Index);
                if (wolfOn || bridgeUntil[f.Index] > Tick || playerOn) Bridges |= bit;
                else Bridges &= (ushort)~bit;
            }
        }

        private bool GroundExists(Floor f, double x)
            => !(f.Bridge.Interior(x) && !Has(Bridges, f.Index)) && !(f.Collapse.Interior(x) && Has(Broken, f.Index));
        private static bool Surface(Solid s, double x, double half)
            => s.Kind != SolidKind.Hanger && s.Area.Overlaps(x, half);
        private bool Supported(Floor f, Runner a, double half)
        {
            if (Math.Abs(a.Y - f.Y) < .1 && GroundExists(f, a.X)) return true;
            foreach (Solid s in f.Solids)
                if (Math.Abs(a.Y - s.Area.Top) < .1 && Surface(s, a.X, half)) return true;
            return false;
        }

        private static bool SideOverlap(Solid solid, Runner a, double height)
            => a.Y > solid.Area.Top + .1 && a.Y - height < solid.Area.Bottom - .1;
        private void Vertical(Floor f, Runner a, double height, double half)
        {
            if (a.Grounded && !Supported(f, a, half)) { a.Grounded = false; a.Velocity = 0; }
            if (a.Grounded) return;
            double oldY = a.Y;
            a.Velocity += Gravity * StepSeconds;
            a.Y += a.Velocity * StepSeconds;
            if (a.Velocity < 0)
            {
                if (a.Y < f.Ceiling + height) { a.Y = f.Ceiling + height; a.Velocity = 0; }
                foreach (Solid s in f.Solids)
                {
                    if (!s.Area.Overlaps(a.X, half)) continue;
                    double bottom = s.Area.Bottom;
                    if (oldY - height < bottom || a.Y - height >= bottom) continue;
                    a.Y = bottom + height;
                    a.Velocity = 0;
                    if (s.Kind == SolidKind.Hanger) a.Direction *= -1;
                    break;
                }
                return;
            }
            double land = GroundExists(f, a.X) && oldY <= f.Y && a.Y >= f.Y ? f.Y : double.PositiveInfinity;
            foreach (Solid s in f.Solids)
            {
                if (!Surface(s, a.X, half) || oldY > s.Area.Top || a.Y < s.Area.Top || s.Area.Top >= land) continue;
                land = s.Area.Top;
            }
            if (!double.IsPositiveInfinity(land))
            {
                a.Y = land; a.Velocity = 0; a.Grounded = true; a.OverWolf = false;
                return;
            }
            if (a.Y <= f.Y + 3) return;
            if (Has(Broken, f.Index) && f.Collapse.Interior(a.X))
            {
                a.Drop = true;
            }
            else
            {
                Area gap = f.Bridge.Exists ? f.Bridge : f.Collapse;
                a.X = a.Direction > 0 ? gap.Left - 1 : gap.Right + 1;
                a.Y = f.Y; a.Velocity = 0; a.Grounded = true; a.Direction *= -1;
            }
        }

        private void MoveDrop(Runner a)
        {
            a.Passing = false;
            Floor next = course.Floors[a.Floor + 1];
            a.Velocity += Gravity * StepSeconds;
            a.Y += a.Velocity * StepSeconds;
            if (a.Y < next.Y) return;
            a.Y = next.Y; a.Floor = next.Index; a.Grounded = true; a.Drop = false; a.Velocity = 0;
            if (a.Kind == WolfKind.Green) { a.First = a.Last = next.Index; a.Travel = 0; }
            else if (next.Index > a.Last)
            {
                if (next.Return != null) { a.Last = next.Index; a.Travel = -1; }
                else { a.First = a.Last = next.Index; a.Travel = 0; a.Pursuer = false; }
            }
            else if (a.Floor == a.Last) a.Travel = -1;
        }

        private Stair ChooseStair(Runner a, Floor f, double next)
        {
            if (a.Kind == WolfKind.Green || a.First == a.Last) return null;
            if (a.Pursuer)
            {
                int playerFloor = Player.Stair >= 0 ? course.Stairs[Player.Stair].To : Player.Drop ? Player.Floor + 1 : Player.Floor;
                if (f.Index < a.Last && playerFloor > f.Index)
                {
                    foreach (Stair path in f.Down)
                    {
                        double distance = (path.Points[0].x - a.X) * a.Direction;
                        if (route[f.Index] != null && path.Kind == route[f.Index].Kind && path.Direction == a.Direction &&
                            distance >= 0 && distance < 850)
                            return CrossesStair(path, a, next) ? path : null;
                    }
                    return CrossedStair(f.Down, a, next);
                }
                return f.Index > a.First && playerFloor < f.Index && CrossesStair(f.Return, a, next) ? f.Return : null;
            }
            if (a.Travel < 0) return f.Index > a.First && CrossesStair(f.Return, a, next) ? f.Return : null;
            return f.Index < a.Last ? CrossedStair(f.Down, a, next) : null;
        }

        private static bool CrossesStair(Stair path, Runner actor, double next)
            => path != null && actor.Direction == path.Direction && Crossed(actor.X, next, path.Points[0].x);
        private static Stair CrossedStair(Stair[] paths, Runner actor, double next)
        {
            foreach (Stair path in paths)
                if (CrossesStair(path, actor, next)) return path;
            return null;
        }

        private static bool UnderUpper(Floor f, Runner w)
            => f.Upper.Exists && w.X >= f.Upper.Left - WolfHalf && w.X <= f.Upper.Right + WolfHalf;
        private void WolfJump(Runner w, Floor f)
        {
            if (w.Kind != WolfKind.Blue || !w.Grounded || Math.Abs(w.Y - f.Y) > .1 || UnderUpper(f, w)) return;
            double obstacle = f.Crate.Exists ? (f.Crate.Center - w.X) * w.Direction : 0;
            Area hazard = f.Spikes.Exists ? f.Spikes : f.Bridge.Exists && !Has(Bridges, f.Index) ? f.Bridge
                : Has(Broken, f.Index) ? f.Collapse : default;
            double distance = ((w.Direction > 0 ? hazard.Left : hazard.Right) - w.X) * w.Direction;
            Runner ahead = null;
            double closest = double.PositiveInfinity;
            if (!w.Passing)
                foreach (Runner other in Wolves)
                {
                    if (other == w || !other.OnFloor(w.Floor) || Math.Abs(other.Y - w.Y) >= 22 ||
                        (other.Direction == w.Direction && w.Speed <= other.Speed + 3)) continue;
                    double gap = (other.X - w.X) * w.Direction;
                    if (gap <= WolfHalf * 2 + 5 || gap >= (w.Direction == other.Direction ? 90 : 125) || gap >= closest) continue;
                    ahead = other; closest = gap;
                }
            if (ahead != null)
            {
                w.OverWolf = true;
                if (ahead.Direction == w.Direction)
                    w.Speed = Math.Max(w.BaseSpeed, Math.Min(ahead.Speed + 165, w.BaseSpeed + 180));
                else w.Speed = w.BaseSpeed;
            }
            if (ahead != null || (obstacle > 43 && obstacle < 82) || (hazard.Exists && distance > 12 && distance < 48))
                Leap(w);
        }

        private void UpdateWolfSpeed(Runner w, Floor f)
        {
            double gap = (Player.X - w.X) * w.Direction;
            bool sameLane = Player.OnFloor(w.Floor) && Player.Direction == w.Direction && w.Grounded;
            if (!w.OverWolf)
            {
                bool pursuit = w.Pursuer && f.Index > 0 && Player.OnFloor(w.Floor) && Player.Direction == w.Direction && gap > 0 && gap < 650;
                bool following = w.Pursuer && f.Index > 1 && Player.Floor == f.Index + 1 && f.Index < w.Last;
                w.Speed = w.BaseSpeed + (pursuit ? 28 : following ? 20 : 0);
                if (Tick < w.YieldUntil) w.Speed = Math.Min(w.Speed, w.YieldSpeed);
            }
            if (!sameLane || Player.Grounded || gap < -WolfSpacing - PlayerHalf)
            { w.Passing = false; return; }
            double clearance = w.Y - WolfHeight - ContactMargin - Player.Y;
            if (gap > 0 && gap < 105 && clearance > 3)
            {
                double airTime = (-Player.Velocity + Math.Sqrt(Player.Velocity * Player.Velocity + 2 * Gravity * clearance)) / Gravity;
                if (airTime * 185 >= gap + PlayerHalf + WolfHalf + ContactMargin + 7) w.Passing = true;
            }
            if (w.Passing) w.Speed = Math.Max(w.Speed, playerSpeed + 185);
        }

        private bool Blocks(Floor f, Runner w, Area gap)
            => gap.Exists && w.Grounded && Math.Abs(w.Y - f.Y) < .1;
        internal void StartCourse()
        {
            Actor.Resume();
            Actor.Place(Layout.World(Player.X, Player.Y));
        }

        private void ObservePlayer()
        {
            if (Player.Stair >= 0) return;
            var local = Layout.transform.InverseTransformPoint(Actor.Feet);
            Player.X = local.x;
            Player.Y = -local.y;
            Player.Direction = Actor.Direction;
            Player.Grounded = Actor.Grounded;
            Player.Velocity = -Actor.Body.linearVelocityY / Layout.HorizontalUnit;
        }

        private bool touchingCeiling;
        private void MovePlayer(double from)
        {
            if (Player.Stair >= 0)
            {
                MoveStair(Player);
                var target = Layout.World(Player.X, Player.Y);
                if (Player.Stair >= 0) Actor.Guide(target);
                else
                {
                    Actor.Resume();
                    Actor.Place(target, Player.Direction > 0);
                }
                return;
            }
            Floor f = course.Floors[Player.Floor];
            Actor.Support(out bool ceiling, out _);
            if (ceiling && !touchingCeiling)
                foreach (var obstacle in f.Solids)
                    if (obstacle.Kind == SolidKind.Hanger && obstacle.Area.Overlaps(Player.X, PlayerHalf) &&
                        Math.Abs(Player.Y - PlayerHeight - obstacle.Area.Bottom) < 12)
                    {
                        Actor.Travel(-Player.Direction);
                        break;
                    }
            touchingCeiling = ceiling;
            if (Player.Grounded && Math.Abs(Player.Y - f.Y) < 3)
            {
                double current = Player.X;
                Player.X = from;
                Stair path = CrossedStair(f.Down, Player, current);
                Player.X = current;
                if (path != null)
                {
                    BeginStair(Player, path, true);
                    Actor.SetClipping(false);
                    Actor.Guide(Layout.World(Player.X, Player.Y));
                    return;
                }
            }
            if (Player.Y > f.Y + 9) Result = Has(Broken, f.Index) && f.Collapse.Contains(Player.X)
                ? Outcome.Fall : Outcome.Spikes;
            if (f.Spikes.Overlaps(Player.X, PlayerHalf) && Player.Y > f.Y - 21)
                Result = Outcome.Spikes;
        }

        private void Move(Runner a)
        {
            if (a.Stair >= 0) { MoveStair(a); return; }
            if (a.Drop) { MoveDrop(a); return; }
            Floor f = course.Floors[a.Floor];
            double half = WolfHalf, height = WolfHeight;
            UpdateWolfSpeed(a, f); WolfJump(a, f);
            int direction = a.Direction;
            double next = a.X + direction * a.Speed * StepSeconds;
            double hit = double.PositiveInfinity;
            void Check(Area block)
            {
                double edge = direction > 0 ? block.Left - half : block.Right + half;
                if (Crossed(a.X, next, edge) && Math.Abs(edge - a.X) < Math.Abs(hit - a.X)) hit = edge;
            }
            foreach (Solid solid in f.Solids)
                if (SideOverlap(solid, a, height)) Check(solid.Area);
            if (Blocks(f, a, f.Spikes)) Check(f.Spikes);
            if (Blocks(f, a, f.Bridge) && !Has(Bridges, f.Index)) Check(f.Bridge);
            if (Blocks(f, a, f.Collapse) && Has(Broken, f.Index) && (a.Kind == WolfKind.Green || f.Index == a.Last)) Check(f.Collapse);
            if (!double.IsPositiveInfinity(hit)) { next = hit; a.Direction = -direction; a.Passing = false; }
            Stair path = a.Direction == direction && a.Grounded && Math.Abs(a.Y - f.Y) < .1
                ? ChooseStair(a, f, next) : null;
            if (path != null)
            {
                foreach (Runner w in Wolves)
                    if (w != a && w.Stair == path.Id && w.Progress < WolfHalf * 2 + 12)
                    { a.Direction = -direction; return; }
                BeginStair(a, path, false);
                return;
            }
            if (next < f.Left + half || next > f.Right - half)
            { next = Math.Clamp(next, f.Left + half, f.Right - half); a.Direction = -direction; a.Passing = false; }
            a.X = next;
            Vertical(f, a, height, half);
        }

        private (double Left, double Right) WolfLimits(Floor f, Runner w)
        {
            double left = f.Left + WolfHalf, right = f.Right - WolfHalf;
            void Limit(Area area)
            {
                if (w.X <= area.Center) right = Math.Min(right, area.Left - WolfHalf);
                else left = Math.Max(left, area.Right + WolfHalf);
            }
            foreach (Solid s in f.Solids)
                if (SideOverlap(s, w, WolfHeight)) Limit(s.Area);
            if (Blocks(f, w, f.Spikes)) Limit(f.Spikes);
            if (Blocks(f, w, f.Bridge) && !Has(Bridges, f.Index)) Limit(f.Bridge);
            if (Blocks(f, w, f.Collapse) && Has(Broken, f.Index) && (w.Kind == WolfKind.Green || f.Index == w.Last)) Limit(f.Collapse);
            return left <= right ? (left, right) : (w.X, w.X);
        }

        private static bool EscapeLeap(Runner w, Floor f)
        {
            if (w.Kind != WolfKind.Blue || !w.Grounded || Math.Abs(w.Y - f.Y) > .1 || UnderUpper(f, w)) return false;
            Leap(w);
            w.OverWolf = true; w.Speed = w.BaseSpeed + 115;
            return true;
        }

        private void YieldBehind(Runner trailing, Runner leading)
        {
            trailing.Direction = leading.Direction; trailing.YieldUntil = Tick + (int)Math.Round(.4 / StepSeconds);
            trailing.YieldSpeed = Math.Max(playerSpeed + 2, Math.Min(trailing.BaseSpeed, leading.BaseSpeed - 24));
        }

        private void SeparateWolves()
        {
            for (int pass = 0; pass < 3; pass++)
            {
                bool overlap = false;
                for (int i = 0; i < Wolves.Length; i++)
                    for (int j = i + 1; j < Wolves.Length; j++)
                    {
                        Runner a = Wolves[i], b = Wolves[j];
                        if (Math.Abs(a.X - b.X) >= WolfHalf * 2 || Math.Abs(a.Y - b.Y) >= WolfHeight ||
                            a.Drop || b.Drop || (a.Stair >= 0 && b.Stair >= 0)) continue;
                        if (a.Stair >= 0 || b.Stair >= 0)
                        {
                            Runner stair = a.Stair >= 0 ? a : b, walker = stair == a ? b : a;
                            Stair path = course.Stairs[stair.Stair];
                            if (walker.Floor != path.From && walker.Floor != path.To) continue;
                            Floor floor = course.Floors[walker.Floor];
                            int side = walker.X >= stair.X ? 1 : -1;
                            var bounds = WolfLimits(floor, walker);
                            walker.X = Math.Clamp(stair.X + side * WolfSpacing, bounds.Left, bounds.Right);
                            walker.Direction = side;
                            if (Math.Abs(walker.X - stair.X) < WolfHalf * 2 && walker.Grounded) EscapeLeap(walker, floor);
                            overlap = true;
                            continue;
                        }
                        if (a.Floor != b.Floor) continue;
                        overlap = true;
                        Floor f = course.Floors[a.Floor];
                        Runner left = a.X <= b.X ? a : b, right = left == a ? b : a;
                        double leftLimit = WolfLimits(f, left).Left, rightLimit = WolfLimits(f, right).Right;
                        double gap = WolfSpacing - (right.X - left.X);
                        double leftRoom = Math.Max(0, left.X - leftLimit), rightRoom = Math.Max(0, rightLimit - right.X);
                        double shiftLeft = Math.Min(gap / 2, leftRoom), shiftRight = Math.Min(gap - shiftLeft, rightRoom);
                        shiftLeft = Math.Min(gap - shiftRight, leftRoom);
                        left.X -= shiftLeft; right.X += shiftRight;
                        left.Direction = -1; right.Direction = 1;
                        left.OverWolf = right.OverWolf = left.Passing = right.Passing = false;
                        if (left.X - leftLimit < 2 && rightLimit - right.X > WolfSpacing)
                        { if (EscapeLeap(left, f)) left.Direction = 1; else YieldBehind(left, right); }
                        else if (rightLimit - right.X < 2 && left.X - leftLimit > WolfSpacing)
                        { if (EscapeLeap(right, f)) right.Direction = -1; else YieldBehind(right, left); }
                        else if (right.X - left.X < WolfHalf * 2 && !EscapeLeap(left, f)) EscapeLeap(right, f);
                    }
                if (!overlap) break;
            }
        }

        private void CollapseContacts()
        {
            foreach (Floor f in course.Floors)
            {
                if (!f.Collapse.Exists || Has(Broken, f.Index)) continue;
                ushort bit = (ushort)(1 << f.Index);
                bool onFloor = Player.OnFloor(f.Index), overlaps = onFloor && f.Collapse.Overlaps(Player.X, PlayerHalf);
                if (!Has(Armed, f.Index))
                {
                    if (onFloor && Player.Grounded && Math.Abs(Player.Y - f.Y) < 3 &&
                        f.Collapse.Contains(Player.X) && collapseEntry[f.Index] == 0)
                        collapseEntry[f.Index] = Player.Direction;
                    int direction = collapseEntry[f.Index];
                    if (direction != 0 && !overlaps)
                    {
                        if (onFloor && (direction > 0 ? Player.X - PlayerHalf >= f.Collapse.Right : Player.X + PlayerHalf <= f.Collapse.Left))
                            Armed |= bit;
                        collapseEntry[f.Index] = 0;
                    }
                }
                if (!Has(Armed, f.Index) || overlaps) continue;
                foreach (Runner wolf in Wolves)
                {
                    if (!wolf.OnFloor(f.Index) || !wolf.Grounded || Math.Abs(wolf.Y - f.Y) >= .1 || !f.Collapse.Contains(wolf.X)) continue;
                    Broken |= bit;
                    wolf.Drop = true; wolf.Grounded = false; wolf.Velocity = 0;
                    wolf.Passing = wolf.OverWolf = false;
                }
            }
        }

        private void Collect()
        {
            if (Player.Stair >= 0) return;
            for (int i = 0; i < course.Refills.Length; i++)
            {
                Refill pickup = course.Refills[i];
                if (pickup.Floor != Player.Floor) continue;
                JumpPermissionPickup.CollectOnce(Actor.Permissions, ref UsedRefills, i,
                    JumpPermissionPickup.Touching(Actor.Shape, Layout.Refills[i].trigger), pickup.Color);
            }
        }

        private static bool ContactInterval(double start, double end, double min, double max, out double enter, out double exit)
        {
            if (start == end) { enter = 0; exit = 1; return start >= min && start <= max; }
            double a = (min - start) / (end - start), b = (max - start) / (end - start);
            enter = Math.Max(0, Math.Min(a, b)); exit = Math.Min(1, Math.Max(a, b));
            return enter <= exit;
        }

        private static bool WolfContact(Position before, Runner player, Position wolfStart, Position wolfEnd)
        {
            const double reach = PlayerHalf + WolfHalf + ContactMargin;
            return ContactInterval(wolfStart.X - before.X, wolfEnd.X - player.X, -reach, reach, out double xEnter, out double xExit) &&
                ContactInterval(wolfStart.Y - before.Y, wolfEnd.Y - player.Y, -PlayerHeight - ContactMargin,
                    WolfHeight + ContactMargin, out double yEnter, out double yExit) &&
                Math.Max(xEnter, yEnter) <= Math.Min(xExit, yExit);
        }
    }
}