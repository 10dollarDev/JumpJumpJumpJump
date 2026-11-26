using System;
using System.Text;
using JJJJ.ChapterA.StageA02;
using JumpJumpJumpJump.Networking;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace JumpJumpJumpJump.Burger
{
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(SharedCharacterNetworkController), typeof(BoxCollider2D))]
    public sealed class BurgerShiftCourse : NetworkBehaviour
    {
        [Serializable]
        private struct IngredientPad
        {
            public BurgerIngredients ingredient;
            public Transform marker;
        }

        private struct ShiftSnapshot : INetworkSerializable, IEquatable<ShiftSnapshot>
        {
            public BurgerIngredients Recipe;
            public ushort PlateOrder;
            public BurgerStagePhase Phase;
            public ServingSide Departure;
            public int Accepted;
            public ushort ElapsedTenths;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Recipe);
                serializer.SerializeValue(ref PlateOrder);
                serializer.SerializeValue(ref Phase);
                serializer.SerializeValue(ref Departure);
                serializer.SerializeValue(ref Accepted);
                serializer.SerializeValue(ref ElapsedTenths);
            }

            public bool Equals(ShiftSnapshot other) => Recipe == other.Recipe && PlateOrder == other.PlateOrder &&
                Phase == other.Phase && Departure == other.Departure && Accepted == other.Accepted &&
                ElapsedTenths == other.ElapsedTenths;
        }

        [SerializeField] private IngredientPad[] pads;
        [SerializeField, Min(.01f)] private float ingredientWidth = 2.6f;
        [SerializeField] private Transform leftService, rightService, exit;
        [SerializeField] private float fallHeight = -1.5f;
        [SerializeField] private GameObject[] bridges;
        [SerializeField] private GameObject serviceGate, exitSign;
        [SerializeField] private SpriteRenderer exitDoor;
        [SerializeField] private Sprite closedDoor, openDoor;
        [SerializeField] private GameObject leftRefillArt, rightRefillArt;
        [SerializeField] private BurgerKitchenPresentation kitchen;
        [SerializeField] private TMP_Text orderLabel, scoreLabel;
        [SerializeField] private Image clockFill;

        private readonly NetworkVariable<ShiftSnapshot> snapshot = new();
        private SharedCharacterNetworkController character;
        private JumpPermissionManager permissions;
        private PlayerJump jump;
        private PlayerMove movement;
        private BoxCollider2D player;
        private Rigidbody2D body;
        private BurgerStageRules rules;
        private bool preserveOrders;
        private bool refillPending;
        private ushort plateOrder;
        private readonly StringBuilder ingredientNames = new();
        private static readonly string[] Names = { "Tomato", "Lettuce", "Patty", "Cheese", "Onion" };

        private void Awake()
        {
            character = GetComponent<SharedCharacterNetworkController>();
            permissions = GetComponent<JumpPermissionManager>();
            jump = GetComponent<PlayerJump>();
            movement = GetComponent<PlayerMove>();
            player = GetComponent<BoxCollider2D>();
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
            if (rules == null || character.Phase == SharedGamePhase.Loading && !preserveOrders)
            {
                rules = new BurgerStageRules(new System.Random());
                refillPending = true;
                plateOrder = 0;
            }
            if (character.Phase == SharedGamePhase.Playing)
            {
                preserveOrders = false;
                if (refillPending) permissions.SetGameplayEnabled(false);
            }
            Publish();
        }

        private void FixedUpdate()
        {
            if (!IsServer || !IsSpawned || rules == null || character.Phase != SharedGamePhase.Playing) return;
            float x = body.position.x;
            if (rules.PassageOpen)
            {
                if (x >= exit.position.x && rules.ReachExit() && character.TryClearStage()) Publish();
                return;
            }

            if (body.position.y < fallHeight && rules.RestartAfterFall())
            {
                preserveOrders = true;
                refillPending = true;
                plateOrder = 0;
                Publish();
                character.TryFailStage();
                return;
            }

            if (refillPending)
            {
                bool fromLeft = rules.DepartureSide == ServingSide.Left;
                float refillX = (fromLeft ? leftRefillArt : rightRefillArt).transform.position.x;
                // A previous order cannot lend a jump between submission and this outbound crossing.
                if (movement.IsMovingRight == fromLeft && (fromLeft ? x >= refillX : x <= refillX))
                {
                    permissions.SetGameplayEnabled(true);
                    permissions.TryRecover(true, default);
                    refillPending = false;
                }
            }

            if (!refillPending && jump.IsGrounded())
            {
                float center = x + transform.TransformVector(player.offset).x;
                float firstEdge = pads[0].marker.position.x - ingredientWidth * .5f;
                // A grounded foot center belongs to exactly one half-open interval.
                int padIndex = Mathf.FloorToInt((center - firstEdge) / ingredientWidth);
                if ((uint)padIndex < (uint)pads.Length && rules.Collect(pads[padIndex].ingredient))
                {
                    // Three bits per ingredient, with the first pickup at the high end.
                    plateOrder = (ushort)((plateOrder << 3) | (padIndex + 1));
                }

                bool arrivedLeft = rules.DepartureSide == ServingSide.Right && x <= leftService.position.x;
                bool arrivedRight = rules.DepartureSide == ServingSide.Left && x >= rightService.position.x;
                if (arrivedLeft || arrivedRight)
                {
                    rules.Submit(arrivedLeft ? ServingSide.Left : ServingSide.Right);
                    plateOrder = 0;
                    if (rules.Phase == BurgerStagePhase.Working)
                    {
                        refillPending = true;
                        permissions.SetGameplayEnabled(false);
                    }
                }
            }

            rules.AdvanceTime(Time.fixedDeltaTime);
            Publish();
            if (rules.Phase == BurgerStagePhase.FailedOrderLimit || rules.Phase == BurgerStagePhase.FailedTimeLimit)
                character.TryFailStage();
        }

        private void Publish()
        {
            var state = new ShiftSnapshot
            {
                Recipe = rules.CurrentOrder, PlateOrder = plateOrder, Phase = rules.Phase,
                Departure = rules.DepartureSide, Accepted = rules.AcceptedOrders,
                ElapsedTenths = (ushort)Mathf.RoundToInt((float)rules.ElapsedSeconds * 10f)
            };
            SetPassage(rules.PassageOpen);
            snapshot.Value = state;
        }

        private void SetPassage(bool open)
        {
            foreach (GameObject bridge in bridges) bridge.SetActive(open);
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
            kitchen.ShowPlate(state.PlateOrder, working || open);
            ingredientNames.Clear();
            for (int i = 0; i < Names.Length; i++)
            {
                var ingredient = (BurgerIngredients)(1 << i);
                if ((state.Recipe & ingredient) == 0) continue;
                if (ingredientNames.Length != 0) ingredientNames.Append(" + ");
                ingredientNames.Append(Names[i]);
            }
            string label = working ? "Order  " + ingredientNames :
                open ? "Orders complete   ·   Exit →" :
                state.Phase == BurgerStagePhase.FailedTimeLimit ? "Time is up" : "Too many wrong orders";
            if (orderLabel.text != label) orderLabel.text = label;
            string count = $"{state.Accepted}/{BurgerStageRules.OrderTarget}";
            if (scoreLabel.text != count) scoreLabel.text = count;
            clockFill.fillAmount = state.ElapsedTenths / (float)(10 * BurgerStageRules.TimeLimitSeconds);
        }
    }
}

