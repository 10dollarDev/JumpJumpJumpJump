using System;

namespace JumpJumpJumpJump.ChapterD
{
    // Entire authoritative duel state. Each command occupies two bits in sequence.
    public struct D3DuelRun
    {
        public enum Phase { Ready, Input, Windup, Impact, Won, Lost }
        public enum Failure { None, WrongPlayer, Timeout }
        public Phase State;
        public Failure Error;
        public double Started;
        public int BossHp, Round, Players, Cursor, Offender;
        private int sequence, doubleMask;
        public bool Defense;
        public const int MaxBossHp = 100;
        public const double Limit = 4;
        public int Move => Round % 4 == 0 ? 2 : Round % 2 == 0 ? 1 : 0;
        // One attack and its defense share a difficulty. Cap the row at six visible tokens.
        private int Difficulty => Math.Min(Round, 5);
        public int TokenCount => 4 + (Difficulty - 1) / 2;
        public bool NeedsDouble(int index) => (doubleMask & (1 << index)) != 0;
        public int Damage => 14 + 10 * Move;
        public bool Failed => Error != Failure.None;
        public bool BossActs => Defense || Failed;
        public bool Finished => State == Phase.Won || State == Phase.Lost;
        public double Charge => Move == 0 ? .24 : Move == 1 ? .44 : .76;
        public double Travel => Move == 0 ? .21 : Move == 1 ? .38 : .31;
        public double Freeze => .07 + .04 * Move;
        public int Slot(int index) => (sequence >> (2 * index)) & 3;

        public static D3DuelRun Begin(int players, double now, Random random)
        {
            if (players < 2 || players > 4) throw new ArgumentOutOfRangeException(nameof(players));
            var run = new D3DuelRun { BossHp = MaxBossHp, Round = 1, Players = players, Started = now };
            run.Deal(random);
            return run;
        }

        private void Deal(Random random)
        {
            Error = Failure.None;
            Offender = -1;
            Cursor = 0;
            sequence = doubleMask = 0;
            // Deal every color once per bag. Keep adjacent tokens distinct so only ×2 means repeat.
            Span<int> bag = stackalloc int[4];
            Span<int> counts = stackalloc int[4];
            counts.Clear();
            for (int i = 0; i < TokenCount; i++)
            {
                int j = i % Players;
                if (j == 0)
                {
                    for (int k = 0; k < Players; k++) bag[k] = (Players - k) % Players;
                    if (Round != 1 || Defense)
                    {
                        for (int k = Players-1; k > 0; k--)
                        {
                            int pick = random.Next(k+1);
                            (bag[k], bag[pick]) = (bag[pick], bag[k]);
                        }
                    }
                    if (i > 0 && bag[0] == Slot(i-1))
                        (bag[0], bag[1]) = (bag[1], bag[0]);
                }
                int slot = bag[j];
                sequence |= slot << (2 * i);
                counts[slot]++;
            }

            // Prefer players with fewer presses and give each at most one double per turn.
            for (int n = 0; n < Difficulty / 2; n++)
            {
                int pick = random.Next(TokenCount);
                for (int i = 0; i < TokenCount; i++)
                    if (counts[Slot(i)] < counts[Slot(pick)]) pick = i;
                doubleMask |= 1 << pick;
                counts[Slot(pick)] = int.MaxValue;
            }
        }

        // The host consumes a double's outer ring on the first press. The cursor stays put.
        public bool Step(double now, Random random, int slot = -1)
        {
            double elapsed = now - Started;
            switch (State)
            {
                case Phase.Ready:
                    if (elapsed < 1) return false;
                    State = Phase.Input;
                    break;
                case Phase.Input:
                    if (now >= Started + Limit) Error = Failure.Timeout;
                    else if (slot < 0 || slot >= Players) return false;
                    else if (slot != Slot(Cursor))
                    {
                        Error = Failure.WrongPlayer;
                        Offender = slot;
                    }
                    else if (NeedsDouble(Cursor))
                    {
                        doubleMask &= ~(1 << Cursor);
                        return true;
                    }
                    else if (++Cursor < TokenCount) return true;
                    State = Phase.Windup;
                    break;
                case Phase.Windup:
                    if (elapsed < Charge + Travel) return false;
                    if (!BossActs) BossHp = Math.Max(0, BossHp - Damage);
                    State = Phase.Impact;
                    break;
                case Phase.Impact:
                    if (elapsed < Freeze + .95) return false;
                    if (Failed) State = Phase.Lost;
                    else if (BossHp == 0) State = Phase.Won;
                    else
                    {
                        if (Defense) Round++;
                        Defense = !Defense;
                        Deal(random);
                        State = Phase.Input;
                    }
                    break;
                default: return false;
            }
            Started = now;
            return true;
        }
    }
}
