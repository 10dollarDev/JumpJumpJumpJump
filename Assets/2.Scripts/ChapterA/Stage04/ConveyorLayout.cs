namespace JJJJ.ChapterA.StageA04
{
    internal static class ConveyorLayout
    {
        // One slot per recovery box in arrival order, grouped by player count and wave.
        internal static readonly int[][][] RecoverySlots =
        {
            new[]
            {
                new[] { 1, 0, 1, 0, 1, 0 },
                new[] { 0, 1, 0, 1, 0, 1, 0, 1, 0, 1 },
                new[] { 0, 1, 0, 1, 0, 1, 1, 0, 1, 1, 0, 0, 1, 0, 1, 0, 1, 1, 0 },
            },
            new[]
            {
                new[] { 2, 1, 0, 1, 0, 2 },
                new[] { 2, 0, 1, 0, 1, 2, 1, 2, 0, 0 },
                new[] { 0, 1, 2, 1, 0, 0, 2, 0, 1, 2, 0, 1, 2, 0, 1, 2, 1, 2, 0 },
            },
            new[]
            {
                new[] { 0, 3, 1, 2, 3, 2 },
                new[] { 2, 1, 0, 3, 0, 1, 2, 1, 3, 0 },
                new[] { 0, 2, 3, 2, 3, 2, 1, 2, 1, 0, 2, 3, 1, 0, 3, 1, 3, 0, 1 },
            },
        };

        internal static readonly ConveyorWave[] Waves =
        {
            // Arrival is the time at the player center. Short chains follow the previous box's rebound.
            new ConveyorWave(335, 1680,
                new Parcel[]
                {
                    new Parcel(1.50, 62, 67, 0, 0, ParcelKind.Cushioned),
                    new Parcel(2.97, 80, 65, -1),
                    new Parcel(3.18, 48, 65, -1, 0, ParcelKind.Restricted),
                    new Parcel(3.40, 65, 72, 1),
                    new Parcel(5.93, 62, 66, 2),
                    new Parcel(7.37, 94, 70, 3),
                    new Parcel(7.78, 84, 82, -1),
                    new Parcel(9.74, 102, 72, 0),
                    new Parcel(10.16, 89, 84, 1),
                    new Parcel(12.29, 78, 74, -1),
                },
                new JumpTiming[]
                {
                    new JumpTiming(100, 28),
                    new JumpTiming(280, 30),
                    new JumpTiming(632, 26),
                    new JumpTiming(810, 34),
                    new JumpTiming(1098, 37),
                    new JumpTiming(1398, 30),
                },
                new JumpTiming[]
                {
                    new JumpTiming(100, 28),
                    new JumpTiming(280, 30),
                    new JumpTiming(388, 26),
                    new JumpTiming(632, 26),
                    new JumpTiming(810, 34),
                    new JumpTiming(1098, 37),
                    new JumpTiming(1398, 30),
                },
                new int[] {3}),
            new ConveyorWave(365, 1920,
                new Parcel[]
                {
                    new Parcel(1.00, 58, 80, 2, 0, ParcelKind.Cushioned),
                    new Parcel(2.47, 82, 89, -1, 0, ParcelKind.Elastic),
                    new Parcel(2.78, 56, 69, -1, 0, ParcelKind.Restricted),
                    new Parcel(3.07, 96, 83, 0),
                    new Parcel(4.45, 63, 68, 1),
                    new Parcel(5.62, 90, 72, 2),
                    new Parcel(6.03, 80, 82, -1),
                    new Parcel(7.73, 61, 73, 3, 0, ParcelKind.Elastic),
                    new Parcel(8.30, 90, 93, 3),
                    new Parcel(10.25, 84, 83, 0),
                    new Parcel(11.51, 87, 69, 0),
                    new Parcel(11.92, 77, 82, 1),
                    new Parcel(13.69, 61, 82, 3),
                    new Parcel(14.88, 78, 71, -1),
                },
                new JumpTiming[]
                {
                    new JumpTiming(42, 26),
                    new JumpTiming(220, 30),
                    new JumpTiming(456, 26),
                    new JumpTiming(600, 34),
                    new JumpTiming(851, 26),
                    new JumpTiming(1151, 31),
                    new JumpTiming(1301, 33),
                    new JumpTiming(1565, 26),
                    new JumpTiming(1707, 31),
                }),
            new ConveyorWave(395, 2900,
                new Parcel[]
                {
                    new Parcel(1.00, 62, 72, 0, 0, ParcelKind.Cushioned),
                    new Parcel(2.11, 72, 80, 2, 0, ParcelKind.Cushioned),
                    new Parcel(3.26, 89, 74, 2, 0, ParcelKind.Cushioned),
                    new Parcel(3.47, 42, 64, -1, 0, ParcelKind.Restricted),
                    new Parcel(3.64, 51, 86, 3),
                    new Parcel(5.24, 91, 73, 1),
                    new Parcel(5.64, 84, 85, 0),
                    new Parcel(7.41, 72, 73, 3, 0, ParcelKind.Elastic),
                    new Parcel(7.99, 96, 99, 2),
                    new Parcel(8.41, 83, 68, -1),
                    new Parcel(10.92, 83, 74, 3, 0, ParcelKind.Elastic),
                    new Parcel(11.60, 67, 70, 0),
                    new Parcel(12.01, 57, 84, 1),
                    new Parcel(14.55, 91, 73, 3, 0, ParcelKind.Cushioned),
                    new Parcel(14.74, 46, 57, -1, 0, ParcelKind.Restricted),
                    new Parcel(14.93, 53, 83, 0),
                    new Parcel(16.60, 88, 79, 1, 0, ParcelKind.Elastic),
                    new Parcel(16.94, 53, 64, -1, 0, ParcelKind.Restricted),
                    new Parcel(17.26, 81, 78, 2),
                    new Parcel(18.73, 91, 91, 3),
                    new Parcel(20.13, 107, 72, 0, 0, ParcelKind.Cushioned),
                    new Parcel(20.32, 50, 59, -1, 0, ParcelKind.Restricted),
                    new Parcel(20.50, 72, 88, 1),
                    new Parcel(20.71, 42, 58, -1, 0, ParcelKind.Restricted),
                    new Parcel(20.92, 59, 83, 0),
                    new Parcel(21.12, 38, 58, -1, 0, ParcelKind.Restricted),
                    new Parcel(21.32, 52, 72, -1),
                },
                new JumpTiming[]
                {
                    new JumpTiming(42, 26),
                    new JumpTiming(174, 28),
                    new JumpTiming(311, 34),
                    new JumpTiming(555, 35),
                    new JumpTiming(810, 28),
                    new JumpTiming(1236, 31),
                    new JumpTiming(1673, 34),
                    new JumpTiming(1925, 34),
                    new JumpTiming(2178, 34),
                    new JumpTiming(2341, 39),
                }),
        };
    }
}
