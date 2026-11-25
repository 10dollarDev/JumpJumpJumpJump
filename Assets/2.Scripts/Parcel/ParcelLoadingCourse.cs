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

    public struct ParcelState : INetworkSerializable, IEquatable<ParcelState>
    {
        public Vector2 Position;
        public float TruckOffset;
        public int Loaded;
        public uint Attempt;
        public bool Active;
        public ParcelCue Cue;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref Position);
            serializer.SerializeValue(ref TruckOffset);
            serializer.SerializeValue(ref Loaded);
            serializer.SerializeValue(ref Attempt);
            serializer.SerializeValue(ref Active);
            serializer.SerializeValue(ref Cue);
        }

        public bool Equals(ParcelState other) => Position.Equals(other.Position) && TruckOffset.Equals(other.TruckOffset)
            && Loaded == other.Loaded && Attempt == other.Attempt && Active == other.Active && Cue == other.Cue;
    }

    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(SharedCharacterNetworkController), typeof(BoxCollider2D))]
    public sealed class ParcelLoadingCourse : NetworkBehaviour
    {
        public const int Target = 3;

        [SerializeField] private Transform launcher;
        [SerializeField] private Transform bedLeft;
        [SerializeField] private Transform bedRight;
        [SerializeField] private Transform returnPoint;
        [SerializeField] private Transform parcelArt;
        [SerializeField] private Transform truck;
        [SerializeField] private GameObject turnWall;
        [SerializeField] private GameObject finish;
        [SerializeField] private Transform finishLine;
        [SerializeField] private TMP_Text deliveryText;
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
        private bool leftReturnPoint;
        private uint displayedAttempt;
        private bool displayedActive;
        private int displayedLoads = -1;
        private ParcelCue displayedCue;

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
            OnStageStateChanged();
        }

        public override void OnNetworkDespawn()
        {
            character.StageStateChanged -= OnStageStateChanged;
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
                    leftReturnPoint = false;
                    synchronized.Value = default;
                    SetGate(false);
                    break;
            }
        }

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || character.Phase != SharedGamePhase.Playing) return;

            float step = Time.fixedDeltaTime;
            Vector2 head = ReadHead();
            ParcelState state = synchronized.Value;
            if (!initialized)
            {
                initialized = true;
                if (!Launch(ref state)) initialized = false;
                previousHead = head;
            }
            else if (state.Loaded == Target)
            {
                state.TruckOffset = Mathf.Min(state.TruckOffset + 5f * step, 6f);
                if (head.x >= finishLine.position.x) character.TryClearStage();
            }
            else
            {
                bool inReturn = head.x <= returnPoint.position.x;
                if (!inReturn) leftReturnPoint = true;
                if (state.Active) AdvanceBox(ref state, head, step);
                else if (leftReturnPoint && inReturn && movement.IsMovingRight && Launch(ref state))
                    leftReturnPoint = false;
            }

            synchronized.Value = state;
            previousHead = head;
        }

        private bool Launch(ref ParcelState state)
        {
            if (!permissions.TryRecover(true, default)) return false;
            state.Attempt++;
            state.Position = launcher.position;
            state.Active = true;
            state.Cue = ParcelCue.Launched;
            velocity = launchVelocity;
            drift = velocity.x;
            contactCooldown = .08f;
            hadWalkingBounce = false;
            return true;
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
                    state.Loaded++;
                    state.Active = false;
                    state.Cue = state.Loaded == Target ? ParcelCue.Departed : ParcelCue.Loaded;
                    if (state.Loaded == Target) SetGate(true);
                    return;
                }
            }

            contactCooldown -= step;
            if (!hadWalkingBounce && contactCooldown <= 0f &&
                Crosses(oldBottom - previousHead.y, bottom - head.y, out crossing))
            {
                float offset = Mathf.Lerp(from.x - previousHead.x, to.x - head.x, crossing);
                float reach = player.bounds.extents.x + halfBox;
                if (Mathf.Abs(offset) <= reach)
                {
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
            if (displayedLoads != state.Loaded || displayedCue != state.Cue)
            {
                deliveryText.text = $"Parcels {state.Loaded}/{Target}   {Describe(state.Cue)}";
                displayedLoads = state.Loaded;
                displayedCue = state.Cue;
            }
        }

        private static string Describe(ParcelCue cue) => cue switch
        {
            ParcelCue.Launched => "Space to head the parcel",
            ParcelCue.SoftBounce => "Low bounce",
            ParcelCue.Center => "Center hit",
            ParcelCue.Front => "Front edge",
            ParcelCue.Back => "Back edge",
            ParcelCue.Dropped => "Dropped. Return to the launcher.",
            ParcelCue.Loaded => "Loaded. Return for another parcel.",
            ParcelCue.Departed => "Truck departing. Finish open.",
            _ => "Parcel loading"
        };
    }
}

