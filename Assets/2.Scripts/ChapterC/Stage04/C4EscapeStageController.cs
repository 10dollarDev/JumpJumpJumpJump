using System;
using System.Collections.Generic;
using JumpJumpJumpJump.Audio;
using JumpJumpJumpJump.Networking;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using static JumpJumpJumpJump.ChapterC.C4EscapeRun;
namespace JumpJumpJumpJump.ChapterC
{
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(SharedCharacterNetworkController), typeof(JumpPermissionManager))]
    public sealed class C4EscapeStageController : NetworkBehaviour
    {
        internal struct Frame : INetworkSerializable, IEquatable<Frame>
        {
            public int Tick, Collected, Broken, Spawned, Triggered, Bump;
            public float X, Y, Speed, CameraX, Front, Lava, ShaftLava, Angle;
            public bool Riding, Pursued, Grounded, Left, CanJump;
            public Outcome Result;
            public FixedList512Bytes<Vector4> Objects;
            public FixedList512Bytes<Vector3> Falling;
            public FixedList128Bytes<ushort> Missing;
            public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
            {
                s.SerializeValue(ref Tick);
                s.SerializeValue(ref Collected);
                s.SerializeValue(ref Broken);
                s.SerializeValue(ref Spawned);
                s.SerializeValue(ref Triggered);
                s.SerializeValue(ref Bump);
                s.SerializeValue(ref X);
                s.SerializeValue(ref Y);
                s.SerializeValue(ref Speed);
                s.SerializeValue(ref CameraX);
                s.SerializeValue(ref Front);
                s.SerializeValue(ref Lava);
                s.SerializeValue(ref ShaftLava);
                s.SerializeValue(ref Angle);
                s.SerializeValue(ref Riding);
                s.SerializeValue(ref Pursued);
                s.SerializeValue(ref Grounded);
                s.SerializeValue(ref Left);
                s.SerializeValue(ref CanJump);
                s.SerializeValue(ref Result);
                byte count = (byte)Objects.Length;
                s.SerializeValue(ref count);
                if (s.IsReader) Objects.Clear();
                for (int i = 0; i < count; i++)
                {
                    Vector4 p = s.IsReader ? default : Objects[i];
                    s.SerializeValue(ref p);
                    if (s.IsReader) Objects.Add(p);
                }
                count = (byte)Falling.Length;
                s.SerializeValue(ref count);
                if (s.IsReader) Falling.Clear();
                for (int i = 0; i < count; i++)
                {
                    Vector3 p = s.IsReader ? default : Falling[i];
                    s.SerializeValue(ref p);
                    if (s.IsReader) Falling.Add(p);
                }
                count = (byte)Missing.Length;
                s.SerializeValue(ref count);
                if (s.IsReader) Missing.Clear();
                for (int i = 0; i < count; i++)
                {
                    ushort key = s.IsReader ? default : Missing[i];
                    s.SerializeValue(ref key);
                    if (s.IsReader) Missing.Add(key);
                }
            }
            public bool Equals(Frame other) => Tick == other.Tick && Result == other.Result;
        }
        [SerializeField] private C4EscapeLayout layout;
        private SharedCharacterNetworkController character;
        private JumpPermissionManager permissions;
        private C4EscapeRun run;
        private Course course;
        private C4EscapeView view;
        private double walk;
        private readonly NetworkVariable<Frame> state = new();
        private CoursePhysics actor;
        private bool CanPlayJump() => run?.CanJump == true;
        private void OnApprovedJump(bool chained) => run?.AcceptedJump();
        private void Awake()
        {
            actor = new CoursePhysics(this);
            character = GetComponent<SharedCharacterNetworkController>();
            permissions = GetComponent<JumpPermissionManager>();
            course = layout.Read();
            walk = Math.Round(GetComponent<PlayerMove>().MoveSpeed / C4EscapeLayout.Unit, 3);
            view = layout.GetComponent<C4EscapeView>();
            view.Bind(course, transform.Find("Chick Art").GetComponent<SpriteRenderer>());
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer) actor.Bind(CanPlayJump, OnApprovedJump);
            character.StageStateChanged += StageChanged;
            StageChanged();
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer) actor?.Unbind();
            character.StageStateChanged -= StageChanged;
            AudioManager.SetStageLoop(SoundIds.CartTravel, false);
            run = null;
        }

        private void StageChanged() => actor.ResetForLoading(character, state, ref run);

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || !character.IsStageGameplayRunning) return;
            if (run == null)
            {
                if (permissions.PlayerCount is < 2 or > 4) return;
                run = new C4EscapeRun(course, walk);
                run.Actor = actor;
                run.Layout = layout;
                layout.BindTracks();
                run.StartCourse();
            }
            if (run.Result != Outcome.Running) return;
            int triggered = run.Triggered, strikes = run.Strikes, launches = run.Launches;
            run.Step();
            if (triggered != run.Triggered) permissions.PlayApprovedEffect(SoundIds.Warning);
            if (strikes != run.Strikes || run.LastBump == run.Tick) permissions.PlayApprovedEffect(SoundIds.Collision);
            if (launches != run.Launches) permissions.PlayApprovedEffect(SoundIds.Spring);
            state.Value = Snapshot(run);
            character.ReportStageResult(run.Result == Outcome.Cleared, run.Result switch
            {
                Outcome.Lava => SoundIds.Fall,
                Outcome.Running or Outcome.Cleared => null,
                _ => SoundIds.Hit
            });
        }
        // Each client draws the same impact tick, even if it missed the warning on an earlier frame.
        internal static Frame Snapshot(C4EscapeRun s)
        {
            var f = new Frame
            {
                Tick = s.Tick, X = (float)s.X, Y = (float)s.Y, Speed = (float)s.Speed, CameraX = (float)s.CameraX,
                Front = (float)s.CollapseX, Lava = (float)s.Lava, ShaftLava = (float)s.ShaftLava, Riding = s.Riding,
                Pursued = s.Pursued, Grounded = s.Grounded, Left = s.Direction < 0, Collected = (int)s.Collected,
                Triggered = s.Triggered, Spawned = s.Spawned, Broken = s.Broken, Bump = s.LastBump, Result = s.Result,
                Angle = (float)(-Math.Atan(s.Ground?.Slope(s.X) ?? 0) * Mathf.Rad2Deg), CanJump = s.CanJump
            };
            foreach (var h in s.Moving)
            {
                int id = h.Index + 1;
                if (h.Kind == C4EscapeLayout.Danger.Fire) id = -id;
                f.Objects.Add(new Vector4((float)h.X, (float)h.Y, id, (float)h.Angle));
            }
            foreach (var d in s.Debris)
            {
                if (d.X < s.CameraLeft - 150 || d.Y > s.Y + 590) continue;
                if (f.Falling.Length == f.Falling.Capacity) break;
                f.Falling.Add(new Vector3((float)d.X, (float)d.Y, (float)(d.Stone ? d.Size : -d.Size)));
            }
            foreach (int key in s.NearbyBreaks) f.Missing.Add((ushort)key);
            return f;
        }

        private void LateUpdate()
        {
            if (!IsSpawned) return;
            Frame frame = state.Value;
            bool active = character.IsStageGameplayRunning;
            AudioManager.SetStageLoop(SoundIds.CartTravel, active && frame.Riding && frame.Grounded && frame.Result == Outcome.Running);
            view.Present(frame, active, permissions.PlayerCount);
        }

        public override void OnDestroy()
        {
            AudioManager.SetStageLoop(SoundIds.CartTravel, false);
            base.OnDestroy();
        }
    }
}