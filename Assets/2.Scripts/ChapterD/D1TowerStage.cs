using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using TMPro;

namespace JumpJumpJumpJump.ChapterD
{
    public sealed class D1TowerStage : MonoBehaviour
    {
        [SerializeField, Range(2, 4)] private int players = 4;
        [SerializeField, Range(1, 100)] private int targetFloors = 20;
        [SerializeField, Min(1)] private float travelSpeed = 300;
        [SerializeField, Min(1), Tooltip("마지막 층의 크레인 속도 배율. 고층으로 갈수록 증가폭이 커집니다.")]
        private float finalSpeedMultiplier = 2.5f;
        [SerializeField, Range(0, 80), Tooltip("1280 기준 좌우 퍼펙트 허용 거리. 남은 너비의 15% 이내로 제한합니다.")]
        private float perfectTolerance = 15;
        [SerializeField] private TMP_Text floorLabel;
        [SerializeField] private TMP_Text perfectLabel;
        [SerializeField, Tooltip("1P A / 2P S / 3P K / 4P L. Off: shared Space.")]
        private bool separateKeys;
        [SerializeField] private JumpPermissionHud hud;
        [SerializeField] private D1TowerArt art;

        internal enum Phase { Moving, Falling, Rising, Missed, Cleared }
        internal readonly List<Vector2> Floors = new(); // left and right edges
        internal Phase State { get; private set; }
        internal Vector2 Block { get; private set; }
        internal Vector2 Offcut { get; private set; }
        internal float Elapsed { get; private set; }
        internal float AnimationTime { get; private set; }
        internal int Count => Floors.Count - 1;
        internal int Target => targetFloors;
        internal bool Perfect => State == Phase.Rising && Offcut.x == Offcut.y;
        internal float Height => State == Phase.Rising ? Count - 1 + Mathf.SmoothStep(0, 1, Elapsed / .52f) : Count;
        internal float Progress => Mathf.Clamp01(Height / targetFloors);
        private int Turn => Count % players;
        internal int Players => players;
        internal bool Online => NetworkManager.Singleton && NetworkManager.Singleton.IsListening;
        private static readonly Key[] Keys = { Key.A, Key.S, Key.K, Key.L };

        private void Start()
        {
            if (!Online) Restart();
            else if (Floors.Count == 0) hud.ShowTurn(players, -1);
        }

        internal void RestartOnline(int count)
        {
            players = count;
            Restart();
        }

        private void Restart()
        {
            Floors.Clear();
            Floors.Add(new Vector2(405, 875));
            Prepare();
        }

        private void Prepare()
        {
            Move(0);
            Change(Phase.Moving);
        }

        private void Change(Phase next)
        {
            State = next;
            Elapsed = 0;
            floorLabel.SetText("{0} / {1}", Count, targetFloors);
            perfectLabel.enabled = Perfect;
            hud.ShowTurn(players, next == Phase.Moving ? Turn : -1);
        }

        internal float CraneSpeed
        {
            get
            {
                // Scale the 1/5/10/15/20-storey ramp to the configured target.
                float step = 19f * Count / Mathf.Max(1, targetFloors - 1);
                float ramp = step < 4 ? Mathf.Lerp(0, 75, step / 4)
                    : step < 9 ? Mathf.Lerp(75, 180, (step - 4) / 5)
                    : step < 14 ? Mathf.Lerp(180, 300, (step - 9) / 5)
                    : Mathf.Lerp(300, 450, (step - 14) / 5);
                return travelSpeed * Mathf.Lerp(1f, finalSpeedMultiplier, ramp / 450);
            }
        }

        private void Move(float elapsed)
        {
            Vector2 roof = Floors[Count];
            float width = roof.y - roof.x;
            float range = 1110 - width;
            float distance = CraneSpeed * elapsed;
            float offset = Mathf.PingPong(distance, range);
            float left = 85 + (Count % 2 == 0 ? offset : range - offset);
            Block = new Vector2(left, left + width);
        }

        internal static bool Intersect(Vector2 roof, Vector2 block, out Vector2 overlap, out Vector2 cut)
        {
            overlap = new Vector2(Mathf.Max(roof.x, block.x), Mathf.Min(roof.y, block.y));
            cut = block.x < roof.x ? new Vector2(block.x, overlap.x) : new Vector2(overlap.y, block.y);
            return overlap.y > overlap.x;
        }

        internal bool TryDrop(int slot)
        {
            if (State != Phase.Moving || slot != Turn) return false;
            Change(Phase.Falling);
            return true;
        }

        internal void Pose(float elapsed)
        {
            AnimationTime += Mathf.Max(0, elapsed - Elapsed);
            Elapsed = Mathf.Max(0, elapsed);
            if (State == Phase.Moving) Move(Elapsed);
            art.SetVerticesDirty();
        }

        internal void Restore(D1TowerNetwork.Frame frame)
        {
            players = frame.Players;
            targetFloors = frame.Target;
            Floors.Clear();
            // During play only five storeys are visible. The final frame contains the whole tower.
            for (int i = 0; i < frame.Count + 1 - frame.Visible.Length; i++) Floors.Add(default);
            for (int i = 0; i < frame.Visible.Length; i++) Floors.Add(frame.Visible[i]);
            Block = frame.Block;
            Offcut = frame.Offcut;
            Change(frame.State);
            art.SetVerticesDirty();
        }

        internal void Advance(float elapsed)
        {
            Pose(elapsed);
            switch (State)
            {
                case Phase.Falling when Elapsed >= .34f:
                    if (!Intersect(Floors[Count], Block, out var overlap, out var cut))
                    {
                        Change(Phase.Missed);
                        break;
                    }
                    // The host resolves the snap once. A zero-length offcut also signals a perfect landing to peers.
                    Vector2 roof = Floors[Count];
                    float tolerance = Mathf.Min(perfectTolerance, (roof.y - roof.x) * .15f);
                    if (Mathf.Abs(Block.x - roof.x) <= tolerance)
                    {
                        overlap = roof;
                        cut = Vector2.zero;
                    }
                    Floors.Add(overlap);
                    Offcut = cut;
                    Change(Phase.Rising);
                    break;
                case Phase.Rising when Elapsed >= .52f:
                    if (Count >= targetFloors) Change(Phase.Cleared);
                    else Prepare();
                    break;
            }
        }

        private void Update()
        {
            if (Online) return;
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && (keyboard.rKey.wasPressedThisFrame ||
                (State == Phase.Cleared && keyboard.spaceKey.wasPressedThisFrame)))
                Restart();
            else if (State == Phase.Missed && Elapsed >= 1.05f) Restart();
            else if (keyboard != null && keyboard[separateKeys ? Keys[Turn] : Key.Space].wasPressedThisFrame && TryDrop(Turn))
                art.SetVerticesDirty();
            else Advance(Elapsed + Time.deltaTime);
        }
    }
}
