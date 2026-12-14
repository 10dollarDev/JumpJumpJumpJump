using System;
using JumpJumpJumpJump.Networking;
using Unity.Netcode;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    [RequireComponent(typeof(SharedCharacterNetworkController))]
    public sealed class C3SentinelBossController : NetworkBehaviour
    {
        private enum Attack : byte { Inactive, Entrance, Sweep, Defeated }
        private enum SweepTempo : byte { Quick, Delayed }
        private enum BarragePattern : byte { Line, Spiral, Cross, Lightning }

        private struct BossState : INetworkSerializable, IEquatable<BossState>
        {
            public Attack Attack;
            public int Hits;
            public bool Left, DoubleSweep;
            public SweepTempo Tempo;
            public int Fractures;
            public float TargetY, SweepDelay;
            public double StartTime, BattleStart, LastHitAt, RageAt;
            public double PausedAt;
            public double RepairAt;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Attack);
                serializer.SerializeValue(ref Hits);
                serializer.SerializeValue(ref Left);
                serializer.SerializeValue(ref DoubleSweep);
                serializer.SerializeValue(ref Tempo);
                serializer.SerializeValue(ref Fractures);
                serializer.SerializeValue(ref TargetY);
                serializer.SerializeValue(ref SweepDelay);
                serializer.SerializeValue(ref StartTime);
                serializer.SerializeValue(ref BattleStart);
                serializer.SerializeValue(ref LastHitAt);
                serializer.SerializeValue(ref RageAt);
                serializer.SerializeValue(ref PausedAt);
                serializer.SerializeValue(ref RepairAt);
            }

            public bool Equals(BossState other) =>
                Attack == other.Attack && Hits == other.Hits && Left == other.Left &&
                DoubleSweep == other.DoubleSweep && Tempo == other.Tempo &&
                Fractures == other.Fractures && TargetY == other.TargetY && SweepDelay == other.SweepDelay &&
                BattleStart == other.BattleStart && LastHitAt == other.LastHitAt && RageAt == other.RageAt &&
                StartTime == other.StartTime && PausedAt == other.PausedAt && RepairAt == other.RepairAt;
        }

        private const int MaxHits = 6;
        private const int EnrageHits = MaxHits - 2;
        private const int SweepSparks = 10;
        private const int FragmentsPerSurface = 3;
        private const float ArenaEdge = 17.15f;
        private const float SweepEnd = ArenaEdge + 1.08f;
        private const float SweepRecovery = .48f;
        private const float SweepHalfWidth = 1.08f;
        private const float SweepBottom = .12f;
        private const float SingleSweepTop = 1.50f;
        private const float DoubleSweepSeam = 1.78f;
        private const float DoubleSweepTop = 3.90f;
        private const float CrownStop = 6.25f;
        private const float CrownDwell = 3.35f;
        private const float CrownTravel = 3.05f;
        private const float BarrageInterval = 6.05f;
        private const float BarrageWarning = .95f;
        private const float BarrageSpeed = 5.40f;
        private const float BarrageArmTime = .42f;
        private const float RageBarrageArmTime = .56f;
        private const float BarrageFaceY = 4.42f;
        private const float RageBarrageRange = 7.6f;
        private const float BarrageRadius = .23f;
        private const int BarrageOrbsPerWave = 22;
        private const int BarrageOrbs = BarrageOrbsPerWave * 2;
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
        private PlayerJump jump;
        private JumpPermissionManager permissions;
        private Rigidbody2D body;
        private Rigidbody2D crownBody;
        private Vector2 guardianHome, crownStoneHome, crownSurfaceHome;
        private Collider2D playerCollider;
        private AudioSource audioSource;
        private Font hudFont;
        private GUIStyle hintStyle;
        private SharedGamePhase previousPhase = SharedGamePhase.Loading;
        private bool descendingAboveCrown;
        private bool impactPlayed;
        private Attack lastVisualAttack;
        private double lastVisualStart;
        private SpriteRenderer[] sparks = Array.Empty<SpriteRenderer>();
        private SpriteRenderer[] fragments = Array.Empty<SpriteRenderer>();
        private SpriteRenderer[] barrage = Array.Empty<SpriteRenderer>();
        private int presentedFractures = -1;

        private void Awake()
        {
            character = GetComponent<SharedCharacterNetworkController>();
            jump = GetComponent<PlayerJump>();
            permissions = GetComponent<JumpPermissionManager>();
            body = GetComponent<Rigidbody2D>();
            playerCollider = GetComponent<Collider2D>();
            GetComponent<PlayerMove>().RestrictWallTurns(westTurnWall, eastTurnWall);
            foreach (BoxCollider2D platform in oneWaySurfaces) ConfigureOneWay(platform);
            ConfigureOneWay(crownSurface);
            guardianHome = guardian.transform.position;
            crownStoneHome = crownStone.transform.position;
            crownSurfaceHome = crownSurface.transform.position;
            crownBody = crownSurface.gameObject.AddComponent<Rigidbody2D>();
            crownBody.bodyType = RigidbodyType2D.Kinematic;
            foreach (BreakableSurface surface in breakableSurfaces)
            {
                surface.bounds = surface.collider.bounds;
                if (surface.stone) surface.stoneTint = surface.stone.color;
            }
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
            hudFont = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Arial" }, 18);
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
                    current.BattleStart = now;
                    Begin(Attack.Entrance, current, now);
                }
                else if (current.PausedAt > 0d)
                {
                    double pause = now - current.PausedAt;
                    current.StartTime += pause;
                    current.BattleStart += pause;
                    if (current.LastHitAt > 0d) current.LastHitAt += pause;
                    if (current.RageAt > 0d) current.RageAt += pause;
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
        }

        private static float TimeInAttack(BossState current, double serverTime)
            => current.Attack == Attack.Inactive ? 0f :
                Mathf.Max(0f, (float)((current.PausedAt > 0d ? current.PausedAt : serverTime) - current.StartTime));

        private static bool Enraged(BossState current) => current.Hits >= EnrageHits && current.Hits < MaxHits;

        private static float BattleTime(BossState current, double now)
        {
            if (current.Attack == Attack.Inactive) return 0f;
            double time = current.PausedAt > 0d ? current.PausedAt : now;
            if (current.Attack == Attack.Defeated) time = current.LastHitAt;
            return Mathf.Max(0f, (float)(time - current.BattleStart));
        }

        private static float BossX(float time)
        {
            float leg = CrownDwell + CrownTravel;
            float phase = Mathf.Repeat(time, leg * 2f);
            float side = phase < leg ? -1f : 1f;
            float progress = Mathf.Repeat(phase, leg);
            return side * CrownStop * (1f - 2f * Mathf.SmoothStep(0f, 1f, (progress - CrownDwell) / CrownTravel));
        }

        private static bool CrownOpen(BossState current, float battleTime, double now)
        {
            if (current.Attack == Attack.Defeated) return true;
            return current.Attack == Attack.Sweep && (current.LastHitAt <= 0d || now - current.LastHitAt >= .75d) &&
                Mathf.Repeat(battleTime, CrownDwell + CrownTravel) < CrownDwell;
        }

        private static float SweepWarning(BossState current) =>
            (current.Tempo == SweepTempo.Quick ? 1.15f : 1.55f) + (current.DoubleSweep ? .16f : 0f) + current.SweepDelay;
        private static float SweepSpeed(BossState current) => current.Tempo == SweepTempo.Quick ? 17f : 13f;
        private static float SweepDirection(BossState current) => current.Left ? -1f : 1f;
        private static float SweepFinish(BossState current) =>
            SweepWarning(current) + 2f * SweepEnd / SweepSpeed(current);
        private static float SweepX(BossState current, float time) =>
            Mathf.Min(SweepEnd, -SweepEnd + Mathf.Max(0f, time - SweepWarning(current)) * SweepSpeed(current)) *
            SweepDirection(current);
        private static bool SweepIsLive(BossState current, float time) =>
            current.Attack == Attack.Sweep && time >= SweepWarning(current) && time < SweepFinish(current);

        private static bool IsSweepTarget(BossState current, Bounds surface) =>
            current.DoubleSweep && current.Hits < MaxHits && Mathf.Abs(surface.max.y - current.TargetY) <= .35f;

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
            float battleTime = BattleTime(current, now);
            Bounds player = playerCollider.bounds;

            if (current.Attack == Attack.Defeated)
            {
                if (time >= 1f && (jump.IsGrounded() || time >= 2f)) character.TryClearStage();
                return;
            }

            UpdateFractures(ref current, now, time);
            if (player.max.y < -3.2f || HitsAttack(current, time, player) || HitsBarrage(current, battleTime, player))
            {
                character.TryFailStage();
                return;
            }

            CheckCrownLanding(ref current, now, player);
            battleTime = BattleTime(current, now);
            ApplyArena(current, battleTime);
            crownBody.MovePosition(crownSurfaceHome + Vector2.right * BossX(battleTime));

            if (current.Attack == Attack.Entrance && time >= 1.8f ||
                current.Attack == Attack.Sweep && time >= SweepFinish(current) + SweepRecovery + 1.7f)
                BeginSweep(current, now, battleTime);
        }

        private void BeginSweep(BossState current, double now, float battleTime)
        {
            bool firstDoubleSweep = Enraged(current) && !current.DoubleSweep;
            current.DoubleSweep = Enraged(current);
            current.Tempo = UnityEngine.Random.value < .5f ? SweepTempo.Quick : SweepTempo.Delayed;
            current.Left = !current.Left;
            current.TargetY = 0f;
            current.SweepDelay = 0f;

            if (!firstDoubleSweep)
            {
                float feet = playerCollider.bounds.min.y;
                float nearest = Mathf.Abs(feet);
                foreach (BreakableSurface surface in breakableSurfaces)
                {
                    if (!surface.collider.enabled) continue;
                    float distance = Mathf.Abs(feet - surface.bounds.max.y);
                    if (distance >= nearest) continue;
                    nearest = distance;
                    current.TargetY = surface.bounds.max.y;
                }
            }

            if (BlocksSweepJump(current, battleTime))
            {
                current.SweepDelay = .65f;
                if (BlocksSweepJump(current, battleTime)) current.SweepDelay = 1.20f;
            }
            Begin(Attack.Sweep, current, now);
        }

        private bool BlocksSweepJump(BossState current, float battleTime)
        {
            const float turnEdge = 17.1f;
            float direction = body.linearVelocity.x < 0f ? -1f : 1f;
            float runPhase = turnEdge + direction * body.position.x;
            float clearHeight = current.TargetY + (current.DoubleSweep ? DoubleSweepTop : SingleSweepTop);
            float finish = SweepFinish(current);
            for (float time = SweepWarning(current); time < finish; time += .10f)
            {
                float handX = SweepX(current, time);
                float runnerX = (Mathf.PingPong(runPhase + 4f * time, 2f * turnEdge) - turnEdge) * direction;
                if (Mathf.Abs(handX - runnerX) > 2.7f) continue;

                for (int i = 0; i < BarrageOrbs; i++)
                {
                    if (!TryGetBarrageOrb(current, battleTime + time, i, false, out Vector2 orb, out bool armed) || !armed)
                        continue;
                    if (Mathf.Abs(orb.x - runnerX) < 2f &&
                        orb.y + BarrageRadius >= clearHeight && orb.y - BarrageRadius < clearHeight + 1.28f)
                        return true;
                }
            }
            return false;
        }

        private void UpdateFractures(ref BossState current, double now, float time)
        {
            int fractures = now >= current.RepairAt ? 0 : current.Fractures;
            if (SweepIsLive(current, time) && current.DoubleSweep)
            {
                for (int i = 0; i < breakableSurfaces.Length; i++)
                {
                    Bounds bounds = breakableSurfaces[i].bounds;
                    if (IsSweepTarget(current, bounds) && time >= SweepArrival(current, bounds)) fractures |= 1 << i;
                }
                if (fractures != current.Fractures) current.RepairAt = now + 5.8d;
            }
            if (fractures == current.Fractures) return;
            current.Fractures = fractures;
            CurrentState = current;
        }

        private void ApplyArena(BossState current, float battleTime)
        {
            if (crownSurface) crownSurface.enabled = CrownOpen(current, battleTime, current.BattleStart + battleTime);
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
        }

        private void CheckCrownLanding(ref BossState current, double now, Bounds player)
        {
            if (!crownSurface.enabled)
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
            jump.ResetForStageRestart();
            body.linearVelocity = new Vector2(body.linearVelocity.x, 5.6f);
            permissions.TryRecover(true, default);
        }

        private static void ApplyCrownHit(ref BossState current, double now)
        {
            current.Hits++;
            current.LastHitAt = now;
            if (current.Hits == EnrageHits) current.RageAt = now;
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
            float top = current.TargetY + (current.DoubleSweep ? DoubleSweepTop : SingleSweepTop);
            return player.max.x > x - SweepHalfWidth && player.min.x < x + SweepHalfWidth &&
                player.min.y < top && player.max.y > current.TargetY + SweepBottom;
        }

        private static BarragePattern BarrageForWave(int wave) => (BarragePattern)(Mathf.Max(0, wave) % 4);

        private static bool TryGetBarrageHeading(BarragePattern pattern, int wave, int index,
            out float angle, out float delay, out bool shortBranch)
        {
            angle = delay = 0f;
            shortBranch = false;
            if (pattern is BarragePattern.Line or BarragePattern.Spiral)
            {
                int step = index / 2;
                if (step >= (pattern == BarragePattern.Line ? 5 : 11)) return false;
                angle = index % 2 * Mathf.PI;
                if (pattern == BarragePattern.Spiral)
                    angle += .20f + step * .47f * ((wave / 4) % 2 == 0 ? 1f : -1f);
                delay = step * (pattern == BarragePattern.Line ? .24f : .15f);
                return true;
            }

            int ray = index % 4;
            int trail = index / 4;
            if (trail >= (pattern == BarragePattern.Cross ? 4 : 5)) return false;
            angle = Mathf.PI * (.25f + ray * .5f);
            shortBranch = pattern == BarragePattern.Lightning && ray % 2 == 0;
            delay = trail * (pattern == BarragePattern.Cross ? .28f : .23f);
            return true;
        }

        private static bool TryGetBarrageOrb(BossState current, float battleTime, int index, bool preview,
            out Vector2 orb, out bool armed)
        {
            orb = default;
            armed = false;
            if (current.Attack is Attack.Inactive or Attack.Defeated) return false;
            int wave = Mathf.FloorToInt(battleTime / BarrageInterval) - index / BarrageOrbsPerWave;
            if (wave < 0) return false;

            int shot = index % BarrageOrbsPerWave;
            BarragePattern pattern = BarrageForWave(wave);
            if (!TryGetBarrageHeading(pattern, wave, shot, out float angle, out float delay, out bool shortBranch))
                return false;

            float waveStart = wave * BarrageInterval + BarrageWarning;
            Vector2 heading = new(Mathf.Cos(angle), Mathf.Sin(angle));
            if (preview)
            {
                int rays = pattern is BarragePattern.Cross or BarragePattern.Lightning ? 4 : 2;
                if (index >= rays || battleTime >= waveStart) return false;
                orb = new Vector2(BossX(battleTime), BarrageFaceY) + heading * .45f;
                return true;
            }

            float launchTime = waveStart + delay;
            float travel = battleTime - launchTime;
            if (travel < 0f || travel > 5.15f) return false;
            bool ragePacket = current.RageAt > 0d && current.BattleStart + waveStart >= current.RageAt;
            float distance = travel * BarrageSpeed;
            if (ragePacket && distance > RageBarrageRange || shortBranch && distance > 6.2f) return false;
            Vector2 offset;
            if (pattern == BarragePattern.Lightning)
            {
                const float bendLength = 1.05f, bendWidth = 1.34f;
                const float slope = bendWidth / bendLength;
                float forward = distance / Mathf.Sqrt(1f + slope * slope);
                float bend = Mathf.PingPong(.5f + forward / bendLength, 1f) - .5f;
                offset = heading * forward + new Vector2(-heading.y, heading.x) * (bend * bendWidth);
            }
            else offset = heading * distance;

            // Once fired, a projectile keeps its own launch position as the guardian moves.
            orb = new Vector2(BossX(launchTime), BarrageFaceY) + offset;
            armed = travel >= (ragePacket ? RageBarrageArmTime : BarrageArmTime);
            return Mathf.Abs(orb.x) <= ArenaEdge + .55f && orb.y >= -1.25f && orb.y < 15.7f;
        }

        private static bool HitsBarrage(BossState current, float battleTime, Bounds player)
        {
            for (int i = 0; i < BarrageOrbs; i++)
            {
                if (!TryGetBarrageOrb(current, battleTime, i, false, out Vector2 orb, out bool armed) || !armed) continue;
                Vector2 closest = new(Mathf.Clamp(orb.x, player.min.x, player.max.x),
                    Mathf.Clamp(orb.y, player.min.y, player.max.y));
                if ((closest - orb).sqrMagnitude < BarrageRadius * BarrageRadius) return true;
            }
            return false;
        }

        private void DrawBarrage(BossState current, float battleTime)
        {
            int wave = Mathf.FloorToInt(battleTime / BarrageInterval);
            for (int i = 0; i < barrage.Length; i++)
            {
                Color tint = BarrageForWave(wave - i / BarrageOrbsPerWave) switch
                {
                    BarragePattern.Cross => new Color(1f, .57f, .78f),
                    BarragePattern.Spiral => new Color(.52f, .91f, 1f),
                    BarragePattern.Line => new Color(1f, .69f, .28f),
                    _ => new Color(.85f, .69f, 1f)
                };
                bool live = TryGetBarrageOrb(current, battleTime, i, false, out Vector2 orb, out bool armed);
                bool preview = !live && TryGetBarrageOrb(current, battleTime, i, true, out orb, out _);
                if (!armed) tint.a = preview ? .30f : .48f;
                SetMark(barrage[i], live || preview, orb, Vector2.one * (live ? .55f : .42f), tint);
            }
        }

        private void LateUpdate()
        {
            BossState current = IsStageActive ? CurrentState : default;
            float time = IsStageActive ? TimeInAttack(current, StageTime) : 0f;
            float battleTime = BattleTime(current, IsStageActive ? StageTime : 0d);
            float bossX = BossX(battleTime);
            if (!OwnsStage)
            {
                crownBody.position = crownSurfaceHome + Vector2.right * bossX;
                ApplyArena(current, battleTime);
            }

            guardian.transform.position = guardianHome + Vector2.right * bossX;
            crownStone.transform.position = crownStoneHome + Vector2.right * bossX;
            bool sweep = current.Attack == Attack.Sweep;
            bool charging = sweep && time < SweepWarning(current);
            bool live = SweepIsLive(current, time);
            bool hurt = current.Attack == Attack.Defeated;
            float pulse = .5f + .5f * Mathf.Sin(time * 19f);

            DrawHand(leftFist, LeftHome + Vector2.right * bossX, current, time, current.Left, hurt);
            DrawHand(rightFist, RightHome + Vector2.right * bossX, current, time, !current.Left, hurt);
            DrawSweepEffects(current, time, pulse, charging, live);
            DrawBarrage(current, battleTime);
            foreach (BreakableSurface surface in breakableSurfaces)
            {
                if (!surface.stone) continue;
                surface.stone.color = charging && IsSweepTarget(current, surface.bounds)
                    ? Color.Lerp(surface.stoneTint, EnrageColor, .32f + .50f * pulse) : surface.stoneTint;
            }

            if (guardian)
                guardian.color = current.Attack == Attack.Defeated ? new Color(.44f, .39f, .44f) :
                    current.LastHitAt > 0d && current.BattleStart + battleTime - current.LastHitAt < .18d ? new Color(1f, .77f, .52f) :
                    Enraged(current) ? Color.Lerp(Color.white, EnrageColor, .37f + .22f * pulse) : Color.white;
            if (crownStone)
                crownStone.color = crownSurface.enabled ? Color.Lerp(WeakColor, Color.white, pulse) :
                    new Color(.42f, .52f, .51f);
            if (arenaCamera)
                arenaCamera.orthographicSize = Mathf.Max(8.9f, (ArenaEdge + 1f) / Mathf.Max(.5f, arenaCamera.aspect));
            UpdateAudio(current, live || hurt);
        }

        private static void DrawHand(SpriteRenderer fist, Vector2 home, BossState current, float time,
            bool leadingHand, bool hurt)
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
                Vector2 target = new(SweepX(current, time), current.TargetY + bottom);
                Vector2 attackSize = new(SweepHalfWidth * 2f, top - bottom);
                float windup = Mathf.SmoothStep(0f, 1f, time / SweepWarning(current));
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
            float x = live ? SweepX(current, time) : 0f;
            float width = live ? SweepHalfWidth * 2f : 2f * ArenaEdge;
            Color low = doubleSweep ? EnrageColor : WarningColor;
            float lowerTop = doubleSweep ? DoubleSweepSeam : SingleSweepTop;
            DrawBand(lowerSweepMark, charging || live, x, current.TargetY, width,
                SweepBottom, lowerTop, low, live ? .55f : .13f + .13f * pulse);
            DrawBand(upperSweepMark, doubleSweep && (charging || live), x, current.TargetY, width,
                DoubleSweepSeam, DoubleSweepTop, new Color(1f, .56f, .22f), live ? .48f : .14f + .16f * pulse);

            bool open = crownSurface.enabled && pulse > .62f;
            Vector2 flash = live ? new Vector2(x, current.TargetY + lowerTop * .64f) : (Vector2)crownStone.transform.position;
            SetMark(strikeFlash, live || open, flash, Vector2.one * (live ? 2.3f : 1.3f),
                live ? (doubleSweep ? EnrageColor : WarningColor) : WeakColor);

            for (int i = 0; i < sparks.Length; i++)
            {
                float height = doubleSweep && i % 2 == 1
                    ? Mathf.Lerp(DoubleSweepSeam, DoubleSweepTop, (i % 5 + 1) / 6f)
                    : Mathf.Lerp(SweepBottom, lowerTop, (i % 5 + 1) / 6f);
                float sparkX = x - direction * (.18f + i * .36f);
                bool visible = live && sparkX * direction >= -SweepEnd;
                Color tint = i % 3 == 0 ? new Color(1f, .89f, .47f) : low;
                tint.a = (.65f + .35f * pulse) * (1f - i * .062f);
                SetMark(sparks[i], visible, new Vector2(sparkX, current.TargetY + height),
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
            if (!IsSweepTarget(current, surface)) return false;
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
                Attack.Entrance => "보스가 멈추면 빛나는 왕관을 위에서 밟으세요",
                Attack.Sweep when current.DoubleSweep && TimeInAttack(current, StageTime) < SweepFinish(current)
                    => "벽에서 벽까지 두 손 휩쓸기 · 공중에서 한 번 더 뛰세요",
                _ when crownSurface.enabled && current.Attack != Attack.Defeated
                    => "왕관이 열렸어요 · 멈춘 쪽 왕관을 밟으세요",
                Attack.Sweep when Enraged(current) => "광폭화 · 다음 휩쓸기부터 두 손이 나옵니다",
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
