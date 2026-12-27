using JumpJumpJumpJump.Networking;
using System;
using System.Collections.Generic;
using UnityEngine;
using static System.Math;
namespace JumpJumpJumpJump.ChapterC
{
    // Authoritative, fixed-step combat. Coordinates use the draft's downward Y axis and player feet.
    internal sealed partial class C3GuardianRun
    {
        internal static double StepSeconds => UnityEngine.Time.fixedDeltaTime;
        private const double Half = 13, Body = 30, Radius = 15;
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
            public int Direction;
            public bool Grounded;
        }

        internal sealed class Monster
        {
            public double X, Y, Left, Right;
            public int Direction;
            public bool Alive;
        }

        internal readonly Arena[] Rooms;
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
        private double nextPattern;
        private int patternCount;
        internal int SpecialIn => waveActive ? 0 : (Phase == 1 ? 3 : 4) - patternCount;
        private double transitionX, transitionY;
        private bool waveActive;
        internal CoursePhysics Actor;
        internal C3GuardianLayout Layout;
        internal bool CanJump => Result == Outcome.Playing && Time >= nextJump;
        private double nextJump;
        internal void AcceptedJump() => nextJump = Time + .12;
        internal C3GuardianRun(Arena[] rooms, double runSpeed, uint seed)
        {
            Rooms = rooms;
            speed = runSpeed;
            randomState = seed;
            EnterRoom(1);
        }

        private void EnterRoom(int phase)
        {
            Phase = phase;
            Player = new Runner { X = Map.Start.x, Y = Map.Start.y, Direction = 1, Grounded = true };
            if (Actor != null)
            {
                StartCourse();
                Recover();
            }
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

        private static bool Circle(Runner p, double x, double y, double radius)
        {
            double dx = x - Clamp(x, p.X - Half, p.X + Half);
            double dy = y - Clamp(y, p.Y - Body, p.Y);
            return dx * dx + dy * dy < radius * radius;
        }

        private void Recover()
        {
            if (Actor.Permissions.RecoverMissing(-1)) Recoveries++;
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
                Actor.Travel(1, 0);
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
        internal void StartCourse()
        {
            Layout.armor.root.SetActive(Phase == 1);
            Layout.core.root.SetActive(Phase == 2);
            Actor.Resume();
            Actor.Place(Layout.World(Player.X, Player.Y));
            nextJump = Time;
            if (Phase == 2) Actor.Travel(1, 0);
        }

        private int ObservePlayer(Runner previous)
        {
            Vector2 feet = Layout.transform.InverseTransformPoint(Actor.Feet);
            Player.X = feet.x;
            Player.Y = -feet.y;
            Player.Vy = -Actor.Body.linearVelocityY / C3GuardianLayout.Unit;
            Player.Direction = Actor.Direction;
            Player.Grounded = Actor.Grounded;
            double oldY = previous.Y, x = Player.X;
            int stomp = -1;
            double landing = double.PositiveInfinity;
            if (Phase == 2 && ShieldOpen && Player.Vy >= 0)
            {
                for (int i = 0; i < Map.Gems.Length; i++)
                {
                    Vector2 g = Map.Gems[i];
                    if ((Broken & (1 << i)) != 0 || Abs(x - g.x) >= Half + Radius) continue;
                    double top = g.y - Radius;
                    if (oldY <= top + .05 && Player.Y >= top && top < landing) { landing = top; stomp = i; }
                }
            }
            if (stomp >= 0) Actor.Jump.Bounce(Actor.Jump.JumpVelocity);
            return stomp;
        }
        // Targeting extrapolates the current heading only. Physics owns the actual trajectory.
        private Runner Predict(double seconds)
        {
            var aim = Player;
            aim.X = Clamp(aim.X + aim.Direction * speed * seconds, Map.Left, Map.Right);
            return aim;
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
                if (Time < ReadyAt[i] || r.y >= LavaY) continue;
                bool touching = Circle(Player, r.x, r.y, 16);
                if (!JumpPermissionPickup.TryCollect(Actor.Permissions, touching, null)) continue;
                Recoveries++;
                ReadyAt[i] = Time + 7.5;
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
                    Actor.Jump.Bounce(Actor.Jump.JumpVelocity);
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
                if (Phase == 1) Actor.Guide(Layout.World(Player.X, Player.Y));
                if (t >= 2.65 && Phase == 1) EnterRoom(2);
                if (t >= 4.1)
                {
                    Actor.Travel(1);
                    Result = Outcome.Playing; Current = Pattern.Ready; nextPattern = Time + 2;
                }
                return;
            }
            if (Phase == 2) UpdateLava();
            if (Time + 1e-7 >= nextPattern) BeginPattern();
            Runner previous = Player;
            int gem = ObservePlayer(previous);
            CheckRoom();
            if (Result != Outcome.Playing) return;
            Patrol(previous);
            if (Result != Outcome.Playing) return;
            if (Phase == 2 && ShieldOpen && gem >= 0) BreakGem(gem);
            if (Result == Outcome.Playing) AdvanceAttacks();
        }
    }
}