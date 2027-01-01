using System;
using JumpJumpJumpJump.Networking;
using Unity.Netcode;
using UnityEngine;
using static JumpJumpJumpJump.ChapterD.D3DuelRun;

namespace JumpJumpJumpJump.ChapterD
{
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(SharedCharacterNetworkController))]
    public sealed class D3DuelNetwork : NetworkBehaviour, IStageJumpInput, IStageRules
    {
        // No per-frame animation traffic. All peers play the same move from the stage clock.
        private struct Frame : INetworkSerializeByMemcpy, IEquatable<Frame>
        {
            public uint Revision;
            public D3DuelRun Run;
            public bool Equals(Frame other) => Revision == other.Revision;
        }

        [SerializeField] private D3DuelStage stage;
        private readonly NetworkVariable<Frame> snapshot = new();
        private readonly System.Random random = new();
        private SharedCharacterNetworkController character;
        private D3DuelRun run;
        private bool resetPending, running;
        private double elapsed;

        private void Awake() => character = GetComponent<SharedCharacterNetworkController>();
        public override void OnNetworkSpawn() => resetPending = IsServer;
        public override void OnNetworkDespawn() => running = false;
        void IStageRules.ResetForAttempt() => resetPending = IsServer;
        string IStageRules.GetStatus(SharedGamePhase phase, int localSlot) =>
            phase == SharedGamePhase.Playing ? string.Empty : null;
        bool IStageJumpInput.CanAcceptJump => running && !resetPending &&
            character.IsStageGameplayRunning && snapshot.Value.Run.State == Phase.Input;

        void IStageJumpInput.QueueJumpInput(int slot, bool pressed)
        {
            if (!IsServer || !pressed || !running || resetPending || !character.IsStageGameplayRunning ||
                run.State != Phase.Input) return;
            // Resolve every assigned slot, including a press by the wrong player.
            if (run.Step(character.StageClock, random, slot)) Publish();
        }

        private void Publish()
        {
            snapshot.Value = new Frame { Revision = snapshot.Value.Revision + 1, Run = run };
        }

        private void Update()
        {
            if (!IsSpawned) return;
            if (!character.IsStageGameplayRunning)
            {
                // Keep the command deadline on the shared, pause-adjusted stage clock.
                if (!character.IsMenuPaused) running = false;
                return;
            }

            double now = character.StageClock;
            if (IsServer)
            {
                if (resetPending)
                {
                    int count = character.ColorCount;
                    if (count < 2 || count > 4) return;
                    run = Begin(count, now, random);
                    resetPending = false;
                    Publish();
                }
                else if (!running)
                {
                    run.Started = now - elapsed;
                    Publish();
                }
                if (run.Step(now, random))
                {
                    if (run.State == Phase.Input) character.BeginStageTurn();
                    Publish();
                }
                elapsed = Math.Max(0, now - run.Started);
                if (elapsed > 1)
                {
                    if (run.State == Phase.Won) character.TryClearStage();
                    if (run.State == Phase.Lost) character.TryFailStage();
                }
            }
            running = true;
            if (snapshot.Value.Revision != 0)
                stage.Show(snapshot.Value.Run, now, character.LocalPlayerSlot, character.ExtraPlayerSlot);
        }
    }
}
