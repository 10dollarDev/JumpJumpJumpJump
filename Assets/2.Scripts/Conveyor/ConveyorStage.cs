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
        public const int MaxHold = 21;
        private const double JumpVelocity = 460, Gravity = 1270, HeldGravity = 650;
        private static readonly double[] Bounce = { 233, 140, 410, 170 };

        private readonly int[] capacity, rights;
        private readonly int[][] colors;
        private ParcelResult[] results;
        private int hold, handled;
        private bool stompChain;
        private readonly int totalTicks;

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

        public event Action<Stomp> ParcelStomped;
        public event Action<Stomp> ParcelRejected;
        public event Action<int> TeamRefilled;

        public static int WaveCount => ConveyorLayout.Waves.Length;
        public static int SortableParcelCount { get; } = CountSortableParcels();
        private ConveyorWave Layout => ConveyorLayout.Waves[Wave];
        public int Players => rights.Length;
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

        public ConveyorStage(int players, int startWave = 0, int? seed = null)
            : this(players, startWave, seed, null) { }

        internal ConveyorStage(int players, int startWave, int? seed, int[][] assignedColors)
        {
            if (players < 2 || players > 4) throw new ArgumentOutOfRangeException(nameof(players));
            if (startWave < 0 || startWave >= WaveCount) throw new ArgumentOutOfRangeException(nameof(startWave));
            Wave = startWave;
            for (int wave = startWave; wave < WaveCount; wave++)
                totalTicks += ConveyorLayout.Waves[wave].Length;
            capacity = new int[players];
            for (int i = 0; i < players; i++) capacity[i] = 4 / players + (i < 4 % players ? 1 : 0);
            rights = (int[])capacity.Clone();
            results = new ParcelResult[Layout.Boxes.Length];
            colors = assignedColors ?? GenerateColors(seed.HasValue ? new Random(seed.Value) : new Random());
        }

        public int GetRights(int slot) => rights[slot];
        public Parcel GetParcel(int index) => Layout.Boxes[index];
        public ParcelResult GetResult(int index) => results[index];
        public int GetColor(int index) => colors[Wave][index];
        public double ParcelX(int index) => Center + Speed * (GetParcel(index).Arrival - Frame * TickSeconds);
        public void ReleaseJumpHold() => hold = 0;

        public IReadOnlyList<GuideJump> Guide(int wave, bool alternate = false)
        {
            if (wave < 0 || wave >= WaveCount) throw new ArgumentOutOfRangeException(nameof(wave));
            return PlanGuide(wave, colors[wave], alternate) ??
                throw new InvalidOperationException("No guide for wave " + (wave + 1));
        }

        public bool Advance(int slot = -1, int heldTicks = MaxHold)
        {
            if (Failed || Cleared) return false;
            bool gap = handled == ParcelCount;
            bool jumped = TryJump(slot, heldTicks);
            double nextY = Math.Max(0, Y + VerticalSpeed * TickSeconds);
            double nextV = nextY == 0 ? 0 : VerticalSpeed -
                (hold > 0 && VerticalSpeed > 0 ? HeldGravity : Gravity) * TickSeconds;
            hold = Math.Max(0, hold - 1);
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
                hold = 0;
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
                    bool refill = color >= 0 && rights[color] < capacity[color];
                    if (refill) rights[color]++;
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
                Array.Copy(capacity, rights, Players);
                BadgeTaken = true;
                TeamRefilled?.Invoke(Wave);
            }

            if (ElapsedTicks >= totalTicks)
            {
                Cleared = Wave == WaveCount - 1;
                Failed = !Cleared;
            }
            else if (Frame >= Layout.Length && Wave < WaveCount - 1 && BadgeTaken && X == Center)
            {
                Wave++;
                Frame = handled = 0;
                BadgeTaken = false;
                results = new ParcelResult[Layout.Boxes.Length];
            }
            return jumped;
        }

        private bool TryJump(int slot, int heldTicks)
        {
            if (slot < 0 || slot >= Players || rights[slot] == 0 || !CanJump) return false;
            rights[slot]--;
            VerticalSpeed = JumpVelocity;
            hold = Math.Max(1, Math.Min(MaxHold, heldTicks));
            return true;
        }

        private int[][] GenerateColors(Random random)
        {
            var result = new int[WaveCount][];
            for (int wave = 0; wave < WaveCount; wave++)
            {
                Parcel[] boxes = ConveyorLayout.Waves[wave].Boxes;
                var candidates = new int[boxes.Length];
                bool accepted = false;
                int offset = random.Next(Players);
                for (int attempt = 0; attempt < 24 + Players && !accepted; attempt++)
                {
                    for (int i = 0; i < boxes.Length; i++)
                    {
                        int role = boxes[i].RecoveryRole;
                        candidates[i] = role < 0 ? -1 : attempt < 24 ? random.Next(Players) :
                            (role + offset + attempt - 24) % Players;
                    }
                    accepted = PlanGuide(wave, candidates, false) != null &&
                        (ConveyorLayout.Waves[wave].Alternate == null || PlanGuide(wave, candidates, true) != null);
                }
                if (!accepted) throw new InvalidOperationException("No playable color layout for wave " + (wave + 1));
                result[wave] = candidates;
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
            return Assign(0, capacity, -1) ? guide : null;

            bool Assign(int index, int[] remaining, int last)
            {
                if (index == timings.Length) return true;
                var available = (int[])remaining.Clone();
                foreach (int slot in recoveries[index])
                {
                    if (available[slot] == capacity[slot]) return false;
                    available[slot]++;
                }
                int key = index;
                foreach (int count in available) key = key * 3 + count;
                if (blocked.Contains(key)) return false;

                List<int> upcoming = null;
                for (int i = index + 1; i < recoveries.Length; i++)
                    if (recoveries[i].Count > 0) { upcoming = recoveries[i]; break; }
                var slots = new List<int>();
                for (int slot = 0; slot < Players; slot++)
                    if (available[slot] > 0 && AllowedGuideSlot(wave, index, slot, assigned, alternate)) slots.Add(slot);
                slots.Sort((a, b) =>
                {
                    int order = (upcoming?.Contains(b) ?? false).CompareTo(upcoming?.Contains(a) ?? false);
                    if (order == 0) order = (a == last).CompareTo(b == last);
                    if (order == 0) order = available[b].CompareTo(available[a]);
                    return order == 0 ? a.CompareTo(b) : order;
                });
                foreach (int slot in slots)
                {
                    available[slot]--;
                    guide[index] = new GuideJump(timings[index], slot);
                    if (Assign(index + 1, available, slot)) return true;
                    available[slot]++;
                }
                blocked.Add(key);
                return false;
            }
        }

        private static bool AllowedGuideSlot(int wave, int index, int slot, int[] colors, bool alternate)
        {
            if (wave == 1 && index <= 2) return (slot == colors[1]) != (index == 1);
            if (wave != 2) return true;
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
