using System;
using JumpJumpJumpJump.Networking;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using static JumpJumpJumpJump.ChapterD.D2BlockRun;

namespace JumpJumpJumpJump.ChapterD
{
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(SharedCharacterNetworkController))]
    public sealed class D2BlockNetwork : NetworkBehaviour, IStageJumpInput, IStageRules
    {
        private struct Frame : INetworkSerializable, IEquatable<Frame>
        {
            public uint Revision;
            public double Start, Step, Limit;
            public int Players, Goal, Lines, Column, Owner, Piece, X, Y, ClearMask;
            public bool Automatic;
            public Phase State;
            public FixedList128Bytes<byte> Cells;
            public bool Equals(Frame other) => Revision == other.Revision;

            public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
            {
                s.SerializeValue(ref Revision);
                s.SerializeValue(ref Start);
                s.SerializeValue(ref Step);
                s.SerializeValue(ref Limit);
                s.SerializeValue(ref Players);
                s.SerializeValue(ref Goal);
                s.SerializeValue(ref Lines);
                s.SerializeValue(ref Column);
                s.SerializeValue(ref Owner);
                s.SerializeValue(ref Piece);
                s.SerializeValue(ref X);
                s.SerializeValue(ref Y);
                s.SerializeValue(ref ClearMask);
                s.SerializeValue(ref Automatic);
                s.SerializeValue(ref State);
                if (s.IsReader) Cells.Clear();
                if (Revision == 0) return;
                for (int i = 0; i < Width * Height + 4; i++)
                {
                    byte value = s.IsReader ? (byte)0 : Cells[i];
                    s.SerializeValue(ref value);
                    if (s.IsReader) Cells.Add(value);
                }
            }
        }

        [SerializeField] private D2BlockStage stage;
        private readonly NetworkVariable<Frame> snapshot = new();
        private SharedCharacterNetworkController character;
        private JumpPermissionManager permissions;
        private bool running, resetPending;
        private double start;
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
            character.IsStageGameplayRunning && stage.Run?.State == Phase.Aim;

        void IStageJumpInput.QueueJumpInput(int slot, bool pressed)
        {
            if (!pressed || !IsServer || !running || resetPending || !character.IsStageGameplayRunning ||
                stage.Run.State != Phase.Aim) return;
            double now = character.StageClock;
            if (stage.Run.Advance(now - start, slot)) Publish(now);
        }

        private void Publish(double when)
        {
            start = when;
            D2BlockRun r = stage.Run;
            Frame f = new()
            {
                Revision = ++revision, Start = start, Step = r.Step, Limit = r.Limit,
                Players = r.Players, Goal = r.Goal, Lines = r.Lines, Column = r.StartColumn,
                Owner = r.Owner, Piece = r.Piece, X = r.X, Y = r.Y, ClearMask = r.ClearMask,
                Automatic = r.Automatic, State = r.State
            };
            foreach (byte cell in r.Grid) f.Cells.Add(cell);
            foreach (byte piece in r.Hand) f.Cells.Add(piece);
            snapshot.Value = f;
            if (r.State == Phase.Aim) character.BeginStageTurn();
        }

        private void Receive(Frame previous, Frame f)
        {
            if (f.Revision == 0) return;
            start = f.Start;
            var r = stage.Run;
            if (r == null || r.Players != f.Players || r.Goal != f.Goal || r.Step != f.Step || r.Limit != f.Limit)
                stage.Run = r = new D2BlockRun(f.Players, f.Goal, f.Step, f.Limit, null);
            r.Lines = f.Lines;
            r.StartColumn = f.Column;
            r.Owner = f.Owner;
            r.Piece = f.Piece;
            r.X = f.X;
            r.Y = f.Y;
            r.ClearMask = f.ClearMask;
            r.Automatic = f.Automatic;
            r.State = f.State;
            r.Elapsed = 0;
            for (int i = 0; i < r.Grid.Length; i++) r.Grid[i] = f.Cells[i];
            for (int i = 0; i < r.Hand.Length; i++) r.Hand[i] = f.Cells[r.Grid.Length + i];
        }

        private void Update()
        {
            if (!IsSpawned) return;
            stage.LocalSlot = character.LocalPlayerSlot;
            if (!character.IsStageGameplayRunning)
            {
                // A menu pause freezes StageClock; resuming must not start another input window.
                if (!character.IsMenuPaused) running = false;
                return;
            }
            double now = character.StageClock;
            if (!IsServer)
            {
                if (stage.Run != null) stage.Run.Elapsed = Math.Max(0, now - start);
                return;
            }
            if (resetPending)
            {
                if (permissions.PlayerCount < 2 || permissions.PlayerCount > 4) return;
                stage.Restart(permissions.PlayerCount);
                resetPending = false;
                running = true;
                Publish(now);
                return;
            }
            var r = stage.Run;
            if (!running)
            {
                running = true;
                Publish(now - r.Elapsed);
            }
            if (r.Advance(now - start)) Publish(now);
            if (r.State == Phase.Won) character.TryClearStage();
            if (r.State == Phase.Lost && r.Elapsed > .8) character.TryFailStage();
        }
    }
}
