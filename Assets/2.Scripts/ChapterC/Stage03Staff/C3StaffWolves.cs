using System;
using UnityEngine;
using static JumpJumpJumpJump.ChapterC.C3StaffLayout;

namespace JumpJumpJumpJump.ChapterC
{
    // 늑대의 움직임과 병아리와의 접촉입니다. 늑대는 가시와 턱, 무너진 바닥을 뛰어넘어 계속 달리고 층의 끝 벽에서만 돌아섭니다.
    internal sealed partial class C3StaffRun
    {
        private const double Gravity = 1850, JumpSpeed = 670, WolfHalf = 18, WolfHeight = 35;
        private const double ContactMargin = 2.5, WolfSpacing = WolfHalf * 2 + 3;
        // 가시나 턱을 넘을 때와 다른 늑대를 넘을 때의 가로 속도입니다.
        private const double LeapSpeed = 380, HopSpeed = 300;

        internal readonly struct WolfStart
        {
            internal readonly Element Element;
            internal readonly Wake Wake;
            internal readonly int Floor, Direction, First, Last, Travel;
            internal readonly double Speed;
            internal readonly bool Pursuer;
            internal readonly Vector2 Position;
            internal readonly Area Lane;

            internal WolfStart(WolfLink link, Vector2 position, Area lane)
            {
                Element = link.element; Wake = link.wake; Floor = link.floor; Direction = link.direction; First = link.firstFloor;
                Last = link.lastFloor; Travel = link.travel; Speed = link.speed; Pursuer = link.pursuer; Position = position; Lane = lane;
            }
        }

        internal sealed class Runner
        {
            internal double X, Y, Velocity, Speed, BaseSpeed, Progress, YieldSpeed;
            internal int Floor, Direction, HomeDirection, Stair = -1, First, Last, Travel, YieldUntil, StunUntil;
            internal Element Element;
            internal Wake Wake;
            // 선반 위처럼 정해진 사이만 오가는 늑대의 양 끝입니다.
            internal Area Lane;
            internal bool Grounded = true, Pursuer, OverWolf, Passing, Leaping, Asleep, Fallen, Knocked;
            internal bool OnFloor(int floor) => Floor == floor && Stair < 0 && !Fallen;
            internal bool Stunned(int tick) => StunUntil > tick;
            // 아직 달리지 않거나, 기절했거나, 바닥과 함께 떨어진 늑대는 아무것도 건드리지 않습니다.
            internal bool Out(int tick) => Asleep || Fallen || Stunned(tick);
        }

        private readonly struct Position
        {
            internal readonly double X, Y;
            internal Position(Runner r) { X = r.X; Y = r.Y; }
        }

        private readonly Position[] wolfBefore, wolfMoved;

        private void WakeWolves()
        {
            foreach (Runner wolf in Wolves)
                if (wolf.Asleep && wolf.Wake switch
                    {
                        Wake.Start => true,
                        Wake.FirstPad => Pressed != 0,
                        _ => Player.Stair < 0 && Player.Floor >= wolf.Floor
                    })
                {
                    wolf.Asleep = false;
                    wolf.Direction = wolf.HomeDirection;
                }
        }

        // 지팡이를 줍는 순간, 한 번도 기절하지 않고 떨어지지도 않은 늑대가 마지막 층에 줄지어 몰려옵니다.
        private void GatherWolves()
        {
            int last = course.Floors.Length - 1, count = 0;
            int direction = Math.Sign(course.Staff.Center - course.Ambush.x);
            foreach (Runner wolf in Wolves)
            {
                if (wolf.Knocked || wolf.Fallen) continue;
                wolf.X = course.Ambush.x - direction * layout.ambushGap * count++;
                wolf.Y = course.Floors[last].Y;
                wolf.Floor = wolf.First = wolf.Last = last;
                wolf.Direction = direction;
                wolf.Speed = wolf.BaseSpeed = layout.ambushSpeed;
                wolf.Stair = -1;
                wolf.Travel = 0;
                wolf.Velocity = 0;
                wolf.Grounded = true;
                wolf.Lane = default;
                wolf.Asleep = wolf.Pursuer = wolf.Passing = wolf.OverWolf = wolf.Leaping = false;
            }
        }

        private bool Resting(Runner wolf)
        {
            if (wolf.Fallen)
            {
                if (wolf.Y > course.Floors[wolf.Floor].Y + 250) return true;
                wolf.Velocity += Gravity * Step;
                wolf.Y += wolf.Velocity * Step;
                return true;
            }
            if (!wolf.Out(Tick)) return false;
            if (!wolf.Asleep && wolf.Stair < 0 && !wolf.Grounded) Vertical(course.Floors[wolf.Floor], wolf, WolfHeight, WolfHalf);
            return true;
        }

        // 반대 속성을 두르고 부딪히면 늑대가 기절합니다. 같은 속성이거나 속성이 없으면 실패입니다.
        private bool TouchWolves(Position before)
        {
            for (int i = 0; i < Wolves.Length; i++)
            {
                Runner wolf = Wolves[i];
                Position end = new(wolf), moved = wolfMoved[i];
                if (wolf.Out(Tick) || !WolfContact(before, Player, wolfBefore[i], moved) &&
                    (end.X == moved.X && end.Y == moved.Y || !WolfContact(before, Player, moved, end))) continue;
                if (Held == Element.None || Held == wolf.Element)
                {
                    Result = Outcome.Wolf;
                    return true;
                }
                Held = Element.None;
                KnockCount++;
                wolf.Knocked = true;
                wolf.StunUntil = Tick + KnockTicks;
                wolf.Passing = false;
            }
            return false;
        }

        private static void Leap(Runner wolf)
        {
            wolf.Velocity = -JumpSpeed;
            wolf.Grounded = false;
            wolf.Passing = false;
        }

        private static bool Crossed(double from, double to, double x)
            => from != to && Math.Min(from, to) <= x && Math.Max(from, to) >= x;

        private bool GroundExists(Floor f, double x)
            => !(f.Bridge.Interior(x) && !Has(Bridges, f.Index)) && !(f.Collapse.Interior(x) && Has(Broken, f.Index));
        private static bool Surface(Solid s, double x, double half)
            => s.Kind == SolidKind.Crate && s.Area.Overlaps(x, half);
        private bool Supported(Floor f, Runner a, double half)
        {
            if (Math.Abs(a.Y - f.Y) < .1 && GroundExists(f, a.X)) return true;
            foreach (Solid s in f.Solids)
                if (Math.Abs(a.Y - s.Area.Top) < .1 && Surface(s, a.X, half)) return true;
            return false;
        }

        private static bool SideOverlap(Solid solid, Runner a, double height)
            => solid.Kind == SolidKind.Crate && a.Y > solid.Area.Top + .1 && a.Y - height < solid.Area.Bottom - .1;
        private void Vertical(Floor f, Runner a, double height, double half)
        {
            if (a.Grounded && !Supported(f, a, half)) { a.Grounded = false; a.Velocity = 0; }
            if (a.Grounded) return;
            double oldY = a.Y;
            a.Velocity += Gravity * Step;
            a.Y += a.Velocity * Step;
            if (a.Velocity < 0)
            {
                if (a.Y < f.Ceiling + height) { a.Y = f.Ceiling + height; a.Velocity = 0; }
                foreach (Solid s in f.Solids)
                {
                    if (!Surface(s, a.X, half)) continue;
                    double bottom = s.Area.Bottom;
                    if (oldY - height < bottom || a.Y - height >= bottom) continue;
                    a.Y = bottom + height;
                    a.Velocity = 0;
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
            if (Has(Broken, f.Index) && f.Collapse.Interior(a.X)) { a.Fallen = true; return; }
            // 다리가 없는 구덩이에 닿으면 가장자리로 돌아섭니다.
            Area gap = f.Bridge.Exists ? f.Bridge : f.Collapse;
            a.X = a.Direction > 0 ? gap.Left - 1 : gap.Right + 1;
            a.Y = f.Y; a.Velocity = 0; a.Grounded = true; a.Direction *= -1;
        }

        private Stair ChooseStair(Runner a, Floor f, double next)
        {
            if (a.First == a.Last) return null;
            if (a.Pursuer)
            {
                int playerFloor = Player.Stair >= 0 ? course.Stairs[Player.Stair].To : Player.Floor;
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

        private static bool UnderUpper(Floor f, Runner w)
            => f.Upper.Exists && w.X >= f.Upper.Left - WolfHalf && w.X <= f.Upper.Right + WolfHalf;
        // 늑대 앞에 있는 자리의 가까운 끝까지 남은 거리입니다. 이미 지나갔으면 음수입니다.
        private static double Ahead(Runner w, Area area) => ((w.Direction > 0 ? area.Left : area.Right) - w.X) * w.Direction;
        private static bool Near(Runner w, Area area, double most) => Ahead(w, area) > 8 && Ahead(w, area) < most;

        // 불과 얼음 늑대 모두 가시와 턱, 무너진 바닥, 앞의 늑대를 뛰어넘습니다.
        private void WolfJump(Runner w, Floor f)
        {
            if (!w.Grounded) return;
            if (w.Leaping)
            {
                w.Leaping = false;
                w.Speed = w.BaseSpeed;
            }
            bool obstacle = false, other = false;
            if (Math.Abs(w.Y - f.Y) < .1)
            {
                foreach (Area spikes in f.Spikes) obstacle |= Near(w, spikes, 46);
                obstacle |= Has(Broken, f.Index) && Near(w, f.Collapse, 40);
            }
            foreach (Solid s in f.Solids)
                obstacle |= s.Kind == SolidKind.Crate && w.Y > s.Area.Top + 1 && Near(w, s.Area, 52);
            for (int i = 0; i < Wolves.Length && !obstacle; i++)
            {
                Runner o = Wolves[i];
                if (o == w || o.Lane.Exists || !o.OnFloor(w.Floor) || !o.Grounded || Math.Abs(o.Y - w.Y) > 22) continue;
                double gap = (o.X - w.X) * w.Direction;
                if (gap <= WolfHalf * 2 + 5) continue;
                // 마주 오는 둘 가운데서는 앞 번호만 뛰어 서로 부딪히지 않습니다.
                other |= o.Out(Tick) ? gap < 62
                    : o.Direction == w.Direction ? gap < 60 && w.Speed > o.Speed + 3
                    : gap < 125 && Array.IndexOf(Wolves, w) < i;
            }
            if (!obstacle && !other) return;
            Leap(w);
            w.Leaping = true;
            w.Speed = Math.Max(w.BaseSpeed, obstacle ? LeapSpeed : HopSpeed);
        }

        private void UpdateWolfSpeed(Runner w, Floor f)
        {
            double gap = (Player.X - w.X) * w.Direction;
            bool sameLane = Player.OnFloor(w.Floor) && Player.Direction == w.Direction && w.Grounded;
            if (!w.OverWolf && !w.Leaping)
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
        private void Move(Runner a)
        {
            if (a.Stair >= 0) { MoveStair(a); return; }
            Floor f = course.Floors[a.Floor];
            if (a.Lane.Exists)
            {
                double step = a.X + a.Direction * a.Speed * Step;
                if (step < a.Lane.Left || step > a.Lane.Right) a.Direction *= -1;
                else a.X = step;
                return;
            }
            double half = WolfHalf, height = WolfHeight;
            UpdateWolfSpeed(a, f); WolfJump(a, f);
            int direction = a.Direction;
            double next = a.X + direction * a.Speed * Step;
            double hit = double.PositiveInfinity;
            void Check(Area block)
            {
                double edge = direction > 0 ? block.Left - half : block.Right + half;
                if (Crossed(a.X, next, edge) && Math.Abs(edge - a.X) < Math.Abs(hit - a.X)) hit = edge;
            }
            foreach (Solid solid in f.Solids)
                if (SideOverlap(solid, a, height)) Check(solid.Area);
            // 턱에 막히면 그 자리에서 뛰어넘을 때를 기다리고, 가시와 구덩이에서만 돌아섭니다.
            double wall = hit;
            foreach (Area spikes in f.Spikes)
                if (Blocks(f, a, spikes)) Check(spikes);
            if (Blocks(f, a, f.Bridge) && !Has(Bridges, f.Index)) Check(f.Bridge);
            if (Blocks(f, a, f.Collapse) && Has(Broken, f.Index) && f.Index == a.Last) Check(f.Collapse);
            if (!double.IsPositiveInfinity(hit))
            {
                next = hit;
                a.Passing = false;
                if (hit != wall) a.Direction = -direction;
            }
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
            foreach (Area spikes in f.Spikes)
                if (Blocks(f, w, spikes)) Limit(spikes);
            if (Blocks(f, w, f.Bridge) && !Has(Bridges, f.Index)) Limit(f.Bridge);
            if (Blocks(f, w, f.Collapse) && Has(Broken, f.Index) && f.Index == w.Last) Limit(f.Collapse);
            return left <= right ? (left, right) : (w.X, w.X);
        }

        private static bool EscapeLeap(Runner w, Floor f)
        {
            if (w.Element != Element.Ice || !w.Grounded || Math.Abs(w.Y - f.Y) > .1 || UnderUpper(f, w)) return false;
            Leap(w);
            w.OverWolf = true; w.Speed = w.BaseSpeed + 115;
            return true;
        }

        private void YieldBehind(Runner trailing, Runner leading)
        {
            trailing.Direction = leading.Direction; trailing.YieldUntil = Tick + (int)Math.Round(.4 / Step);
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
                        if (a.Out(Tick) || b.Out(Tick) || a.Lane.Exists || b.Lane.Exists || !a.Grounded || !b.Grounded) continue;
                        if (Math.Abs(a.X - b.X) >= WolfHalf * 2 || Math.Abs(a.Y - b.Y) >= WolfHeight ||
                            (a.Stair >= 0 && b.Stair >= 0)) continue;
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
