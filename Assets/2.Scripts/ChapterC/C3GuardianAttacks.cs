using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static System.Math;

namespace JumpJumpJumpJump.ChapterC
{
    internal sealed partial class C3GuardianRun
    {
        internal enum Kind : byte { Plan, Smash, Arrow, Rock, Spike, Fire, Plume, Sweep, Summon }
        internal sealed class Attack
        {
            public Kind Kind;
            public double X, Y, Vx, Vy, Ax, Height, At, Warning, Until;
            public int Side;
            public bool Rolling;
        }

        internal Pattern Current { get; private set; }
        internal double PatternAt { get; private set; }
        internal bool Tracking { get; private set; }
        internal double AimY { get; private set; }
        internal double LockAt { get; private set; }
        internal double FireAt { get; private set; }
        internal int AimSide { get; private set; }
        internal IReadOnlyList<Attack> Events => events;
        internal IReadOnlyList<Attack> Hazards => hazards;
        private readonly List<Attack> events = new(20), hazards = new(20);
        // Two different drills between sweeps. Rotate the pair to teach all three attacks.
        private static readonly Pattern[] ArmorPatterns = { Pattern.Smash, Pattern.Rocks, Pattern.Spikes };
        private int armorIndex;
        private readonly Queue<Pattern> deck = new();
        private readonly List<Vector2> firstWave = new(8);
        private uint randomState;
        private bool Enraged => Phase == 1 && !double.IsInfinity(SpikeAt);
        private double Random01()
        {
            randomState = unchecked(1664525u * randomState + 1013904223u);
            return randomState / 4294967296d;
        }

        private T Pick<T>(IList<T> source) => source[(int)(Random01() * source.Count)];

        // Randomize the full set, then bias only the first target toward the predicted location.
        private List<T> Order<T>(IEnumerable<T> source, Func<T, double> distance = null, double slack = 0)
        {
            var list = source.ToList();
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = (int)(Random01() * (i + 1));
                (list[i], list[j]) = (list[j], list[i]);
            }
            if (distance == null || list.Count == 0) return list;
            double threshold = list.Min(distance) + slack;
            int index = list.FindIndex(v => distance(v) <= threshold);
            T chosen = list[index];
            list.RemoveAt(index);
            list.Insert(0, chosen);
            return list;
        }

        private List<double> Spaced(IEnumerable<double> source, int count, double gap, Func<double, double> distance, double slack)
        {
            var order = Order(source, distance, slack);
            var selected = new List<double>(count);
            // Reject a choice if the remaining free intervals cannot fit the full attack.
            bool Available(double x) => selected.All(other => Abs(x - other) >= gap);
            bool Fit(int start)
            {
                if (selected.Count == count) return true;
                double last = double.NegativeInfinity;
                int room = selected.Count;
                foreach (double x in order.Skip(start).Where(Available).OrderBy(x => x))
                    if (x - last >= gap) { last = x; room++; }
                if (room < count) return false;
                for (int i = start; i < order.Count; i++)
                {
                    if (!Available(order[i])) continue;
                    selected.Add(order[i]);
                    if (Fit(i + 1)) return true;
                    selected.RemoveAt(selected.Count - 1);
                }
                return false;
            }
            if (!Fit(0)) throw new InvalidOperationException($"C3 cannot fit {count} attacks with gap {gap}.");
            return selected;
        }

        private void Schedule(Kind kind, double delay, double warning, double x = 0, double y = 0, int side = 0, double height = 0)
            => events.Add(new Attack { Kind = kind, At = Time + delay, Warning = warning, X = x, Y = y, Side = side, Height = height });

        private IEnumerable<double> Lanes(double surface)
        {
            var levels = Map.Platforms.Where(f => f.Y < surface).Select(f => f.Y);
            if (Phase == 1) levels = levels.Append(Map.Floor);
            return levels.Distinct().OrderBy(y => y).Select(y => y - Body / 2);
        }

        private double Arrows(int count, double first, double gap, double spacing)
        {
            Runner aim = Predict(.45);
            var lanes = Spaced(Lanes(LavaY), count, spacing, y => Abs(y - aim.Y + Body / 2), 35);
            int side = Player.Direction;
            double at = first, previous = double.NaN;
            while (lanes.Count > 0)
            {
                int index = double.IsNaN(previous) ? 0 : Max(0, lanes.FindIndex(h => Abs(h - previous) >= 170));
                double y = lanes[index];
                lanes.RemoveAt(index);
                if (!double.IsNaN(previous))
                {
                    bool apart = Abs(y - previous) >= 170;
                    at += apart ? gap : Max(1.65, gap);
                    if (apart) side = Random01() < .5 ? -1 : 1;
                }
                Schedule(Kind.Arrow, at, .85, y: y, side: side);
                previous = y;
            }
            return at;
        }

        private void Spikes(int count, double first, double gap)
        {
            Runner aim = Predict(Min(1.65, first + .55)), near = Predict(.5);
            var xs = Spaced(Map.Columns.Select(x => (double)x), count, 145,
                x => Min(Abs(x - aim.X), Abs(x - near.X) + 45), 65);
            for (int i = 0; i < xs.Count; i++) Schedule(Kind.Spike, first + i * gap, .85, xs[i]);
        }

        private Vector2[] Sites()
        {
            var sites = Map.Platforms.Select(f => new Vector2((float)f.Center, (float)f.Y));
            if (Phase == 1) sites = sites.Concat(new[] { 150, 245, 450, 720, 970, 1070 }.Select(x => new Vector2(x, (float)Map.Floor)));
            return sites.ToArray();
        }

        private static double Distance(double x, double y) => Sqrt(x * x + y * y);

        private void SmashWave(double delay, bool first)
        {
            Runner aim = Predict(delay * .8);
            double Near(Vector2 site) => Distance(site.x - aim.X, (site.y - aim.Y) * 1.2);
            Vector2[] sites = Sites();
            if (first) firstWave.Clear();
            var selected = new List<Vector2>(8);
            void Fill(IEnumerable<Vector2> pool)
            {
                foreach (Vector2 site in Order(pool, Near, 85))
                    if (selected.Count < 8 && selected.All(other => (site - other).sqrMagnitude >= 90 * 90)) selected.Add(site);
            }
            Fill(sites.Where(p => !firstWave.Contains(p)));
            if (selected.Count < 8) Fill(sites);
            foreach (Vector2 site in selected) Schedule(Kind.Smash, delay, 1, site.x, site.y);
            if (first) firstWave.AddRange(selected);
        }

        private void Smash()
        {
            SmashWave(1.25, true);
            Schedule(Kind.Plan, 2, 0);
            if (Phase == 2)
            {
                Runner aim = Predict(1);
                var columns = Sites().Select(p => (double)p.x).Distinct();
                foreach (double x in Spaced(columns, 3, 215, x => Abs(x - aim.X), 65))
                    Schedule(Kind.Fire, 1.45, 1, x, height: Pick(new[] { 305, 360, 410 }));
            }
            if (Phase == 2 || Enraged) Spikes(3, 1.05, .87);
            nextPattern = Time + (Phase == 2 ? 6.5 : Enraged ? 5.35 : 4.25);
        }

        private Attack MakeRock(int side, double y)
        {
            bool low = Phase == 1 && y == Map.Ports[^1];
            double bottom = Phase == 1 ? Map.Floor : LavaY;
            double ratio = Clamp((bottom - 18 - y) / (bottom - 18 - Map.Ports[0]), 0, 1);
            return new Attack { Kind = Kind.Rock, X = side < 0 ? Map.Left + 11 : Map.Right - 11,
                Y = low ? Map.Floor - 18 : y, Vx = -side * (low ? 235 : 265 + 235 * ratio),
                Ax = -side * (low ? 0 : 110 + 320 * ratio), Vy = low ? 0 : -35, Rolling = low, Height = y };
        }

        private bool MoveRock(Attack rock)
        {
            rock.Vx = Clamp(rock.Vx + rock.Ax * StepSeconds, -820, 820);
            rock.X += rock.Vx * StepSeconds;
            if (!rock.Rolling) { rock.Vy += 1000 * StepSeconds; rock.Y += rock.Vy * StepSeconds; }
            if (Phase == 1 && rock.Y + 18 >= Map.Floor)
            {
                rock.Y = Map.Floor - 18;
                rock.Ax = 0;
                if (rock.Vy > 100) rock.Vy = -Min(520, rock.Vy * .48);
                else { rock.Vy = 0; rock.Rolling = true; }
            }
            return rock.X > Map.Left - 15 && rock.X < Map.Right + 15 && (Phase == 1 || rock.Y + 18 < LavaY);
        }

        private void Rocks()
        {
            Runner aim = Predict(1.35);
            foreach (int side in new[] { -1, 1 })
            {
                double Near(float port)
                {
                    Attack rock = MakeRock(side, port);
                    double best = double.PositiveInfinity;
                    for (int i = 0; i < 360; i++)
                    {
                        if (i % 4 == 0) best = Min(best, Distance(rock.X - aim.X, rock.Y - aim.Y + Body / 2));
                        if (!MoveRock(rock)) break;
                    }
                    return best;
                }
                float y = side == Player.Direction ? Order(Map.Ports, Near, 85)[0] : Pick(Map.Ports[..^2]);
                Schedule(Kind.Rock, 1.05, .9, y: y, side: side);
                if (Enraged) Schedule(Kind.Rock, 1.05, .9, y: Pick(Map.Ports.Where(h => h != y).ToArray()), side: side);
            }
            double last = Phase == 2 ? Arrows(3, 2, 1.4, 120) : 0;
            if (Phase == 2) Spikes(3, 1.15, .85);
            nextPattern = Time + Max(6.2, last + 3.25);
        }

        private void BeginPattern()
        {
            PatternAt = Time;
            if (Phase == 1 && ++patternCount == 3)
            {
                patternCount = 0;
                Current = Pattern.Sweep;
                AimSide = Random01() < .5 ? -1 : 1;
                AimY = Player.Y - Body / 2;
                Tracking = true;
                LockAt = Time + 1.8;
                FireAt = Time + 2.7;
                nextPattern = Time + 5.05;
                return;
            }
            if (Phase == 2 && !waveActive && ++patternCount == 4)
            {
                patternCount = 0;
                waveActive = true;
                ShieldOpen = false;
                Monsters.Clear();
                Current = Pattern.Summon;
                Schedule(Kind.Summon, 1, 1);
                nextPattern = Time + 2.8;
                return;
            }
            if (Phase == 1)
            {
                Current = ArmorPatterns[armorIndex];
                armorIndex = (armorIndex + 1) % ArmorPatterns.Length;
            }
            else
            {
                if (deck.Count == 0)
                {
                    var shuffled = Order(new[] { Pattern.Flood, Pattern.Smash, Pattern.Rocks, Pattern.Spikes });
                    if (shuffled[0] == Current) (shuffled[0], shuffled[1]) = (shuffled[1], shuffled[0]);
                    foreach (Pattern pattern in shuffled) deck.Enqueue(pattern);
                }
                Current = deck.Dequeue();
            }
            switch (Current)
            {
                case Pattern.Smash: Smash(); break;
                case Pattern.Rocks: Rocks(); break;
                case Pattern.Spikes:
                    bool hot = Phase == 2, hard = hot || Enraged;
                    Spikes(hard ? 7 : 5, 1, .64);
                    double last = Arrows(hard ? 4 : 3, 1.55, hot ? 1.45 : hard ? 1.3 : 1.2, hot ? 55 : hard ? 105 : 178);
                    nextPattern = Time + Max(last + 3.25, 1 + (hard ? 6 : 4) * .64 + (hot ? 3.7 : 2.15));
                    break;
                case Pattern.Flood:
                    var lanes = Order(Lanes(Map.Rise));
                    for (int i = 0; i < 7; i++) Schedule(Kind.Arrow, 5.3 + i * 1.36, .9,
                        y: lanes[i % lanes.Count], side: i % 2 == 0 ? -1 : 1);
                    nextPattern = Time + 17.6;
                    break;
            }
        }

        private void UpdateLava()
        {
            if (Current != Pattern.Flood) return;
            double t = Time - PatternAt;
            double fraction = t < 5 ? Clamp((t - 2.5) / 2.5, 0, 1) : Clamp((16.5 - t) / 1.5, 0, 1);
            LavaY = Map.Lava + (Map.Rise - Map.Lava) * fraction;
        }

        private void Spawn(Attack e)
        {
            if (e.Kind == Kind.Plan) { SmashWave(1, false); return; }
            if (e.Kind == Kind.Summon)
            {
                foreach (Vector2 spawn in Map.Spawns)
                {
                    Ledge f = Array.Find(Map.Platforms, p => p.Y == spawn.y && p.Left <= spawn.x && p.Right >= spawn.x);
                    Monsters.Add(new Monster { X = spawn.x, Y = spawn.y, Left = f.Left + 18, Right = f.Right - 18,
                        Alive = true, Direction = Monsters.Count == 1 ? -1 : 1 });
                }
                return;
            }
            switch (e.Kind)
            {
                case Kind.Smash: e.Until = Time + .32; break;
                case Kind.Arrow: e.X = e.Side < 0 ? Map.Left - 20 : Map.Right + 20; e.Vx = -e.Side * 485; break;
                case Kind.Rock: e = MakeRock(e.Side, e.Y); break;
                case Kind.Spike: e.Y = Map.Top + 15; e.Vy = 110; break;
                case Kind.Fire: Fire(e.X, e.Height, false); return;
            }
            hazards.Add(e);
        }

        private void Fire(double x, double height, bool plume)
        {
            hazards.Add(new Attack { Kind = plume ? Kind.Plume : Kind.Fire, X = x, Y = LavaY - 13, At = Time,
                Vy = -Sqrt(2 * 950 * Clamp(height, 100, 430)) });
        }

        private bool Advance(Attack h)
        {
            bool hit, active;
            switch (h.Kind)
            {
                case Kind.Smash:
                    active = Time < h.Until;
                    hit = active && Hit(Player, h.X - 39, h.Y - 23, 78, 23);
                    break;
                case Kind.Sweep:
                    h.X += h.Vx * StepSeconds;
                    active = h.X > Map.Left - 95 && h.X < Map.Right + 95;
                    hit = Hit(Player, h.X - 39, h.Y - 25, 78, 50);
                    if (!hit)
                        for (int i = 0; i < Map.Gems.Length; i++)
                        {
                            Vector2 gem = Map.Gems[i];
                            if ((Broken & (1 << i)) != 0 || Abs(h.X - gem.x) >= 55 || Abs(h.Y - gem.y) >= 41) continue;
                            BreakGem(i);
                            break;
                        }
                    break;
                case Kind.Arrow:
                    h.X += h.Vx * StepSeconds;
                    active = h.X > Map.Left - 65 && h.X < Map.Right + 65;
                    hit = active && Hit(Player, h.X - 23, h.Y - 4, 46, 8);
                    break;
                case Kind.Rock:
                    active = MoveRock(h);
                    if (Phase == 2 && h.Y + 18 >= LavaY)
                        Fire(Clamp(h.X, Map.Left + 25, Map.Right - 25), (LavaY - h.Height) * .82 + 45, true);
                    hit = active && Circle(Player, h.X, h.Y, 18);
                    break;
                case Kind.Spike:
                    h.Vy = Min(515, h.Vy + 850 * StepSeconds);
                    h.Y += h.Vy * StepSeconds;
                    active = h.Y + 33 < LavaY;
                    if (!active && Phase == 2) Fire(h.X, 290, false);
                    hit = active && Hit(Player, h.X - 10, h.Y, 20, 33);
                    break;
                case Kind.Fire:
                case Kind.Plume:
                    h.Vy += 950 * StepSeconds;
                    h.Y += h.Vy * StepSeconds;
                    bool column = h.Kind == Kind.Plume;
                    active = Time - h.At < 3.5 && !(h.Vy > 0 && h.Y + (column ? 23 : 16) >= LavaY);
                    hit = active && (column ? Hit(Player, h.X - 20, h.Y - 12, 40, Max(15, LavaY - h.Y + 12))
                        : Circle(Player, h.X, h.Y, 16));
                    break;
                default: throw new ArgumentOutOfRangeException();
            }
            if (hit) Result = Outcome.Hit;
            return active;
        }

        private void AdvanceAttacks()
        {
            if (Tracking)
            {
                if (Time < LockAt) AimY = Player.Y - Body / 2;
                if (Time >= FireAt)
                {
                    hazards.Add(new Attack { Kind = Kind.Sweep, X = AimSide < 0 ? Map.Left - 40 : Map.Right + 40,
                        Y = AimY, Vx = -AimSide * 675, Side = AimSide });
                    Tracking = false;
                }
            }
            for (int i = 0; i < events.Count;)
            {
                Attack e = events[i];
                if (Time + 1e-7 < e.At) { i++; continue; }
                events.RemoveAt(i);
                Spawn(e);
            }
            // Child projectiles start moving on the following tick.
            for (int i = 0, count = hazards.Count; i < count && Result == Outcome.Playing;)
            {
                if (Advance(hazards[i])) i++;
                else { hazards.RemoveAt(i); count--; }
            }
        }
    }
}
