using System;
using JJJJ.ChapterA.StageA02;
using JumpJumpJumpJump.Networking;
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
            public SpriteRenderer art;
        }

        private struct ShiftSnapshot : INetworkSerializable, IEquatable<ShiftSnapshot>
        {
            public ushort Recipe, CollectedPads;
            public uint PlateOrder;
            public byte CollectedRefills;
            public BurgerStagePhase Phase;
            public ServingSide Departure;
            public bool BottomBun, TopBun;
            public int Accepted;
            public ushort ElapsedTenths;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Recipe);
                serializer.SerializeValue(ref PlateOrder);
                serializer.SerializeValue(ref CollectedPads);
                serializer.SerializeValue(ref CollectedRefills);
                serializer.SerializeValue(ref Phase);
                serializer.SerializeValue(ref Departure);
                serializer.SerializeValue(ref BottomBun);
                serializer.SerializeValue(ref TopBun);
                serializer.SerializeValue(ref Accepted);
                serializer.SerializeValue(ref ElapsedTenths);
            }

            public bool Equals(ShiftSnapshot other) => Recipe == other.Recipe && PlateOrder == other.PlateOrder &&
                Phase == other.Phase && Departure == other.Departure && BottomBun == other.BottomBun &&
                TopBun == other.TopBun && Accepted == other.Accepted &&
                ElapsedTenths == other.ElapsedTenths && CollectedPads == other.CollectedPads &&
                CollectedRefills == other.CollectedRefills;
        }

        [SerializeField] private IngredientPad[] pads;
        [SerializeField] private BoxCollider2D[] personalRefills;
        [SerializeField] private Color collectedTint = new(.55f, .55f, .55f, 1f);
        [SerializeField] private Transform leftService, rightService, exit;
        [SerializeField] private BoxCollider2D leftBread, rightBread;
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
        private Collider2D player;
        private Rigidbody2D body;
        private BurgerStageRules rules;
        private bool preserveOrders;
        private ushort collectedPads;
        private byte collectedRefills;
        private uint plateOrder;
        private readonly ContactPoint2D[] contacts = new ContactPoint2D[12];
        private bool hasBread;
        private float servingUntil;

        private void Awake()
        {
            character = GetComponent<SharedCharacterNetworkController>();
            permissions = GetComponent<JumpPermissionManager>();
            jump = GetComponent<PlayerJump>();
            movement = GetComponent<PlayerMove>();
            movement.CourseControlsDirection = true;
            player = jump.BodyCollider;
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
                EmptyPlate();
            }
            if (character.Phase == SharedGamePhase.Playing)
            {
                preserveOrders = false;
            }
            Publish();
        }

        private void FixedUpdate()
        {
            if (!IsServer || !IsSpawned || rules == null || !character.IsStageGameplayRunning) return;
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
                character.TryFailStage();
                return;
            }

            if (servingUntil == 0f && jump.IsGrounded())
            {
                float center = player.bounds.center.x;
                bool leavingLeft = rules.DepartureSide == ServingSide.Left;
                if (!hasBread && movement.IsMovingRight == leavingLeft)
                {
                    Bounds tile = (leavingLeft ? leftBread : rightBread).bounds;
                    hasBread = center >= tile.min.x && center < tile.max.x &&
                        Mathf.Abs(player.bounds.min.y - tile.max.y) <= .06f;
                }

                int count = player.GetContacts(contacts);
                for (int i = 0; i < count; i++)
                {
                    ContactPoint2D contact = contacts[i];
                    if (contact.normal.y <= .7f) continue;
                    for (int index = 0; index < pads.Length; index++)
                    {
                        IngredientPad pad = pads[index];
                        if ((collectedPads & (1 << index)) != 0 ||
                            (contact.collider != pad.platform && contact.otherCollider != pad.platform) ||
                            Mathf.Abs(player.bounds.min.y - pad.platform.bounds.max.y) > .05f ||
                            !rules.Collect(pad.ingredient)) continue;
                        collectedPads |= (ushort)(1 << index);
                        plateOrder = (plateOrder << 3) | (uint)(pad.ingredient + 1);
                    }
                }
            }

            for (int i = 0; i < personalRefills.Length; i++)
            {
                if ((collectedRefills & (1 << i)) == 0 &&
                    jump.InteractionCollider.bounds.Intersects(personalRefills[i].bounds) &&
                    permissions.TryRecover(false, (JumpPlayerColor)i))
                    collectedRefills |= (byte)(1 << i);
            }

            bool arrivedLeft = rules.DepartureSide == ServingSide.Right && x <= leftService.position.x;
            bool arrivedRight = rules.DepartureSide == ServingSide.Left && x >= rightService.position.x;
            if (arrivedLeft || arrivedRight)
            {
                rules.Submit(arrivedLeft ? ServingSide.Left : ServingSide.Right);
                servingUntil = Time.fixedTime + .50f;
                collectedPads = 0;
                collectedRefills = 0;
                movement.SetCourseTravel(arrivedLeft || rules.PassageOpen);
                permissions.TryRecover(true, default);
            }

            rules.AdvanceTime(Time.fixedDeltaTime);
            Publish();
            if (rules.Phase == BurgerStagePhase.FailedTimeLimit)
                character.TryFailStage();
        }

        private void EmptyPlate()
        {
            plateOrder = 0;
            collectedPads = 0;
            collectedRefills = 0;
            hasBread = false;
            servingUntil = 0f;
        }

        private void Publish()
        {
            var state = new ShiftSnapshot
            {
                Recipe = rules.CurrentOrder, PlateOrder = plateOrder, Phase = rules.Phase,
                CollectedPads = collectedPads, CollectedRefills = collectedRefills,
                Departure = rules.DepartureSide, Accepted = rules.AcceptedOrders,
                BottomBun = hasBread, TopBun = servingUntil > 0f,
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
            kitchen.ShowPlate(state.PlateOrder, working || open, state.BottomBun, state.TopBun);
            orderCard.Show(working ? state.Recipe : (ushort)0);
            for (int i = 0; i < pads.Length; i++)
                pads[i].art.color = (state.CollectedPads & (1 << i)) == 0 ? Color.white : collectedTint;
            for (int i = 0; i < personalRefills.Length; i++)
            {
                // Keep the trigger available for the next leg; only the collected art is hidden.
                var art = personalRefills[i].GetComponent<SpriteRenderer>();
                art.enabled = working && (state.CollectedRefills & (1 << i)) == 0;
                if (permissions.PlayerCount >= 2)
                    art.color = JumpPermissionManager.GetPlayerColor(
                        JumpPermissionManager.ResolveRecoveryColor((JumpPlayerColor)i, permissions.PlayerCount));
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

