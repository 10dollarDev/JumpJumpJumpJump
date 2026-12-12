using System;
using JumpJumpJumpJump.Networking;
using Unity.Netcode;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    [RequireComponent(typeof(SharedCharacterNetworkController))]
    public sealed class C3SentinelBossController : NetworkBehaviour
    {
        private enum Attack : byte { Inactive, Entrance, Slam, Volley, Stagger, Defeated, Enrage }
        private enum VolleyPattern : byte { Ground, Arc, Cross }

        private struct BossState : INetworkSerializable, IEquatable<BossState>
        {
            public Attack Attack;
            public int Hits;
            public bool Left;
            public bool FollowUp;
            public VolleyPattern Pattern;
            public double StartTime;
            public double PausedAt;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Attack);
                serializer.SerializeValue(ref Hits);
                serializer.SerializeValue(ref Left);
                serializer.SerializeValue(ref FollowUp);
                serializer.SerializeValue(ref Pattern);
                serializer.SerializeValue(ref StartTime);
                serializer.SerializeValue(ref PausedAt);
            }

            public bool Equals(BossState other) =>
                Attack == other.Attack && Hits == other.Hits && Left == other.Left &&
                FollowUp == other.FollowUp && Pattern == other.Pattern &&
                StartTime == other.StartTime && PausedAt == other.PausedAt;
        }

        private const int MaxHits = 10;
        private const int EnrageHits = 6;
        private const int VolleyWaves = 3;
        private const float ArenaEdge = 13.4f;
        private const float VolleyOriginX = 2.15f;
        private const float EnrageTime = 1.2f;
        private const float OrbRadius = .25f;
        private const float SlamHalfWidth = 1.03f;
        private const float SlamDropTime = .22f;
        private const float SlamImpactTime = .29f;
        private const float SlamLiftTime = .48f;
        private static readonly Vector2 LeftHome = new(-5.45f, 4.5f);
        private static readonly Vector2 RightHome = new(5.45f, 4.5f);
        private static readonly Color WarningColor = new(1f, .62f, .15f, 1f);
        private static readonly Color WeakColor = new(.69f, 1f, .91f, 1f);
        private static readonly Color EnrageColor = new(1f, .39f, .32f, 1f);

        [SerializeField] private SpriteRenderer guardian;
        [SerializeField] private SpriteRenderer leftFist;
        [SerializeField] private SpriteRenderer rightFist;
        [SerializeField] private SpriteRenderer crownStone;
        [SerializeField] private BoxCollider2D crownSurface;
        [SerializeField] private BoxCollider2D[] oneWaySurfaces = Array.Empty<BoxCollider2D>();
        [SerializeField] private Collider2D westTurnWall, eastTurnWall;
        [SerializeField] private SpriteRenderer slamMark;
        [SerializeField] private SpriteRenderer slamColumn;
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
        private Collider2D playerCollider;
        private AudioSource audioSource;
        private Font hudFont;
        private GUIStyle hintStyle;
        private SharedGamePhase previousPhase = SharedGamePhase.Loading;
        private bool descendingAboveCrown;
        private bool impactPlayed;
        private Attack lastVisualAttack;
        private double lastVisualStart;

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
            }
            else if (phase == SharedGamePhase.Playing)
            {
                if (current.Attack == Attack.Inactive)
                    Begin(Attack.Entrance, current, now);
                else if (current.PausedAt > 0d)
                {
                    current.StartTime += now - current.PausedAt;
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
        private static float SlamWarning(BossState current) => Enraged(current) ? .76f : 1.14f - .045f * current.Hits;
        private static float VolleySpeed(BossState current) => Enraged(current) ? 6.5f : 4.65f + .22f * current.Hits;
        private static float VolleyWarning(BossState current) => Enraged(current) ? .68f : .92f;
        private static float VolleySpacing(BossState current)
        {
            float spacing = current.Pattern == VolleyPattern.Ground ? .68f : .57f;
            return Enraged(current) ? spacing * .82f : spacing;
        }
        private static float SideDelay(BossState current) => current.Pattern == VolleyPattern.Cross ? .27f : 0f;
        private static float SlamX(BossState current) => current.Left ? -6.45f : 6.45f;

        private void FixedUpdate()
        {
            if (!IsStageActive || !OwnsStage || character.Phase != SharedGamePhase.Playing) return;
            double now = StageTime;
            BossState current = CurrentState;
            float time = TimeInAttack(current, now);
            Bounds player = playerCollider.bounds;

            if (current.Attack == Attack.Defeated)
            {
                if (time >= 1f && (jump.IsGrounded() || time >= 2f)) character.TryClearStage();
                return;
            }
            if (player.max.y < -2.5f || HitsAttack(current, time, player))
            {
                character.TryFailStage();
                return;
            }
            if (CheckCrownLanding(current, now, player)) return;

            switch (current.Attack)
            {
                case Attack.Entrance when time >= 1.85f:
                    BeginOpening(current, now);
                    break;
                case Attack.Slam when time >= SlamWarning(current) + SlamDropTime + SlamImpactTime + SlamLiftTime:
                    if (!current.FollowUp && UnityEngine.Random.value < (Enraged(current) ? .75f : .25f))
                    {
                        current.FollowUp = true;
                        current.Left = !current.Left;
                        Begin(Attack.Slam, current, now);
                    }
                    else BeginVolley(current, now, false);
                    break;
                case Attack.Volley when time >= VolleyWarning(current) + SideDelay(current) + (VolleyWaves - 1) * VolleySpacing(current)
                        + (ArenaEdge + .45f - VolleyOriginX) / VolleySpeed(current):
                    if (!current.FollowUp && UnityEngine.Random.value < (Enraged(current) ? .55f : .25f))
                        BeginVolley(current, now, true);
                    else
                    {
                        current.FollowUp = false;
                        current.Left = UnityEngine.Random.value < .5f;
                        Begin(Attack.Slam, current, now);
                    }
                    break;
                case Attack.Enrage when time >= EnrageTime:
                case Attack.Stagger when time >= .95f:
                    BeginOpening(current, now);
                    break;
            }
        }

        private void BeginOpening(BossState current, double now)
        {
            current.FollowUp = false;
            current.Left = UnityEngine.Random.value < .5f;
            if (UnityEngine.Random.value < .5f) Begin(Attack.Slam, current, now);
            else BeginVolley(current, now, false);
        }

        private void BeginVolley(BossState current, double now, bool followUp)
        {
            current.FollowUp = followUp;
            current.Left = UnityEngine.Random.value < .5f;
            current.Pattern = (VolleyPattern)(((int)current.Pattern + UnityEngine.Random.Range(1, 3)) % 3);
            Begin(Attack.Volley, current, now);
        }

        private bool CheckCrownLanding(BossState current, double now, Bounds player)
        {
            if (!crownSurface) return false;
            Bounds surface = crownSurface.bounds;
            if (player.min.y > surface.max.y + .12f) descendingAboveCrown = true;
            if (!descendingAboveCrown || !jump.IsGrounded()) return false;
            descendingAboveCrown = false;
            bool onCrown = Mathf.Abs(player.min.y - surface.max.y) < .09f &&
                player.center.x >= surface.min.x - .06f && player.center.x <= surface.max.x + .06f;
            if (!onCrown || current.Attack is Attack.Stagger or Attack.Enrage) return false;

            current.Hits++;
            jump.ResetForStageRestart();
            body.linearVelocity = new Vector2(body.linearVelocity.x, 5.6f);
            permissions.TryRecover(true, default);
            Begin(current.Hits >= MaxHits ? Attack.Defeated : current.Hits == EnrageHits ? Attack.Enrage : Attack.Stagger, current, now);
            return true;
        }

        private static bool HitsAttack(BossState current, float time, Bounds player)
        {
            if (current.Attack == Attack.Slam)
            {
                float strikeTime = time - SlamWarning(current);
                if (strikeTime < 0f || strikeTime >= SlamDropTime + SlamImpactTime) return false;
                Vector2 fist = FistPosition(current, time);
                return player.max.x > fist.x - SlamHalfWidth && player.min.x < fist.x + SlamHalfWidth &&
                    player.min.y < fist.y + 1.08f && player.max.y > fist.y + .05f;
            }
            if (current.Attack != Attack.Volley) return false;
            for (int wave = 0; wave < VolleyWaves; wave++)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    if (!TryGetOrb(current, time, wave, side, out Vector2 orb)) continue;
                    Vector2 closest = new(Mathf.Clamp(orb.x, player.min.x, player.max.x),
                        Mathf.Clamp(orb.y, player.min.y, player.max.y));
                    if ((closest - orb).sqrMagnitude < OrbRadius * OrbRadius) return true;
                }
            }
            return false;
        }

        private static bool TryGetOrb(BossState current, float time, int wave, int side, out Vector2 orb)
        {
            bool delayed = side == (current.Left ? 1 : -1);
            float travel = time - VolleyWarning(current) - wave * VolleySpacing(current)
                - (delayed ? SideDelay(current) : 0f);
            float x = VolleyOriginX + travel * VolleySpeed(current);
            float progress = Mathf.InverseLerp(VolleyOriginX, ArenaEdge + .45f, x);
            float y = current.Pattern switch
            {
                VolleyPattern.Arc => wave == 1
                    ? 3.25f - Mathf.Sin(progress * Mathf.PI) * 1.85f
                    : .77f + Mathf.Sin(progress * Mathf.PI) * (wave == 0 ? 2.6f : 1.8f),
                VolleyPattern.Cross => wave == 2 ? (delayed ? 2.35f : 1.35f)
                    : (wave == 0) == delayed ? 2.95f : .55f,
                _ => wave == 1 ? 2.85f : .53f
            };
            orb = new Vector2(x * side, y);
            return travel >= 0f && x <= ArenaEdge + .45f;
        }

        private static Vector2 FistPosition(BossState current, float time)
        {
            float warning = SlamWarning(current);
            Vector2 home = current.Left ? LeftHome : RightHome;
            Vector2 overhead = new(SlamX(current), 6.32f);
            Vector2 floor = new(SlamX(current), .05f);
            if (time < warning)
                return Vector2.Lerp(home, overhead, Mathf.SmoothStep(0f, 1f, time / (warning * .58f)));
            time -= warning;
            if (time < SlamDropTime)
                return Vector2.Lerp(overhead, floor, Mathf.SmoothStep(0f, 1f, time / SlamDropTime));
            time -= SlamDropTime;
            if (time < SlamImpactTime) return floor;
            return Vector2.Lerp(floor, home, Mathf.SmoothStep(0f, 1f, (time - SlamImpactTime) / SlamLiftTime));
        }

        private void LateUpdate()
        {
            BossState current = IsStageActive ? CurrentState : default;
            float time = IsStageActive ? TimeInAttack(current, StageTime) : 0f;
            bool slam = current.Attack == Attack.Slam;
            bool hit = current.Attack is Attack.Stagger or Attack.Defeated;
            Vector2 left = slam && current.Left ? FistPosition(current, time) : LeftHome;
            Vector2 right = slam && !current.Left ? FistPosition(current, time) : RightHome;
            DrawFist(leftFist, left, hit);
            DrawFist(rightFist, right, hit);

            float strikeTime = time - SlamWarning(current);
            bool warning = slam && strikeTime < 0f;
            bool impact = slam && strikeTime >= SlamDropTime && strikeTime <= SlamDropTime + .25f;
            bool chargingVolley = current.Attack == Attack.Volley && time < VolleyWarning(current);
            bool enrageWarning = current.Attack == Attack.Enrage;
            Color volleyTint = current.Pattern switch
            {
                VolleyPattern.Arc => new Color(.68f, 1.12f, 1.4f),
                VolleyPattern.Cross => new Color(1.18f, .75f, 1.1f),
                _ => new Color(1.15f, 1.04f, .82f)
            };
            float pulse = .5f + .5f * Mathf.Sin(time * 14f);
            SetMark(slamMark, warning || impact, new Vector2(SlamX(current), .075f),
                new Color(1f, .53f, .16f, warning ? .58f + .35f * pulse : 1f));
            SetMark(slamColumn, warning, new Vector2(SlamX(current), 3.2f),
                new Color(.99f, .48f, .21f, .12f + .14f * pulse));
            Vector2 flashPosition = impact ? new Vector2(SlamX(current), .68f) :
                chargingVolley ? new Vector2(0f, 2.7f) : new Vector2(0f, 5.47f);
            Color volleyFlash = new(volleyTint.r, volleyTint.g, volleyTint.b, .42f + pulse * .45f);
            SetMark(strikeFlash, impact || chargingVolley || enrageWarning || (hit && time < .30f), flashPosition,
                enrageWarning ? EnrageColor : chargingVolley ? volleyFlash : WarningColor);

            if (guardian)
            {
                Color color = current.Attack == Attack.Defeated ? new Color(.46f, .43f, .48f) :
                    current.Attack == Attack.Stagger && time < .16f ? new Color(1f, .77f, .54f) :
                    Enraged(current) ? Color.Lerp(Color.white, EnrageColor, enrageWarning ? .36f + .44f * pulse : .36f) : Color.white;
                guardian.color = color;
            }
            if (crownStone)
                crownStone.color = hit || enrageWarning ? new Color(.46f, .59f, .55f) : Color.Lerp(WeakColor, Color.white, pulse);
            for (int i = 0; i < orbs.Length; i++)
            {
                if (!orbs[i]) continue;
                Vector2 orb = default;
                bool visible = current.Attack == Attack.Volley && TryGetOrb(current, time, i / 2, i % 2 == 0 ? -1 : 1, out orb);
                SetMark(orbs[i], visible, orb, volleyTint);
            }
            if (arenaCamera)
                arenaCamera.orthographicSize = Mathf.Max(6.35f, 14.15f / Mathf.Max(.5f, arenaCamera.aspect));
            UpdateAudio(current, impact || enrageWarning || (hit && time < .30f));
        }

        private static void DrawFist(SpriteRenderer fist, Vector2 location, bool hit)
        {
            if (!fist) return;
            if (hit) location += Vector2.down * .45f;
            fist.transform.position = new Vector3(location.x, location.y, 0f);
            fist.color = hit ? new Color(.78f, .68f, .67f) : Color.white;
        }

        private static void SetMark(SpriteRenderer sprite, bool visible, Vector2 position, Color color)
        {
            if (!sprite) return;
            sprite.enabled = visible;
            if (!visible) return;
            sprite.transform.position = new Vector3(position.x, position.y, 0f);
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
            audioSource.panStereo = current.Attack == Attack.Slam ? (current.Left ? -.55f : .55f) : 0f;
            audioSource.pitch = current.Attack == Attack.Slam ? .87f : 1.15f;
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
                Attack.Entrance => "발판을 올라 머리 위 청록색 돌을 밟으세요",
                Attack.Enrage => "광폭화 · 주먹과 탄막이 더 빠르게 이어집니다",
                Attack.Volley => current.Pattern switch
                {
                    VolleyPattern.Arc => "포물선 탄막 · 탄이 오르내리는 높이를 보세요",
                    VolleyPattern.Cross => "교차 탄막 · 양쪽에서 높이를 엇갈려 쏩니다",
                    _ => "지면 파동 · 낮고 높은 탄이 번갈아 옵니다"
                },
                _ => null
            };
            if (message != null)
            {
                float hintWidth = Mathf.Min(Screen.width - 20f, 560f);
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
