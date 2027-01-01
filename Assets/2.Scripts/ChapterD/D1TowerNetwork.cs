using System;
using JumpJumpJumpJump.Networking;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using static JumpJumpJumpJump.ChapterD.D1TowerStage;

namespace JumpJumpJumpJump.ChapterD
{
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(SharedCharacterNetworkController))]
    public sealed class D1TowerNetwork : NetworkBehaviour, IStageJumpInput, IStageRules
    {
        // Send a snapshot only at transitions. Both peers animate from the room's paused clock.
        internal struct Frame : INetworkSerializable, IEquatable<Frame>
        {
            public uint Revision;
            public int Players, Count, Target;
            public Phase State;
            public double StartTime;
            public Vector2 Block, Offcut;
            // Up to 100 storeys plus the foundation. Only populated entries go on the wire.
            public FixedList4096Bytes<Vector2> Visible;

            public bool Equals(Frame other) => Revision == other.Revision;
            public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
            {
                s.SerializeValue(ref Revision);
                s.SerializeValue(ref Players);
                s.SerializeValue(ref Count);
                s.SerializeValue(ref Target);
                s.SerializeValue(ref State);
                s.SerializeValue(ref StartTime);
                s.SerializeValue(ref Block);
                s.SerializeValue(ref Offcut);
                byte length = (byte)Visible.Length;
                s.SerializeValue(ref length);
                if (s.IsReader) Visible.Clear();
                for (int i = 0; i < length; i++)
                {
                    Vector2 edges = s.IsReader ? default : Visible[i];
                    s.SerializeValue(ref edges);
                    if (s.IsReader) Visible.Add(edges);
                }
            }
        }

        [SerializeField] private D1TowerStage tower;
        private readonly NetworkVariable<Frame> snapshot = new();
        private SharedCharacterNetworkController character;
        private JumpPermissionManager permissions;
        private bool resetPending, running;
        private double startTime;
        private uint revision;

        private void Awake()
        {
            character = GetComponent<SharedCharacterNetworkController>();
            permissions = GetComponent<JumpPermissionManager>();
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer) resetPending = true;
            else
            {
                snapshot.OnValueChanged += Receive;
                Receive(default, snapshot.Value);
            }
        }

        public override void OnNetworkDespawn()
        {
            snapshot.OnValueChanged -= Receive;
            running = false;
        }

        void IStageRules.ResetForAttempt() => resetPending = true;
        string IStageRules.GetStatus(SharedGamePhase phase, int localSlot) => null;
        bool IStageJumpInput.CanAcceptJump => running && !resetPending &&
            character.IsStageGameplayRunning && tower.State == Phase.Moving;

        void IStageJumpInput.QueueJumpInput(int slot, bool pressed)
        {
            if (!pressed || !IsServer || !running || resetPending || !character.IsStageGameplayRunning) return;
            if (tower.TryDrop(slot)) Publish(character.StageClock);
        }

        private void Publish(double start)
        {
            startTime = start;
            Frame frame = new()
            {
                Revision = ++revision, Players = tower.Players, Count = tower.Count, Target = tower.Target,
                State = tower.State, StartTime = start, Block = tower.Block, Offcut = tower.Offcut
            };
            int first = tower.State == Phase.Cleared ? 0 : Mathf.Max(0, tower.Count - 4);
            for (int i = first; i <= tower.Count; i++)
                frame.Visible.Add(tower.Floors[i]);
            snapshot.Value = frame;
            if (tower.State == Phase.Moving) character.BeginStageTurn();
            tower.Pose(tower.Elapsed);
        }

        private void Receive(Frame previous, Frame current)
        {
            if (current.Visible.Length == 0) return;
            startTime = current.StartTime;
            tower.Restore(current);
        }

        private void Update()
        {
            if (!IsSpawned) return;
            if (!character.IsStageGameplayRunning)
            {
                // StageClock already excludes menu time. Re-basing here would rewind the crane.
                if (character.IsMenuPaused) return;
                running = false;
                if (tower.Count >= 0 && tower.State == Phase.Cleared)
                    tower.Pose(tower.Elapsed + Time.deltaTime);
                return;
            }

            double now = character.StageClock;
            if (!IsServer)
            {
                if (tower.Count >= 0) tower.Pose((float)(now - startTime));
                return;
            }

            if (resetPending)
            {
                if (permissions.PlayerCount < 2 || permissions.PlayerCount > 4) return;
                tower.RestartOnline(permissions.PlayerCount);
                resetPending = false;
                running = true;
                Publish(now);
                return;
            }
            if (!running)
            {
                running = true;
                Publish(now - tower.Elapsed);
            }

            Phase previous = tower.State;
            tower.Advance((float)(now - startTime));
            if (tower.State != previous) Publish(now);
            if (tower.State == Phase.Cleared) character.TryClearStage();
            else if (tower.State == Phase.Missed && tower.Elapsed >= .45f) character.TryFailStage();
        }
    }
}
