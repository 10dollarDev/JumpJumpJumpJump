using System;
using Unity.Netcode;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterB
{
    // 정전 릴레이의 규칙만 호스트에서 처리하며 기존 방, 재시작, 회복 흐름을 사용합니다.
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(LabCharacterNetworkController), typeof(Rigidbody2D), typeof(BoxCollider2D))]
    public sealed class LabBlackoutStage : NetworkBehaviour, IStageRules, IStageRoleRules,
        IStagePermissionAction, IStagePermissionDistribution
    {
        public const float Unit = 1f / 32f;
        private const float CeilingContactPadding = 0.01f;

        [Serializable]
        public struct Lift
        {
            public Collider2D Surface;
            public Transform Platform;
            public float LitHeight, DarkHeight, Speed;
        }

        [Serializable]
        public struct Gate
        {
            public Transform Panel;
            public Collider2D Button;
            public Vector2 Center, Size;
            public float Travel, Speed;
            public bool SlidesLeft;
        }

        [Serializable]
        public struct Sensor
        {
            public PolygonCollider2D Area;
            public SpriteRenderer Cone;
            public LineRenderer Outline;
            public bool ActiveWithPower;
        }

        [Serializable]
        public struct Beam
        {
            public Vector2 Start, End;
            public CapsuleCollider2D Hitbox;
            public LineRenderer Glow, Core;
            public bool ActiveWithPower;
        }

        public struct State : INetworkSerializable, IEquatable<State>
        {
            public Vector3 FirstLifts, LastLifts;
            public float Elapsed, PinkOpening, CyanOpening;
            public byte Switches;
            public bool Blackout, FacingLeft, Grounded, Rising;

            internal float GetLift(int i) => i < 3 ? FirstLifts[i] : LastLifts[i - 3];
            internal void SetLift(int i, float height)
            {
                if (i < 3) FirstLifts[i] = height;
                else LastLifts[i - 3] = height;
            }

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref FirstLifts);
                serializer.SerializeValue(ref LastLifts);
                serializer.SerializeValue(ref Elapsed);
                serializer.SerializeValue(ref PinkOpening);
                serializer.SerializeValue(ref CyanOpening);
                serializer.SerializeValue(ref Switches);
                serializer.SerializeValue(ref Blackout);
                serializer.SerializeValue(ref FacingLeft);
                serializer.SerializeValue(ref Grounded);
                serializer.SerializeValue(ref Rising);
            }

            public bool Equals(State other) => FirstLifts.Equals(other.FirstLifts) && LastLifts.Equals(other.LastLifts)
                && Elapsed == other.Elapsed && PinkOpening == other.PinkOpening && CyanOpening == other.CyanOpening
                && Switches == other.Switches && Blackout == other.Blackout && FacingLeft == other.FacingLeft
                && Grounded == other.Grounded && Rising == other.Rising;
        }

        [SerializeField] private Lift[] lifts;
        [SerializeField] private Gate pinkGate, cyanGate;
        [SerializeField] private Collider2D boostPad, exit;
        [SerializeField] private SpriteRenderer[] boostRails;
        [SerializeField] private LineRenderer[] boostArrows;
        [SerializeField] private Collider2D shaftLeftWall, shaftRightWall, shaftEntrance;
        [SerializeField] private Collider2D[] spikes;
        [SerializeField] private Sensor[] sensors;
        [SerializeField] private Beam[] fixedBeams, corridorBeams, shaftBeams;
        [SerializeField] private Collider2D[] corridorLaserFloors;
        [SerializeField] private float corridorStart, corridorSpacing, corridorSpeed;
        [SerializeField] private float shaftFloor, shaftTop, shaftSpeed;
        [SerializeField] private Rect liftPit;
        [SerializeField] private float fallHeight, liftCeiling;
        [SerializeField] private Camera stageCamera;
        [SerializeField, Min(0f)] private float moveSpeed = 6.72f;
        [SerializeField, Min(0f)] private float boostSpeed = 14.92f;
        [SerializeField, Min(0f)] private float jumpSpeed = 468f * Unit;
        [SerializeField] private SpriteRenderer shade, chick;
        [SerializeField] private Sprite idle, jump, fall;
        [SerializeField] private Sprite[] runFrames;

        private readonly NetworkVariable<State> state = new();
        private readonly NetworkVariable<int> operatorSlot = new(-1);
        private readonly ContactPoint2D[] contacts = new ContactPoint2D[12];
        private LabCharacterNetworkController character;
        private Rigidbody2D body;
        private BoxCollider2D player;
        private bool jumping;
        private Collider2D boostSurface;
        private float runTime;
        private string failure;

        private int OperatorSlot => operatorSlot.Value;
        bool IStageRoleRules.NeedsSelection => OperatorSlot < 0;
        bool IStagePermissionAction.CanUsePermission => IsReadyToJump();
        bool IStagePermissionAction.AllowMultipleUsesPerFrame => false;
        public event Action DistributionChanged;

        private void Awake()
        {
            character = GetComponent<LabCharacterNetworkController>();
            body = GetComponent<Rigidbody2D>();
            player = GetComponent<BoxCollider2D>();
        }

        public override void OnNetworkSpawn()
        {
            operatorSlot.OnValueChanged += OnOperatorChanged;
            if (IsServer) ((IStageRules)this).ResetForAttempt();
            ApplyWorld(state.Value);
        }

        public override void OnNetworkDespawn()
        {
            operatorSlot.OnValueChanged -= OnOperatorChanged;
            base.OnNetworkDespawn();
        }

        private void OnOperatorChanged(int previous, int current) => DistributionChanged?.Invoke();

        void IStageRoleRules.ResetSelection() => operatorSlot.Value = -1;

        // 호스트에 먼저 도착한 역할 선택 입력으로 전원 담당을 확정합니다.
        bool IStageRoleRules.TrySelect(int slot)
        {
            if (OperatorSlot >= 0 || slot < 0 || slot >= 4) return false;
            operatorSlot.Value = slot;
            return true;
        }

        void IStageRules.ResetForAttempt()
        {
            jumping = false;
            boostSurface = null;
            failure = null;
            var initial = new State { Grounded = true };
            for (int i = 0; i < lifts.Length; i++) initial.SetLift(i, lifts[i].LitHeight);
            state.Value = initial;
            ApplyWorld(initial);
        }

        bool IStageRoleRules.TryHandleSpacePress(int slot)
        {
            if (slot < 0 || slot != OperatorSlot) return false;
            var current = state.Value;
            current.Blackout = !current.Blackout;
            state.Value = current;
            return true;
        }

        int IStagePermissionDistribution.GetCapacity(int playerCount, int slot)
        {
            int selected = OperatorSlot;
            if (playerCount < 2 || playerCount > 4 || slot < 0 || slot >= playerCount || slot == selected) return 0;
            if (selected < 0 || selected >= playerCount) return JumpPermissionManager.GetStartingCapacity(playerCount, slot);
            // 전원 담당의 색을 건너뛰고 나머지 색에 기존 순서로 네 개를 나눕니다.
            return playerCount == 2 ? JumpPermissionManager.TeamJumpCapacity
                : JumpPermissionManager.GetStartingCapacity(playerCount - 1, slot > selected ? slot - 1 : slot);
        }

        JumpPlayerColor IStagePermissionDistribution.GetRecoveryRecipient(JumpPlayerColor color)
            => (int)color == OperatorSlot
                ? (OperatorSlot == 0 ? JumpPlayerColor.Blue : JumpPlayerColor.Red)
                : color;

        string IStageRules.GetStatus(LabGamePhase phase, int slot) => phase switch
        {
            LabGamePhase.WaitingForStageSetup => "",
            LabGamePhase.Playing when slot >= 0 && slot == OperatorSlot => state.Value.Blackout
                ? "Power off · Press Space to restore power" : "Power on · Press Space for blackout",
            LabGamePhase.Playing => state.Value.Blackout ? "Power off · Space to jump" : "Power on · Space to jump",
            LabGamePhase.Retrying when failure != null => failure,
            LabGamePhase.Retrying => "Retrying...",
            LabGamePhase.Cleared => "Blackout Relay cleared!",
            _ => null
        };

        bool IStagePermissionAction.TryUsePermission(int slot)
        {
            if (slot == OperatorSlot || !IsReadyToJump()) return false;
            Jump();
            return true;
        }

        private bool IsReadyToJump() => body && (jumping || Ground() != null);

        private void Jump()
        {
            jumping = true;
            var velocity = body.linearVelocity;
            velocity.y = jumpSpeed;
            body.linearVelocity = velocity;
        }

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || !character.GameplayEnabled) return;
            var current = state.Value;
            bool survived = Step(ref current, Time.fixedDeltaTime);
            state.Value = current;
            if (!survived) character.TryFailStage();
            else if (Overlaps(exit)) character.TryClearStage();
        }

        private bool Step(ref State current, float dt)
        {
            var ground = body.linearVelocity.y <= 0.1f ? Ground() : null;
            current.Elapsed += dt;
            current.Grounded = ground;
            current.Rising = body.linearVelocity.y > 0.1f;
            if (ground)
            {
                jumping = false;
                if (!current.Blackout && ground.bounds.max.y <= boostPad.bounds.min.y + 0.15f && Overlaps(boostPad))
                    boostSurface = ground;
                // 발판 끝의 접촉이 끊기고 비행하는 동안 가속을 유지합니다.
                else if (current.Blackout || ground != boostSurface
                    || player.bounds.center.x < boostPad.bounds.min.x)
                    boostSurface = null;
            }

            Vector2 velocity = body.linearVelocity;
            velocity.x = (current.FacingLeft ? -1f : 1f) * (boostSurface ? boostSpeed : moveSpeed);
            body.linearVelocity = velocity;

            Bounds playerBounds = player.bounds;
            for (int i = 0; i < lifts.Length; i++)
            {
                var lift = lifts[i];
                float prior = current.GetLift(i);
                float height = Mathf.MoveTowards(prior, current.Blackout ? lift.DarkHeight : lift.LitHeight, lift.Speed * dt);
                bool riding = ground == lift.Surface;
                if (height > prior)
                    height = LimitLiftRise(lift.Surface, prior, height, playerBounds, riding);
                if (riding && height != prior)
                    body.position += Vector2.up * (height - prior);
                current.SetLift(i, height);
            }

            if (ground && Overlaps(pinkGate.Button)) current.Switches |= 1;
            if (ground && Overlaps(cyanGate.Button)) current.Switches |= 2;
            if (!current.Blackout)
            {
                if ((current.Switches & 1) != 0)
                    current.PinkOpening = Mathf.MoveTowards(current.PinkOpening, pinkGate.Travel, pinkGate.Speed * dt);
                if ((current.Switches & 2) != 0)
                    current.CyanOpening = Mathf.MoveTowards(current.CyanOpening, cyanGate.Travel, cyanGate.Speed * dt);
            }
            ApplyWorld(current);
            // 이동한 발판과 레이저의 콜라이더 위치를 같은 틱에 반영합니다.
            Physics2D.SyncTransforms();

            Bounds bounds = player.bounds;
            bool blackout = current.Blackout;
            if (bounds.min.y <= fallHeight || (bounds.max.y <= liftPit.yMin
                && bounds.center.x >= liftPit.xMin && bounds.center.x < liftPit.xMax))
                failure = "Fell below the stage.";
            else if (Array.Exists(spikes, Overlaps))
                failure = "Spike contact.";
            else if (Array.Exists(sensors, sensor => sensor.ActiveWithPower != blackout && Overlaps(sensor.Area)))
                failure = "Camera detected you.";
            else if (Array.Exists(fixedBeams, TouchesActiveBeam) || Array.Exists(corridorBeams, TouchesActiveBeam)
                || Array.Exists(shaftBeams, TouchesActiveBeam))
                failure = "Laser contact.";
            return failure == null;
        }

        private float LimitLiftRise(Collider2D surface, float prior, float target, Bounds playerBounds, bool riding)
        {
            Bounds deck = surface.bounds;
            bool aboveDeck = playerBounds.center.y >= deck.max.y && playerBounds.min.y < liftCeiling
                && playerBounds.min.x < deck.max.x && playerBounds.max.x > deck.min.x;
            if (!riding && !aboveDeck) return target;

            // 접촉이 끊기는 틱에도 캐릭터가 발판 위에 있으면 천장 아래의 공간을 확보합니다.
            float head = riding ? Mathf.Max(playerBounds.max.y, deck.max.y + playerBounds.size.y)
                : deck.max.y + playerBounds.size.y;
            float room = Mathf.Max(0f, liftCeiling - CeilingContactPadding - head);
            return Mathf.Min(target, prior + room);
        }

        private bool TouchesActiveBeam(Beam beam) => beam.Hitbox.enabled && Overlaps(beam.Hitbox);
        private bool Overlaps(Collider2D area) => area && area.enabled && area.bounds.Intersects(player.bounds)
            && player.Distance(area).isOverlapped;

        private Collider2D Ground()
        {
            int count = player.GetContacts(contacts);
            for (int i = 0; i < count; i++)
            {
                var contact = contacts[i];
                if (contact.normal.y > 0.55f)
                    return contact.collider == player ? contact.otherCollider : contact.collider;
            }
            return null;
        }

        private void OnCollisionEnter2D(Collision2D collision)
        {
            if (!IsSpawned || !IsServer || !character.GameplayEnabled) return;
            var current = state.Value;
            SetShaftDirection(ref current, collision.collider);
            state.Value = current;
        }

        private void SetShaftDirection(ref State current, Collider2D wall)
        {
            if (wall == shaftLeftWall || wall == shaftEntrance) current.FacingLeft = false;
            else if (wall == shaftRightWall) current.FacingLeft = true;
        }

        private void ApplyWorld(State current)
        {
            ApplyBoostAppearance(!current.Blackout);
            for (int i = 0; i < lifts.Length; i++)
            {
                Transform surface = lifts[i].Platform;
                Vector3 position = surface.position;
                float height = current.GetLift(i);
                if (position.y == height) continue;
                position.y = height;
                surface.position = position;
            }
            ApplyGate(pinkGate, current.PinkOpening);
            ApplyGate(cyanGate, current.CyanOpening);
            foreach (var sensor in sensors)
            {
                bool active = sensor.ActiveWithPower != current.Blackout;
                sensor.Cone.enabled = active;
                if (sensor.Outline) sensor.Outline.enabled = active;
            }
            foreach (var beam in fixedBeams) ApplyBeam(beam, Vector2.zero, current.Blackout);
            float corridorSpan = corridorSpacing * corridorBeams.Length;
            for (int i = 0; i < corridorBeams.Length; i++)
            {
                float x = corridorStart + Mathf.Repeat(i * corridorSpacing - current.Elapsed * corridorSpeed, corridorSpan);
                var beam = corridorBeams[i];
                float floor = GetCorridorBeamEnd(beam.Start.x + x, beam.Start.y, beam.End.y);
                ApplyBeam(beam, new Vector2(x, 0), current.Blackout, floor);
            }
            float shaftSpan = shaftTop - shaftFloor;
            for (int i = 0; i < shaftBeams.Length; i++)
            {
                float y = shaftFloor + Mathf.Repeat(i * shaftSpan / shaftBeams.Length + current.Elapsed * shaftSpeed, shaftSpan);
                ApplyBeam(shaftBeams[i], new Vector2(0, y), current.Blackout);
            }
        }

        private void ApplyBoostAppearance(bool powered)
        {
            Color railColor = powered ? new Color(1f, .65f, .17f) : new Color(.32f, .39f, .47f);
            foreach (var rail in boostRails) rail.color = railColor;
            foreach (var arrow in boostArrows) arrow.enabled = powered;
        }

        private static void ApplyGate(Gate gate, float opening)
        {
            Vector2 size = gate.Size;
            Vector2 center = gate.Center;
            if (gate.SlidesLeft)
            {
                size.x -= opening;
                center.x -= opening * 0.5f;
            }
            else
            {
                size.y -= opening;
                center.y += opening * 0.5f;
            }
            gate.Panel.gameObject.SetActive(size.x > 0.005f && size.y > 0.005f);
            gate.Panel.position = center;
            gate.Panel.localScale = new Vector3(Mathf.Max(size.x, 0.005f), Mathf.Max(size.y, 0.005f), 1f);
        }

        // 복도 레이저는 현재 좌표에 닿는 가장 높은 발판에서 멈춥니다.
        private float GetCorridorBeamEnd(float x, float top, float bottom)
        {
            foreach (var floor in corridorLaserFloors)
            {
                if (!floor || !floor.enabled) continue;
                Bounds bounds = floor.bounds;
                if (x >= bounds.min.x && x <= bounds.max.x && bounds.max.y <= top)
                    bottom = Mathf.Max(bottom, bounds.max.y);
            }
            return bottom;
        }

        private static void ApplyBeam(Beam beam, Vector2 offset, bool blackout, float? floor = null)
        {
            Vector2 start = beam.Start + offset;
            Vector2 end = beam.End + offset;
            if (floor.HasValue)
            {
                end.y = floor.Value;
                var size = beam.Hitbox.size;
                float length = (start - end).magnitude;
                if (!Mathf.Approximately(size.x, length))
                    beam.Hitbox.size = new Vector2(length, size.y);
            }
            beam.Hitbox.transform.position = (start + end) * 0.5f;
            bool active = beam.ActiveWithPower != blackout;
            beam.Hitbox.enabled = active;
            beam.Glow.enabled = beam.Core.enabled = active;
            beam.Glow.SetPosition(0, start);
            beam.Glow.SetPosition(1, end);
            beam.Core.SetPosition(0, start);
            beam.Core.SetPosition(1, end);
        }

        // 승강기 아래쪽 화면 경계와 낙사 기준을 같은 높이에 둡니다.
        private void FrameLiftPit()
        {
            Vector3 position = stageCamera.transform.position;
            float halfWidth = stageCamera.orthographicSize * stageCamera.aspect;
            float distance = Mathf.Max(liftPit.xMin - (position.x + halfWidth), position.x - halfWidth - liftPit.xMax);
            float blend = 1f - Mathf.SmoothStep(0f, 1f, distance / 2f);
            float lift = Mathf.Max(0f, liftPit.yMin + stageCamera.orthographicSize - position.y);
            position.y += lift * blend;
            stageCamera.transform.position = position;
        }

        private void LateUpdate()
        {
            if (!IsSpawned) return;
            FrameLiftPit();
            var current = state.Value;
            if (!IsServer) ApplyWorld(current);
            Color tint = shade.color;
            tint.a = Mathf.MoveTowards(tint.a, current.Blackout ? 0.33f : 0f, Time.deltaTime * (0.33f / 0.22f));
            shade.color = tint;
            runTime += Time.deltaTime;
            chick.flipX = current.FacingLeft;
            chick.sprite = current.Grounded
                ? (character.GameplayEnabled ? runFrames[Mathf.FloorToInt(runTime * 11f) % runFrames.Length] : idle)
                : (current.Rising ? jump : fall);
        }
    }
}
