using System;
using System.Collections.Generic;
using JumpJumpJumpJump.Networking;
using Unity.Netcode;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterB
{
    [RequireComponent(typeof(SharedCharacterNetworkController))]
    public sealed class LabShutterStage : NetworkBehaviour
    {
        [Serializable]
        public struct Piece
        {
            public BoxCollider2D Collider;
            public int Floor;
            public LabPieceKind Kind;
            public LabPhase Color;
            public bool Entry;
        }

        [Serializable]
        public struct Pickup
        {
            public CircleCollider2D Collider;
            public SpriteRenderer ColorBody;
            public int Floor;
            public bool Team;
            public JumpPlayerColor Color;
        }

        public enum ChickMotion : byte { Running, Rising, Falling }

        public struct Display : INetworkSerializable, IEquatable<Display>
        {
            public LabPhase Phase;
            public byte Floor;
            public bool FacingRight;
            public ChickMotion Motion;
            public uint Collected;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Phase);
                serializer.SerializeValue(ref Floor);
                serializer.SerializeValue(ref FacingRight);
                serializer.SerializeValue(ref Motion);
                serializer.SerializeValue(ref Collected);
            }

            public bool Equals(Display other) => Phase == other.Phase && Floor == other.Floor
                && FacingRight == other.FacingRight && Motion == other.Motion && Collected == other.Collected;
        }

        public const float UnitsPerPixel = .04f;
        private const int RecoveryTicks = 360;
        private const float RunFramesPerSecond = 10f;
        [SerializeField] private Piece[] pieces;
        [SerializeField] private Pickup[] pickups;
        [SerializeField] private Transform start;
        [SerializeField] private Transform exit;
        [SerializeField] private BoxCollider2D leftWall;
        [SerializeField] private BoxCollider2D rightWall;
        [SerializeField] private Transform[] floorStarts;
        [SerializeField] private SpriteRenderer chick;
        [SerializeField] private Sprite chickIdle;
        [SerializeField] private Sprite[] chickRun = Array.Empty<Sprite>();
        [SerializeField] private Sprite chickRise;
        [SerializeField] private Sprite chickFall;
        [SerializeField] private Color redGhost = new(1f, .74f, .76f, .4f);
        [SerializeField] private Color blueGhost = new(.69f, .83f, 1f, .4f);

        private readonly NetworkVariable<Display> display = new(new Display { Phase = LabPhase.Red });
        private SharedCharacterNetworkController character;
        private JumpPermissionManager permissions;
        private LabShutterSimulation simulation;
        private SpriteRenderer[][] pieceRenderers;
        private int[] recoveryAt;
        private double accumulator;
        private float runTime;
        private uint collected;
        private bool gameplayEnabled;
        private string lastFailure;

        public LabPhase CurrentPhase => display.Value.Phase;
        public LabPhase NextPhase => CurrentPhase == LabPhase.Red ? LabPhase.Blue : LabPhase.Red;
        public int CurrentFloor => display.Value.Floor + 1;
        internal bool CanJump => simulation != null && simulation.CanJump;

        private void Awake()
        {
            character = GetComponent<SharedCharacterNetworkController>();
            permissions = GetComponent<JumpPermissionManager>();
            simulation = CreateSimulation();
            recoveryAt = new int[pickups.Length];
            pieceRenderers = Array.ConvertAll(pieces, piece =>
                piece.Collider.transform.parent.GetComponentsInChildren<SpriteRenderer>(true));
        }

        public override void OnNetworkSpawn()
        {
            display.OnValueChanged += OnDisplayChanged;
            permissions.JumpStateChanged += ApplyVisuals;
            ApplyVisuals();
        }

        public override void OnNetworkDespawn()
        {
            display.OnValueChanged -= OnDisplayChanged;
            permissions.JumpStateChanged -= ApplyVisuals;
            gameplayEnabled = false;
            base.OnNetworkDespawn();
        }

        internal LabShutterSimulation CreateSimulation()
        {
            var solids = new List<LabShutterSimulation.Box>();
            var spikes = new List<LabShutterSimulation.Box>();
            int shutterIndex = 0;
            foreach (var piece in pieces)
            {
                var (center, halfX, halfY) = ReadBox(piece.Collider);
                int bit = piece.Kind == LabPieceKind.Shutter ? 1 << shutterIndex++ : 0;
                var box = new LabShutterSimulation.Box(ModelX(center.x - halfX), ModelX(center.x + halfX),
                    ModelY(center.y + halfY), ModelY(center.y - halfY), piece.Floor, piece.Kind, piece.Color, piece.Entry, bit);
                (piece.Kind == LabPieceKind.Spike ? spikes : solids).Add(box);
            }
            double[] starts = Array.ConvertAll(floorStarts, marker => ModelY(marker.position.y));
            // 출발점과 1층 바닥은 스케일 변환 오차가 나지 않게 같은 윗면을 사용합니다.
            double startY = starts[0];
            double x = ModelX(start.position.x);
            double goalX = ModelX(exit.position.x);
            double goalY = ModelY(exit.position.y);
            foreach (var box in solids)
            {
                if (box.Kind != LabPieceKind.Platform) continue;
                if (box.Floor == 0 && box.Left <= x && box.Right >= x && Math.Abs(box.Top - startY) < .01)
                    startY = box.Top;
                if (box.Floor == starts.Length - 1 && box.Left <= goalX && box.Right >= goalX
                    && Math.Abs(box.Top - goalY) < .01) goalY = box.Top;
            }
            var (leftCenter, leftHalfX, _) = ReadBox(leftWall);
            var (rightCenter, rightHalfX, _) = ReadBox(rightWall);
            return new LabShutterSimulation(solids.ToArray(), spikes.ToArray(), starts,
                ModelX(leftCenter.x + leftHalfX), ModelX(rightCenter.x - rightHalfX), x, startY, goalX, goalY);
        }

        // 비활성화된 색의 콜라이더도 원래 경계를 보관해 둘 수 있도록 오프셋과 크기를 직접 읽습니다.
        private static (Vector3 Center, double HalfX, double HalfY) ReadBox(BoxCollider2D collider)
        {
            Transform t = collider.transform;
            Vector3 s = t.lossyScale;
            return (t.TransformPoint(collider.offset), Math.Abs((double)s.x * collider.size.x) / 2,
                Math.Abs((double)s.y * collider.size.y) / 2);
        }

        internal static double ModelX(double x) => x / UnitsPerPixel;
        internal static double ModelY(double y) => -y / UnitsPerPixel;
        internal static Vector3 WorldPoint(double x, double y) => new((float)x * UnitsPerPixel, -(float)y * UnitsPerPixel, 0);

        internal void ResetForAttempt()
        {
            simulation.Reset();
            Array.Clear(recoveryAt, 0, recoveryAt.Length);
            accumulator = 0; collected = 0; lastFailure = null;
            UpdateCharacterPosition();
            if (IsSpawned && IsServer) PublishDisplay();
        }

        internal void SetGameplayEnabled(bool value)
        {
            gameplayEnabled = value;
            if (!value) simulation?.StopHold(false);
        }

        internal bool TryJump(int slot) => gameplayEnabled && simulation.TryJump(slot);
        internal void ReleaseJump(int slot) => simulation?.Release(slot);

        internal void TrySwitchPhase()
        {
            if (!IsSpawned || !IsServer || !gameplayEnabled) return;
            simulation.SwitchPhase();
            UpdateCharacterPosition();
            PublishDisplay();
        }

        internal string GetInputStatus(int localSlot) => localSlot >= 0 && localSlot == permissions.OperatorSlot
            ? "Press Space to switch the phase." : "Press Space to jump.";

        internal string RetryStatus => lastFailure ?? "Retrying the stage...";

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || !gameplayEnabled || !character.GameplayEnabled) return;
            accumulator += Time.fixedDeltaTime;
            while (accumulator >= LabShutterSimulation.StepSeconds && simulation.Result == LabShutterSimulation.Outcome.Running)
            {
                accumulator -= LabShutterSimulation.StepSeconds;
                simulation.Step();
                UpdateRecoveries();
            }

            UpdateCharacterPosition();
            PublishDisplay();
            if (simulation.Result == LabShutterSimulation.Outcome.Cleared) character.TryClearStage();
            else if (simulation.Result != LabShutterSimulation.Outcome.Running)
            {
                lastFailure = simulation.Result switch
                {
                    LabShutterSimulation.Outcome.Spikes => "Spike contact. Retrying...",
                    LabShutterSimulation.Outcome.Fell => "Missed the landing. Retrying...",
                    _ => "Pass all shutters before taking the stairs or exit. Retrying..."
                };
                character.TryFailStage();
            }
        }

        // 이동을 한 칸 진행할 때마다 회복을 판정해 긴 점프 중에도 획득 여부가 호스트에서 일정합니다.
        private void UpdateRecoveries()
        {
            for (int i = 0; i < pickups.Length; i++)
                if (simulation.Tick >= recoveryAt[i]) collected &= ~(1u << i);
            if (simulation.Result != LabShutterSimulation.Outcome.Running) return;
            for (int i = 0; i < pickups.Length; i++)
            {
                var item = pickups[i];
                if (item.Floor != simulation.Floor || simulation.Tick < recoveryAt[i]) continue;
                var collider = item.Collider;
                Transform t = collider.transform;
                Vector3 at = t.TransformPoint(collider.offset);
                Vector3 scale = t.lossyScale;
                double radius = collider.radius * Math.Max(Math.Abs(scale.x), Math.Abs(scale.y)) / UnitsPerPixel;
                double dx = simulation.X - ModelX(at.x);
                double dy = simulation.Y - LabShutterSimulation.Height / 2 - ModelY(at.y);
                if (dx * dx + dy * dy >= radius * radius) continue;
                int slot = (int)JumpPermissionManager.ResolveRecoveryColor(item.Color, permissions.PlayerCount, permissions.OperatorSlot);
                bool needed = item.Team ? !AllJumpsFull() : permissions.GetRemainingCount(slot) < permissions.GetCapacity(slot);
                if (!needed || !permissions.TryRecover(item.Team, item.Color)) continue;
                recoveryAt[i] = simulation.Tick + RecoveryTicks;
                collected |= 1u << i;
                break;
            }
        }

        private bool AllJumpsFull()
        {
            for (int i = 0; i < permissions.PlayerCount; i++)
                if (permissions.GetRemainingCount(i) < permissions.GetCapacity(i)) return false;
            return true;
        }

        private void UpdateCharacterPosition()
            => transform.position = WorldPoint(simulation.X, simulation.Y - LabShutterSimulation.Height / 2);

        private void PublishDisplay()
        {
            var next = new Display
            {
                Phase = simulation.Phase,
                Floor = (byte)simulation.Floor,
                FacingRight = simulation.Direction > 0,
                Motion = simulation.Grounded ? ChickMotion.Running
                    : simulation.Rising ? ChickMotion.Rising : ChickMotion.Falling,
                Collected = collected
            };
            if (!next.Equals(display.Value)) display.Value = next;
        }

        // 각 PC는 호스트가 판정한 지면·공중 상태에 맞춰 기존 달리기 스프라이트를 재생합니다.
        private void LateUpdate()
        {
            if (!chick) return;
            var state = display.Value;
            chick.flipX = !state.FacingRight;
            if (gameplayEnabled && state.Motion == ChickMotion.Running && chickRun.Length > 0)
            {
                runTime += Time.deltaTime;
                int frame = (int)(runTime * RunFramesPerSecond) % chickRun.Length;
                chick.sprite = chickRun[frame];
                return;
            }

            runTime = 0f;
            chick.sprite = !gameplayEnabled || state.Motion == ChickMotion.Running ? chickIdle
                : state.Motion == ChickMotion.Rising ? chickRise : chickFall;
        }

        private void OnDisplayChanged(Display previous, Display current)
        {
            if (previous.Phase != current.Phase || previous.Collected != current.Collected) ApplyVisuals();
        }

        private void ApplyVisuals()
        {
            var state = display.Value;
            for (int i = 0; i < pieces.Length; i++)
            {
                var piece = pieces[i];
                if (piece.Color == LabPhase.Neutral) continue;
                bool active = piece.Color == state.Phase;
                piece.Collider.enabled = active;
                Color tint = active ? Color.white :
                    piece.Color == LabPhase.Red ? redGhost : blueGhost;
                foreach (var renderer in pieceRenderers[i]) renderer.color = tint;
            }
            int count = permissions.PlayerCount;
            for (int i = 0; i < pickups.Length; i++)
            {
                var pickup = pickups[i];
                pickup.Collider.gameObject.SetActive((state.Collected & (1u << i)) == 0);
                if (!pickup.ColorBody) continue;
                JumpPlayerColor color = JumpPermissionManager.ResolveRecoveryColor(pickup.Color, count, permissions.OperatorSlot);
                pickup.ColorBody.color = JumpPermissionManager.GetPlayerColor(color);
            }
        }
    }
}
