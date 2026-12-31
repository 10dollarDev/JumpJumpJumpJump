using System;
using JumpJumpJumpJump.Audio;
using JumpJumpJumpJump.Networking;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using Element = JumpJumpJumpJump.ChapterC.C3StaffLayout.Element;
using Outcome = JumpJumpJumpJump.ChapterC.C3StaffRun.Outcome;

namespace JumpJumpJumpJump.ChapterC
{
    internal struct C3StaffFrame : INetworkSerializable, IEquatable<C3StaffFrame>
    {
        public int tick, attempt, knocks;
        public Vector2 player;
        public bool left, airborne, staff, opened;
        public Element held;
        public Outcome result;
        // 층·발판·늑대마다 한 비트씩 씁니다.
        public ushort bridges, armed, broken, restingPads, facing, asleep, stunned, fallen;
        public FixedList512Bytes<Vector2> wolves;

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref tick);
            s.SerializeValue(ref attempt);
            s.SerializeValue(ref knocks);
            s.SerializeValue(ref player);
            s.SerializeValue(ref left);
            s.SerializeValue(ref airborne);
            s.SerializeValue(ref staff);
            s.SerializeValue(ref held);
            s.SerializeValue(ref result);
            s.SerializeValue(ref opened);
            s.SerializeValue(ref bridges);
            s.SerializeValue(ref armed);
            s.SerializeValue(ref broken);
            s.SerializeValue(ref restingPads);
            s.SerializeValue(ref facing);
            s.SerializeValue(ref asleep);
            s.SerializeValue(ref stunned);
            s.SerializeValue(ref fallen);
            byte count = (byte)wolves.Length;
            s.SerializeValue(ref count);
            if (s.IsReader) wolves.Clear();
            for (int i = 0; i < count; i++)
            {
                Vector2 value = s.IsReader ? default : wolves[i];
                s.SerializeValue(ref value);
                if (s.IsReader) wolves.Add(value);
            }
        }

        public bool Equals(C3StaffFrame other) => tick == other.tick && attempt == other.attempt && result == other.result;
    }

    // 불과 얼음 발판으로 늑대를 기절시키거나 피하며 유적을 내려가 지팡이를 줍고, 살아남은 늑대를 피해 나갑니다.
    [DefaultExecutionOrder(100)]
    public sealed class C3StaffStageController : WeaponStageController
    {
        [SerializeField] private C3StaffLayout layout;
        [SerializeField] private C3StaffView view;

        private readonly NetworkVariable<C3StaffFrame> state = new();
        private C3StaffRun.Course course;
        private C3StaffRun run;
        private int attempt;
        private bool wolfNearby;

        internal C3StaffFrame Shown => state.Value;

        protected override void Awake()
        {
            base.Awake();
            course = layout.Read();
            view.Bind(course, transform.Find("Chick Art").GetComponent<SpriteRenderer>());
        }

        private protected override bool AcceptsJump => run?.CanJump == true;

        // 중간 저장은 없습니다. 실패와 R은 점프권 4개로 1층부터 다시 시작합니다.
        private protected override void BeginAttempt()
        {
            attempt++;
            wolfNearby = false;
            run = new C3StaffRun(course, layout, actor);
            MoveTo(run.StartFeet, 1, true, FullBalances);
            state.Value = Snapshot();
        }

        private protected override void Run()
        {
            if (run == null || run.Result != Outcome.Playing) return;
            C3StaffFrame before = state.Value;
            run.Advance();
            C3StaffFrame now = Snapshot();
            bool nearby = Nearby(now);
            if (nearby && !wolfNearby) actor.Permissions.PlayApprovedEffect(SoundIds.WolfApproach);
            wolfNearby = nearby;
            if (before.opened != now.opened || ((before.bridges ^ now.bridges) >> run.Player.Floor & 1) != 0) actor.Permissions.PlayApprovedEffect(SoundIds.Gate);
            if (before.broken != now.broken) actor.Permissions.PlayApprovedEffect(SoundIds.Collision);
            if (before.knocks != now.knocks) actor.Permissions.PlayApprovedEffect(SoundIds.Stomp);
            if (before.held != now.held && now.held != Element.None) actor.Permissions.PlayApprovedEffect(SoundIds.Button);
            if (before.staff != now.staff) actor.Permissions.PlayApprovedEffect(SoundIds.Success);
            state.Value = now;
            character.ReportStageResult(run.Result == Outcome.Cleared, run.Result switch
            {
                Outcome.Fall => SoundIds.Fall,
                Outcome.Wolf or Outcome.Spikes => SoundIds.Hit,
                _ => null
            });
        }

        private C3StaffFrame Snapshot()
        {
            var f = new C3StaffFrame
            {
                tick = run.Tick, attempt = attempt, knocks = run.KnockCount, player = Point(run.Player), left = run.Player.Direction < 0,
                airborne = !run.Player.Grounded, staff = run.HasStaff, held = run.Held, result = run.Result, opened = run.DoorsOpen,
                bridges = run.Bridges, armed = run.Armed, broken = run.Broken
            };
            for (int i = 0; i < course.Pads.Length; i++)
                if (!run.PadReady(i)) f.restingPads |= (ushort)(1 << i);
            for (int i = 0; i < run.Wolves.Length; i++)
            {
                var wolf = run.Wolves[i];
                f.wolves.Add(Point(wolf));
                if (wolf.Direction < 0) f.facing |= (ushort)(1 << i);
                if (wolf.Asleep) f.asleep |= (ushort)(1 << i);
                if (wolf.Stunned(run.Tick)) f.stunned |= (ushort)(1 << i);
                if (wolf.Fallen) f.fallen |= (ushort)(1 << i);
            }
            return f;
        }

        private static Vector2 Point(C3StaffRun.Runner runner) => new((float)runner.X, (float)runner.Y);

        // 깨어 있는 늑대가 같은 층 가까이에 있을 때만 발소리를 냅니다.
        private static bool Nearby(in C3StaffFrame f)
        {
            for (int i = 0; i < f.wolves.Length; i++)
            {
                Vector2 gap = f.wolves[i] - f.player;
                if (((f.asleep | f.stunned | f.fallen) >> i & 1) == 0 && Mathf.Abs(gap.x) < 360 && Mathf.Abs(gap.y) < 90) return true;
            }
            return false;
        }

        private void LateUpdate()
        {
            if (!IsSpawned) return;
            C3StaffFrame frame = state.Value;
            bool running = character.IsStageGameplayRunning;
            AudioManager.SetStageLoop(SoundIds.WolfFootsteps, running && Nearby(frame));
            view.Present(frame, running);
        }

        public override void OnNetworkDespawn()
        {
            base.OnNetworkDespawn();
            AudioManager.SetStageLoop(SoundIds.WolfFootsteps, false);
            run = null;
        }

        public override void OnDestroy()
        {
            AudioManager.SetStageLoop(SoundIds.WolfFootsteps, false);
            base.OnDestroy();
        }
    }
}
