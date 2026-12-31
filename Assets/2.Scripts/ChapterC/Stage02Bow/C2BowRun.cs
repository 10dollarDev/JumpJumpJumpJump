using UnityEngine;
using static System.Math;
using static JumpJumpJumpJump.ChapterC.C2BowLayout;

namespace JumpJumpJumpJump.ChapterC
{
    // 호스트에서만 돌아가는 수레 주행 판정입니다. X는 출구 쪽, Y는 용암 쪽이 양수인 도안 단위를 씁니다.
    internal sealed partial class C2BowRun
    {
        internal enum Outcome : byte { Running, Lava, Wave, Block, Crash, Cleared }

        private const int CartHalf = 23, CartHeight = 58, TargetRadius = 22, RefillRadius = 19, WaveReach = 36;
        // 뜬 직후의 접촉 때문에 한 번 더 뛰지 않게 기존 수레와 같은 간격을 둡니다.
        private const double JumpGap = .11;
        private static double Step => UnityEngine.Time.fixedDeltaTime;

        internal sealed class Rail
        {
            internal readonly Vector2[] Points;
            internal readonly float Launch, LaunchPace;
            private readonly int on, off;
            internal double Left => Points[0].x;
            internal double Right => Points[^1].x;

            internal Rail(Vector2[] points, float launch, float launchPace, int on, int off)
                => (Points, Launch, LaunchPace, this.on, this.off) = (points, launch, launchPace, on, off);

            internal bool Open(int hits) => C2BowLayout.Open(on, off, hits);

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
            internal double StartX, Finish;
            // 용암마다 왼쪽 끝과 수면 높이입니다.
            internal Vector2[] Lava;
            internal Rail[] Rails;
            internal (int track, float left, float right, float clearance, float taper, int on)[] Roofs;
            internal (int track, float x, float radius)[] Blocks;
            internal Trap[] Traps;
            internal (Vector2 at, int color)[] Targets;
            internal Vector2[] Refills;
            internal C2BowLayout Layout;

            internal double LavaAt(double x)
            {
                float y = Lava[0].y;
                foreach (Vector2 pool in Lava)
                    if (x >= pool.x) y = pool.y;
                return y;
            }

            // 맞힌 과녁에 따라 지금 이어진 길의 높이입니다. 빈틈에서는 앞뒤 레일을 이은 높이를 씁니다.
            internal double Route(double x, int hits)
            {
                Rail before = null;
                foreach (Rail r in Rails)
                {
                    if (!r.Open(hits)) continue;
                    if (x < r.Left) return before == null ? r.Height(x)
                        : Mix(before.Height(before.Right), r.Height(r.Left), (x - before.Right) / (r.Left - before.Right));
                    if (x <= r.Right) return r.Height(x);
                    before = r;
                }
                return before.Height(x);
            }

            // 천장은 과녁을 놓친 높은 길을 따라가고, 과녁으로 생기는 굴의 천장은 맞혀야 셈에 들어갑니다.
            internal double Ceiling(double x, int hits = 0)
            {
                double y = Route(x, 0) - 390 + Sin(x / 170) * 9 + Sin(x / 61) * 5;
                foreach (var roof in Roofs)
                {
                    if (!C2BowLayout.Open(roof.on, -1, hits)) continue;
                    double outside = Max(0, Max(roof.left - x, x - roof.right));
                    if (outside > roof.taper) continue;
                    double t = roof.taper == 0 ? 1 : 1 - outside / roof.taper;
                    y = Max(y, Mix(y, Rails[roof.track].Height(x) - roof.clearance, t));
                }
                return y;
            }
        }

        internal readonly Course Map;
        private readonly CoursePhysics actor;
        private readonly C2BowLayout layout;
        private readonly double walkSpeed;
        private double time, nextJump;
        private bool launched, underRoof;
        // 떠 있다가 아직 내려앉지 않았는지, 그 비행이 저절로 떴거나 과녁을 맞혔는지입니다.
        private bool flying, scored;
        // 마지막으로 밟은 레일과 그 틱입니다. 굽은 레일에서 접촉이 잠깐 끊겨도 속도는 이어서 바뀝니다.
        private int railBelow = -1, railTick;
        private const int RailGrace = 3;
        private const float RailPress = 1;

        internal double X { get; private set; }
        internal double Y { get; private set; }
        internal double Speed { get; private set; }
        internal double Wave { get; private set; }
        internal bool Grounded { get; private set; } = true;
        internal bool Pursued { get; private set; }
        internal int RailIndex { get; private set; }
        internal int Tick { get; private set; }
        internal int Launches { get; private set; }
        internal int LastBump { get; private set; } = -100;
        // 맞힌 과녁의 비트와 마지막으로 맞힌 틱입니다.
        internal int Hits { get; private set; }
        internal int HitTick { get; private set; }
        internal int HitIndex { get; private set; } = -1;
        internal ulong Collected;
        internal Outcome Result { get; private set; }
        internal double Angle => RailIndex < 0 ? 0 : -Atan(Map.Rails[RailIndex].Slope(X));

        // 저절로 뜬 뒤 첫 레일에 내려야 점프를 받습니다.
        internal bool CanJump => Result == Outcome.Running && Pursued && time >= nextJump;

        // 지금 비행을 시작한 점프의 색입니다. 저절로 뜬 비행은 -1입니다.
        private int flightColor = -1;

        private static double Mix(double a, double b, double t) => a + (b - a) * t;

        internal C2BowRun(Course map, CoursePhysics physics)
        {
            Map = map;
            layout = map.Layout;
            actor = physics;
            walkSpeed = physics.Move.MoveSpeed / Unit;
            X = map.StartX;
            Y = map.Rails[0].Height(X) - 1;
            Speed = map.Layout.minimum;
            Wave = X - layout.waveGap;
            due = new double[map.Traps.Length];
        }

        internal Vector2 StartFeet => layout.World(X, Y);

        internal void Begin()
        {
            layout.BindTracks();
            actor.Body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            actor.Move.FollowGroundSlope = true;
            actor.Move.CourseControlsDirection = true;
            actor.Jump.AllowUphillContact = true;
            actor.Travel(1, Speed / walkSpeed);
        }

        internal void AcceptedJump(int color)
        {
            flightColor = color;
            flying = true;
            nextJump = time + JumpGap;
            Grounded = false;
            RailIndex = -1;
        }

        internal void Advance()
        {
            if (Result != Outcome.Running) return;
            Tick++;
            Observe();
            time += Step;
            HitTargets();
            Ride();
            if (Pursued) Wave = Max(Wave + layout.waveSpeed * Step, X - layout.waveGap);
            if (Pursued && X - Wave < WaveReach) Result = Outcome.Wave;
            else if (Y >= Map.LavaAt(X)) Result = Outcome.Lava;
            else if (TouchesBlock()) Result = Outcome.Block;
            if (Result != Outcome.Running) return;
            Collect();
            if (Pursued) RunTraps();
            if (Result == Outcome.Running && X >= Map.Finish && Grounded && RailIndex == Map.Rails.Length - 1)
                Result = Outcome.Cleared;
        }

        private void Observe()
        {
            Vector3 point = layout.transform.InverseTransformPoint(actor.Feet);
            X = point.x;
            Y = -point.y;
            Collider2D support = actor.Support(out bool roof, out bool side);
            if (roof && !underRoof) LastBump = Tick;
            underRoof = roof;
            if (side) LastBump = Tick;
            RailIndex = support ? layout.TrackOf(support) : -1;
            Grounded = RailIndex >= 0;
            if (Grounded) (railBelow, railTick) = (RailIndex, Tick);
        }

        private void Ride()
        {
            if (Grounded || !flying && railBelow >= 0 && Tick - railTick <= RailGrace)
            {
                Rail r = Map.Rails[railBelow];
                if (r.Launch == 0) launched = false;
                double target = Clamp(layout.cruise + r.Slope(X) * layout.slopeInfluence, layout.minimum, layout.maximum);
                if (flying && Grounded && time >= nextJump)
                {
                    if (!scored) Speed = Min(Speed, Max(layout.minimum, target * layout.landing));
                    flying = scored = false;
                }
                Speed = Clamp(Speed + (target - Speed) * (layout.slopeResponse * Step), layout.minimum, layout.maximum);
                if (!Pursued && railBelow == 1)
                {
                    Pursued = true;
                    Wave = X - layout.waveGap;
                }
                if (r.Launch > 0 && !launched && X + CartHalf >= r.Right)
                {
                    // 스프링은 저절로 튀고 점프권을 쓰지 않습니다.
                    launched = true;
                    actor.Jump.Bounce(r.Launch);
                    Speed = Max(r.LaunchPace, Speed);
                    Launches++;
                    flying = scored = true;
                    Grounded = false;
                    RailIndex = -1;
                    flightColor = -1;
                }
            }
            actor.Travel(1, Speed / walkSpeed);
            // 이음매를 지날 때 접촉이 끊겨 점프가 거절되지 않게 레일에 수직으로 눌러 둡니다. 레일을 따라가는 속도는 그대로입니다.
            if (!flying && railBelow >= 0 && Tick - railTick <= RailGrace)
                actor.Body.linearVelocity -= new Vector2((float)Map.Rails[railBelow].Slope(X), 1).normalized * RailPress;
        }

        // 떠 있는 동안 같은 색 점프로 몸이 닿아야 맞습니다. 맞히면 내리막길이 열리고 내려앉을 때 느려지지 않습니다.
        private void HitTargets()
        {
            if (Grounded) return;
            for (int i = 0; i < Map.Targets.Length; i++)
            {
                var target = Map.Targets[i];
                if ((Hits >> i & 1) != 0 || target.color >= 0 && target.color != flightColor) continue;
                if (!Touches(target.at.x, target.at.y, TargetRadius)) continue;
                Hits |= 1 << i;
                HitTick = Tick;
                HitIndex = i;
                scored = true;
                layout.OpenRoads(Hits);
            }
        }

        private void Collect()
        {
            for (int i = 0; i < Map.Refills.Length; i++)
            {
                int track = layout.refillTracks[i];
                if (Grounded && RailIndex != track || !Map.Rails[track].Open(Hits)) continue;
                bool touching = JumpPermissionPickup.OverlapsBox(X, Y, CartHalf, CartHeight, Map.Refills[i], RefillRadius, RefillRadius);
                JumpPermissionPickup.CollectOnce(actor.Permissions, ref Collected, i, touching, null);
            }
        }
    }
}
