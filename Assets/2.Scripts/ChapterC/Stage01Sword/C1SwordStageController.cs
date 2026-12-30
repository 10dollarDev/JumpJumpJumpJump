using JumpJumpJumpJump.Audio;
using JumpJumpJumpJump.Networking;
using Unity.Netcode;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    internal enum C1SwordMode : byte { Arrive, Talk, Drop, Dungeon, Return, Enter, Done }

    internal struct C1SwordFrame : INetworkSerializeByMemcpy
    {
        public C1SwordMode mode;
        public bool airborne, left, sword;
        public int tick, clock, attempt;
        // 스위치가 눌린 때의 던전 시계입니다. 0이면 아직입니다.
        public int refillPressed, swordPressed, swordTaken;
        public ulong refills;
    }

    // 문지기에게 막힌 뒤 던전에서 검을 얻어 돌아오는 순서를 호스트가 정합니다.
    [DefaultExecutionOrder(100)]
    public sealed class C1SwordStageController : WeaponStageController
    {
        internal const int TalkTicks = 120, ReturnTicks = 125, OpenTick = 60;
        private const float DropDepth = 4.2f;

        [SerializeField] private C1SwordLayout layout;
        [SerializeField] private C1SwordView view;

        private readonly NetworkVariable<C1SwordFrame> state = new();
        private C1SwordFrame current;

        internal C1SwordLayout Layout => layout;
        internal C1SwordFrame Shown => state.Value;

        protected override void Awake()
        {
            base.Awake();
            view.Bind(this, transform);
        }

        private protected override bool AcceptsJump => current.mode == C1SwordMode.Dungeon;

        private void Change(C1SwordMode mode)
        {
            current.mode = mode;
            current.tick = 0;
        }

        // 문지기의 첫마디는 한 번만 듣고, 던전에서 실패하면 던전 입구부터 다시 시작합니다.
        private protected override void BeginAttempt()
        {
            if (current.mode is C1SwordMode.Drop or C1SwordMode.Dungeon) BeginDungeon();
            else if (current.sword) BeginReturn();
            else
            {
                current = new C1SwordFrame { attempt = current.attempt + 1 };
                layout.trapdoor.enabled = true;
                MoveTo(layout.arrive.position, 1, true, FullBalances);
            }
        }

        private void BeginDungeon()
        {
            current = new C1SwordFrame { mode = C1SwordMode.Dungeon, attempt = current.attempt + 1 };
            layout.trapdoor.enabled = true;
            MoveTo(layout.entrance.position, 1, true, FullBalances);
        }

        private void BeginReturn()
        {
            current = new C1SwordFrame { mode = C1SwordMode.Return, sword = true, attempt = current.attempt + 1 };
            layout.trapdoor.enabled = true;
            MoveTo(layout.stop.position, 1, false, FullBalances);
        }

        private protected override void Run()
        {
            current.tick++;
            switch (current.mode)
            {
                case C1SwordMode.Arrive:
                    if (actor.Feet.x < layout.stop.position.x) break;
                    actor.Travel(1, 0);
                    actor.Permissions.PlayApprovedEffect(SoundIds.Npc);
                    Change(C1SwordMode.Talk);
                    break;
                case C1SwordMode.Talk:
                    if (current.tick < TalkTicks) break;
                    layout.trapdoor.enabled = false;
                    actor.Permissions.PlayApprovedEffect(SoundIds.Gate);
                    Change(C1SwordMode.Drop);
                    break;
                case C1SwordMode.Drop:
                    if (actor.Feet.y < layout.stop.position.y - DropDepth) BeginDungeon();
                    break;
                case C1SwordMode.Dungeon:
                    RunDungeon();
                    break;
                case C1SwordMode.Return:
                    if (current.tick == 1) actor.Permissions.PlayApprovedEffect(SoundIds.Npc);
                    if (current.tick == OpenTick) actor.Permissions.PlayApprovedEffect(SoundIds.Gate);
                    if (current.tick < ReturnTicks) break;
                    actor.Travel(1);
                    Change(C1SwordMode.Enter);
                    break;
                case C1SwordMode.Enter:
                    if (actor.Feet.x >= layout.door.position.x && character.TryClearStage()) Change(C1SwordMode.Done);
                    break;
            }
            current.airborne = !actor.Grounded;
            current.left = actor.Direction < 0;
            state.Value = current;
        }

        private void RunDungeon()
        {
            current.clock++;
            Collider2D body = actor.Jump.InteractionCollider;
            if (actor.Feet.y < layout.fallLimit.position.y)
            {
                character.TryFailStage(SoundIds.Fall);
                return;
            }
            foreach (var spike in layout.spikes)
            {
                if (!JumpPermissionPickup.Touching(body, spike)) continue;
                character.TryFailStage(SoundIds.Hit);
                return;
            }
            if (HitByHammer(body.bounds))
            {
                character.TryFailStage(SoundIds.Hit);
                return;
            }
            if (Open(layout.refillCage, ref current.refillPressed, body))
                JumpPermissionPickup.CollectOnce(actor.Permissions, ref current.refills, 0, true, null);
            for (int i = 0; i < layout.refills.Length; i++)
                JumpPermissionPickup.CollectOnce(actor.Permissions, ref current.refills, i + 1,
                    JumpPermissionPickup.Touching(body, layout.refills[i]), null);
            if (!current.sword && Open(layout.swordCage, ref current.swordPressed, body))
            {
                current.sword = true;
                current.swordTaken = current.clock;
                actor.Permissions.PlayApprovedEffect(SoundIds.Success);
            }
            if (current.sword && JumpPermissionPickup.Touching(body, layout.exit)) BeginReturn();
        }

        // 던전 시계로만 움직이므로 재시작해도 박자가 같습니다.
        private bool HitByHammer(Bounds body)
        {
            Vector2 origin = layout.entrance.parent.position;
            const float half = C1SwordLayout.HammerHalf;
            foreach (var hammer in layout.hammers)
            {
                Vector2 at = origin + hammer.At(current.clock * C1SwordLayout.Tick);
                if (body.max.x > at.x - half && body.min.x < at.x + half && body.max.y > at.y - half && body.min.y < at.y + half) return true;
            }
            return false;
        }

        // 스위치 자리를 지나면 누르고, 떨어지는 물건에 닿았는지 알려 줍니다.
        private bool Open(C1SwordLayout.Cage cage, ref int pressedAt, Collider2D body)
        {
            if (pressedAt == 0 && JumpPermissionPickup.Touching(body, cage.trigger))
            {
                pressedAt = current.clock;
                actor.Permissions.PlayApprovedEffect(SoundIds.Button);
            }
            return cage.Falling(pressedAt, current.clock) && JumpPermissionPickup.Touching(body, cage.item);
        }

        private void LateUpdate()
        {
            if (IsSpawned) view.Present(state.Value, Phase);
        }
    }
}
