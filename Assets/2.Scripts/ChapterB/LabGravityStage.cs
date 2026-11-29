using System;
using JumpJumpJumpJump.Networking;
using Unity.Netcode;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterB
{
    [RequireComponent(typeof(SharedCharacterNetworkController))]
    public sealed class LabGravityStage : NetworkBehaviour
    {
        [Serializable] private struct Surface
        {
            public BoxCollider2D Collider;
            public SpriteRenderer Art;
            public LabGravitySurface Kind;
        }

        [Serializable] private struct Button
        {
            public BoxCollider2D Collider;
            public SpriteRenderer Art;
            public bool OnCeiling;
        }

        [Serializable] private struct Laser
        {
            public BoxCollider2D Span;
            public SpriteRenderer Beam;
        }

        [Serializable] private struct Saw
        {
            public Transform Start, End;
            public CircleCollider2D Body;
            public float Period, Offset;
        }

        [Serializable] private struct Shooter
        {
            public Transform Emitter, Projectile;
            public float Offset;
        }

        [Serializable] private struct Recovery
        {
            public CircleCollider2D Collider;
            public SpriteRenderer ColorBody;
            public bool Team;
            public JumpPlayerColor Color;
        }

        public struct Display : INetworkSerializable, IEquatable<Display>
        {
            public int Tick;
            public uint Collected;
            public byte Gates, LastSlotPlusOne;
            public LabGravityMode Mode;
            public bool Up, FacesRight, Rising;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Tick);
                serializer.SerializeValue(ref Collected);
                serializer.SerializeValue(ref Gates);
                serializer.SerializeValue(ref LastSlotPlusOne);
                serializer.SerializeValue(ref Mode);
                serializer.SerializeValue(ref Up);
                serializer.SerializeValue(ref FacesRight);
                serializer.SerializeValue(ref Rising);
            }

            public bool Equals(Display other) => Tick == other.Tick && Collected == other.Collected && Gates == other.Gates
                && LastSlotPlusOne == other.LastSlotPlusOne && Mode == other.Mode && Up == other.Up
                && FacesRight == other.FacesRight && Rising == other.Rising;
        }

        internal const double UnitsPerPixel = .064;
        private static readonly Color BeamOff = new(.64f, .36f, .1f, .42f);

        [SerializeField] private Surface[] surfaces;
        [SerializeField] private BoxCollider2D[] spikes;
        [SerializeField] private Button[] buttons;
        [SerializeField] private Laser[] lasers;
        [SerializeField] private Sprite laserIdleArt, laserActiveArt;
        [SerializeField] private Saw[] saws;
        [SerializeField] private Shooter[] shooters;
        [SerializeField] private Recovery[] recoveries;
        [SerializeField] private Transform start, leftWall, rightWall;
        [SerializeField] private BoxCollider2D exit;
        [SerializeField] private SpriteRenderer chick;
        [SerializeField] private Sprite idle, jump, fall;
        [SerializeField] private Sprite[] runFrames;

        private readonly NetworkVariable<Display> display = new(new Display { FacesRight = true });
        private SharedCharacterNetworkController character;
        private JumpPermissionManager permissions;
        private LabGravitySimulation simulation;
        private (double X, double Y, double Radius)[] recoveryBounds;
        private double accumulator, left, right;
        private float runTime;
        private uint collected;
        private bool gameplayEnabled;

        public bool GravityUp => display.Value.Up;
        public bool GreenOpen => (display.Value.Gates & 1) != 0;
        public bool BlueOpen => (display.Value.Gates & 2) != 0;
        public float Elapsed => (float)(display.Value.Tick * LabGravitySimulation.StepSeconds);
        public LabGravityMode Mode => display.Value.Mode;
        public int LastSlot => display.Value.LastSlotPlusOne - 1;
        internal bool CanFlip => simulation != null && simulation.CanFlip;
        internal string RetryStatus { get; private set; } = "Retrying the stage...";

        private void Awake()
        {
            character = GetComponent<SharedCharacterNetworkController>();
            permissions = GetComponent<JumpPermissionManager>();
            left = ModelX(leftWall.position.x);
            right = ModelX(rightWall.position.x);
            simulation = CreateSimulation();
            recoveryBounds = GetRecoveryBounds();
        }

        // 꺼지는 바닥의 콜라이더도 Transform과 원래 크기로 읽어 재시작 때 복구할 수 있게 합니다.
        internal LabGravitySimulation CreateSimulation()
        {
            var solids = Array.ConvertAll(surfaces, piece => (ReadBox(piece.Collider), piece.Kind));
            double x = ModelX(start.position.x), y = ModelY(start.position.y);
            foreach (var (box, _) in solids)
                if (x > box.Left && x < box.Right && Math.Abs(y + LabGravitySimulation.HalfHeight - box.Top) < .01)
                { y = box.Top - LabGravitySimulation.HalfHeight; break; }

            return new LabGravitySimulation(solids, Array.ConvertAll(spikes, ReadBox),
                Array.ConvertAll(buttons, button => (ReadBox(button.Collider), button.OnCeiling)),
                Array.ConvertAll(lasers, laser =>
                {
                    var box = ReadBox(laser.Span);
                    return (box.Left, box.Right, (box.Top + box.Bottom) / 2);
                }),
                Array.ConvertAll(saws, saw => (ModelX(saw.Start.position.x), ModelX(saw.End.position.x),
                    ModelY(saw.Start.position.y), Radius(saw.Body), (double)saw.Period, (double)saw.Offset)),
                Array.ConvertAll(shooters, shooter => (ModelY(shooter.Emitter.position.y), (double)shooter.Offset)),
                ReadBox(exit), ModelX(leftWall.position.x), ModelX(rightWall.position.x), x, y);
        }

        private (double X, double Y, double Radius)[] GetRecoveryBounds() => Array.ConvertAll(recoveries, recovery =>
        {
            var position = recovery.Collider.transform.TransformPoint(recovery.Collider.offset);
            return (ModelX(position.x), ModelY(position.y), Radius(recovery.Collider));
        });

        private static LabGravitySimulation.Rect ReadBox(BoxCollider2D collider)
        {
            Transform t = collider.transform;
            Vector3 center = t.TransformPoint(collider.offset), scale = t.lossyScale;
            double halfX = Math.Abs((double)scale.x * collider.size.x) / 2;
            double halfY = Math.Abs((double)scale.y * collider.size.y) / 2;
            return new LabGravitySimulation.Rect(ModelX(center.x - halfX), ModelY(center.y + halfY),
                ModelX(center.x + halfX), ModelY(center.y - halfY));
        }

        private static double Radius(CircleCollider2D collider)
        {
            Vector3 scale = collider.transform.lossyScale;
            return ModelX(collider.radius * Math.Max(Math.Abs(scale.x), Math.Abs(scale.y)));
        }

        internal static double ModelX(double x) => Math.Round(x / UnitsPerPixel, 4);
        internal static double ModelY(double y) => ModelX(-y);
        internal static Vector3 WorldPoint(double x, double y) => new((float)(x * UnitsPerPixel), (float)(-y * UnitsPerPixel), 0f);

        public override void OnNetworkSpawn()
        {
            display.OnValueChanged += OnDisplayChanged;
            permissions.JumpStateChanged += ApplyRecoveryArt;
            ApplyToggles();
        }

        public override void OnNetworkDespawn()
        {
            display.OnValueChanged -= OnDisplayChanged;
            permissions.JumpStateChanged -= ApplyRecoveryArt;
            gameplayEnabled = false;
            base.OnNetworkDespawn();
        }

        internal void ResetForAttempt()
        {
            simulation.Reset();
            collected = 0;
            accumulator = 0;
            RetryStatus = "Retrying the stage...";
            UpdateCharacterPosition();
            if (IsSpawned && IsServer) PublishDisplay();
        }

        internal void SetGameplayEnabled(bool enabled) => gameplayEnabled = enabled;

        internal bool TryFlip(int slot)
        {
            if (!gameplayEnabled || !simulation.TryFlip(slot)) return false;
            PublishDisplay();
            return true;
        }

        internal string GetInputStatus(int slot) => Mode switch
        {
            LabGravityMode.Fall => "Gravity is locked during free fall.",
            LabGravityMode.Spring => "Gravity is locked during the spring launch.",
            _ when slot >= 0 && permissions.GetRemainingCount(slot) == 0 => "No flips left. Ask a teammate or reach a recovery.",
            _ => "Press Space to flip gravity."
        };

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || !gameplayEnabled || !character.GameplayEnabled) return;
            accumulator += Time.fixedDeltaTime;
            while (accumulator >= LabGravitySimulation.StepSeconds && simulation.Result == LabGravitySimulation.Outcome.Running)
            {
                accumulator -= LabGravitySimulation.StepSeconds;
                simulation.Step();
                if (simulation.Result != LabGravitySimulation.Outcome.Running) break;
                CollectRecoveries();
                simulation.CheckExit();
            }

            UpdateCharacterPosition();
            PublishDisplay();
            if (simulation.Result == LabGravitySimulation.Outcome.Cleared) character.TryClearStage();
            else if (simulation.Result != LabGravitySimulation.Outcome.Running)
            {
                RetryStatus = simulation.Result switch
                {
                    LabGravitySimulation.Outcome.Spikes => "Spike contact. Retrying...",
                    LabGravitySimulation.Outcome.Laser => "Laser contact. Retrying...",
                    LabGravitySimulation.Outcome.Saw => "Saw contact. Retrying...",
                    LabGravitySimulation.Outcome.Projectile => "Projectile contact. Retrying...",
                    _ => "Retrying the stage..."
                };
                character.TryFailStage();
            }
        }

        // 프로토타입처럼 회복은 시도당 한 번만 적용하고, 잔량과 수혜 색은 공용 권한 매니저를 사용합니다.
        private void CollectRecoveries()
        {
            for (int i = 0; i < recoveries.Length; i++)
            {
                uint bit = 1u << i;
                if ((collected & bit) != 0) continue;
                var (x, y, radius) = recoveryBounds[i];
                double dx = simulation.X - x, dy = simulation.Y - y;
                if (dx * dx + dy * dy >= radius * radius) continue;
                var item = recoveries[i];
                int slot = (int)JumpPermissionManager.ResolveRecoveryColor(item.Color, permissions.PlayerCount);
                bool needed = item.Team ? !AllFull() : permissions.GetRemainingCount(slot) < permissions.GetCapacity(slot);
                if (needed && permissions.TryRecover(item.Team, item.Color)) collected |= bit;
            }
        }

        private bool AllFull()
        {
            for (int slot = 0; slot < permissions.PlayerCount; slot++)
                if (permissions.GetRemainingCount(slot) < permissions.GetCapacity(slot)) return false;
            return true;
        }

        private void UpdateCharacterPosition() => transform.position = WorldPoint(simulation.X, simulation.Y);

        private void PublishDisplay()
        {
            var next = new Display
            {
                Tick = simulation.Tick, Collected = collected, Gates = simulation.OpenGates, Mode = simulation.Mode,
                LastSlotPlusOne = (byte)(simulation.LastSlot + 1), Up = simulation.Gravity < 0,
                FacesRight = simulation.Direction > 0, Rising = simulation.Rising
            };
            if (!next.Equals(display.Value)) display.Value = next;
        }

        private void OnDisplayChanged(Display previous, Display current)
        {
            if (previous.Gates != current.Gates || previous.Collected != current.Collected) ApplyToggles();
        }

        private void ApplyToggles()
        {
            foreach (var surface in surfaces)
            {
                byte bit = LabGravitySimulation.GateBit(surface.Kind);
                if (bit == 0) continue;
                bool closed = (display.Value.Gates & bit) == 0;
                surface.Collider.enabled = closed;
                surface.Art.enabled = closed;
            }
            foreach (var button in buttons)
                button.Art.color = (button.OnCeiling ? GreenOpen : BlueOpen) ? new Color(.44f, .54f, .63f) : Color.white;
            ApplyRecoveryArt();
        }

        private void ApplyRecoveryArt()
        {
            for (int i = 0; i < recoveries.Length; i++)
            {
                var item = recoveries[i];
                item.Collider.gameObject.SetActive((display.Value.Collected & (1u << i)) == 0);
                if (!item.ColorBody) continue;
                var color = JumpPermissionManager.ResolveRecoveryColor(item.Color, permissions.PlayerCount);
                item.ColorBody.color = JumpPermissionManager.GetPlayerColor(color);
            }
        }

        private void LateUpdate()
        {
            if (!IsSpawned) return;
            var state = display.Value;
            double time = state.Tick * LabGravitySimulation.StepSeconds;
            UpdateLaserArt(time);
            foreach (var saw in saws)
            {
                double x = LabGravitySimulation.SawX(ModelX(saw.Start.position.x), ModelX(saw.End.position.x), saw.Period, saw.Offset, time);
                saw.Body.transform.position = WorldPoint(x, ModelY(saw.Start.position.y));
                saw.Body.transform.localRotation = Quaternion.Euler(0f, 0f, (float)(time * 132));
            }
            foreach (var gun in shooters)
            {
                double? x = LabGravitySimulation.BulletX(left, right, gun.Offset, time);
                gun.Projectile.gameObject.SetActive(x.HasValue);
                if (x.HasValue) gun.Projectile.position = WorldPoint(x.Value, ModelY(gun.Emitter.position.y));
            }
            if (chick) ApplyChickPose(state);
        }

        private void UpdateLaserArt(double time)
        {
            bool active = LabGravitySimulation.LaserOn(time);
            Sprite sprite = active ? laserActiveArt : laserIdleArt;
            Color tint = active ? Color.white : BeamOff;
            // 충돌 경계는 그대로 두고 레이저의 중심선과 후광만 발사 상태에 맞게 표시합니다.
            foreach (var laser in lasers)
            {
                if (laser.Beam.sprite != sprite) laser.Beam.sprite = sprite;
                if (laser.Beam.color != tint) laser.Beam.color = tint;
            }
        }

        private void ApplyChickPose(Display state)
        {
            chick.flipX = !state.FacesRight;
            chick.flipY = state.Up;
            if (gameplayEnabled && state.Mode == LabGravityMode.Surface && runFrames.Length > 0)
            {
                runTime += Time.deltaTime;
                chick.sprite = runFrames[(int)(runTime * 10f) % runFrames.Length];
                return;
            }
            runTime = 0f;
            chick.sprite = !gameplayEnabled || state.Mode == LabGravityMode.Surface ? idle : state.Rising ? jump : fall;
        }
    }
}
