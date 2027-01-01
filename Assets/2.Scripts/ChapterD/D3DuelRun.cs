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
        public int BossHp, Hearts, Round, Players, Cursor, Offender;
        private int sequence;
        public bool Defense;
        public const double Limit = 4;
        public int Move => Round % 4 == 0 ? 2 : Round % 2 == 0 ? 1 : 0;
        public int Length => 4 + Move;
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
            var run = new D3DuelRun { BossHp = 100, Hearts = 3, Round = 1, Players = players, Started = now };
            run.Deal(random);
            return run;
        }

        private void Deal(Random random)
        {
            Error = Failure.None;
            Offender = -1;
            Cursor = 0;
            sequence = 0;
            int available = (1 << Players) - 1;
            for (int i = 0; i < Length; i++)
            {
                if (available == 0) available = ((1 << Players) - 1) & ~(1 << Slot(i-1));
                int slot = random.Next(Players);
                if (Round == 1 && !Defense) slot = (Players - i) % Players;
                while ((available & (1 << slot)) == 0) slot = (slot + 1) % Players;
                sequence |= slot << (2 * i);
                available &= ~(1 << slot);
            }
        }

        // An input can only resolve the command. Damage is committed once at contact.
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
                    else if (++Cursor < Length) return true;
                    State = Phase.Windup;
                    break;
                case Phase.Windup:
                    if (elapsed < Charge + Travel) return false;
                    if (Failed) Hearts--;
                    else if (!Defense) BossHp = Math.Max(0, BossHp - Damage);
                    State = Phase.Impact;
                    break;
                case Phase.Impact:
                    if (elapsed < Freeze + .95) return false;
                    if (Hearts == 0) State = Phase.Lost;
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
