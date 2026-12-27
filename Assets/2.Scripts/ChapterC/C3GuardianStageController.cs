using System;
using System.Collections.Generic;
using JumpJumpJumpJump.Audio;
using JumpJumpJumpJump.Networking;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using static JumpJumpJumpJump.ChapterC.C3GuardianRun;

namespace JumpJumpJumpJump.ChapterC
{
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(SharedCharacterNetworkController), typeof(JumpPermissionManager))]
    public sealed class C3GuardianStageController : NetworkBehaviour, IStageJumpInput
    {
        // Only send currently visible attacks. A negative kind denotes the warning before impact.
        internal struct Frame : INetworkSerializable, IEquatable<Frame>
        {
            public Vector2 Feet;
            public int Tick;
            public float Lava, PatternTime;
            public ushort Spent;
            public byte Room, Broken, SpecialIn;
            public bool Left, Airborne, Open, Enraged, Armed;
            public Pattern Pattern;
            public Outcome Result;
            public FixedList512Bytes<Vector4> Effects;
            public FixedList64Bytes<Vector2> Monsters;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Tick);
                serializer.SerializeValue(ref Feet);
                serializer.SerializeValue(ref Lava);
                serializer.SerializeValue(ref PatternTime);
                serializer.SerializeValue(ref Spent);
                serializer.SerializeValue(ref Room);
                serializer.SerializeValue(ref Broken);
                serializer.SerializeValue(ref SpecialIn);
                serializer.SerializeValue(ref Left);
                serializer.SerializeValue(ref Airborne);
                serializer.SerializeValue(ref Open);
                serializer.SerializeValue(ref Enraged);
                serializer.SerializeValue(ref Armed);
                serializer.SerializeValue(ref Pattern);
                serializer.SerializeValue(ref Result);
                byte count = (byte)Effects.Length;
                serializer.SerializeValue(ref count);
                if (serializer.IsReader) Effects.Clear();
                for (int i = 0; i < count; i++)
                {
                    Vector4 v = serializer.IsReader ? default : Effects[i];
                    serializer.SerializeValue(ref v);
                    if (serializer.IsReader) Effects.Add(v);
                }
                count = (byte)Monsters.Length;
                serializer.SerializeValue(ref count);
                if (serializer.IsReader) Monsters.Clear();
                for (int i = 0; i < count; i++)
                {
                    Vector2 v = serializer.IsReader ? default : Monsters[i];
                    serializer.SerializeValue(ref v);
                    if (serializer.IsReader) Monsters.Add(v);
                }
            }

            public bool Equals(Frame other) => Tick == other.Tick && Room == other.Room && Result == other.Result;
        }

        [SerializeField] private C3GuardianView view;
        private readonly NetworkVariable<Frame> state = new();
        private readonly Queue<(int slot, bool pressed)> jumps = new();
        private PlayerJump jumpSettings;
        private SharedCharacterNetworkController character;
        private JumpPermissionManager permissions;
        private C3GuardianRun run;
        private Arena[] rooms;
        private double accumulator, speed;

        bool IStageJumpInput.CanAcceptJump => run?.CanJump == true;
        void IStageJumpInput.QueueJumpInput(int slot, bool pressed)
        {
            if (IsSpawned && IsServer && character.IsStageGameplayRunning && run?.Result == Outcome.Playing)
                jumps.Enqueue((slot, pressed));
        }

        private void Awake()
        {
            jumpSettings = GetComponent<PlayerJump>();
            character = GetComponent<SharedCharacterNetworkController>();
            permissions = GetComponent<JumpPermissionManager>();
            C3GuardianLayout layout = view.GetComponent<C3GuardianLayout>();
            rooms = new[] { layout.Read(layout.armor), layout.Read(layout.core) };
            speed = Math.Round(GetComponent<PlayerMove>().MoveSpeed / C3GuardianLayout.Unit, 3);
            view.Bind(rooms, transform.Find("Chick Art").GetComponent<SpriteRenderer>());
        }

        public override void OnNetworkSpawn()
        {
            character.StageStateChanged += StageChanged;
            StageChanged();
        }

        public override void OnNetworkDespawn()
        {
            character.StageStateChanged -= StageChanged;
            ResetCombat();
        }

        private void ResetCombat()
        {
            jumps.Clear();
            accumulator = 0;
            run = null;
        }

        private void StageChanged()
        {
            if (character.Phase != SharedGamePhase.Playing) { jumps.Clear(); run?.CancelJumpHold(); accumulator = 0; }
            if (!IsServer || character.Phase != SharedGamePhase.Loading) return;
            ResetCombat();
            state.Value = default;
        }

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || !character.IsStageGameplayRunning) return;
            if (run == null)
            {
                if (permissions.PlayerCount is < 2 or > 4) return;
                run = new C3GuardianRun(rooms, permissions.PlayerCount, speed, (uint)Environment.TickCount);
                run.Player.Hold = new ChapterCJumpHold(jumpSettings);
            }
            accumulator += Time.fixedDeltaTime + 1e-9;
            while (accumulator >= StepSeconds && run.Result is Outcome.Playing or Outcome.Transition)
            {
                accumulator -= StepSeconds;
                int[] n = run.Remaining;
                while (jumps.Count > 0)
                {
                    var (slot, pressed) = jumps.Dequeue();
                    if (!pressed) { run.ReleaseJump(slot); continue; }
                    if (!run.Jump(slot)) continue;
                    permissions.PublishStageBalances(n[0], n[1], n[2], n[3]);
                    permissions.PlayApprovedActionSound(slot);
                }
                int damage = run.Damage, stomps = run.Stomps, recovery = run.Recoveries;
                double pattern = run.PatternAt;
                run.Step();
                if (damage != run.Damage) permissions.PlayApprovedEffect(SoundIds.BossHit);
                if (run.Stomps != stomps) permissions.PlayApprovedEffect(SoundIds.Stomp);
                if (run.PatternAt != pattern && run.Current != Pattern.Break) permissions.PlayApprovedEffect(SoundIds.Warning);
                if (run.Recoveries != recovery) permissions.TryRecover(true, JumpPlayerColor.Red);
                permissions.PublishStageBalances(n[0], n[1], n[2], n[3]);
            }
            // The network transform carries the shared character. Combat contacts are resolved in Step.
            transform.position = view.World(run.Player.X, run.Player.Y - 15);
            state.Value = Snapshot(run);
            if (run.Result == Outcome.Cleared) character.TryClearStage();
            else if (run.Result is Outcome.Hit or Outcome.Lava)
                character.TryFailStage(run.Result == Outcome.Lava ? SoundIds.Fall : SoundIds.Hit);
        }

        internal static Frame Snapshot(C3GuardianRun s)
        {
            var frame = new Frame
            {
                Feet = new Vector2((float)s.Player.X, (float)s.Player.Y),
                Tick = s.Tick, Room = (byte)s.Phase, SpecialIn = (byte)s.SpecialIn, Pattern = s.Current, Result = s.Result,
                Left = s.Player.Direction < 0, Airborne = !s.Player.Grounded, Open = s.ShieldOpen,
                Lava = (float)s.LavaY, Broken = (byte)s.Broken, Enraged = !double.IsInfinity(s.SpikeAt),
                Armed = s.Time >= s.SpikeAt, PatternTime = (float)(s.Time - s.PatternAt)
            };
            for (int i = 0; i < s.ReadyAt.Length; i++)
                if (s.ReadyAt[i] > s.Time || s.Map.Pickups[i].y >= s.LavaY) frame.Spent |= (ushort)(1 << i);
            foreach (Monster m in s.Monsters)
                frame.Monsters.Add(m.Alive && m.Y < s.LavaY ? new Vector2((float)m.X, (float)m.Y) : default);
            if (s.Tracking)
                frame.Effects.Add(new Vector4(s.AimSide, (float)s.AimY, -(int)Kind.Sweep, s.Time >= s.LockAt ? 1 : 0));
            foreach (Attack e in s.Events)
            {
                if (e.Kind == Kind.Plan || s.Time < e.At - e.Warning) continue;
                float data = (float)(e.Kind == Kind.Fire ? e.Height : e.Kind == Kind.Smash ? e.At - s.Time : e.Side);
                frame.Effects.Add(new Vector4((float)e.X, (float)e.Y, -(int)e.Kind, data));
            }
            foreach (Attack h in s.Hazards)
                frame.Effects.Add(new Vector4((float)h.X, (float)h.Y, (int)h.Kind, (float)h.Vx));
            return frame;
        }

        private void LateUpdate()
        {
            if (!IsSpawned) return;
            if (IsServer && !character.IsStageGameplayRunning) { jumps.Clear(); run?.CancelJumpHold(); accumulator = 0; }
            view.Present(state.Value);
        }
    }
}
