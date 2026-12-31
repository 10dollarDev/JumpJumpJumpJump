using JumpJumpJumpJump.Audio;
using JumpJumpJumpJump.Networking;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    internal enum C3CostMode : byte { Survey, Map, Hurt, Choose, Strike, Victory, Done }

    internal struct C3CostFrame : INetworkSerializeByMemcpy
    {
        public C3CostMode mode;
        public byte map, health, bossHealth, attribute, weapon, shut;
        public byte turnsLeft, dropped; // 보스에게 남은 턴, 방금 죽으면서 잃은 코스트 수입니다.
        public sbyte lastColor, zone, wrongSlot;
        public bool airborne, left;
        public bool opening; // 맵에 들어가기 전, 주먹으로 시작하는 첫 턴입니다.
        public int tick, clock, attempt, wrongUntil, guardUntil;
        public int coins, lostCoins, spentRefills; // 잃은 코스트도 coins에 남아 다시 나오지 않습니다.
        public int zoneClock, firstFoothold, secondFoothold;
        public int firstLever, secondLever, thirdLever;
        // 늑대마다 한 비트씩 씁니다. 기절한 늑대는 그 자리에 누워 있고, 치워진 늑대는 보이지 않습니다.
        public byte wolvesLeft, wolvesAwake, wolvesOut, wolvesGone;
        public FixedList128Bytes<Vector2> wolves;

        internal readonly int Cost
        {
            get
            {
                int count = 0;
                for (int rest = coins & ~lostCoins; rest != 0; rest &= rest - 1) count++;
                return count;
            }
        }

        // 스위치를 밟은 때의 맵 시계입니다. 0이면 아직 밟지 않았습니다.
        internal readonly int LeverClock(int index) => index == 0 ? firstLever : index == 1 ? secondLever : thirdLever;

        internal void SetLever(int index, int clock)
        {
            if (index == 0) firstLever = clock;
            else if (index == 1) secondLever = clock;
            else thirdLever = clock;
        }

        internal readonly bool Allows(int slot) => Cost >= C3CostStageController.Price[slot];
    }

    // 보스를 쫓으며 코스트를 모으고, 보스 앞에서 공격을 고르는 턴의 순서를 호스트가 정합니다.
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(SharedCharacterNetworkController))]
    public sealed partial class C3CostStageController : NetworkBehaviour, IStageRoleRules, IStageRules, ITwoPlayerJumpTest
    {
        internal const int MaxHealth = 4, BossHealth = 36, TurnLimit = 4;
        internal const int SurveyTicks = 150, ZoomTicks = 45, HurtTicks = 45;
        internal const int ChooseDelay = 25, HitTick = 70, FleeTick = 100, StrikeTicks = 145, VictoryTicks = 130;
        private const int GuardTicks = 50;

        // 빨강 검, 파랑 활, 노랑 지팡이, 초록 주먹 순서입니다. 지팡이는 항상 한 번에 쓰러뜨리고, 주먹은 턴만 넘깁니다.
        internal static readonly int[] Price = { 4, 8, 12, 0 }, Damage = { 6, 12, BossHealth, 0 };

        public C3CostLayout[] maps;
        [Tooltip("보스전을 시작할 때 서는 자리")] public Transform stand;
        [SerializeField] private C3CostView view;

        private readonly NetworkVariable<C3CostFrame> state = new();
        private C3CostFrame current;
        private SharedCharacterNetworkController character;
        private CoursePhysics actor;
        private bool restoring, chosen;
        private int pressedSlot, unseenMaps;

        internal C3CostFrame Shown => state.Value;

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
            AudioManager.SetStageLoop(SoundIds.WolfFootsteps, false);
        }

        // 도착 직전에 누른 점프가 공격 선택으로 이어지지 않도록 잠깐 기다립니다.
        private bool CanJump() => !restoring && !chosen && actor.Permissions.PlayerCount == 4
            && (current.mode == C3CostMode.Map || current.mode == C3CostMode.Choose && current.tick >= ChooseDelay);

        bool IStageRoleRules.NeedsSelection => false;
        bool IStageRoleRules.TrySelect(int slot) => false;
        void IStageRoleRules.ResetSelection() { }

        // 코스트가 모자란 공격은 점프권을 쓰기 전에 여기서 막습니다.
        bool IStageRoleRules.TryHandleSpacePress(int slot)
        {
            if (!CanJump()) return true;
            if (current.mode == C3CostMode.Choose && !current.Allows(slot))
            {
                current.wrongSlot = (sbyte)slot;
                current.wrongUntil = current.tick + 30;
                actor.Permissions.PlayApprovedEffect(SoundIds.Incorrect);
                return true;
            }
            pressedSlot = slot;
            return false;
        }

        // 공용 경로가 승인한 점프만 색 코스트와 공격 선택에 씁니다.
        private void Approved(bool chained)
        {
            current.lastColor = (sbyte)pressedSlot;
            if (current.mode == C3CostMode.Choose) chosen = true;
        }

        string IStageRules.GetStatus(SharedGamePhase phase, int localSlot)
        {
            return phase == SharedGamePhase.Playing ? character.Colors?.LocalKeyHint() : null;
        }

        // R과 체력 0은 공용 재시작을 거쳐 보스전 처음으로 돌아갑니다.
        void IStageRules.ResetForAttempt()
        {
            restoring = true;
            chosen = false;
        }

        private void Change(C3CostMode mode)
        {
            current.mode = mode;
            current.tick = current.wrongUntil = 0;
        }

        // 전환 전에 보낸 입력을 버리고 전원 점프권 1개로 새 자리에서 시작합니다.
        private void MoveTo(Vector2 feet, int direction, bool moving)
        {
            character.SetStageSectionPaused(true);
            actor.Move.ResetMovement();
            actor.Resume();
            actor.Jump.AllowUphillContact = true; // 발판 모서리에 걸쳐 착지해도 바로 점프합니다.
            actor.Move.CourseControlsDirection = true; // 방향 전환은 TurnAtWall이 맡습니다.
            actor.Place(feet);
            actor.Travel(direction, moving ? 1 : 0);
            GetComponent<NetworkTransform>().Teleport(actor.Body.position, transform.rotation, transform.localScale);
            character.SetStageSectionPaused(false);
            Physics2D.SyncTransforms();
            actor.Permissions.PublishStageBalances(JumpPermissionManager.GetStartingBalances(4));
        }

        // 코스트 없이 보스 앞에서 시작해, 공격을 고르고 때리는 순서를 먼저 보여 줍니다.
        private void BeginBattle()
        {
            current = new C3CostFrame
            {
                health = MaxHealth, bossHealth = BossHealth, attempt = current.attempt + 1, lastColor = -1, zone = -1, wrongSlot = -1,
                opening = true, turnsLeft = TurnLimit
            };
            chosen = false;
            unseenMaps = 0;
            Change(C3CostMode.Choose);
            MoveTo(stand.position, 1, false);
        }

        // 세 맵이 모두 나오기 전에는 겹치지 않고, 방금 한 맵이 바로 이어지지도 않습니다.
        private int NextMap(bool first)
        {
            if (unseenMaps == 0) unseenMaps = (1 << maps.Length) - 1;
            int next;
            do next = Random.Range(0, maps.Length);
            while ((unseenMaps & 1 << next) == 0 || !first && next == current.map);
            unseenMaps &= ~(1 << next);
            return next;
        }

        private void BeginMap(bool first)
        {
            current = new C3CostFrame
            {
                mode = C3CostMode.Survey, map = (byte)NextMap(first), health = current.health, bossHealth = current.bossHealth,
                turnsLeft = current.turnsLeft,
                attempt = current.attempt + 1, lastColor = -1, zone = -1, wrongSlot = -1
            };
            var map = maps[current.map];
            map.gameObject.SetActive(true);
            map.ApplyShapes(current);
            ClearRunTimers();
            PlaceWolves(map);
            MoveTo(map.entrance.position, 1, false);
        }

        private void StartRunning(int direction)
        {
            Change(C3CostMode.Map);
            actor.Travel(direction);
        }

        // 이 맵에서 모은 코스트의 절반을 잃습니다. 홀수면 하나를 더 남깁니다.
        private void Mistake(string sound)
        {
            current.health--;
            current.dropped = (byte)(current.Cost / 2);
            for (int bit = 1, left = current.dropped; left > 0; bit <<= 1)
            {
                if ((current.coins & ~current.lostCoins & bit) == 0) continue;
                current.lostCoins |= bit;
                left--;
            }
            if (current.health == 0)
            {
                character.TryFailStage(sound);
                return;
            }
            actor.Permissions.PlayApprovedEffect(sound);
            Change(C3CostMode.Hurt);
            holdFeet = actor.Feet;
        }

        // 지나온 길은 그대로 두고 마지막으로 밟은 안전한 자리에서 이어 갑니다.
        private void Continue()
        {
            var map = maps[current.map];
            RehangMissedCoins(map);
            var spot = map.safeSpots[safeSpot];
            SendWolvesHome(map, spot);
            current.attempt++;
            current.lastColor = current.zone = -1;
            current.guardUntil = current.clock + GuardTicks;
            MoveTo((Vector2)map.transform.position + spot.feet + Vector2.up * .02f, spot.direction, true);
            StartRunning(spot.direction);
        }

        private void BeginChoice(C3CostLayout map)
        {
            Change(C3CostMode.Choose);
            chosen = false;
            current.zone = -1;
            current.attribute = 0;
            MoveTo(new Vector2(actor.Feet.x, map.attackPoint.position.y + .02f), 1, false);
            actor.Permissions.PlayApprovedEffect(SoundIds.Success);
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
                BeginBattle();
            }
            current.tick++;
            switch (current.mode)
            {
                case C3CostMode.Survey:
                    if (current.tick >= SurveyTicks) StartRunning(1);
                    break;
                case C3CostMode.Map:
                    RunMap();
                    break;
                case C3CostMode.Hurt:
                    actor.Guide(holdFeet);
                    if (current.tick >= HurtTicks) Continue();
                    break;
                case C3CostMode.Choose:
                    if (!chosen) break;
                    chosen = false;
                    current.weapon = (byte)current.lastColor;
                    Change(C3CostMode.Strike);
                    break;
                case C3CostMode.Strike:
                    RunStrike();
                    break;
                case C3CostMode.Victory:
                    if (current.tick >= VictoryTicks && character.TryClearStage()) Change(C3CostMode.Done);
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
                current.bossHealth = (byte)Mathf.Max(0, current.bossHealth - Damage[current.weapon]);
                if (!current.opening) current.turnsLeft--; // 주먹으로 시작하는 첫 턴은 세지 않습니다.
                actor.Permissions.PlayApprovedEffect(SoundIds.BossHit);
            }
            if (current.tick <= HitTick) return;
            if (current.bossHealth == 0)
            {
                Change(C3CostMode.Victory);
                return;
            }
            if (current.tick == FleeTick) actor.Permissions.PlayApprovedEffect(SoundIds.Departure);
            if (current.tick < StrikeTicks) return;
            if (current.turnsLeft == 0) character.TryFailStage();
            else BeginMap(current.opening);
        }

        private void LateUpdate()
        {
            if (!IsSpawned) return;
            view.Present(state.Value, character.Phase);
            AudioManager.SetStageLoop(SoundIds.WolfFootsteps, character.IsStageGameplayRunning && WolfNearby(state.Value));
        }

        public override void OnDestroy()
        {
            AudioManager.SetStageLoop(SoundIds.WolfFootsteps, false);
            base.OnDestroy();
        }
    }
}
