using System;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    // The playtest coordinates use pixels with Y increasing downwards. Keep them here
    // so the preview's distances and timings also drive the Unity course.
    public sealed class C1CliffRun
    {
        public const float TickSeconds = 1f / 120f;
        public const float StartX = 6100f, MeetX = 5600f, YardY = 610f, GoalX = 1550f;
        public const float PitLeft = 5144f, PitRight = 5280f, ApproachY = 674f, DropLip = 3640f;
        public const float SpringX = 3040f, TunnelY = 788f, SpringRoofLeft = 3039f, SpringRoofRight = 3095f, SpringRoofBottom = 709f;
        public const float BendLeft = 2608f, BendRight = 2728f, BendY = 640f, WestWall = 2460f;
        public const float SlabLeft = 2705f, SlabRight = 2840f, SlabX = 2772f, SlabY = 565f;
        public const float CrestLeft = 2932f, CrestY = 490f, EastWall = 3705f;
        public const float ArrowY = 410f, ArrowPlate = 2480f, ArrowPort = 1918f, FirstLip = 2340f, SecondLip = 2090f;
        public const float GearRadius = 47f, GearY = 655f, GearLeft = 3180f, GearRight = 3435f;
        private const float Speed = 160f, Rate = Speed / 190f, JumpSpeed = 497f * Rate, Gravity = 1236f * Rate * Rate;
        private const float HalfWidth = 11f, BodyHeight = 34f, Lead = 80f;
        public const float RockWarning = .45f;
        private const float RockGravity = 990f, RockSpeed = 145f;

        public enum Surface { Air, Yard, Approach, GearDeck, Tunnel, BendLeft, BendRight, Crest, ArrowStart, ArrowMiddle, Gate, PitCover, BendCover, Slab }
        public enum RockPhase { Held, Warning, Falling, Rolling, OffEdge }
        public readonly struct Floor
        {
            public readonly Surface Surface;
            public readonly float Left, Right, Y;
            public Floor(Surface surface, float left, float right, float y) => (Surface, Left, Right, Y) = (surface, left, right, y);
        }

        public readonly struct Rock
        {
            public readonly float Chute, Edge, Y, Drop, Radius;
            public readonly int Direction, Leg;
            public Rock(float chute, float edge, int direction, int leg, float y, float drop, float radius) =>
                (Chute, Edge, Direction, Leg, Y, Drop, Radius) = (chute, edge, direction, leg, y, drop, radius);
        }

        public readonly struct RockPose
        {
            public readonly Vector2 Center;
            public readonly float Angle;
            public readonly RockPhase Phase;
            public RockPose(Vector2 center, float angle, RockPhase phase) => (Center, Angle, Phase) = (center, angle, phase);
        }

        public readonly struct Refill
        {
            public readonly float X, Y;
            public readonly int Leg;
            public readonly JumpPlayerColor Color;
            public Refill(float x, float y, int leg, JumpPlayerColor color) => (X, Y, Leg, Color) = (x, y, leg, color);
        }

        public static readonly Floor[] Floors =
        {
            new(Surface.Yard, PitRight, StartX + 60, YardY),
            new(Surface.Approach, DropLip, PitLeft, ApproachY),
            new(Surface.GearDeck, 3096, 3520, ApproachY),
            new(Surface.Tunnel, 2710, DropLip + 7, TunnelY),
            new(Surface.BendLeft, 2449, BendLeft, BendY),
            new(Surface.BendRight, BendRight, 2865, BendY),
            new(Surface.Crest, CrestLeft, EastWall + 17, CrestY),
            new(Surface.ArrowStart, FirstLip, 2843, ArrowY),
            new(Surface.ArrowMiddle, SecondLip, 2222, ArrowY),
            new(Surface.Gate, GoalX - 126, 1974, ArrowY)
        };
        private static readonly Floor PitCover = new(Surface.PitCover, PitLeft, PitRight, YardY);
        private static readonly Floor BendCover = new(Surface.BendCover, BendLeft, BendRight, BendY);
        private static readonly Floor SlabFloor = new(Surface.Slab, SlabLeft, SlabRight, SlabY);

        public static readonly Rock[] Rocks =
        {
            new(4265, PitLeft, -1, 0, ApproachY, 165, 29),
            new(3615, CrestLeft, 1, 4, CrestY, 158, 27)
        };
        public static readonly Refill[] Refills =
        {
            new(4700, ApproachY, 0, JumpPlayerColor.Red),
            new(4175, ApproachY, 0, JumpPlayerColor.Blue),
            new(2585, BendY, 2, JumpPlayerColor.Yellow),
            new(3620, CrestY, 4, JumpPlayerColor.Green),
            new(2650, ArrowY, 6, JumpPlayerColor.Blue),
            new(2160, ArrowY, 6, JumpPlayerColor.Red)
        };

        private static readonly string[] Lines =
        {
            "유적 입구가 저 위에 있어. 예전에는 여기까지 수레도 올라왔지.",
            "이 바닥이 어디까지 멀쩡했더라…",
            "아까 내가 건너왔다고 했나? 그건 옛날 얘기지.",
            "옛날 문지기는 여길 내려다보면서 혼잣말을 했대.",
            "저 아래 장치는 바닥 닦을 때도 쓰고 그랬어.",
            "여기 난간은 누가 떼어 갔더라?",
            "이쪽 바닥은 내가 새로 깔았는데.",
            "괜찮아. 지난번에도 이쯤까지는 멀쩡했어.",
            "절벽 바람이 오늘은 좀 얌전하네.",
            "저 벽 너머에 돌판을 연결해 둔 게 있어.",
            "이 복도는 조용해서 말소리가 잘 울려.",
            "아, 저 구멍들은 공기구멍이었나?",
            "옛날 문지기는 보통 끝까지 보고서 문을 열었지.",
            "…아, 딱 저기까지였지.",
            "여기 바닥이 언제까지 버텼더라…",
            "수로 위쪽에 바위를 쌓아 둔 데가 있었어.",
            "…그래, 딱 저 위였지.",
            "이 위엔 예전에 돌을 옮기는 길이 있었어.",
            "이런, 아직 돌이 남아 있었네.",
            "…그래, 저게 아직 튀긴 하더라.",
            "…이쪽이 원래 올라가는 길이었어.",
            "이 정도 기울기는 괜찮지.",
            "위에도 길이 하나 더 남아 있어.",
            "…아, 이 소리였지.",
            "다 지나가고 나면 조용해.",
            "말 좀 끝까지 들어!"
        };
        private const int LastPage = 12;

        public sealed class Runner
        {
            public float X { get; internal set; }
            public float Y { get; internal set; } = YardY;
            public int Direction { get; internal set; } = -1;
            public int Leg { get; internal set; }
            public Surface Ground { get; internal set; } = Surface.Yard;
            internal float Velocity;
            internal bool Sprung, Boosted;
            internal int DodgedRocks;
        }

        public Runner Player { get; } = new() { X = StartX };
        public Runner Goblin { get; } = new() { X = MeetX - 59 };
        public int PlayerCount { get; }
        public int Tick { get; private set; }
        public float Time => Tick * TickSeconds;
        public float PitAt { get; private set; } = -1;
        public float BendAt { get; private set; } = -1;
        public float TiltAt { get; private set; } = -1;
        public float ArrowAt { get; private set; } = -1;
        public float GetRockStart(int i) => rockStarts[i];
        public int Collected { get; private set; }
        public bool Failed { get; private set; }
        public bool Cleared { get; private set; }
        public bool CanJump => IsJumpPossible(Player);
        public int DialogueId
        {
            get
            {
                if (!met) return -1;
                if (Time < barkUntil) return 25;
                int cue = Cue();
                return cue >= 0 && (seenCues & (1 << cue)) == 0 ? cue : page;
            }
        }

        private readonly int[] rights = new int[4];
        private readonly float[] rockStarts = { -1, -1 };
        private int page, seenCues;
        private float lastInput = -10, barkUntil;
        private bool met;

        public C1CliffRun(int playerCount)
        {
            PlayerCount = playerCount;
            for (int i = 0; i < rights.Length; i++)
                rights[i] = JumpPermissionManager.GetStartingCapacity(playerCount, i);
        }

        public int GetRights(int slot) => rights[slot];
        public static string GetLine(int id) => id >= 0 && id < Lines.Length ? Lines[id] : null;
        public static Vector3 World(float x, float y) => new((x - GoalX) * .025f, (YardY - y) * .025f, 0);
        public static Vector3 AvatarPosition(float x, float y) => World(x, y) + Vector3.up * .31f;
        private static bool SpringWindow(Runner a) => a.Sprung && !a.Boosted && a.Ground == Surface.Air && a.X <= 2979 && a.X >= 2924;
        private static bool IsJumpPossible(Runner a) => a.Ground != Surface.Air || SpringWindow(a);

        public bool PressJump(int slot)
        {
            if (Failed || Cleared || slot < 0 || slot >= PlayerCount) return false;
            if (met)
            {
                int cue = Cue();
                if (cue >= 0) seenCues |= 1 << cue;
                if (Time - lastInput < .4f) barkUntil = Time + 1.1f;
                page = Mathf.Min(page + 1, LastPage);
            }
            lastInput = Time;
            if (rights[slot] == 0 || !Jump(Player)) return false;
            rights[slot]--;
            return true;
        }

        private int Cue()
        {
            float x = Player.X;
            if (Player.Leg == 0 && x > PitLeft && x <= PitRight + 46) return 13;
            if (Player.Leg == 0 && x > PitRight && x < PitRight + 285) return 14;
            for (int i = 0; i < Rocks.Length; i++)
            {
                Rock r = Rocks[i];
                if (Player.Leg != r.Leg || Player.Direction != r.Direction) continue;
                RockPose rock = GetRockPose(i, Time, rockStarts[i]);
                float ahead = (rock.Center.x - x) * r.Direction;
                if (rock.Phase == RockPhase.Rolling && ahead is >= 52 and <= 139) return 16 + i * 2;
                if (rock.Phase == RockPhase.Warning && ahead > 0) return 15 + i * 2;
            }
            if (Player.Leg == 1 && SpringWindow(Player)) return 19;
            if (Player.Leg == 3 && Player.Ground != Surface.Slab && x >= BendLeft - 29 && x <= BendLeft + 12) return 20;
            if (Player.Ground == Surface.Slab && x >= SlabRight - 29) return 21;
            if (Player.Leg == 5 && x is >= 2925 and <= 2962) return 22;
            if (Player.Leg == 6 && x >= FirstLip - 14 && x <= FirstLip + 37) return 23;
            if (Player.Leg == 6 && x >= SecondLip - 13 && x <= SecondLip + 37) return 24;
            return -1;
        }

        public void Step()
        {
            if (Failed || Cleared) return;
            Tick++;
            if (PitAt < 0 && met && Goblin.X <= PitRight + 62) PitAt = Time;
            for (int i = 0; i < Rocks.Length; i++)
            {
                Rock r = Rocks[i];
                float distance = (r.Chute - Player.X) * r.Direction;
                if (rockStarts[i] < 0 && Player.Leg == r.Leg && Player.Direction == r.Direction && distance is > 0 and < 500)
                    rockStarts[i] = Time;
            }
            Move(Player, Speed);
            if (Player.X <= MeetX) met = true;
            if (met)
            {
                JumpGoblin();
                float lead = (Goblin.X - Player.X) * Goblin.Direction;
                float speed = Goblin.Direction == Player.Direction && Goblin.Leg == Player.Leg
                    ? Speed + Mathf.Clamp((Lead - lead) * 1.08f, -20f, 24f) : Speed;
                Move(Goblin, speed);
            }
            for (int i = 0; i < Refills.Length; i++)
            {
                Refill r = Refills[i];
                if ((Collected & (1 << i)) != 0 || Player.Leg != r.Leg ||
                    Mathf.Abs(Player.X - r.X) >= 18 || Mathf.Abs(Player.Y - r.Y) >= 29) continue;
                Collected |= 1 << i;
                int slot = (int)JumpPermissionManager.ResolveRecoveryColor(r.Color, PlayerCount);
                rights[slot] = Mathf.Min(rights[slot] + 1, JumpPermissionManager.GetStartingCapacity(PlayerCount, slot));
            }
            if (ArrowAt < 0 && (OnArrowPlate(Goblin) || OnArrowPlate(Player))) ArrowAt = Time;
            CheckOutcome();
        }

        private static bool OnArrowPlate(Runner a) => a.Leg == 6 && a.Ground == Surface.ArrowStart && Mathf.Abs(a.X - ArrowPlate) < 19;

        private static bool Jump(Runner a)
        {
            if (!IsJumpPossible(a)) return false;
            if (a.Ground == Surface.Air) a.Boosted = true;
            a.Ground = Surface.Air;
            a.Velocity = -JumpSpeed;
            return true;
        }

        private void JumpGoblin()
        {
            Runner a = Goblin;
            if ((a.Leg == 0 && a.Ground == Surface.Yard && a.X <= PitRight + 23) ||
                (a.Leg == 1 && SpringWindow(a) && a.X <= 2970) ||
                (a.Leg == 3 && a.Ground == Surface.BendLeft && a.X >= 2604) ||
                (a.Ground == Surface.Slab && a.X >= 2823) ||
                (a.Leg == 5 && a.Ground == Surface.Crest && a.X <= 2948) ||
                (a.Leg == 6 && a.Ground == Surface.ArrowStart && a.X <= FirstLip + 20) ||
                (a.Leg == 6 && a.Ground == Surface.ArrowMiddle && a.X <= SecondLip + 19))
                Jump(a);

            for (int i = 0; i < Rocks.Length; i++)
            {
                Rock r = Rocks[i];
                if (a.Leg != r.Leg || a.Direction != r.Direction || (a.DodgedRocks & (1 << i)) != 0) continue;
                RockPose rock = GetRockPose(i, Time, rockStarts[i]);
                float ahead = (rock.Center.x - a.X) * a.Direction;
                if (rock.Phase == RockPhase.Rolling && ahead is >= 50 and <= 116 && Jump(a))
                    a.DodgedRocks |= 1 << i;
            }
        }

        public static float SlabAngle(float time, float at) => at < 0 ? 0 : -.245f * Mathf.SmoothStep(0, 1, (time - at) / (.78f / Rate));
        private float SurfaceHeight(Floor floor, float x) => floor.Surface == Surface.Slab
            ? SlabY + Mathf.Tan(SlabAngle(Time, TiltAt)) * (x - SlabX) : floor.Y;

        private void Move(Runner a, float speed)
        {
            float oldX = a.X, oldY = a.Y, next = a.X + a.Direction * speed * TickSeconds;
            if (a.Leg == 2 && oldX >= WestWall && next <= WestWall && Mathf.Abs(a.Y - BendY) < 19)
            {
                a.X = WestWall;
                a.Direction = 1;
                a.Leg = 3;
                if (BendAt < 0) BendAt = Time;
            }
            else if (a.Leg == 4 && oldX <= EastWall && next >= EastWall && Mathf.Abs(a.Y - CrestY) < 19)
            {
                a.X = EastWall;
                a.Direction = -1;
                a.Leg = 5;
            }
            else a.X = next;
            if (a.Leg == 0 && a.X < DropLip) a.Leg = 1;
            if (a.Leg == 1 && !a.Sprung && a.Ground == Surface.Tunnel && oldX >= SpringX && a.X <= SpringX)
            {
                a.Sprung = true;
                a.Ground = Surface.Air;
                a.Velocity = -423 * Rate;
            }

            Floor? nextGround = null;
            float height = float.PositiveInfinity;
            a.Velocity += Gravity * TickSeconds;
            float nextY = a.Y + a.Velocity * TickSeconds;
            foreach (Floor floor in Floors) ConsiderFloor(floor);
            ConsiderFloor(SlabFloor);
            if (PitAt < 0) ConsiderFloor(PitCover);
            if (BendAt < 0) ConsiderFloor(BendCover);
            if (nextGround.HasValue)
            {
                a.Y = height;
                a.Velocity = 0;
                a.Ground = nextGround.Value.Surface;
                if (a.Ground == Surface.BendRight && a.Leg == 1) a.Leg = 2;
                if (a.Ground == Surface.Slab && TiltAt < 0) TiltAt = Time;
                if (a.Ground == Surface.Crest && a.Leg == 3) a.Leg = 4;
                if (a.Ground == Surface.ArrowStart && a.Leg == 5) a.Leg = 6;
                return;
            }
            a.Ground = Surface.Air;
            a.Y = nextY;

            void ConsiderFloor(Floor floor)
            {
                if (a.X + HalfWidth <= floor.Left || a.X - HalfWidth >= floor.Right) return;
                float y = SurfaceHeight(floor, a.X);
                if (nextGround.HasValue && nextGround.Value.Surface == a.Ground) return;
                if (a.Ground != floor.Surface && (y >= height || a.Velocity < 0 ||
                    oldY > SurfaceHeight(floor, oldX) + 2 || nextY < y)) return;
                nextGround = floor;
                height = y;
            }
        }

        public static RockPose GetRockPose(int index, float time, float started)
        {
            Rock r = Rocks[index];
            float rest = r.Y - r.Radius, lip = rest - r.Drop, age = time - started;
            if (started < 0 || age < RockWarning)
                return new(new(r.Chute, lip), 0, started < 0 ? RockPhase.Held : RockPhase.Warning);
            float flight = age - RockWarning, fall = Mathf.Sqrt(2 * r.Drop / RockGravity);
            if (flight < fall)
                return new(new(r.Chute, lip + .5f * RockGravity * flight * flight), -r.Direction * flight, RockPhase.Falling);
            float roll = flight - fall, distance = roll * RockSpeed;
            float beyond = Mathf.Max(0, roll - (r.Chute - r.Edge) * r.Direction / RockSpeed);
            return new(new(r.Chute - r.Direction * distance, rest + .5f * RockGravity * beyond * beyond),
                -r.Direction * (fall + distance / r.Radius), beyond > 0 ? RockPhase.OffEdge : RockPhase.Rolling);
        }

        public static float GetGearX(float time) => Mathf.Lerp(GearLeft, GearRight, .5f - .5f * Mathf.Cos(time * 2.45f));
        public static float ArrowDelay(int index) => (index == 0 ? .84f : 1.73f) / Rate;
        public static float ArrowHeight(int index) => ArrowY - (index == 0 ? 23 : 103);
        public static bool TryGetArrow(int index, float time, float armed, out Vector2 position)
        {
            float flight = time - armed - ArrowDelay(index);
            position = new(ArrowPort + 655 * Rate * flight, ArrowHeight(index));
            return armed >= 0 && flight is >= 0 and < 1.73f;
        }

        private bool Overlaps(Vector2 center, float radius)
        {
            float dx = center.x - Mathf.Clamp(center.x, Player.X - HalfWidth, Player.X + HalfWidth);
            float dy = center.y - Mathf.Clamp(center.y, Player.Y - BodyHeight, Player.Y);
            return dx * dx + dy * dy < radius * radius;
        }

        private void CheckOutcome()
        {
            Runner p = Player;
            for (int i = 0; i < Rocks.Length; i++)
            {
                Rock r = Rocks[i];
                if (p.Leg != r.Leg || p.Direction != r.Direction) continue;
                RockPose rock = GetRockPose(i, Time, rockStarts[i]);
                if ((rock.Phase is RockPhase.Falling or RockPhase.Rolling) && Overlaps(rock.Center, r.Radius - 3))
                {
                    Failed = true;
                    return;
                }
            }
            Failed = p.Y > 958
                || (p.Leg == 0 && p.X < PitRight && p.X > PitLeft - 145 && p.Y > ApproachY + 74)
                || (p.Leg == 1 && (Overlaps(new(GetGearX(Time), GearY), GearRadius - 3)
                    || (p.X + HalfWidth > SpringRoofLeft && p.X - HalfWidth < SpringRoofRight && p.Y - BodyHeight < SpringRoofBottom && p.Y > 680)
                    || (p.X < 2700 && p.Y > TunnelY - 10)))
                || (p.Leg == 2 && p.X < WestWall - 20)
                || (p.Leg == 3 && ((p.Y > 671 && p.X > BendLeft + 12) || (p.X > 2910 && p.Y > 515)))
                || (p.Leg == 4 && p.X > EastWall + 25)
                || (p.Leg == 5 && p.X < 2936 && p.Y > 514);
            if (Failed || p.Leg != 6) return;
            for (int i = 0; i < 2; i++)
                if (TryGetArrow(i, Time, ArrowAt, out Vector2 arrow) && Mathf.Abs(p.X - arrow.x) < HalfWidth + 15 &&
                    p.Y > arrow.y - 4 && p.Y - BodyHeight < arrow.y + 4)
                {
                    Failed = true;
                    return;
                }
            Failed = p.Y > ArrowY + 64;
            Cleared = !Failed && p.X <= GoalX;
        }
    }
}
