using JumpJumpJumpJump.Networking;
using System;
using System.Collections.Generic;
using Unity.Netcode;
using JumpJumpJumpJump.Audio;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterB
{
    public enum LabGravitySurface : byte { Fixed, GreenGate, BlueGate, Spring, DropFloor }
    public enum LabGravityMode : byte { Surface, Fall, Relay, Spring }

    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(SharedCharacterNetworkController), typeof(BoxCollider2D))]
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
            public Sprite ReleasedArt, PressedArt;
            public bool OnCeiling;
        }

        [Serializable] private struct Laser
        {
            public BoxCollider2D Span;
            public SpriteRenderer Beam;
            public float Offset;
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
            public byte Gates, LastSlotPlusOne, HitProjectiles;
            public LabGravityMode Mode;
            public bool Up, FacesRight, Rising;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Seconds);
                serializer.SerializeValue(ref Gates);
                serializer.SerializeValue(ref LastSlotPlusOne);
                serializer.SerializeValue(ref HitProjectiles);
                serializer.SerializeValue(ref Mode);
                serializer.SerializeValue(ref Up);
                serializer.SerializeValue(ref FacesRight);
                serializer.SerializeValue(ref Rising);
            }

            public bool Equals(Display other) => Seconds == other.Seconds && Gates == other.Gates
                && LastSlotPlusOne == other.LastSlotPlusOne && HitProjectiles == other.HitProjectiles
                && Mode == other.Mode && Up == other.Up
                && FacesRight == other.FacesRight && Rising == other.Rising;
        }

        private const float GravityAcceleration = 26.9824f;
        private const float SpeedLimit = 20.8896f;
        private const float SpringSpeed = 26.7648f;
        private const float SpringAcceleration = 34.3808f;
        private const float RetainedFlipVelocity = .60f;
        private const float ProjectileSpeed = 20.8f;
        private const float LaserPeriod = 4f, LaserOnSeconds = 2f;
        private const byte DropOpenBit = 4, DropPassedBit = 8;
        private static readonly Color BeamOff = new(.64f, .36f, .1f, .42f);

        [SerializeField] private Surface[] surfaces;
        [SerializeField] private BoxCollider2D[] spikes;
        [SerializeField] private Button[] buttons;
        [SerializeField] private Button dropSwitch;
        [SerializeField] private Laser[] lasers;
        [SerializeField] private Sprite laserIdleArt, laserActiveArt;
        [SerializeField] private Saw[] saws;
        [SerializeField, Min(0.1f), Tooltip("한 발사기가 같은 줄에 다시 발사할 때까지의 시간")]
        private float projectilePeriod = 1.8f;
        [SerializeField] private Shooter[] shooters;
        [SerializeField] private Transform projectileStopBoundary;
        [SerializeField] private Transform leftWall, rightWall;
        [SerializeField, Min(0f)] private float moveSpeed = 7.936f;
        [SerializeField] private BoxCollider2D exit;
        [SerializeField] private SpriteRenderer chick;
        [SerializeField] private Sprite idle, jump, fall;
        [SerializeField] private Sprite[] runFrames;

        private readonly NetworkVariable<Display> display = new(new Display { FacesRight = true });
        private readonly ContactPoint2D[] contacts = new ContactPoint2D[16];
        private readonly HashSet<Collider2D> springs = new();
        private readonly Dictionary<Collider2D, string> hazards = new();
        private readonly Dictionary<Collider2D, bool> buttonFaces = new();
        private readonly Dictionary<Collider2D, int> projectileIndices = new();
        private SharedCharacterNetworkController character;
        private JumpPermissionManager permissions;
        private Rigidbody2D body;
        private BoxCollider2D bodyCollider;
        private float[] projectileRadii;
        private double elapsed;
        private ChickAnimation chickAnimation;
        private string retryStatus;
        private int travelDirection = 1;
        private bool enteredDrop, hasDropFloor, hasBlueGate;
        private Bounds dropBounds;
        private Vector2 previousPlayerCenter;

        public bool GravityUp => display.Value.Up;
        public bool GreenOpen => (display.Value.Gates & 1) != 0;
        public bool BlueOpen => (display.Value.Gates & 2) != 0;
        public bool DropClosed => (display.Value.Gates & DropOpenBit) == 0;
        public float Elapsed => display.Value.Seconds;
        public LabGravityMode Mode => display.Value.Mode;
        internal bool CameraFacingRight => display.Value.FacesRight;
        internal int CameraVerticalTravel
        {
            get
            {
                Display state = display.Value;
                if (state.Mode == LabGravityMode.Surface) return 0;
                return state.Up != state.Rising ? 1 : -1;
            }
        }
        public int LastSlot => display.Value.LastSlotPlusOne - 1;
        private bool CanFlip => character.IsStageGameplayRunning && (Mode == LabGravityMode.Relay
            || Mode != LabGravityMode.Spring && FindSupport(GravityUp ? 1 : -1));
        bool IStagePermissionAction.CanUsePermission => CanFlip;
        bool IStagePermissionAction.AllowMultipleUsesPerFrame => true;

        private void Awake()
        {
            character = GetComponent<SharedCharacterNetworkController>();
            permissions = GetComponent<JumpPermissionManager>();
            body = GetComponent<Rigidbody2D>();
            bodyCollider = GetComponent<BoxCollider2D>();
            foreach (Surface surface in surfaces)
            {
                if (surface.Kind == LabGravitySurface.Spring) springs.Add(surface.Collider);
                if (surface.Kind == LabGravitySurface.BlueGate) hasBlueGate = true;
                if (surface.Kind != LabGravitySurface.DropFloor) continue;
                hasDropFloor = true;
                dropBounds = surface.Art.bounds;
            }
            foreach (Button button in buttons) buttonFaces.Add(button.Collider, button.OnCeiling);
            foreach (BoxCollider2D spike in spikes) hazards.Add(spike, "Spike contact. Retrying...");
            foreach (Laser laser in lasers) hazards.Add(laser.Span, "Laser contact. Retrying...");
            foreach (Saw saw in saws) hazards.Add(saw.Body, "Saw contact. Retrying...");
            projectileRadii = new float[shooters.Length];
            for (int i = 0; i < shooters.Length; i++)
            {
                CircleCollider2D collider = shooters[i].Projectile.GetComponent<CircleCollider2D>();
                projectileIndices.Add(collider, i);
                Vector3 scale = collider.transform.lossyScale;
                projectileRadii[i] = collider.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y));
            }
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
            travelDirection = 1;
            enteredDrop = false;
            previousPlayerCenter = body.position;
            SetGravity(-1, false);
            display.Value = new Display { FacesRight = true };
            UpdateThreats(display.Value);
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
            permissions.PlayApprovedActionSound(slot, state.Up ? "GravityUp" : "GravityDown", actualJump: false);
            return true;
        }

        string IStageRules.GetStatus(SharedGamePhase phase, int localSlot) => phase switch
        {
            SharedGamePhase.Playing => GetInputStatus(localSlot),
            SharedGamePhase.Retrying => retryStatus,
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
            if (!IsSpawned || !IsServer || !character.IsStageGameplayRunning) return;

            var state = display.Value;
            int direction = state.Up ? 1 : -1;
            Vector2 velocity = body.linearVelocity;
            Collider2D support = FindSupport(direction);
            if (support)
            {
                state.LastSlotPlusOne = 0;
                bool launch = direction < 0 && springs.Contains(support);
                if (launch && state.Mode != LabGravityMode.Spring) permissions.PlayApprovedEffect(SoundIds.Spring);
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
            velocity.x = moveSpeed * travelDirection;
            body.linearVelocity = velocity;

            double previousElapsed = elapsed;
            elapsed += Time.fixedDeltaTime;
            for (int i = 0; i < shooters.Length; i++)
                if (ShotIndex(previousElapsed, shooters[i].Offset) != ShotIndex(elapsed, shooters[i].Offset))
                {
                    state.HitProjectiles = (byte)(state.HitProjectiles & ~(1 << i));
                    if (elapsed >= shooters[i].Offset)
                    {
                        Vector3 origin = new(leftWall.position.x, shooters[i].Emitter.position.y, 0f);
                        permissions.PlayApprovedVisibleEffect(SoundIds.Launch, new Bounds(origin, Vector3.one * projectileRadii[i] * 2f));
                    }
                }
            foreach (var laser in lasers)
                if (LaserPhase((float)previousElapsed, laser.Offset) >= LaserOnSeconds &&
                    LaserPhase((float)elapsed, laser.Offset) < LaserOnSeconds)
                    permissions.PlayApprovedVisibleEffect(SoundIds.Laser, laser.Beam.bounds);
            state.Seconds = (float)elapsed;
            state.FacesRight = travelDirection > 0;
            state.Rising = velocity.y * direction < 0;
            UpdateDropFloor(ref state, bodyCollider.bounds);
            display.Value = state;
            UpdateThreats(state);
        }

        // 발판을 아래로 통과한 뒤 캐릭터가 완전히 벗어났을 때만 닫습니다.
        private void UpdateDropFloor(ref Display state, Bounds player)
        {
            Vector2 center = player.center;
            if (hasDropFloor && (state.Gates & DropOpenBit) != 0)
            {
                float beforeFeet = previousPlayerCenter.y - player.extents.y;
                float afterFeet = player.min.y;
                if (beforeFeet >= dropBounds.max.y && afterFeet < dropBounds.max.y)
                {
                    float crossing = (beforeFeet - dropBounds.max.y) / (beforeFeet - afterFeet);
                    float x = Mathf.Lerp(previousPlayerCenter.x, center.x, crossing);
                    enteredDrop = travelDirection < 0 && x >= dropBounds.min.x && x <= dropBounds.max.x;
                }
                if (enteredDrop && player.max.y <= dropBounds.min.y)
                {
                    state.Gates = (byte)((state.Gates & ~DropOpenBit) | DropPassedBit);
                    permissions.PlayApprovedEffect(SoundIds.Gate);
                    enteredDrop = false;
                }
                if (afterFeet >= dropBounds.max.y) enteredDrop = false;
            }
            previousPlayerCenter = center;
        }

        private void OnCollisionEnter2D(Collision2D collision) => CheckWall(collision);
        private void OnCollisionStay2D(Collision2D collision) => CheckWall(collision);

        private void CheckWall(Collision2D collision)
        {
            if (!IsSpawned || !IsServer || !character.IsStageGameplayRunning) return;
            for (int i = 0; i < collision.contactCount; i++)
            {
                Vector2 normal = collision.GetContact(i).normal;
                if (Mathf.Abs(normal.x) <= Mathf.Abs(normal.y) || normal.x * travelDirection >= 0f) continue;
                SetTravelDirection(-travelDirection);
                return;
            }
        }

        private void SetTravelDirection(int direction)
        {
            travelDirection = direction;
            Vector2 velocity = body.linearVelocity;
            velocity.x = moveSpeed * travelDirection;
            body.linearVelocity = velocity;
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
            if (!IsSpawned || !IsServer || !character.IsStageGameplayRunning || !other.enabled) return;

            if (projectileIndices.TryGetValue(other, out int shooter))
            {
                var state = display.Value;
                if (!TryApplyProjectileHit(ref state, shooter)) return;
                other.gameObject.SetActive(false);
                display.Value = state;
                permissions.PlayApprovedEffect(SoundIds.Hit);
            }
            else if (hazards.TryGetValue(other, out string failure))
            {
                if (!IsLethalContact(other)) return;
                retryStatus = failure;
                character.TryFailStage(SoundIds.Hit);
            }
            else if (buttonFaces.TryGetValue(other, out bool ceiling)
                && GravityUp == ceiling && FindSupport(ceiling ? 1 : -1))
            {
                var state = display.Value;
                byte previousGates = state.Gates;
                state.Gates |= (byte)(ceiling ? 1 : 2);
                display.Value = state;
                if (state.Gates != previousGates) permissions.PlayApprovedEffect(SoundIds.Gate);
            }
            else if (other == dropSwitch.Collider)
            {
                var state = display.Value;
                if (TryOpenDropFloor(ref state))
                {
                    display.Value = state;
                    permissions.PlayApprovedEffect(SoundIds.Gate);
                }
            }
            else if (other == exit && GreenOpen && (!hasBlueGate || BlueOpen)
                && (!hasDropFloor || (display.Value.Gates & DropPassedBit) != 0))
            {
                character.TryClearStage();
            }
        }

        private bool TryOpenDropFloor(ref Display state)
        {
            if (state.Up || travelDirection < 0 || (state.Gates & (DropOpenBit | DropPassedBit)) != 0
                || !FindSupport(-1)) return false;
            state.Gates |= DropOpenBit;
            return true;
        }

        // 투사체는 한 번만 판정하며 진행 방향을 항상 오른쪽 가시 벽으로 설정합니다.
        private bool TryApplyProjectileHit(ref Display state, int shooter)
        {
            int bit = 1 << shooter;
            if ((state.HitProjectiles & bit) != 0) return false;
            state.HitProjectiles |= (byte)bit;
            SetTravelDirection(1);
            state.FacesRight = true;
            return true;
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
                if (surface.Kind == LabGravitySurface.DropFloor)
                {
                    surface.Collider.enabled = DropClosed;
                    surface.Art.color = new Color(1f, 1f, 1f, DropClosed ? 1f : .38f);
                    continue;
                }
                byte bit = GateBit(surface.Kind);
                if (bit == 0) continue;
                bool closed = (display.Value.Gates & bit) == 0;
                surface.Collider.enabled = closed;
                surface.Art.enabled = closed;
            }
            foreach (var button in buttons)
                ApplyButtonArt(button, button.OnCeiling ? GreenOpen : BlueOpen);
            ApplyButtonArt(dropSwitch, (display.Value.Gates & (DropOpenBit | DropPassedBit)) != 0);
        }

        private static void ApplyButtonArt(Button button, bool pressed)
        {
            Sprite sprite = pressed ? button.PressedArt : button.ReleasedArt;
            if (button.Art && sprite) button.Art.sprite = sprite;
        }

        private int ShotIndex(double time, float offset) => (int)Math.Floor((time - offset) / projectilePeriod);

        private static float LaserPhase(float elapsedSeconds, float offset)
            => Mathf.Repeat(elapsedSeconds + offset, LaserPeriod);

        private void UpdateThreats(Display state)
        {
            double time = state.Seconds;
            foreach (var laser in lasers)
            {
                bool laserOn = LaserPhase(state.Seconds, laser.Offset) < LaserOnSeconds;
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
            for (int i = 0; i < shooters.Length; i++)
            {
                var gun = shooters[i];
                float x = leftWall.position.x + (float)((time - gun.Offset) % projectilePeriod) * ProjectileSpeed;
                float endX = projectileStopBoundary.position.x - projectileRadii[i];
                bool fired = time >= gun.Offset && x <= endX
                    && (state.HitProjectiles & (1 << i)) == 0;
                gun.Projectile.gameObject.SetActive(fired);
                if (fired) gun.Projectile.position = new Vector3(x, gun.Emitter.position.y, 0f);
            }
        }

        private void LateUpdate()
        {
            if (!IsSpawned) return;
            var state = display.Value;
            if (!IsServer) UpdateThreats(state);
            if (!chick) return;
            chick.flipX = !state.FacesRight;
            chick.flipY = state.Up;
            ChickPose pose = ChickAnimation.Motion(character.IsStageGameplayRunning,
                state.Mode == LabGravityMode.Surface, state.Rising);
            chickAnimation.Play(chick, pose, idle, runFrames, jump, fall);
        }
    }
}
