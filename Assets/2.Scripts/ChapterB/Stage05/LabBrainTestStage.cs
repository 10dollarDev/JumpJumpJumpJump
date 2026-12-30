using System;
using JumpJumpJumpJump.Audio;
using JumpJumpJumpJump.Networking;
using Netcode.Transports;
using Steamworks;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterB
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SharedCharacterNetworkController))]
    public sealed class LabBrainTestStage : NetworkBehaviour, IStageRules, IStageRoleRules, IStagePermissionAction
    {
        internal enum Mode : byte { Waiting, Briefing, Watch, MemoryPause, Input, Retry, Passed, Cleared }

        internal const byte NoColor = byte.MaxValue;
        internal const int PreviewWidth = 7;
        internal static readonly string[] ColorNames = { "Red", "Blue", "Yellow", "Green" };
        internal static readonly Color32[] Colors = {
            new(255, 99, 116, 255), new(85, 171, 255, 255), new(255, 207, 66, 255), new(66, 217, 158, 255)
        };

        internal struct Frame : INetworkSerializable, IEquatable<Frame>
        {
            public byte Round, PlayerCount, Progress, QueueCount, Cue, Word, ErrorSlot;
            public Mode Status;
            public ushort QueueBits;
            public uint Attempt;
            public double EndsAt, PausedAt;
            public bool Paused;

            public int QueueColor(int index) => (QueueBits >> (index * 2)) & 3;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Round);
                serializer.SerializeValue(ref PlayerCount);
                serializer.SerializeValue(ref Progress);
                serializer.SerializeValue(ref QueueCount);
                serializer.SerializeValue(ref Cue);
                serializer.SerializeValue(ref Word);
                serializer.SerializeValue(ref ErrorSlot);
                serializer.SerializeValue(ref Status);
                serializer.SerializeValue(ref QueueBits);
                serializer.SerializeValue(ref Attempt);
                serializer.SerializeValue(ref EndsAt);
                serializer.SerializeValue(ref PausedAt);
                serializer.SerializeValue(ref Paused);
            }

            public bool Equals(Frame other) => Round == other.Round && PlayerCount == other.PlayerCount
                && Progress == other.Progress && Status == other.Status && QueueCount == other.QueueCount
                && Cue == other.Cue && Word == other.Word && ErrorSlot == other.ErrorSlot
                && QueueBits == other.QueueBits && Attempt == other.Attempt
                && EndsAt == other.EndsAt && PausedAt == other.PausedAt && Paused == other.Paused;
        }

        private struct PlayerLabel : INetworkSerializable, IEquatable<PlayerLabel>
        {
            public ulong ClientId;
            public FixedString128Bytes Name;
            public bool Equals(PlayerLabel other) => ClientId == other.ClientId && Name.Equals(other.Name);

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref ClientId);
                serializer.SerializeValue(ref Name);
            }
        }

        // 호스트만 정답 배열을 보관합니다. 화면에는 현재 색과 표시할 큐만 전달합니다.
        internal sealed class RoundRun
        {
            private const double ShowLead = .3d, ShowOn = .52d, ShowCycle = .76d, MemoryDelay = 1d;
            private const double RetryDelay = 2d, PassDelay = .68d, EchoDelay = .4d;
            private readonly System.Random random;
            private readonly byte[] targets = new byte[30], words = new byte[20], deck = new byte[16];
            private Frame frame;
            private double showStarted, echoEndsAt;

            public RoundRun(System.Random random) { this.random = random; Reset(); }
            public Frame View => frame;
            public event Action<int, bool> AnswerEvaluated;
            public event Action InputStarted;
            public int ExpectedSlot => frame.Status == Mode.Input ? targets[frame.Progress] : -1;
            public static int Length(int round) => round == 1 ? 30 : round == 2 ? 10 : 20;

            public void Reset()
            {
                frame = new Frame { Status = Mode.Waiting, Cue = NoColor, Word = NoColor, ErrorSlot = NoColor };
            }

            public void Start(int count)
            {
                frame.PlayerCount = (byte)count;
                Prepare(1);
            }

            private void Prepare(byte round)
            {
                frame.Round = round;
                frame.Status = Mode.Briefing;
                frame.Progress = 0;
                frame.Cue = frame.Word = frame.ErrorSlot = NoColor;
                frame.QueueBits = 0;
                frame.QueueCount = 0;
                frame.EndsAt = 0d;
            }

            private void Begin(byte round, double now)
            {
                bool repeated = frame.Status == Mode.Retry;
                Prepare(round);
                frame.Attempt++;
                echoEndsAt = 0d;
                frame.EndsAt = round == 1 ? now + 40d : round == 3 ? now + 30d : 0d;

                if (round == 3) FillWordDeck();
                else
                {
                    int length = Length(round);
                    bool same = repeated;
                    for (int i = 0; i < length; i++)
                    {
                        byte color = (byte)random.Next(frame.PlayerCount);
                        same &= targets[i] == color;
                        targets[i] = color;
                    }
                    if (same)
                    {
                        int index = random.Next(length);
                        targets[index] = (byte)((targets[index] + 1) % frame.PlayerCount);
                    }
                }

                frame.Status = round == 2 ? Mode.Watch : Mode.Input;
                showStarted = now + ShowLead;
                RefreshPrompt();
                if (frame.Status == Mode.Input) InputStarted?.Invoke();
            }

            private void FillWordDeck()
            {
                int count = frame.PlayerCount;
                int pairs = count * count;
                for (int i = 0; i < pairs; i++) deck[i] = (byte)i;
                int previous = -1;
                for (int made = 0; made < words.Length;)
                {
                    for (int i = pairs - 1; i > 0; i--)
                    {
                        int other = random.Next(i + 1);
                        (deck[i], deck[other]) = (deck[other], deck[i]);
                    }
                    if (deck[0] == previous) (deck[0], deck[1]) = (deck[1], deck[0]);
                    for (int i = 0; i < pairs && made < words.Length; i++, made++)
                    {
                        previous = deck[i];
                        words[made] = (byte)(previous / count);
                        targets[made] = (byte)(previous % count);
                    }
                }
            }

            private void RefreshPrompt()
            {
                if (frame.Round == 1)
                {
                    frame.QueueBits = 0;
                    frame.QueueCount = (byte)Math.Min(PreviewWidth, Length(1) - frame.Progress);
                    for (int i = 0; i < frame.QueueCount; i++)
                        frame.QueueBits |= (ushort)(targets[frame.Progress + i] << (2 * i));
                }
                if (frame.Round == 3)
                {
                    frame.Word = words[frame.Progress];
                    frame.Cue = targets[frame.Progress];
                }
            }

            public void SetPaused(bool paused, double now)
            {
                if (frame.Status == Mode.Waiting || frame.Status == Mode.Cleared || frame.Paused == paused) return;
                frame.Paused = paused;
                if (paused)
                {
                    frame.PausedAt = now;
                    return;
                }
                double lost = now - frame.PausedAt;
                if (frame.EndsAt > 0d) frame.EndsAt += lost;
                if (echoEndsAt > 0d) echoEndsAt += lost;
                showStarted += lost;
                frame.PausedAt = 0d;
            }

            public void Tick(double now)
            {
                if (frame.Paused) return;
                if (frame.Status == Mode.Retry && now >= frame.EndsAt) Begin(frame.Round, now);
                else if (frame.Status == Mode.Passed && now >= frame.EndsAt) Prepare((byte)(frame.Round + 1));
                else if (frame.Status == Mode.Watch || frame.Status == Mode.MemoryPause)
                {
                    double elapsed = now - showStarted;
                    double end = (Length(2) - 1) * ShowCycle + ShowOn;
                    if (elapsed >= end)
                    {
                        frame.Cue = NoColor;
                        frame.Status = elapsed >= end + MemoryDelay ? Mode.Input : Mode.MemoryPause;
                        if (frame.Status == Mode.Input) InputStarted?.Invoke();
                    }
                    else if (elapsed >= 0d)
                    {
                        int index = (int)(elapsed / ShowCycle);
                        frame.Cue = elapsed - index * ShowCycle < ShowOn ? targets[index] : NoColor;
                    }
                }
                else if (frame.Status == Mode.Input)
                {
                    if (frame.EndsAt > 0d && now >= frame.EndsAt) Fail(NoColor, now);
                    else if (frame.Round == 2 && now >= echoEndsAt) frame.Cue = NoColor;
                }
            }

            public bool Press(int slot, bool canStart, double now)
            {
                bool wasBriefing = frame.Status == Mode.Briefing;
                Tick(now);
                if (frame.Paused || slot < 0 || slot >= frame.PlayerCount) return false;
                if (frame.Status == Mode.Briefing)
                {
                    // 안내가 표시된 뒤에 들어온 호스트 입력만 시작에 사용합니다.
                    if (!wasBriefing || !canStart) return false;
                    Begin(frame.Round, now);
                    return true;
                }
                if (frame.Status != Mode.Input) return false;

                // 글자 색 테스트도 입력은 targets에 저장된 글씨의 색으로 판정합니다.
                if (slot != targets[frame.Progress])
                {
                    Fail((byte)slot, now);
                    return true;
                }

                if (frame.Round == 2)
                {
                    frame.Cue = (byte)slot;
                    echoEndsAt = now + EchoDelay;
                }
                if (++frame.Progress == Length(frame.Round))
                {
                    frame.Status = frame.Round == 3 ? Mode.Cleared : Mode.Passed;
                    frame.EndsAt = now + PassDelay;
                }
                else RefreshPrompt();
                AnswerEvaluated?.Invoke(slot, true);
                return true;
            }

            private void Fail(byte errorSlot, double now)
            {
                frame.Status = Mode.Retry;
                frame.ErrorSlot = errorSlot;
                if (frame.Round == 2) frame.Cue = errorSlot;
                frame.EndsAt = now + RetryDelay;
                AnswerEvaluated?.Invoke(errorSlot == NoColor ? -1 : errorSlot, false);
            }
        }

        private readonly NetworkVariable<Frame> published = new();
        private NetworkList<PlayerLabel> labels;
        private RoomConnection room;
        private SharedCharacterNetworkController character;
        private JumpPermissionManager permissions;
        private RoundRun run;
        private bool sentName, clearReported;

        internal int PlayerCount => room ? character.ColorCount : 0;
        internal int ExtraSlot => character.ExtraPlayerSlot;
        internal int LocalSlot => character.LocalPlayerSlot;
        internal bool CanStartRound => IsSpawned && NetworkManager.IsHost;
        internal double Clock => IsSpawned ? NetworkManager.ServerTime.Time : Time.unscaledTimeAsDouble;
        internal Frame View => published.Value;
        internal string Status => !IsSpawned ? "Join a room to play."
            : character.IsStageGameplayRunning ? Describe(View) : character.Status;

        bool IStageRoleRules.NeedsSelection => false;
        bool IStagePermissionAction.CanUsePermission => false;
        bool IStagePermissionAction.AllowMultipleUsesPerFrame => false;
        bool IStagePermissionAction.TryUsePermission(int slot) => false;
        bool IStageRoleRules.TrySelect(int slot) => false;
        void IStageRoleRules.ResetSelection() { }

        private void Awake()
        {
            character = GetComponent<SharedCharacterNetworkController>();
            permissions = GetComponent<JumpPermissionManager>();
            labels = new NetworkList<PlayerLabel>();
            run = new RoundRun(new System.Random());
            run.AnswerEvaluated += PlayAnswerSound;
            run.InputStarted += () => permissions.PlayApprovedEffect(SoundIds.Button);
        }

        private void PlayAnswerSound(int slot, bool correct)
        {
            if (slot >= 0) permissions.PlayApprovedActionSound(slot, "BrainAnswer", actualJump: false);
            permissions.PlayApprovedEffect(correct
                ? run.View.Status == Mode.Passed ? SoundIds.RoundPassed : SoundIds.Success
                : SoundIds.Incorrect);
        }

        public override void OnNetworkSpawn()
        {
            room = NetworkManager.GetComponent<RoomConnection>();
            if (IsServer && room) room.Changed += RemoveDepartedLabels;
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer && room) room.Changed -= RemoveDepartedLabels;
            room = null;
            sentName = false;
            base.OnNetworkDespawn();
        }

        private void Update()
        {
            if (!IsSpawned) return;

            TrySendDisplayName();
            if (!IsServer) return;
            double now = Clock;
            bool playing = character.IsStageGameplayRunning;
            run.SetPaused(!playing, now);
            if (playing)
            {
                if (run.View.Status == Mode.Waiting && PlayerCount >= 2 && PlayerCount <= 4)
                    run.Start(PlayerCount);
                run.Tick(now);
                if (!clearReported && run.View.Status == Mode.Cleared)
                    clearReported = character.TryClearStage();
            }
            Publish();
        }

        // 각 PC의 Space 입력은 호스트가 확인한 발신자 슬롯의 색으로 판정합니다.
        bool IStageRoleRules.TryHandleSpacePress(int slot)
        {
            if (IsServer && character.IsStageGameplayRunning)
            {
                int seat = character.SeatForColor(slot);
                bool canStart = room && seat >= 0 && seat < room.Players.Count && room.Players[seat].IsHost;
                run.Press(slot, canStart, Clock);
                Publish();
            }
            return true;
        }

        void IStageRules.ResetForAttempt()
        {
            run.Reset();
            clearReported = false;
            if (IsSpawned && IsServer) Publish();
        }

        private void Publish()
        {
            Frame view = run.View;
            Frame previous = published.Value;
            if (previous.Status != view.Status)
            {
                if (view.Status == Mode.Briefing && view.Round != 2) permissions.PlayApprovedEffect(SoundIds.Order);
            }
            if (!published.Value.Equals(view)) published.Value = view;
        }

        string IStageRules.GetStatus(SharedGamePhase phase, int localSlot)
            => phase == SharedGamePhase.Playing ? Describe(View) : null;

        private static string Describe(Frame frame)
        {
            if (frame.Paused) return "Waiting for players...";
            return frame.Status switch
            {
                Mode.Briefing => "READY",
                Mode.Watch => "WATCH",
                Mode.MemoryPause => "GET READY",
                Mode.Input => "INPUT",
                Mode.Retry => frame.ErrorSlot == NoColor ? "TIME OUT" : "WRONG INPUT",
                Mode.Passed => "TEST PASSED",
                Mode.Cleared => "STAGE CLEAR",
                _ => "Waiting for players..."
            };
        }

        internal string PlayerName(int slot)
        {
            int seat = character.SeatForColor(slot);
            if (room && seat >= 0 && seat < room.Players.Count)
            {
                ulong id = room.Players[seat].ClientId;
                foreach (PlayerLabel label in labels)
                    if (label.ClientId == id) return label.Name.ToString();
            }
            return "Player " + (slot + 1);
        }

        private void TrySendDisplayName()
        {
            if (sentName || !room || !room.IsGameReady || LocalSlot < 0) return;
            sentName = true;
            if (NetworkManager.NetworkConfig.NetworkTransport is not SteamNetworkingSocketsTransport) return;
            string persona = SteamFriends.GetPersonaName();
            if (string.IsNullOrWhiteSpace(persona)) return;
            var name = new FixedString128Bytes();
            name.CopyFromTruncated(persona.Trim());
            SendDisplayNameRpc(name);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void SendDisplayNameRpc(FixedString128Bytes name, RpcParams rpcParams = default)
        {
            if (!IsServer || !room || !room.IsGameReady || name.Length == 0) return;
            ulong sender = rpcParams.Receive.SenderClientId;
            foreach (RoomPlayer player in room.Players)
            {
                if (player.ClientId != sender) continue;
                for (int i = 0; i < labels.Count; i++)
                {
                    if (labels[i].ClientId != sender) continue;
                    labels[i] = new PlayerLabel { ClientId = sender, Name = name };
                    return;
                }
                labels.Add(new PlayerLabel { ClientId = sender, Name = name });
                return;
            }
        }

        private void RemoveDepartedLabels()
        {
            for (int i = labels.Count - 1; i >= 0; i--)
            {
                bool kept = false;
                foreach (RoomPlayer player in room.Players) kept |= player.ClientId == labels[i].ClientId;
                if (!kept) labels.RemoveAt(i);
            }
        }
    }
}
