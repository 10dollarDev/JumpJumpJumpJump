using System;
using JumpJumpJumpJump.Audio;
using JumpJumpJumpJump.Networking;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using Outcome = JumpJumpJumpJump.ChapterC.C2BowRun.Outcome;

namespace JumpJumpJumpJump.ChapterC
{
    internal struct C2BowFrame : INetworkSerializable, IEquatable<C2BowFrame>
    {
        public int tick, attempt, spawned, triggered, hits, hitTick, hitIndex;
        public ulong refills;
        public float x, y, wave, angle;
        public bool pursued, grounded;
        public Outcome result;
        // x, y, 함정 번호, 기울기
        public FixedList128Bytes<Vector4> hazards;

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref tick);
            s.SerializeValue(ref attempt);
            s.SerializeValue(ref spawned);
            s.SerializeValue(ref triggered);
            s.SerializeValue(ref hits);
            s.SerializeValue(ref hitTick);
            s.SerializeValue(ref hitIndex);
            s.SerializeValue(ref refills);
            s.SerializeValue(ref x);
            s.SerializeValue(ref y);
            s.SerializeValue(ref wave);
            s.SerializeValue(ref angle);
            s.SerializeValue(ref pursued);
            s.SerializeValue(ref grounded);
            s.SerializeValue(ref result);
            byte count = (byte)hazards.Length;
            s.SerializeValue(ref count);
            if (s.IsReader) hazards.Clear();
            for (int i = 0; i < count; i++)
            {
                Vector4 value = s.IsReader ? default : hazards[i];
                s.SerializeValue(ref value);
                if (s.IsReader) hazards.Add(value);
            }
        }

        public bool Equals(C2BowFrame other) => tick == other.tick && attempt == other.attempt && result == other.result;
    }

    // 점프권 없이 수레에 타서 활을 얻고, 오르막 끝의 색 과녁을 맞혀 내리막길을 열며 뒤쫓는 용암에서 달아납니다.
    [DefaultExecutionOrder(100)]
    public sealed class C2BowStageController : WeaponStageController
    {
        [SerializeField] private C2BowLayout layout;
        [SerializeField] private C2BowView view;

        private readonly NetworkVariable<C2BowFrame> state = new();
        private C2BowRun.Course course;
        private C2BowRun run;
        private int attempt;

        internal C2BowFrame Shown => state.Value;

        protected override void Awake()
        {
            base.Awake();
            course = layout.Read();
            view.Bind(course, transform.Find("Chick Art").GetComponent<SpriteRenderer>());
        }

        private protected override bool AcceptsJump => run?.CanJump == true;
        private protected override void Jumped() => run.AcceptedJump(LastColor);

        // 중간 저장은 없습니다. 실패와 R은 점프권 0개로 출발점부터 다시 시작합니다.
        private protected override void BeginAttempt()
        {
            run = new C2BowRun(course, actor);
            attempt++;
            MoveTo(run.StartFeet, 1, true, NoBalances);
            run.Begin();
            state.Value = Snapshot();
        }

        private protected override void Run()
        {
            if (run == null || run.Result != Outcome.Running) return;
            int triggered = run.Triggered, launches = run.Launches, hits = run.Hits;
            run.Advance();
            if (triggered != run.Triggered) actor.Permissions.PlayApprovedEffect(SoundIds.Warning);
            if (hits != run.Hits || run.LastBump == run.Tick)
                actor.Permissions.PlayApprovedEffect(SoundIds.Collision);
            if (launches != run.Launches) actor.Permissions.PlayApprovedEffect(SoundIds.Spring);
            state.Value = Snapshot();
            character.ReportStageResult(run.Result == Outcome.Cleared, run.Result switch
            {
                Outcome.Lava or Outcome.Wave => SoundIds.Fall,
                Outcome.Running or Outcome.Cleared => null,
                _ => SoundIds.Hit
            });
        }

        private C2BowFrame Snapshot()
        {
            var f = new C2BowFrame
            {
                tick = run.Tick, attempt = attempt, spawned = run.Spawned, triggered = run.Triggered,
                hits = run.Hits, hitTick = run.HitTick, hitIndex = run.HitIndex, refills = run.Collected,
                x = (float)run.X, y = (float)run.Y, wave = (float)run.Wave,
                angle = (float)run.Angle * Mathf.Rad2Deg, pursued = run.Pursued,
                grounded = run.Grounded, result = run.Result
            };
            foreach (var h in run.Moving) f.hazards.Add(new Vector4((float)h.X, (float)h.Y, h.Index, (float)h.Angle * Mathf.Rad2Deg));
            return f;
        }

        private void LateUpdate()
        {
            if (!IsSpawned) return;
            C2BowFrame frame = state.Value;
            bool running = character.IsStageGameplayRunning;
            AudioManager.SetStageLoop(SoundIds.CartTravel, running && frame.tick > 0 && frame.grounded && frame.result == Outcome.Running);
            view.Present(frame, running);
        }

        public override void OnNetworkDespawn()
        {
            base.OnNetworkDespawn();
            AudioManager.SetStageLoop(SoundIds.CartTravel, false);
            run = null;
        }

        public override void OnDestroy()
        {
            AudioManager.SetStageLoop(SoundIds.CartTravel, false);
            base.OnDestroy();
        }
    }
}
