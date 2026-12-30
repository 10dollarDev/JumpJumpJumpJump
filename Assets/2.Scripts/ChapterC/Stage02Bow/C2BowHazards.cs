using System.Collections.Generic;
using static System.Math;

namespace JumpJumpJumpJump.ChapterC
{
    // 바위와 마주 오는 수레입니다. 아직 없는 길의 위협은 나타나지 않습니다.
    internal sealed partial class C2BowRun
    {
        internal readonly struct Trap
        {
            internal readonly int Track;
            internal readonly double Cue, X, Delay, Speed;
            internal Trap(int track, double cue, double x, double delay, double speed)
                => (Track, Cue, X, Delay, Speed) = (track, cue, x, delay, speed);
        }

        internal sealed class Hazard
        {
            internal int Index;
            internal double X, Y, Angle;
        }

        internal readonly List<Hazard> Moving = new(4);
        // 시작한 수레와 움직이기 시작한 수레의 비트입니다.
        internal int Triggered { get; private set; }
        internal int Spawned { get; private set; }
        private readonly double[] due;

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
                Moving.Add(new Hazard { Index = i, X = t.X });
            }
            for (int i = Moving.Count - 1; i >= 0; i--)
            {
                Hazard h = Moving[i];
                Trap trap = Map.Traps[h.Index];
                Rail rail = Map.Rails[trap.Track];
                h.X -= trap.Speed * Step;
                h.Y = rail.Height(h.X);
                h.Angle = -Atan(rail.Slope(h.X));
                if (h.X < rail.Left || h.X <= Wave) Moving.RemoveAt(i);
                else if (Rectangle(h.X, h.Y, 24, 34)) Result = Outcome.Crash;
            }
        }
    }
}
