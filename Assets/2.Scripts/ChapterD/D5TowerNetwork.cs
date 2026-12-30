using JumpJumpJumpJump.Networking;
using Unity.Netcode;
using UnityEngine;
using static JumpJumpJumpJump.ChapterD.D5TowerStage;

namespace JumpJumpJumpJump.ChapterD
{
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(SharedCharacterNetworkController))]
    public sealed class D5TowerNetwork : NetworkBehaviour, IStageJumpInput, IStageRules
    {
        [SerializeField] private D5TowerStage tower;
        private SharedCharacterNetworkController character;
        private JumpPermissionManager permissions;
        private NetworkList<Lane> lanes;
        private bool resetPending;

        private void Awake()
        {
            character = GetComponent<SharedCharacterNetworkController>();
            permissions = GetComponent<JumpPermissionManager>();
            lanes = new NetworkList<Lane>();
        }

        public override void OnNetworkSpawn() => resetPending = IsServer;
        void IStageRules.ResetForAttempt() => resetPending = IsServer;
        string IStageRules.GetStatus(SharedGamePhase phase, int localSlot) => null;
        bool IStageJumpInput.CanAcceptJump => !resetPending && character.IsStageGameplayRunning &&
            character.LocalPlayerSlot >= 0 && character.LocalPlayerSlot < lanes.Count &&
            lanes[character.LocalPlayerSlot].State == D1TowerStage.Phase.Moving;

        void IStageJumpInput.QueueJumpInput(int slot, bool pressed)
        {
            if (!pressed || !IsServer || resetPending || !character.IsStageGameplayRunning ||
                slot < 0 || slot >= lanes.Count || tower.Lanes[slot].State != D1TowerStage.Phase.Moving) return;
            if (tower.Step(slot, character.StageClock, true)) lanes[slot] = tower.Lanes[slot];
        }

        private void Update()
        {
            if (!IsSpawned || !character.IsStageGameplayRunning) return;
            double now = character.StageClock;
            if (IsServer && resetPending)
            {
                int count = permissions.PlayerCount;
                if (count < 2 || count > 4) return;
                lanes.Clear();
                for (int i = 0; i < count; i++)
                    lanes.Add(tower.Lanes[i] = new Lane { Start = now });
                resetPending = false;
            }

            for (int i = 0; i < lanes.Count; i++)
            {
                if (!IsServer) tower.Lanes[i] = lanes[i];
                else if (tower.Step(i, now, false)) lanes[i] = tower.Lanes[i];
            }
            tower.Present(lanes.Count, character.LocalPlayerSlot, now);
            if (!IsServer || !tower.ResultOver) return;
            if (tower.Success) character.TryClearStage();
            else character.TryFailStage();
        }
    }
}
