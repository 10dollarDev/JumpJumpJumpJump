using System;
using JJJJ.ChapterA.StageA02;
using JumpJumpJumpJump.Networking;
using JumpJumpJumpJump.Audio;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace JumpJumpJumpJump.Burger
{
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(SharedCharacterNetworkController))]
    public sealed class BurgerShiftCourse : NetworkBehaviour
    {
        [Serializable]
        private struct IngredientPad
        {
            [Range(0, 4)] public int ingredient;
            public BoxCollider2D platform;
            public SpriteRenderer art, icon;
        }

        private struct ShiftSnapshot : INetworkSerializable, IEquatable<ShiftSnapshot>
        {
            public int LineupMask;
            public ushort Recipe, CollectedPads;
            public uint PlateOrder;
            public BurgerStagePhase Phase;
            public ServingSide Departure;
            public bool BottomBun, TopBun, Waiting;
            public Vector2 WaitPosition;
            public int Accepted;
            public ushort ElapsedTenths;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref LineupMask);
                serializer.SerializeValue(ref Recipe);
                serializer.SerializeValue(ref PlateOrder);
                serializer.SerializeValue(ref CollectedPads);
                serializer.SerializeValue(ref Phase);
                serializer.SerializeValue(ref Departure);
                serializer.SerializeValue(ref BottomBun);
                serializer.SerializeValue(ref TopBun);
                serializer.SerializeValue(ref Waiting);
                if (Waiting) serializer.SerializeValue(ref WaitPosition);
                serializer.SerializeValue(ref Accepted);
                serializer.SerializeValue(ref ElapsedTenths);
            }

            public bool Equals(ShiftSnapshot other) => LineupMask == other.LineupMask && Recipe == other.Recipe && PlateOrder == other.PlateOrder &&
                Phase == other.Phase && Departure == other.Departure && BottomBun == other.BottomBun &&
                TopBun == other.TopBun && Waiting == other.Waiting &&
                (!Waiting || WaitPosition.Equals(other.WaitPosition)) && Accepted == other.Accepted &&
                ElapsedTenths == other.ElapsedTenths && CollectedPads == other.CollectedPads;
        }

        [SerializeField] private IngredientPad[] pads;
        [SerializeField] private bool disableTimerForTesting;
        [SerializeField, Min(0f)] private float orderWaitSeconds = 2f;
        [SerializeField] private Color collectedTint = new(.55f, .55f, .55f, 1f);
        [SerializeField] private Transform leftService, rightService, exit;
        [SerializeField] private float fallHeight = -1.5f;
        [SerializeField] private GameObject serviceGate, exitSign;
        [SerializeField] private SpriteRenderer exitDoor;
        [SerializeField] private Sprite closedDoor, openDoor;
        [SerializeField] private GameObject leftRefillArt, rightRefillArt;
        [SerializeField] private BurgerKitchenPresentation kitchen;
        [SerializeField] private TMP_Text orderLabel, scoreLabel;
        [SerializeField] private BurgerOrderCard orderCard;
        [SerializeField] private Image clockFill;

        private readonly NetworkVariable<ShiftSnapshot> snapshot = new();
        private SharedCharacterNetworkController character;
        private JumpPermissionManager permissions;
        private PlayerJump jump;
        private PlayerMove movement;
        private Rigidbody2D body;
        private BurgerStageRules rules;
        private bool preserveOrders;
        private Color[] padColors;
        private ushort collectedPads;
        private uint plateOrder;
        private readonly ContactPoint2D[] contacts = new ContactPoint2D[12];
        private float servingUntil;
        private bool firstOrderPending = true;
        private int waitTicks;
        public bool IsWaitingForOrder => snapshot.Value.Waiting;

        public int CurrentLineupMask => snapshot.Value.LineupMask;

        private void Awake()
        {
            character = GetComponent<SharedCharacterNetworkController>();
            permissions = GetComponent<JumpPermissionManager>();
            jump = GetComponent<PlayerJump>();
            movement = GetComponent<PlayerMove>();
            movement.CourseControlsDirection = true;
            padColors = Array.ConvertAll(pads, pad => pad.art.color);
            body = GetComponent<Rigidbody2D>();
        }

        public override void OnNetworkSpawn()
        {
            snapshot.OnValueChanged += DrawChange;
            if (IsServer)
            {
                character.StageStateChanged += OnStagePhase;
                OnStagePhase();
            }
            Draw(snapshot.Value);
        }

        public override void OnNetworkDespawn()
        {
            snapshot.OnValueChanged -= DrawChange;
            character.StageStateChanged -= OnStagePhase;
        }

        private void OnStagePhase()
        {
            if (character.Phase != SharedGamePhase.Loading && character.Phase != SharedGamePhase.Playing) return;
            if (character.Phase == SharedGamePhase.Loading)
            {
                firstOrderPending = true;
                waitTicks = 0;
            }
            if (rules == null || character.Phase == SharedGamePhase.Loading && !preserveOrders)
            {
                // The host rolls one of the 32 equally likely five-order lineups per attempt.
                rules = new BurgerStageRules(UnityEngine.Random.Range(0, BurgerStageRules.LineupCount));
                EmptyPlate();
            }
            if (character.Phase == SharedGamePhase.Playing)
            {
                preserveOrders = false;
                if (firstOrderPending)
                {
                    firstOrderPending = false;
                    BeginOrderWait();
                }
            }
            Publish();
        }

        private void BeginOrderWait()
        {
            permissions.PlayApprovedEffect(SoundIds.Order);
            waitTicks = Mathf.Max(0, Mathf.RoundToInt(orderWaitSeconds / Time.fixedDeltaTime));
            if (waitTicks > 0) character.SetStageSectionPaused(true);
        }

        private void FixedUpdate()
        {
            if (!IsServer || !IsSpawned || rules == null ||
                character.Phase != SharedGamePhase.Playing || character.IsMenuPaused) return;

            // Section pause disables gameplay and invalidates the previous input window.
            // Keep counting on the host while the character and order clock are stopped.
            if (waitTicks > 0)
            {
                if (servingUntil > 0f && Time.fixedTime >= servingUntil)
                {
                    EmptyPlate();
                    Publish();
                }
                if (--waitTicks > 0) return;
                character.SetStageSectionPaused(false);
                Publish();
            }
            if (!character.IsStageGameplayRunning) return;
            float x = body.position.x;
            bool servingFinished = servingUntil > 0f && Time.fixedTime >= servingUntil;
            if (servingFinished) EmptyPlate();
            if (rules.PassageOpen)
            {
                if (x >= exit.position.x && rules.ReachExit() && character.TryClearStage() || servingFinished)
                    Publish();
                return;
            }

            if (body.position.y < fallHeight && rules.RestartAfterFall())
            {
                preserveOrders = true;
                EmptyPlate();
                Publish();
                character.TryFailStage(SoundIds.Fall);
                return;
            }

            if (servingUntil == 0f) CollectLandedIngredients();

            bool arrivedLeft = rules.DepartureSide == ServingSide.Right && x <= leftService.position.x;
            bool arrivedRight = rules.DepartureSide == ServingSide.Left && x >= rightService.position.x;
            if (arrivedLeft || arrivedRight)
            {
                var submission = rules.Submit(arrivedLeft ? ServingSide.Left : ServingSide.Right);
                servingUntil = Time.fixedTime + .50f;
                collectedPads = 0;
                movement.SetCourseTravel(arrivedLeft || rules.PassageOpen);
                permissions.TryRecover(true, default);
                if (submission == BurgerSubmission.Rejected) permissions.PlayApprovedEffect(SoundIds.Incorrect);
                else if (submission == BurgerSubmission.Accepted || submission == BurgerSubmission.ExitOpened)
                    permissions.PlayApprovedEffect(SoundIds.Success);
                if (submission == BurgerSubmission.ExitOpened) permissions.PlayApprovedEffect(SoundIds.Gate);
                if (submission == BurgerSubmission.Accepted) BeginOrderWait();
            }

            if (waitTicks == 0 && !disableTimerForTesting)
            {
                double warningTime = BurgerStageRules.TimeLimitSeconds - 10;
                double before = rules.ElapsedSeconds;
                rules.AdvanceTime(Time.fixedDeltaTime);
                if (before < warningTime && rules.ElapsedSeconds >= warningTime && rules.Phase == BurgerStagePhase.Working)
                    permissions.PlayApprovedEffect(SoundIds.Warning);
            }
            Publish();
            if (rules.Phase == BurgerStagePhase.FailedTimeLimit)
                character.TryFailStage();
        }

        private void CollectLandedIngredients()
        {
            Collider2D feet = jump.BodyCollider;
            if (feet == null || Mathf.Abs(body.linearVelocity.y) > .05f || !jump.IsGrounded())
                return;

            Bounds bodyBounds = feet.bounds;
            // Box2D keeps a small contact skin even after the solver has settled.
            // Test the current geometry as well as the contact manifold, which
            // may still contain points from a previous position or a corner.
            float skin = 2f * Physics2D.defaultContactOffset + .005f;
            int count = feet.GetContacts(contacts);
            for (int i = 0; i < count; i++)
            {
                ContactPoint2D contact = contacts[i];
                if (contact.normal.y < .95f || contact.separation > skin) continue;

                for (int index = 0; index < pads.Length; index++)
                {
                    IngredientPad pad = pads[index];
                    if ((collectedPads & (1 << index)) != 0 || pad.platform == null ||
                        (contact.collider != pad.platform && contact.otherCollider != pad.platform))
                        continue;

                    Bounds surface = pad.platform.bounds;
                    float overlap = Mathf.Min(bodyBounds.max.x, surface.max.x) -
                                    Mathf.Max(bodyBounds.min.x, surface.min.x);
                    if (overlap <= Physics2D.defaultContactOffset ||
                        Mathf.Abs(bodyBounds.min.y - surface.max.y) > skin ||
                        bodyBounds.center.y <= surface.max.y)
                        continue;

                    if (!rules.Collect(pad.ingredient)) continue;
                    permissions.PlayApprovedEffect(SoundIds.Collect);
                    collectedPads |= (ushort)(1 << index);
                    plateOrder = (plateOrder << 3) | (uint)(pad.ingredient + 1);
                }
            }
        }

        private void EmptyPlate()
        {
            plateOrder = 0;
            collectedPads = 0;
            servingUntil = 0f;
        }

        private void Publish()
        {
            var state = new ShiftSnapshot
            {
                LineupMask = rules.LineupMask, Recipe = rules.CurrentOrder, PlateOrder = plateOrder, Phase = rules.Phase,
                CollectedPads = collectedPads, Waiting = waitTicks > 0,
                WaitPosition = waitTicks > 0 ? body.position : default,
                Departure = rules.DepartureSide, Accepted = rules.AcceptedOrders,
                BottomBun = !rules.PassageOpen || servingUntil > 0f, TopBun = servingUntil > 0f,
                ElapsedTenths = (ushort)Mathf.RoundToInt((float)rules.ElapsedSeconds * 10f)
            };
            SetPassage(rules.PassageOpen);
            snapshot.Value = state;
        }

        private void SetPassage(bool open)
        {
            serviceGate.SetActive(!open);
            exitSign.SetActive(open);
            exitDoor.sprite = open ? openDoor : closedDoor;
        }

        private void DrawChange(ShiftSnapshot before, ShiftSnapshot after) => Draw(after);

        private void Draw(ShiftSnapshot state)
        {
            bool open = state.Phase == BurgerStagePhase.ExitOpen || state.Phase == BurgerStagePhase.Cleared;
            if (!IsServer) SetPassage(open);
            bool working = state.Phase == BurgerStagePhase.Working;
            kitchen.SetOrderWait(state.Waiting, state.Departure == ServingSide.Left, state.WaitPosition);
            kitchen.ShowPlate(state.PlateOrder, working || open, state.BottomBun, state.TopBun);
            orderCard.Show(working ? state.Recipe : (ushort)0);
            for (int i = 0; i < pads.Length; i++)
            {
                bool taken = (state.CollectedPads & (1 << i)) != 0;
                pads[i].art.color = taken ? padColors[i] * collectedTint : padColors[i];
                pads[i].icon.color = taken ? collectedTint : Color.white;
            }
            string label = working ? "Order" :
                open ? "Orders complete   ·   Exit →" : "Time is up";
            if (orderLabel.text != label) orderLabel.text = label;
            string count = $"{state.Accepted}/{BurgerStageRules.OrderTarget}";
            if (scoreLabel.text != count) scoreLabel.text = count;
            clockFill.fillAmount = state.ElapsedTenths / (float)(10 * BurgerStageRules.TimeLimitSeconds);
        }
    }
}

