using System;
using Unity.Netcode;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterB
{
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(LabCharacterNetworkController), typeof(BoxCollider2D))]
    public sealed class LabRotationChamberStage : NetworkBehaviour, IStageRules, IStageRoleRules, IStagePermissionDistribution
    {
        [Serializable]
        private struct ArenaButton
        {
            public SpriteRenderer Plate;
            public Color Color;
            public Transform[] Sites;
        }

        [Serializable]
        private struct Beam
        {
            public LineRenderer Halo;
            public LineRenderer Body;
            public LineRenderer Core;
        }

        private struct Laser : INetworkSerializable, IEquatable<Laser>
        {
            public float NextWarning, FireAt;
            public byte LanePlusOne;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref NextWarning);
                serializer.SerializeValue(ref FireAt);
                serializer.SerializeValue(ref LanePlusOne);
            }

            public bool Equals(Laser other) => NextWarning == other.NextWarning
                && FireAt == other.FireAt && LanePlusOne == other.LanePlusOne;
        }

        private struct View : INetworkSerializable, IEquatable<View>
        {
            public float Elapsed, ButtonsReadyAt;
            public byte Hits, Buttons, Sites, Failure;
            public bool FacingRight, Grounded, Rising;
            public Laser FloorLaser, ColumnLaser;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Elapsed);
                serializer.SerializeValue(ref ButtonsReadyAt);
                serializer.SerializeValue(ref Hits);
                serializer.SerializeValue(ref Buttons);
                serializer.SerializeValue(ref Sites);
                serializer.SerializeValue(ref Failure);
                serializer.SerializeValue(ref FacingRight);
                serializer.SerializeValue(ref Grounded);
                serializer.SerializeValue(ref Rising);
                serializer.SerializeValue(ref FloorLaser);
                serializer.SerializeValue(ref ColumnLaser);
            }

            public bool Equals(View other) => Elapsed == other.Elapsed && ButtonsReadyAt == other.ButtonsReadyAt
                && Hits == other.Hits && Buttons == other.Buttons && Sites == other.Sites && Failure == other.Failure
                && FacingRight == other.FacingRight && Grounded == other.Grounded && Rising == other.Rising
                && FloorLaser.Equals(other.FloorLaser) && ColumnLaser.Equals(other.ColumnLaser);
        }

        private const byte AllButtons = 15;
        public const int BossHealth = 3;
        private const float WireStartAngle = .055f, WireSpeed = .31f, WireHitRadius = .48f;
        private const float ButtonHalfWidth = .68f, ButtonRelocationClearance = 2.56f, ButtonDelay = .45f;
        private const float WarningSeconds = .95f, ActiveSeconds = 98f / 120f;
        private const float FloorStart = 1.2f, FloorCooldown = 3.4f, ColumnStart = .75f, ColumnCooldown = 2.8f;
        private const float PlateWidth = 1.2f, PlateHeight = .6f;
        private static readonly Color WireBlue = new(.16f, .39f, .93f);
        private static readonly Color WireWhite = new(.91f, .98f, 1f);
        private static readonly Color LaserAmber = new(.78f, .37f, .04f), LaserRed = new(.86f, .18f, .1f);
        private static readonly Color LaserWhite = new(1f, .94f, .73f);

        [SerializeField] private Rect arena;
        [SerializeField] private Rect laserView;
        [SerializeField] private Transform hub;
        [SerializeField] private ArenaButton[] buttons;
        [SerializeField] private Collider2D[] recoveries;
        [SerializeField] private Beam[] wires;
        [SerializeField] private Beam floorBeam, columnBeam;
        [SerializeField] private float[] floorLanes, columnLanes;
        [SerializeField] private SpriteRenderer chick;
        [SerializeField] private Sprite idle, jumpArt, fall;
        [SerializeField] private Sprite[] runFrames;
        [SerializeField, Min(0f)] private float moveSpeed = 6.72f;

        private readonly NetworkVariable<View> view = new(new View { FacingRight = true, Grounded = true });
        private readonly NetworkVariable<int> operatorSlot = new(-1);
        private LabCharacterNetworkController character;
        private LabJumpPermissionManager permissions;
        private Rigidbody2D body;
        private BoxCollider2D bodyCollider;
        private PlayerJump jump;
        private System.Random switchRandom, laserRandom;
        private byte previousButton = byte.MaxValue;
        private int direction = 1;
        private float runTime;

        internal int OperatorSlot => operatorSlot.Value;
        internal int Hits => view.Value.Hits;
        internal byte ActivatedButtons => view.Value.Buttons;
        internal Rect CameraArea => laserView;
        public event Action DistributionChanged;

        private void Awake()
        {
            character = GetComponent<LabCharacterNetworkController>();
            permissions = GetComponent<LabJumpPermissionManager>();
            body = GetComponent<Rigidbody2D>();
            bodyCollider = GetComponent<BoxCollider2D>();
            jump = GetComponent<PlayerJump>();
        }

        public override void OnNetworkSpawn() => operatorSlot.OnValueChanged += OnOperatorChanged;

        public override void OnNetworkDespawn()
        {
            operatorSlot.OnValueChanged -= OnOperatorChanged;
            base.OnNetworkDespawn();
        }

        private void OnOperatorChanged(int previous, int current) => DistributionChanged?.Invoke();

        void IStageRules.ResetForAttempt()
        {
            direction = 1;
            previousButton = byte.MaxValue;
            int seed = UnityEngine.Random.Range(0, int.MaxValue);
            switchRandom = new System.Random(seed ^ 0x3b9ed717);
            laserRandom = new System.Random(seed);
            var state = new View
            {
                FacingRight = true,
                Grounded = true,
                FloorLaser = new Laser { NextWarning = float.PositiveInfinity },
                ColumnLaser = new Laser { NextWarning = float.PositiveInfinity }
            };
            RelocateButtons(ref state, false);
            view.Value = state;
        }

        bool IStageRoleRules.NeedsSelection => OperatorSlot < 0;

        void IStageRoleRules.ResetSelection() => operatorSlot.Value = -1;

        bool IStageRoleRules.TrySelect(int slot)
        {
            if (OperatorSlot >= 0) return false;
            operatorSlot.Value = slot;
            return true;
        }

        bool IStageRoleRules.TryHandleSpacePress(int slot)
        {
            if (slot != OperatorSlot) return false;
            if (character.GameplayEnabled)
            {
                direction = -direction;
                ApplyHorizontalVelocity();
            }
            return true;
        }

        int IStagePermissionDistribution.GetCapacity(int playerCount, int slot)
        {
            int selected = OperatorSlot;
            if (playerCount < 2 || playerCount > 4 || slot < 0 || slot >= playerCount || slot == selected) return 0;
            if (selected < 0 || selected >= playerCount) return JumpPermissionManager.GetStartingCapacity(playerCount, slot);
            if (playerCount == 2) return JumpPermissionManager.TeamJumpCapacity;
            return JumpPermissionManager.GetStartingCapacity(playerCount - 1, slot > selected ? slot - 1 : slot);
        }

        JumpPlayerColor IStagePermissionDistribution.GetRecoveryRecipient(JumpPlayerColor recipient)
            => (int)recipient == OperatorSlot
                ? (OperatorSlot == 0 ? JumpPlayerColor.Blue : JumpPlayerColor.Red)
                : recipient;

        string IStageRules.GetStatus(LabGamePhase phase, int localSlot) => phase switch
        {
            LabGamePhase.WaitingForStageSetup => "Press Space if you will reverse the direction.",
            LabGamePhase.Playing when localSlot >= 0 && localSlot == OperatorSlot => "Press Space to reverse direction.",
            LabGamePhase.Playing => "Press Space to jump.",
            LabGamePhase.Retrying when view.Value.Failure == 1 => "Electric wire contact. Retrying...",
            LabGamePhase.Retrying when view.Value.Failure == 2 => "Laser contact. Retrying...",
            LabGamePhase.Cleared => "Boss defeated!",
            _ => null
        };

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || !character.GameplayEnabled) return;

            // 공용 이동이 실행된 뒤 이 씬의 진행 방향을 적용하고 세로 점프 속도는 유지합니다.
            ApplyHorizontalVelocity();
            var state = view.Value;
            state.Elapsed += Time.fixedDeltaTime;
            state.FacingRight = direction > 0;
            state.Grounded = jump.IsGrounded();
            state.Rising = body.linearVelocity.y > 0f;
            StepLaser(ref state.FloorLaser, state.Elapsed, FloorCooldown, floorLanes);
            StepLaser(ref state.ColumnLaser, state.Elapsed, ColumnCooldown, columnLanes);

            Bounds player = bodyCollider.bounds;
            state.Failure = (byte)(TouchesWire(player.center, state.Elapsed) ? 1 : TouchesLaser(player, state) ? 2 : 0);
            if (state.Failure == 0)
            {
                CheckButtons(ref state, player);
                UpdateRecoveryContacts();
            }

            view.Value = state;
            if (state.Failure != 0) character.TryFailStage();
            else if (state.Hits == BossHealth) character.TryClearStage();
        }

        private void ApplyHorizontalVelocity()
        {
            Vector2 velocity = body.linearVelocity;
            velocity.x = moveSpeed * direction;
            body.linearVelocity = velocity;
        }

        private void OnCollisionEnter2D(Collision2D collision) => CheckWall(collision);
        private void OnCollisionStay2D(Collision2D collision) => CheckWall(collision);

        private void CheckWall(Collision2D collision)
        {
            if (!IsSpawned || !IsServer || !character.GameplayEnabled) return;
            for (int i = 0; i < collision.contactCount; i++)
            {
                Vector2 normal = collision.GetContact(i).normal;
                if (Mathf.Abs(normal.x) <= Mathf.Abs(normal.y) || normal.x * direction >= 0f) continue;
                direction = -direction;
                ApplyHorizontalVelocity();
                break;
            }
        }

        private void CheckButtons(ref View state, Bounds player)
        {
            byte contact = byte.MaxValue;
            if (state.Grounded)
            {
                for (byte color = 0; color < buttons.Length; color++)
                {
                    Vector3 site = buttons[color].Sites[GetSite(state.Sites, color)].position;
                    if (Mathf.Abs(player.min.y - site.y) > .10f || Mathf.Abs(player.center.x - site.x) > ButtonHalfWidth) continue;
                    contact = color;
                    break;
                }
            }

            if (contact != byte.MaxValue && contact != previousButton && state.Elapsed >= state.ButtonsReadyAt)
            {
                state.Buttons |= (byte)(1 << contact);
                if (state.Buttons == AllButtons) HitBoss(ref state);
            }
            previousButton = contact;
        }

        private void HitBoss(ref View state)
        {
            state.Hits++;
            state.Buttons = 0;
            permissions.TryRecover(true, default);
            if (state.Hits == BossHealth)
            {
                state.FloorLaser = default;
                state.ColumnLaser = default;
                return;
            }

            RelocateButtons(ref state, true);
            // 새로 열린 공격만 시작해 이전 공격의 쿨타임이 계속 흐르도록 합니다.
            if (state.Hits == 1) state.FloorLaser.NextWarning = state.Elapsed + FloorStart;
            if (state.Hits == 2) state.ColumnLaser.NextWarning = state.Elapsed + ColumnStart;
        }

        private void RelocateButtons(ref View state, bool hasPreviousSites)
        {
            Vector2 foot = (Vector2)body.position + Vector2.down * bodyCollider.bounds.extents.y;
            for (int color = 0; color < buttons.Length; color++)
            {
                int shift = color * 2;
                int previous = hasPreviousSites ? GetSite(state.Sites, color) : -1;
                Transform[] sites = buttons[color].Sites;
                int selected = -1, choices = 0;
                int farthest = -1;
                float bestDistance = -1f;
                for (int i = 0; i < sites.Length; i++)
                {
                    if (i == previous) continue;
                    float distance = ((Vector2)sites[i].position - foot).sqrMagnitude;
                    if (distance > bestDistance)
                    {
                        farthest = i;
                        bestDistance = distance;
                    }
                    if (distance >= ButtonRelocationClearance * ButtonRelocationClearance && switchRandom.Next(++choices) == 0)
                        selected = i;
                }
                if (selected < 0) selected = farthest;
                state.Sites = (byte)((state.Sites & ~(3 << shift)) | (selected << shift));
            }
            state.ButtonsReadyAt = state.Elapsed + (hasPreviousSites ? ButtonDelay : 0f);
        }

        private static int GetSite(byte sites, int color) => (sites >> (2 * color)) & 3;

        private void UpdateRecoveryContacts()
        {
            bool full = true;
            for (int slot = 0; slot < permissions.PlayerCount; slot++)
                if (permissions.GetRemainingCount(slot) < permissions.GetCapacity(slot))
                {
                    full = false;
                    break;
                }

            // 네 번을 모두 보유한 상태에서는 이미 배치된 회복 아이템이 소모되지 않게 합니다.
            foreach (Collider2D pickup in recoveries)
                if (pickup.isActiveAndEnabled && Physics2D.GetIgnoreCollision(pickup, bodyCollider) != full)
                    Physics2D.IgnoreCollision(pickup, bodyCollider, full);
        }

        private void StepLaser(ref Laser laser, float now, float cooldown, float[] lanes)
        {
            if (laser.LanePlusOne != 0 && now >= laser.FireAt + ActiveSeconds) laser.LanePlusOne = 0;
            if (now < laser.NextWarning) return;
            laser.LanePlusOne = (byte)(laserRandom.Next(lanes.Length) + 1);
            laser.FireAt = now + WarningSeconds;
            laser.NextWarning = now + cooldown;
        }

        private bool TouchesLaser(Bounds player, View state)
        {
            return (state.FloorLaser.LanePlusOne != 0 && state.Elapsed >= state.FloorLaser.FireAt
                && Mathf.Abs(player.center.y - floorLanes[state.FloorLaser.LanePlusOne - 1]) < player.extents.y + .12f)
                || (state.ColumnLaser.LanePlusOne != 0 && state.Elapsed >= state.ColumnLaser.FireAt
                && Mathf.Abs(player.center.x - columnLanes[state.ColumnLaser.LanePlusOne - 1]) < player.extents.x + .12f);
        }

        private bool TouchesWire(Vector2 center, float time)
        {
            for (int i = 0; i < 2; i++)
            {
                WireEndpoints(time, i, out Vector2 start, out Vector2 end);
                Vector2 delta = end - start;
                Vector2 nearest = start + delta * Mathf.Clamp01(Vector2.Dot(center - start, delta) / delta.sqrMagnitude);
                if ((nearest - center).sqrMagnitude < WireHitRadius * WireHitRadius) return true;
            }
            return false;
        }

        private void WireEndpoints(float time, int index, out Vector2 start, out Vector2 end)
        {
            float angle = WireStartAngle - time * WireSpeed + index * Mathf.PI / 2f;
            Vector2 origin = hub.position;
            Vector2 axis = new(Mathf.Cos(angle), Mathf.Sin(angle));
            start = origin - axis * DistanceToWall(origin, -axis);
            end = origin + axis * DistanceToWall(origin, axis);
        }

        private float DistanceToWall(Vector2 origin, Vector2 axis)
        {
            float dx = (axis.x >= 0f ? arena.xMax - origin.x : origin.x - arena.xMin) / Mathf.Abs(axis.x);
            float dy = (axis.y >= 0f ? arena.yMax - origin.y : origin.y - arena.yMin) / Mathf.Abs(axis.y);
            return Mathf.Min(dx, dy);
        }

        private void LateUpdate()
        {
            if (!IsSpawned) return;
            var state = view.Value;
            for (int i = 0; i < wires.Length; i++)
            {
                WireEndpoints(state.Elapsed, i, out Vector2 start, out Vector2 end);
                DrawBeam(wires[i], start, end, WireBlue, WireWhite, .64f, .20f, .072f, state.Elapsed, true);
            }
            DrawLaser(floorBeam, state.FloorLaser, false, floorLanes, state.Elapsed);
            DrawLaser(columnBeam, state.ColumnLaser, true, columnLanes, state.Elapsed);
            ApplyButtonArt(state);
            ApplyChickPose(state);
        }

        private void ApplyButtonArt(View state)
        {
            for (int color = 0; color < buttons.Length; color++)
            {
                ArenaButton button = buttons[color];
                bool held = (state.Buttons & (1 << color)) != 0;
                float height = held ? PlateHeight / 3f : PlateHeight;
                Transform art = button.Plate.transform;
                art.position = button.Sites[GetSite(state.Sites, color)].position + Vector3.up * height * .5f;
                art.localScale = new Vector3(PlateWidth, height, 1f);
                Color ink = held ? button.Color * .55f : button.Color;
                ink.a = state.Elapsed >= state.ButtonsReadyAt ? 1f : .48f;
                button.Plate.color = ink;
            }
        }

        private void ApplyChickPose(View state)
        {
            chick.flipX = !state.FacingRight;
            if (character.GameplayEnabled && state.Grounded && runFrames.Length > 0)
            {
                runTime += Time.deltaTime;
                chick.sprite = runFrames[(int)(runTime * 10f) % runFrames.Length];
                return;
            }

            runTime = 0f;
            chick.sprite = !character.GameplayEnabled || state.Grounded ? idle : state.Rising ? jumpArt : fall;
        }

        private void DrawLaser(Beam beam, Laser laser, bool vertical, float[] lanes, float time)
        {
            bool visible = laser.LanePlusOne != 0;
            beam.Halo.enabled = beam.Body.enabled = beam.Core.enabled = visible;
            if (!visible) return;
            float lane = lanes[laser.LanePlusOne - 1];
            Vector2 start = vertical ? new Vector2(lane, laserView.yMin) : new Vector2(laserView.xMin, lane);
            Vector2 end = vertical ? new Vector2(lane, laserView.yMax) : new Vector2(laserView.xMax, lane);
            bool live = time >= laser.FireAt;
            DrawBeam(beam, start, end, live ? LaserRed : LaserAmber, live ? LaserWhite : LaserAmber,
                .88f, live ? .32f : .08f, live ? .12f : .045f, time, false);
        }

        private static void DrawBeam(Beam beam, Vector2 start, Vector2 end, Color color, Color core,
            float haloWidth, float bodyWidth, float coreWidth, float time, bool electric)
        {
            Color halo = color;
            halo.a = electric ? .26f : .30f + Mathf.Sin(time * 16f) * .12f;
            SetLine(beam.Halo, start, end, haloWidth, halo);
            SetLine(beam.Body, start, end, bodyWidth, color);
            SetLine(beam.Core, start, end, coreWidth, core);
            if (!electric) return;

            Vector2 delta = end - start;
            Vector2 perpendicular = Vector2.Perpendicular(delta.normalized);
            int count = Mathf.CeilToInt(delta.magnitude / .28f) + 1;
            beam.Core.positionCount = count;
            for (int i = 1; i < count - 1; i++)
            {
                float ratio = (float)i / (count - 1);
                float spark = Mathf.Sin(i * 2.4f + time * 42f) * .06f + Mathf.Sin(i * 1.15f - time * 22f) * .032f;
                beam.Core.SetPosition(i, start + delta * ratio + perpendicular * spark);
            }
            beam.Core.SetPosition(count - 1, end);
        }

        private static void SetLine(LineRenderer line, Vector2 start, Vector2 end, float width, Color color)
        {
            line.positionCount = 2;
            line.SetPosition(0, start);
            line.SetPosition(1, end);
            line.widthMultiplier = width;
            line.startColor = line.endColor = color;
        }

        internal string GetLaserStatus(bool vertical)
        {
            var state = view.Value;
            Laser laser = vertical ? state.ColumnLaser : state.FloorLaser;
            if (state.Hits < (vertical ? 2 : 1) || state.Hits == BossHealth) return string.Empty;
            string kind = vertical ? "COLUMN" : "FLOOR";
            if (laser.LanePlusOne == 0) return $"{kind} READY IN {Mathf.Max(0f, laser.NextWarning - state.Elapsed):0.0}s";
            if (state.Elapsed >= laser.FireAt) return $"{kind} {laser.LanePlusOne} ACTIVE";
            return $"{kind} {laser.LanePlusOne} IN {laser.FireAt - state.Elapsed:0.0}s";
        }
    }
}
