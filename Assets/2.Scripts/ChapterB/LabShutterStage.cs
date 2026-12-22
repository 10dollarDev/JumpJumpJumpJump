using System;
using System.Collections.Generic;
using Unity.Netcode;
using JumpJumpJumpJump.Audio;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterB
{
    public enum LabPhase : byte { Neutral, Red, Blue }
    public enum LabPieceKind : byte { Platform, Wall, Shutter, Spike }

    [RequireComponent(typeof(LabCharacterNetworkController), typeof(BoxCollider2D))]
    public sealed class LabShutterStage : NetworkBehaviour, IStageRules, IStageRoleRules, IStagePermissionDistribution
    {
        [Serializable]
        public struct Piece
        {
            public BoxCollider2D Collider;
            public int Floor;
            public LabPieceKind Kind;
            public LabPhase Color;
            public bool Entry;
        }

        public enum ChickMotion : byte { Running, Rising, Falling }

        public struct Display : INetworkSerializable, IEquatable<Display>
        {
            public LabPhase Phase;
            public byte Floor;
            public bool FacingRight;
            public ChickMotion Motion;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Phase);
                serializer.SerializeValue(ref Floor);
                serializer.SerializeValue(ref FacingRight);
                serializer.SerializeValue(ref Motion);
            }

            public bool Equals(Display other) => Phase == other.Phase && Floor == other.Floor
                && FacingRight == other.FacingRight && Motion == other.Motion;
        }

        [SerializeField] private Piece[] pieces;
        [SerializeField] private BoxCollider2D joinedPlatformBase, joinedPlatformExtension;
        [SerializeField] private Transform exit;
        [SerializeField] private Transform[] floorStarts;
        [SerializeField] private SpriteRenderer chick;
        [SerializeField] private Sprite chickIdle;
        [SerializeField] private Sprite[] chickRun = Array.Empty<Sprite>();
        [SerializeField] private Sprite chickRise;
        [SerializeField] private Sprite chickFall;
        [SerializeField] private Color redGhost = new(1f, .74f, .76f, .4f);
        [SerializeField] private Color blueGhost = new(.69f, .83f, 1f, .4f);

        private readonly NetworkVariable<Display> display = new(new Display { Phase = LabPhase.Red });
        private readonly NetworkVariable<int> operatorSlot = new(-1);
        private readonly ContactPoint2D[] contacts = new ContactPoint2D[16];
        private readonly Dictionary<Collider2D, Piece> piecesByCollider = new();
        private readonly HashSet<BoxCollider2D> passedShutters = new();
        private LabCharacterNetworkController character;
        private LabJumpPermissionManager permissions;
        private Rigidbody2D body;
        private BoxCollider2D bodyCollider;
        private PlayerMove movement;
        private PlayerJump jump;
        private SpriteRenderer[][] pieceRenderers;
        private Bounds[] pieceBounds;
        private Vector2 baseSize, baseOffset, joinedSize, joinedOffset;
        private float previousX;
        private float runTime;
        private string lastFailure;

        public LabPhase CurrentPhase => display.Value.Phase;
        public LabPhase NextPhase => CurrentPhase == LabPhase.Red ? LabPhase.Blue : LabPhase.Red;
        public int CurrentFloor => display.Value.Floor + 1;
        internal int OperatorSlot => operatorSlot.Value;
        public event Action DistributionChanged;

        private void Awake()
        {
            character = GetComponent<LabCharacterNetworkController>();
            permissions = GetComponent<LabJumpPermissionManager>();
            body = GetComponent<Rigidbody2D>();
            bodyCollider = GetComponent<BoxCollider2D>();
            movement = GetComponent<PlayerMove>();
            jump = GetComponent<PlayerJump>();
            pieceBounds = new Bounds[pieces.Length];
            pieceRenderers = new SpriteRenderer[pieces.Length][];
            for (int i = 0; i < pieces.Length; i++)
            {
                Piece piece = pieces[i];
                piecesByCollider.Add(piece.Collider, piece);
                // 비활성 색도 셔터 통과와 추락 기준에 쓰이므로 원래 치수를 가져옵니다.
                Transform shape = piece.Collider.transform;
                pieceBounds[i] = new Bounds(shape.TransformPoint(piece.Collider.offset),
                    Vector3.Scale(piece.Collider.size, shape.lossyScale));
                pieceRenderers[i] = piece.Collider.transform.parent.GetComponentsInChildren<SpriteRenderer>(true);
            }
            CachePlatformJoin();
        }

        private void CachePlatformJoin()
        {
            if (!joinedPlatformBase || !joinedPlatformExtension) return;

            baseSize = joinedPlatformBase.size;
            baseOffset = joinedPlatformBase.offset;
            Vector2 halfWidth = Vector2.right * (joinedPlatformExtension.size.x * .5f);
            Transform baseTransform = joinedPlatformBase.transform;
            Transform extensionTransform = joinedPlatformExtension.transform;
            float extensionLeft = baseTransform.InverseTransformPoint(extensionTransform.TransformPoint(joinedPlatformExtension.offset - halfWidth)).x;
            float extensionRight = baseTransform.InverseTransformPoint(extensionTransform.TransformPoint(joinedPlatformExtension.offset + halfWidth)).x;
            float left = Mathf.Min(baseOffset.x - baseSize.x * .5f, extensionLeft);
            float right = Mathf.Max(baseOffset.x + baseSize.x * .5f, extensionRight);
            joinedSize = new Vector2(right - left, baseSize.y);
            joinedOffset = new Vector2((left + right) * .5f, baseOffset.y);
        }

        public override void OnNetworkSpawn()
        {
            display.OnValueChanged += OnDisplayChanged;
            operatorSlot.OnValueChanged += OnOperatorChanged;
            ApplyLayout();
        }

        public override void OnNetworkDespawn()
        {
            display.OnValueChanged -= OnDisplayChanged;
            operatorSlot.OnValueChanged -= OnOperatorChanged;
            base.OnNetworkDespawn();
        }

        private void OnOperatorChanged(int previous, int current) => DistributionChanged?.Invoke();

        void IStageRules.ResetForAttempt()
        {
            passedShutters.Clear();
            previousX = body.position.x;
            lastFailure = null;
            display.Value = new Display { Phase = LabPhase.Red };
        }

        bool IStageRoleRules.NeedsSelection => OperatorSlot < 0;

        void IStageRoleRules.ResetSelection() => operatorSlot.Value = -1;

        bool IStageRoleRules.TrySelect(int slot)
        {
            if (OperatorSlot >= 0) return false;
            operatorSlot.Value = slot;
            permissions.PlayApprovedEffect(SoundIds.Button);
            return true;
        }

        bool IStageRoleRules.TryHandleSpacePress(int slot)
        {
            if (slot != OperatorSlot) return false;
            SwitchPhase();
            return true;
        }

        int IStagePermissionDistribution.GetCapacity(int playerCount, int slot)
        {
            if (playerCount < 2 || playerCount > 4 || slot < 0 || slot >= playerCount) return 0;
            int selected = OperatorSlot;
            if (selected < 0 || selected >= playerCount) return JumpPermissionManager.GetStartingCapacity(playerCount, slot);
            if (slot == selected) return 0;

            // 색 전환 슬롯을 건너뛰고 나머지 참가자에게 팀 권한을 순서대로 나눕니다.
            int jumperCount = playerCount - 1;
            int index = slot > selected ? slot - 1 : slot;
            int capacity = JumpPermissionManager.TeamJumpCapacity;
            return capacity / jumperCount + (index < capacity % jumperCount ? 1 : 0);
        }

        JumpPlayerColor IStagePermissionDistribution.GetRecoveryRecipient(JumpPlayerColor recipient)
        {
            if ((int)recipient != OperatorSlot) return recipient;
            return OperatorSlot == 0 ? JumpPlayerColor.Blue : JumpPlayerColor.Red;
        }

        string IStageRules.GetStatus(LabGamePhase phase, int localSlot) => phase switch
        {
            LabGamePhase.WaitingForStageSetup => "Press Space if you will switch red and blue.",
            LabGamePhase.Playing when localSlot >= 0 && localSlot == OperatorSlot => "Press Space to switch the phase.",
            LabGamePhase.Retrying => lastFailure,
            _ => null
        };

        private void SwitchPhase()
        {
            if (!IsSpawned || !IsServer || !character.GameplayEnabled) return;
            var next = display.Value;
            next.Phase = NextPhase;

            // 닫히는 면 앞에 캐릭터를 두면 공용 벽 충돌이 방향을 바꿉니다.
            Bounds player = bodyCollider.bounds;
            for (int i = 0; i < pieces.Length; i++)
            {
                Piece piece = pieces[i];
                if (piece.Kind != LabPieceKind.Shutter || !IsInFloorRange(piece, next.Floor)
                    || piece.Color != next.Phase || !player.Intersects(pieceBounds[i])) continue;
                Bounds shutter = pieceBounds[i];
                Vector2 position = body.position;
                position.x += movement.IsMovingRight
                    ? shutter.min.x - player.max.x + .001f
                    : shutter.max.x - player.min.x - .001f;
                body.position = position;
                previousX = position.x;
                break;
            }
            display.Value = next;
            permissions.PlayApprovedActionSound(OperatorSlot, "ShutterOperator", actualJump: false);
        }

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || !character.GameplayEnabled) return;

            var state = display.Value;
            Bounds player = bodyCollider.bounds;
            RecordShutterPasses(state.Floor, player);
            bool grounded = jump.IsGrounded();
            if (grounded && !TryChangeFloor(ref state)) return;

            bool fellBelowStage = HasFallenBelowStage(player);
            previousX = player.center.x;
            if (fellBelowStage)
            {
                Fail("Missed the landing. Retrying...", SoundIds.Fall);
                return;
            }
            if (state.Floor == floorStarts.Length - 1 && grounded && Mathf.Abs(player.min.y - exit.position.y) < .12f
                && player.center.x <= exit.position.x)
            {
                if (HasPassedFloor(state.Floor)) character.TryClearStage();
                else Fail("Pass all shutters before taking the stairs or exit. Retrying...");
                return;
            }

            state.FacingRight = movement.IsMovingRight;
            state.Motion = grounded ? ChickMotion.Running : body.linearVelocity.y > 0f ? ChickMotion.Rising : ChickMotion.Falling;
            if (!state.Equals(display.Value)) display.Value = state;
        }

        private bool HasFallenBelowStage(Bounds player)
        {
            // 2·3층의 발판을 놓쳐도 1층 아래로 떨어지기 전까지는 계속 진행합니다.
            float lowest = floorStarts[0].position.y;
            float left = Mathf.Min(player.min.x, previousX - player.extents.x);
            float right = Mathf.Max(player.max.x, previousX + player.extents.x);
            for (int i = 0; i < pieces.Length; i++)
            {
                if (pieces[i].Floor != 0 || pieces[i].Kind != LabPieceKind.Platform) continue;
                Bounds platform = pieceBounds[i];
                if (right > platform.min.x && left < platform.max.x)
                    lowest = Mathf.Min(lowest, platform.max.y);
            }

            return player.min.y < lowest - 1.12f;
        }

        private bool TryChangeFloor(ref Display state)
        {
            int count = body.GetContacts(contacts);
            for (int i = 0; i < count; i++)
            {
                var contact = contacts[i];
                Collider2D other = contact.collider == bodyCollider ? contact.otherCollider : contact.collider;
                if (contact.normal.y <= .5f || !piecesByCollider.TryGetValue(other, out Piece piece)
                    || piece.Kind != LabPieceKind.Platform || piece.Floor == state.Floor) continue;

                // 하층 발판에 착지하면 그 층에서 이어서 진행합니다.
                if (piece.Floor < state.Floor || (piece.Entry && HasPassedFloor(state.Floor)))
                {
                    state.Floor = (byte)piece.Floor;
                    return true;
                }
                Fail("Pass all shutters before taking the stairs or exit. Retrying...");
                return false;
            }
            return true;
        }

        private void RecordShutterPasses(int floor, Bounds player)
        {
            // 열린 셔터를 캐릭터 전체가 층 진행 방향으로 통과해야 인정합니다.
            bool right = floor == 1;
            for (int i = 0; i < pieces.Length; i++)
            {
                Piece piece = pieces[i];
                Bounds shutter = pieceBounds[i];
                if (piece.Floor != floor || piece.Kind != LabPieceKind.Shutter || piece.Collider.enabled
                    || player.max.y <= shutter.min.y || player.min.y >= shutter.max.y) continue;
                if (right ? previousX - player.extents.x <= shutter.max.x && player.min.x > shutter.max.x
                    : previousX + player.extents.x >= shutter.min.x && player.max.x < shutter.min.x)
                    passedShutters.Add(piece.Collider);
            }
        }

        private bool HasPassedFloor(int floor)
        {
            foreach (var piece in pieces)
                if (piece.Floor == floor && piece.Kind == LabPieceKind.Shutter && !passedShutters.Contains(piece.Collider))
                    return false;
            return true;
        }

        private void OnTriggerEnter2D(Collider2D other) => CheckSpike(other);
        private void OnTriggerStay2D(Collider2D other) => CheckSpike(other);

        private void CheckSpike(Collider2D other)
        {
            if (!IsSpawned || !IsServer || !character.GameplayEnabled || !other.enabled
                || !piecesByCollider.TryGetValue(other, out Piece piece) || piece.Kind != LabPieceKind.Spike) return;

            Bounds player = bodyCollider.bounds;
            Bounds spike = other.bounds;
            if (player.max.x - .12f > spike.min.x && player.min.x + .12f < spike.max.x)
                Fail("Spike contact. Retrying...", SoundIds.Hit);
        }

        private void Fail(string reason, string causeSound = null)
        {
            lastFailure = reason;
            character.TryFailStage(causeSound);
        }

        private void LateUpdate()
        {
            if (!chick) return;
            var state = display.Value;
            chick.flipX = !state.FacingRight;
            if (character.GameplayEnabled && state.Motion == ChickMotion.Running && chickRun.Length > 0)
            {
                runTime += Time.deltaTime;
                chick.sprite = chickRun[(int)(runTime * 10f) % chickRun.Length];
                return;
            }

            runTime = 0f;
            chick.sprite = !character.GameplayEnabled || state.Motion == ChickMotion.Running ? chickIdle
                : state.Motion == ChickMotion.Rising ? chickRise : chickFall;
        }

        private void OnDisplayChanged(Display previous, Display current)
        {
            if (previous.Phase != current.Phase || previous.Floor != current.Floor) ApplyLayout();
        }

        private static bool IsInFloorRange(Piece piece, int floor) =>
            piece.Floor <= floor || (piece.Floor == floor + 1 && piece.Kind != LabPieceKind.Spike);

        private void ApplyLayout()
        {
            var state = display.Value;
            bool hasPlatformJoin = joinedPlatformBase && joinedPlatformExtension;
            bool useJoinedPlatform = false;
            for (int i = 0; i < pieces.Length; i++)
            {
                Piece piece = pieces[i];
                bool active = piece.Color == LabPhase.Neutral || piece.Color == state.Phase;
                bool inRange = IsInFloorRange(piece, state.Floor);
                bool joinsBase = hasPlatformJoin && piece.Collider == joinedPlatformExtension;
                piece.Collider.enabled = active && inRange && !joinsBase;
                if (joinsBase) useJoinedPlatform = active && inRange;
                if (piece.Color == LabPhase.Neutral) continue;
                Color tint = active ? Color.white : piece.Color == LabPhase.Red ? redGhost : blueGhost;
                foreach (var renderer in pieceRenderers[i]) renderer.color = tint;
            }

            if (!hasPlatformJoin) return;
            // 파란 발판이 켜진 동안 한 면으로 받쳐 내부 모서리가 벽으로 잡히지 않게 합니다.
            joinedPlatformBase.size = useJoinedPlatform ? joinedSize : baseSize;
            joinedPlatformBase.offset = useJoinedPlatform ? joinedOffset : baseOffset;
        }
    }
}
