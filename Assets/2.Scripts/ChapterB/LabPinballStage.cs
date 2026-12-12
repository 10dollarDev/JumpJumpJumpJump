using System;
using JumpJumpJumpJump.Networking;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.InputSystem;

namespace JumpJumpJumpJump.ChapterB
{
    [RequireComponent(typeof(LabCharacterNetworkController), typeof(CircleCollider2D))]
    public sealed class LabPinballStage : NetworkBehaviour, IStageRules, IStagePermissionAction
    {
        [Serializable]
        public struct Flipper
        {
            public Rigidbody2D Body;
            public SpriteRenderer Ink;
            public float RestAngle, StrikeAngle, StrikeSpeed;
            public int Color;
            public bool UsePlayerSlot;
        }

        [Serializable]
        public struct Mover
        {
            public Rigidbody2D Body;
            public Vector2 Origin;
            public float Travel, TravelY, Period, Phase;
        }

        [Serializable]
        public struct Rebound
        {
            public Collider2D Collider;
            [Min(0f)] public float OutwardSpeed, ImpactGain, MaxImpactBoost;
            public Vector2 Kick;
        }

        [Serializable]
        public struct Transfer
        {
            public CircleCollider2D Intake, ReverseIntake;
            public Transform[] Route;
            public Vector2 ExitVelocity, ReverseExitVelocity;
            [Min(.1f)] public float Duration;
            public bool RequireForwardEntry;
            public PolygonCollider2D Body;
        }

        [Serializable]
        public struct SwingGate
        {
            public BoxCollider2D Surface;
            public Transform Hinge;
            public float OpenAngle;
        }

        private enum Mode : byte { Seated, Charging, Flying, Ramp, Pulling, Walking, Cleared }

        private struct StageView : INetworkSerializable, IEquatable<StageView>
        {
            public float Elapsed, ChargeStarted;
            public byte HeldFlippers;
            public uint OpenGates;
            public double ServerTime;
            public Mode Motion;
            public bool FacingLeft;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Elapsed);
                serializer.SerializeValue(ref ChargeStarted);
                serializer.SerializeValue(ref HeldFlippers);
                serializer.SerializeValue(ref OpenGates);
                serializer.SerializeValue(ref ServerTime);
                serializer.SerializeValue(ref Motion);
                serializer.SerializeValue(ref FacingLeft);
            }

            public bool Equals(StageView other) => Elapsed == other.Elapsed
                && ChargeStarted == other.ChargeStarted
                && HeldFlippers == other.HeldFlippers && OpenGates == other.OpenGates
                && ServerTime == other.ServerTime && Motion == other.Motion && FacingLeft == other.FacingLeft;
        }

        private static readonly Color[] Colors =
        {
            new(.94f, .26f, .38f), new(.20f, .60f, .96f), new(1f, .80f, .33f), new(.23f, .79f, .56f)
        };
        private static readonly string[] ColorNames = { "Red", "Blue", "Yellow", "Green" };
        private const float ChargeDuration = 1.15f, SameIntakeDelay = .65f;
        private const float SpringAimHalfPeriod = .9f, SpringMaxAimAngle = 32f;
        private const float MaxReleaseLag = .35f;
        private const float LauncherPullRange = .75f;

        [SerializeField] private Flipper[] flippers;
        [SerializeField] private Mover[] movers;
        [SerializeField] private Rebound[] rebounds;
        [SerializeField] private Transfer[] transfers = Array.Empty<Transfer>();
        [SerializeField] private SwingGate[] swingGates = Array.Empty<SwingGate>();
        [SerializeField] private BoxCollider2D[] accelerators = Array.Empty<BoxCollider2D>();
        [SerializeField] private Collider2D springCatch, springPlate, returnFloor, drain;
        [SerializeField] private Transform springSeat, springCoil, exitHall, exitDoor, drainCenter;
        [SerializeField] private Transform springAim;
        [SerializeField] private SpriteRenderer chick;
        [SerializeField] private Sprite idle, airborne;
        [SerializeField] private Sprite[] runFrames;
        [SerializeField, Range(2, 4)] private int editorPlayerCount = 2;
        [SerializeField, Min(0f)] private float gravityScale = 2.61f;
        [SerializeField, Min(0f)] private float lowLaunchSpeed = 36f, highLaunchSpeed = 68f;

        private readonly NetworkVariable<StageView> published = new();
        private readonly NetworkVariable<uint> inputRound = new();
        private readonly bool[] held = new bool[4], locallyHeld = new bool[4];
        private LabCharacterNetworkController character;
        private PlayerMove movement;
        private RoomConnection room;
        private NetworkTransform networkTransform;
        private Rigidbody2D ball;
        private CircleCollider2D ballShape;
        private RigidbodyConstraints2D flightConstraints;
        private StageView state;
        private float[] reboundAt, gateOpenUntil;
        private double latestSpringPress;
        private bool editorPreview, wasRunning, reverseRamp, passingSpringPlate;
        private bool menuPaused;
        private float pathStarted, nextPublish, savedRotationLimit, sameIntakeReadyAt;
        private int activeTransfer = -1;
        private Vector2 pathOrigin, pausedVelocity, previousFlightPosition, preStepFlightVelocity;
        private int paintedPlayerCount = -1;
        private Vector3 coilScale, coilPosition;

        private double StageClock => room ? room.GetStageTime(NetworkManager.ServerTime.Time) : NetworkManager.ServerTime.Time;
        private bool IsAuthority => editorPreview || (IsSpawned && IsServer);
        private bool Running => editorPreview || character.GameplayEnabled;
        private int PlayerCount => editorPreview ? editorPlayerCount : (room != null ? room.Players.Count : 2);

        bool IStagePermissionAction.CanUsePermission => false;
        bool IStagePermissionAction.AllowMultipleUsesPerFrame => false;
        bool IStagePermissionAction.TryUsePermission(int slot) => false;

        private void Awake()
        {
            character = GetComponent<LabCharacterNetworkController>();
            movement = GetComponent<PlayerMove>();
            networkTransform = GetComponent<NetworkTransform>();
            ball = GetComponent<Rigidbody2D>();
            ballShape = GetComponent<CircleCollider2D>();
            flightConstraints = ball.constraints;
            SeatBall();
            reboundAt = new float[rebounds.Length];
            gateOpenUntil = new float[swingGates.Length];
            coilScale = springCoil.localScale;
            coilPosition = springCoil.localPosition;
        }

        private void OnEnable()
        {
            // 이 씬에서만 플리퍼의 실제 회전 속도를 허용하고 이탈할 때 프로젝트 값을 되돌립니다.
            savedRotationLimit = Physics2D.maxRotationSpeed;
            Physics2D.maxRotationSpeed = Mathf.Max(savedRotationLimit, 920f);
        }

        private void OnDisable() => Physics2D.maxRotationSpeed = savedRotationLimit;

        private void Start()
        {
#if UNITY_EDITOR
            if (!IsSpawned && (Unity.Netcode.NetworkManager.Singleton == null
                || !Unity.Netcode.NetworkManager.Singleton.IsListening))
            {
                editorPreview = true;
                ball.bodyType = RigidbodyType2D.Dynamic;
                ball.simulated = true;
                ResetAttempt();
            }
#endif
        }

        public override void OnNetworkSpawn()
        {
            room = NetworkManager.GetComponent<RoomConnection>();
            if (room) room.Changed += OnRoomChanged;
            inputRound.OnValueChanged += OnRoundChanged;
        }

        public override void OnNetworkDespawn()
        {
            if (room) room.Changed -= OnRoomChanged;
            menuPaused = false;
            inputRound.OnValueChanged -= OnRoundChanged;
            base.OnNetworkDespawn();
        }

        private void OnRoundChanged(uint previous, uint current) => Array.Clear(locallyHeld, 0, locallyHeld.Length);

        private void OnRoomChanged()
        {
            bool paused = room.IsMenuPaused;
            if (paused == menuPaused) return;
            menuPaused = paused;
            if (!paused) return;

            // 메뉴 중 떼어진 키가 재개 후에도 스프링이나 플리퍼에 남지 않도록 합니다.
            Array.Clear(locallyHeld, 0, locallyHeld.Length);
            if (IsServer) ReleaseControls();
        }

        void IStageRules.ResetForAttempt() => ResetAttempt();

        private void ResetAttempt()
        {
            state = default;
            activeTransfer = -1;
            sameIntakeReadyAt = 0f;
            Array.Clear(held, 0, held.Length);
            Array.Clear(locallyHeld, 0, locallyHeld.Length);
            Array.Fill(reboundAt, -1f);
            Array.Clear(gateOpenUntil, 0, gateOpenUntil.Length);
            pausedVelocity = Vector2.zero;
            wasRunning = false;
            nextPublish = 0f;
            SeatBall();
            foreach (Flipper flipper in flippers) flipper.Body.rotation = flipper.RestAngle;
            foreach (Mover mover in movers) mover.Body.position = MoverPosition(mover, 0f);
            if (IsSpawned && IsServer)
            {
                inputRound.Value++;
                Publish();
            }
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (!Running || keyboard == null || !Application.isFocused) return;

            if (editorPreview)
            {
                if (keyboard.rKey.wasPressedThisFrame) ResetAttempt();
                ReadKey(0, keyboard.spaceKey.wasPressedThisFrame, keyboard.spaceKey.wasReleasedThisFrame);
                ReadKey(1, keyboard.aKey.wasPressedThisFrame, keyboard.aKey.wasReleasedThisFrame);
                ReadKey(2, keyboard.sKey.wasPressedThisFrame, keyboard.sKey.wasReleasedThisFrame);
                ReadKey(3, keyboard.dKey.wasPressedThisFrame, keyboard.dKey.wasReleasedThisFrame);
            }
            else if (IsSpawned && character.LocalPlayerSlot >= 0)
            {
                ReadKey(character.LocalPlayerSlot, keyboard.spaceKey.wasPressedThisFrame,
                    keyboard.spaceKey.wasReleasedThisFrame);
            }
        }

        private void ReadKey(int slot, bool pressed, bool released)
        {
            if (slot >= PlayerCount || slot >= held.Length) return;
            if (pressed && !locallyHeld[slot])
            {
                locallyHeld[slot] = true;
                SendInput(slot, true);
            }
            if (!released || !locallyHeld[slot]) return;
            locallyHeld[slot] = false;
            SendInput(slot, false);
        }

        private void OnApplicationFocus(bool focused)
        {
            if (focused) return;
            for (int slot = 0; slot < locallyHeld.Length; slot++)
            {
                if (!locallyHeld[slot]) continue;
                locallyHeld[slot] = false;
                if (Running) SendInput(slot, false, true);
            }
        }

        private void SendInput(int slot, bool pressed, bool cancelled = false)
        {
            if (editorPreview) HandleInput(slot, pressed, cancelled);
            else if (IsSpawned && NetworkManager.IsConnectedClient)
            {
                StageView view = published.Value;
                float releaseElapsed = !IsAuthority && !pressed && !cancelled && slot == 0 && view.Motion == Mode.Charging
                    ? ViewTime(view) : float.NaN;
                PinballInputRpc(inputRound.Value, pressed, cancelled, releaseElapsed);
            }
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void PinballInputRpc(uint round, bool pressed, bool cancelled, float releaseElapsed, RpcParams rpcParams = default)
        {
            if (!IsServer || !Running || room == null || !room.IsGameReady || round != inputRound.Value) return;
            for (int slot = 0; slot < PlayerCount && slot < held.Length; slot++)
            {
                if (room.Players[slot].ClientId != rpcParams.Receive.SenderClientId) continue;
                HandleInput(slot, pressed, cancelled, releaseElapsed);
                return;
            }
        }

        private void HandleInput(int slot, bool pressed, bool cancelled, float releaseElapsed = float.NaN)
        {
            if (!Running || slot < 0 || slot >= PlayerCount || held[slot] == pressed) return;
            held[slot] = pressed;
            if (!pressed)
            {
                if (slot == 0 && state.Motion == Mode.Charging)
                {
                    if (cancelled) SeatBall();
                    else LaunchSpring(releaseElapsed);
                }
                state.HeldFlippers &= (byte)~(1 << slot);
                Publish();
                return;
            }

            if (slot == 0 && state.Motion == Mode.Seated)
            {
                state.Motion = Mode.Charging;
                state.ChargeStarted = state.Elapsed;
                latestSpringPress = Time.timeAsDouble;
            }
            else if (state.Motion < Mode.Pulling)
            {
                state.HeldFlippers |= (byte)(1 << slot);
            }
            Publish();
        }

        private void FixedUpdate()
        {
            if (!IsAuthority || !Running)
            {
                if (IsAuthority && wasRunning) Pause();
                if (IsSpawned && !IsServer) MoveDevices(published.Value, ViewTime(published.Value));
                return;
            }

            ResumeSimulation();
            state.Elapsed += Time.fixedDeltaTime;
            MoveDevices(state, state.Elapsed);
            switch (state.Motion)
            {
                case Mode.Seated:
                    ball.position = springSeat.position;
                    break;
                case Mode.Charging:
                    ball.position = (Vector2)springSeat.position - Vector2.up * (.56f * Charge(state, state.Elapsed));
                    if (Time.timeAsDouble - latestSpringPress > 12)
                    {
                        held[0] = false;
                        SeatBall();
                        Publish();
                    }
                    break;
                case Mode.Flying:
                    RestoreSpringContact();
                    Vector2 from = previousFlightPosition;
                    previousFlightPosition = ball.position;
                    if (CrossedSpringOpening(from))
                    {
                        ReturnToSpring();
                        break;
                    }
                    ApplyAccelerators(from);
                    if (TryEnterTransfer(from)) break;
                    RollOffLauncherBodies();
                    if (Mathf.Abs(ball.linearVelocity.x) > .25f) state.FacingLeft = ball.linearVelocity.x < 0f;
                    break;
                case Mode.Ramp:
                    StepRamp();
                    break;
                case Mode.Pulling:
                case Mode.Walking:
                    StepExit();
                    break;
            }
            uint previouslyOpen = state.OpenGates;
            state.OpenGates = state.Motion == Mode.Flying ? TrackOpenGates(previouslyOpen) : 0u;
            preStepFlightVelocity = ball.linearVelocity;
            if (IsSpawned && (state.Elapsed >= nextPublish || state.OpenGates != previouslyOpen)) Publish();
        }

        private void ResumeSimulation()
        {
            if (wasRunning) return;
            // 비활성 컴포넌트에도 충돌 콜백이 오므로 이 씬에서는 공용 자동 이동의 내부 상태도 잠급니다.
            movement.SetGameplayEnabled(false);
            ball.simulated = true;
            if (state.Motion == Mode.Flying)
            {
                previousFlightPosition = ball.position;
                ball.linearVelocity = pausedVelocity;
            }
            wasRunning = true;
        }

        private void Pause()
        {
            wasRunning = false;
            pausedVelocity = ball.linearVelocity;
            ball.simulated = false;
            ReleaseControls();
        }

        private void ReleaseControls()
        {
            Array.Clear(held, 0, held.Length);
            state.HeldFlippers = 0;
            if (state.Motion == Mode.Charging) SeatBall();
            if (IsSpawned)
            {
                inputRound.Value++;
                Publish();
            }
        }

        private void Publish()
        {
            if (!IsSpawned || !IsServer) return;
            nextPublish = state.Elapsed + .08f;
            state.ServerTime = StageClock;
            published.Value = state;
        }

        private float ViewTime(StageView view) => IsAuthority || !Running ? view.Elapsed
            : view.Elapsed + Mathf.Clamp((float)(StageClock - view.ServerTime), 0f, .12f);

        private static Vector2 MoverPosition(Mover mover, float time) => mover.Origin
            + new Vector2(mover.Travel, mover.TravelY) * Mathf.Sin(2f * Mathf.PI * (time / mover.Period + mover.Phase));

        private int OwnerSlot(Flipper flipper)
        {
            if (flipper.UsePlayerSlot) return flipper.Color;
            int count = PlayerCount;
            if (count < 4 && flipper.Color == 3) return 0;
            return count == 2 && flipper.Color == 2 ? 1 : flipper.Color;
        }

        private void MoveDevices(StageView view, float elapsed)
        {
            foreach (Mover mover in movers) mover.Body.MovePosition(MoverPosition(mover, elapsed));
            foreach (Flipper flipper in flippers)
            {
                // 입력은 축의 각도만 바꿉니다. 접점 속도와 반발은 Rigidbody2D가 계산합니다.
                bool striking = (view.HeldFlippers & (1 << OwnerSlot(flipper))) != 0;
                float target = striking ? flipper.StrikeAngle : flipper.RestAngle;
                float motorSpeed = striking ? flipper.StrikeSpeed : 440f;
                flipper.Body.MoveRotation(Mathf.MoveTowardsAngle(flipper.Body.rotation, target,
                    motorSpeed * Time.fixedDeltaTime));
            }
        }

        private uint TrackOpenGates(uint previous)
        {
            uint opened = 0;
            float radius = ballShape.bounds.extents.x;
            for (int i = 0; i < swingGates.Length; i++)
            {
                BoxCollider2D surface = swingGates[i].Surface;
                Vector2 local = (Vector2)surface.transform.InverseTransformPoint(ball.position) - surface.offset;
                float motion = Vector2.Dot(ball.linearVelocity, surface.transform.up);
                float halfThickness = surface.size.y * .5f;
                bool approachingFromBelow = local.y < -halfThickness && motion > .1f;
                uint gateBit = 1u << i;
                bool stillPassing = (previous & gateBit) != 0 && motion >= -.1f;
                if ((approachingFromBelow || stillPassing) &&
                    Mathf.Abs(local.x) <= surface.size.x * .5f + radius &&
                    Mathf.Abs(local.y) <= halfThickness + radius + .6f)
                    gateOpenUntil[i] = state.Elapsed + .12f;
                if (state.Elapsed < gateOpenUntil[i])
                    opened |= gateBit;
            }
            return opened;
        }

        private void ApplyAccelerators(Vector2 from)
        {
            Vector2 to = ball.position;
            Vector2 velocity = ball.linearVelocity;
            float rise = to.y - from.y;
            if (rise <= 0f || velocity.y <= 0f) return;
            float speed = velocity.magnitude;
            float acceleratedSpeed = Mathf.Min(90f, speed * 1.45f + 5f);
            if (acceleratedSpeed <= speed) return;

            // 빠르게 지나가도 가속판의 중앙선을 아래에서 위로 지난 지점을 확인합니다.
            foreach (BoxCollider2D accelerator in accelerators)
            {
                if (!accelerator || !accelerator.isActiveAndEnabled) continue;
                Bounds area = accelerator.bounds;
                if (from.y >= area.center.y || to.y < area.center.y) continue;
                float xAtCrossing = Mathf.Lerp(from.x, to.x, (area.center.y - from.y) / rise);
                if (Mathf.Abs(xAtCrossing - area.center.x) > area.extents.x) continue;
                ball.linearVelocity = velocity * (acceleratedSpeed / speed);
                return;
            }
        }

        private void RollOffLauncherBodies()
        {
            if (ball.linearVelocity.sqrMagnitude > .16f) return;
            Vector2 position = ball.position;
            // 발사기 몸체 위에서 멈췄을 때만 가까운 가장자리로 살짝 굴려 줍니다.
            foreach (Transfer transfer in transfers)
            {
                PolygonCollider2D body = transfer.Body;
                if (!body || !ballShape.IsTouching(body)) continue;
                Vector2 center = body.bounds.center;
                if (position.y <= center.y) continue;
                ball.linearVelocity = new Vector2(Mathf.Sign(position.x - center.x) * 1.8f, ball.linearVelocity.y);
                return;
            }
        }

        private void SeatBall()
        {
            state.Motion = Mode.Seated;
            StopBall(springSeat.position);
        }

        private void ReturnToSpring()
        {
            SeatBall();
            if (IsSpawned && IsServer)
            {
                Vector3 seat = springSeat.position;
                seat.z = transform.position.z;
                networkTransform.Teleport(seat, transform.rotation, transform.localScale);
            }
            Publish();
        }

        private bool CrossedSpringOpening(Vector2 from)
        {
            Vector2 to = ball.position;
            float seatY = springSeat.position.y;
            if (to.y > seatY) return false;

            // 바닥 표면 아래까지 넘어간 경우에도 다음 물리 틱에는 스프링으로 복귀시킵니다.
            float floorY = returnFloor.bounds.max.y;
            if (to.y < floorY) return true;
            if (to.y > from.y || (to.y == from.y && ball.linearVelocity.y > .15f)) return false;

            // 고속 낙하가 얇은 트리거를 한 틱에 건너뛰어도 스프링 높이를 지났는지 검사합니다.
            Bounds opening = springCatch.bounds;
            float xAtSeat = from.y > seatY
                ? Mathf.Lerp(from.x, to.x, (from.y - seatY) / (from.y - to.y))
                : to.x;
            return Mathf.Abs(xAtSeat - opening.center.x) <= opening.extents.x + ballShape.bounds.extents.x;
        }

        private void StopBall(Vector2 position)
        {
            ballShape.enabled = false;
            ball.gravityScale = 0f;
            ball.linearVelocity = Vector2.zero;
            ball.angularVelocity = 0f;
            ball.constraints = RigidbodyConstraints2D.FreezeAll;
            ball.position = position;
        }

        private static float Charge(StageView view, float elapsed)
            => Mathf.Clamp01((elapsed - view.ChargeStarted) / ChargeDuration);

        private static float SpringAimAngle(StageView view, float elapsed)
        {
            // 발사에 쓰는 시간과 조준 표시 시간을 같은 충전 시작점에서 계산합니다.
            float sweep = Mathf.PingPong(Mathf.Max(0f, elapsed - view.ChargeStarted) / SpringAimHalfPeriod, 1f);
            return Mathf.Lerp(-SpringMaxAimAngle, SpringMaxAimAngle, sweep);
        }

        private void LaunchSpring(float releaseElapsed)
        {
            // 원격 조작자가 본 방향을 우선 사용하되 현재 충전의 유효 시간 안에서만 허용합니다.
            float now = state.Elapsed;
            float firstAllowed = Mathf.Max(state.ChargeStarted, now - MaxReleaseLag);
            float elapsed = releaseElapsed >= firstAllowed && releaseElapsed <= now + Time.fixedDeltaTime
                ? releaseElapsed : now;
            float charge = Charge(state, elapsed);
            float angle = SpringAimAngle(state, elapsed) * Mathf.Deg2Rad;
            var direction = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
            BeginFlight(direction * Mathf.Lerp(lowLaunchSpeed, highLaunchSpeed, charge), true);
        }

        private void BeginFlight(Vector2 velocity, bool fromSpring = false)
        {
            ResumeSimulation();
            state.Motion = Mode.Flying;
            previousFlightPosition = ball.position;
            ball.constraints = flightConstraints;
            ballShape.enabled = true;
            ball.gravityScale = gravityScale;
            passingSpringPlate = fromSpring;
            Physics2D.IgnoreCollision(ballShape, springPlate, fromSpring);
            preStepFlightVelocity = velocity;
            ball.linearVelocity = velocity;
            ball.WakeUp();
        }

        private void RestoreSpringContact()
        {
            if (!passingSpringPlate || (ball.position.y < springSeat.position.y + .12f && ball.linearVelocity.y > 0f)) return;
            // 튀어 오를 때만 상판을 통과시키고 상판을 벗어나면 다시 충돌을 받게 합니다.
            Physics2D.IgnoreCollision(ballShape, springPlate, false);
            passingSpringPlate = false;
        }

        private void OnTriggerEnter2D(Collider2D other) => HandleTrigger(other);
        private void OnTriggerStay2D(Collider2D other) => HandleTrigger(other);

        private void HandleTrigger(Collider2D other)
        {
            if (!IsAuthority || !Running || state.Motion != Mode.Flying) return;
            if (other == springCatch && ball.linearVelocity.y <= .15f)
            {
                ReturnToSpring();
            }
            else if (other == drain && ball.linearVelocity.y >= -1.4f)
            {
                pathStarted = state.Elapsed;
                pathOrigin = ball.position;
                state.HeldFlippers = 0;
                state.Motion = Mode.Pulling;
                StopBall(ball.position);
                Publish();
            }
        }

        private bool TryEnterTransfer(Vector2 from)
        {
            Vector2 to = ball.position;
            float radius = ballShape.bounds.extents.x;
            for (int i = 0; i < transfers.Length; i++)
            {
                if (i == activeTransfer && state.Elapsed < sameIntakeReadyAt) continue;
                Transfer transfer = transfers[i];
                bool atStart = transfer.RequireForwardEntry
                    ? TryEnterLauncher(transfer, from, to, radius)
                    : CrossedTubeMouth(transfer.Intake, from, to, radius, 1f);
                bool atEnd = CrossedTubeMouth(transfer.ReverseIntake, from, to, radius, -1f);
                if (!atStart && !atEnd) continue;
                activeTransfer = i;
                reverseRamp = atEnd;
                pathStarted = state.Elapsed;
                pathOrigin = to;
                state.Motion = Mode.Ramp;
                StopBall(to);
                Publish();
                return true;
            }
            return false;
        }

        private bool TryEnterLauncher(Transfer transfer, Vector2 from, Vector2 to, float ballRadius)
        {
            CircleCollider2D intake = transfer.Intake;
            if (!intake || !intake.isActiveAndEnabled) return false;
            Bounds mouth = intake.bounds;
            Vector2 center = mouth.center;
            float vertical = Mathf.Sign(transfer.ExitVelocity.y);
            // 위로 쏘는 발사기는 아래에서, 아래로 쏘는 발사기는 위에서 받습니다.
            if (ball.linearVelocity.y * vertical <= .25f || (from.y - center.y) * vertical > .1f) return false;
            if (CrossedIntake(intake, from, to, ballRadius)) return true;

            Vector2 towardMouth = center - to;
            float edgeDistance = towardMouth.magnitude - mouth.extents.x - ballRadius;
            if (edgeDistance < LauncherPullRange)
            {
                float strength = 1f - Mathf.Clamp01(edgeDistance / LauncherPullRange);
                ball.AddForce(towardMouth.normalized * (42f * strength * ball.mass));
            }
            return false;
        }

        private static bool CrossedTubeMouth(CircleCollider2D intake, Vector2 from, Vector2 to, float ballRadius, float inward)
        {
            if (!intake || !intake.isActiveAndEnabled) return false;
            Bounds mouth = intake.bounds;
            float fromDepth = (from.y - mouth.center.y) * inward;
            float toDepth = (to.y - mouth.center.y) * inward;
            float advance = toDepth - fromDepth;
            float reach = ballRadius + .14f;
            if (advance <= 0f || fromDepth >= 0f || toDepth < -reach) return false;

            // 바깥에서 입구 폭 안으로 다가오는 구간만 검사해 옆 벽을 통과한 경우를 제외합니다.
            float start = Mathf.Lerp(from.x, to.x, (-reach - fromDepth) / advance);
            float end = Mathf.Lerp(from.x, to.x, -fromDepth / advance);
            return Mathf.Min(start, end) <= mouth.max.x && Mathf.Max(start, end) >= mouth.min.x;
        }

        private static bool CrossedIntake(CircleCollider2D intake, Vector2 from, Vector2 to, float ballRadius)
        {
            if (!intake || !intake.isActiveAndEnabled) return false;
            Bounds mouth = intake.bounds;
            Vector2 difference = to - from;
            Vector2 center = mouth.center;
            float t = difference.sqrMagnitude > .00001f
                ? Mathf.Clamp01(Vector2.Dot(center - from, difference) / difference.sqrMagnitude) : 0f;
            float radius = mouth.extents.x + ballRadius;
            return (center - (from + difference * t)).sqrMagnitude <= radius * radius;
        }

        private void OnCollisionEnter2D(Collision2D collision)
        {
            if (!IsAuthority || !Running || state.Motion != Mode.Flying || collision.contactCount == 0) return;
            // 상판 접촉으로 스프링을 받치고, 경사판 아래에 떨어져도 재발사 위치로 돌아옵니다.
            if (collision.collider == springPlate || collision.collider == returnFloor)
            {
                ReturnToSpring();
                return;
            }

            for (int i = 0; i < rebounds.Length; i++)
            {
                Rebound rebound = rebounds[i];
                if (collision.collider != rebound.Collider || state.Elapsed < reboundAt[i] + .30f) continue;
                ContactPoint2D contact = collision.GetContact(0);
                Vector2 normal = contact.normal;
                if (Vector2.Dot(ball.position - contact.point, normal) < 0f) normal = -normal;
                var otherBody = rebound.Collider.attachedRigidbody;
                Vector2 deviceVelocity = otherBody ? otherBody.GetPointVelocity(contact.point) : Vector2.zero;
                float approachSpeed = Mathf.Max(0f, -Vector2.Dot(preStepFlightVelocity - deviceVelocity, normal));
                float boost = Mathf.Min(rebound.MaxImpactBoost, approachSpeed * rebound.ImpactGain);
                Vector2 kick = rebound.Kick + normal * (rebound.OutwardSpeed + boost);
                kick -= normal * Mathf.Min(0f, Vector2.Dot(kick, normal));
                // 충돌 해결 전의 접근 속도로 추가 반발을 계산합니다.
                ball.AddForce(kick * ball.mass, ForceMode2D.Impulse);
                reboundAt[i] = state.Elapsed;
                return;
            }
        }

        private void StepRamp()
        {
            Transfer transfer = transfers[activeTransfer];
            Transform[] route = transfer.Route;
            float progress = Mathf.Clamp01((state.Elapsed - pathStarted) / transfer.Duration);
            float segment = progress * (route.Length - 1);
            int index = Mathf.Min((int)segment, route.Length - 2);
            int first = reverseRamp ? route.Length - 1 : 0;
            int a = reverseRamp ? first - index : index;
            int b = a + (reverseRamp ? -1 : 1);
            ball.position = Vector2.Lerp(route[a].position, route[b].position, segment - index)
                + (pathOrigin - (Vector2)route[first].position) * Mathf.Clamp01(1f - progress * 7f);
            if (progress < 1f) return;
            Vector2 velocity = reverseRamp ? transfer.ReverseExitVelocity : transfer.ExitVelocity;
            ball.position += velocity.normalized * 1.1f;
            sameIntakeReadyAt = state.Elapsed + SameIntakeDelay;
            BeginFlight(velocity);
            Publish();
        }

        private void StepExit()
        {
            if (state.Motion == Mode.Pulling)
            {
                float elapsed = state.Elapsed - pathStarted;
                if (elapsed < .30f)
                    ball.position = Vector2.Lerp(pathOrigin, drainCenter.position, 1f - Mathf.Pow(1f - elapsed / .30f, 2f));
                else
                    ball.position = Vector2.Lerp(drainCenter.position, exitHall.position, (elapsed - .30f) / .48f);
                if (elapsed < .78f) return;
                state.Motion = Mode.Walking;
                state.FacingLeft = false;
                Publish();
                return;
            }
            ball.position = Vector2.MoveTowards(ball.position, exitDoor.position, 9.2f * Time.fixedDeltaTime);
            if (ball.position != (Vector2)exitDoor.position) return;
            state.Motion = Mode.Cleared;
            Publish();
            if (!editorPreview) character.TryClearStage();
        }

        private void LateUpdate()
        {
            StageView view = IsAuthority ? state : published.Value;
            float elapsed = ViewTime(view);
            AnimateGateHinges(view.OpenGates, Time.deltaTime);
            int count = PlayerCount;
            if (paintedPlayerCount != count)
            {
                paintedPlayerCount = count;
                foreach (Flipper flipper in flippers) flipper.Ink.color = Colors[OwnerSlot(flipper)];
            }

            bool charging = view.Motion == Mode.Charging;
            float compression = charging ? Charge(view, elapsed) : 0f;
            springCoil.localScale = new Vector3(coilScale.x, coilScale.y * (1f - .38f * compression), coilScale.z);
            springCoil.localPosition = coilPosition - Vector3.up * (.28f * compression);
            if (springAim)
            {
                springAim.gameObject.SetActive(charging);
                if (charging)
                {
                    springAim.position = springSeat.position - Vector3.up * (.56f * compression);
                    springAim.rotation = Quaternion.Euler(0f, 0f, -SpringAimAngle(view, elapsed));
                }
            }
            chick.flipX = view.FacingLeft;
            chick.sprite = view.Motion == Mode.Walking && runFrames.Length > 0
                ? runFrames[(int)(elapsed * 11f) % runFrames.Length] : view.Motion == Mode.Flying ? airborne : idle;
        }

        private void AnimateGateHinges(uint openGates, float deltaTime)
        {
            // 게이트 충돌은 일방통행 콜라이더가 담당하고, 보이는 날만 축을 중심으로 회전합니다.
            float step = 820f * deltaTime;
            for (int i = 0; i < swingGates.Length; i++)
            {
                SwingGate gate = swingGates[i];
                float angle = (openGates & (1u << i)) != 0 ? gate.OpenAngle : 0f;
                gate.Hinge.localRotation = Quaternion.RotateTowards(gate.Hinge.localRotation,
                    Quaternion.Euler(0f, 0f, angle), step);
            }
        }

        string IStageRules.GetStatus(LabGamePhase phase, int localSlot)
            => phase == LabGamePhase.Playing && localSlot >= 0
                ? StatusFor(IsAuthority ? state : published.Value, ViewTime(IsAuthority ? state : published.Value), localSlot) : null;

        private string StatusFor(StageView view, float elapsed, int slot)
        {
            string controls = editorPreview
                ? (editorPlayerCount == 2 ? "Hold Space / A | R to restart" : editorPlayerCount == 3
                    ? "Hold Space / A / S | R to restart" : "Hold Space / A / S / D | R to restart")
                : $"{ColorNames[slot]} flippers | Hold Space";
            return view.Motion switch
            {
                Mode.Seated => editorPreview || slot == 0 ? "Hold Space to aim and charge." : "Player 1 is at the spring.",
                Mode.Charging => editorPreview || slot == 0
                    ? $"Release Space to launch | {Mathf.RoundToInt(Charge(view, elapsed) * 100f)}%"
                    : "Player 1 is aiming the spring.",
                Mode.Pulling or Mode.Walking => "Exit reached.",
                Mode.Cleared => "Stage clear!",
                _ => controls
            };
        }
    }
}
