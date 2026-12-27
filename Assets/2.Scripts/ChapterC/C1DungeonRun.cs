using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    [Flags]
    internal enum C1VisualFlags : uint
    {
        None = 0, Orb = 1, Hawk = 2, Arrow = 4, HallTrap = 8,
        ColorLocked = 16, ColorComplete = 32, ColorExited = 64, ColorCrushing = 128,
        GolemAwake = 256, GasButton = 512, Fork1 = 1024, Fork2 = 2048,
        GasPuff = 4096, SlopeFront = 8192, SlopeRear = 16384, Rock = 32768,
        SlopeOpen = 65536, NpcGone = 131072, Grounded = 262144, Left = 524288,
        Cleared = 1048576, QuietBlocked = 2097152
    }

    internal enum C1Failure : byte
    {
        None, Hit, Arrow, NoJumps, Hawk, ColorCrush, Golem, Gas, Boulder, Gate, MissedClue
    }

    internal struct C1DungeonFrame : INetworkSerializable, IEquatable<C1DungeonFrame>
    {
        public int Tick, Seed, Players, Stage, Line, LineSerial, ArrowId, WrongDoor;
        public Vector2 Player, Npc, Orb, Hawk, Arrow, Rock;
        public float GolemX, LeftGate, RightGate, GateHeight, NpcAlpha, DoorFold;
        public uint Flags;
        public byte ColorsPressed, ColorsCorrect, QuietRemoved, Failure;
        public ulong Refills;

        public bool Has(C1VisualFlags flag) => (Flags & (uint)flag) != 0;

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref Tick); s.SerializeValue(ref Seed); s.SerializeValue(ref Players);
            s.SerializeValue(ref Stage); s.SerializeValue(ref Line); s.SerializeValue(ref LineSerial);
            s.SerializeValue(ref ArrowId); s.SerializeValue(ref WrongDoor);
            s.SerializeValue(ref Player); s.SerializeValue(ref Npc); s.SerializeValue(ref Orb);
            s.SerializeValue(ref Hawk); s.SerializeValue(ref Arrow); s.SerializeValue(ref Rock);
            s.SerializeValue(ref GolemX); s.SerializeValue(ref LeftGate); s.SerializeValue(ref RightGate);
            s.SerializeValue(ref GateHeight); s.SerializeValue(ref NpcAlpha); s.SerializeValue(ref DoorFold);
            s.SerializeValue(ref Flags); s.SerializeValue(ref ColorsPressed);
            s.SerializeValue(ref ColorsCorrect); s.SerializeValue(ref QuietRemoved); s.SerializeValue(ref Failure);
            s.SerializeValue(ref Refills);
        }

        public bool Equals(C1DungeonFrame other)
            => Tick == other.Tick && Seed == other.Seed && Players == other.Players;
    }

    internal sealed class C1DungeonPuzzle
    {
        internal static readonly string[] Colors = { "빨강", "파랑", "노랑", "초록" };
        internal static readonly string[] Symbols = { "★ 별", "☾ 달", "☀ 해" };
        internal readonly int[] Order = { 0, 1, 2, 3 };
        internal readonly int[] Doors = { 0, 1, 2 };
        internal readonly int Remembered;
        internal readonly bool ButtonUpper, ArrowUpper;
        internal readonly bool[] ForkUpper = new bool[2];

        internal C1DungeonPuzzle(int seed)
        {
            var random = new System.Random(seed);
            Shuffle(Order, random);
            Shuffle(Doors, random);
            Remembered = random.Next(3);
            ButtonUpper = random.Next(2) == 0;
            ArrowUpper = random.Next(2) == 0;
            ForkUpper[0] = random.Next(2) == 0;
            ForkUpper[1] = random.Next(2) == 0;
        }

        private static void Shuffle(int[] values, System.Random random)
        {
            for (int i = values.Length - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (values[i], values[j]) = (values[j], values[i]);
            }
        }

        internal bool HasSameGasAnswers(C1DungeonPuzzle other)
            => ButtonUpper == other.ButtonUpper && ArrowUpper == other.ArrowUpper
                && ForkUpper[0] == other.ForkUpper[0] && ForkUpper[1] == other.ForkUpper[1];

        internal bool HasSameFinalAnswer(C1DungeonPuzzle other)
            => Remembered == other.Remembered && Array.IndexOf(Doors, Remembered) == Array.IndexOf(other.Doors, other.Remembered);

        internal string Format(string value)
        {
            string announced = $"{Colors[Order[0]]} → {Colors[Order[1]]} → {Colors[Order[3]]} → {Colors[Order[2]]}";
            return value.Replace("{symbol}", Symbols[Remembered]).Replace("{order}", announced)
                .Replace("{third}", Colors[Order[2]]).Replace("{fourth}", Colors[Order[3]])
                .Replace("{button}", ButtonUpper ? "아래" : "위").Replace("{arrow}", ArrowUpper ? "아래" : "위")
                .Replace("{fork1}", ForkUpper[0] ? "아랫길" : "윗길")
                .Replace("{fork2}", ForkUpper[1] ? "아랫길" : "윗길");
        }
    }

    // The host simulation uses the same serialized movement and jump settings as PlayerMove/PlayerJump.
    internal readonly struct C1DungeonMovement
    {
        internal readonly float Speed, Gravity, JumpSpeed, HoldAcceleration, HoldTime, FallMultiplier, ReleaseMultiplier;
        internal readonly float HalfWidth, Height, FeetOffset, StepSeconds;

        internal C1DungeonMovement(float speed, float gravity, float jumpSpeed, float holdAcceleration,
            float holdTime, float fallMultiplier, float releaseMultiplier, float halfWidth, float height, float feetOffset, float stepSeconds)
        {
            Speed = speed; Gravity = gravity; JumpSpeed = jumpSpeed; HoldAcceleration = holdAcceleration;
            HoldTime = holdTime; FallMultiplier = fallMultiplier; ReleaseMultiplier = releaseMultiplier;
            HalfWidth = halfWidth; Height = height; FeetOffset = feetOffset; StepSeconds = stepSeconds;
        }
    }

    /// <summary>Host-owned C1 mechanics. Collision dimensions and positions come from the authored scene.</summary>
    internal sealed class C1DungeonRun
    {
        private const float ArrowSpeed = 305f, QuietArrowSpeed = 295f, GolemChaseSpeed = 2000f;
        private const float HawkOrbFallSpeed = 108f;
        private readonly C1DungeonMovement movement;
        private float StepSeconds => movement.StepSeconds;
        private float Half => movement.HalfWidth;
        private float BodyHeight => movement.Height;
        private float Speed => movement.Speed * 1.2f;
        private enum IntroPhase { Spikes, TravelTalk, Talk, Drop, Tutorial, Hawk, HawkPass, HawkSteal, HawkCapture, Walk }
        private enum HallPhase { Spike, FirstArrow, SecondArrow, Trap }
        private enum ArrowTag { None, Hall1, Hall2, Gas1, GasFinal }

        private readonly C1DungeonCourse course;
        internal readonly C1DungeonPuzzle Puzzle;
        private readonly int seed, players;
        private readonly float introNpcX, viewHalfWidth, viewLookAhead;
        private readonly int[] remaining = new int[4], capacity = new int[4];
        private static readonly List<C1DialogueCue> dialogueOrder = BuildDialogueOrder();
        private readonly int[] gasLane = { -1, -1 };
        private bool airJump, introGrantRequested, hallWarned, hallPassed;
        private bool hawkOrbCollected, hawkLaunched;
        private bool colorLocked, colorComplete, colorExited, quietAwake, quietArrowStarted, quietBlocked;
        private bool gasButtonDone, gasArrowDone, gasFinalWarned, gasFinalDone;
        private bool slopeFront, slopeRear, rockActive, rockRolling, slopeOpen, npcGone;
        private IntroPhase intro;
        private HallPhase hall;
        private ArrowTag arrowTag;
        private bool arrowLaunched;
        private float arrowDue, arrowX, arrowY, arrowSpeed, phaseAt, orbY, hawkX, hawkY, hawkSpeed, hawkLaunchAt;
        private float hawkFlybyY;
        private Vector2 hawkCarryOffset;
        private float colorClosedAt, crushAt = -1, quietArrowX, quietArrowSpeed, golemX, quietHopAt = -1;
        private float gasPuffAt = -100, rockX, rockY, rockVy, rockSpeed, npcLeftAt;
        private float velocity, jumpHoldTime;
        private int jumpHoldOwner = -1;
        private int dialogueIndex = -1, colorCount, colorPending, finalLane, wrongDoor = -1;
        private byte colorPressed, colorCorrect, quietRemoved;
        private ulong usedRefills;

        internal int Tick { get; private set; }
        internal int Stage { get; private set; }
        internal float X { get; private set; }
        internal float Y { get; private set; }
        internal int Direction { get; private set; } = 1;
        internal bool Grounded { get; private set; } = true;
        internal C1Failure Failure { get; private set; }
        internal bool Cleared { get; private set; }
        internal C1DialogueCue Line { get; private set; }
        internal int LineSerial { get; private set; }
        internal int RecoveryVersion { get; private set; }
        internal int RecoverySlot { get; private set; } = -1;
        internal int EventVersion { get; private set; }
        internal string EventSound { get; private set; }
        internal float Time => Tick * StepSeconds;
        internal int Stock => remaining[0] + remaining[1] + remaining[2] + remaining[3];
        internal bool CanJump => Failure == C1Failure.None && !Cleared && Stock > 0 && (Grounded || airJump);
        internal int Remaining(int slot) => remaining[slot];

        internal C1DungeonRun(C1DungeonCourse course, C1DungeonMovement movement, int players, int seed,
            float startX, float introNpcX, float viewHalfWidth, float viewLookAhead)
        {
            this.course = course;
            this.movement = movement;
            this.players = players;
            this.seed = seed;
            this.introNpcX = introNpcX;
            this.viewHalfWidth = viewHalfWidth;
            this.viewLookAhead = viewLookAhead;
            X = startX;
            Puzzle = new C1DungeonPuzzle(seed);
            for (int i = 0; i < 4; i++) remaining[i] = capacity[i] = JumpPermissionManager.GetStartingCapacity(players, i);
            golemX = course.X(C1Prop.Golem);
        }

        private float At(C1Prop prop) => course.X(prop);
        private Rect Box(C1Prop prop) => course.Box(prop);
        private static bool Near(float a, float b, float distance) => Mathf.Abs(a - b) <= distance;
        private void Sound(string id) { EventSound = id; EventVersion++; }
        private void Say(C1DialogueCue cue)
        {
            Line = cue; LineSerial++;
        }
        private void Die(C1Failure failure) { if (Failure == C1Failure.None && !Cleared) Failure = failure; }

        private static List<C1DialogueCue> BuildDialogueOrder()
        {
            return new List<C1DialogueCue>
            {
                C1DialogueCue.IntroMeet, C1DialogueCue.IntroRemember, C1DialogueCue.IntroLook,
                C1DialogueCue.IntroGrant, C1DialogueCue.RefillExplain, C1DialogueCue.HawkWarning,
                C1DialogueCue.HawkApproach, C1DialogueCue.HawkDouble, C1DialogueCue.IntroEnter,
                C1DialogueCue.HallArrow, C1DialogueCue.HallAgain, C1DialogueCue.HallButton, C1DialogueCue.HallTrap,
                C1DialogueCue.BridgeHall2, C1DialogueCue.ColorOrder,
                C1DialogueCue.ColorFirst, C1DialogueCue.ColorCorrection, C1DialogueCue.ColorThird, C1DialogueCue.ColorFourth,
                C1DialogueCue.BridgeColor2, C1DialogueCue.BridgeColor3,
                C1DialogueCue.QuietExit, C1DialogueCue.BridgeQuiet1, C1DialogueCue.BridgeQuiet2, C1DialogueCue.BridgeQuiet3,
                C1DialogueCue.GasButton, C1DialogueCue.GasArrow, C1DialogueCue.GasFork1, C1DialogueCue.GasFork2,
                C1DialogueCue.GasFinal,
                C1DialogueCue.BridgeGas2, C1DialogueCue.BridgeGas3,
                C1DialogueCue.SlopeHint, C1DialogueCue.SlopeEvade, C1DialogueCue.BridgeSlope2, C1DialogueCue.BridgeSlope3
            };
        }

        private void StartSection(C1DialogueCue cue)
        {
            int index = dialogueOrder.IndexOf(cue);
            if (index < 0) throw new ArgumentOutOfRangeException(nameof(cue));
            if (index <= dialogueIndex) return;
            dialogueIndex = index;
            Say(cue);
        }

        private bool CanAdvance(C1DialogueCue cue)
        {
            bool OnBridge(int stage) => Stage == stage && X >= At(C1DungeonCourse.BridgeProp(stage, 0));
            return cue switch
            {
                C1DialogueCue.IntroEnter or C1DialogueCue.HallArrow or C1DialogueCue.ColorOrder
                    or C1DialogueCue.QuietExit or C1DialogueCue.GasButton or C1DialogueCue.GasArrow
                    or C1DialogueCue.GasFork1 or C1DialogueCue.GasFork2 or C1DialogueCue.GasFinal
                    or C1DialogueCue.SlopeHint => false,
                C1DialogueCue.RefillExplain => intro == IntroPhase.Tutorial,
                C1DialogueCue.HallAgain => X >= Box(C1Prop.HallSpike).xMin - 100,
                C1DialogueCue.HallButton => hall == HallPhase.SecondArrow && arrowLaunched,
                C1DialogueCue.HallTrap => hall == HallPhase.Trap,
                C1DialogueCue.BridgeHall2 => OnBridge(1),
                C1DialogueCue.ColorFirst => Stage == 2 && colorLocked,
                C1DialogueCue.ColorCorrection => colorCount >= 1,
                C1DialogueCue.ColorThird => colorCount >= 2,
                C1DialogueCue.ColorFourth => colorCount >= 3,
                C1DialogueCue.BridgeColor2 or C1DialogueCue.BridgeColor3 => OnBridge(2),
                C1DialogueCue.BridgeQuiet1 or C1DialogueCue.BridgeQuiet2 or C1DialogueCue.BridgeQuiet3 => OnBridge(3),
                C1DialogueCue.BridgeGas2 or C1DialogueCue.BridgeGas3 => gasFinalDone && OnBridge(4),
                C1DialogueCue.SlopeEvade => X >= Box(C1Prop.SlopeFront).xMin - 100,
                C1DialogueCue.BridgeSlope2 or C1DialogueCue.BridgeSlope3 => OnBridge(5),
                _ => true
            };
        }

        private void AdvanceDialogue()
        {
            if (dialogueIndex + 1 >= dialogueOrder.Count) return;
            C1DialogueCue cue = dialogueOrder[dialogueIndex + 1];
            // Section heads are announced by the course. Only accepted jumps advance within a section.
            if (!CanAdvance(cue)) return;
            dialogueIndex++;
            switch (cue)
            {
                case C1DialogueCue.IntroGrant: introGrantRequested = true; break;
                case C1DialogueCue.HallAgain:
                    if (Stock == 0) cue = C1DialogueCue.HallNoJump;
                    break;
                case C1DialogueCue.HallTrap: hallWarned = true; break;
            }
            Say(cue);
        }
        private void Refill()
        {
            for (int i = 0; i < remaining.Length; i++) remaining[i] = capacity[i];
            RecoverySlot = -1;
            RecoveryVersion++;
        }

        private void RecoverOne(int recipient)
        {
            if (remaining[recipient] >= capacity[recipient]) return;
            remaining[recipient]++;
            RecoverySlot = recipient;
            RecoveryVersion++;
        }

        private bool InColorRoom => Stage == 2 && X < Box(C1Prop.ColorExit).xMax;
        private bool InQuietRoom => Stage == 3 && X >= At(C1Prop.QuietStart) && X < At(C1Prop.QuietEnd);

        internal bool Input(int slot, bool pressed)
        {
            if (!pressed)
            {
                if (slot == jumpHoldOwner) StopJumpHold(true);
                return false;
            }
            if (slot < 0 || slot >= players || !CanJump || remaining[slot] == 0) return false;
            remaining[slot]--;
            Grounded = false; airJump = true; velocity = movement.JumpSpeed;
            jumpHoldOwner = slot; jumpHoldTime = 0;
            if (InColorRoom) colorPending++;
            if (InQuietRoom) quietAwake = true;
            if (Stage == 0 && intro == IntroPhase.Tutorial && Stock == 2) BeginHawk();
            AdvanceDialogue();
            return true;
        }

        internal void StopJumpHold(bool cutUpwardMotion)
        {
            jumpHoldOwner = -1;
            if (cutUpwardMotion && velocity > 0) velocity *= movement.ReleaseMultiplier;
        }

        private void UpdateJumpHold()
        {
            if (jumpHoldOwner < 0) return;
            jumpHoldTime += StepSeconds;
            if (jumpHoldTime >= movement.HoldTime || velocity <= 0)
            {
                StopJumpHold(jumpHoldTime >= movement.HoldTime);
                return;
            }
            velocity += movement.HoldAcceleration * StepSeconds;
        }

        private void BeginHawk()
        {
            intro = IntroPhase.Hawk;
            phaseAt = Time;
            orbY = course.Y(C1Prop.IntroOrb);
            hawkOrbCollected = hawkLaunched = false;
            float heldVelocity = Mathf.Max(0, movement.JumpSpeed +
                (movement.HoldAcceleration - movement.Gravity) * movement.HoldTime);
            float releasedVelocity = heldVelocity * movement.ReleaseMultiplier;
            float singleJumpHeight = (movement.JumpSpeed + heldVelocity) * movement.HoldTime / 2 +
                releasedVelocity * releasedVelocity / (2 * movement.Gravity);
            hawkY = singleJumpHeight + BodyHeight * .65f;
            hawkFlybyY = hawkY;
            float distance = HawkApproachDistance();
            hawkX = At(C1Prop.IntroOrb) + distance;
            hawkSpeed = Mathf.Max(1000, distance / .38f);
            hawkLaunchAt = Time + Mathf.Max(0, (orbY - hawkY) / HawkOrbFallSpeed - distance / hawkSpeed);
        }

        private bool OrbTouchesPlayer()
        {
            Rect orb = Box(C1Prop.IntroOrb);
            return Near(X, orb.center.x, Half + orb.width / 2)
                && Y < orbY + orb.height / 2 && Y + BodyHeight > orbY - orb.height / 2;
        }

        private void AnnounceDungeonEntrance()
        {
            dialogueIndex = dialogueOrder.IndexOf(C1DialogueCue.IntroEnter);
            if (Line != C1DialogueCue.IntroEnter) Say(C1DialogueCue.IntroEnter);
        }

        private void UpdateHawk()
        {
            Rect hawk = Box(C1Prop.Hawk), orb = Box(C1Prop.IntroOrb);
            float hawkHalfWidth = hawk.width / 2, hawkHalfHeight = hawk.height / 2;
            if (!hawkOrbCollected) orbY = Mathf.Max(orb.height / 2, orbY - HawkOrbFallSpeed * StepSeconds);
            if (Time >= hawkLaunchAt)
            {
                hawkLaunched = true;
                float previousX = hawkX;
                hawkX -= hawkSpeed * StepSeconds;
                bool crossesPlayer = hawkX - hawkHalfWidth <= X + Half && previousX + hawkHalfWidth >= X - Half;
                if (crossesPlayer && Y < hawkY + hawkHalfHeight && Y + BodyHeight > hawkY - hawkHalfHeight)
                {
                    intro = IntroPhase.HawkCapture;
                    phaseAt = Time;
                    hawkCarryOffset = new Vector2(X - hawkX, Y - hawkY);
                    Grounded = false; airJump = false; StopJumpHold(false);
                    return;
                }
                bool crossesOrb = hawkX - hawkHalfWidth <= orb.xMax && previousX + hawkHalfWidth >= orb.xMin;
                if (!hawkOrbCollected && crossesOrb &&
                    Mathf.Abs(orbY - hawkY) < hawkHalfHeight + orb.height / 2)
                {
                    intro = IntroPhase.HawkSteal; phaseAt = Time;
                    AnnounceDungeonEntrance();
                    return;
                }
            }
            if (!hawkOrbCollected && OrbTouchesPlayer())
            {
                hawkOrbCollected = true;
                Refill();
                AnnounceDungeonEntrance();
                if (Y >= hawkY + hawkHalfHeight - 3)
                {
                    // A high catch lets the incoming hawk swoop under the player.
                    intro = IntroPhase.HawkPass; phaseAt = Time;
                    hawkLaunchAt = Time;
                    hawkSpeed = Mathf.Max(hawkSpeed, (hawkX - X) / .24f);
                    hawkFlybyY = Mathf.Min(hawkY, Y - hawkHalfHeight - 38);
                }
            }
            if (hawkLaunched && hawkX + hawkHalfWidth < X - Half - 30)
            {
                intro = IntroPhase.HawkPass; phaseAt = Time;
                AnnounceDungeonEntrance();
            }
        }

        // Keep the complete sprite outside the forward camera edge on the launch frame.
        // The entrance camera is initially clamped against the left boundary of the course.
        private float OutsideRight(C1Prop prop)
        {
            float rightEdge = X + viewLookAhead + viewHalfWidth;
            if (Stage == 0) rightEdge = Mathf.Max(rightEdge, 2 * viewHalfWidth);
            return rightEdge + Box(prop).width / 2 + 35;
        }

        private float HawkApproachDistance() => Mathf.Max(560, OutsideRight(C1Prop.Hawk) - X);

        private C1Prop ArrowProp(ArrowTag tag) => tag switch
        {
            ArrowTag.Hall1 => C1Prop.HallArrow1,
            ArrowTag.Hall2 => C1Prop.HallArrow2, ArrowTag.Gas1 => C1Prop.GasArrow1, _ => C1Prop.GasArrowFinal
        };

        private void Schedule(ArrowTag tag, bool high, float delay)
        {
            arrowTag = tag; arrowDue = Time + delay; arrowLaunched = false;
            arrowX = At(ArrowProp(tag));
            arrowY = high ? course.Y(C1Prop.GasArrowHigh) : course.Y(ArrowProp(tag));
        }

        internal void Step()
        {
            if (Failure != C1Failure.None || Cleared) return;
            Tick++;
            float oldX = X;
            UpdatePhysics();
            switch (Stage)
            {
                case 0: UpdateIntro(); break;
                case 1: UpdateHall(); break;
                case 2: UpdateColor(); break;
                case 3: UpdateQuiet(); break;
                case 4: UpdateGas(); break;
                case 5: UpdateSlope(); break;
                case 6: UpdateFinal(oldX); break;
            }
            if (Failure != C1Failure.None || Cleared) return;
            UpdateBridge();
            if (Failure != C1Failure.None || Cleared) return;
            if (Stage < 6 && X >= course.Length[Stage])
            {
                if (Stage == 4 && !gasFinalDone) { Die(C1Failure.MissedClue); return; }
                if (Stage == 1) AnnounceColorOrder();
                Stage++;
                if (Stage == 1) StartSection(C1DialogueCue.HallArrow);
                if (Stage == 3) Say(C1DialogueCue.QuietWarning);
                if (Stage == 4) StartSection(C1DialogueCue.GasButton);
                if (Stage == 5) StartSection(C1DialogueCue.SlopeHint);
                X = 10; Direction = 1; Y = Terrain(Stage, X); velocity = 0; Grounded = true; airJump = false; StopJumpHold(false);
            }
        }

        private bool WalkEnabled => Stage != 0 || intro is IntroPhase.Spikes or IntroPhase.TravelTalk
            or IntroPhase.Walk or IntroPhase.HawkPass or IntroPhase.HawkSteal;

        private float GateLeft => Box(C1Prop.ColorEntry).xMin + CrushShift;
        private float GateRight => Box(C1Prop.ColorExit).xMin - CrushShift;
        private float CrushShift => crushAt < 0 ? 0 : Mathf.Min(
            (Box(C1Prop.ColorExit).xMin - Box(C1Prop.ColorEntry).xMax) / 2, (Time - crushAt) * 225);

        private float LimitMovement(float next)
        {
            if (Stage == 0 && intro == IntroPhase.TravelTalk && Direction > 0) return Mathf.Min(next, At(C1Prop.IntroRest));
            if (Stage == 2 && colorLocked && !colorExited)
            {
                float left = GateLeft + Box(C1Prop.ColorEntry).width + Half;
                float right = GateRight - Half;
                if (left >= right && !colorComplete) return (left + right) / 2;
                if (next <= left) { Direction = 1; return left; }
                if (!colorComplete && next >= right) { Direction = -1; return right; }
            }
            else if (Stage == 3)
            {
                Rect wall = Box(C1Prop.QuietWall);
                if (Direction > 0 && X <= wall.xMin - Half && next >= wall.xMin - Half && Y < wall.yMax - 4)
                {
                    Direction = -1;
                    quietAwake = true;
                    Sound(JumpJumpJumpJump.Audio.SoundIds.Collision);
                    return wall.xMin - Half;
                }
            }
            else if (Stage == 6)
            {
                Rect wall = Box(C1Prop.FinalWall);
                if (Direction > 0 && X <= wall.xMin - Half && next >= wall.xMin - Half && Y < wall.yMax)
                { Direction = -1; return wall.xMin - Half; }
                if (Direction < 0 && X >= wall.xMax && next <= wall.xMax && Y < wall.yMax)
                { Direction = 1; return wall.xMax; }
                if (Direction < 0 && next <= 25)
                {
                    Direction = 1;
                    ResetRefill(C1Prop.FinalRefill);
                    return 25;
                }
                if (Direction > 0 && next >= course.Length[6] - Half)
                { Direction = -1; return course.Length[6] - Half; }
            }
            return next;
        }

        private void UpdatePhysics()
        {
            float oldFloor = Terrain(Stage, X), oldY = Y;
            if (WalkEnabled) X = Mathf.Max(10, LimitMovement(X + Direction * Speed * StepSeconds));
            float floor = Terrain(Stage, X);
            bool wasGrounded = Grounded;
            if (Grounded && Mathf.Abs(floor - oldFloor) <= 4) { Y = floor; velocity = 0; }
            else
            {
                if (Grounded) { Grounded = false; airJump = false; }
                UpdateJumpHold();
                velocity -= movement.Gravity * (velocity < 0 ? movement.FallMultiplier : 1) * StepSeconds;
                Y += velocity * StepSeconds;
                if (oldY >= floor - 3 && Y <= floor && velocity <= 0 || Y < floor - 3)
                { Y = floor; Grounded = true; velocity = 0; airJump = false; StopJumpHold(false); }
            }
            float ceiling = Ceiling(Stage, X);
            if (Y + BodyHeight > ceiling) { Y = ceiling - BodyHeight; velocity = Mathf.Min(velocity, 0); StopJumpHold(false); }
            if (!wasGrounded && Grounded && InQuietRoom)
                quietAwake = true;
        }

        private float Terrain(int section, float x)
        {
            if (section == 3)
            {
                Rect wall = Box(C1Prop.QuietWall);
                if (x >= wall.xMin && x <= wall.xMax) return wall.yMax;
            }
            if (section == 4)
            {
                for (int i = 0; i < gasLane.Length; i++)
                {
                    Rect platform = Box(C1DungeonCourse.GasForks[i]);
                    if (gasLane[i] == 1 && x >= platform.xMin && x <= platform.xMax) return platform.yMax;
                }
            }
            if (section == 5) return SlopeY(x);
            if (section == 6) return FinalY(x, finalLane);
            return 0;
        }

        private float Ramp(float x, C1Prop start, C1Prop end) =>
            Mathf.Lerp(course.Y(start), course.Y(end), Mathf.InverseLerp(At(start), At(end), x));
        private float SlopeY(float x) => Ramp(x, C1Prop.SlopeStart, C1Prop.SlopeEnd);
        private float FinalY(float x, int lane)
        {
            if (x < At(C1Prop.FinalRampEnd)) return Ramp(x, C1Prop.FinalRampStart, C1Prop.FinalRampEnd);
            return lane switch
            {
                1 => Ramp(x, C1Prop.FinalUpperStart, C1Prop.FinalUpperEnd),
                2 => Ramp(x, C1Prop.FinalMiddleStart, C1Prop.FinalMiddleEnd),
                3 => Ramp(x, C1Prop.FinalLowerStart, C1Prop.FinalLowerEnd), _ => 0
            };
        }

        private float Ceiling(int section, float x) => section switch
        {
            1 => Box(C1Prop.HallCeiling).yMin,
            2 => x < Box(C1Prop.ColorCeiling).xMax ? Box(C1Prop.ColorCeiling).yMin : Box(C1Prop.ColorAfterCeiling).yMin,
            3 => x < Box(C1Prop.QuietEntranceCeiling).xMax ? Box(C1Prop.QuietEntranceCeiling).yMin :
                x < Box(C1Prop.QuietCeiling).xMax ? Box(C1Prop.QuietCeiling).yMin : Box(C1Prop.QuietAfterCeiling).yMin,
            4 => GasCeilingHeight(x),
            5 => SlopeY(x) + course.Y(C1Prop.SlopeCeilingStart),
            6 => Box(C1Prop.FinalCeiling).yMin, _ => float.PositiveInfinity
        };

        private float GasCeilingHeight(float x)
        {
            for (int i = 0; i < C1DungeonCourse.GasForks.Length; i++)
            {
                Rect fork = Box(C1DungeonCourse.GasForks[i]);
                if (x < fork.xMin || x >= fork.xMax) continue;
                if (gasLane[i] == 0) return fork.yMin;
                return Box(i == 0 ? C1Prop.GasFork1Ceiling : C1Prop.GasFork2Ceiling).yMin;
            }
            return x < Box(C1Prop.GasCeiling).xMax ? Box(C1Prop.GasCeiling).yMin : Box(C1Prop.GasAfterCeiling).yMin;
        }

        private bool Hit(Rect box, float inset = 4) => X + Half - inset > box.xMin && X - Half + inset < box.xMax
            && Y < box.yMax - 3 && Y + BodyHeight > box.yMin;

        private void Pickup(C1Prop prop)
        {
            int index = Array.IndexOf(C1DungeonCourse.Refills, prop);
            ulong mask = 1UL << index;
            Rect box = Box(prop);
            if ((usedRefills & mask) != 0 || !Hit(box, 0)) return;
            JumpPlayerColor? color = C1DungeonCourse.PersonalRefillColor(prop);
            if (color.HasValue)
            {
                int recipient = (int)JumpPermissionManager.ResolveRecoveryColor(color.Value, players);
                if (remaining[recipient] >= capacity[recipient]) return;
                RecoverOne(recipient);
            }
            else
            {
                if (Stock == JumpPermissionManager.TeamJumpCapacity) return;
                Refill();
            }
            usedRefills |= mask;
        }

        private void ResetRefill(C1Prop prop)
        {
            usedRefills &= ~(1UL << Array.IndexOf(C1DungeonCourse.Refills, prop));
        }

        private void UpdateBridge()
        {
            if (Stage < 1 || Stage > 5 || X < At(C1DungeonCourse.BridgeProp(Stage, 0))) return;
            Pickup(C1DungeonCourse.BridgeProp(Stage, 3));
            if (Stage < 5) Pickup(C1DungeonCourse.BridgeProp(Stage, 4));
            if (Stage == 1) Pickup(C1Prop.Bridge1SecondRefill);
            if (Stage == 2) Pickup(C1Prop.Bridge2SecondRefill);
            if (Stage == 3) Pickup(C1Prop.Bridge3SecondRefill);
            if (Stage == 4) Pickup(C1Prop.Bridge4SecondRefill);
            if (Stage == 5) Pickup(C1Prop.Bridge5SecondRefill);
            if (Hit(Box(C1DungeonCourse.BridgeProp(Stage, 1))) || Hit(Box(C1DungeonCourse.BridgeSecondSpike(Stage))))
            { Die(C1Failure.Hit); return; }
            if (Stage == 3 && gasPuffAt < 0 && X >= At(C1Prop.GasCloud) - 100)
                gasPuffAt = Time;
            if (Stage == 3 && X >= At(C1Prop.GasCloud) && Line != C1DialogueCue.GasButton)
                StartSection(C1DialogueCue.GasButton);
        }

        private void UpdateArrow()
        {
            if (arrowTag == ArrowTag.None) return;
            if (!arrowLaunched)
            {
                if (Time < arrowDue) return;
                C1Prop prop = ArrowProp(arrowTag);
                arrowX = Mathf.Max(At(prop), OutsideRight(prop));
                // Preserve the original dodge timing, even though the launch starts farther away.
                arrowSpeed = Mathf.Max(ArrowSpeed, (arrowX - X) / .86f - Speed);
                arrowLaunched = true; Sound(JumpJumpJumpJump.Audio.SoundIds.Launch);
            }
            arrowX -= arrowSpeed * StepSeconds;
            Rect size = Box(ArrowProp(arrowTag));
            if (Near(arrowX, X, size.width / 2 + Half) && Y < arrowY + size.height / 2 && Y + BodyHeight > arrowY - size.height / 2)
            { Die(C1Failure.Arrow); return; }
            if (arrowX >= X - 55) return;
            ArrowTag passed = arrowTag;
            arrowTag = ArrowTag.None; arrowLaunched = false;
            switch (passed)
            {
                case ArrowTag.Hall1: hall = HallPhase.SecondArrow; Schedule(ArrowTag.Hall2, false, 1.85f); break;
                case ArrowTag.Hall2:
                    hall = HallPhase.Trap;
                    StartSection(C1DialogueCue.HallButton);
                    break;
                case ArrowTag.Gas1: gasArrowDone = true; break;
                case ArrowTag.GasFinal:
                    gasFinalDone = true;
                    dialogueIndex = dialogueOrder.IndexOf(C1DialogueCue.GasFinal);
                    Say(C1DialogueCue.GasRecovered);
                    break;
            }
        }

        private void UpdateIntro()
        {
            if (intro == IntroPhase.Spikes)
            {
                Rect spike = Box(C1Prop.IntroSpike);
                if (Hit(spike)) { Die(C1Failure.Hit); return; }
                if (X - Half > spike.xMax) intro = IntroPhase.TravelTalk;
            }
            if (intro == IntroPhase.TravelTalk && X >= At(C1Prop.IntroRest) - .1f) intro = IntroPhase.Talk;
            if (intro == IntroPhase.Talk && introGrantRequested)
            {
                intro = IntroPhase.Drop;
                phaseAt = Time;
                orbY = course.Y(C1Prop.IntroOrb);
            }
            float elapsed = Time - phaseAt;
            switch (intro)
            {
                case IntroPhase.Drop:
                    orbY = Mathf.Max(Box(C1Prop.IntroOrb).height / 2, course.Y(C1Prop.IntroOrb) - elapsed * 270);
                    if (OrbTouchesPlayer()) { Refill(); intro = IntroPhase.Tutorial; }
                    break;
                case IntroPhase.Hawk:
                    UpdateHawk();
                    break;
                case IntroPhase.HawkPass:
                    hawkLaunched = true;
                    hawkX -= hawkSpeed * StepSeconds;
                    hawkY = Mathf.MoveTowards(hawkY, hawkFlybyY, 360 * StepSeconds);
                    if (hawkX < X - viewHalfWidth - 100) intro = IntroPhase.Walk;
                    break;
                case IntroPhase.HawkSteal:
                    hawkX -= hawkSpeed * StepSeconds; hawkY += 160 * StepSeconds;
                    if (hawkX < X - viewHalfWidth - 100) intro = IntroPhase.Walk;
                    break;
                case IntroPhase.HawkCapture:
                    hawkX -= hawkSpeed * .65f * StepSeconds; hawkY += 175 * StepSeconds;
                    X = hawkX + hawkCarryOffset.x; Y = hawkY + hawkCarryOffset.y;
                    Grounded = false; airJump = false; velocity = 0;
                    if (elapsed >= .45f) Die(C1Failure.Hawk);
                    break;
            }
        }

        private void UpdateHall()
        {
            if (hall == HallPhase.Spike && X >= Box(C1Prop.HallSpike).xMin - 65)
            {
                hall = HallPhase.FirstArrow;
                Schedule(ArrowTag.Hall1, false, 1.85f);
            }
            if (Hit(Box(C1Prop.HallSpike))) { Die(C1Failure.Hit); return; }
            UpdateArrow();
            if (hall != HallPhase.Trap) return;
            if (Hit(Box(C1Prop.HallTrap), 0)) { Die(C1Failure.Hit); return; }
            if (!hallPassed && X > Box(C1Prop.HallTrap).xMax + 14)
            {
                hallPassed = true;
                if (!hallWarned)
                {
                    dialogueIndex = dialogueOrder.IndexOf(C1DialogueCue.HallTrap);
                    Say(C1DialogueCue.HallFiller);
                }
            }
            if (hallPassed && X >= course.Length[1] - 110) AnnounceColorOrder();
        }

        private void AnnounceColorOrder()
        {
            dialogueIndex = dialogueOrder.IndexOf(C1DialogueCue.ColorOrder);
            if (Line != C1DialogueCue.ColorOrder) Say(C1DialogueCue.ColorOrder);
        }

        private void Crush(C1DialogueCue cue)
        {
            if (crushAt >= 0 || colorComplete) return;
            crushAt = Time;
            Say(cue);
            Sound(JumpJumpJumpJump.Audio.SoundIds.Incorrect);
        }

        private void UpdateColor()
        {
            if (!colorLocked && X >= At(C1Prop.ColorEntryTrigger))
            {
                colorLocked = true; colorClosedAt = Time;
                Sound(JumpJumpJumpJump.Audio.SoundIds.Gate);
            }
            if (crushAt >= 0)
            {
                if (GateRight - (GateLeft + Box(C1Prop.ColorEntry).width) <= 2 * Half) Die(C1Failure.ColorCrush);
                return;
            }
            if (!colorLocked) return;
            if (colorComplete)
            {
                if (X >= Box(C1Prop.ColorExit).xMax + Half) colorExited = true;
                return;
            }
            for (int i = 0; i < 4; i++)
            {
                byte bit = (byte)(1 << i);
                if ((colorPressed & bit) != 0 || !Hit(Box(C1DungeonCourse.ColorButtons[i]), 0)) continue;
                colorPressed |= bit;
                if (colorCount >= 4 || i != Puzzle.Order[colorCount])
                { Crush(C1DialogueCue.ColorWrong); return; }
                colorCorrect |= bit;
                colorCount++; colorPending = Mathf.Max(0, colorPending - 1);
                Sound(JumpJumpJumpJump.Audio.SoundIds.Button);
            }
            if (colorCount == 4)
            {
                colorComplete = true;
                if (Line == C1DialogueCue.ColorFourth) Say(C1DialogueCue.ColorComplete);
                Sound(JumpJumpJumpJump.Audio.SoundIds.Gate);
            }
            else if (Grounded && (colorPending > 0 || Stock == 0)) Crush(C1DialogueCue.ColorMissed);
        }

        private void UpdateQuiet()
        {
            for (int i = 0; i < C1DungeonCourse.QuietSpikes.Length; i++)
            {
                Rect spike = Box(C1DungeonCourse.QuietSpikes[i]);
                byte bit = (byte)(1 << i);
                if ((quietRemoved & bit) == 0 && X >= spike.xMin - 77 && X < spike.xMax) quietRemoved |= bit;
                if ((quietRemoved & bit) == 0 && Hit(spike)) Die(C1Failure.Hit);
            }
            if (!quietArrowStarted && X >= At(C1Prop.QuietArrow) - 440)
            {
                quietArrowStarted = true;
                quietArrowX = Mathf.Max(At(C1Prop.QuietArrow), OutsideRight(C1Prop.QuietArrow));
                quietArrowSpeed = Mathf.Max(QuietArrowSpeed, (quietArrowX - X - 62) / .9f - Speed);
                Sound(JumpJumpJumpJump.Audio.SoundIds.Launch);
            }
            if (quietArrowStarted && !quietBlocked)
            {
                quietArrowX -= quietArrowSpeed * StepSeconds;
                if (quietArrowX <= X + 62) { quietBlocked = true; Sound(JumpJumpJumpJump.Audio.SoundIds.Collision); }
            }
            if (quietAwake)
            {
                golemX = Mathf.MoveTowards(golemX, X, GolemChaseSpeed * StepSeconds);
                if (Near(golemX, X, Box(C1Prop.Golem).width / 2 + Half - 4) || X > Box(C1Prop.QuietWall).xMin + 29)
                    Die(C1Failure.Golem);
                return;
            }
            if (X >= At(C1Prop.QuietEnd) && quietHopAt < 0)
            {
                quietHopAt = Time;
                dialogueIndex = dialogueOrder.IndexOf(C1DialogueCue.QuietExit);
                Say(C1DialogueCue.QuietExit);
            }
        }

        private void UpdateGas()
        {
            // Keep the current instruction visible until its button, arrow or fork is behind us.
            if (gasButtonDone && Line == C1DialogueCue.GasButton && X >= Box(C1Prop.GasSpike2).xMin - 100)
                StartSection(C1DialogueCue.GasArrow);
            if (gasArrowDone && Line == C1DialogueCue.GasArrow && X >= Box(C1Prop.GasSpike3).xMin - 100)
                StartSection(C1DialogueCue.GasFork1);
            if (gasLane[0] >= 0 && Line == C1DialogueCue.GasFork1 && X > Box(C1Prop.GasFork1).xMax)
                StartSection(C1DialogueCue.GasFork2);

            Pickup(C1Prop.GasRefill1); Pickup(C1Prop.GasRefill2);
            foreach (C1Prop prop in C1DungeonCourse.GasSpikes)
                if (Hit(Box(prop))) { Die(C1Failure.Hit); return; }
            if (!gasButtonDone)
            {
                bool top = Hit(Box(C1Prop.GasButtonTop), 0);
                bool bottom = Hit(Box(C1Prop.GasButtonBottom), 0);
                if (top || bottom)
                {
                    if (top != Puzzle.ButtonUpper) { Die(C1Failure.Gas); return; }
                    gasButtonDone = true; Sound(JumpJumpJumpJump.Audio.SoundIds.Button);
                }
                else if (X > At(C1Prop.GasButtonTop) + 45) { Die(C1Failure.Gas); return; }
            }
            if (gasButtonDone && !gasArrowDone && arrowTag == ArrowTag.None && X >= Box(C1Prop.GasSpike2).xMin - 65)
                Schedule(ArrowTag.Gas1, Puzzle.ArrowUpper, 1.85f);
            if (gasArrowDone && !gasFinalWarned && X >= At(C1Prop.GasDialogueGate))
            {
                StartSection(C1DialogueCue.GasFinal);
                gasFinalWarned = true;
                Schedule(ArrowTag.GasFinal, false, 1.65f);
            }
            UpdateArrow();
            for (int i = 0; i < 2; i++)
            {
                Rect fork = Box(C1DungeonCourse.GasForks[i]);
                if (gasLane[i] < 0 && X >= fork.xMin)
                {
                    gasLane[i] = Y >= fork.yMax - 15 ? 1 : 0;
                    if (gasLane[i] == 1 && Y < fork.yMax) { Y = fork.yMax; velocity = 0; Grounded = true; airJump = false; StopJumpHold(false); }
                }
                if (gasLane[i] >= 0 && (gasLane[i] == 1) != Puzzle.ForkUpper[i])
                {
                    C1Prop wall = (C1Prop)((int)C1Prop.GasFork1UpperWall + i * 2 + (gasLane[i] == 1 ? 0 : 1));
                    if (Hit(Box(wall), 0)) { Die(C1Failure.Gas); return; }
                }
            }
        }

        private void UpdateSlope()
        {
            if (!slopeFront && Hit(Box(C1Prop.SlopeFront), 0))
            {
                slopeFront = true;
                Sound(JumpJumpJumpJump.Audio.SoundIds.Button);
                Die(C1Failure.Hit);
                return;
            }
            if (!slopeRear && Hit(Box(C1Prop.SlopeRear), 0))
            {
                slopeRear = true; rockActive = true;
                float authoredX = At(C1Prop.SlopeRock);
                float leftEdge = X + viewLookAhead - viewHalfWidth;
                rockX = Mathf.Min(authoredX, leftEdge - Box(C1Prop.SlopeRock).width / 2 - 35);
                rockY = course.Y(C1Prop.SlopeRock);
                // Preserve pursuit timing if an unusually wide viewport requires a farther launch.
                rockSpeed = 420 + (authoredX - rockX) / 2.8f;
                Sound(JumpJumpJumpJump.Audio.SoundIds.Button);
            }
            if (rockActive && !slopeOpen)
            {
                float radius = Box(C1Prop.SlopeRock).width / 2;
                if (!rockRolling)
                {
                    rockVy -= 660 * StepSeconds; rockY += rockVy * StepSeconds;
                    if (rockY <= SlopeY(rockX) + radius) { rockY = SlopeY(rockX) + radius; rockRolling = true; }
                }
                else { rockX += rockSpeed * StepSeconds; rockY = SlopeY(rockX) + radius; }
                Vector2 closest = new(Mathf.Clamp(rockX, X - Half + 3, X + Half - 3), Mathf.Clamp(rockY, Y + 3, Y + BodyHeight - 3));
                if (Vector2.Distance(new Vector2(rockX, rockY), closest) < radius - 2) { Die(C1Failure.Boulder); return; }
                if (rockX + radius >= Box(C1Prop.SlopeDoor).xMin)
                { slopeOpen = true; Sound(JumpJumpJumpJump.Audio.SoundIds.Gate); }
            }
            if (X >= Box(C1Prop.SlopeDoor).xMin - Half && !slopeOpen) Die(C1Failure.Gate);
        }

        private void UpdateFinal(float oldX)
        {
            Pickup(C1Prop.FinalRefill);
            if (wrongDoor >= 0) Pickup(C1Prop.FinalRetryRefill);
            if (!npcGone && X > At(C1Prop.HiddenDoor) - 37)
            { npcGone = true; npcLeftAt = Time; }
            if (Direction > 0 && finalLane == 0)
            {
                if (oldX < At(C1Prop.FinalUpperStart) && X >= At(C1Prop.FinalUpperStart) && Y >= 35) finalLane = 1;
                else if (oldX < At(C1Prop.FinalMiddleStart) && X >= At(C1Prop.FinalMiddleStart)) finalLane = Y >= 35 ? 2 : 3;
            }
            if (finalLane != 0 && Direction < 0 && X < At(finalLane == 1 ? C1Prop.FinalUpperStart : C1Prop.FinalMiddleStart) - 2)
                finalLane = 0;
            if (finalLane != 0)
            {
                Rect door = Box((C1Prop)((int)C1Prop.FinalDoorUpper + finalLane - 1));
                if (!Hit(door, 0)) return;
                if (Puzzle.Doors[finalLane - 1] == Puzzle.Remembered) { Cleared = true; return; }
                wrongDoor = finalLane - 1; Direction = -1; X = door.xMin - Half;
                ResetRefill(C1Prop.FinalRefill);
                ResetRefill(C1Prop.FinalRetryRefill);
            }
        }

        private float NpcHop(float x, C1Prop prop)
        {
            Rect spike = Box(prop);
            float start = spike.xMin - 64, end = spike.xMax + 62;
            if (x < start || x > end) return 0;
            return Mathf.Sin(Mathf.InverseLerp(start, end, x) * Mathf.PI) * 92;
        }

        private Vector2 NpcPosition(out float alpha)
        {
            float nx = X + 66 * Direction, ny = Terrain(Stage, Mathf.Clamp(nx, 0, course.Length[Stage]));
            alpha = 1;
            if (Stage == 0)
            {
                // The guide waits at its authored scene position until the player has reached it.
                nx = intro is IntroPhase.Walk or IntroPhase.HawkPass or IntroPhase.HawkSteal
                    ? Mathf.Max(introNpcX, X + 70) : introNpcX;
                ny = 0;
                if (intro is IntroPhase.Spikes) alpha = 0;
                else if (intro == IntroPhase.TravelTalk)
                    alpha = Mathf.InverseLerp(At(C1Prop.IntroRest) - 235, At(C1Prop.IntroRest) - 60, X);
            }
            if (Stage == 2 && colorLocked && !colorExited)
            {
                float left = GateLeft + Box(C1Prop.ColorEntry).width + 12, right = colorComplete ? float.PositiveInfinity : GateRight - 12;
                nx = left < right ? Mathf.Clamp(nx, left, right) : (left + right) / 2;
            }
            if (Stage == 3 && quietHopAt >= 0 && X < Box(C1Prop.QuietWall).xMin + 150)
            {
                Rect step = Box(C1Prop.QuietWall);
                float t = Time - quietHopAt, takeoff = step.xMin - 90, landing = step.xMin + 59;
                float fraction = Mathf.InverseLerp(.28f, 1.35f, t);
                nx = t < 1.35f ? Mathf.Lerp(takeoff, landing, fraction) : Mathf.Max(landing, X + 55);
                ny = Mathf.Lerp(0, step.yMax, fraction) + Mathf.Sin(fraction * Mathf.PI) * 94;
            }
            float hop = 0;
            if (Stage == 0) hop = NpcHop(nx, C1Prop.IntroSpike);
            if (Stage == 1) hop = NpcHop(nx, C1Prop.HallSpike);
            if (Stage == 4)
            {
                foreach (C1Prop prop in C1DungeonCourse.GasSpikes) hop = Mathf.Max(hop, NpcHop(nx, prop));
            }
            if (Stage is >= 1 and <= 5)
            {
                hop = Mathf.Max(hop, NpcHop(nx, C1DungeonCourse.BridgeProp(Stage, 1)));
                hop = Mathf.Max(hop, NpcHop(nx, C1DungeonCourse.BridgeSecondSpike(Stage)));
            }
            if (arrowLaunched && arrowY < 30 && arrowX - nx is > -85 and < 146)
                hop = Mathf.Max(hop, Mathf.Sin((146 - (arrowX - nx)) / 231 * Mathf.PI) * 95);
            if (Stage == 5 && rockRolling && !slopeOpen && nx - rockX is > -85 and < 130)
                hop = Mathf.Max(hop, Mathf.Sin((130 - (nx - rockX)) / 215 * Mathf.PI) * 110);
            if (Stage == 5) hop = Mathf.Max(hop, NpcHop(nx, C1Prop.SlopeFront));
            if (Stage == 6)
            {
                nx = npcGone ? At(C1Prop.HiddenDoor) : Mathf.Min(X + 50, At(C1Prop.HiddenDoor));
                ny = FinalY(nx, 0);
                if (npcGone) alpha = 1 - Mathf.Clamp01((Time - npcLeftAt) / .8f);
            }
            return new Vector2(nx, ny + hop);
        }

        internal C1DungeonFrame Capture()
        {
            C1VisualFlags flags = C1VisualFlags.None;
            void Flag(bool value, C1VisualFlags flag) { if (value) flags |= flag; }
            bool orb = intro == IntroPhase.Drop || intro == IntroPhase.Hawk && !hawkOrbCollected || intro == IntroPhase.HawkSteal;
            bool hawk = intro == IntroPhase.Hawk && hawkLaunched || intro is IntroPhase.HawkPass or IntroPhase.HawkSteal or IntroPhase.HawkCapture;
            Flag(Stage == 0 && orb, C1VisualFlags.Orb); Flag(Stage == 0 && hawk, C1VisualFlags.Hawk);
            Flag(arrowLaunched || Stage == 3 && quietArrowStarted && !quietBlocked, C1VisualFlags.Arrow);
            Flag(hall == HallPhase.Trap, C1VisualFlags.HallTrap);
            Flag(colorLocked, C1VisualFlags.ColorLocked); Flag(colorComplete, C1VisualFlags.ColorComplete);
            Flag(colorExited, C1VisualFlags.ColorExited); Flag(crushAt >= 0, C1VisualFlags.ColorCrushing);
            Flag(quietAwake, C1VisualFlags.GolemAwake); Flag(quietBlocked, C1VisualFlags.QuietBlocked);
            Flag(gasButtonDone, C1VisualFlags.GasButton); Flag(gasLane[0] >= 0, C1VisualFlags.Fork1);
            Flag(gasLane[1] >= 0, C1VisualFlags.Fork2); Flag(Stage == 3 && Time - gasPuffAt < 1.7f, C1VisualFlags.GasPuff);
            Flag(slopeFront, C1VisualFlags.SlopeFront); Flag(slopeRear, C1VisualFlags.SlopeRear);
            Flag(rockActive && !slopeOpen, C1VisualFlags.Rock); Flag(slopeOpen, C1VisualFlags.SlopeOpen);
            Flag(npcGone, C1VisualFlags.NpcGone); Flag(Grounded, C1VisualFlags.Grounded);
            Flag(Direction < 0, C1VisualFlags.Left); Flag(Cleared, C1VisualFlags.Cleared);
            Vector2 npc = NpcPosition(out float alpha);
            Vector2 arrow = Stage == 3 ? new Vector2(quietArrowX, course.Y(C1Prop.QuietArrow)) : new Vector2(arrowX, arrowY);
            return new C1DungeonFrame
            {
                Tick = Tick, Seed = seed, Players = players, Stage = Stage, Line = (int)Line, LineSerial = LineSerial,
                Player = new Vector2(X, Y), Npc = npc, NpcAlpha = alpha, GolemX = golemX,
                Orb = intro == IntroPhase.HawkSteal ? new Vector2(hawkX, hawkY - 24) : new Vector2(At(C1Prop.IntroOrb), orbY),
                Hawk = new Vector2(hawkX, hawkY),
                Arrow = arrow, ArrowId = (int)(Stage == 3 ? C1Prop.QuietArrow : ArrowProp(arrowTag)),
                Rock = new Vector2(rockX, rockY), LeftGate = GateLeft, RightGate = GateRight,
                GateHeight = colorLocked ? Mathf.Clamp01((Time - colorClosedAt) / .28f) : 0,
                DoorFold = npcGone ? Mathf.Abs(Mathf.Cos(Mathf.Clamp01((Time - npcLeftAt) / .8f) * Mathf.PI)) : 1,
                WrongDoor = wrongDoor, Flags = (uint)flags, ColorsPressed = colorPressed, ColorsCorrect = colorCorrect,
                QuietRemoved = quietRemoved, Failure = (byte)Failure, Refills = usedRefills
            };
        }
    }
}
