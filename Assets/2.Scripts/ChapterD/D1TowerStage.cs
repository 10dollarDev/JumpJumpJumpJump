using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace JumpJumpJumpJump.ChapterD
{
    public sealed class D1TowerStage : MonoBehaviour
    {
        [SerializeField, Range(2, 4)] private int players = 4;
        [SerializeField, Range(1, 100)] private int targetFloors = 20;
        [SerializeField, Min(1)] private float travelSpeed = 300;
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
        internal int Count => Floors.Count - 1;
        internal float Height => State == Phase.Rising ? Count - 1 + Mathf.SmoothStep(0, 1, Elapsed / .52f) : Count;
        internal float Progress => Mathf.Clamp01(Height / targetFloors);
        private int Turn => Count % players;
        private float distance;
        private static readonly Key[] Keys = { Key.A, Key.S, Key.K, Key.L };

        private void Start() => Restart();

        private void Restart()
        {
            Floors.Clear();
            Floors.Add(new Vector2(405, 875));
            Prepare();
        }

        private void Prepare()
        {
            distance = 0;
            Move(0);
            Change(Phase.Moving);
        }

        private void Change(Phase next)
        {
            State = next;
            Elapsed = 0;
            hud.ShowTurn(players, next == Phase.Moving ? Turn : -1);
        }

        private void Move(float dt)
        {
            Vector2 roof = Floors[Count];
            float width = roof.y - roof.x;
            float range = 1110 - width;
            distance = (distance + travelSpeed * dt) % (2 * range);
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

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            float dt = Time.deltaTime;
            Elapsed += dt;
            if (keyboard != null && keyboard.rKey.wasPressedThisFrame) Restart();
            else switch (State)
            {
                case Phase.Moving:
                    if (keyboard != null && keyboard[separateKeys ? Keys[Turn] : Key.Space].wasPressedThisFrame)
                        Change(Phase.Falling);
                    else Move(dt);
                    break;
                case Phase.Falling:
                    if (Elapsed < .34f) break;
                    if (!Intersect(Floors[Count], Block, out var overlap, out var cut))
                    {
                        Change(Phase.Missed);
                        break;
                    }
                    Floors.Add(overlap);
                    Offcut = cut;
                    Change(Phase.Rising);
                    break;
                case Phase.Rising:
                    if (Elapsed < .52f) break;
                    if (Count >= targetFloors) Change(Phase.Cleared);
                    else Prepare();
                    break;
                case Phase.Missed:
                    if (Elapsed >= 1.05f) Restart();
                    break;
                case Phase.Cleared:
                    if (keyboard != null && keyboard.spaceKey.wasPressedThisFrame) Restart();
                    break;
            }
            art.SetVerticesDirty();
        }
    }
}
