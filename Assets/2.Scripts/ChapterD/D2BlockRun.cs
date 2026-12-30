using System;
using System.Collections.Generic;

namespace JumpJumpJumpJump.ChapterD
{
    internal sealed class D2BlockRun
    {
        internal const int Width = 8, Height = 10;
        internal const int DangerRows = 2;
        internal const double ClearDuration = .5;
        internal enum Phase : byte { Aim, Fall, Clear, Won, Lost }

        internal sealed class Shape
        {
            internal readonly int Width, Height;
            internal readonly (int x, int y)[] Cells;

            internal Shape(params string[] rows)
            {
                Width = rows[0].Length;
                Height = rows.Length;
                var cells = new List<(int, int)>();
                for (int y = 0; y < Height; y++)
                    for (int x = 0; x < Width; x++)
                        if (rows[y][x] == '#') cells.Add((x, y));
                Cells = cells.ToArray();
            }

            internal int LeftAt(int column) => Math.Min(column, D2BlockRun.Width - Width);

            // Mark the lowest occupied cell aligned with the arrow, including at the right wall.
            internal (int x, int y) AnchorAt(int column)
            {
                int x = column - LeftAt(column);
                for (int i = Cells.Length - 1; i >= 0; i--)
                    if (Cells[i].x == x) return Cells[i];
                throw new InvalidOperationException("A block cannot have an empty column.");
            }
        }

        // Zero is an empty hand or cell. Each orientation is a separate piece.
        internal static readonly Shape[] Shapes = {
            null, new("#"), new("##"), new("#","#"),
            new("###"), new("#","#","#"), new("##","##"),
            new("#.","##"), new(".#","##"), new("##","#."), new("##",".#"),
            new("###",".#."), new(".#.","###"), new("#.","#.","##"),
            new(".#",".#","##"), new("##.",".##"), new(".##","##."), new("####")
        };
        private static readonly byte[][] Pools = {
            new byte[] { 1,2,3,2,3,2,3,2,3 },
            new byte[] { 4,5,6,7,8,9,10 },
            new byte[] { 11,12,13,14,15,16,17 }
        };

        private readonly Random random;
        private readonly List<byte>[] bags = { new(), new(), new() };
        private readonly List<int> hardRecipients = new();
        private int batch;
        internal readonly byte[] Grid = new byte[Width * Height];
        internal readonly byte[] Hand = new byte[4];
        internal readonly int Players, Goal;
        internal readonly double Step, Limit;
        internal int StartColumn, Lines, Owner, Piece, X, Y, ClearMask;
        internal bool Automatic;
        internal Phase State;
        internal double Elapsed;
        private double Steps => Math.Min(Elapsed, Limit) / Step + 1e-9;
        internal int Column => State == Phase.Aim
            ? (StartColumn + (int)Steps) % Width : StartColumn;
        internal double Remaining => Math.Max(0, Limit - Elapsed);
        internal double StepProgress => Steps - Math.Floor(Steps);
        internal bool Urgent => State == Phase.Aim && Remaining <= 2;
        internal double FallDuration => .14 + .014 * (Y + Shapes[Piece].Height);
        // Warn one row before a stack enters the marked danger zone.
        internal bool High => Array.FindIndex(Grid, 0, Width * (DangerRows + 1), value => value != 0) >= 0;

        internal D2BlockRun(int count, int goal, double step, double limit, Random rng)
        {
            Players = count;
            Goal = goal;
            Step = step;
            Limit = limit;
            random = rng;
            if (rng != null) Deal(); // Clients receive the host's deal.
        }

        private byte Draw(int tier)
        {
            var bag = bags[tier];
            if (bag.Count == 0) bag.AddRange(Pools[tier]);
            int index = random.Next(bag.Count);
            // Avoid a repeat when the middle bag is replenished mid-deal.
            if (tier == 1)
                for (int i = 1; i < bag.Count && Array.IndexOf(Hand, bag[index]) >= 0; i++)
                    index = (index + 1) % bag.Count;
            byte piece = bag[index];
            bag.RemoveAt(index);
            return piece;
        }

        private void Deal()
        {
            Hand[0] = Draw(0);
            // Four players alternate easy/easy/medium/medium and easy/medium/medium/hard.
            // Smaller groups get a hard piece every third (3P) or fourth (2P) deal.
            bool hard = ++batch % (6 - Players) == 0;
            for (int i = 1; i < Players; i++)
            {
                if (hard && i == Players - 1) Hand[i] = Draw(2);
                else if (i == 3)
                {
                    // Bonus domino: use the opposite orientation when one is already held.
                    Hand[i] = Hand[0] switch { 2 => 3, 3 => 2, _ => (byte)random.Next(2, 4) };
                }
                else Hand[i] = Draw(1);
            }
            for (int i = Players - (hard ? 2 : 1); i > 0; i--)
            {
                int j = random.Next(i + 1);
                (Hand[i], Hand[j]) = (Hand[j], Hand[i]);
            }
            // Randomize the hard slot without assigning it twice before everyone gets one.
            if (hard)
            {
                if (hardRecipients.Count == 0)
                    for (int i = 0; i < Players; i++) hardRecipients.Add(i);
                int pick = random.Next(hardRecipients.Count);
                int recipient = hardRecipients[pick];
                hardRecipients.RemoveAt(pick);
                (Hand[recipient], Hand[Players - 1]) = (Hand[Players - 1], Hand[recipient]);
            }
        }

        private bool Fits(Shape shape, int left, int top)
        {
            foreach (var cell in shape.Cells)
            {
                int row = top + cell.y;
                if (row >= Height || (row >= 0 && Grid[row * Width + left + cell.x] != 0)) return false;
            }
            return true;
        }

        private void Change(Phase phase)
        {
            State = phase;
            Elapsed = 0;
        }

        // One authoritative decision per input window, including expiry on the same tick.
        internal bool Advance(double age, int slot = -1)
        {
            Elapsed = Math.Max(0, age);
            switch (State)
            {
                case Phase.Aim:
                    bool timeout = Elapsed >= Limit;
                    if (timeout)
                    {
                        int available = 0;
                        for (int i = 0; i < Players; i++)
                            if (Hand[i] != 0 && random.Next(++available) == 0) slot = i;
                    }
                    if (slot < 0 || slot >= Players || Hand[slot] == 0) return false;
                    Automatic = timeout;
                    Owner = slot;
                    Piece = Hand[slot];
                    Hand[slot] = 0;
                    Shape shape = Shapes[Piece];
                    StartColumn = Column;
                    X = shape.LeftAt(StartColumn);
                    Y = -shape.Height;
                    while (Fits(shape, X, Y + 1)) Y++;
                    Change(Phase.Fall);
                    return true;
                case Phase.Fall:
                    if (Elapsed < FallDuration) return false;
                    if (Y < 0) { Change(Phase.Lost); return true; }
                    foreach (var cell in Shapes[Piece].Cells)
                        Grid[(Y + cell.y) * Width + X + cell.x] = (byte)(Owner + 1);
                    for (int row = 0; row < Height; row++)
                        if (Array.IndexOf(Grid, (byte)0, row * Width, Width) < 0) ClearMask |= 1 << row;
                    if (ClearMask != 0) Change(Phase.Clear);
                    else Next();
                    return true;
                case Phase.Clear:
                    if (Elapsed < ClearDuration) return false;
                    int write = Height;
                    for (int row = Height - 1; row >= 0; row--)
                    {
                        if ((ClearMask & (1 << row)) != 0) { Lines++; continue; }
                        Array.Copy(Grid, row * Width, Grid, --write * Width, Width);
                    }
                    Array.Clear(Grid, 0, write * Width);
                    ClearMask = 0;
                    if (Lines >= Goal) Change(Phase.Won);
                    else Next();
                    return true;
                default:
                    return false;
            }
        }

        private void Next()
        {
            if (Array.FindIndex(Hand, piece => piece != 0) < 0) Deal();
            StartColumn = (StartColumn + 1) % Width;
            Change(Phase.Aim);
        }
    }
}
