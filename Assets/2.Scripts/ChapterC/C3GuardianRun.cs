using System;
using System.Collections.Generic;
using UnityEngine;
using static System.Math;

namespace JumpJumpJumpJump.ChapterC
{
    // Authoritative, fixed-step combat. Coordinates use the draft's downward Y axis and player feet.
    internal sealed partial class C3GuardianRun
    {
        internal const double StepSeconds = 1d / 60;
        private const double Half = 13, Body = 30, Gravity = 1650, JumpVelocity = 670, Radius = 15;
        internal enum Outcome : byte { Playing, Transition, Hit, Lava, Cleared }
        internal enum Pattern : byte { Ready, Smash, Rocks, Spikes, Sweep, Flood, Summon, Break }

        internal readonly struct Ledge
        {
            public readonly double Left, Right, Y;
            public readonly bool StopLeft, StopRight;
            public double Center => (Left + Right) / 2;
            public Ledge(double left, double right, double y, bool west, bool east)
            { Left = left; Right = right; Y = y; StopLeft = west; StopRight = east; }
        }

        internal sealed class Arena
        {
            public Vector2 Start;
            public Ledge[] Platforms;
            public Vector2[] Gems, Pickups, Spawns;
            public float[] Ports, Columns, Spikes;
            public double Left, Right, Top, Floor, Lava, Rise;
        }

        internal struct Runner
        {
            public double X, Y, Vy;
            internal ChapterCJumpHold Hold;
            public int Direction;
            public bool Grounded, AirJump;
        }

        internal sealed class Monster
        {
            public double X, Y, Left, Right;
            public int Direction;
            public bool Alive;
        }

        internal readonly Arena[] Rooms;
        internal readonly int[] Remaining = new int[4];
        private readonly int[] capacity = new int[4];
        internal Runner Player;
        internal Arena Map => Rooms[Phase - 1];
        internal int Phase { get; private set; }
        internal int Tick { get; private set; }
        internal double Time { get; private set; }
        internal Outcome Result { get; private set; }
        internal int Broken { get; private set; }
        internal int Damage { get; private set; }
        internal int Recoveries { get; private set; }
        internal int Stomps { get; private set; }
        internal bool ShieldOpen { get; private set; }
        internal double LavaY { get; private set; }
        internal double SpikeAt { get; private set; }
        internal double TransitionAt { get; private set; }
        internal readonly List<Monster> Monsters = new(3);
        internal double[] ReadyAt { get; private set; }
        private readonly double speed;
        private double lastJump, nextPattern;
        private int patternCount;
        internal int SpecialIn => waveActive ? 0 : (Phase == 1 ? 3 : 4) - patternCount;
        private double transitionX, transitionY;
        private bool waveActive;
        internal bool CanJump => Result == Outcome.Playing && (Player.Grounded || Player.AirJump)
            && Time - lastJump > .12 && Remaining[0] + Remaining[1] + Remaining[2] + Remaining[3] > 0;

        internal C3GuardianRun(Arena[] rooms, int players, double runSpeed, uint seed)
        {
            Rooms = rooms;
            speed = runSpeed;
            randomState = seed;
            for (int i = 0; i < 4; i++) capacity[i] = JumpPermissionManager.GetStartingCapacity(players, i);
            EnterRoom(1);
        }

        private void EnterRoom(int phase)
        {
            Phase = phase;
            Player.Hold.Reset();
            Player = new Runner { Hold = Player.Hold, X = Map.Start.x, Y = Map.Start.y, Direction = 1, Grounded = true };
            lastJump = -100;
            Array.Copy(capacity, Remaining, 4);
            ReadyAt = new double[Map.Pickups.Length];
            Broken = patternCount = armorIndex = 0;
            ShieldOpen = waveActive = false;
            Monsters.Clear();
            deck.Clear();
            events.Clear();
            hazards.Clear();
            Tracking = false;
            SpikeAt = double.PositiveInfinity;
            LavaY = phase == 1 ? Map.Floor : Map.Lava;
            nextPattern = Time + 2.4;
        }

        internal void ReleaseJump(int slot) => Player.Hold.Release(slot, ref Player.Vy);
        internal void CancelJumpHold() => Player.Hold.Reset();

        internal bool Jump(int slot)
        {
            if ((uint)slot >= 4 || Remaining[slot] == 0 || !CanJump) return false;
            Remaining[slot]--;
            Player.Vy = -JumpVelocity;
            Player.Hold.Begin(slot);
            Player.Grounded = false;
            Player.AirJump = true;
            lastJump = Time;
            return true;
        }

        private void Recover()
        {
            for (int i = 0; i < 4; i++)
                if (Remaining[i] < capacity[i])
                {
                    Array.Copy(capacity, Remaining, 4);
                    Recoveries++;
                    return;
                }
        }

        private void BreakGem(int index)
        {
            Broken |= 1 << index;
            Damage++;
            Recover();
            if (Phase == 1)
            {
                if (Damage == 2) SpikeAt = Time + 1.25;
                if (Broken != (1 << Map.Gems.Length) - 1) return;
                Result = Outcome.Transition;
                TransitionAt = PatternAt = Time;
                Current = Pattern.Break;
                transitionX = Player.X;
                transitionY = Player.Y;
                events.Clear();
                hazards.Clear();
                Tracking = false;
            }
            else
            {
                waveActive = ShieldOpen = false;
                patternCount = 0;
                Monsters.Clear();
                if (Broken == (1 << Map.Gems.Length) - 1) Result = Outcome.Cleared;
            }
        }

        private static bool Hit(Runner p, double x, double y, double w, double h)
            => p.X - Half < x + w && p.X + Half > x && p.Y - Body < y + h && p.Y > y;

        private static bool Circle(Runner p, double x, double y, double r)
        {
            double dx = x - Clamp(x, p.X - Half, p.X + Half), dy = y - Clamp(y, p.Y - Body, p.Y);
            return dx * dx + dy * dy < r * r;
        }

        private static void Turn(ref Runner p, ref double x, double left, double right, double tolerance)
        {
            if (x > p.X && p.X + Half <= left + tolerance && x + Half >= left)
            { x = left - Half; p.Direction = -1; }
            else if (x < p.X && p.X - Half >= right - tolerance && x - Half <= right)
            { x = right + Half; p.Direction = 1; }
        }

        private int Move(ref Runner p)
        {
            double x = p.X + p.Direction * speed * StepSeconds;
            if (x < Map.Left + Half) { x = Map.Left + Half; p.Direction = 1; }
            else if (x > Map.Right - Half) { x = Map.Right - Half; p.Direction = -1; }
            foreach (Ledge f in Map.Platforms)
            {
                if (p.Y <= f.Y - 32 || p.Y - Body >= f.Y + 2) continue;
                int before = p.Direction;
                if (f.StopLeft) Turn(ref p, ref x, f.Left, f.Left, 2);
                if (before == p.Direction && f.StopRight) Turn(ref p, ref x, f.Right, f.Right, 2);
                if (before != p.Direction) break;
            }
            double oldY = p.Y;
            p.X = x;
            p.Hold.Step(ref p.Vy, StepSeconds);
            p.Vy += Gravity * StepSeconds;
            p.Y += p.Vy * StepSeconds;
            p.Grounded = false;
            double landing = double.PositiveInfinity;
            int stomp = -1;
            if (p.Vy >= 0)
            {
                foreach (Ledge f in Map.Platforms)
                    if (oldY <= f.Y + .05 && p.Y >= f.Y && x + Half > f.Left && x - Half < f.Right)
                        landing = Min(landing, f.Y);
                if (Phase == 1 && oldY <= Map.Floor && p.Y >= Map.Floor) landing = Min(landing, Map.Floor);
            }
            // Crystals are targets, not terrain. Only an exposed blue crystal accepts a downward stomp.
            if (Phase == 2 && ShieldOpen && p.Vy >= 0)
            {
                for (int i = 0; i < Map.Gems.Length; i++)
                {
                    Vector2 g = Map.Gems[i];
                    if ((Broken & (1 << i)) != 0 || Abs(x - g.x) >= Half + Radius) continue;
                    double top = g.y - Radius;
                    if (oldY <= top + .05 && p.Y >= top && top < landing) { landing = top; stomp = i; }
                }
            }
            if (double.IsFinite(landing)) p.Hold.Reset();
            if (stomp >= 0) { p.Y = landing; p.Vy = -320; p.AirJump = true; }
            else if (double.IsFinite(landing)) { p.Y = landing; p.Vy = 0; p.Grounded = true; p.AirJump = false; }
            return stomp;
        }

        private Runner Predict(double seconds)
        {
            Runner p = Player;
            for (int i = 0; i < Round(seconds * 60, MidpointRounding.AwayFromZero); i++)
            {
                Move(ref p);
                if (p.Y - Body < Map.Top + 18 || Phase == 2 && p.Y >= LavaY) break;
            }
            return p;
        }

        private void CheckRoom()
        {
            if (Player.Y - Body < Map.Top + 18) Result = Outcome.Hit;
            if (Phase == 2 && Player.Y >= LavaY) Result = Outcome.Lava;
            if (Phase == 1 && Time >= SpikeAt)
                foreach (float x in Map.Spikes)
                    if (Hit(Player, x - 20, Map.Floor - 28, 40, 28)) Result = Outcome.Hit;
            for (int i = 0; i < ReadyAt.Length; i++)
            {
                Vector2 r = Map.Pickups[i];
                if (Time < ReadyAt[i] || r.y >= LavaY || !Circle(Player, r.x, r.y, 16)) continue;
                int before = Recoveries;
                Recover();
                if (Recoveries != before) ReadyAt[i] = Time + 7.5;
            }
        }

        private void Patrol(Runner old)
        {
            if (Monsters.Count == 0) return;
            bool survived = false;
            foreach (Monster monster in Monsters)
            {
                if (!monster.Alive) continue;
                monster.X += monster.Direction * 52 * StepSeconds;
                if (monster.X < monster.Left) { monster.X = monster.Left; monster.Direction = 1; }
                if (monster.X > monster.Right) { monster.X = monster.Right; monster.Direction = -1; }
                if (monster.Y >= LavaY) { survived = true; continue; }
                double top = monster.Y - 23;
                if (old.Y <= top + 1 && Player.Y >= top && old.Vy >= -10 && Abs(Player.X - monster.X) < Half + 16)
                {
                    monster.Alive = false;
                    Stomps++;
                    Player.Hold.Reset();
                    Player.Y = top; Player.Vy = -270; Player.Grounded = false; Player.AirJump = true;
                    continue;
                }
                if (Hit(Player, monster.X - 15, top, 30, 23)) Result = Outcome.Hit;
                survived = true;
            }
            if (waveActive && !survived) ShieldOpen = true;
        }

        internal void Step()
        {
            if (Result is Outcome.Hit or Outcome.Lava or Outcome.Cleared) return;
            Tick++;
            Time += StepSeconds;
            if (Result == Outcome.Transition)
            {
                double t = Time - TransitionAt;
                if (t < 1.45)
                {
                    double k = t / 1.45;
                    Player.X = transitionX + (Rooms[1].Start.x - transitionX) * k;
                    Player.Y = transitionY + (Rooms[0].Platforms[^2].Y - transitionY) * k - Sin(PI * k) * 55;
                }
                if (t >= 2.65 && Phase == 1) EnterRoom(2);
                if (t >= 4.1) { Result = Outcome.Playing; Current = Pattern.Ready; nextPattern = Time + 2; }
                return;
            }
            if (Phase == 2) UpdateLava();
            if (Time + 1e-7 >= nextPattern) BeginPattern();
            Runner previous = Player;
            int gem = Move(ref Player);
            CheckRoom();
            if (Result != Outcome.Playing) return;
            Patrol(previous);
            if (Result != Outcome.Playing) return;
            if (Phase == 2 && ShieldOpen && gem >= 0) BreakGem(gem);
            if (Result == Outcome.Playing) AdvanceAttacks();
        }
    }
}
