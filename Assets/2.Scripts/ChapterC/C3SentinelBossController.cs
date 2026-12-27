using System;
using JumpJumpJumpJump.Networking;
using JumpJumpJumpJump.Audio;
using Unity.Netcode;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    [RequireComponent(typeof(SharedCharacterNetworkController))]
    public sealed class C3SentinelBossController : NetworkBehaviour
    {
        private enum Attack : byte { Inactive, Entrance, Sweep, Barrage, Counter, Defeated }

        private struct BossState : INetworkSerializable, IEquatable<BossState>
        {
            public Attack Attack;
            public int Hits;
            public bool Left, DoubleSweep, SweepLocked, LeadingHandLeft, Spiral, AfterBarrage, CounterReady, CounterHit;
            public int Fractures, FractureTarget, BarrageStreak;
            public float BossFrom, BossTo, RecoveryX, RecoveryY;
            public float SweepAimX, BarrageDelay, BarrageSpacing, SpiralAngle, SpiralStep;
            public double StartTime, MoveAt;
            public double PausedAt;
            public double RepairAt;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Attack);
                serializer.SerializeValue(ref Hits);
                serializer.SerializeValue(ref Left);
                serializer.SerializeValue(ref DoubleSweep);
                serializer.SerializeValue(ref SweepLocked);
                serializer.SerializeValue(ref LeadingHandLeft);
                serializer.SerializeValue(ref Spiral);
                serializer.SerializeValue(ref AfterBarrage);
                serializer.SerializeValue(ref CounterReady);
                serializer.SerializeValue(ref CounterHit);
                serializer.SerializeValue(ref Fractures);
                serializer.SerializeValue(ref FractureTarget);
                serializer.SerializeValue(ref BarrageStreak);
                serializer.SerializeValue(ref BossFrom);
                serializer.SerializeValue(ref BossTo);
                serializer.SerializeValue(ref RecoveryX);
                serializer.SerializeValue(ref RecoveryY);
                serializer.SerializeValue(ref SweepAimX);
                serializer.SerializeValue(ref BarrageDelay);
                serializer.SerializeValue(ref BarrageSpacing);
                serializer.SerializeValue(ref SpiralAngle);
                serializer.SerializeValue(ref SpiralStep);
                serializer.SerializeValue(ref StartTime);
                serializer.SerializeValue(ref MoveAt);
                serializer.SerializeValue(ref PausedAt);
                serializer.SerializeValue(ref RepairAt);
            }

            public bool Equals(BossState other) =>
                Attack == other.Attack && Hits == other.Hits && Left == other.Left &&
                DoubleSweep == other.DoubleSweep && SweepLocked == other.SweepLocked &&
                LeadingHandLeft == other.LeadingHandLeft &&
                Spiral == other.Spiral && AfterBarrage == other.AfterBarrage &&
                CounterReady == other.CounterReady && CounterHit == other.CounterHit && Fractures == other.Fractures &&
                FractureTarget == other.FractureTarget && BarrageStreak == other.BarrageStreak &&
                BossFrom == other.BossFrom && BossTo == other.BossTo &&
                RecoveryX == other.RecoveryX && RecoveryY == other.RecoveryY && MoveAt == other.MoveAt &&
                SweepAimX == other.SweepAimX && BarrageDelay == other.BarrageDelay &&
                BarrageSpacing == other.BarrageSpacing && SpiralAngle == other.SpiralAngle && SpiralStep == other.SpiralStep &&
                StartTime == other.StartTime && PausedAt == other.PausedAt && RepairAt == other.RepairAt;
        }

        private const int MaxHits = 6;
        private const int EnrageHits = MaxHits - 2;
        private const int SweepSparks = 10;
        private const int FragmentsPerSurface = 3;
        private const float ArenaEdge = 17.15f;
        private const float SweepEnd = ArenaEdge + 1.08f;
        private const float SweepSettleTime = .68f;
        private const float SweepRecovery = .48f;
        private const float SweepHalfWidth = 1.08f;
        private const float SweepBottom = .12f;
        private const float SingleSweepTop = 1.50f;
        private const float DoubleSweepSeam = 1.78f;
        private const float DoubleSweepTop = 3.90f;
        private const float CrownStop = 6.25f;
        private const float RunnerTurnEdge = 17.1f;
        private const float CrownTravel = .65f;
        private const float CounterDuration = 4.25f;
        private const float BarrageDuration = 4.75f;
        private const float BarrageSpeed = 5.00f;
        private const float BarrageArmTime = .45f;
        private const float BarrageFaceY = 4.42f;
        private const float BarrageRadius = .23f;
        private const int BarrageOrbs = 10;
        private static readonly Vector2 LeftHome = new(-5.65f, 6.65f);
        private static readonly Vector2 RightHome = new(5.65f, 6.65f);
        private static readonly Color WarningColor = new(1f, .62f, .15f, 1f);
        private static readonly Color WeakColor = new(.69f, 1f, .91f, 1f);
        private static readonly Color EnrageColor = new(1f, .39f, .32f, 1f);

        [SerializeField] private SpriteRenderer guardian;
        [SerializeField] private SpriteRenderer leftFist;
        [SerializeField] private SpriteRenderer rightFist;
        [SerializeField] private SpriteRenderer crownStone;
        [SerializeField] private BoxCollider2D crownSurface;
        [SerializeField] private BoxCollider2D[] oneWaySurfaces = Array.Empty<BoxCollider2D>();
        [SerializeField] private BoxCollider2D[] floorSections = Array.Empty<BoxCollider2D>();
        [Serializable]
        private sealed class BreakableSurface
        {
            public BoxCollider2D collider;
            public SpriteRenderer stone, light;
            [NonSerialized] public Bounds bounds;
            [NonSerialized] public Color stoneTint;
        }
        [SerializeField] private BreakableSurface[] breakableSurfaces = Array.Empty<BreakableSurface>();
        [SerializeField] private Collider2D westTurnWall, eastTurnWall;
        [SerializeField] private SpriteRenderer upperSweepMark;
        [SerializeField] private SpriteRenderer lowerSweepMark;
        [SerializeField] private SpriteRenderer strikeFlash;
        [SerializeField] private Sprite landingRefillSprite;
        [SerializeField] private SpriteRenderer[] orbs = Array.Empty<SpriteRenderer>();
        [SerializeField] private Camera arenaCamera;
        [SerializeField] private AudioClip impactSound;

        private readonly NetworkVariable<BossState> state = new();
        private BossState localState;
        private bool IsStageActive => character.IsLocalPlaytest || IsSpawned;
        private bool OwnsStage => character.IsLocalPlaytest || IsServer;
        private double StageTime => character.IsLocalPlaytest ? Time.timeAsDouble : NetworkManager.ServerTime.Time;
        private BossState CurrentState
        {
            get => character.IsLocalPlaytest ? localState : state.Value;
            set
            {
                if (character.IsLocalPlaytest) localState = value;
                else state.Value = value;
            }
        }
        private SharedCharacterNetworkController character;
        private PlayerMove movement;
        private PlayerJump jump;
        private JumpPermissionManager permissions;
        private Rigidbody2D body;
        private Rigidbody2D crownBody;
        private CompositeCollider2D floor;
        private Vector2 guardianHome, crownStoneHome, crownSurfaceHome;
        private Collider2D playerCollider;
        private AudioSource audioSource;
        private Font hudFont;
        private GUIStyle hintStyle;
        private SharedGamePhase previousPhase = SharedGamePhase.Loading;
        private bool descendingAboveCrown;
        private bool impactPlayed;
        private Attack lastVisualAttack;
        private int emittedBarrageShots;
        private double lastVisualStart;
        private SpriteRenderer[] sparks = Array.Empty<SpriteRenderer>();
        private SpriteRenderer[] fragments = Array.Empty<SpriteRenderer>();
        private SpriteRenderer[] barrage = Array.Empty<SpriteRenderer>();
        private SpriteRenderer landingRefill;
        private int presentedFractures = -1;
        private float displayedSweepAimX;

        private void Awake()
        {
            character = GetComponent<SharedCharacterNetworkController>();
            jump = GetComponent<PlayerJump>();
            permissions = GetComponent<JumpPermissionManager>();
            body = GetComponent<Rigidbody2D>();
            playerCollider = GetComponent<Collider2D>();
            movement = GetComponent<PlayerMove>();
            movement.RestrictWallTurns(westTurnWall, eastTurnWall);
            foreach (BoxCollider2D platform in oneWaySurfaces) ConfigureOneWay(platform);
            ConfigureOneWay(crownSurface);
            guardianHome = guardian.transform.position;
            crownStoneHome = crownStone.transform.position;
            crownSurfaceHome = crownSurface.transform.position;
            crownBody = crownSurface.gameObject.AddComponent<Rigidbody2D>();
            crownBody.bodyType = RigidbodyType2D.Kinematic;
            if (strikeFlash && landingRefillSprite)
            {
                landingRefill = Instantiate(strikeFlash, strikeFlash.transform.parent);
                landingRefill.name = "Landing Team Refill";
                landingRefill.sprite = landingRefillSprite;
                landingRefill.enabled = false;
            }
            foreach (BreakableSurface surface in breakableSurfaces)
            {
                surface.bounds = surface.collider.bounds;
                if (surface.stone) surface.stoneTint = surface.stone.color;
            }
            ConfigureFloor();
            ApplyArena(default, 0f);
            if (orbs.Length > 0 && orbs[0])
            {
                sparks = new SpriteRenderer[SweepSparks];
                fragments = new SpriteRenderer[breakableSurfaces.Length * FragmentsPerSurface];
                barrage = new SpriteRenderer[BarrageOrbs];
                for (int i = 0; i < sparks.Length; i++)
                    sparks[i] = i < orbs.Length ? orbs[i] : Instantiate(orbs[0], orbs[0].transform.parent);
                for (int i = 0; i < fragments.Length; i++)
                    fragments[i] = Instantiate(orbs[0], orbs[0].transform.parent);
                for (int i = 0; i < barrage.Length; i++)
                    barrage[i] = Instantiate(orbs[0], orbs[0].transform.parent);
            }

            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            GameAudioChannel.AttachSfx(audioSource);
            hudFont = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Arial" }, 18);
        }

        private void ConfigureFloor()
        {
            if (floorSections.Length == 0) return;
            var floorObject = new GameObject("Arena Floor");
            floorObject.layer = floorSections[0].gameObject.layer;
            floorObject.transform.SetParent(floorSections[0].transform.parent, false);
            floorObject.AddComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Static;
            floor = floorObject.AddComponent<CompositeCollider2D>();
            floor.geometryType = CompositeCollider2D.GeometryType.Polygons;
            floor.generationType = CompositeCollider2D.GenerationType.Manual;
            foreach (BoxCollider2D section in floorSections)
            {
                section.transform.SetParent(floorObject.transform, true);
                // Overlap neighboring shapes so their union has a continuous running surface.
                section.size += Vector2.right * .04f;
                section.compositeOperation = Collider2D.CompositeOperation.Merge;
            }
        }

        private static void ConfigureOneWay(BoxCollider2D surface)
        {
            if (!surface) return;
            PlatformEffector2D effector = surface.GetComponent<PlatformEffector2D>();
            if (!effector) effector = surface.gameObject.AddComponent<PlatformEffector2D>();
            effector.useOneWay = true;
            effector.useOneWayGrouping = true;
            effector.surfaceArc = 100f;
            surface.usedByEffector = true;
        }

        private void Start()
        {
            if (character.IsLocalPlaytest) character.StageStateChanged += OnStageChanged;
        }

        public override void OnNetworkSpawn()
        {
            character.StageStateChanged += OnStageChanged;
            OnStageChanged();
        }

        public override void OnNetworkDespawn()
        {
            character.StageStateChanged -= OnStageChanged;
        }

        private void OnStageChanged()
        {
            SharedGamePhase phase = character.Phase;
            if (phase == previousPhase) return;
            previousPhase = phase;
            if (!OwnsStage) return;

            double now = StageTime;
            BossState current = CurrentState;
            if (phase is SharedGamePhase.Retrying or SharedGamePhase.Loading)
            {
                descendingAboveCrown = false;
                CurrentState = default;
                crownBody.position = crownSurfaceHome + Vector2.left * CrownStop;
                ApplyArena(default, 0f);
            }
            else if (phase == SharedGamePhase.Playing)
            {
                if (current.Attack == Attack.Inactive)
                {
                    current.BossFrom = current.BossTo = -CrownStop;
                    Begin(Attack.Entrance, current, now);
                }
                else if (current.PausedAt > 0d)
                {
                    double pause = now - current.PausedAt;
                    current.StartTime += pause;
                    if (current.MoveAt > 0d) current.MoveAt += pause;
                    if (current.RepairAt > 0d) current.RepairAt += pause;
                    current.PausedAt = 0d;
                    CurrentState = current;
                }
            }
            else if (current.Attack != Attack.Inactive && current.PausedAt == 0d)
            {
                current.PausedAt = now;
                CurrentState = current;
            }
        }

        private void Begin(Attack attack, BossState current, double now)
        {
            current.Attack = attack;
            current.StartTime = now;
            current.PausedAt = 0d;
            CurrentState = current;
            emittedBarrageShots = 0;
            if (attack is Attack.Sweep or Attack.Barrage) permissions.PlayApprovedEffect(SoundIds.Warning);
        }

        private static float TimeInAttack(BossState current, double serverTime)
            => current.Attack == Attack.Inactive ? 0f :
                Mathf.Max(0f, (float)((current.PausedAt > 0d ? current.PausedAt : serverTime) - current.StartTime));

        private static bool Enraged(BossState current) => current.Hits >= EnrageHits && current.Hits < MaxHits;

        private static float BossX(BossState current, double now)
        {
            double time = current.PausedAt > 0d ? current.PausedAt : now;
            if (current.MoveAt <= 0d) return current.BossTo;
            return Mathf.SmoothStep(current.BossFrom, current.BossTo, (float)((time - current.MoveAt) / CrownTravel));
        }

        private static bool CrownOpen(BossState current, float time) =>
            current.Attack == Attack.Defeated ||
            current.Attack == Attack.Counter && current.CounterReady && !current.CounterHit && time >= CrownTravel;

        private static float SweepWarning(BossState current) => current.DoubleSweep ? 1.95f : 1.60f;
        private static float SweepLockTime(BossState current) => SweepWarning(current) - SweepSettleTime;
        private static float SweepSpeed(BossState current) => current.DoubleSweep ? 15f : 13f;
        private static float SweepDirection(BossState current) => current.Left ? -1f : 1f;
        private static float SweepFinish(BossState current) =>
            SweepWarning(current) + 2f * SweepEnd / SweepSpeed(current);
        private static float SweepX(BossState current, float time) =>
            Mathf.Min(SweepEnd, -SweepEnd + Mathf.Max(0f, time - SweepWarning(current)) * SweepSpeed(current)) *
            SweepDirection(current);
        private static bool SweepIsLive(BossState current, float time) =>
            current.Attack == Attack.Sweep && current.SweepLocked &&
            time >= SweepWarning(current) && time < SweepFinish(current);

        private static float SweepArrival(BossState current, Bounds surface)
        {
            float edge = current.Left ? -surface.max.x : surface.min.x;
            return SweepWarning(current) + Mathf.Max(0f, edge + SweepEnd - SweepHalfWidth) / SweepSpeed(current);
        }

        private void FixedUpdate()
        {
            if (!IsStageActive || !OwnsStage || character.Phase != SharedGamePhase.Playing) return;
            double now = StageTime;
            BossState current = CurrentState;
            float time = TimeInAttack(current, now);
            if (current.Attack == Attack.Barrage)
            {
                while (emittedBarrageShots < BarrageOrbs / 2 &&
                    time >= current.BarrageDelay + emittedBarrageShots * current.BarrageSpacing && time < BarrageDuration - .33f)
                {
                    emittedBarrageShots++;
                    permissions.PlayApprovedVisibleEffect(SoundIds.Launch,
                        new Bounds(new Vector3(current.BossTo, BarrageFaceY, 0f), Vector3.one * .55f));
                }
            }
            Bounds player = playerCollider.bounds;

            if (current.Attack == Attack.Defeated)
            {
                if (time >= 1f && (jump.IsGrounded() || time >= 2f)) character.TryClearStage();
                return;
            }

            if (current.Attack == Attack.Sweep && !current.SweepLocked)
                TrackSweep(ref current, player.center.x, time);
            UpdateFractures(ref current, now, time);
            if (player.max.y < -3.2f || HitsAttack(current, time, player) || HitsBarrage(current, time, player))
            {
                character.TryFailStage(player.max.y < -3.2f ? SoundIds.Fall : null);
                return;
            }

            CheckCrownLanding(ref current, now, player);
            time = TimeInAttack(current, now);
            ApplyArena(current, time);
            crownBody.MovePosition(crownSurfaceHome + Vector2.right * BossX(current, now));

            switch (current.Attack)
            {
                case Attack.Entrance when time >= 1.45f:
                    BeginSweep(current, now);
                    break;
                case Attack.Sweep when time >= SweepFinish(current) + SweepRecovery:
                case Attack.Barrage when time >= BarrageDuration:
                    current.AfterBarrage = current.Attack == Attack.Barrage;
                    current.CounterReady = current.CounterHit = false;
                    Begin(Attack.Counter, current, now);
                    break;
                case Attack.Counter:
                    if (!current.CounterReady)
                    {
                        if (jump.IsGrounded() && CanStartCounter(player))
                            BeginCounterFromLanding(current, now, player);
                    }
                    else if (time >= (current.CounterHit ? 1.15f : CounterDuration))
                    {
                        if (current.Hits >= 2 && !Enraged(current) && !current.AfterBarrage) BeginBarrage(current, now);
                        else BeginSweep(current, now);
                    }
                    break;
            }
        }

        private void BeginSweep(BossState current, double now)
        {
            current.DoubleSweep = Enraged(current);
            current.SweepLocked = false;
            current.SweepAimX = body.position.x;
            current.LeadingHandLeft = !SweepFromRight(current.SweepAimX);
            current.FractureTarget = 0;
            if (current.DoubleSweep)
            {
                float targetHeight = current.Hits == EnrageHits ? 0f : 2.65f;
                bool breakOnRight = current.SweepAimX <= 0f;
                for (int i = 0; i < breakableSurfaces.Length; i++)
                {
                    Bounds surface = breakableSurfaces[i].bounds;
                    if ((surface.center.x > 0f) != breakOnRight || (current.Fractures & (1 << i)) != 0 ||
                        Mathf.Abs(surface.max.y - targetHeight) > .2f) continue;
                    current.FractureTarget = 1 << i;
                    break;
                }
            }

            int stock = 0;
            for (int i = 0; i < permissions.PlayerCount; i++) stock += permissions.GetRemainingCount(i);
            if (stock < (current.DoubleSweep ? 2 : 1)) permissions.TryRecover(true, default);
            Begin(Attack.Sweep, current, now);
        }

        private void TrackSweep(ref BossState current, float playerX, float time)
        {
            current.SweepAimX = Mathf.Round(Mathf.Clamp(playerX, -ArenaEdge, ArenaEdge) * 4f) * .25f;
            if (time >= SweepLockTime(current))
            {
                current.SweepLocked = true;
                current.Left = SweepFromRight(current.SweepAimX);
            }
            CurrentState = current;
        }

        private bool SweepFromRight(float playerX) => Mathf.Abs(playerX) < .75f ? movement.IsMovingRight : playerX > 0f;

        private void BeginBarrage(BossState current, double now)
        {
            bool spiral = current.BarrageStreak >= 2 ? !current.Spiral : UnityEngine.Random.value < .5f;
            current.BarrageStreak = spiral == current.Spiral ? current.BarrageStreak + 1 : 1;
            current.Spiral = spiral;
            current.BarrageDelay = UnityEngine.Random.Range(1.02f, 1.26f);
            current.BarrageSpacing = spiral ? UnityEngine.Random.Range(.46f, .57f) : UnityEngine.Random.Range(.51f, .60f);
            if (spiral)
            {
                current.SpiralAngle = UnityEngine.Random.Range(-.55f, .55f);
                current.SpiralStep = UnityEngine.Random.Range(.75f, .89f) * (UnityEngine.Random.value < .5f ? -1f : 1f);
            }
            Begin(Attack.Barrage, current, now);
        }

        private void BeginCounterFromLanding(BossState current, double now, Bounds player)
        {
            float direction = movement.IsMovingRight ? 1f : -1f;
            float target = body.position.x + direction * 4f * CounterLead(player);
            current.BossFrom = BossX(current, now);
            current.BossTo = Mathf.Clamp(target, -14.35f, 14.35f);
            current.MoveAt = now;
            current.RecoveryX = player.center.x;
            current.RecoveryY = player.min.y;
            current.CounterReady = true;
            permissions.TryRecover(true, default);
            Begin(Attack.Counter, current, now);
        }

        private bool CanStartCounter(Bounds player)
        {
            float towardWall = body.position.x * (movement.IsMovingRight ? 1f : -1f);
            return RunnerTurnEdge - towardWall > 4f * (CounterLead(player) + .16f);
        }

        private static float CounterLead(Bounds player) => player.min.y > 1f ? 1.63f : 2.04f;

        private void UpdateFractures(ref BossState current, double now, float time)
        {
            int fractures = now >= current.RepairAt ? 0 : current.Fractures;
            if (SweepIsLive(current, time) && current.DoubleSweep)
            {
                for (int i = 0; i < breakableSurfaces.Length; i++)
                {
                    Bounds bounds = breakableSurfaces[i].bounds;
                    if ((current.FractureTarget & (1 << i)) != 0 && time >= SweepArrival(current, bounds)) fractures |= 1 << i;
                }
                if (fractures != current.Fractures) current.RepairAt = now + 5.8d;
            }
            if (fractures == current.Fractures) return;
            current.Fractures = fractures;
            CurrentState = current;
        }

        private void ApplyArena(BossState current, float time)
        {
            if (crownSurface) crownSurface.enabled = CrownOpen(current, time);
            if (presentedFractures == current.Fractures) return;
            presentedFractures = current.Fractures;
            for (int i = 0; i < breakableSurfaces.Length; i++)
            {
                BreakableSurface surface = breakableSurfaces[i];
                bool intact = (current.Fractures & (1 << i)) == 0;
                surface.collider.enabled = intact;
                if (surface.stone) surface.stone.enabled = intact;
                if (surface.light) surface.light.enabled = intact;
            }
            if (floor) floor.GenerateGeometry();
        }

        private void CheckCrownLanding(ref BossState current, double now, Bounds player)
        {
            if (!CrownOpen(current, TimeInAttack(current, now)) || !crownSurface.enabled)
            {
                descendingAboveCrown = false;
                return;
            }
            Bounds surface = crownSurface.bounds;
            if (player.min.y > surface.max.y + .08f) descendingAboveCrown = true;
            if (!descendingAboveCrown || !jump.IsGrounded()) return;
            descendingAboveCrown = false;
            bool onCrown = Mathf.Abs(player.min.y - surface.max.y) < .1f &&
                player.center.x >= surface.min.x - .08f && player.center.x <= surface.max.x + .08f;
            if (!onCrown) return;

            ApplyCrownHit(ref current, now);
            CurrentState = current;
            if (current.Hits < MaxHits)
                permissions.PlayApprovedEffect(current.Hits == EnrageHits ? SoundIds.Enrage : SoundIds.BossHit);
            jump.ResetForStageRestart();
            body.linearVelocity = new Vector2(body.linearVelocity.x, 5.6f);
            permissions.TryRecover(true, default);
        }

        private static void ApplyCrownHit(ref BossState current, double now)
        {
            current.Hits++;
            current.CounterHit = true;
            current.StartTime = now;
            if (current.Hits < MaxHits) return;
            current.Attack = Attack.Defeated;
            current.StartTime = now;
            current.Fractures = 0;
            current.RepairAt = 0d;
        }

        private static bool HitsAttack(BossState current, float time, Bounds player)
        {
            if (!SweepIsLive(current, time)) return false;
            float x = SweepX(current, time);
            float top = (current.DoubleSweep ? DoubleSweepTop : SingleSweepTop);
            return player.max.x > x - SweepHalfWidth && player.min.x < x + SweepHalfWidth &&
                player.min.y < top && player.max.y > SweepBottom;
        }

        private static bool TryGetBarrageOrb(BossState current, float time, int index, bool preview,
            out Vector2 orb, out bool armed)
        {
            orb = default;
            armed = false;
            if (current.Attack != Attack.Barrage) return false;
            int shot = index / 2;
            float angle = index % 2 * Mathf.PI + (current.Spiral ? current.SpiralAngle + shot * current.SpiralStep : 0f);
            Vector2 heading = new(Mathf.Cos(angle), Mathf.Sin(angle));
            Vector2 face = new(current.BossTo, BarrageFaceY);
            if (preview)
            {
                if (index >= 2 || time >= current.BarrageDelay) return false;
                orb = face + heading * .5f;
                return true;
            }

            float travel = time - current.BarrageDelay - shot * current.BarrageSpacing;
            if (travel < 0f || travel * BarrageSpeed > 12.5f || time >= BarrageDuration - .33f) return false;
            orb = face + heading * (travel * BarrageSpeed);
            armed = travel >= BarrageArmTime;
            return Mathf.Abs(orb.x) <= ArenaEdge + .55f && orb.y >= -1.25f && orb.y < 15.7f;
        }

        private static bool HitsBarrage(BossState current, float time, Bounds player)
        {
            if (current.Attack != Attack.Barrage) return false;
            for (int i = 0; i < BarrageOrbs; i++)
            {
                if (!TryGetBarrageOrb(current, time, i, false, out Vector2 orb, out bool armed) || !armed) continue;
                Vector2 closest = new(Mathf.Clamp(orb.x, player.min.x, player.max.x),
                    Mathf.Clamp(orb.y, player.min.y, player.max.y));
                if ((closest - orb).sqrMagnitude < BarrageRadius * BarrageRadius) return true;
            }
            return false;
        }

        private void DrawBarrage(BossState current, float time)
        {
            Color color = current.Spiral ? new Color(.53f, .93f, 1f) : new Color(1f, .69f, .32f);
            for (int i = 0; i < barrage.Length; i++)
            {
                bool live = TryGetBarrageOrb(current, time, i, false, out Vector2 orb, out bool armed);
                bool preview = !live && TryGetBarrageOrb(current, time, i, true, out orb, out _);
                Color tint = color;
                tint.a = armed ? 1f : .43f;
                SetMark(barrage[i], live || preview, orb, Vector2.one * (live ? .55f : .42f), tint);
            }
        }

        private void LateUpdate()
        {
            BossState current = IsStageActive ? CurrentState : default;
            float time = IsStageActive ? TimeInAttack(current, StageTime) : 0f;
            float bossX = BossX(current, IsStageActive ? StageTime : 0d);
            if (!OwnsStage)
            {
                crownBody.position = crownSurfaceHome + Vector2.right * bossX;
                ApplyArena(current, time);
            }

            guardian.transform.position = guardianHome + Vector2.right * bossX;
            crownStone.transform.position = crownStoneHome + Vector2.right * bossX;
            bool sweep = current.Attack == Attack.Sweep;
            bool charging = sweep && time < SweepWarning(current);
            bool live = SweepIsLive(current, time);
            bool hurt = current.Attack == Attack.Defeated;
            float pulse = .5f + .5f * Mathf.Sin(time * 19f);

            displayedSweepAimX = sweep
                ? Mathf.MoveTowards(displayedSweepAimX, current.SweepAimX, Time.deltaTime * 12f)
                : playerCollider.bounds.center.x;
            DrawHand(leftFist, LeftHome + Vector2.right * bossX, current, time, displayedSweepAimX, current.LeadingHandLeft, hurt);
            DrawHand(rightFist, RightHome + Vector2.right * bossX, current, time, displayedSweepAimX, !current.LeadingHandLeft, hurt);
            DrawSweepEffects(current, time, pulse, charging, live);
            DrawBarrage(current, time);
            bool showRefill = current.Attack == Attack.Counter && current.CounterReady && !current.CounterHit && time < 1.05f;
            SetMark(landingRefill, showRefill, new Vector2(current.RecoveryX, current.RecoveryY + .5f + time * .85f),
                Vector2.one * .82f, new Color(.53f, 1f, .94f, 1f - Mathf.Clamp01(time) * .8f));
            for (int i = 0; i < breakableSurfaces.Length; i++)
            {
                BreakableSurface surface = breakableSurfaces[i];
                if (!surface.stone) continue;
                surface.stone.color = charging && (current.FractureTarget & (1 << i)) != 0
                    ? Color.Lerp(surface.stoneTint, EnrageColor, .32f + .50f * pulse) : surface.stoneTint;
            }

            if (guardian)
                guardian.color = current.Attack == Attack.Defeated ? new Color(.44f, .39f, .44f) :
                    current.CounterHit && time < .18f ? new Color(1f, .77f, .52f) :
                    Enraged(current) ? Color.Lerp(Color.white, EnrageColor, .37f + .22f * pulse) : Color.white;
            if (crownStone)
                crownStone.color = crownSurface.enabled ? Color.Lerp(WeakColor, Color.white, pulse) :
                    new Color(.42f, .52f, .51f);
            if (arenaCamera)
                arenaCamera.orthographicSize = Mathf.Max(8.9f, (ArenaEdge + 1f) / Mathf.Max(.5f, arenaCamera.aspect));
            UpdateAudio(current, live || hurt);
        }

        private static void DrawHand(SpriteRenderer fist, Vector2 home, BossState current, float time,
            float displayedAimX, bool leadingHand, bool hurt)
        {
            if (!fist) return;
            Vector2 size = new(2.39f, 2.12f);
            Vector2 position = home + (hurt ? Vector2.down * .45f : Vector2.zero);
            Color tint = hurt ? new Color(.78f, .68f, .67f) : Color.white;
            bool doubleSweep = current.DoubleSweep;
            if (current.Attack == Attack.Sweep && (leadingHand || doubleSweep))
            {
                float bottom = leadingHand ? SweepBottom : DoubleSweepSeam;
                float top = leadingHand ? (doubleSweep ? DoubleSweepSeam : SingleSweepTop) : DoubleSweepTop;
                float lockTime = SweepLockTime(current);
                float drawX = current.SweepLocked ? SweepX(current, time) : displayedAimX;
                if (current.SweepLocked && time < SweepWarning(current))
                    drawX = Mathf.SmoothStep(current.SweepAimX, drawX, (time - lockTime) / SweepSettleTime);
                Vector2 target = new(drawX, bottom + (current.SweepLocked ? 0f : .55f));
                Vector2 attackSize = new(SweepHalfWidth * 2f, top - bottom);
                float windup = Mathf.SmoothStep(0f, 1f, time / (lockTime * .55f));
                float recovery = Mathf.SmoothStep(0f, 1f, (time - SweepFinish(current)) / SweepRecovery);
                float amount = windup * (1f - recovery);
                position = Vector2.Lerp(home, target, amount);
                size = Vector2.Lerp(size, attackSize, amount);
                tint = Color.Lerp(Color.white, doubleSweep ? EnrageColor : WarningColor, amount * .66f);
            }
            SetMark(fist, true, position, size, tint);
        }

        private void DrawSweepEffects(BossState current, float time, float pulse, bool charging, bool live)
        {
            bool doubleSweep = current.DoubleSweep;
            float direction = SweepDirection(current);
            bool tracking = charging && !current.SweepLocked;
            float x = live ? SweepX(current, time) : tracking ? displayedSweepAimX : 0f;
            float width = live ? SweepHalfWidth * 2f : 2f * ArenaEdge;
            Color low = doubleSweep ? EnrageColor : WarningColor;
            float lowerTop = doubleSweep ? DoubleSweepSeam : SingleSweepTop;
            DrawBand(lowerSweepMark, live || charging && !tracking, x, 0f, width,
                SweepBottom, lowerTop, low, live ? .55f : .13f + .13f * pulse);
            DrawBand(upperSweepMark, doubleSweep && (live || charging && !tracking), x, 0f, width,
                DoubleSweepSeam, DoubleSweepTop, new Color(1f, .56f, .22f), live ? .48f : .14f + .16f * pulse);

            bool open = crownSurface.enabled && pulse > .62f;
            Vector2 flash = live || tracking ? new Vector2(x, lowerTop * .64f) : (Vector2)crownStone.transform.position;
            SetMark(strikeFlash, live || tracking || open, flash, Vector2.one * (live ? 2.3f : 1.3f),
                live || tracking ? low : WeakColor);

            for (int i = 0; i < sparks.Length; i++)
            {
                float height = doubleSweep && i % 2 == 1
                    ? Mathf.Lerp(DoubleSweepSeam, DoubleSweepTop, (i % 5 + 1) / 6f)
                    : Mathf.Lerp(SweepBottom, lowerTop, (i % 5 + 1) / 6f);
                float sparkX = x - direction * (.18f + i * .36f);
                bool visible = live && sparkX * direction >= -SweepEnd;
                Color tint = i % 3 == 0 ? new Color(1f, .89f, .47f) : low;
                tint.a = (.65f + .35f * pulse) * (1f - i * .062f);
                SetMark(sparks[i], visible, new Vector2(sparkX, height),
                    new Vector2(1.12f - i * .054f, .19f + i % 3 * .045f), tint);
            }

            for (int i = 0; i < fragments.Length; i++)
            {
                Vector2 chip = default;
                bool visible = current.Attack == Attack.Sweep && TryGetDebris(current, time, i, out chip);
                SetMark(fragments[i], visible, chip, Vector2.one * .29f, new Color(1f, .60f, .30f, .92f));
            }
        }

        private static void DrawBand(SpriteRenderer marker, bool visible, float x, float level, float width,
            float bottom, float top, Color tint, float alpha)
        {
            tint.a = alpha;
            SetMark(marker, visible, new Vector2(x, level + (bottom + top) * .5f),
                new Vector2(width, top - bottom), tint);
        }

        private bool TryGetDebris(BossState current, float time, int index, out Vector2 chip)
        {
            int surfaceIndex = index / FragmentsPerSurface;
            chip = default;
            if ((current.Fractures & (1 << surfaceIndex)) == 0) return false;
            Bounds surface = breakableSurfaces[surfaceIndex].bounds;
            if ((current.FractureTarget & (1 << surfaceIndex)) == 0) return false;
            float fall = time - SweepArrival(current, surface);
            float scatter = index % FragmentsPerSurface - 1f;
            chip = new Vector2(surface.center.x + scatter * (.42f + fall * 1.85f),
                surface.max.y + fall * (2.15f + scatter * .4f) - fall * fall * 7f);
            return fall >= 0f && fall <= .82f;
        }

        private static void SetMark(SpriteRenderer sprite, bool visible, Vector2 position, Vector2 size, Color color)
        {
            if (!sprite) return;
            sprite.enabled = visible;
            if (!visible) return;
            sprite.transform.position = position;
            Vector2 art = sprite.sprite.bounds.size;
            sprite.transform.localScale = new Vector3(size.x / art.x, size.y / art.y, 1f);
            sprite.color = color;
        }

        private void UpdateAudio(BossState current, bool impact)
        {
            if (current.Attack != lastVisualAttack || current.StartTime != lastVisualStart)
            {
                impactPlayed = false;
                lastVisualAttack = current.Attack;
                lastVisualStart = current.StartTime;
            }
            if (impactPlayed || !impact || !impactSound || character.Phase != SharedGamePhase.Playing) return;
            impactPlayed = true;
            audioSource.panStereo = current.Attack == Attack.Sweep ? (current.Left ? -.55f : .55f) : 0f;
            audioSource.pitch = current.Attack == Attack.Sweep && current.DoubleSweep ? .70f : .91f;
            audioSource.PlayOneShot(impactSound, .52f);
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || !IsStageActive ||
                character.Phase is not (SharedGamePhase.Playing or SharedGamePhase.Cleared)) return;
            BossState current = CurrentState;
            if (hintStyle == null)
            {
                hintStyle = new GUIStyle(GUI.skin.label)
                {
                    font = hudFont,
                    alignment = TextAnchor.MiddleCenter,
                    normal = { textColor = new Color(1f, .93f, .77f) }
                };
            }
            hintStyle.fontSize = Mathf.Clamp(Screen.height / 45, 14, 23);
            float width = Mathf.Clamp(Screen.width * .21f, 114f, 240f);
            float x = (Screen.width - width) * .5f;
            float segment = width / MaxHits;
            GUI.Label(new Rect(x - 22f, 12f, width + 44f, 31f), "태양석 수호자", hintStyle);
            for (int i = 0; i < MaxHits; i++)
            {
                var health = new Rect(x + segment * i, 44f, segment - 5f, 10f);
                GUI.DrawTexture(health, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f,
                    i < MaxHits - current.Hits ? Enraged(current) ? EnrageColor : new Color(1f, .69f, .25f)
                        : new Color(.36f, .27f, .32f), 0f, 4f);
            }
            string message = current.Attack switch
            {
                Attack.Entrance => "주먹의 움직임을 보고, 휩쓸기가 오면 뛰세요",
                Attack.Sweep when !current.SweepLocked => "주먹이 따라옵니다 · 공격이 시작되면 점프하세요",
                Attack.Sweep when current.DoubleSweep => "두 손 휩쓸기 · 공중에서 한 번 더 뛰세요",
                Attack.Sweep => "한 손 휩쓸기 · 점프로 넘으세요",
                Attack.Barrage when current.Spiral => "회오리 탄막 · 탄 사이가 벌어질 때 지나가세요",
                Attack.Barrage => "일자 탄막 · 탄 사이의 빈 곳을 이용하세요",
                Attack.Counter when current.CounterHit => null,
                Attack.Counter when !current.CounterReady => "착지해서 안쪽으로 달리면 팀 점프권이 회복됩니다",
                Attack.Counter => "왕관을 밟으세요 · 발판에서 두 번, 바닥에서 세 번",
                _ => null
            };
            if (message != null)
            {
                float hintWidth = Mathf.Min(Screen.width - 20f, 610f);
                var hint = new Rect((Screen.width - hintWidth) * .5f, Screen.height - 64f, hintWidth, 42f);
                GUI.DrawTexture(hint, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f,
                    new Color(.25f, .15f, .24f, .86f), 0f, 8f);
                GUI.Label(hint, message, hintStyle);
            }
        }

        public override void OnDestroy()
        {
            if (character && character.IsLocalPlaytest) character.StageStateChanged -= OnStageChanged;
            if (hudFont) Destroy(hudFont);
            base.OnDestroy();
        }
    }
}
