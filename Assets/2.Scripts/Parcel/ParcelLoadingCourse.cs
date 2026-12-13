using System;
using JumpJumpJumpJump.Networking;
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

        [SerializeField] private Transform launcher;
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
        [SerializeField] private float lowLaunchOffset = -.35f;
        [SerializeField] private float lowLaunchLead = .55f;
        [SerializeField] private float lowLaunchVelocityY = 1.20f;
        [SerializeField] private float highLaunchOffset = 6.43f;
        [SerializeField, Min(.1f)] private float lowWarningSeconds = .7f;
        [SerializeField, Min(.01f)] private float halfBox = .30f;
        [SerializeField] private Vector2 launchVelocity = new(5.61f, .85f);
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
        private bool hadWalkingBounce;
        private bool initialized;
        private bool supplyArmed = true;
        private uint displayedAttempt;
        private bool displayedActive;
        private int displayedLoads = -1;
        private readonly ParcelThrowHeight[] throwOrder = new ParcelThrowHeight[Target];
        private float preparationRemaining;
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
                    supplyArmed = true;
                    preparationRemaining = 0f;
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
            if (!state.Preparing && !character.IsStageGameplayRunning) return;

            if (!initialized)
            {
                initialized = true;
                ShuffleThrows();
                previousHead = head;
            }

            if (state.Preparing)
            {
                preparationRemaining = Mathf.Max(0, preparationRemaining - step);
                if (preparationRemaining <= 0)
                {
                    character.SetStageSectionPaused(false);
                    if (character.IsStageGameplayRunning) Launch(ref state);
                }
            }
            else if (state.Loaded == Target)
            {
                state.TruckOffset = Mathf.Min(state.TruckOffset + 5f * step, 6f);
                if (head.x >= finishLine.position.x) character.TryClearStage();
            }
            else
            {
                bool inReturn = body.position.x <= returnPoint.position.x;
                if (!inReturn) supplyArmed = true;
                if (state.Active) AdvanceBox(ref state, head, step);
                else if (supplyArmed && inReturn && movement.IsMovingRight)
                    BeginSupply(ref state);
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
            supplyArmed = false;
            state.Height = throwOrder[state.Loaded];
            state.Preparing = true;
            if (state.Height == ParcelThrowHeight.Low)
            {
                preparationRemaining = lowWarningSeconds;
                character.SetStageSectionPaused(true);
            }
            else
            {
                preparationRemaining = 0f;
                Launch(ref state);
            }
        }

        private void OnJumpStarted(bool chainedWhileRising)
        {
            jumpsSinceLaunch++;
            if (jumpsSinceLaunch == 2) risingDoubleJump = chainedWhileRising;
        }

        private void Launch(ref ParcelState state)
        {
            // A full team is already ready; recovery only reports changes to the balance.
            permissions.TryRecover(true, default);
            state.Preparing = false;
            state.Attempt++;
            state.Position = launcher.position;
            state.Position.y += state.Height switch
            {
                ParcelThrowHeight.Low => lowLaunchOffset,
                ParcelThrowHeight.High => highLaunchOffset,
                _ => 0f
            };
            state.Active = true;
            state.Cue = ParcelCue.Launched;
            velocity = launchVelocity;
            if (state.Height == ParcelThrowHeight.Low)
            {
                state.Position.x += lowLaunchLead;
                velocity.y = lowLaunchVelocityY;
            }
            drift = velocity.x;
            contactCooldown = .08f;
            hadWalkingBounce = false;
            jumpsSinceLaunch = 0;
            highOpeningCompleted = false;
            risingDoubleJump = false;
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
                    if (state.Loaded < Target) state.Height = throwOrder[state.Loaded];
                    if (state.Loaded == Target) SetGate(true);
                    return;
                }
            }

            contactCooldown -= step;
            bool canHead = state.Height != ParcelThrowHeight.High || highOpeningCompleted ||
                (jumpsSinceLaunch == 2 && risingDoubleJump);
            if (canHead && !hadWalkingBounce && contactCooldown <= 0f &&
                Crosses(oldBottom - previousHead.y, bottom - head.y, out crossing))
            {
                float offset = Mathf.Lerp(from.x - previousHead.x, to.x - head.x, crossing);
                float reach = player.bounds.extents.x + halfBox;
                if (Mathf.Abs(offset) <= reach)
                {
                    highOpeningCompleted = true;
                    Bounce(ref state, offset, reach, (head.y - previousHead.y) / step);
                    to.y = head.y + halfBox + .025f;
                }
            }

            state.Position = to;
            if (to.y + halfBox >= floorY && to.x > launcher.position.x - 2f &&
                to.x < finishLine.position.x + 2f) return;

            state.Active = false;
            state.Cue = ParcelCue.Dropped;
        }

        private static bool Crosses(float from, float to, out float fraction)
        {
            fraction = from > to ? from / (from - to) : 0f;
            return from >= 0f && to <= 0f && from > to;
        }

        private void Bounce(ref ParcelState state, float offset, float reach, float headSpeed)
        {
            contactCooldown = .08f;
            float heading = movement.IsMovingRight ? 1f : -1f;
            float distance = Mathf.Abs(offset);
            float centerWidth = reach * .16f;
            float edge = Mathf.InverseLerp(centerWidth, reach, distance);
            bool front = offset * heading > 0f;
            float lift = Mathf.InverseLerp(.6f, 3.6f, headSpeed);
            if (headSpeed <= .6f && jump.IsGrounded())
            {
                hadWalkingBounce = true;
                float away = distance < .01f ? -heading : Mathf.Sign(offset);
                velocity = new Vector2(body.linearVelocity.x + away * 2.8f, 1.55f);
                drift = velocity.x;
                state.Cue = ParcelCue.SoftBounce;
                return;
            }

            float strongLift = 5.85f - edge * (front ? 1.95f : 3.2f);
            velocity.y = Mathf.Lerp(1.8f, strongLift, lift);
            velocity.x = heading * (5.75f + edge * (front ? 2.65f : -3.4f));
            drift = heading * (3.65f + edge * (front ? -1.22f : 1.73f));
            state.Cue = distance <= centerWidth ? ParcelCue.Center : front ? ParcelCue.Front : ParcelCue.Back;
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

