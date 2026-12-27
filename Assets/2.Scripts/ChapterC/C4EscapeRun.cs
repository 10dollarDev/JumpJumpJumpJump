using System;
using UnityEngine;
using static System.Math;
using static JumpJumpJumpJump.ChapterC.C4EscapeLayout;

namespace JumpJumpJumpJump.ChapterC
{
    // Host simulation at the draft's 60 Hz. X increases to the exit, Y increases towards the lava.
    internal sealed partial class C4EscapeRun
    {
        internal const double StepSeconds = 1d / 60;
        internal const int Spacing = 42;
        private const int Half = 13, Body = 30, CartHalf = 23, CartHeight = 58;
        internal enum Outcome : byte { Running, Lava, Collapse, PushedOut, Block, Crash, Cleared }
        internal readonly struct Shelf
        {
            internal readonly double Left, Right, Y, Depth;
            internal Shelf(double l, double r, double y, double depth) => (Left, Right, Y, Depth) = (l, r, y, depth);
            internal bool Under(double x) => x + Half > Left && x - Half < Right;
        }
        internal readonly struct Roof
        {
            internal readonly int Track;
            internal readonly double Left, Right, Clearance, Taper;
            internal Roof(int track, double l, double r, double h, double taper)
                => (Track, Left, Right, Clearance, Taper) = (track, l, r, h, taper);
        }
        internal readonly struct Block
        {
            internal readonly int Track;
            internal readonly double X, Radius;
            internal readonly bool Cart;
            internal Block(int track, double x, double size, bool cart) => (Track, X, Radius, Cart) = (track, x, size, cart);
        }
        internal readonly struct Refill
        {
            internal readonly int Track;
            internal readonly Vector2 Position;
            internal readonly JumpPlayerColor? Owner;

            internal Refill(int track, Vector2 pos, JumpPlayerColor? owner)
                => (Track, Position, Owner) = (track, pos, owner);

            internal int Recipient(int count) => Owner.HasValue
                ? (int)JumpPermissionManager.ResolveRecoveryColor(Owner.Value, count) : -1;
        }
        internal sealed class Rail
        {
            internal readonly string Id;
            internal readonly Vector2[] Points;
            internal readonly int Next;
            internal readonly bool Upper, Launch;
            internal double Left => Points[0].x;
            internal double Right => Points[^1].x;
            internal Rail(string name, Vector2[] points, int next, bool upper, bool launch)
            { Id = name; Points = points; Next = next; Upper = upper; Launch = launch; }

            internal double Height(double x)
            {
                if (x <= Left) return Points[0].y;
                for (int i = 1; i < Points.Length; i++)
                {
                    Vector2 a = Points[i - 1], b = Points[i];
                    if (x <= b.x) return Mix(a.y, b.y, (x - a.x) / (b.x - a.x));
                }
                return Points[^1].y;
            }

            internal double Slope(double x)
            {
                for (int i = 1; i < Points.Length; i++)
                {
                    Vector2 a = Points[i - 1], b = Points[i];
                    if (x < b.x) return ((double)b.y - a.y) / (b.x - a.x);
                }
                return 0;
            }
        }

        internal sealed class Course
        {
            internal Vector2 Start;
            internal double West, East, RoofY, Finish, LavaBase, Cruise, MinSpeed, MaxSpeed, Response, Grade;
            internal Shelf[] Shelves, Crates;
            internal Rail[] Rails;
            internal Roof[] Roofs;
            internal Block[] Blocks;
            internal Trap[] Traps;
            internal Refill[] Refills;

            internal double Route(double x, int track = -1)
            {
                if (track >= 0 && x >= Rails[track].Left && x <= Rails[track].Right) return Rails[track].Height(x);
                Rail before = null;
                foreach (Rail r in Rails)
                {
                    if (r.Upper) continue;
                    if (x < r.Left) return before == null ? r.Height(x) :
                        Mix(before.Height(before.Right), r.Height(r.Left), (x - before.Right) / (r.Left - before.Right));
                    if (x <= r.Right) return r.Height(x);
                    before = r;
                }
                return before.Height(x);
            }

            internal double Ceiling(double x)
            {
                double y = Route(x) - 390 + Sin(x / 170) * 9 + Sin(x / 61) * 5;
                foreach (Rail r in Rails)
                {
                    if (!r.Upper || x < r.Left - 150 || x > r.Right + 150) continue;
                    double blend = 1 - Max(0, Max(r.Left - x, x - r.Right)) / 150;
                    y = Min(y, Mix(y, r.Height(x) - 275, blend));
                }
                foreach (Roof roof in Roofs)
                {
                    double outside = Max(0, Max(roof.Left - x, x - roof.Right));
                    if (outside > roof.Taper) continue;
                    double t = roof.Taper == 0 ? 1 : 1 - outside / roof.Taper;
                    y = Max(y, Mix(y, Rails[roof.Track].Height(x) - roof.Clearance, t));
                }
                return y;
            }
        }

        internal readonly Course Map;
        internal readonly int[] Remaining = new int[4];
        private readonly int players;
        private readonly int[] capacity = new int[4];
        private readonly double walkSpeed;
        internal double X, Y, Speed, Vy, Lava, ShaftLava, CameraX, CollapseX;
        internal bool Grounded = true, Riding, Pursued, AirJump, Blocked;
        internal int RailIndex = -1, Direction = 1, Tick, Collected, Launches, HeadHits, SideHits, Jumps;
        internal int LastJump = -100, LastBump = -100;
        internal ChapterCJumpHold Hold;
        internal Outcome Result;
        internal double Time { get; private set; }
        internal Rail Ground => RailIndex < 0 ? null : Map.Rails[RailIndex];
        internal bool CanJump => Result == Outcome.Running && (!Riding || Pursued) && (Grounded || AirJump)
            && Tick - LastJump >= 7 && Remaining[0] + Remaining[1] + Remaining[2] + Remaining[3] > 0;
        private static double Mix(double a, double b, double t) => a + (b - a) * t;

        internal C4EscapeRun(Course map, int count, double walk)
        {
            Map = map;
            players = count;
            X = map.Start.x; Y = map.Start.y;
            Speed = walkSpeed = walk;
            ShaftLava = map.Shelves[0].Y + 135;
            Lava = map.LavaBase;
            CollapseX = -100;
            CameraX = map.Rails[0].Left;
            for (int i = 0; i < 4; i++) capacity[i] = JumpPermissionManager.GetStartingCapacity(count, i);
            Array.Copy(capacity, Remaining, 4);
            due = new double[map.Traps.Length];
            Array.Fill(due, double.PositiveInfinity);
        }

        internal void ReleaseJump(int slot) => Hold.Release(slot, ref Vy);
        internal void CancelJumpHold() => Hold.Reset();

        internal bool Jump(int slot)
        {
            if (!CanJump || (uint)slot >= 4 || Remaining[slot] <= 0) return false;
            Remaining[slot]--;
            LastJump = Tick;
            Jumps++;
            Vy = Riding ? -625 : -690;
            Hold.Begin(slot);
            Grounded = false;
            AirJump = true;
            RailIndex = -1;
            return true;
        }

        private void Collect(double half, double height)
        {
            for (int i = 0; i < Map.Refills.Length; i++)
            {
                Refill p = Map.Refills[i];
                if ((Collected & (1 << i)) != 0 || (p.Track >= 0) != Riding || Riding && Grounded && RailIndex != p.Track) continue;
                // Include the cart's front rim when jumping through a refill at the edge of a split.
                double radius = Riding ? 19 : 13;
                if (Abs(X - p.Position.x) > half + (Riding ? 19 : 14) ||
                    p.Position.y + radius < Y - height || p.Position.y - radius > Y) continue;
                int slot = p.Recipient(players);
                if (slot >= 0)
                {
                    if (Remaining[slot] >= capacity[slot]) continue;
                    Remaining[slot]++;
                }
                else
                {
                    if (Remaining[0] + Remaining[1] + Remaining[2] + Remaining[3] == JumpPermissionManager.TeamJumpCapacity) continue;
                    Array.Copy(capacity, Remaining, 4);
                }
                Collected |= 1 << i;
            }
        }

        private void Board()
        {
            Hold.Reset();
            Riding = true;
            Direction = 1;
            RailIndex = 0;
            X = CameraX = Ground.Left;
            Y = Ground.Height(X);
            Speed = Min(Map.MinSpeed, 315);
            Grounded = true; AirJump = false;
            Vy = 0;
            LastJump = -100;
        }

        private void Climb()
        {
            double x = X + Direction * walkSpeed * StepSeconds, previousY = Y;
            if (x <= Map.West + Half) { x = Map.West + Half; Direction = 1; }
            if (x >= Map.East - Half)
            {
                if (Grounded && Y == Map.Shelves[^1].Y) { Board(); return; }
                x = Map.East - Half; Direction = -1;
            }
            Hold.Step(ref Vy, StepSeconds);
            Vy += 1650 * StepSeconds;
            double travel = Vy * StepSeconds;
            void Test(Shelf[] surfaces)
            {
                if (x == X) return;
                int sign = x > X ? 1 : -1;
                foreach (Shelf s in surfaces)
                {
                    double edge = sign > 0 ? s.Left - Half : s.Right + Half;
                    if ((edge - X) * sign < -.05 || (edge - x) * sign > 0) continue;
                    // Check feet at side contact so a jump that clears the corner doesn't turn back.
                    double feet = previousY + travel * Clamp((edge - X) / (x - X), 0, 1);
                    if (feet <= s.Y || feet - Body >= s.Y + s.Depth) continue;
                    x = edge;
                    Direction = -sign;
                    break;
                }
            }
            Test(Map.Shelves); Test(Map.Crates);
            X = x;
            Y += travel;
            Grounded = false;
            bool rising = Vy < 0;
            double surface = rising ? Map.RoofY + Body : double.PositiveInfinity;
            void Check(Shelf[] solids)
            {
                foreach (Shelf s in solids)
                {
                    if (!s.Under(X)) continue;
                    double underside = s.Y + s.Depth;
                    if (rising && previousY - Body >= underside - .05 && Y - Body <= underside)
                        surface = Max(surface, underside + Body);
                    if (!rising && previousY <= s.Y + .05 && Y >= s.Y) surface = Min(surface, s.Y);
                }
            }
            Check(Map.Shelves); Check(Map.Crates);
            if (rising && Y < surface) { Hold.Reset(); Y = surface; Vy = 230; Bump(); }
            if (!rising && double.IsFinite(surface)) { Hold.Reset(); Y = surface; Vy = 0; Grounded = true; AirJump = false; }
            ShaftLava -= Clamp(48 + Max(0, ShaftLava - Y - 170) * .23, 48, 112) * StepSeconds;
            if (Y >= ShaftLava) Result = Outcome.Lava;
            else Collect(Half, Body);
        }

        private void Bump() { LastBump = Tick; HeadHits++; }

        private void Ride()
        {
            double oldX = X, oldY = Y, lag = Max(0, CameraX - X);
            double catchup = Min(220, Min(lag * 2.8, lag / StepSeconds));
            if (Grounded)
            {
                Rail r = Ground;
                // Ease toward the grade-dependent speed; a crest never resets the cart's momentum.
                double target = Clamp(Map.Cruise + r.Slope(X) * Map.Grade, Map.MinSpeed, Map.MaxSpeed);
                Speed = Clamp(Speed + (target - Speed) * (Map.Response * StepSeconds), Map.MinSpeed, Map.MaxSpeed);
                double next = X + (Speed + catchup) * StepSeconds;
                if (next > r.Right && r.Next >= 0 && Active(r.Next, next)) RailIndex = r.Next;
                else if (!Active(RailIndex, next))
                {
                    if (r.Launch && next > r.Right)
                    {
                        Hold.Reset();
                        X = r.Right; Y = r.Height(X); Vy = -970; Speed = Max(620, Speed);
                        Launches++;
                        Grounded = false; AirJump = true; RailIndex = -1;
                        Follow(oldX, oldY, lag);
                        return;
                    }
                    Grounded = AirJump = false;
                    Vy = 0; RailIndex = -1;
                }
                if (Grounded)
                {
                    X = next; Y = Ground.Height(X); Vy = 0;
                    Follow(oldX, oldY, lag);
                    return;
                }
            }

            X += (Speed + catchup) * StepSeconds;
            Hold.Step(ref Vy, StepSeconds);
            Vy += 1650 * StepSeconds;
            Y += Vy * StepSeconds;
            if (Vy >= 0)
            {
                double landing = double.PositiveInfinity;
                for (int i = 0; i < Map.Rails.Length; i++)
                {
                    Rail r = Map.Rails[i];
                    if (!Active(i, X)) continue;
                    double y = r.Height(X);
                    if (oldY <= r.Height(oldX) + .2 && Y >= y && y < landing) { landing = y; RailIndex = i; }
                }
                if (RailIndex >= 0)
                {
                    double grade = Ground.Slope(X);
                    double tangent = (Speed + Vy * grade) / (1 + grade * grade);
                    Speed = Clamp(Mix(Speed, tangent, .65), Map.MinSpeed, Map.MaxSpeed);
                    Hold.Reset();
                    Y = landing; Vy = 0; Grounded = true; AirJump = false;
                    if (!Pursued && RailIndex == 1)
                    {
                        Pursued = true;
                        CollapseX = X - 500;
                        lastStone = (Floor(CollapseX / Spacing) - 5.5) * Spacing;
                    }
                }
            }
            Follow(oldX, oldY, lag);
        }

        private double RoofAt(double x) => Max(Map.Ceiling(x - CartHalf), Max(Map.Ceiling(x), Map.Ceiling(x + CartHalf)));

        private void Follow(double oldX, double oldY, double lag)
        {
            double oldTop = oldY - CartHeight, oldRoof = RoofAt(oldX), roof = RoofAt(X);
            bool side = Y - CartHeight < roof && X > oldX + .01 && oldTop >= oldRoof - .1 &&
                oldTop < roof && roof - oldRoof > Max(1.5, (X - oldX) * .65);
            if (side)
            {
                double lo = oldX, hi = X;
                for (int i = 0; i < 10; i++)
                {
                    double mid = (lo + hi) * .5;
                    if (RoofAt(mid) <= oldTop) lo = mid; else hi = mid;
                }
                X = lo;
                if (Grounded) Y = Ground.Height(X);
                if (!Blocked) SideHits++;
                LastBump = Tick;
                roof = RoofAt(X);
            }
            Blocked = side;
            if (Y - CartHeight < roof)
            {
                Hold.Reset();
                Y = roof + CartHeight; Vy = Max(Vy, 175); Grounded = false; AirJump = true; RailIndex = -1;
                Bump();
            }
            CameraX = side || lag > .01 ? Max(X, CameraX + Speed * StepSeconds) : X;
            if (X + CartHalf < CameraLeft) Result = Outcome.PushedOut;
        }

        internal void Step()
        {
            if (Result != Outcome.Running) return;
            Tick++;
            Time += StepSeconds;
            Lava = Map.LavaBase - Time * 58;
            if (!Riding) { Climb(); return; }
            Ride();
            if (Result != Outcome.Running) return;
            if (Pursued) Collapse();
            if (X - CollapseX < 36) Result = Outcome.Collapse;
            else if (Y >= Lava) Result = Outcome.Lava;
            else if (Obstacle()) Result = Outcome.Block;
            if (Result != Outcome.Running) return;
            Collect(CartHalf, CartHeight);
            if (Pursued) Traps();
            if (Result == Outcome.Running && X >= Map.Finish && Grounded && Ground.Next < 0 && RailIndex == Map.Rails.Length - 1)
                Result = Outcome.Cleared;
        }
    }
}
