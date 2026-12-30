using System;
using System.Collections.Generic;

namespace JJJJ.ChapterA.StageA04
{
    public enum ParcelKind { Standard, Cushioned, Elastic, Restricted }
    public enum ParcelResult { Pending, Stomped, Passed, Rejected }

    public readonly struct Parcel
    {
        public readonly double Arrival, Top, Width, Base;
        public readonly int RecoveryRole;
        public readonly ParcelKind Kind;

        public Parcel(double arrival, double top, double width, int recoveryRole, double shelfBase = 0,
            ParcelKind kind = ParcelKind.Standard)
        {
            Arrival = arrival; Top = top; Width = width; RecoveryRole = recoveryRole;
            Base = shelfBase; Kind = kind;
        }
    }

    internal readonly struct JumpTiming
    {
        public readonly int Frame, Hold;
        public JumpTiming(int frame, int hold) { Frame = frame; Hold = hold; }
    }

    public readonly struct GuideJump
    {
        public readonly int Frame, Slot, Hold;
        internal GuideJump(JumpTiming timing, int slot)
        { Frame = timing.Frame; Slot = slot; Hold = timing.Hold; }
    }

    internal sealed class ConveyorWave
    {
        internal readonly double Speed;
        internal readonly int Length;
        internal readonly Parcel[] Boxes;
        internal readonly JumpTiming[] Main, Alternate;
        internal readonly int[] Skipped;

        internal ConveyorWave(double speed, int length, Parcel[] boxes, JumpTiming[] main,
            JumpTiming[] alternate = null, int[] skipped = null)
        { Speed = speed; Length = length; Boxes = boxes; Main = main; Alternate = alternate; Skipped = skipped; }
    }

    public readonly struct Stomp
    {
        public readonly int Wave, Index, Color;
        public readonly double X;
        public readonly bool Refilled;

        internal Stomp(int wave, int index, double x, int color, bool refilled)
        { Wave = wave; Index = index; X = x; Color = color; Refilled = refilled; }
    }

    public sealed class ConveyorStage
    {
        public const double TickSeconds = 1.0 / 120, Center = 430, ExitLine = 142, PlayerHalf = 19;
        // The runner measures heights in pixels; its camera shows 5.3 units versus 10 in 1-1.
        private const float JumpUnits = 53f;
        private const double ReboundGravity = 1270;
        private readonly PlayerJump jump;
        private readonly double jumpGravity;
        private JumpHold hold;
        private bool manualJump;
        private static readonly double[] Bounce = { 233, 140, 410, 170 };

        private JumpPermissionManager.JumpBalances balances;
        internal JumpPermissionManager.JumpBalances Balances => balances;
        private readonly int[][] colors;
        private ParcelResult[] results;
        private int handled;
        private bool stompChain;
        private readonly int totalTicks;
        private readonly int[] approach = new int[WaveCount];

        public int Wave { get; private set; }
        public int Frame { get; private set; }
        public int ElapsedTicks { get; private set; }
        public int Score { get; private set; }
        public int Faults { get; private set; }
        public double X { get; private set; } = Center;
        public double Y { get; private set; }
        public double VerticalSpeed { get; private set; }
        public bool Pushing { get; private set; }
        public bool BadgeTaken { get; private set; }
        public bool Failed { get; private set; }
        public bool Cleared { get; private set; }
        public bool PerfectClear => Cleared && Score == SortableParcelCount;

        public event Action<Stomp> ParcelStomped;
        public event Action<Stomp> ParcelRejected;
        public event Action<int> TeamRefilled;
        public event Action TeamRecoveryGranted;

        public static int WaveCount => ConveyorLayout.Waves.Length;
        public static int SortableParcelCount { get; } = CountSortableParcels();
        private ConveyorWave Layout => ConveyorLayout.Waves[Wave];
        public int Players => balances.PlayerCount;
        public int ParcelCount => results.Length;
        public bool CanJump => !Failed && !Cleared &&
            (stompChain || (handled < ParcelCount && (Y <= 0 || VerticalSpeed > 0)));
        public double Speed => Layout.Speed;
        public bool BadgeVisible => Wave < WaveCount - 1 && handled == ParcelCount && !BadgeTaken;
        public double BadgeX => Math.Max(Center + 12, Center + 210 - (Frame - (Layout.Length - 150)) * 2.1);
        public int RemainingTicks => Math.Max(0, totalTicks - ElapsedTicks);

        private static int CountSortableParcels()
        {
            int total = 0;
            foreach (var wave in ConveyorLayout.Waves)
            foreach (var parcel in wave.Boxes)
                if (parcel.Kind != ParcelKind.Restricted) total++;
            return total;
        }

        public ConveyorStage(int players, PlayerJump settings, double gravityY, double rightEdge)
        {
            const int startWave = 0;
            jump = settings;
            jumpGravity = Math.Abs(gravityY) * settings.BaseGravityScale * JumpUnits;
            hold = new JumpHold(settings);
            if (players < 2 || players > 4) throw new ArgumentOutOfRangeException(nameof(players));
            Wave = startWave;
            // Include the approach in the clock and keep each original wave's local timings.
            for (int wave = startWave; wave < WaveCount; wave++)
            {
                var pattern = ConveyorLayout.Waves[wave];
                double lead = 0;
                foreach (var box in pattern.Boxes)
                    lead = Math.Max(lead, (rightEdge + box.Width * .5 - Center) / pattern.Speed - box.Arrival);
                approach[wave] = (int)Math.Ceiling(lead / TickSeconds);
                totalTicks += pattern.Length + approach[wave];
            }
            Frame = -approach[Wave];
            balances = JumpPermissionManager.GetStartingBalances(players);
            results = new ParcelResult[Layout.Boxes.Length];
            colors = BuildFixedColors();
        }

        public Parcel GetParcel(int index) => Layout.Boxes[index];
        public ParcelResult GetResult(int index) => results[index];
        public int GetColor(int index) => colors[Wave][index];
        public double ParcelX(int index) => Center + Speed * (GetParcel(index).Arrival - Frame * TickSeconds);
        public void CancelJumpHold() => hold.Reset();

        public void ReleaseJumpHold(int slot)
        {
            if (!hold.IsHeldBy(slot)) return;
            float speed = (float)VerticalSpeed;
            hold.Release(slot, ref speed);
            VerticalSpeed = speed;
        }

        public IReadOnlyList<GuideJump> Guide(int wave, bool alternate = false)
        {
            if (wave < 0 || wave >= WaveCount) throw new ArgumentOutOfRangeException(nameof(wave));
            return PlanGuide(wave, colors[wave], alternate) ??
                throw new InvalidOperationException("No guide for wave " + (wave + 1));
        }

        public bool Advance(int slot = -1)
        {
            if (Failed || Cleared) return false;
            bool gap = handled == ParcelCount;
            bool jumped = TryJump(slot);
            float speed = (float)VerticalSpeed;
            hold.Step(ref speed, (float)TickSeconds, jump.JumpHoldAcceleration * JumpUnits);
            double gravity = manualJump
                ? jumpGravity * (speed < 0 ? jump.FallGravityMultiplier : 1)
                : ReboundGravity;
            double nextV = speed - gravity * TickSeconds;
            double nextY = Math.Max(0, Y + nextV * TickSeconds);
            if (nextY == 0)
            {
                nextV = 0;
                manualJump = false;
            }
            double previousX = X;
            if (gap && Wave < WaveCount - 1) X = Math.Min(Center, X + 225 * TickSeconds);
            Pushing = false;
            int landing = -1;
            double impactTime = double.PositiveInfinity;
            double impactX = 0;

            // Compare contacts along this tick before applying a bounce or push.
            for (int i = 0; i < ParcelCount; i++)
            {
                if (results[i] != ParcelResult.Pending) continue;
                Parcel box = GetParcel(i);
                double x = ParcelX(i), nextX = x - Speed * TickSeconds, half = box.Width / 2;
                if (nextY < Y && Y >= box.Top && nextY <= box.Top)
                {
                    double fraction = (Y - box.Top) / (Y - nextY);
                    double contact = x + (nextX - x) * fraction;
                    if (fraction < impactTime && Math.Abs(X - contact) <= half + PlayerHalf - 4)
                    {
                        landing = i;
                        impactTime = fraction;
                        impactX = contact;
                        continue;
                    }
                }

                double startGap = x - half - (previousX + PlayerHalf);
                double endGap = nextX - half - (X + PlayerHalf);
                if (box.Base == 0 && endGap < 0 && startGap >= -.1 && nextX + half > previousX - PlayerHalf)
                {
                    double fraction = Math.Max(0, startGap) / (Math.Max(0, startGap) - endGap);
                    double sideY = Y + (nextY - Y) * fraction;
                    if (fraction < impactTime && sideY < box.Top - .1)
                    {
                        landing = -1;
                        impactTime = fraction;
                        impactX = nextX - half - PlayerHalf;
                    }
                }
            }

            if (landing >= 0)
            {
                Parcel box = GetParcel(landing);
                nextY = box.Top;
                nextV = Bounce[(int)box.Kind];
                manualJump = false;
                hold.Reset();
                handled++;
                if (box.Kind == ParcelKind.Restricted)
                {
                    results[landing] = ParcelResult.Rejected;
                    Faults++;
                    X -= Wave == WaveCount - 1 ? 100 : 76;
                    ParcelRejected?.Invoke(new Stomp(Wave, landing, impactX, -1, false));
                }
                else
                {
                    results[landing] = ParcelResult.Stomped;
                    stompChain = true;
                    Score++;
                    int color = GetColor(landing);
                    bool refill = balances.TryRefill(color);
                    ParcelStomped?.Invoke(new Stomp(Wave, landing, impactX, color, refill));
                }
            }
            else if (impactTime < double.PositiveInfinity)
            {
                X = impactX;
                Pushing = true;
            }

            for (int i = 0; i < ParcelCount; i++)
            {
                if (results[i] != ParcelResult.Pending || ParcelX(i) - Speed * TickSeconds +
                    GetParcel(i).Width / 2 >= X - PlayerHalf) continue;
                results[i] = ParcelResult.Passed;
                handled++;
            }
            Y = nextY;
            if (Y == 0) stompChain = false;
            VerticalSpeed = nextV;
            Frame++;
            ElapsedTicks++;
            if (X - PlayerHalf <= ExitLine)
            {
                Failed = true;
                return jumped;
            }
            if (BadgeVisible && BadgeX >= X - 35 && BadgeX <= X + 40 && Y <= 48)
            {
                bool recovered = balances.RefillAll();
                BadgeTaken = true;
                TeamRefilled?.Invoke(Wave);
                if (recovered) TeamRecoveryGranted?.Invoke();
            }

            if (ElapsedTicks >= totalTicks)
            {
                // Exit-line failure has priority, even on the last tick.
                Cleared = true;
            }
            else if (Frame >= Layout.Length && Wave < WaveCount - 1 && BadgeTaken && X == Center)
            {
                Wave++;
                Frame = -approach[Wave];
                handled = 0;
                BadgeTaken = false;
                results = new ParcelResult[Layout.Boxes.Length];
            }
            return jumped;
        }

        private bool TryJump(int slot)
        {
            if (!CanJump || !balances.TrySpend(slot)) return false;
            manualJump = true;
            VerticalSpeed = jump.JumpVelocity * JumpUnits;
            hold.Begin(slot);
            return true;
        }

        private int[][] BuildFixedColors()
        {
            var result = new int[WaveCount][];
            for (int wave = 0; wave < WaveCount; wave++)
            {
                Parcel[] boxes = ConveyorLayout.Waves[wave].Boxes;
                int[] slots = ConveyorLayout.RecoverySlots[Players - 2][wave];
                var assigned = new int[boxes.Length];
                int nextSlot = 0;
                for (int i = 0; i < boxes.Length; i++)
                    assigned[i] = boxes[i].RecoveryRole < 0 ? -1 : slots[nextSlot++];
                result[wave] = assigned;
            }
            return result;
        }

        private GuideJump[] PlanGuide(int wave, int[] assigned, bool alternate)
        {
            ConveyorWave data = ConveyorLayout.Waves[wave];
            JumpTiming[] timings = alternate ? data.Alternate : data.Main;
            if (timings == null) return null;
            var recoveries = new List<int>[timings.Length];
            for (int i = 0; i < recoveries.Length; i++) recoveries[i] = new List<int>();
            for (int i = 0; i < assigned.Length; i++)
            {
                if (assigned[i] < 0 || (alternate && Array.IndexOf(data.Skipped, i) >= 0)) continue;
                int hit = (int)Math.Floor(data.Boxes[i].Arrival / TickSeconds);
                int next = Array.FindIndex(timings, timing => timing.Frame > hit);
                if (next >= 0) recoveries[next].Add(assigned[i]);
            }
            var guide = new GuideJump[timings.Length];
            var blocked = new HashSet<int>();
            return Assign(0, JumpPermissionManager.GetStartingBalances(Players), -1) ? guide : null;

            bool Assign(int index, JumpPermissionManager.JumpBalances remaining, int last)
            {
                if (index == timings.Length) return true;
                var available = remaining;
                foreach (int slot in recoveries[index])
                    available.TryRefill(slot); // Continuous rebounds can collect several marks between jumps.
                int key = index;
                for (int slot = 0; slot < Players; slot++) key = key * 3 + available.Get(slot);
                if (blocked.Contains(key)) return false;

                List<int> upcoming = null;
                for (int i = index + 1; i < recoveries.Length; i++)
                    if (recoveries[i].Count > 0) { upcoming = recoveries[i]; break; }
                var slots = new List<int>();
                for (int slot = 0; slot < Players; slot++)
                    if (available.Get(slot) > 0 && AllowedGuideSlot(wave, index, slot, assigned, alternate)) slots.Add(slot);
                slots.Sort((a, b) =>
                {
                    int order = (upcoming?.Contains(b) ?? false).CompareTo(upcoming?.Contains(a) ?? false);
                    if (order == 0) order = (a == last).CompareTo(b == last);
                    if (order == 0) order = available.Get(b).CompareTo(available.Get(a));
                    return order == 0 ? a.CompareTo(b) : order;
                });
                foreach (int slot in slots)
                {
                    var next = available;
                    if (!next.TrySpend(slot)) continue;
                    guide[index] = new GuideJump(timings[index], slot);
                    if (Assign(index + 1, next, slot)) return true;
                }
                blocked.Add(key);
                return false;
            }
        }

        private static bool AllowedGuideSlot(int wave, int index, int slot, int[] colors, bool alternate)
        {
            if (wave != 0) return true;
            switch (index)
            {
                case 0: return slot == colors[0];
                case 1: return slot == colors[3];
                case 2: return slot != colors[3];
                case 3: return (slot == colors[3]) != alternate;
                default: return true;
            }
        }
    }
}
