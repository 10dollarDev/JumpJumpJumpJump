using JumpJumpJumpJump.Audio;
using JumpJumpJumpJump.Networking;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    internal enum C3Mode : byte { Choose, Depart, Map, Hurt, Strike, Victory, Done }

    internal struct C3Frame : INetworkSerializeByMemcpy
    {
        public C3Mode mode;
        public byte map, health, won, attribute;
        public sbyte lastColor, zone, wrongSlot;
        public bool healed, airborne, left;
        public int tick, attempt, wrongUntil;
        public int cleared, opening, spentRefills;
        public int zoneTick, attributeTick, firstFoothold, secondFoothold;

        internal readonly int Level => (won & 1) + (won >> 1 & 1) + (won >> 2 & 1);
        internal readonly bool Allows(int slot) => slot < 3 ? (won & 1 << slot) == 0 : !healed && health < C3RaidStageController.MaxHealth;
    }

    // 행동을 고르고, 맵을 돌파하고, 도착하면 공격하는 턴의 순서를 호스트가 정합니다.
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(SharedCharacterNetworkController))]
    public sealed partial class C3RaidStageController : NetworkBehaviour, IStageRoleRules, IStageRules, ITwoPlayerJumpTest
    {
        internal const int MaxHealth = 3, Heal = 3;
        internal const int DepartTicks = 75, HurtTicks = 45, HitTick = 70, StrikeTicks = 130, VictoryTicks = 130;
        private const int AllAttacks = 7;

        [Tooltip("검, 활, 마법, 회복 순서")] public C3RaidLayout[] maps;
        [Tooltip("행동을 고를 때 서는 자리")] public Transform stand;
        [SerializeField] private C3RaidView view;

        private readonly NetworkVariable<C3Frame> state = new();
        private C3Frame current;
        private SharedCharacterNetworkController character;
        private CoursePhysics actor;
        private bool restoring, chosen;
        private int pressedSlot;

        internal C3Frame Shown => state.Value;

        private void Awake()
        {
            character = GetComponent<SharedCharacterNetworkController>();
            actor = new CoursePhysics(this);
            view.Bind(this, transform);
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer) actor.Bind(CanJump, Approved);
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer) actor.Unbind();
        }

        private bool CanJump() => !restoring && !chosen && actor.Permissions.PlayerCount == 4
            && current.mode is C3Mode.Choose or C3Mode.Map;

        bool IStageRoleRules.NeedsSelection => false;
        bool IStageRoleRules.TrySelect(int slot) => false;
        void IStageRoleRules.ResetSelection() { }

        // 고를 수 없는 행동은 점프권을 쓰기 전에 여기서 막습니다.
        bool IStageRoleRules.TryHandleSpacePress(int slot)
        {
            if (!CanJump()) return true;
            if (current.mode == C3Mode.Choose && !current.Allows(slot))
            {
                current.wrongSlot = (sbyte)slot;
                current.wrongUntil = current.tick + 30;
                actor.Permissions.PlayApprovedEffect(SoundIds.Incorrect);
                return true;
            }
            pressedSlot = slot;
            return false;
        }

        // 공용 경로가 승인한 점프만 색 과녁과 행동 선택에 씁니다.
        private void Approved(bool chained)
        {
            current.lastColor = (sbyte)pressedSlot;
            if (current.mode == C3Mode.Choose) chosen = true;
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

        // R과 체력 0은 공용 재시작을 거쳐 보스전 처음으로 돌아갑니다.
        void IStageRules.ResetForAttempt()
        {
            restoring = true;
            chosen = false;
        }

        private void Change(C3Mode mode)
        {
            current.mode = mode;
            current.tick = current.wrongUntil = 0;
        }

        // 전환 전에 보낸 입력을 버리고 새 자리에서 시작합니다.
        private void MoveTo(Vector2 feet, int emptySlot)
        {
            character.SetStageSectionPaused(true);
            actor.Move.ResetMovement();
            actor.Resume();
            actor.Jump.AllowUphillContact = true; // 발판 모서리에 걸쳐 착지해도 바로 점프합니다.
            actor.Move.CourseControlsDirection = true; // 방향 전환은 TurnAtWalls가 맡습니다.
            actor.Place(feet);
            GetComponent<NetworkTransform>().Teleport(actor.Body.position, transform.rotation, transform.localScale);
            character.SetStageSectionPaused(false);
            Physics2D.SyncTransforms();
            var stock = JumpPermissionManager.GetStartingBalances(4);
            if (emptySlot >= 0) stock.Set(emptySlot, 0);
            actor.Permissions.PublishStageBalances(stock);
        }

        private void BeginChoice()
        {
            Change(C3Mode.Choose);
            chosen = false;
            current.attempt++;
            MoveTo(stand.position, -1);
            actor.Travel(1, 0);
        }

        private void BeginMap()
        {
            current = new C3Frame
            {
                mode = C3Mode.Map, map = current.map, health = current.health, won = current.won, healed = current.healed,
                attempt = current.attempt + 1, lastColor = -1, zone = -1, wrongSlot = -1
            };
            var map = maps[current.map];
            map.ApplyShapes(current, current.Level);
            ClearRunTimers();
            // 행동을 고른 사람은 그 점프로 이미 하나를 썼습니다. 실수한 뒤에도 같은 조건입니다.
            MoveTo(map.entrance.position, current.map);
            previousFeet = LocalFeet(map);
        }

        private void Mistake(string sound)
        {
            current.health--;
            if (current.health == 0)
            {
                character.TryFailStage(sound);
                return;
            }
            actor.Permissions.PlayApprovedEffect(sound);
            Change(C3Mode.Hurt);
            holdFeet = actor.Feet;
        }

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
                current = new C3Frame { health = MaxHealth, attempt = current.attempt, lastColor = -1, zone = -1, wrongSlot = -1 };
                BeginChoice();
            }
            current.tick++;
            switch (current.mode)
            {
                case C3Mode.Choose:
                    if (!chosen) break;
                    chosen = false;
                    current.map = (byte)current.lastColor;
                    actor.Permissions.PlayApprovedEffect(SoundIds.Departure);
                    Change(C3Mode.Depart);
                    break;
                case C3Mode.Depart:
                    if (current.tick >= DepartTicks) BeginMap();
                    break;
                case C3Mode.Map:
                    RunMap();
                    break;
                case C3Mode.Hurt:
                    actor.Guide(holdFeet);
                    if (current.tick >= HurtTicks) BeginMap();
                    break;
                case C3Mode.Strike:
                    RunStrike();
                    break;
                case C3Mode.Victory:
                    if (current.tick >= VictoryTicks && character.TryClearStage()) Change(C3Mode.Done);
                    break;
            }
            current.airborne = !actor.Grounded;
            current.left = actor.Direction < 0;
            state.Value = current;
        }

        private void RunStrike()
        {
            if (current.tick == HitTick)
            {
                if (current.map == Heal)
                {
                    current.healed = true;
                    current.health = (byte)Mathf.Min(MaxHealth, current.health + 1);
                    actor.Permissions.PlayApprovedEffect(SoundIds.TeamRecovery);
                }
                else
                {
                    current.won |= (byte)(1 << current.map);
                    actor.Permissions.PlayApprovedEffect(SoundIds.BossHit);
                }
            }
            if (current.tick < StrikeTicks) return;
            if (current.won == AllAttacks) Change(C3Mode.Victory);
            else BeginChoice();
        }

        private void LateUpdate()
        {
            if (IsSpawned) view.Present(state.Value, character.Phase);
        }
    }
}
