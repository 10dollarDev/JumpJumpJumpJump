using System;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using JumpJumpJumpJump.Networking;
using static JumpJumpJumpJump.ChapterD.D6ChickRun;

namespace JumpJumpJumpJump.ChapterD
{
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(SharedCharacterNetworkController))]
    public sealed class D6ChickNetwork : NetworkBehaviour, IStageJumpInput, IStageRules
    {
        // Only the host simulates contacts. Send visible circles, never local velocities or the bag.
        internal struct Frame : INetworkSerializable, IEquatable<Frame>
        {
            public uint Revision;
            public int Players, Turn, Held, Next, Score;
            public float Danger, Claw, Cooldown;
            public Phase State;
            public FixedList4096Bytes<uint> Circles;
            public bool Equals(Frame other) => Revision == other.Revision;

            public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
            {
                s.SerializeValue(ref Revision);
                s.SerializeValue(ref Players);
                s.SerializeValue(ref Turn);
                s.SerializeValue(ref Held);
                s.SerializeValue(ref Next);
                s.SerializeValue(ref Score);
                s.SerializeValue(ref Danger);
                s.SerializeValue(ref Claw);
                s.SerializeValue(ref Cooldown);
                s.SerializeValue(ref State);
                ushort count = (ushort)Circles.Length;
                s.SerializeValue(ref count);
                if (s.IsReader) Circles.Clear();
                for (int i = 0; i < count; ++i)
                {
                    uint data = s.IsReader ? 0 : Circles[i];
                    s.SerializeValue(ref data);
                    if (s.IsReader) Circles.Add(data);
                }
            }
        }

        [SerializeField] private D6ChickStage stage;
        private readonly NetworkVariable<Frame> view = new();
        private SharedCharacterNetworkController character;
        private bool reset, dirty, running;
        private uint revision;
        private double last, nextSend;
        private float blendRemaining;

        private void Awake() => character = GetComponent<SharedCharacterNetworkController>();
        public override void OnNetworkSpawn()
        {
            reset = IsServer;
            running = false;
            if (!IsServer)
            {
                view.OnValueChanged += Receive;
                Receive(default, view.Value);
            }
        }

        public override void OnNetworkDespawn() => view.OnValueChanged -= Receive;
        void IStageRules.ResetForAttempt() => reset = IsServer;
        string IStageRules.GetStatus(SharedGamePhase phase, int localSlot) => null;
        bool IStageJumpInput.CanAcceptJump => running && !reset && character.IsStageGameplayRunning
            && stage.Run.Ready;

        void IStageJumpInput.QueueJumpInput(int slot, bool pressed)
        {
            if (!IsServer || !pressed || !running || reset || !character.IsStageGameplayRunning) return;
            if (stage.Run.Drop(slot)) dirty = true;
        }

        private void Update()
        {
            if (!IsSpawned) return;
            stage.LocalSlot = character.LocalPlayerSlot;
            stage.ExtraSlot = character.Colors?.LocalSlot(true) ?? -1;
            if (!character.IsStageGameplayRunning) { running = false; return; }
            if (!IsServer)
            {
                running = view.Value.Revision != 0;
                if (running && blendRemaining > 0)
                {
                    float dt = Mathf.Min(Time.deltaTime, blendRemaining);
                    ApplyPositions(view.Value, dt / blendRemaining);
                    blendRemaining -= dt;
                }
                return;
            }
            double now = character.StageClock;
            var run = stage.Run;
            if (reset)
            {
                if (character.ColorCount < 2 || character.ColorCount > 4) return;
                run.Restart(character.ColorCount);
                reset = false;
                running = false;
                dirty = true;
            }
            if (running) stage.Tick(now - last);
            last = now;
            running = true;
            if (dirty || now >= nextSend || run.State != Phase.Playing)
            {
                var f = new Frame { Revision = ++revision, Players = run.Players, Turn = run.Turn, Held = run.Held,
                    Next = run.Next, Score = run.Score, Claw = run.Claw, Danger = run.Danger,
                    Cooldown = run.Cooldown, State = run.State };
                foreach (var b in run.Balls)
                {
                    // Four level bits and two 14-bit coordinates in sixteenths of a board unit.
                    f.Circles.Add(((uint)b.Level << 28) | ((uint)(b.X * 16) << 14)
                        | (uint)Mathf.Clamp((int)((b.Y + 512) * 16), 0, 16383));
                }
                view.Value = f;
                dirty = false;
                nextSend = now + .05;
            }
            if (run.State == Phase.Clear) character.TryClearStage();
            if (run.State == Phase.Overflow) character.TryFailStage();
        }

        private void Receive(Frame previous, Frame f)
        {
            if (f.Revision == 0) return;
            var run = stage.Run;
            // A drop or merge changes list indices. Snap that frame instead of moving
            // unrelated chicks across the jar, then smooth between ordinary updates.
            bool snap = previous.Revision == 0 || previous.Turn != f.Turn || previous.Score != f.Score
                || run.Balls.Count != f.Circles.Length || f.State != Phase.Playing;
            run.Players = f.Players;
            run.Turn = f.Turn;
            run.Held = f.Held;
            run.Next = f.Next;
            run.Score = f.Score;
            run.Danger = f.Danger;
            run.Cooldown = f.Cooldown;
            run.State = f.State;
            blendRemaining = snap ? 0 : .05f;
            if (snap) ApplyPositions(f, 1);
        }

        private void ApplyPositions(in Frame f, float t)
        {
            var run = stage.Run;
            run.Claw = Mathf.Lerp(run.Claw, f.Claw, t);
            while (run.Balls.Count > f.Circles.Length) run.Balls.RemoveAt(run.Balls.Count - 1);
            for (int i = 0; i < f.Circles.Length; ++i)
            {
                if (i == run.Balls.Count) run.Balls.Add(new Ball());
                var b = run.Balls[i];
                uint data = f.Circles[i];
                b.Level = (int)((data >> 28) & 15);
                b.X = Mathf.Lerp(b.X, ((data >> 14) & 16383) / 16f, t);
                b.Y = Mathf.Lerp(b.Y, (data & 16383) / 16f - 512, t);
            }
        }
    }
}
