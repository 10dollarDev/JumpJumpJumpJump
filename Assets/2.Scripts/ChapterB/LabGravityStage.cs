using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterB
{
    public enum LabGravitySurface : byte { Fixed, GreenGate, BlueGate, Spring }
    public enum LabGravityMode : byte { Surface, Fall, Relay, Spring }

    [RequireComponent(typeof(LabCharacterNetworkController), typeof(BoxCollider2D))]
    public sealed class LabGravityStage : NetworkBehaviour, IStageRules, IStagePermissionAction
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

        public struct Display : INetworkSerializable, IEquatable<Display>
        {
            public float Seconds;
            public byte Gates, LastSlotPlusOne;
            public LabGravityMode Mode;
            public bool Up, FacesRight, Rising;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Seconds);
                serializer.SerializeValue(ref Gates);
                serializer.SerializeValue(ref LastSlotPlusOne);
                serializer.SerializeValue(ref Mode);
                serializer.SerializeValue(ref Up);
                serializer.SerializeValue(ref FacesRight);
                serializer.SerializeValue(ref Rising);
            }

            public bool Equals(Display other) => Seconds == other.Seconds && Gates == other.Gates
                && LastSlotPlusOne == other.LastSlotPlusOne && Mode == other.Mode && Up == other.Up
                && FacesRight == other.FacesRight && Rising == other.Rising;
        }

        private const float GravityAcceleration = 26.9824f;
        private const float SpeedLimit = 20.8896f;
        private const float SpringSpeed = 26.7648f;
        private const float SpringAcceleration = 34.3808f;
        private const float RetainedFlipVelocity = .60f;
        private const float ProjectileSpeed = 22.08f;
        private static readonly Color BeamOff = new(.64f, .36f, .1f, .42f);

        [SerializeField] private Surface[] surfaces;
        [SerializeField] private BoxCollider2D[] spikes;
        [SerializeField] private Button[] buttons;
        [SerializeField] private Laser[] lasers;
        [SerializeField] private Sprite laserIdleArt, laserActiveArt;
        [SerializeField] private Saw[] saws;
        [SerializeField] private Shooter[] shooters;
        [SerializeField] private Transform leftWall, rightWall;
        [SerializeField] private BoxCollider2D exit;
        [SerializeField] private SpriteRenderer chick;
        [SerializeField] private Sprite idle, jump, fall;
        [SerializeField] private Sprite[] runFrames;

        private readonly NetworkVariable<Display> display = new(new Display { FacesRight = true });
        private readonly ContactPoint2D[] contacts = new ContactPoint2D[16];
        private readonly HashSet<Collider2D> springs = new();
        private readonly Dictionary<Collider2D, string> hazards = new();
        private readonly Dictionary<Collider2D, bool> buttonFaces = new();
        private LabCharacterNetworkController character;
        private LabJumpPermissionManager permissions;
        private Rigidbody2D body;
        private BoxCollider2D bodyCollider;
        private PlayerMove movement;
        private double elapsed;
        private float runTime;
        private string retryStatus;

        public bool GravityUp => display.Value.Up;
        public bool GreenOpen => (display.Value.Gates & 1) != 0;
        public bool BlueOpen => (display.Value.Gates & 2) != 0;
        public float Elapsed => display.Value.Seconds;
        public LabGravityMode Mode => display.Value.Mode;
        public int LastSlot => display.Value.LastSlotPlusOne - 1;
        private bool CanFlip => character.GameplayEnabled && (Mode == LabGravityMode.Relay
            || Mode != LabGravityMode.Spring && FindSupport(GravityUp ? 1 : -1));
        bool IStagePermissionAction.CanUsePermission => CanFlip;
        bool IStagePermissionAction.AllowMultipleUsesPerFrame => true;

        private void Awake()
        {
            character = GetComponent<LabCharacterNetworkController>();
            permissions = GetComponent<LabJumpPermissionManager>();
            body = GetComponent<Rigidbody2D>();
            bodyCollider = GetComponent<BoxCollider2D>();
            movement = GetComponent<PlayerMove>();

            foreach (Surface surface in surfaces)
                if (surface.Kind == LabGravitySurface.Spring) springs.Add(surface.Collider);
            foreach (Button button in buttons) buttonFaces.Add(button.Collider, button.OnCeiling);
            foreach (BoxCollider2D spike in spikes) hazards.Add(spike, "Spike contact. Retrying...");
            foreach (Laser laser in lasers) hazards.Add(laser.Span, "Laser contact. Retrying...");
            foreach (Saw saw in saws) hazards.Add(saw.Body, "Saw contact. Retrying...");
            foreach (Shooter shooter in shooters)
                hazards.Add(shooter.Projectile.GetComponent<CircleCollider2D>(), "Projectile contact. Retrying...");
        }

        public override void OnNetworkSpawn()
        {
            display.OnValueChanged += OnDisplayChanged;
            ApplyGates();
        }

        public override void OnNetworkDespawn()
        {
            display.OnValueChanged -= OnDisplayChanged;
            base.OnNetworkDespawn();
        }

        void IStageRules.ResetForAttempt()
        {
            elapsed = 0;
            retryStatus = null;
            SetGravity(-1, false);
            display.Value = new Display { FacesRight = true };
            UpdateThreats(0);
        }

        bool IStagePermissionAction.TryUsePermission(int slot)
        {
            if (!CanFlip) return false;

            // 반전 후 이전 방향으로 밀리는 거리를 줄이고 남은 권한으로 다시 반전할 수 있게 합니다.
            Vector2 velocity = body.linearVelocity;
            velocity.y *= RetainedFlipVelocity;
            body.linearVelocity = velocity;
            var state = display.Value;
            state.Up = !state.Up;
            state.Mode = LabGravityMode.Relay;
            state.LastSlotPlusOne = (byte)(slot + 1);
            SetGravity(state.Up ? 1 : -1, false);
            display.Value = state;
            return true;
        }

        string IStageRules.GetStatus(LabGamePhase phase, int localSlot) => phase switch
        {
            LabGamePhase.Playing => GetInputStatus(localSlot),
            LabGamePhase.Retrying => retryStatus,
            _ => null
        };

        private string GetInputStatus(int slot) => Mode switch
        {
            LabGravityMode.Fall => "Gravity is locked during free fall.",
            LabGravityMode.Spring => "Gravity is locked during the spring launch.",
            _ when slot >= 0 && permissions.GetRemainingCount(slot) == 0 => "No flips left. Ask a teammate or reach a recovery.",
            _ => "Press Space to flip gravity."
        };

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || !character.GameplayEnabled) return;

            var state = display.Value;
            int direction = state.Up ? 1 : -1;
            Vector2 velocity = body.linearVelocity;
            Collider2D support = FindSupport(direction);
            if (support)
            {
                state.LastSlotPlusOne = 0;
                bool launch = direction < 0 && springs.Contains(support);
                state.Mode = launch ? LabGravityMode.Spring : LabGravityMode.Surface;
                if (launch) velocity.y = SpringSpeed;
            }
            else if (state.Mode == LabGravityMode.Surface)
            {
                state.Mode = LabGravityMode.Fall;
            }

            bool spring = state.Mode == LabGravityMode.Spring;
            SetGravity(direction, spring);
            float limit = spring ? SpringSpeed : SpeedLimit;
            // 물리 스텝에서 붙을 중력까지 포함해 기존 최대 세로 속도를 지킵니다.
            float gravityStep = Physics2D.gravity.y * body.gravityScale * Time.fixedDeltaTime;
            velocity.y = Mathf.Clamp(velocity.y + gravityStep, -limit, limit) - gravityStep;
            body.linearVelocity = velocity;

            elapsed += Time.fixedDeltaTime;
            state.Seconds = (float)elapsed;
            state.FacesRight = movement.IsMovingRight;
            state.Rising = velocity.y * direction < 0;
            display.Value = state;
            UpdateThreats(elapsed);
        }

        private void SetGravity(int direction, bool spring)
            => body.gravityScale = direction * (spring ? SpringAcceleration : GravityAcceleration) / Physics2D.gravity.y;

        private Collider2D FindSupport(int direction)
        {
            // 바닥과 천장을 모두 사용하므로 실제 접촉의 방향을 현재 중력과 대조합니다.
            if (body.linearVelocity.y * direction < -.01f) return null;
            Collider2D support = null;
            int count = body.GetContacts(contacts);
            for (int i = 0; i < count; i++)
            {
                var contact = contacts[i];
                if (contact.normal.y * direction >= -.5f) continue;
                Collider2D other = contact.collider == bodyCollider ? contact.otherCollider : contact.collider;
                if (springs.Contains(other)) return other;
                support = other;
            }
            return support;
        }

        private void OnTriggerEnter2D(Collider2D other) => HandleTrigger(other);
        private void OnTriggerStay2D(Collider2D other) => HandleTrigger(other);

        private void HandleTrigger(Collider2D other)
        {
            if (!IsSpawned || !IsServer || !character.GameplayEnabled || !other.enabled) return;

            if (hazards.TryGetValue(other, out string failure))
            {
                if (!IsLethalContact(other)) return;
                retryStatus = failure;
                character.TryFailStage();
            }
            else if (buttonFaces.TryGetValue(other, out bool ceiling)
                && GravityUp == ceiling && FindSupport(ceiling ? 1 : -1))
            {
                var state = display.Value;
                state.Gates |= (byte)(ceiling ? 1 : 2);
                display.Value = state;
            }
            else if (other == exit && GreenOpen && BlueOpen)
            {
                character.TryClearStage();
            }
        }

        private bool IsLethalContact(Collider2D other)
        {
            // 가시의 투명한 모서리에서는 기존과 같은 여유를 줍니다.
            if (Array.IndexOf(spikes, other) < 0) return true;
            Bounds player = bodyCollider.bounds;
            Bounds spike = other.bounds;
            return player.max.x - .192f > spike.min.x && player.min.x + .192f < spike.max.x
                && player.min.y + .288f < spike.max.y && player.max.y - .288f > spike.min.y;
        }

        private static byte GateBit(LabGravitySurface kind) => kind switch
        {
            LabGravitySurface.GreenGate => 1,
            LabGravitySurface.BlueGate => 2,
            _ => 0
        };

        private void OnDisplayChanged(Display previous, Display current)
        {
            if (previous.Gates != current.Gates) ApplyGates();
        }

        private void ApplyGates()
        {
            foreach (var surface in surfaces)
            {
                byte bit = GateBit(surface.Kind);
                if (bit == 0) continue;
                bool closed = (display.Value.Gates & bit) == 0;
                surface.Collider.enabled = closed;
                surface.Art.enabled = closed;
            }
            foreach (var button in buttons)
                button.Art.color = (button.OnCeiling ? GreenOpen : BlueOpen) ? new Color(.44f, .54f, .63f) : Color.white;
        }

        private void UpdateThreats(double time)
        {
            bool laserOn = time % 4 < 2;
            foreach (var laser in lasers)
            {
                if (IsServer) laser.Span.enabled = laserOn;
                laser.Beam.sprite = laserOn ? laserActiveArt : laserIdleArt;
                laser.Beam.color = laserOn ? Color.white : BeamOff;
            }
            foreach (var saw in saws)
            {
                double fraction = 1 - Math.Abs((time + saw.Offset) % saw.Period / saw.Period * 2 - 1);
                saw.Body.transform.position = Vector3.Lerp(saw.Start.position, saw.End.position, (float)fraction);
                saw.Body.transform.localRotation = Quaternion.Euler(0f, 0f, (float)(time * 132));
            }
            foreach (var gun in shooters)
            {
                float x = leftWall.position.x + (float)((time - gun.Offset) % 4) * ProjectileSpeed;
                bool fired = time >= gun.Offset && x <= rightWall.position.x + .512f;
                gun.Projectile.gameObject.SetActive(fired);
                if (fired) gun.Projectile.position = new Vector3(x, gun.Emitter.position.y, 0f);
            }
        }

        private void LateUpdate()
        {
            if (!IsSpawned) return;
            var state = display.Value;
            if (!IsServer) UpdateThreats(state.Seconds);
            if (!chick) return;
            chick.flipX = !state.FacesRight;
            chick.flipY = state.Up;
            if (character.GameplayEnabled && state.Mode == LabGravityMode.Surface && runFrames.Length > 0)
            {
                runTime += Time.deltaTime;
                chick.sprite = runFrames[(int)(runTime * 10f) % runFrames.Length];
                return;
            }
            runTime = 0f;
            chick.sprite = !character.GameplayEnabled || state.Mode == LabGravityMode.Surface ? idle : state.Rising ? jump : fall;
        }
    }
}
