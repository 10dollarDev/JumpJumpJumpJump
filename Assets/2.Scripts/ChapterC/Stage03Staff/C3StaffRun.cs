using System;
using UnityEngine;
using static JumpJumpJumpJump.ChapterC.C3StaffLayout;

namespace JumpJumpJumpJump.ChapterC
{
    // 늑대 유적의 규칙을 호스트에서 진행합니다. 병아리의 움직임은 공용 물리가 맡고, 계단에서만 길을 따라 옮깁니다.
    internal sealed partial class C3StaffRun
    {
        internal enum Outcome : byte { Playing, Wolf, Spikes, Fall, Cleared }

        private const double Step = .02, StairSpeed = 520, PlayerHalf = 12, PlayerHeight = 31;
        // 충돌 원의 반지름과 한 틱에 움직이는 거리입니다.
        private const double Body = .3575 / Unit, Stride = 4 * Step / Unit;
        private const int PadRest = 200, KnockTicks = 250, BridgeHold = 50;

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
                    Length += Segments[i];
                }
            }
        }

        internal readonly struct Pad
        {
            internal readonly int Floor;
            internal readonly Element Element;
            internal readonly Area Area;
            internal Pad(int floor, Element element, Area area) { Floor = floor; Element = element; Area = area; }
        }

        internal readonly struct Wall
        {
            internal readonly int Floor;
            internal readonly WallKind Kind;
            internal readonly Element Element;
            internal readonly Area Area;
            internal Wall(int floor, WallKind kind, Element element, Area area)
            { Floor = floor; Kind = kind; Element = element; Area = area; }
        }

        internal sealed class Course
        {
            internal Floor[] Floors;
            internal Stair[] Stairs;
            internal Vector2 Start;
            internal Area Exit, Staff;
            internal WolfStart[] Wolves;
            internal Pad[] Pads;
            internal Wall[] Walls;
        }

        private readonly Course course;
        private readonly C3StaffLayout layout;
        private readonly CoursePhysics actor;
        private readonly double playerSpeed;
        private readonly int[] bridgeUntil, collapseEntry, padReadyAt;
        private readonly Stair[] route;
        private bool touchingCeiling;

        internal readonly Runner Player;
        internal readonly Runner[] Wolves;
        internal int Tick { get; private set; }
        internal Outcome Result { get; private set; }
        internal ushort Bridges { get; private set; }
        internal ushort Armed { get; private set; }
        internal ushort Broken { get; private set; }
        internal ushort Pressed { get; private set; }
        internal byte Opened { get; private set; }
        internal bool HasStaff { get; private set; }
        internal int KnockCount { get; private set; }
        // 마지막에 밟은 발판의 속성입니다. 한 번 쓰면 사라집니다.
        internal Element Held { get; private set; }

        internal bool CanJump => Result == Outcome.Playing && Player.Stair < 0;

        internal C3StaffRun(Course course, C3StaffLayout layout, CoursePhysics actor)
        {
            this.course = course;
            this.layout = layout;
            this.actor = actor;
            playerSpeed = Math.Round(actor.Move.MoveSpeed / Unit, 3);
            Player = new Runner { X = course.Start.x, Y = course.Start.y, Direction = 1, Speed = playerSpeed };
            Wolves = Array.ConvertAll(course.Wolves, w => new Runner
            {
                X = w.Position.x, Y = w.Position.y, Floor = w.Floor, Direction = w.Direction, Speed = w.Speed, BaseSpeed = w.Speed,
                Element = w.Element, First = w.First, Last = w.Last, Travel = w.Travel, Pursuer = w.Pursuer, Asleep = true, Wake = w.Wake
            });
            bridgeUntil = new int[course.Floors.Length];
            collapseEntry = new int[course.Floors.Length];
            padReadyAt = new int[course.Pads.Length];
            route = new Stair[course.Floors.Length];
            wolfBefore = new Position[Wolves.Length];
            wolfMoved = new Position[Wolves.Length];
            ApplyWalls();
        }

        internal Vector2 StartFeet => layout.World(course.Start.x, course.Start.y);
        internal bool PadReady(int pad) => Tick >= padReadyAt[pad];
        private static bool Has(ushort flags, int floor) => (flags & (1 << floor)) != 0;
        private static Element Opposite(Element element) => element == Element.Fire ? Element.Ice : element == Element.Ice ? Element.Fire : Element.None;

        internal void Advance()
        {
            if (Result != Outcome.Playing) return;
            Tick++;
            Position before = new(Player);
            ObservePlayer();
            for (int i = 0; i < Wolves.Length; i++) wolfBefore[i] = new Position(Wolves[i]);
            UpdateBridges();
            for (int i = 0; i < Wolves.Length; i++)
            {
                if (!Resting(Wolves[i])) Move(Wolves[i]);
                wolfMoved[i] = new Position(Wolves[i]);
            }
            SeparateWolves();
            MovePlayer(before.X);
            if (Result != Outcome.Playing) return;
            CollapseContacts();
            PressPads();
            MeltSeals();
            if (TouchWolves(before)) return;
            WakeWolves();
            ApplyWalls();
            ReachExit();
        }

        private void ObservePlayer()
        {
            if (Player.Stair >= 0) return;
            Vector3 local = (Vector3)actor.Feet - layout.transform.position;
            Player.X = local.x / Unit;
            Player.Y = -local.y / Unit;
            Player.Direction = actor.Direction;
            Player.Grounded = actor.Grounded;
            Player.Velocity = -actor.Body.linearVelocityY / Unit;
        }

        private void MovePlayer(double from)
        {
            if (Player.Stair >= 0)
            {
                MoveStair(Player);
                Vector2 target = layout.World(Player.X, Player.Y);
                if (Player.Stair >= 0) actor.Guide(target);
                else
                {
                    actor.Resume();
                    actor.Place(target, Player.Direction > 0);
                }
                return;
            }
            Floor f = course.Floors[Player.Floor];
            // 천장에 매달린 벽은 아래에서 머리로 받아도 방향을 돌립니다.
            actor.Support(out bool ceiling, out _);
            if (ceiling && !touchingCeiling)
                foreach (Solid s in f.Solids)
                    if (s.Kind == SolidKind.Hanger && s.Area.Overlaps(Player.X, PlayerHalf) &&
                        Math.Abs(Player.Y - PlayerHeight - s.Area.Bottom) < 12)
                    {
                        actor.Travel(-Player.Direction);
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
                    actor.SetClipping(false);
                    actor.Guide(layout.World(Player.X, Player.Y));
                    return;
                }
            }
            // 빠르게 착지하면 한 틱 동안 바닥에 조금 파묻히므로, 바닥이 없는 자리에서만 떨어진 것으로 봅니다.
            if (Player.Y > f.Y + 9 && !GroundExists(f, Player.X) || Player.Y > f.Y + 90)
                Result = Has(Broken, f.Index) && f.Collapse.Contains(Player.X) ? Outcome.Fall : Outcome.Spikes;
            if (f.Spikes.Overlaps(Player.X, PlayerHalf) && Player.Y > f.Y - 21) Result = Outcome.Spikes;
        }

        // 발판을 밟으면 속성을 두르고, 그 발판이 맡은 두 색의 점프권을 채웁니다.
        private void PressPads()
        {
            if (Player.Stair >= 0 || !Player.Grounded) return;
            for (int i = 0; i < course.Pads.Length; i++)
            {
                Pad pad = course.Pads[i];
                if (pad.Floor != Player.Floor || Math.Abs(Player.Y - pad.Area.Bottom) > 5 || !pad.Area.Overlaps(Player.X, PlayerHalf)) continue;
                Held = pad.Element;
                Pressed |= (ushort)(1 << i);
                if (!PadReady(i)) continue;
                int first = pad.Element == Element.Fire ? (int)JumpPlayerColor.Red : (int)JumpPlayerColor.Blue;
                bool filled = actor.Permissions.RecoverMissing(first);
                filled |= actor.Permissions.RecoverMissing(first + 2);
                if (filled) padReadyAt[i] = Tick + PadRest;
            }
        }

        // 반대 속성을 두르고 봉인에 닿으면 봉인이 사라지고 가던 방향 그대로 지나갑니다.
        private void MeltSeals()
        {
            if (Player.Stair >= 0 || Held == Element.None) return;
            for (int i = 0; i < course.Walls.Length; i++)
            {
                Wall wall = course.Walls[i];
                if (wall.Kind != WallKind.Element || wall.Floor != Player.Floor || (Opened & (1 << i)) != 0 || Held != Opposite(wall.Element)) continue;
                double gap = Player.Direction > 0 ? wall.Area.Left - Player.X : Player.X - wall.Area.Right;
                if (gap < 0 || gap > Body + Stride * 1.5) continue;
                Held = Element.None;
                Opened |= (byte)(1 << i);
                return;
            }
        }

        private void ApplyWalls()
        {
            for (int i = 0; i < course.Walls.Length; i++)
            {
                Wall wall = course.Walls[i];
                if (wall.Kind == WallKind.FirstPad && Pressed != 0 ||
                    wall.Kind == WallKind.WolfPen && !Array.Exists(Wolves, w => w.Floor == wall.Floor && w.Asleep && w.X < wall.Area.Left))
                    Opened |= (byte)(1 << i);
                // 한쪽 벽은 오른쪽에서 되돌아올 때만 단단합니다.
                bool solid = wall.Kind == WallKind.OneWay
                    ? Player.Floor == wall.Floor && Player.Stair < 0 && Player.X >= wall.Area.Right + Body - .4
                    : (Opened & (1 << i)) == 0;
                BoxCollider2D shape = layout.walls[i].wall;
                if (shape.enabled != solid) shape.enabled = solid;
            }
            for (int i = 0; i < course.Floors.Length; i++)
            {
                FloorLink link = layout.floors[i];
                if (link.bridge) link.bridge.enabled = Has(Bridges, i);
                if (link.collapse) link.collapse.enabled = !Has(Broken, i);
            }
        }

        private void ReachExit()
        {
            if (!Player.OnFloor(course.Floors.Length - 1)) return;
            if (course.Staff.Overlaps(Player.X, Body)) HasStaff = true;
            if (HasStaff && course.Exit.Contains(Player.X) && Player.Y >= course.Exit.Top && Player.Y <= course.Exit.Bottom)
                Result = Outcome.Cleared;
        }

        private void BeginStair(Runner runner, Stair path, bool player)
        {
            runner.Stair = path.Id;
            runner.Progress = runner.Velocity = 0;
            runner.X = path.Points[0].x; runner.Y = path.Points[0].y;
            runner.Direction = path.Direction;
            runner.Grounded = true;
            if (player) route[path.From] = path;
            else runner.OverWolf = runner.Passing = false;
        }

        private void MoveStair(Runner runner)
        {
            Stair path = course.Stairs[runner.Stair];
            runner.Progress += StairSpeed * Step;
            if (runner.Progress >= path.Length)
            {
                runner.X = path.Points[^1].x; runner.Y = path.Points[^1].y;
                runner.Floor = path.To; runner.Direction = path.ExitDirection;
                runner.Stair = -1; runner.Progress = 0;
                if (runner.Floor == runner.Last && runner.Travel == 1) runner.Travel = -1;
                if (runner.Floor == runner.First && runner.Travel == -1) runner.Travel = 1;
                return;
            }
            double distance = runner.Progress;
            for (int i = 0; i < path.Segments.Length; i++)
            {
                double length = path.Segments[i];
                if (distance > length) { distance -= length; continue; }
                Vector2 a = path.Points[i], b = path.Points[i + 1];
                double t = distance / length;
                runner.X = a.x + (b.x - a.x) * t;
                runner.Y = a.y + (b.y - a.y) * t;
                runner.Direction = Math.Sign(b.x - a.x);
                return;
            }
        }

        private static bool CrossesStair(Stair path, Runner runner, double next)
            => path != null && runner.Direction == path.Direction && Crossed(runner.X, next, path.Points[0].x);

        private static Stair CrossedStair(Stair[] paths, Runner runner, double next)
        {
            foreach (Stair path in paths)
                if (CrossesStair(path, runner, next)) return path;
            return null;
        }

        // 다리는 깨어 있는 늑대가 양옆 발판을 밟는 동안과 그 뒤 1초 동안만 올라옵니다.
        private void UpdateBridges()
        {
            foreach (Floor f in course.Floors)
            {
                if (!f.Bridge.Exists) continue;
                bool wolfOn = Array.Exists(Wolves, w => !w.Out(Tick) && w.OnFloor(f.Index) && w.Grounded &&
                    w.X >= f.Bridge.Left - 58 && w.X <= f.Bridge.Right + 58);
                if (wolfOn) bridgeUntil[f.Index] = Tick + BridgeHold;
                bool playerOn = Has(Bridges, f.Index) && Player.OnFloor(f.Index) && Player.Grounded && f.Bridge.Contains(Player.X);
                ushort bit = (ushort)(1 << f.Index);
                if (wolfOn || bridgeUntil[f.Index] > Tick || playerOn) Bridges |= bit;
                else Bridges &= (ushort)~bit;
            }
        }

        // 병아리가 한 번 지나가면 금이 가고, 그 뒤에 늑대가 밟으면 늑대와 함께 무너집니다.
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
                    if (wolf.Out(Tick) || !wolf.OnFloor(f.Index) || !wolf.Grounded || Math.Abs(wolf.Y - f.Y) >= .1 || !f.Collapse.Contains(wolf.X)) continue;
                    Broken |= bit;
                    wolf.Fallen = true;
                    wolf.Grounded = false; wolf.Velocity = 0;
                    wolf.Passing = wolf.OverWolf = false;
                }
            }
        }
    }
}
