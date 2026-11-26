using System;
using System.Collections.Generic;

namespace JJJJ.ChapterA.StageA02
{
    [Flags]
    public enum BurgerIngredients : byte
    {
        None = 0,
        Tomato = 1,
        Lettuce = 2,
        Patty = 4,
        Cheese = 8,
        Onion = 16,
        All = Tomato | Lettuce | Patty | Cheese | Onion
    }

    public enum ServingSide { Left, Right }
    public enum BurgerStagePhase { Working, ExitOpen, Cleared, FailedOrderLimit, FailedTimeLimit }
    public enum BurgerSubmission { Ignored, Rejected, Accepted, ExitOpened }

    /// <summary>
    /// Host-side rules. The scene owns detection of grounded ingredient contacts,
    /// the shared character, and replication of state to the room.
    /// </summary>
    public sealed class BurgerStageRules
    {
        public const double TimeLimitSeconds = 105;
        public const int OrderTarget = 5;
        public const int AllowedWrongOrders = 2;

        // Each entry is a mask of excluded ingredients. Order within a burger does not matter.
        private static readonly byte[] Exclusions = { 1, 2, 3, 4, 6, 9, 10, 12, 16, 17, 18, 24 };
        private readonly BurgerIngredients[] orders = new BurgerIngredients[OrderTarget];

        public IReadOnlyList<BurgerIngredients> Orders { get; }
        public BurgerStagePhase Phase { get; private set; }
        public ServingSide DepartureSide { get; private set; }
        public BurgerIngredients Plate { get; private set; }
        public double ElapsedSeconds { get; private set; }
        public int AcceptedOrders { get; private set; }
        public int WrongOrders { get; private set; }
        public bool PassageOpen => Phase == BurgerStagePhase.ExitOpen || Phase == BurgerStagePhase.Cleared;
        public BurgerIngredients CurrentOrder => AcceptedOrders < OrderTarget
            ? orders[AcceptedOrders] : BurgerIngredients.None;

        public BurgerStageRules(Random random)
        {
            if (random == null) throw new ArgumentNullException(nameof(random));
            Orders = Array.AsReadOnly(orders);
            StartShift(random);
        }

        public void StartShift(Random random)
        {
            if (random == null) throw new ArgumentNullException(nameof(random));
            var candidates = (byte[])Exclusions.Clone();
            for (int i = 0; i < orders.Length; i++)
            {
                int selected = random.Next(i, candidates.Length);
                byte excluded = candidates[selected];
                candidates[selected] = candidates[i];
                candidates[i] = excluded;
                orders[i] = BurgerIngredients.All & ~(BurgerIngredients)excluded;
            }
            ResetAttempt();
        }

        public void AdvanceTime(double seconds)
        {
            if (Phase != BurgerStagePhase.Working) return;
            if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0)
                throw new ArgumentOutOfRangeException(nameof(seconds));

            ElapsedSeconds = Math.Min(ElapsedSeconds + seconds, TimeLimitSeconds);
            if (ElapsedSeconds >= TimeLimitSeconds)
                Phase = BurgerStagePhase.FailedTimeLimit;
        }

        public bool Collect(BurgerIngredients ingredient)
        {
            int bit = (int)ingredient;
            if (Phase != BurgerStagePhase.Working || bit == 0 ||
                (bit & (bit - 1)) != 0 || (ingredient & BurgerIngredients.All) != ingredient ||
                (Plate & ingredient) != 0)
                return false;

            Plate |= ingredient;
            return true;
        }

        public BurgerSubmission Submit(ServingSide station)
        {
            if (Phase != BurgerStagePhase.Working || station == DepartureSide)
                return BurgerSubmission.Ignored;

            bool correct = Plate == CurrentOrder;
            Plate = BurgerIngredients.None;
            DepartureSide = station;

            if (!correct)
            {
                WrongOrders++;
                if (WrongOrders > AllowedWrongOrders)
                    Phase = BurgerStagePhase.FailedOrderLimit;
                return BurgerSubmission.Rejected;
            }

            AcceptedOrders++;
            if (AcceptedOrders < OrderTarget) return BurgerSubmission.Accepted;

            Phase = BurgerStagePhase.ExitOpen;
            return BurgerSubmission.ExitOpened;
        }

        public bool RestartAfterFall()
        {
            if (Phase != BurgerStagePhase.Working) return false;
            ResetAttempt();
            return true;
        }

        public bool ReachExit()
        {
            if (Phase != BurgerStagePhase.ExitOpen) return false;
            Phase = BurgerStagePhase.Cleared;
            return true;
        }

        private void ResetAttempt()
        {
            Phase = BurgerStagePhase.Working;
            DepartureSide = ServingSide.Left;
            Plate = BurgerIngredients.None;
            ElapsedSeconds = 0;
            AcceptedOrders = 0;
            WrongOrders = 0;
        }
    }
}
