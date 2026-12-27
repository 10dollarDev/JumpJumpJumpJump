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
    public enum BurgerStagePhase { Working, ExitOpen, Cleared, FailedTimeLimit }
    public enum BurgerSubmission { Ignored, Rejected, Accepted, ExitOpened }

    /// <summary>
    /// Host-side rules. The scene owns detection of grounded ingredient contacts,
    /// the shared character, and replication of state to the room.
    /// </summary>
    public sealed class BurgerStageRules
    {
        public const double TimeLimitSeconds = 84;
        public const int OrderTarget = 5;
        public const int LineupCount = 1 << OrderTarget;

        // Ingredient indices: tomato, lettuce, patty, cheese, onion.
        private static readonly string[][] Recipes =
        {
            new[] { "012", "123", "0124", "1344", "01234" },
            new[] { "034", "124", "1234", "1244", "12344" }
        };
        private readonly ushort[] orders = new ushort[OrderTarget];

        public IReadOnlyList<ushort> Orders { get; }
        public int LineupMask { get; }
        public BurgerStagePhase Phase { get; private set; }
        public ServingSide DepartureSide { get; private set; }
        public ushort Plate { get; private set; }
        public double ElapsedSeconds { get; private set; }
        public int AcceptedOrders { get; private set; }
        public int WrongOrders { get; private set; }
        public bool PassageOpen => Phase == BurgerStagePhase.ExitOpen || Phase == BurgerStagePhase.Cleared;
        public ushort CurrentOrder => AcceptedOrders < OrderTarget
            ? orders[AcceptedOrders] : (ushort)0;

        public BurgerStageRules(int lineupMask)
        {
            if ((uint)lineupMask >= LineupCount)
                throw new ArgumentOutOfRangeException(nameof(lineupMask));

            LineupMask = lineupMask;
            Orders = Array.AsReadOnly(orders);
            for (int i = 0; i < orders.Length; i++)
            {
                // Each bit chooses A (0) or B (1) independently for that order.
                string recipe = Recipes[(lineupMask >> i) & 1][i];
                ushort counts = 0;
                foreach (char ingredient in recipe) counts += (ushort)(1 << (3 * (ingredient - '0')));
                orders[i] = counts;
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

        public static int Count(ushort multiset, int ingredient) => (multiset >> (ingredient * 3)) & 7;

        public bool Collect(int ingredient)
        {
            if (Phase != BurgerStagePhase.Working || (uint)ingredient >= 5 || Count(Plate, ingredient) >= 2)
                return false;
            Plate += (ushort)(1 << (ingredient * 3));
            return true;
        }

        public BurgerSubmission Submit(ServingSide station)
        {
            if (Phase != BurgerStagePhase.Working || station == DepartureSide)
                return BurgerSubmission.Ignored;

            bool correct = Plate == CurrentOrder;
            Plate = 0;
            DepartureSide = station;

            if (!correct)
            {
                WrongOrders++;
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
            Plate = 0;
            ElapsedSeconds = 0;
            AcceptedOrders = 0;
            WrongOrders = 0;
        }
    }
}
