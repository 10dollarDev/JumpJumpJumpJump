using JumpJumpJumpJump.Networking;
using System;
using TMPro;
using Unity.Netcode;
using JumpJumpJumpJump.Audio;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterB
{
    // 색 전환, 수동 발판 충돌, 발사는 이 씬에서만 호스트가 결정합니다.
    [DefaultExecutionOrder(100)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SharedCharacterNetworkController), typeof(Rigidbody2D), typeof(BoxCollider2D))]
    public sealed class LabColorLinkStage : NetworkBehaviour, IStageRules, IStageRoleRules, IStagePermissionAction
    {
        public enum Channel : sbyte { Neutral = -1, Red, Blue, Yellow, Green }

        [Serializable]
        public struct Floor
        {
            public BoxCollider2D Shape;
            public Channel Color;
            public bool StopsAscent;
            public float BeltSpeed;
            public float RampKick;
        }

        [Serializable]
        public struct Wall
        {
            public BoxCollider2D Shape;
            public Channel Color;
            [Tooltip("0은 양쪽, 1은 오른쪽으로 이동할 때, -1은 왼쪽으로 이동할 때 충돌")]
            public int HitDirection;
        }

        [Serializable]
        public struct Launcher
        {
            public BoxCollider2D Entry;
            public BoxCollider2D RequiredFloor;
            public Channel Color;
            public Vector2 Velocity;
            public bool HorizontalJet;
            [Min(0f)] public float GravityScale;
            public bool UsesRedInTwoPlayer;
            public bool CatchOnDescent;
        }

        [Serializable]
        public struct Visual
        {
            public Channel Color;
            public bool PreserveSpriteColor;
            public bool UsesRedInTwoPlayer;
            [Range(0f, 1f)] public float InactiveOpacity;
            public SpriteRenderer[] Renderers;
            public SpriteRenderer[] Indicators;
        }

        private struct View : INetworkSerializable, IEquatable<View>
        {
            public Channel Color;
            public float LiftY;
            public byte PlayerCount;
            public bool FacingLeft, Grounded, Rising;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Color);
                serializer.SerializeValue(ref LiftY);
                serializer.SerializeValue(ref PlayerCount);
                serializer.SerializeValue(ref FacingLeft);
                serializer.SerializeValue(ref Grounded);
                serializer.SerializeValue(ref Rising);
            }

            public bool Equals(View other) => Color == other.Color && LiftY == other.LiftY
                && PlayerCount == other.PlayerCount && FacingLeft == other.FacingLeft
                && Grounded == other.Grounded && Rising == other.Rising;
        }

        public const float HorizontalUnit = 6.72f / 65f;
        public const float Unit = HorizontalUnit;
        private const float Tick = 1f / 120f;
        private const float RunSpeed = 65f, Gravity = 560f;
        private static readonly string[] ColorNames = { "Red", "Blue", "Yellow", "Green" };
        private static readonly Color32[] ChannelColors =
        {
            new(234, 49, 73, 255), new(31, 102, 238, 255),
            new(255, 185, 20, 255), new(20, 177, 85, 255)
        };

        [SerializeField] private Floor[] floors;
        [SerializeField] private Wall[] walls;
        [SerializeField] private Launcher[] launchers;
        [SerializeField] private BoxCollider2D[] hazards;
        [SerializeField] private Visual[] visuals;
        [SerializeField] private BoxCollider2D liftSurface, exit;
        [SerializeField] private Transform liftDeck;
        [SerializeField] private SpriteRenderer liftRenderer;
        [SerializeField] private float liftUpperY, liftSpeed;
        [SerializeField] private Transform fallLimit;
        [SerializeField] private SpriteRenderer chick;
        [SerializeField] private Sprite idle, jump, fall;
        [SerializeField] private Sprite[] runFrames;
        [SerializeField] private TMP_Text channelLabel;

        private readonly NetworkVariable<View> published = new(new View { Color = Channel.Neutral, PlayerCount = 4 });
        private SharedCharacterNetworkController character;
        private JumpPermissionManager permissions;
        private Rigidbody2D body;
        private Rect[] floorBounds, wallBounds, entries, dangerBounds;
        private int[] launchFloors;
        private bool[] fired;
        private int liftIndex, support;
        private Rect finish;
        private Vector2 spawn, position, velocity;
        private Vector3 liftOrigin;
        private Channel activeColor;
        private int playerCount = 4;
        private bool gliding;
        private ChickAnimation chickAnimation;
        private float liftY, accumulated, halfWidth, halfHeight, flightGravityScale = 1f;
        private string failure;
        private string failureSound;

        internal bool CameraFacingRight => !published.Value.FacingLeft;
        internal bool CameraGrounded => published.Value.Grounded;

        bool IStageRoleRules.NeedsSelection => false;
        void IStageRoleRules.ResetSelection() { }
        bool IStageRoleRules.TrySelect(int slot) => false;
        bool IStagePermissionAction.CanUsePermission => false;
        bool IStagePermissionAction.AllowMultipleUsesPerFrame => false;
        bool IStagePermissionAction.TryUsePermission(int slot) => false;

        private void Awake()
        {
            character = GetComponent<SharedCharacterNetworkController>();
            permissions = GetComponent<JumpPermissionManager>();
            body = GetComponent<Rigidbody2D>();
            InitializeGeometry();
            ResetAttempt();
        }

        // 판정과 배치가 같은 오브젝트를 참조하도록 씬에 배치된 콜라이더에서 범위를 읽습니다.
        private void InitializeGeometry()
        {
            floorBounds = Array.ConvertAll(floors, floor => DesignBounds(floor.Shape));
            wallBounds = Array.ConvertAll(walls, wall => DesignBounds(wall.Shape));
            entries = Array.ConvertAll(launchers, launcher => DesignBounds(launcher.Entry));
            dangerBounds = Array.ConvertAll(hazards, DesignBounds);
            launchFloors = Array.ConvertAll(launchers, launcher =>
                Array.FindIndex(floors, floor => floor.Shape == launcher.RequiredFloor));
            fired = new bool[launchers.Length];
            liftIndex = Array.FindIndex(floors, floor => floor.Shape == liftSurface);
            liftOrigin = liftDeck.position;
            finish = DesignBounds(exit);
            spawn = ToDesign(transform.position);
            Vector2 size = GetComponent<BoxCollider2D>().size;
            halfWidth = size.x * .5f / HorizontalUnit;
            halfHeight = size.y * .5f / Unit;
        }

        private static Rect DesignBounds(BoxCollider2D shape)
        {
            Bounds bounds = shape.bounds;
            return Rect.MinMaxRect(bounds.min.x / HorizontalUnit, -bounds.max.y / Unit,
                bounds.max.x / HorizontalUnit, -bounds.min.y / Unit);
        }

        private static Vector2 ToDesign(Vector2 world) => new(world.x / HorizontalUnit, -world.y / Unit);
        private static Vector2 ToWorld(Vector2 design) => new(design.x * HorizontalUnit, -design.y * Unit);

        public override void OnNetworkSpawn()
        {
            published.OnValueChanged += OnViewChanged;
            if (IsServer) Publish();
            ApplyView(published.Value, true);
        }

        public override void OnNetworkDespawn()
        {
            published.OnValueChanged -= OnViewChanged;
            base.OnNetworkDespawn();
        }

        void IStageRules.ResetForAttempt()
        {
            ResetAttempt();
            if (IsSpawned && IsServer) Publish();
        }

        private void ResetAttempt()
        {
            position = spawn;
            velocity = Vector2.right * RunSpeed;
            support = Array.FindIndex(floorBounds, floor =>
                OverlapsX(spawn.x, floor) && Mathf.Abs(spawn.y + halfHeight - floor.yMin) < .5f);
            activeColor = Channel.Neutral;
            failure = null;
            failureSound = null;
            liftY = floorBounds[liftIndex].yMin;
            gliding = false;
            flightGravityScale = 1f;
            accumulated = 0f;
            Array.Clear(fired, 0, fired.Length);
        }

        bool IStageRoleRules.TryHandleSpacePress(int slot)
        {
            Channel previous = activeColor;
            if (!SelectForSlot(slot, permissions.PlayerCount)) return false;
            Publish();
            if (activeColor != previous)
                permissions.PlayApprovedActionSound(slot, "ColorActivate", actualJump: false);
            return true;
        }

        // 플레이어의 Space는 항상 자기 색을 켭니다. 없는 색의 장치만 인원수에 맞춰 다시 배정합니다.
        private bool SelectForSlot(int slot, int count)
        {
            if (slot < 0 || slot >= count || count < 2 || count > 4) return false;
            playerCount = count;
            activeColor = (Channel)slot;
            return true;
        }

        private static Channel ResolveColor(Channel color, int count, bool redInTwoPlayer = false)
        {
            if (color == Channel.Neutral) return Channel.Neutral;
            return count == 2 && redInTwoPlayer
                ? Channel.Red
                : (Channel)JumpPermissionManager.ResolveRecoveryColor((JumpPlayerColor)color, count);
        }

        string IStageRules.GetStatus(SharedGamePhase phase, int localSlot)
            => phase == SharedGamePhase.Retrying ? failure : phase == SharedGamePhase.Playing ? string.Empty : null;

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer) return;
            // 공용 이동 컴포넌트가 설정한 속도는 이 씬의 고정 틱 판정 뒤에 덮어씁니다.
            body.linearVelocity = Vector2.zero;
            int count = permissions.PlayerCount;
            if (count >= 2 && count != playerCount)
            {
                playerCount = count;
                Publish();
            }
            if (!character.IsStageGameplayRunning) return;
            accumulated += Time.fixedDeltaTime;
            while (accumulated >= Tick)
            {
                accumulated -= Tick;
                if (Advance(Tick)) continue;
                body.position = ToWorld(position);
                if (failure != null) character.TryFailStage(failureSound);
                else character.TryClearStage();
                Publish();
                return;
            }
            body.position = ToWorld(position);
            Publish();
        }

        private bool Advance(float dt)
        {
            if (support >= 0 && !IsFloorSolid(support, activeColor, playerCount)) support = -1;
            float previousLiftY = liftY;
            MoveLift(dt);
            CheckLaunchers();
            int direction = velocity.x < 0f ? -1 : 1;
            float nextX = position.x + velocity.x * dt;
            if (support < 0 && !gliding) velocity.y += Gravity * flightGravityScale * dt;
            float nextY = position.y + velocity.y * dt;
            BounceWalls(direction, ref nextX);
            StopAtShield(nextX, ref nextY);
            FindSupport(nextX, direction, previousLiftY, ref nextY);
            position = new Vector2(nextX, nextY);

            if (-position.y * Unit < fallLimit.position.y)
            {
                failure = "Fell out of the chamber.";
                failureSound = SoundIds.Fall;
            }
            else
            {
                foreach (Rect area in dangerBounds)
                {
                    if (!area.Contains(position)) continue;
                    failure = "Spike contact.";
                    failureSound = SoundIds.Hit;
                    break;
                }
            }
            return failure == null && !(support >= 0 && finish.Contains(position));
        }

        private void MoveLift(float dt)
        {
            float target = IsActive(floors[liftIndex].Color) ? -liftUpperY / Unit : floorBounds[liftIndex].yMin;
            float next = Mathf.MoveTowards(liftY, target, liftSpeed / Unit * dt);
            if (support == liftIndex) position.y += next - liftY;
            liftY = next;
        }

        private void CheckLaunchers()
        {
            if (support >= 0)
            {
                float beltSpeed = floors[support].BeltSpeed;
                velocity.x = Mathf.Sign(velocity.x) * (beltSpeed > 0f ? beltSpeed / HorizontalUnit : RunSpeed);
            }
            for (int i = 0; i < launchers.Length; i++)
            {
                Launcher launcher = launchers[i];
                int floor = launchFloors[i];
                Rect entry = entries[i];
                bool inside = floor >= 0
                    ? floor == support && position.x >= entry.xMin && position.x <= entry.xMax
                    : launcher.CatchOnDescent
                        ? velocity.y > 0f && OverlapsX(position.x, entry)
                            && position.y + halfHeight >= entry.yMin && position.y - halfHeight <= entry.yMax
                        : entry.Contains(position);
                if (!inside)
                {
                    fired[i] = false;
                    continue;
                }
                if (fired[i] || !IsActive(launcher.Color, activeColor, playerCount, launcher.UsesRedInTwoPlayer)) continue;
                fired[i] = true;
                support = -1;
                Vector2 launchVelocity = ToDesign(launcher.Velocity);
                if (!launcher.HorizontalJet) launchVelocity.x = Mathf.Abs(launchVelocity.x) * Mathf.Sign(velocity.x);
                velocity = launchVelocity;
                gliding = launcher.HorizontalJet;
                flightGravityScale = launcher.GravityScale > 0f ? launcher.GravityScale : 1f;
                permissions.PlayApprovedEffect(launcher.HorizontalJet || floor < 0 ? SoundIds.Jet : SoundIds.Spring);
                break;
            }
        }

        private void BounceWalls(int direction, ref float nextX)
        {
            for (int i = 0; i < walls.Length; i++)
            {
                Wall wall = walls[i];
                Rect area = wallBounds[i];
                if (!IsActive(wall.Color) || (wall.HitDirection != 0 && direction != wall.HitDirection)
                    || position.y + halfHeight <= area.yMin || position.y - halfHeight >= area.yMax) continue;
                float face = direction > 0 ? area.xMin - halfWidth : area.xMax + halfWidth;
                if ((position.x - face) * direction > 0f || (nextX - face) * direction < 0f) continue;
                nextX = face - direction * .01f;
                velocity.x = -direction * RunSpeed;
                gliding = false;
                flightGravityScale = 1f;
                return;
            }
        }

        private void StopAtShield(float nextX, ref float nextY)
        {
            if (velocity.y >= 0f) return;
            for (int i = 0; i < floors.Length; i++)
            {
                Rect area = floorBounds[i];
                if (!floors[i].StopsAscent || !IsFloorSolid(i, activeColor, playerCount) || !OverlapsX(nextX, area)
                    || position.y + halfHeight <= area.yMin || nextY - halfHeight > area.yMax) continue;
                nextY = area.yMax + halfHeight;
                velocity.y = 0f;
                return;
            }
        }

        private void FindSupport(float nextX, int direction, float previousLiftY, ref float nextY)
        {
            int old = support;
            int landing = old >= 0 && OverlapsX(nextX, floorBounds[old]) ? old : -1;
            if (landing < 0 && velocity.y >= 0f)
            {
                for (int i = 0; i < floors.Length; i++)
                {
                    float surface = FloorY(i);
                    float previousSurface = i == liftIndex ? previousLiftY : surface;
                    if (!IsFloorSolid(i, activeColor, playerCount) || !OverlapsX(nextX, floorBounds[i])
                        || position.y + halfHeight > previousSurface + 1.1f || nextY + halfHeight < surface - .6f
                        || (landing >= 0 && surface >= FloorY(landing))) continue;
                    landing = i;
                }
            }
            support = landing;
            if (landing >= 0)
            {
                if (landing != old && floors[landing].BeltSpeed > 0f) permissions.PlayApprovedEffect(SoundIds.Jet);
                flightGravityScale = 1f;
                if (old < 0) velocity.x = Mathf.Sign(velocity.x) * RunSpeed;
                velocity.y = 0f;
                nextY = FloorY(landing) - halfHeight;
            }
            else if (old >= 0 && direction > 0 && floors[old].RampKick > 0f)
            {
                velocity.y = -floors[old].RampKick / Unit;
                permissions.PlayApprovedEffect(SoundIds.Spring);
            }
        }

        private float FloorY(int index) => index == liftIndex ? liftY : floorBounds[index].yMin;
        private bool OverlapsX(float x, Rect area)
        {
            float footWidth = halfWidth - .04f / HorizontalUnit;
            return x + footWidth > area.xMin && x - footWidth < area.xMax;
        }

        private bool IsActive(Channel color) => IsActive(color, activeColor, playerCount);

        private static bool IsActive(Channel color, Channel selected, int count, bool redInTwoPlayer = false)
            => color == Channel.Neutral || ResolveColor(color, count, redInTwoPlayer) == selected;

        // 승강기 색은 모터를 제어합니다. 내려온 승강기에는 전환 전에도 올라탈 수 있습니다.
        private bool IsFloorSolid(int index, Channel selected, int count)
            => index == liftIndex || IsActive(floors[index].Color, selected, count);

        private void Publish()
        {
            var current = new View
            {
                Color = activeColor, LiftY = liftY, PlayerCount = (byte)playerCount,
                FacingLeft = velocity.x < 0f, Grounded = support >= 0, Rising = velocity.y < 0f
            };
            if (!current.Equals(published.Value)) published.Value = current;
        }

        private void OnViewChanged(View previous, View current)
            => ApplyView(current, previous.Color != current.Color || previous.PlayerCount != current.PlayerCount);

        private void ApplyView(View view, bool repaint)
        {
            liftDeck.position = new Vector3(liftOrigin.x, liftOrigin.y - (view.LiftY - floorBounds[liftIndex].yMin) * Unit, liftOrigin.z);
            if (!repaint) return;
            foreach (Visual visual in visuals)
            {
                Channel effective = ResolveColor(visual.Color, view.PlayerCount, visual.UsesRedInTwoPlayer);
                Color color = ChannelColors[(int)effective];
                Color spriteColor = visual.PreserveSpriteColor ? Color.white : color;
                float inactiveOpacity = visual.InactiveOpacity > 0f ? visual.InactiveOpacity
                    : visual.PreserveSpriteColor ? .72f : .51f;
                spriteColor.a = effective == view.Color ? 1f : inactiveOpacity;
                foreach (SpriteRenderer sprite in visual.Renderers)
                    sprite.color = sprite == liftRenderer && effective != view.Color
                        ? Color.Lerp(color, new Color(.29f, .40f, .46f), .6f)
                        : spriteColor;
                if (visual.Indicators == null) continue;
                color.a = effective == view.Color ? 1f : .91f;
                foreach (SpriteRenderer indicator in visual.Indicators)
                    indicator.color = color;
            }
            for (int i = 0; i < floors.Length; i++)
                floors[i].Shape.enabled = IsFloorSolid(i, view.Color, view.PlayerCount);
            foreach (Wall wall in walls)
                wall.Shape.enabled = IsActive(wall.Color, view.Color, view.PlayerCount);
        }

        private void LateUpdate()
        {
            if (!IsSpawned) return;
            View current = published.Value;
            chick.flipX = current.FacingLeft;
            ChickPose pose = current.Grounded
                ? ChickAnimation.Motion(character.IsStageGameplayRunning, true, false)
                : current.Rising ? ChickPose.Rise : ChickPose.Fall;
            chickAnimation.Play(chick, pose, idle, runFrames, jump, fall,
                keepStride: character.IsStageGameplayRunning, fps: 11f);

            if (!channelLabel) return;
            int slot = character.LocalPlayerSlot;
            if (slot < 0 || permissions.PlayerCount < 2)
            {
                channelLabel.text = string.Empty;
                return;
            }
            string selected = current.Color == Channel.Neutral ? "None" : ColorNames[(int)current.Color];
            int extra = character.ExtraPlayerSlot;
            string secondary = extra >= 0 ? $"    ·    F  {ColorNames[extra]}" : string.Empty;
            channelLabel.text = $"Active  {selected}    ·    Space  {ColorNames[slot]}{secondary}";
        }
    }
}
