using System;
using System.Collections.Generic;

namespace JumpJumpJumpJump.ChapterD
{
    // Board coordinates start at the overflow line, with positive Y pointing down.
    internal sealed class D6ChickRun
    {
        internal const int Width = 420, Height = 470, Crown = 7;
        internal const float SpawnY = -64, Grace = 3;
        internal static readonly int[] Radius = { 21, 28, 37, 49, 63, 80, 101, 126 };
        internal enum Phase : byte { Playing, Clear, Overflow }
        internal sealed class Ball
        {
            internal int Level;
            internal float X, Y, VX, VY;
            internal bool Landed;
            internal int R => Radius[Level];
        }

        internal readonly List<Ball> Balls = new();
        internal int Turn, Held, Next, Score;
        internal int Players = 4;
        internal int NextTurn => (Turn + 1) % Players;
        internal float Danger, Cooldown, Claw;
        internal Phase State;
        internal bool Ready => State == Phase.Playing && Cooldown <= 0;
        private readonly Random rng;
        private readonly int[] bag = { 0, 0, 1, 1, 2, 2, 3, 3 };
        private int index;
        private double elapsed, remainder;
        private const float Step = 1f / 90;

        internal D6ChickRun(Random random)
        {
            rng = random;
            Restart();
        }

        private int Draw()
        {
            if (index == bag.Length)
            {
                for (int i = bag.Length - 1; i > 0; --i)
                {
                    int j = rng.Next(i + 1);
                    (bag[i], bag[j]) = (bag[j], bag[i]);
                }
                index = 0;
            }
            return bag[index++];
        }

        internal void Restart(int players = 4)
        {
            Players = Math.Clamp(players, 2, 4);
            Balls.Clear();
            index = bag.Length;
            Held = Draw();
            Next = Draw();
            Score = Turn = 0;
            Danger = Cooldown = 0;
            Claw = Width / 2;
            State = Phase.Playing;
            remainder = elapsed = 0;
        }

        internal bool Drop(int player)
        {
            if (!Ready || player != Turn) return false;
            Balls.Add(new Ball { Level = Held, X = Claw, Y = SpawnY, VY = 45 });
            Turn = NextTurn;
            Held = Next;
            Next = Draw();
            Cooldown = .55f;
            return true;
        }

        internal void Advance(double seconds, float period)
        {
            remainder += Math.Min(.25, seconds);
            while (remainder >= Step && State == Phase.Playing)
            {
                remainder -= Step;
                elapsed += Step;
                Cooldown = Math.Max(0, Cooldown - Step);
                int r = Radius[Held];
                float sweep = (float)((elapsed / Math.Max(1, period) + .25) % 1);
                Claw = r + (Width - 2 * r) * (1 - Math.Abs(2 * sweep - 1));
                Simulate();
            }
        }

        private void Simulate()
        {
            foreach (Ball b in Balls)
            {
                b.VY += 1320 * Step;
                b.X += b.VX * Step;
                b.Y += b.VY * Step;
            }

            // Correct stacked contacts several times per tick. A merge consumes both
            // inputs immediately, so three touching equals cannot use one ball twice.
            for (int pass = 0; pass < 5; pass++)
            {
                for (int i = 0; i < Balls.Count; ++i)
                {
                    Ball a = Balls[i];
                    for (int j = i + 1; j < Balls.Count; ++j)
                    {
                        Ball b = Balls[j];
                        float dx = b.X - a.X, dy = b.Y - a.Y;
                        float d2 = dx * dx + dy * dy, span = a.R + b.R;
                        if (d2 > span * span) continue;
                        if (a.Level == b.Level)
                        {
                            a.X += dx / 2;
                            a.Y += dy / 2;
                            a.VX = (a.VX + b.VX) * .35f;
                            a.VY = Math.Min(0, (a.VY + b.VY) * .25f);
                            a.Landed |= b.Landed;
                            ++a.Level;
                            Balls.RemoveAt(j--);
                            Score += 10 * a.Level;
                            Clamp(a);
                            if (a.Level == Crown) { State = Phase.Clear; return; }
                            continue;
                        }
                        if (a.Landed || b.Landed) a.Landed = b.Landed = true;
                        float d = (float)Math.Sqrt(d2);
                        float nx = d > .001f ? dx / d : 1, ny = d > .001f ? dy / d : 0;
                        float share = (float)(b.R * b.R) / (a.R * a.R + b.R * b.R);
                        float push = span - d;
                        a.X -= nx * push * share;
                        a.Y -= ny * push * share;
                        b.X += nx * push * (1 - share);
                        b.Y += ny * push * (1 - share);
                        float closing = (a.VX - b.VX) * nx + (a.VY - b.VY) * ny;
                        if (closing <= 0) continue;
                        float impulse = closing > 90 ? closing * 1.14f : closing;
                        a.VX -= impulse * nx * share;
                        a.VY -= impulse * ny * share;
                        b.VX += impulse * nx * (1 - share);
                        b.VY += impulse * ny * (1 - share);
                    }
                }
                foreach (Ball b in Balls) Clamp(b);
            }

            bool overflow = false;
            foreach (Ball b in Balls)
            {
                b.VX *= .987f;
                if (b.Landed && b.Y - b.R < -1) overflow = true;
            }
            Danger = overflow ? Danger + Step : 0;
            if (Danger >= Grace) State = Phase.Overflow;
        }

        private static void Clamp(Ball b)
        {
            if (b.X < b.R) { b.X = b.R; b.VX = Math.Abs(b.VX) * .28f; }
            if (b.X > Width - b.R) { b.X = Width - b.R; b.VX = -Math.Abs(b.VX) * .28f; }
            if (b.Y >= Height - b.R)
            {
                b.Y = Height - b.R;
                b.Landed = true;
                if (b.VY > 0) b.VY = b.VY > 90 ? -b.VY * .18f : 0;
                b.VX *= .975f;
            }
        }
    }
}
