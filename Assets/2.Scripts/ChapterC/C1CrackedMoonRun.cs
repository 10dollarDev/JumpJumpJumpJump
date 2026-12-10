using System;

namespace JumpJumpJumpJump.ChapterC
{
    internal sealed class C1CrackedMoonRun
    {
        internal const float StepSeconds = 1f / 120f;
        internal const float Duration = 61f, VillageStart = 7f, VillageEnd = 13f;
        internal const float CrackedMoon = 43f, Landing = 44.46f, Star = 45.4f;
        internal const float Units = .025f, Speed = 104f * Units, Depth = 510f * Units;

        internal enum Obstacle : byte { Rock, Gap, Arm, Plate, Arrow, Mimic, Bell }
        internal enum Mistake : byte { None, Noise, Rock, Fall, Arm, Gate, LowArrow, HighArrow, Mimic, WrongMoon, WrongStar, MissedRoute, Bell }

        internal readonly struct Beat
        {
            internal readonly float Time, Height, Before, After;
            internal readonly Obstacle Kind;
            internal Beat(float time, Obstacle kind, float height = 0, float before = .235f, float after = .19f)
                => (Time, Kind, Height, Before, After) = (time, kind, height, before, after);
        }

        internal static readonly Beat[] Beats =
        {
            new(4.2f, Obstacle.Rock, 32), new(15.2f, Obstacle.Gap), new(17.45f, Obstacle.Arm, 34),
            new(19.75f, Obstacle.Gap, before: .31f, after: .29f), new(23.1f, Obstacle.Plate, 122),
            new(26.1f, Obstacle.Arrow, 34), new(28.95f, Obstacle.Arrow, 35), new(31.2f, Obstacle.Plate, 48),
            new(35, Obstacle.Mimic, 38), new(37.55f, Obstacle.Gap), new(40, Obstacle.Gap),
            new(46.5f, Obstacle.Rock, 36), new(50.6f, Obstacle.Arm, 38), new(53, Obstacle.Gap),
            new(55.45f, Obstacle.Arrow, 36), new(58.5f, Obstacle.Bell, 78)
        };

        internal static readonly float[] Refills = { 21.1f, 32.8f, 48.4f };
        internal static readonly float[] HighArrows = { 27.65f, 54.15f };

        private static readonly (float At, string Line, string Next)[] Dialogue =
        {
            (0, null, null), (1.35f, "어, 너도 이쪽이야?", "왜? 여기선 흔한 일이야."),
            (VillageStart, "우리 마을에서는 소리를 내면 안 돼.", null), (VillageEnd, "이제 됐어.", null),
            (14.2f, "이 다리, 우리 할아버지가 놨대.", "고친 사람은 없고."),
            (16.5f, "가운데엔 돌팔도 달았지.", "왜 달았냐고? 나도 몰라."),
            (18.6f, "저기 봐. 깨진 달 밑엔 길이 있어.", null),
            (21.1f, "아래 판은 내가 밟을게.", "그래, 둘이 밟아야 열려."),
            (25, "문은 열렸는데…", "벽에 구멍이 세 개야."), (27.15f, "가운데 구멍만 높네.", null),
            (28.18f, "하나 더 남았어.", "이제 저쪽 벽은 조용하네."),
            (29.8f, "이번 건 낮은 판이야. 살짝만.", "됐어, 문이 가벼워졌어."),
            (33.2f, "저 상자, 어제도 저 자리에 있었는데…", "…방금 움직였지?"),
            (36.2f, "상자 밑이 비어 있었어.", "발판까지 따라 떨어진다."),
            (38.65f, "내가 다리에서 뭐랬지?", "문양을 잘 봐."),
            (Landing, "여기 맞네. 먼저 내려와 본 적 있어?", "…돌도 따라왔네."),
            (49.4f, "위에서 본 장치가 또 있네.", "여긴 석교가 하나 끊겼어."), (52, "저 구멍은 눈높이야.", null),
            (54.55f, "아래에도 있어.", "문 앞 종은 봤어?"),
            (56.25f, "아까 소리 내지 말랬지? 여긴 울려야 열려.", "이번엔 들려서 다행이네.")
        };

        internal int Tick { get; private set; }
        internal float Time => Tick / 120f;
        internal int PlayerCount { get; }
        internal float Height { get; private set; }
        internal int DropTick { get; private set; } = -1;
        internal int Passed { get; private set; }
        internal int Recovered { get; private set; }
        internal Mistake Failure { get; private set; }
        internal bool Cleared => Tick >= Duration * 120 && Failure == Mistake.None && Passed == Beats.Length && DropTick >= 0;
        internal bool CanJump => Failure == Mistake.None && !Cleared && Height <= 0 && !InVillage && !Falling;
        internal int LineId => Cleared ? -3 : Falling ? -2 : cue * 2 + (advanced ? 1 : 0);
        internal int Presses { get; private set; }

        private readonly int[] stock = new int[4];
        private readonly int[] used = new int[4];
        private float velocity, jumpAge;
        private int heldSlot = -1, cue;
        private bool advanced;
        private bool InVillage => Time >= VillageStart && Time < VillageEnd;
        private bool Falling => DropTick >= 0 && Time < Landing;

        internal C1CrackedMoonRun(int players)
        {
            if (players is < 2 or > 4) throw new ArgumentOutOfRangeException(nameof(players));
            PlayerCount = players;
            Refill();
        }

        internal int Stock(int slot) => stock[slot];
        internal int Used(int slot) => used[slot];
        internal static bool Underground(float time) => time >= Landing;
        internal static float TrackY(float time) => Underground(time) ? -Depth : 0;

        internal static float DropOffset(float time, int dropTick)
        {
            if (dropTick < 0) return 0;
            float start = dropTick / 120f;
            float progress = Math.Clamp((time - start) / (Landing - start), 0, 1);
            return Depth * progress * progress * (2 - progress);
        }

        internal static string Line(int id) => id switch
        {
            -3 => "도착했어.", -2 => "…", < 0 => null,
            _ => id % 2 == 0 ? Dialogue[id / 2].Line : Dialogue[id / 2].Next
        };

        internal static string FailureLine(Mistake mistake) => mistake switch
        {
            Mistake.Noise => "쉿! 발소리가 들켰어.", Mistake.Rock => "돌에 부딪혔어.",
            Mistake.Fall => "발밑이 무너졌어.", Mistake.Arm => "돌팔에 걸렸어.",
            Mistake.Gate => "판 위로 내려와야 문이 열려.", Mistake.LowArrow => "낮은 화살은 뛰어넘어야 해.",
            Mistake.HighArrow => "높은 화살은 머리 위로 보내야 해.", Mistake.Mimic => "상자가 두 번 들썩였지?",
            Mistake.WrongMoon => "금이 없는 달 아래는 막혀 있어.", Mistake.WrongStar => "내가 별이라고 했던가?",
            Mistake.MissedRoute => "깨진 달 아래로 내려가는 길이었어.", Mistake.Bell => "종이 울려야 열려.", _ => null
        };

        internal void Input(int slot, bool pressed)
        {
            if (!pressed)
            {
                if (heldSlot == slot) heldSlot = -1;
                return;
            }
            if (Failure != Mistake.None || Cleared || slot < 0 || slot >= PlayerCount) return;
            Presses++;
            used[slot]++;
            if (InVillage)
            {
                Failure = Mistake.Noise;
                return;
            }
            if (Dialogue[cue].Next != null) advanced = true;
            if (!CanJump || stock[slot] == 0) return;
            stock[slot]--;
            heldSlot = slot;
            velocity = 445;
            Height = .001f;
            jumpAge = 0;
        }

        internal void ReleaseHold() => heldSlot = -1;

        internal void Step()
        {
            if (Failure != Mistake.None || Cleared) return;
            Tick++;
            float time = Time;
            if (cue + 1 < Dialogue.Length && time >= Dialogue[cue + 1].At)
            {
                cue++;
                advanced = false;
            }
            if (Recovered < Refills.Length && time >= Refills[Recovered])
            {
                Refill();
                Recovered++;
            }
            float previousHeight = Height;
            MoveJump();

            if (DropTick < 0 && Height <= 1)
            {
                if (OverPit(time, CrackedMoon))
                {
                    DropTick = Tick;
                    ReleaseHold();
                }
                else if (OverPit(time, Star)) Failure = Mistake.WrongStar;
            }
            if (DropTick < 0 && time >= Star + .25f && Failure == Mistake.None) Failure = Mistake.MissedRoute;
            if (Failure != Mistake.None) return;

            if (Height is > 55 and < 126)
            {
                foreach (float at in HighArrows)
                {
                    if (Math.Abs(time - at) >= .085f) continue;
                    Failure = Mistake.HighArrow;
                    return;
                }
            }
            if (Passed < Beats.Length) Resolve(Beats[Passed], time, previousHeight);
        }

        private void MoveJump()
        {
            if (Height <= 0) return;
            float gravity = heldSlot >= 0 && jumpAge < .27f ? 350 : 1040;
            Height += velocity * StepSeconds - gravity * StepSeconds * StepSeconds / 2;
            velocity -= gravity * StepSeconds;
            jumpAge += StepSeconds;
            if (Height > 0) return;
            Height = velocity = 0;
            ReleaseHold();
        }

        private void Resolve(Beat beat, float time, float previousHeight)
        {
            float late = time - beat.Time;
            switch (beat.Kind)
            {
                case Obstacle.Gap:
                    if (late >= beat.After) Passed++;
                    else if (late >= -beat.Before && Height <= 1) Failure = beat.Time == 40 ? Mistake.WrongMoon : Mistake.Fall;
                    break;
                case Obstacle.Plate:
                    if (Math.Abs(late) <= .24f && previousHeight >= beat.Height && Height <= beat.Height)
                    {
                        Height = beat.Height;
                        velocity = 0;
                        ReleaseHold();
                        Passed++;
                    }
                    else if (late >= 1.46f) Failure = Mistake.Gate;
                    break;
                case Obstacle.Bell:
                    if (Math.Abs(late) <= .2f && Height >= beat.Height) Passed++;
                    else if (late >= 1.42f) Failure = Mistake.Bell;
                    break;
                default:
                    if (late >= .10f) Passed++;
                    else if (late >= -.085f && Height < beat.Height)
                    {
                        Failure = beat.Kind switch
                        {
                            Obstacle.Rock => Mistake.Rock, Obstacle.Arm => Mistake.Arm,
                            Obstacle.Arrow => Mistake.LowArrow, _ => Mistake.Mimic
                        };
                    }
                    break;
            }
        }

        private static bool OverPit(float time, float at) => time >= at - .235f && time <= at + .19f;

        private void Refill()
        {
            for (int slot = 0; slot < stock.Length; slot++) stock[slot] = JumpPermissionManager.GetStartingCapacity(PlayerCount, slot);
        }
    }
}
