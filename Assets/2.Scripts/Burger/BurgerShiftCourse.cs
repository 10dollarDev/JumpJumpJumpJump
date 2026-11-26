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
            public BurgerIngredients Recipe, Plate;
            public BurgerStagePhase Phase;
            public ServingSide Departure;
            public bool Serving;
            public int Accepted;
            public ushort ElapsedTenths;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Recipe);
                serializer.SerializeValue(ref Plate);
                serializer.SerializeValue(ref Phase);
                serializer.SerializeValue(ref Departure);
                serializer.SerializeValue(ref Serving);
                serializer.SerializeValue(ref Accepted);
                serializer.SerializeValue(ref ElapsedTenths);
            }

            public bool Equals(ShiftSnapshot other) => Recipe == other.Recipe && Plate == other.Plate &&
                Phase == other.Phase && Departure == other.Departure && Serving == other.Serving && Accepted == other.Accepted &&
                ElapsedTenths == other.ElapsedTenths;
        }

        [SerializeField] private IngredientPad[] pads;
        [SerializeField, Min(.01f)] private float ingredientWidth = 2.6f;
        [SerializeField] private Transform leftService, rightService, exit;
        [SerializeField] private float fallHeight = -1.5f;
        [SerializeField] private GameObject[] bridges;
        [SerializeField] private GameObject serviceGate, exitSign;
        [SerializeField] private GameObject leftRefillArt, rightRefillArt;
        [SerializeField] private Transform plateBase, topBun;
        [SerializeField] private Transform[] ingredientStack;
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
        private BurgerIngredients servedPlate;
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
                servedPlate = BurgerIngredients.None;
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
                servedPlate = BurgerIngredients.None;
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
                    servedPlate = BurgerIngredients.None;
                }
            }

            if (!refillPending && jump.IsGrounded())
            {
                float center = x + transform.TransformVector(player.offset).x;
                float firstEdge = pads[0].marker.position.x - ingredientWidth * .5f;
                // A grounded foot center belongs to exactly one half-open interval.
                int padIndex = Mathf.FloorToInt((center - firstEdge) / ingredientWidth);
                if ((uint)padIndex < (uint)pads.Length)
                    rules.Collect(pads[padIndex].ingredient);

                bool arrivedLeft = rules.DepartureSide == ServingSide.Right && x <= leftService.position.x;
                bool arrivedRight = rules.DepartureSide == ServingSide.Left && x >= rightService.position.x;
                if (arrivedLeft || arrivedRight)
                {
                    servedPlate = rules.Plate;
                    rules.Submit(arrivedLeft ? ServingSide.Left : ServingSide.Right);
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
                Recipe = rules.CurrentOrder, Plate = refillPending || rules.PassageOpen ? servedPlate : rules.Plate,
                Phase = rules.Phase, Serving = refillPending && servedPlate != BurgerIngredients.None || rules.PassageOpen,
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
        }

        private void DrawChange(ShiftSnapshot before, ShiftSnapshot after) => Draw(after);

        private void Draw(ShiftSnapshot state)
        {
            bool open = state.Phase == BurgerStagePhase.ExitOpen || state.Phase == BurgerStagePhase.Cleared;
            if (!IsServer) SetPassage(open);
            bool working = state.Phase == BurgerStagePhase.Working;
            plateBase.gameObject.SetActive(working || open);
            topBun.gameObject.SetActive(state.Serving);
            float height = plateBase.localPosition.y + .13f;
            ingredientNames.Clear();
            for (int i = 0; i < ingredientStack.Length; i++)
            {
                var ingredient = (BurgerIngredients)(1 << i);
                var layer = ingredientStack[i];
                bool added = (working || open) && (state.Plate & ingredient) != 0;
                layer.gameObject.SetActive(added);
                if (added)
                {
                    Vector3 position = layer.localPosition;
                    position.y = height;
                    layer.localPosition = position;
                    height += .09f;
                }

                if ((state.Recipe & ingredient) == 0) continue;
                if (ingredientNames.Length != 0) ingredientNames.Append(" + ");
                ingredientNames.Append(Names[i]);
            }
            Vector3 bunPosition = topBun.localPosition;
            bunPosition.y = height;
            topBun.localPosition = bunPosition;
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

