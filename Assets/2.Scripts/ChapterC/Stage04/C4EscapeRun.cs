using JumpJumpJumpJump.Networking;
using System;
using UnityEngine;
using static System.Math;
using static JumpJumpJumpJump.ChapterC.C4EscapeLayout;
namespace JumpJumpJumpJump.ChapterC
{
    // Host simulation at the draft's 60 Hz. X increases to the exit, Y increases towards the lava.
    internal sealed partial class C4EscapeRun
    {
        internal static double StepSeconds => UnityEngine.Time.fixedDeltaTime;
        internal const int Spacing = 42;
        private const int Half = 13, Body = 30, CartHalf = 23, CartHeight = 58;
        internal enum Outcome : byte { Running, Lava, Collapse, PushedOut, Block, Crash, Cleared }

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
            internal double FirstShelfY, BoardingY;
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
        private readonly double walkSpeed;
        internal double X, Y, Speed, Lava, ShaftLava, CameraX, CollapseX;
        internal bool Grounded = true, Riding, Pursued, Blocked;
        internal ulong Collected;
        internal int RailIndex = -1, Direction = 1, Tick, Launches, HeadHits, SideHits, Jumps;
        internal int LastBump = -100;
        internal Outcome Result;
        internal double Time { get; private set; }
        internal Rail Ground => RailIndex < 0 ? null : Map.Rails[RailIndex];
        internal CoursePhysics Actor;
        internal C4EscapeLayout Layout;
        internal bool CanJump => Result == Outcome.Running && (!Riding || Pursued) && Time >= nextJump;
        private double nextJump;
        private static double Mix(double a, double b, double t) => a + (b - a) * t;
        internal C4EscapeRun(Course map, double walk)
        {
            Map = map;
            X = map.Start.x; Y = map.Start.y;
            Speed = walkSpeed = walk;
            ShaftLava = map.FirstShelfY + 135;
            Lava = map.LavaBase;
            CollapseX = -100;
            CameraX = map.Rails[0].Left;
            due = new double[map.Traps.Length];
            Array.Fill(due, double.PositiveInfinity);
        }

        internal void AcceptedJump()
        {
            Jumps++;
            nextJump = Time + .11;
            Grounded = false;
            RailIndex = -1;
        }

        private void Collect(double half, double height)
        {
            for (int i = 0; i < Map.Refills.Length; i++)
            {
                Refill p = Map.Refills[i];
                if ((p.Track >= 0) != Riding || Riding && Grounded && RailIndex != p.Track) continue;
                // Include the cart's front rim when jumping through a refill at the edge of a split.
                double radius = Riding ? 19 : 13;
                bool touching = JumpPermissionPickup.OverlapsBox(X, Y, half, height, p.Position,
                    Riding ? 19 : 14, radius);
                JumpPermissionPickup.CollectOnce(Actor.Permissions, ref Collected, i, touching, p.Owner);
            }
        }

        private void Board()
        {
            Riding = true;
            Direction = 1;
            RailIndex = 0;
            X = CameraX = Max(Ground.Left, Map.East + 32);
            Y = Ground.Height(X) - 1;
            Speed = Min(Map.MinSpeed, 315);
            Actor.Place(Layout.World(X, Y));
            Actor.Move.FollowGroundSlope = true;
            Actor.Move.CourseControlsDirection = true;
            Actor.Jump.AllowUphillContact = true;
            Actor.Travel(1, Speed / walkSpeed);
            Grounded = true;
        }

        private bool underRoof;
        internal void StartCourse()
        {
            Actor.Body.collisionDetectionMode = UnityEngine.CollisionDetectionMode2D.Continuous;
            Actor.Resume();
            foreach (var part in Layout.Surfaces) part.edge.enabled = true;
            Actor.Move.FollowGroundSlope = false;
            Actor.Place(Layout.World(X, Y));
        }

        private void Observe()
        {
            var point = Layout.transform.InverseTransformPoint(Actor.Feet);
            X = point.x;
            Y = -point.y;
            Direction = Actor.Direction;

            var support = Actor.Support(out bool roof, out bool side);
            if (roof && !underRoof) Bump();
            underRoof = roof;
            Blocked = side;
            Grounded = support != null;
            if (!Riding) return;
            RailIndex = Grounded ? Layout.TrackOf(support) : -1;
            Grounded = RailIndex >= 0;
        }

        private void Climb()
        {
            if (Grounded && X >= Map.East - Half - 8 && Abs(Y - Map.BoardingY) < 6)
            {
                Board();
                return;
            }
            // Scale the original lava timing to the shared walking speed in course units.
            const double designWalkSpeed = 230;
            ShaftLava -= Clamp(48 + Max(0, ShaftLava - Y - 170) * .23, 48, 112) * (walkSpeed / designWalkSpeed) * StepSeconds;
            if (Y >= ShaftLava) Result = Outcome.Lava;
            else Collect(Half, Body);
        }

        private void Bump() { LastBump = Tick; HeadHits++; }
        private void Ride()
        {
            double lag = Max(0, CameraX - X);
            double catchup = Min(220, Min(lag * 2.8, lag / StepSeconds));
            if (Grounded)
            {
                Rail r = Ground;
                if (!r.Launch) launchTriggered = false;
                double target = Clamp(Map.Cruise + r.Slope(X) * Map.Grade, Map.MinSpeed, Map.MaxSpeed);
                Speed = Clamp(Speed + (target - Speed) * (Map.Response * StepSeconds), Map.MinSpeed, Map.MaxSpeed);
                if (!Pursued && RailIndex == 1)
                {
                    Pursued = true;
                    CollapseX = X - 500;
                    lastStone = (Floor(CollapseX / Spacing) - 5.5) * Spacing;
                }
                if (r.Launch && !launchTriggered && X + CartHalf >= r.Right)
                {
                    // The spring is automatic and costs no jump permission.
                    launchTriggered = true;
                    Actor.Jump.Bounce(17.2f);
                    Speed = Max(620, Speed);
                    Launches++;
                    Grounded = false;
                    RailIndex = -1;
                }
            }
            if (Blocked)
            {
                if (!wasBlocked) SideHits++;
                LastBump = Tick;
            }
            wasBlocked = Blocked;
            CameraX = Blocked || lag > .01 ? Max(X, CameraX + Speed * StepSeconds) : X;
            if (X + CartHalf < CameraLeft) Result = Outcome.PushedOut;
            Actor.Travel(1, (Speed + catchup) / walkSpeed);
        }

        private void UpdateTracks()
        {
            foreach (var part in Layout.Surfaces)
            {
                bool present = Active(part.index, part.x);
                if (part.edge.enabled != present) part.edge.enabled = present;
            }
        }

        private bool launchTriggered;
        private bool wasBlocked;
        internal void Step()
        {
            if (Result != Outcome.Running) return;
            Tick++;
            Observe();
            Time += StepSeconds;
            Lava = Map.LavaBase - Time * 58;
            if (!Riding) { Climb(); return; }
            Ride();
            if (Result != Outcome.Running) return;
            if (Pursued) Collapse();
            UpdateTracks();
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