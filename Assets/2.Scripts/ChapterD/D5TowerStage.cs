using System;
using TMPro;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static JumpJumpJumpJump.ChapterD.D1TowerStage;

namespace JumpJumpJumpJump.ChapterD
{
    public sealed class D5TowerStage : MonoBehaviour
    {
        [SerializeField, Range(1, 15)] private int targetFloors = 7;
        [SerializeField, Min(1)] private float travelSpeed = 245;
        [SerializeField, Min(1)] private float finalSpeedMultiplier = 1.8f;
        [SerializeField, Range(0, 80)] private float perfectTolerance = 15;
        [SerializeField, Min(0)] private float resultHoldSeconds = 6;
        [SerializeField] private TMP_Text floorLabel, perfectLabel;
        [SerializeField] private TMP_Text[] results;
        [SerializeField] private Image chick, outfit;
        [SerializeField] private Sprite jumpBody, jumpOutfit;
        [SerializeField] private D5TowerArt art;

        internal const float Width = 152;
        internal const float MergeSeconds = .78f, MissSeconds = .6f;
        private const float RevealInterval = .42f;
        internal static readonly Vector2 Foundation = new(640 - Width / 2, 640 + Width / 2);
        internal struct Lane : INetworkSerializable, IEquatable<Lane>
        {
            public Phase State;
            public double Start;
            public Vector2 Block, Offcut;
            public FixedList128Bytes<Vector2> Floors;
            public int Count => Floors.Length;
            public Vector2 Support => Count == 0 ? Foundation : Floors[Count - 1];
            public bool Finished => State == Phase.Cleared || State == Phase.Missed;
            public bool Perfect => State == Phase.Rising && Offcut.x == Offcut.y;
            // Perfect landings copy the support edges exactly, including on a narrow floor.
            public int PerfectCount
            {
                get
                {
                    int count = 0;
                    for (int i = 0; i < Count; i++)
                        if (Floors[i].Equals(i == 0 ? Foundation : Floors[i - 1])) count++;
                    return count;
                }
            }
            public bool Equals(Lane other) => State == other.State && Start == other.Start &&
                Block.Equals(other.Block) && Offcut.Equals(other.Offcut) && Floors.Equals(other.Floors);

            public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
            {
                s.SerializeValue(ref State);
                s.SerializeValue(ref Start);
                s.SerializeValue(ref Block);
                s.SerializeValue(ref Offcut);
                byte n = (byte)Count;
                s.SerializeValue(ref n);
                if (s.IsReader) Floors.Clear();
                for (int i = 0; i < n; i++)
                {
                    Vector2 edges = s.IsReader ? default : Floors[i];
                    s.SerializeValue(ref edges);
                    if (s.IsReader) Floors.Add(edges);
                }
            }
        }

        internal readonly Lane[] Lanes = new Lane[4];
        internal int Players { get; private set; }
        internal int View { get; private set; }
        internal int Target => Mathf.Clamp(targetFloors, 1, 15);
        internal double Now { get; private set; }
        internal bool AllFinished { get; private set; }
        internal bool Success { get; private set; }
        internal float ResultTime { get; private set; }
        internal bool ShowingResult => AllFinished && ResultTime >= 0;
        private float MergeStart => (Players - 1) * RevealInterval + .55f;
        internal float HoldTime => ResultTime - MergeStart - MergeSeconds;
        internal bool Joined => ShowingResult && HoldTime >= 0;
        internal bool ResultOver => Joined && HoldTime >= resultHoldSeconds;
        internal bool Revealed(int slot) => ShowingResult && slot < Players && ResultTime >= slot * RevealInterval;
        // Keep the assembled facade and score cards aligned without changing drop distances.
        internal float ResultWidth => Mathf.Min(Width, 400f / Mathf.Max(1, Players));
        internal float CardWidth => ResultWidth - 12;
        internal float Offset(int slot) => (slot - (Players - 1) * .5f) *
            Mathf.SmoothStep(236, ResultWidth, (ResultTime - MergeStart) / MergeSeconds);
        internal float Lift(int slot) => Mathf.SmoothStep(24, 0, (ResultTime - slot * RevealInterval) / .25f);
        internal int Tallest { get; private set; }
        private static bool Online => NetworkManager.Singleton && NetworkManager.Singleton.IsListening;

        internal Vector2 MovingBlock(Lane lane, double now)
        {
            float progress = lane.Count / Mathf.Max(1f, Target - 1);
            float speed = travelSpeed * Mathf.Lerp(1, finalSpeedMultiplier, progress);
            float offset = Mathf.PingPong(Mathf.Max(0, (float)(now - lane.Start)) * speed, 364) - 182;
            return lane.Support + Vector2.one * (lane.Count % 2 == 0 ? offset : -offset);
        }

        // A drop only advances the sender's clock. No shared input window changes between blocks.
        internal bool Step(int slot, double now, bool drop)
        {
            ref Lane lane = ref Lanes[slot];
            double elapsed = now - lane.Start;
            switch (lane.State)
            {
                case Phase.Moving when drop:
                    lane.Block = MovingBlock(lane, now);
                    lane.State = Phase.Falling;
                    break;
                case Phase.Falling when elapsed >= .34:
                    Vector2 roof = lane.Support;
                    if (!Intersect(roof, lane.Block, out var overlap, out lane.Offcut))
                    {
                        lane.State = Phase.Missed;
                        break;
                    }
                    if (Mathf.Abs(lane.Block.x - roof.x) <= Mathf.Min(perfectTolerance, (roof.y - roof.x) * .15f))
                    {
                        overlap = roof;
                        lane.Offcut = Vector2.zero;
                    }
                    lane.Floors.Add(overlap);
                    lane.State = Phase.Rising;
                    break;
                case Phase.Rising when elapsed >= .52:
                    lane.State = lane.Count >= Target ? Phase.Cleared : Phase.Moving;
                    break;
                default:
                    return false;
            }
            lane.Start = now;
            return true;
        }

        internal void Present(int players, int slot, double now)
        {
            Players = players;
            View = slot;
            Now = now;
            AllFinished = Success = players > 0;
            double revealAt = 0;
            Tallest = 0;
            for (int i = 0; i < players; i++)
            {
                AllFinished &= Lanes[i].Finished;
                Success &= Lanes[i].State == Phase.Cleared;
                Tallest = Math.Max(Tallest, Lanes[i].Count);
                // Let the final missed block fall away before revealing the group.
                revealAt = Math.Max(revealAt, Lanes[i].Start + (Lanes[i].State == Phase.Missed ? MissSeconds : 0));
            }
            ResultTime = (float)(now - revealAt);
            floorLabel.enabled = !ShowingResult;
            if (!ShowingResult && slot >= 0 && slot < players)
            {
                Lane lane = Lanes[slot];
                floorLabel.SetText("{0} / {1}", lane.Count, Target);
                bool waiting = lane.Finished && !AllFinished;
                perfectLabel.enabled = lane.Perfect || waiting;
                perfectLabel.rectTransform.anchoredPosition = lane.Perfect ? Vector2.zero : new Vector2(0, -405);
                perfectLabel.text = lane.Perfect ? "PERFECT!" : "WAITING...";
            }
            else perfectLabel.enabled = Joined;
            UpdateResults();
            art.SetVerticesDirty();
        }

        private void UpdateResults()
        {
            Rect bounds = art.rectTransform.rect;
            float unit = Mathf.Min(bounds.width / 1280, bounds.height / 720);
            for (int i = 0; i < results.Length; i++)
            {
                var label = results[i];
                label.enabled = Revealed(i);
                if (!label.enabled) continue;
                label.rectTransform.localScale = Vector3.one * unit;
                label.rectTransform.sizeDelta = new Vector2(CardWidth - 4, 70);
                label.rectTransform.anchoredPosition = new Vector2(Offset(i), -284 + Lift(i)) * unit;
                label.SetText("{0}P    {1}F\nPERFECT  {2}", i + 1, Lanes[i].Count, Lanes[i].PerfectCount);
            }
            chick.enabled = outfit.enabled = Joined;
            if (!Joined) return;
            perfectLabel.text = Success ? "CLEAR!" : "RETRY";
            perfectLabel.rectTransform.anchoredPosition = new Vector2(0, 265 * unit);
            float leap = Success ? Mathf.Abs(Mathf.Sin(HoldTime * 5)) : 0;
            chick.overrideSprite = leap > .15f ? jumpBody : null;
            outfit.overrideSprite = leap > .15f ? jumpOutfit : null;
            var body = chick.rectTransform;
            body.localScale = Vector3.one * (unit / 1.5f);
            body.anchoredPosition = new Vector2(426, -156 + 42 * leap) * unit;
            body.localRotation = Quaternion.Euler(0, 0, Success ? 0 : 9 * Mathf.Sin(HoldTime * 10));
        }

        private void Update()
        {
            if (Online) return;
            var keys = Keyboard.current;
            double now = Now + Time.deltaTime;
            if (keys != null && keys.rKey.wasPressedThisFrame || ResultOver)
                Lanes[0] = new Lane { Start = now };
            else Step(0, now, keys != null && keys.spaceKey.wasPressedThisFrame);
            Present(1, 0, now);
        }
    }
}
