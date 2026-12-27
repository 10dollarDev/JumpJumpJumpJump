using System;
using JumpJumpJumpJump.Networking;
using JumpJumpJumpJump.Audio;
using TMPro;
using Unity.Netcode;
using UnityEngine;

namespace JumpJumpJumpJump.Parcel
{
    public enum ParcelCue : byte
    {
        Ready, Launched, SoftBounce, Center, Front, Back, Dropped, Loaded, Departed
    }

    public enum ParcelThrowHeight : byte { Regular, Low, High }

    public struct ParcelState : INetworkSerializable, IEquatable<ParcelState>
    {
        public Vector2 Position;
        public float TruckOffset;
        public int Loaded;
        public uint Attempt;
        public bool Active;
        public ParcelCue Cue;
        public ParcelThrowHeight Height;
        public bool Preparing;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Position);
            serializer.SerializeValue(ref TruckOffset);
            serializer.SerializeValue(ref Loaded);
            serializer.SerializeValue(ref Attempt);
            serializer.SerializeValue(ref Active);
            serializer.SerializeValue(ref Cue);
            serializer.SerializeValue(ref Height);
            serializer.SerializeValue(ref Preparing);
        }

        public bool Equals(ParcelState other) => Position.Equals(other.Position) && TruckOffset.Equals(other.TruckOffset)
            && Loaded == other.Loaded && Attempt == other.Attempt && Active == other.Active && Cue == other.Cue
            && Height == other.Height && Preparing == other.Preparing;
    }

    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(SharedCharacterNetworkController), typeof(BoxCollider2D))]
    public sealed class ParcelLoadingCourse : NetworkBehaviour
    {
        public const int Target = 4;

        [SerializeField, Tooltip("Parcel spawn 월드 좌표. X를 늘리면 오른쪽, Y를 늘리면 모든 발사점이 위로 이동합니다.")] private Transform launcher;
        [SerializeField] private Transform bedLeft;
        [SerializeField] private Transform bedRight;
        [SerializeField] private Transform returnPoint;
        [SerializeField] private Transform parcelArt;
        [SerializeField] private Transform truck;
        [SerializeField] private GameObject[] loadedParcels;
        [SerializeField] private GameObject turnWall;
        [SerializeField] private GameObject finish;
        [SerializeField] private Transform finishLine;
        [SerializeField] private TMP_Text deliveryText;
        [SerializeField] private TMP_Text throwHeightText;
        [Serializable]
        private class ThrowProfile
        {
            [Tooltip("발사 원점에 더하는 높이입니다. 음수는 아래, 양수는 위입니다.")]
            public float heightOffset;
            [Min(4.01f), Tooltip("오른쪽 속도입니다. 높이면 더 빨리 따라잡고 낮추면 늦게 만납니다.")]
            public float horizontalSpeed;
            [Tooltip("초기 수직 속도입니다. 높이면 더 높이, 오래 떠 있고 낮추면 일찍 내려옵니다.")]
            public float verticalSpeed;

            public ThrowProfile(float height, float horizontal, float vertical)
            {
                heightOffset = height;
                horizontalSpeed = horizontal;
                verticalSpeed = vertical;
            }

            public Vector2 Velocity => new(horizontalSpeed, verticalSpeed);
            public Vector2 Origin(Transform anchor) => (Vector2)anchor.position + Vector2.up * heightOffset;
        }

        [Header("Supply")]
        [SerializeField, Min(0f), Tooltip("출발 후 오른쪽으로 이동할 거리입니다. 늘리면 발사가 늦어집니다.")]
        private float launchRunup = 2.68f;
        [SerializeField] private ThrowProfile lowThrow = new(-.32f, 8.25f, 6.25f);
        [SerializeField] private ThrowProfile regularThrow = new(.38f, 9.4f, 5.25f);
        [SerializeField] private ThrowProfile highThrow = new(1.83f, 9.8f, 3.9f);
        [SerializeField, Min(1f), Tooltip("왼쪽 복귀 전용 배율입니다. 높일수록 빨리 돌아옵니다.")]
        private float returnSpeedMultiplier = 2.5f;

        [Header("After heading")]
        [SerializeField, Min(.01f), Tooltip("반동 이후 오른쪽 속도입니다. 높이면 더 멀리 갑니다.")] private float reboundSpeed = 4.05f;
        [SerializeField, Min(.01f), Tooltip("Regular 반동입니다. 높이면 더 높게 뜹니다.")] private float reboundLift = 4.75f;
        [SerializeField, Min(.01f), Tooltip("Low 반동입니다. 높이면 더 높게 뜹니다.")] private float lowLift = 4.1f;
        [SerializeField, Min(.01f), Tooltip("Low 정타 보너스입니다. 높이면 정타 때 더 높게 뜹니다.")] private float lowPrecisionBonus = 2.25f;
        [SerializeField, Min(.01f), Tooltip("Low 전용입니다. 늘리면 더 먼 거리부터 적재 반동을 씁니다.")] private float lowApproach = 3.2f;
        [SerializeField, Min(.01f), Tooltip("High 반동입니다. 높이면 더 높게 뜹니다.")] private float highReboundLift = 5.65f;
        [SerializeField, Min(.01f), Tooltip("적재 반동입니다. 높이면 더 늦게 내려옵니다.")] private float loadingLift = 5f;
        [SerializeField, Min(.01f), Tooltip("늘리면 Regular와 High가 트럭에서 더 먼 거리부터 적재 반동을 씁니다.")] private float loadingApproach = 3.6f;
        [SerializeField, Min(.01f), Tooltip("상자 반폭입니다. 늘리면 접촉 범위가 커집니다.")] private float halfBox = .38f;
        [SerializeField, Min(.1f)] private float gravity = 12f;
        [SerializeField] private float floorY;

        private readonly NetworkVariable<ParcelState> synchronized = new();
        private SharedCharacterNetworkController character;
        private JumpPermissionManager permissions;
        private PlayerMove movement;
        private PlayerJump jump;
        private BoxCollider2D player;
        private Rigidbody2D body;
        private Vector3 truckParked;
        private Vector2 previousHead;
        private Vector2 velocity;
        private float drift;
        private float contactCooldown;
        private bool initialized;
        private bool returning;
        private uint displayedAttempt;
        private bool displayedActive;
        private int displayedLoads = -1;
        private readonly ParcelThrowHeight[] throwOrder = new ParcelThrowHeight[Target];
        private float launchAt;
        private int jumpsSinceLaunch;
        private bool highOpeningCompleted;
        private bool risingDoubleJump;

        public ParcelState State => synchronized.Value;

        private void Awake()
        {
            character = GetComponent<SharedCharacterNetworkController>();
            permissions = GetComponent<JumpPermissionManager>();
            movement = GetComponent<PlayerMove>();
            jump = GetComponent<PlayerJump>();
            player = GetComponent<BoxCollider2D>();
            body = GetComponent<Rigidbody2D>();
            truckParked = truck.position;
        }

        public override void OnNetworkSpawn()
        {
            character.StageStateChanged += OnStageStateChanged;
            if (IsServer) jump.JumpStarted += OnJumpStarted;
            OnStageStateChanged();
        }

        public override void OnNetworkDespawn()
        {
            character.StageStateChanged -= OnStageStateChanged;
            if (IsServer) jump.JumpStarted -= OnJumpStarted;
        }

        private void OnStageStateChanged()
        {
            if (!IsServer) return;
            switch (character.Phase)
            {
                case SharedGamePhase.Playing:
                    previousHead = ReadHead();
                    break;
                case SharedGamePhase.Loading:
                case SharedGamePhase.Retrying:
                case SharedGamePhase.WaitingForPlayers:
                    initialized = false;
                    returning = false;
                    synchronized.Value = default;
                    SetGate(false);
                    break;
            }
        }

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || character.Phase != SharedGamePhase.Playing ||
                character.IsMenuPaused) return;

            float step = Time.fixedDeltaTime;
            Vector2 head = ReadHead();
            ParcelState state = synchronized.Value;
            if (!character.IsStageGameplayRunning) return;

            if (!initialized)
            {
                initialized = true;
                ShuffleThrows();
                previousHead = head;
            }

            if (state.Preparing)
            {
                if (movement.IsMovingRight && body.position.x >= launchAt) Launch(ref state);
            }
            else if (state.Loaded == Target)
            {
                state.TruckOffset = Mathf.Min(state.TruckOffset + 5f * step, 6f);
                if (head.x >= finishLine.position.x) character.TryClearStage();
            }
            else
            {
                if (state.Active) AdvanceBox(ref state, head, step);
                else if (movement.IsMovingRight && body.position.x <= returnPoint.position.x)
                    BeginSupply(ref state);
                else if (!movement.IsMovingRight && !returning)
                    BeginReturn();
            }

            synchronized.Value = state;
            previousHead = head;
        }

        private void ShuffleThrows()
        {
            throwOrder[0] = ParcelThrowHeight.Regular;
            throwOrder[1] = ParcelThrowHeight.Low;
            throwOrder[2] = ParcelThrowHeight.High;
            throwOrder[3] = (ParcelThrowHeight)UnityEngine.Random.Range(0, 3);
            // Start each run with the visible, unannounced regular throw.
            for (int i = Target - 1; i > 1; i--)
            {
                int other = UnityEngine.Random.Range(1, i + 1);
                (throwOrder[i], throwOrder[other]) = (throwOrder[other], throwOrder[i]);
            }
        }

        private void BeginSupply(ref ParcelState state)
        {
            returning = false;
            movement.SetCourseTravel(true);
            permissions.TryRecover(true, default);
            state.Height = throwOrder[state.Loaded];
            state.Preparing = true;
            launchAt = body.position.x + launchRunup;
        }

        private void BeginReturn()
        {
            returning = true;
            movement.SetCourseTravel(false, returnSpeedMultiplier);
        }

        private void OnJumpStarted(bool chainedWhileRising)
        {
            jumpsSinceLaunch++;
            if (jumpsSinceLaunch == 2) risingDoubleJump = chainedWhileRising;
        }

        private void Launch(ref ParcelState state)
        {
            state.Preparing = false;
            state.Attempt++;
            ThrowProfile profile = state.Height switch
            {
                ParcelThrowHeight.Low => lowThrow,
                ParcelThrowHeight.High => highThrow,
                _ => regularThrow
            };
            state.Position = profile.Origin(launcher);
            state.Active = true;
            state.Cue = ParcelCue.Launched;
            velocity = profile.Velocity;
            drift = velocity.x;
            contactCooldown = .08f;
            jumpsSinceLaunch = 0;
            highOpeningCompleted = false;
            risingDoubleJump = false;
            permissions.PlayApprovedVisibleEffect(SoundIds.Launch, new Bounds(state.Position, Vector3.one * (2f * halfBox)));
        }

        private void OnDrawGizmosSelected()
        {
            if (!launcher || Time.fixedDeltaTime <= 0f) return;
            Color original = Gizmos.color;
            DrawFlight(lowThrow, Color.green);
            DrawFlight(regularThrow, Color.yellow);
            DrawFlight(highThrow, Color.cyan);
            Gizmos.color = original;
        }

        private void DrawFlight(ThrowProfile profile, Color color)
        {
            if (profile == null) return;
            Gizmos.color = color;
            Vector2 point = profile.Origin(launcher);
            Vector2 speed = profile.Velocity;
            Gizmos.DrawWireCube(point, Vector3.one * (2f * halfBox));
            float dt = Time.fixedDeltaTime;
            for (int tick = 0; tick < 500 && point.y >= floorY; tick++)
            {
                speed.y -= gravity * dt;
                Vector2 next = point + speed * dt;
                Gizmos.DrawLine(point, next);
                point = next;
            }
        }

        private Vector2 ReadHead()
        {
            Bounds bounds = player.bounds;
            Vector2 center = body.position + (Vector2)transform.TransformVector(player.offset);
            return center + Vector2.up * bounds.extents.y;
        }

        private void AdvanceBox(ref ParcelState state, Vector2 head, float step)
        {
            Vector2 from = state.Position;
            velocity.x = Mathf.Lerp(velocity.x, drift, 1f - Mathf.Exp(-7f * step));
            velocity.y -= gravity * step;
            Vector2 to = from + velocity * step;
            float oldBottom = from.y - halfBox;
            float bottom = to.y - halfBox;
            float bedHeight = bedLeft.position.y;

            if (velocity.y < 0f && Crosses(oldBottom - bedHeight, bottom - bedHeight, out float crossing))
            {
                float x = Mathf.Lerp(from.x, to.x, crossing);
                if (x - halfBox >= bedLeft.position.x && x + halfBox <= bedRight.position.x)
                {
                    state.Position = new Vector2(x, bedHeight + halfBox);
                    state.Loaded++;
                    state.Active = false;
                    state.Cue = state.Loaded == Target ? ParcelCue.Departed : ParcelCue.Loaded;
                    permissions.PlayApprovedEffect(SoundIds.Success);
                    if (state.Loaded < Target) state.Height = throwOrder[state.Loaded];
                    if (state.Loaded == Target)
                    {
                        movement.SetCourseTravel(true);
                        SetGate(true);
                        permissions.PlayApprovedEffect(SoundIds.Departure);
                    }
                    else BeginReturn();
                    return;
                }
            }

            contactCooldown -= step;
            bool canHead = state.Height != ParcelThrowHeight.High || highOpeningCompleted ||
                (jumpsSinceLaunch == 2 && risingDoubleJump);
            if (canHead && movement.IsMovingRight && body.linearVelocity.y > .01f &&
                velocity.y < 0f && contactCooldown <= 0f &&
                Crosses(oldBottom - previousHead.y, bottom - head.y, out crossing))
            {
                float offset = Mathf.Lerp(from.x - previousHead.x, to.x - head.x, crossing);
                float reach = player.bounds.extents.x + halfBox;
                if (Mathf.Abs(offset) <= reach)
                {
                    highOpeningCompleted = true;
                    Bounce(ref state, offset, reach, to.x);
                    to.y = head.y + halfBox + .025f;
                }
            }

            state.Position = to;
            if (to.y + halfBox >= floorY && to.x > launcher.position.x - 2f &&
                to.x < finishLine.position.x + 2f) return;

            state.Active = false;
            state.Cue = ParcelCue.Dropped;
            permissions.PlayApprovedEffect(SoundIds.Incorrect);
        }

        private static bool Crosses(float from, float to, out float fraction)
        {
            fraction = from > to ? from / (from - to) : 0f;
            return from >= 0f && to <= 0f && from > to;
        }

        private void Bounce(ref ParcelState state, float offset, float reach, float x)
        {
            contactCooldown = .08f;
            float edge = Mathf.Clamp(offset / reach, -1f, 1f);
            float precision = Mathf.Clamp01(1f - Mathf.Abs(edge - .30f) / .22f);
            bool low = state.Height == ParcelThrowHeight.Low;
            float lift = low ? lowLift :
                state.Height == ParcelThrowHeight.High ? highReboundLift : reboundLift;
            float precisionBonus = low ? lowPrecisionBonus : 1.65f;
            float approach = low ? lowApproach : loadingApproach;
            velocity.y = x >= bedLeft.position.x - approach
                ? loadingLift + edge * .32f
                : lift + precision * precisionBonus + edge * .24f;
            velocity.x = reboundSpeed + edge * .28f;
            drift = velocity.x;
            state.Cue = Mathf.Abs(edge) <= .2f ? ParcelCue.Center : edge > 0 ? ParcelCue.Front : ParcelCue.Back;
            permissions.PlayApprovedEffect(SoundIds.Rebound);
        }

        private void SetGate(bool open)
        {
            turnWall.SetActive(!open);
            finish.SetActive(open);
        }

        private void LateUpdate()
        {
            ParcelState state = State;
            if (throwHeightText)
                throwHeightText.text = state.Loaded == Target || (!state.Preparing && state.Attempt == 0)
                    ? string.Empty
                    : (state.Active ? "BOX: " : "NEXT: ") + (state.Height switch
                    {
                        ParcelThrowHeight.Low => "LOW",
                        ParcelThrowHeight.High => "HIGH",
                        _ => "REGULAR"
                    });
            SetGate(state.Loaded == Target);
            parcelArt.gameObject.SetActive(state.Active);
            if (state.Active)
            {
                Vector3 target = new(state.Position.x, state.Position.y, parcelArt.position.z);
                if (!displayedActive || displayedAttempt != state.Attempt)
                    parcelArt.position = target;
                else
                    parcelArt.position = Vector3.Lerp(parcelArt.position, target, 1f - Mathf.Exp(-25f * Time.deltaTime));
            }
            displayedActive = state.Active;
            displayedAttempt = state.Attempt;
            Vector3 truckTarget = truckParked + Vector3.right * state.TruckOffset;
            truck.position = Vector3.Lerp(truck.position, truckTarget, 1f - Mathf.Exp(-25f * Time.deltaTime));
            if (displayedLoads != state.Loaded)
            {
                deliveryText.text = $"{state.Loaded}/{Target}";
                for (int i = 0; i < loadedParcels.Length; i++)
                    loadedParcels[i].SetActive(i < state.Loaded);
                displayedLoads = state.Loaded;
            }
        }
    }
}

