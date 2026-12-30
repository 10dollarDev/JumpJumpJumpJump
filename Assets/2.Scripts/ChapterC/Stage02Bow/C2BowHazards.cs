using System.Collections.Generic;
using static System.Math;
using static JumpJumpJumpJump.ChapterC.C2BowLayout;

namespace JumpJumpJumpJump.ChapterC
{
    // 무너지는 천장, 돌, 불덩이와 마주 오는 수레입니다. 아직 없는 길의 위협은 나타나지 않습니다.
    internal sealed partial class C2BowRun
    {
        internal readonly struct Trap
        {
            internal readonly Danger Kind;
            internal readonly int Track;
            internal readonly double Cue, X, Y, Delay, Speed;
            internal Trap(Danger kind, int track, double cue, double x, double y, double delay, double speed)
                => (Kind, Track, Cue, X, Y, Delay, Speed) = (kind, track, cue, x, y, delay, speed);
        }

        internal sealed class Hazard
        {
            internal int Index, Track;
            internal double X, Y, Vy, Angle, Age;
        }

        internal struct Fragment
        {
            internal double X, Y, Vy, Size, Age;
            internal bool Stone;
        }

        internal readonly List<Hazard> Moving = new(4);
        internal readonly List<Fragment> Debris = new(95);
        private readonly List<Fragment> splinters = new(6);
        // 시작한 함정과 나타난 함정의 비트입니다.
        internal int Triggered { get; private set; }
        internal int Spawned { get; private set; }
        private readonly double[] due;
        private double lastStone;
        private uint seed = 41722;

        // 화면 밖에서만 빨라지고, 보이는 동안에는 일정한 속도로 무너집니다.
        internal const float CameraSize = 5.5f;
        internal const double Behind = 80.68 * CameraSize, ViewWidth = 4.773 * CameraSize / Unit;
        // 추격은 수레의 기본 속도에 맞춰 함께 느려집니다. 560은 처음 추격을 맞춘 속도입니다.
        private double Pace => layout.cruise / 560;
        internal double CameraLeft => Min(CameraX - Behind, Map.Finish + 170 - ViewWidth);

        private double ChaseSpeed()
        {
            double hidden = CameraLeft - CollapseX - 215 * Pace, visible = 530 * Pace;
            if (hidden <= 0) return visible;
            double current = RailIndex >= 0 ? Map.Rails[RailIndex].Slope(X) : (Map.Route(X + 80) - Map.Route(X - 80)) / 160;
            double upcoming = Min((Map.Route(X + 430) - Map.Route(X + 100)) / 330, (Map.Route(X + 820) - Map.Route(X + 430)) / 390);
            int target = current < -.12 || upcoming < -.12 ? 500 : current > .13 ? 1100 : 940;
            double catchup = Clamp(Speed + (X - CollapseX - target * Pace) * 1.5, 270 * Pace, 1030 * Pace);
            return Mix(visible, catchup, Clamp(hidden / 85, 0, 1));
        }

        // 돌이 실제로 부딪힌 레일 조각은 화면에서 사라집니다. 병아리는 항상 그보다 앞에 있습니다.
        private readonly HashSet<int> fallen = new();
        internal static int Tile(int rail, double x) => rail << 10 | (int)Floor(x / Spacing);

        internal IEnumerable<int> NearbyBreaks
        {
            get
            {
                int left = (int)Floor((CameraLeft - 160) / Spacing);
                foreach (int key in fallen)
                    if ((key & 1023) >= left) yield return key;
            }
        }

        private void Collapse()
        {
            CollapseX += ChaseSpeed() * Step;
            while (lastStone + Spacing < CollapseX)
            {
                lastStone += Spacing;
                seed = unchecked(seed * 1664525u + 1013904223u);
                double size = 20 + seed / 4294967296d * 13;
                Debris.Add(new Fragment { X = lastStone, Y = Map.Ceiling(lastStone) - 14, Vy = 180, Size = size, Stone = true });
            }
            splinters.Clear();
            for (int i = Debris.Count - 1; i >= 0; i--)
            {
                Fragment d = Debris[i];
                double old = d.Y;
                d.Vy = Min(1250, d.Vy + 1450 * Step);
                d.Y += d.Vy * Step;
                d.Age += Step;
                if (d.Stone) BreakRails(d, old);
                if (d.Y - d.Size >= Lava || d.Age >= 2.6) Debris.RemoveAt(i);
                else Debris[i] = d;
            }
            Debris.AddRange(splinters);
        }

        private void BreakRails(in Fragment stone, double old)
        {
            for (int j = 0; j < Map.Rails.Length; j++)
            {
                Rail rail = Map.Rails[j];
                if (stone.X + stone.Size < rail.Left || stone.X - stone.Size > rail.Right) continue;
                double touch = Clamp(stone.X, rail.Left, rail.Right), y = rail.Height(touch);
                if (old + stone.Size >= y || stone.Y + stone.Size < y || !fallen.Add(Tile(j, touch))) continue;
                splinters.Add(new Fragment { X = touch, Y = y, Vy = Max(100, stone.Vy * .38), Size = 14 });
            }
        }

        private bool Rectangle(double x, double y, double half, double height)
            => X - CartHalf < x + half && X + CartHalf > x - half && Y - CartHeight < y && Y > y - height;

        private bool Touches(double x, double y, double size)
        {
            double dx = x - Clamp(x, X - CartHalf, X + CartHalf), dy = y - Clamp(y, Y - CartHeight, Y);
            return dx * dx + dy * dy < size * size;
        }

        private bool TouchesBlock()
        {
            foreach (var block in Map.Blocks)
            {
                Rail r = Map.Rails[block.track];
                if (Abs(X - block.x) > CartHalf + 47 || !r.Open(Hits)) continue;
                for (int i = -1; i <= 1; i++)
                {
                    double x = block.x + i * 19, size = block.radius * (i < 0 ? .66 : i == 0 ? 1 : .69);
                    if (Touches(x, r.Height(x) - size, size)) return true;
                }
            }
            return false;
        }

        private void RunTraps()
        {
            for (int i = 0; i < Map.Traps.Length; i++)
            {
                Trap t = Map.Traps[i];
                int bit = 1 << i;
                if (!Map.Rails[t.Track].Open(Hits)) continue;
                if ((Triggered & bit) == 0 && X >= t.Cue)
                {
                    Triggered |= bit;
                    due[i] = time + t.Delay;
                }
                if ((Triggered & bit) == 0 || (Spawned & bit) != 0 || time < due[i]) continue;
                Spawned |= bit;
                Spawn(i, t);
            }
            for (int i = Moving.Count - 1; i >= 0; i--)
            {
                bool alive = Move(Moving[i], out bool hit);
                if (hit)
                {
                    Result = Outcome.Crash;
                    return;
                }
                if (!alive) Moving.RemoveAt(i);
            }
        }

        private void Spawn(int i, in Trap t)
        {
            var h = new Hazard { Index = i, Track = t.Track, X = t.X };
            switch (t.Kind)
            {
                case Danger.Fire:
                    h.Y = Lava - 17;
                    h.Vy = -Sqrt(2000 * Max(25, h.Y - t.Y));
                    break;
                case Danger.Cart:
                    h.Y = Map.Rails[t.Track].Height(h.X);
                    break;
            }
            Moving.Add(h);
        }

        private bool Move(Hazard h, out bool hit)
        {
            Trap trap = Map.Traps[h.Index];
            Rail rail = Map.Rails[h.Track];
            bool alive;
            switch (trap.Kind)
            {
                case Danger.Cart:
                    h.X -= trap.Speed * Step;
                    h.Y = rail.Height(h.X);
                    h.Angle = -Atan(rail.Slope(h.X));
                    alive = h.X >= rail.Left && h.X > CollapseX;
                    hit = alive && Rectangle(h.X, h.Y, 24, 34);
                    return alive;
                default:
                    h.Age += Step;
                    h.Vy += 1000 * Step;
                    h.Y += h.Vy * Step;
                    alive = h.Age < 3.2 && !(h.Vy > 0 && h.Y + 17 >= Lava);
                    hit = alive && Touches(h.X, h.Y, 17);
                    return alive;
            }
        }
    }
}
