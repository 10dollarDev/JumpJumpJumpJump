using System;
using System.Collections.Generic;
using static System.Math;
using static JumpJumpJumpJump.ChapterC.C4EscapeLayout;

namespace JumpJumpJumpJump.ChapterC
{
    internal sealed partial class C4EscapeRun
    {
        internal readonly struct Trap
        {
            internal readonly Danger Kind;
            internal readonly int Track;
            internal readonly double Cue, X, Peak, Delay, Speed, MaxSpeed, Offset, End, Left, Right;
            internal Trap(Danger kind, int track, double cue, double x, double peak, double delay, double speed,
                double max, double offset, double end, double left, double right)
            {
                Kind = kind; Track = track; Cue = cue; X = x; Peak = peak; Delay = delay; Speed = speed;
                MaxSpeed = max; Offset = offset; End = end; Left = left; Right = right;
            }
        }

        internal sealed class Hazard
        {
            internal int Index, Track;
            internal Danger Kind;
            internal double X, Y, V, Vy, Angle, Age;
            internal bool Falling, HitTrack;
        }

        internal struct Fragment
        {
            internal double X, Y, Vy, Size, Age;
            internal bool Stone;
        }

        internal readonly List<Hazard> Moving = new(12);
        internal readonly List<Fragment> Debris = new(95);
        internal readonly List<Fragment> Splinters = new(6);
        internal int Triggered, Spawned, Broken;
        internal int Strikes;
        private readonly double[] due;
        private double lastStone;
        private uint seed = 41722;

        // Only accelerate the ceiling out of view. Its visible edge advances at a steady pace.
        internal const double Behind = 595, ViewWidth = 35.2 / Unit;
        internal double CameraLeft => Min(CameraX - Behind, Map.Finish + 170 - ViewWidth);
        internal double ChaseSpeed { get; private set; }

        private double ChaseTarget()
        {
            // Allow a full jump of headroom behind the left edge before the pursuit reaches cruising speed.
            double hidden = CameraLeft - CollapseX - 215;
            const double visible = 530;
            if (hidden <= 0) return visible;
            double current = Ground != null ? Ground.Slope(X) : (Map.Route(X + 80) - Map.Route(X - 80)) / 160;
            double upcoming = Min((Map.Route(X + 430) - Map.Route(X + 100)) / 330,
                (Map.Route(X + 820) - Map.Route(X + 430)) / 390);
            int target = current < -.12 || upcoming < -.12 ? 500 : current > .13 ? 1100 : 940;
            double catchup = Clamp(Speed + (X - CollapseX - target) * 1.5, 270, 1030);
            return Mix(visible, catchup, Clamp(hidden / 85, 0, 1));
        }

        private static bool Within(double x, double a, double b) => x >= a - .01 && x <= b + .01;

        private bool BrokenAt(int rail, double x)
        {
            if (Broken == 0) return false;
            for (int i = 0; i < Map.Traps.Length; i++)
            {
                Trap t = Map.Traps[i];
                if ((Broken & (1 << i)) != 0 && rail == t.Track && x > t.Left && x < t.Right) return true;
            }
            return false;
        }

        private bool Active(int rail, double x)
        {
            Rail r = Map.Rails[rail];
            return Within(x, r.Left, r.Right) && !BrokenAt(rail, x) && !Fallen(rail, x);
        }

        // The collapse front advances above the track. Only the actual impact removes support.
        private readonly HashSet<int> fallen = new();
        internal static int Tile(int rail, double x) => (rail << 10) | (int)Floor(x / Spacing);

        internal IEnumerable<int> NearbyBreaks
        {
            get
            {
                int left = (int)Floor((CameraLeft - 160) / Spacing);
                foreach (int key in fallen) if ((key & 1023) >= left) yield return key;
            }
        }
        private bool Fallen(int index, double x) => fallen.Contains(Tile(index, x));

        private void Collapse()
        {
            ChaseSpeed = ChaseTarget();
            CollapseX += ChaseSpeed * StepSeconds;
            while (lastStone + Spacing < CollapseX)
            {
                lastStone += Spacing;
                seed = unchecked(seed * 1664525u + 1013904223u);
                double size = 20 + seed / 4294967296d * 13;
                Debris.Add(new Fragment { X = lastStone, Y = Map.Ceiling(lastStone) - 14, Vy = 180, Size = size, Stone = true });
            }
            Splinters.Clear();
            for (int i = Debris.Count - 1; i >= 0; i--)
            {
                Fragment d = Debris[i];
                double old = d.Y;
                d.Vy = Min(1250, d.Vy + 1450 * StepSeconds);
                d.Y += d.Vy * StepSeconds;
                d.Age += StepSeconds;
                if (d.Stone)
                    for (int j = 0; j < Map.Rails.Length; j++)
                    {
                        Rail rail = Map.Rails[j];
                        if (d.X + d.Size < rail.Left || d.X - d.Size > rail.Right) continue;
                        double touch = Clamp(d.X, rail.Left, rail.Right), y = rail.Height(touch);
                        if (old + d.Size >= y || d.Y + d.Size < y || !fallen.Add(Tile(j, touch))) continue;
                        Splinters.Add(new Fragment { X = touch, Y = y, Vy = Max(100, d.Vy * .38), Size = 14 });
                    }
                if (d.Y - d.Size >= Lava || d.Age >= 2.6) Debris.RemoveAt(i);
                else Debris[i] = d;
            }
            Debris.AddRange(Splinters);
        }

        private bool Rectangle(double x, double y, double half, double height)
            => X - CartHalf < x + half && X + CartHalf > x - half && Y - CartHeight < y && Y > y - height;
        private bool Touches(double x, double y, double size)
        {
            double dx = x - Clamp(x, X - CartHalf, X + CartHalf), dy = y - Clamp(y, Y - CartHeight, Y);
            return dx * dx + dy * dy < size * size;
        }

        private bool Obstacle()
        {
            foreach (Block block in Map.Blocks)
            {
                if (Abs(X - block.X) > CartHalf + 47) continue;
                Rail r = Map.Rails[block.Track];
                if (r.Upper && Y > r.Height(X) + 8) continue;
                if (block.Cart)
                {
                    if (Rectangle(block.X, r.Height(block.X), 27, 34)) return true;
                    continue;
                }
                for (int i = -1; i <= 1; i++)
                {
                    double x = block.X + i * 19, size = block.Radius * (i < 0 ? .66 : i == 0 ? 1 : .69);
                    if (Touches(x, r.Height(x) - size, size)) return true;
                }
            }
            return false;
        }

        private void Fire(int i)
        {
            Trap t = Map.Traps[i];
            double y = Lava - 17;
            Moving.Add(new Hazard { Index = i, Kind = Danger.Fire, X = t.X, Y = y, Vy = -Sqrt(2000 * Max(25, y - t.Peak)) });
        }

        private void BreakTrack(int i)
        {
            Trap gap = Map.Traps[i];
            Broken |= 1 << i;
            Strikes++;
            for (double px = gap.Left + 9; px < gap.Right; px += 18)
            {
                double y = Map.Rails[gap.Track].Height(px);
                Debris.Add(new Fragment { X = px, Y = y, Size = 9, Vy = -90 - (px - gap.Left) % 47 });
                Debris.Add(new Fragment { X = px + 6, Y = y + 12, Size = 13, Vy = 65 + (gap.Right - px) % 85 });
            }
        }

        private void Spawn(int i)
        {
            Trap t = Map.Traps[i];
            if (t.Kind == Danger.Shake) { BreakTrack(i); return; }
            if (t.Kind == Danger.Fire) { Fire(i); return; }
            Rail rail = Map.Rails[t.Track];
            var h = new Hazard { Kind = t.Kind, Index = i, Track = t.Track, X = t.X, Y = rail.Height(t.X), V = t.Speed };
            switch (t.Kind)
            {
                case Danger.Rock: h.Falling = true; h.Vy = 70; h.Y -= 244; break;
                case Danger.Impact:
                    h.Y = Map.Ceiling(h.X) + 16;
                    h.Vy = 480;
                    break;
                case Danger.Ember: h.Y = Map.Ceiling(h.X) - 20; h.Vy = 70; break;
                case Danger.Wave: h.X = X - t.Offset; h.Y = Map.Route(h.X, t.Track); break;
            }
            Moving.Add(h);
        }

        private bool Previous(Hazard h, Rail current)
        {
            for (int i = 0; i < Map.Rails.Length; i++)
            {
                Rail r = Map.Rails[i];
                if (r.Upper || r.Next != h.Track || Abs(r.Right - current.Left) >= 1) continue;
                h.Track = i;
                return true;
            }
            return false;
        }

        private bool Update(Hazard h, out bool collision)
        {
            Rail rail = Map.Rails[h.Track];
            Trap trap = Map.Traps[h.Index];
            bool alive = true;
            switch (h.Kind)
            {
                case Danger.Cart:
                    h.X -= h.V * StepSeconds;
                    alive = h.X >= rail.Left || Previous(h, rail);
                    h.Y = Map.Rails[h.Track].Height(h.X);
                    h.Angle = -Atan(Map.Rails[h.Track].Slope(h.X));
                    alive &= h.X > CollapseX && !BrokenAt(h.Track, h.X) && !Fallen(h.Track, h.X);
                    collision = alive && Rectangle(h.X, h.Y, 24, 34);
                    break;
                case Danger.Rock:
                    if (h.Falling)
                    {
                        h.Vy += 1100 * StepSeconds;
                        h.Y += h.Vy * StepSeconds;
                        if (h.Y + 24 >= rail.Height(h.X)) { h.Y = rail.Height(h.X) - 24; h.Falling = false; }
                    }
                    else
                    {
                        h.V = Clamp(h.V + (8 - rail.Slope(h.X) * 420) * StepSeconds, 110, trap.MaxSpeed);
                        h.X -= h.V * StepSeconds;
                        if (h.X < rail.Left) alive = Previous(h, rail);
                        h.Y = Map.Rails[h.Track].Height(h.X) - 24;
                    }
                    h.Angle += h.V * StepSeconds / 24;
                    alive &= h.Y - 24 < Lava && h.X > CollapseX;
                    collision = alive && Touches(h.X, h.Y, 24);
                    break;
                case Danger.Fire:
                    h.Age += StepSeconds;
                    h.Vy += 1000 * StepSeconds;
                    h.Y += h.Vy * StepSeconds;
                    alive = h.Age < 3.2 && !(h.Vy > 0 && h.Y + 17 >= Lava);
                    collision = alive && Touches(h.X, h.Y, 17);
                    break;
                case Danger.Ember:
                case Danger.Impact:
                    h.Vy = Min(900, h.Vy + 1250 * StepSeconds); h.Y += h.Vy * StepSeconds;
                    h.Angle -= StepSeconds * 2;
                    if (h.Kind == Danger.Impact && !h.HitTrack && h.Y + 25 >= rail.Height(h.X))
                    {
                        h.HitTrack = true;
                        BreakTrack(h.Index);
                    }
                    alive = h.Y - 25 < Lava;
                    collision = alive && Touches(h.X, h.Y, 25);
                    if (!alive && h.Kind == Danger.Ember) Fire(h.Index);
                    break;
                case Danger.Wave:
                    h.X += h.V * StepSeconds;
                    h.Y = Map.Route(h.X, h.Track);
                    h.Angle = -Atan(Map.Rails[h.Track].Slope(h.X));
                    alive = h.X < trap.End;
                    collision = alive && Rectangle(h.X, h.Y, 43, 53);
                    break;
                default: throw new InvalidOperationException();
            }
            return alive;
        }

        private void Traps()
        {
            for (int i = 0; i < Map.Traps.Length; i++)
            {
                Trap t = Map.Traps[i];
                int bit = 1 << i;
                if ((Triggered & bit) == 0 && X >= t.Cue) { Triggered |= bit; due[i] = Time + t.Delay; }
                if ((Spawned & bit) == 0 && Time >= due[i]) { Spawned |= bit; Spawn(i); }
            }
            for (int i = 0, count = Moving.Count; i < count; )
            {
                bool live = Update(Moving[i], out bool hit);
                if (hit) { Result = Outcome.Crash; return; }
                if (live) i++;
                else { Moving.RemoveAt(i); count--; }
            }
        }
    }
}
