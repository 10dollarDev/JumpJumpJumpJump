using JumpJumpJumpJump.Networking;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using JumpBalances = JumpPermissionManager.JumpBalances;

namespace JumpJumpJumpJump.ChapterC
{
    // 무기를 얻는 새 C-1~C-3이 함께 쓰는 부분입니다. 입력·점프·점프권·재시작은 모두 공용 기능을 거칩니다.
    [RequireComponent(typeof(SharedCharacterNetworkController))]
    public abstract class WeaponStageController : NetworkBehaviour, IStageRoleRules, IStageRules, ITwoPlayerJumpTest
    {
        private protected SharedCharacterNetworkController character;
        private protected CoursePhysics actor;
        private bool restoring;
        private int pressedSlot;

        // 공용 경로가 마지막으로 승인한 점프의 색입니다. 아직 없으면 -1입니다.
        private protected int LastColor { get; set; } = -1;
        private protected SharedGamePhase Phase => character.Phase;

        // 스테이지가 점프를 받는 동안에만 참입니다.
        private protected abstract bool AcceptsJump { get; }
        private protected abstract void BeginAttempt();
        private protected abstract void Run();
        private protected virtual void Jumped() { }

        protected virtual void Awake()
        {
            character = GetComponent<SharedCharacterNetworkController>();
            actor = new CoursePhysics(this);
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer) actor.Bind(CanJump, Approved);
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer) actor.Unbind();
        }

        private bool CanJump() => !restoring && actor.Permissions.PlayerCount == 4 && AcceptsJump;

        private void Approved(bool chained)
        {
            LastColor = pressedSlot;
            Jumped();
        }

        bool IStageRoleRules.NeedsSelection => false;
        bool IStageRoleRules.TrySelect(int slot) => false;
        void IStageRoleRules.ResetSelection() { }

        // 점프를 받지 않는 동안의 입력은 점프권을 쓰기 전에 버립니다.
        bool IStageRoleRules.TryHandleSpacePress(int slot)
        {
            if (!CanJump()) return true;
            pressedSlot = slot;
            return false;
        }

        string IStageRules.GetStatus(SharedGamePhase phase, int localSlot)
        {
            if (phase != SharedGamePhase.Playing) return null;
            int players = NetworkManager.GetComponent<RoomConnection>().Players.Count;
            if (players == 2)
                return localSlot == 0 ? "Space: Red    F: Yellow" : "Space: Blue    F: Green";
            if (players == 3)
                return localSlot == 0 ? "Space: Red    F: Green" : localSlot == 1 ? "Space: Blue" : "Space: Yellow";
            return players == 4 ? "" : "2 to 4 players required";
        }

        // 실패와 R은 모두 공용 재시작을 거칩니다. 자리와 점프권은 명단이 준비된 다음 틱에 다시 놓습니다.
        void IStageRules.ResetForAttempt() => restoring = true;

        // 전환 전에 보낸 입력을 버리고 새 자리에서 시작합니다.
        private protected void MoveTo(Vector2 feet, int direction, bool moving, JumpBalances balances)
        {
            character.SetStageSectionPaused(true);
            actor.Move.ResetMovement();
            actor.Resume();
            actor.Place(feet);
            actor.Travel(direction, moving ? 1 : 0);
            GetComponent<NetworkTransform>().Teleport(actor.Body.position, transform.rotation, transform.localScale);
            character.SetStageSectionPaused(false);
            Physics2D.SyncTransforms();
            LastColor = -1;
            actor.Permissions.PublishStageBalances(balances);
        }

        private protected static JumpBalances FullBalances => JumpPermissionManager.GetStartingBalances(4);
        private protected static JumpBalances NoBalances => new() { PlayerCount = 4 };

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || !character.IsStageGameplayRunning) return;
            if (actor.Permissions.PlayerCount != 4)
            {
                actor.Travel(1, 0);
                return;
            }
            if (restoring)
            {
                restoring = false;
                BeginAttempt();
            }
            Run();
        }
    }
}
