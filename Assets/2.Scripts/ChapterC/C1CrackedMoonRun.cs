using System;

namespace JumpJumpJumpJump.ChapterC
{
    internal sealed class C1CrackedMoonRun
    {
        internal const float StepSeconds = 1f / 120f, PixelsPerTick = 1.5f;
        internal const float Units = .025f, Speed = 180f * Units, Depth = 510f * Units;
        internal const int DescentTicks = 138;
        internal const float VillageStart = 1258, VillageEnd = 1725, Gate = 3130, Moon = 3560;
        internal const float BridgeTailLength = 96;
        internal const float SpikeStart = 440, SpikeEnd = 617, SpikeRise = 365, Exit = 1505;
        private const float BridgeRefill = 1246, CliffRefill = 2605, EntryRefill = 24, SpikesRefill = 675;

        internal enum Mistake : byte { None, Noise, Interrupted, Rock, Fall, Gate, WrongWell, MissedWell, Arrow, Spikes, Volley, FallingRock, Club }
        internal enum Cue : byte
        {
            None, Meet, FirstBridge, UnstableBridge, Village, ExitBridge, Clue, Plates, Gate, Wells, Descending,
            TunnelRockPassed, NeedAirJump, HighJump, MoreArrows, Again, ExitAhead
        }

        internal static readonly (float Plate, float Left, float Right)[] Bridges =
        {
            (860, 927, 1232), (1920, 1987, 2292)
        };
        internal static readonly (float Left, float Right) Cliff = (2470, 2558);
        internal static readonly float[] Pads = { 2810, 3000 };
        internal static readonly float[] Wells = { 3370, Moon, 3750 };
        internal static readonly (float Cross, float Y)[] Volley =
        {
            (863, 20), (872, 54), (881, 90), (971, 21), (980, 55), (989, 89)
        };

        private readonly int[] used = new int[4];
        private readonly int[] capacity = new int[4];
        private readonly int[] remaining = new int[4];
        private float velocity, jumpAge;
        private int holding = -1, section;
        private bool grounded = true, falling, firstPadJump;
        private bool spikeJump, volleyJump, usedAirJump;

        internal int Tick { get; private set; }
        internal int DropTick { get; private set; } = -1;
        internal int Presses { get; private set; }
        internal byte Activated { get; private set; }
        internal byte Recovered { get; private set; }
        internal Cue LineId { get; private set; } = Cue.Meet;
        internal Mistake Failure { get; private set; }
        internal float Height { get; private set; }
        internal bool Cleared { get; private set; }
        internal bool CanJump => Failure == Mistake.None && !Cleared && !Descending
            && (grounded || CanAirJump) && Array.Exists(remaining, static count => count > 0);
        internal int PlayerCount { get; }
        internal float Distance => DistanceAt(Tick, DropTick);
        internal bool Underground => DropTick >= 0 && Tick - DropTick >= DescentTicks;
        private bool Descending => DropTick >= 0 && !Underground;
        private float TunnelDistance => Distance - DropTick * PixelsPerTick;
        private bool CanAirJump => Underground && !usedAirJump
            && ((spikeJump && TunnelDistance < SpikeEnd) || (volleyJump && TunnelDistance < 1012));

        internal C1CrackedMoonRun(int players)
        {
            if (players is < 2 or > 4) throw new ArgumentOutOfRangeException(nameof(players));
            PlayerCount = players;
            for (int slot = 0; slot < players; slot++)
                remaining[slot] = capacity[slot] = JumpPermissionManager.GetStartingCapacity(players, slot);
        }

        internal int Used(int slot) => used[slot];
        internal int Remaining(int slot) => remaining[slot];
        internal static float DistanceAt(float tick, int dropTick)
            => (tick - (dropTick < 0 ? 0 : Math.Clamp(tick - dropTick, 0, DescentTicks))) * PixelsPerTick;
        internal static float DropOffset(float tick, int dropTick)
            => dropTick < 0 ? 0 : Depth * Math.Clamp((tick - dropTick) / 102f, 0, 1);
        internal const float GoblinBridgeStart = -223, GoblinBridgeEnd = -45;
        internal static bool GoblinBridgeOpen(float x, float plate) => x - plate is >= GoblinBridgeStart and <= GoblinBridgeEnd;
        internal static float BridgeLip(int index) => Bridges[index].Right - BridgeTailLength;
        internal static float BridgeDemoJump(int index) => BridgeLip(index) - 18;
        internal static float BridgeWarningDistance(int index) => index == 0 ? 118 : 92;
        internal static float GoblinBridgeX(int index, float x)
        {
            var bridge = Bridges[index];
            float progress = Math.Clamp((x - bridge.Plate - GoblinBridgeStart) / (GoblinBridgeEnd - GoblinBridgeStart), 0, 1);
            return bridge.Plate + (bridge.Right + 26 - bridge.Plate) * progress;
        }
        internal static bool IsSet(byte flags, int bit) => (flags & (1 << bit)) != 0;
        internal static float SurfaceRockX(float x) => 1000 - Math.Max(x, 110);
        internal static float SurfaceRockBottom(float x) => 138 * Math.Clamp((SurfaceRockX(x) - 650) / 240, 0, 1);
        internal static float TunnelRockX(float d) => 290 - d;
        internal static float TunnelRockBottom(float d) => 74 * Math.Clamp((TunnelRockX(d) - 232) / 58, 0, 1);
        internal static float DiagonalArrowX(float d) => 300 - (d - 300) * 2.65f;
        internal static float DiagonalArrowY(float d) => 75 - (d - 300) * .26f;
        internal static float VolleyX(float d, float cross) => cross - (d - cross) * 2.8f;
        internal static float VolleyY(float d, float cross, float y) => y - (d - cross) * .105f;
        internal static float FallingRockX(float d) => 2364 - Math.Max(d, 1128);
        internal static float FallingRockBottom(float d) => 144 * (1 - MathF.Pow(Math.Clamp((d - 1045) / 83, 0, 1), 2));
        internal static float ClubAngle(float d) => (1360 - Math.Clamp(d, 1280, 1440)) * .014f;
        internal static float ClubX(float d) => 1360 + MathF.Sin(ClubAngle(d)) * 91;
        internal static float ClubY(float d) => 166 - MathF.Cos(ClubAngle(d)) * 91;

        internal void ReleaseHold() => holding = -1;

        internal void Input(int slot, bool pressed)
        {
            if (!pressed)
            {
                if (holding == slot) ReleaseHold();
                return;
            }
            if (slot < 0 || slot >= PlayerCount || Failure != Mistake.None || Cleared || Descending) return;
            Presses++;
            used[slot]++;
            if (section == 3)
            {
                Failure = Mistake.Noise;
                return;
            }
            if (section == 6 && firstPadJump && !IsSet(Activated, 2))
            {
                Failure = Mistake.Interrupted;
                return;
            }
            if (!grounded)
            {
                if (!CanAirJump || remaining[slot] == 0) return;
                remaining[slot]--;
                usedAirJump = true;
                velocity = volleyJump ? 315 : 422;
                LineId = volleyJump ? Cue.Again : Cue.HighJump;
                return;
            }

            if (remaining[slot] == 0) return;
            remaining[slot]--;
            grounded = false;
            velocity = 422;
            holding = slot;
            jumpAge = 0;
            if (Underground)
            {
                float d = TunnelDistance;
                spikeJump = d >= SpikeRise && d < SpikeStart;
                volleyJump = d is >= 756 and < 920;
                usedAirJump = false;
                if (volleyJump) LineId = Cue.MoreArrows;
                else if (spikeJump) LineId = Cue.NeedAirJump;
                else if (d < 200) LineId = Cue.TunnelRockPassed;
                else if (d is >= 1045 and < 1260) LineId = Cue.ExitAhead;
            }
            else if (section == 6)
            {
                LineId = firstPadJump ? Cue.Wells : Cue.Gate;
                firstPadJump = true;
            }
            else
            {
                LineId = section switch
                {
                    1 => Cue.FirstBridge,
                    2 => IsSet(Activated, 0) ? Cue.Village : Cue.UnstableBridge,
                    4 => IsSet(Activated, 1) ? Cue.Clue : Cue.ExitBridge,
                    5 => Cue.Plates, 7 => Cue.Descending, _ => LineId
                };
            }
        }

        internal void Step()
        {
            if (Failure != Mistake.None || Cleared) return;
            bool wasDescending = Descending;
            Tick++;
            if (wasDescending) return;
            if (Underground)
            {
                if (Recovered == 2 && TunnelDistance >= EntryRefill) Recover();
                else if (Recovered == 3 && TunnelDistance >= SpikesRefill) Recover();
                Move(false);
                CheckTunnel(TunnelDistance);
                return;
            }

            float x = Distance;
            if (Recovered == 0 && x >= BridgeRefill) Recover();
            else if (Recovered == 1 && x >= CliffRefill) Recover();
            section = x < 138 ? 0 : x < 575 ? 1 : x < VillageStart ? 2 : x < VillageEnd ? 3
                : x < 2330 ? 4 : x < 2620 ? 5 : x < Gate + 45 ? 6 : 7;
            if (x is > 205 and < 550 && RockHit(SurfaceRockX(x), SurfaceRockBottom(x), x))
            {
                Failure = Mistake.Rock;
                return;
            }
            if (x >= Gate - 16 && (Activated & 12) != 12)
            {
                Failure = Mistake.Gate;
                return;
            }
            bool gap = x >= Cliff.Left && x < Cliff.Right;
            for (int i = 0; i < Bridges.Length; i++)
            {
                var bridge = Bridges[i];
                gap |= x >= bridge.Left && x < bridge.Right && (!IsSet(Activated, i) || x >= BridgeLip(i));
            }
            Move(gap);
            if (x >= 3830 && Failure == Mistake.None) Failure = Mistake.MissedWell;
        }

        private void Recover()
        {
            Array.Copy(capacity, remaining, capacity.Length);
            Recovered++;
        }

        private void Move(bool gap)
        {
            if (gap && grounded)
            {
                grounded = false;
                falling = true;
            }
            if (grounded) return;
            float gravity = 1140;
            if (Underground && volleyJump)
            {
                if (usedAirJump) gravity = 1900;
                else if (holding >= 0 && jumpAge < .31f && velocity > 0) gravity *= .5f;
                jumpAge += StepSeconds;
            }
            velocity -= gravity * StepSeconds;
            Height += velocity * StepSeconds;
            if (Height > 0 || velocity >= 0) return;
            if (gap) falling = true;
            if (!falling) Land();
            else if (Height < -95) Failure = Mistake.Fall;
        }

        private void Land()
        {
            Height = velocity = 0;
            grounded = true;
            ReleaseHold();
            if (Underground) return;
            float x = Distance;
            for (int i = 0; i < Bridges.Length; i++)
                if (MathF.Abs(x - Bridges[i].Plate) <= 39) Activated |= (byte)(1 << i);
            for (int i = 0; i < Pads.Length; i++)
                if (MathF.Abs(x - Pads[i]) <= 33) Activated |= (byte)(1 << (i + 2));
            foreach (float well in Wells)
            {
                if (MathF.Abs(x - well) > 43) continue;
                if (well != Moon) Failure = Mistake.WrongWell;
                else DropTick = Tick;
                break;
            }
        }

        private bool InBody(float y, float below, float above) => y > Height - below && y < Height + above;
        private bool RockHit(float x, float bottom, float playerX)
            => MathF.Abs(x - playerX) < 31 && InBody(bottom, 43, 43);

        private void CheckTunnel(float d)
        {
            if (d < 240 && RockHit(TunnelRockX(d), TunnelRockBottom(d), d))
                Failure = Mistake.Rock;
            else if (d is >= 215 and < 375 && MathF.Abs(DiagonalArrowX(d) - d) < 21 && InBody(DiagonalArrowY(d), 4, 43))
                Failure = Mistake.Arrow;
            else if (d + 9 >= SpikeStart && d - 9 <= SpikeEnd && Height < 27)
                Failure = Mistake.Spikes;
            if (Failure != Mistake.None) return;

            foreach (var arrow in Volley)
            {
                if (MathF.Abs(d - arrow.Cross) >= 78 || MathF.Abs(VolleyX(d, arrow.Cross) - d) >= 18
                    || !InBody(VolleyY(d, arrow.Cross, arrow.Y), 5, 43)) continue;
                Failure = Mistake.Volley;
                return;
            }
            if (d is >= 1045 and <= 1260 && RockHit(FallingRockX(d), FallingRockBottom(d), d))
                Failure = Mistake.FallingRock;
            else if (d is >= 1280 and <= 1440 && MathF.Abs(ClubX(d) - d) < 29 && InBody(ClubY(d), 15, 58))
                Failure = Mistake.Club;
            else if (d >= Exit && grounded) Cleared = true;
        }

        internal static string Line(Cue cue) => cue switch
        {
            Cue.Meet => "길을 따라가 보자.", Cue.FirstBridge => "잠깐, 나 먼저.",
            Cue.UnstableBridge => "끝 판은 오래 못 버텨.",
            Cue.Village => "다들 잘 시간이니까 소리를 내면 안 돼.",
            Cue.ExitBridge => "끝 판이 흔들리면 준비해.",
            Cue.Clue => "분명 달이 그려진 구덩이가 길이었던 것 같은데…",
            Cue.Plates => "이 발판들을 다 밟아야 해!", Cue.Gate => "그래야 문이 열려!", Cue.Wells => "어디였더라…",
            Cue.Descending => "어디로 이어지는지 보자.", Cue.TunnelRockPassed => "휴. 여기에도 있네.",
            Cue.NeedAirJump => "한 번으론 못 넘겠어.", Cue.HighJump => "다음엔 높이 뛰어야겠어.",
            Cue.MoreArrows => "아직 한 줄 더 와!", Cue.Again => "한 번 더!",
            Cue.ExitAhead => "이제 출구가 보여.", _ => null
        };

        internal static string FailureLine(Mistake mistake) => mistake switch
        {
            Mistake.Noise => "쉿! 다들 깨잖아!", Mistake.Interrupted => "야! 말은 끝까지 들어!",
            Mistake.Rock => "굴러오는 돌에 부딪혔어.", Mistake.Fall => "낭떠러지로 떨어졌어.",
            Mistake.Gate => "문이 닫혀 있어. 발판 두 개를 밟아야 해.", Mistake.WrongWell => "이 구덩이는 길이 아니야.",
            Mistake.MissedWell => "지하로 들어가는 길을 지나쳤어.", Mistake.Arrow => "점프하다가 화살에 맞았어.",
            Mistake.Spikes => "솟아오른 가시에 닿았어.", Mistake.Volley => "연달아 날아온 화살에 맞았어.",
            Mistake.FallingRock => "위에서 떨어져 구르는 돌에 부딪혔어.", Mistake.Club => "위에서 휘두른 몽둥이에 맞았어.", _ => null
        };
    }
}
