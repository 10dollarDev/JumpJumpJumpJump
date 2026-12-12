using System;
using JumpJumpJumpJump.Networking;
using Unity.Netcode;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    [RequireComponent(typeof(SharedCharacterNetworkController))]
    public sealed class C2WolfChaseDirector : NetworkBehaviour
    {
        [Serializable]
        private sealed class WolfArt
        {
            public SpriteRenderer sprite = null;
            public Sprite[] runFrames = Array.Empty<Sprite>();
        }

        private enum Beat : byte
        {
            Ready, UpperChase, DropGate, MiddleChase, Tunnel, LowerChase,
            Bridge, GalleryChase, GalleryTunnel, FinalApproach, Pincer, Impact, ExitOpen
        }

        private enum Checkpoint : byte { Start, Middle, Bridge, Gallery, Final }

        private struct CourseState : INetworkSerializable, IEquatable<CourseState>
        {
            public Beat Beat;
            public double StartTime;
            public double PauseTime;
            public double CollapseAt;
            public float OriginX;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Beat);
                serializer.SerializeValue(ref StartTime);
                serializer.SerializeValue(ref PauseTime);
                serializer.SerializeValue(ref CollapseAt);
                serializer.SerializeValue(ref OriginX);
            }

            public bool Equals(CourseState other) =>
                Beat == other.Beat && StartTime == other.StartTime &&
                PauseTime == other.PauseTime && CollapseAt == other.CollapseAt && OriginX == other.OriginX;
        }

        private readonly struct WolfPose
        {
            public readonly Vector2 Feet;
            public readonly bool Right;
            public readonly bool Visible;
            public readonly bool Dangerous;
            public readonly bool Stunned;

            public WolfPose(float x, float y, bool right, bool dangerous = true, bool stunned = false)
            {
                Feet = new Vector2(x, y);
                Right = right;
                Visible = true;
                Dangerous = dangerous;
                Stunned = stunned;
            }
        }

        // Spacing from the browser course, converted from its 225 px/s runner to Unity's 4 units/s.
        private const float Unit = 4f / 225f;
        private const float UpperY = (1375f - 200f) * Unit;
        private const float MiddleY = (1375f - 500f) * Unit;
        private const float LoftY = (1375f - 418f) * Unit;
        private const float BridgeY = (1375f - 790f) * Unit;
        private const float GalleryY = (1375f - 1080f) * Unit;
        private const float LowerY = 0f;
        private const float PincerEntry = 540f * Unit;
        private const float FinishX = 1352f * Unit;
        private const float RunSpeed = 4f;
        private const float ImpactPlateX = 880f * Unit;
        private const float WolfHalfWidth = 24f * Unit;
        private const float WolfHeight = 37f * Unit;
        private const float PincerOffset = 39f * Unit;
        private const float PincerSpeedA = 280f * Unit;
        private const float PincerSpeedB = 302f * Unit;
        private const float FootToCenter = .375f;
        private const float CollapseDelay = .34f;
        private const float UpperGapX = 646f * Unit;
        private const float LoftEndX = 809f * Unit;
        private const float MiddleLandingX = LoftEndX + .65f;
        private const float BridgeGapX = 706f * Unit;
        private const float GalleryLandingX = BridgeGapX + .65f;
        private const float UpperWolfStartX = 92f * Unit;
        private const float UpperWolfOpeningSpeed = 205f * Unit;
        private const float UpperWolfSprintX = 480f * Unit;
        private const float UpperWolfSprintSpeed = 234f * Unit;
        private const float MiddleWolfSpeed = 222f * Unit;
        private const float LowerWolfSpeed = 175f * Unit;
        private const float BridgeWolfSpeed = 210f * Unit;
        private const float GalleryWolfSpeed = 232f * Unit;
        private const float TunnelEntryX = 1360f * Unit;
        private const float LeftChaseEntryX = 209f * Unit;
        private const float RightCheckpointX = 1359f * Unit;
        private const float LeftCheckpointX = 404f * Unit;

        [SerializeField] private WolfArt wolfA;
        [SerializeField] private WolfArt wolfB;
        [SerializeField] private Camera stageCamera;
        [SerializeField] private SpriteRenderer vista;
        [SerializeField] private SpriteRenderer dropGate;
        [SerializeField] private Collider2D dropGateCollider;
        [SerializeField] private SpriteRenderer upperPlate;
        [SerializeField] private SpriteRenderer finalPlate;
        [SerializeField] private SpriteRenderer exitGate;
        [SerializeField] private Collider2D exitGateCollider;
        [SerializeField] private SpriteRenderer hatch;
        [SerializeField] private SpriteRenderer[] tunnelLamps = Array.Empty<SpriteRenderer>();
        [SerializeField] private SpriteRenderer[] hatchDust = Array.Empty<SpriteRenderer>();
        [SerializeField] private SpriteRenderer impactFlash;
        [SerializeField] private SpriteRenderer checkpointLamp;
        [SerializeField] private SpriteRenderer middleCheckpointLamp;
        [SerializeField] private SpriteRenderer bridgeCheckpointLamp;
        [SerializeField] private SpriteRenderer galleryCheckpointLamp;
        [SerializeField] private SpriteRenderer[] galleryLamps = Array.Empty<SpriteRenderer>();
        [SerializeField] private BoxCollider2D[] loftSurfaces = Array.Empty<BoxCollider2D>();
        [SerializeField] private BoxCollider2D crumbleDeck;
        [SerializeField] private SpriteRenderer crumbleStone;
        [SerializeField] private SpriteRenderer crumbleCrack;
        [SerializeField] private SpriteRenderer crumbleTimer;
        [SerializeField] private SpriteRenderer[] crumbleDust = Array.Empty<SpriteRenderer>();
        [SerializeField] private AudioClip pawstep;
        [SerializeField] private AudioClip stoneImpact;

        private readonly NetworkVariable<CourseState> course = new();
        private CourseState localState;
        private bool IsStageActive => character.IsLocalPlaytest || IsSpawned;
        private bool OwnsStage => character.IsLocalPlaytest || IsServer;
        private double StageTime => character.IsLocalPlaytest ? Time.timeAsDouble : NetworkManager.ServerTime.Time;
        private CourseState CurrentState
        {
            get => character.IsLocalPlaytest ? localState : course.Value;
            set
            {
                if (character.IsLocalPlaytest) localState = value;
                else course.Value = value;
            }
        }
        private SharedCharacterNetworkController character;
        private PlayerMove movement;
        private PlayerJump jump;
        private JumpPermissionManager permissions;
        private Collider2D playerCollider;
        private Rigidbody2D body;
        private AudioSource stepsAudio;
        private AudioSource impactAudio;
        private Checkpoint checkpoint;
        private bool restoringCheckpoint;
        private bool cameraNeedsSnap = true;
        private SharedGamePhase previousPhase = SharedGamePhase.Loading;
        private Beat lastPresentationBeat;
        private float nextFootstep;
        private Vector3 crumbleRest;
        private Vector3 crumbleCrackRest;
        private Vector3 crumbleTimerRest;
        private Vector3 crumbleTimerScale;
        private bool playedCollapse;
        private bool usedLoft;
        private Font cueFont;
        private GUIStyle cueStyle;
        private Vector3 dropGateClosed;
        private Vector3 exitGateClosed;
        private Vector3 hatchClosed;
        private Vector3 upperPlateRest;
        private Vector3 finalPlateRest;

        private void Awake()
        {
            character = GetComponent<SharedCharacterNetworkController>();
            movement = GetComponent<PlayerMove>();
            jump = GetComponent<PlayerJump>();
            permissions = GetComponent<JumpPermissionManager>();
            playerCollider = GetComponent<Collider2D>();
            body = GetComponent<Rigidbody2D>();
            if (dropGate) dropGateClosed = dropGate.transform.position;
            if (exitGate) exitGateClosed = exitGate.transform.position;
            if (hatch) hatchClosed = hatch.transform.position;
            if (upperPlate) upperPlateRest = upperPlate.transform.position;
            if (finalPlate) finalPlateRest = finalPlate.transform.position;
            if (crumbleStone) crumbleRest = crumbleStone.transform.position;
            if (crumbleCrack) crumbleCrackRest = crumbleCrack.transform.position;
            if (crumbleTimer)
            {
                crumbleTimerRest = crumbleTimer.transform.position;
                crumbleTimerScale = crumbleTimer.transform.localScale;
            }
            foreach (BoxCollider2D loft in loftSurfaces)
            {
                if (!loft) continue;
                PlatformEffector2D effector = loft.GetComponent<PlatformEffector2D>();
                if (!effector) effector = loft.gameObject.AddComponent<PlatformEffector2D>();
                effector.useOneWay = true;
                effector.useOneWayGrouping = true;
                effector.surfaceArc = 140f;
                loft.usedByEffector = true;
            }
            cueFont = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Arial" }, 18);
            stepsAudio = gameObject.AddComponent<AudioSource>();
            impactAudio = gameObject.AddComponent<AudioSource>();
            stepsAudio.playOnAwake = false;
            impactAudio.playOnAwake = false;
        }

        private void Start()
        {
            if (character.IsLocalPlaytest) character.StageStateChanged += OnPhaseChanged;
        }

        public override void OnNetworkSpawn()
        {
            character.StageStateChanged += OnPhaseChanged;
            OnPhaseChanged();
        }

        public override void OnNetworkDespawn()
        {
            character.StageStateChanged -= OnPhaseChanged;
        }

        private void OnPhaseChanged()
        {
            SharedGamePhase phase = character.Phase;
            if (phase == previousPhase) return;
            previousPhase = phase;
            if (phase is SharedGamePhase.Retrying or SharedGamePhase.Loading) cameraNeedsSnap = true;
            if (phase == SharedGamePhase.Loading) usedLoft = false;
            if (!OwnsStage) return;

            double now = StageTime;
            CourseState state = CurrentState;
            if (phase == SharedGamePhase.Retrying)
            {
                restoringCheckpoint = true;
                CurrentState = default;
                if (crumbleDeck) crumbleDeck.enabled = true;
            }
            else if (phase == SharedGamePhase.Loading)
            {
                if (!restoringCheckpoint || (character.IsLocalPlaytest && !character.HasLocalCheckpoint)) checkpoint = Checkpoint.Start;
                CurrentState = default;
            }
            else if (phase == SharedGamePhase.Playing)
            {
                restoringCheckpoint = false;
                if (state.Beat == Beat.Ready)
                {
                    SetBeat(checkpoint switch
                    {
                        Checkpoint.Middle => Beat.MiddleChase,
                        Checkpoint.Bridge => Beat.Bridge,
                        Checkpoint.Gallery => Beat.GalleryChase,
                        Checkpoint.Final => Beat.FinalApproach,
                        _ => Beat.UpperChase
                    }, now);
                }
                else if (state.PauseTime > 0d)
                {
                    state.StartTime += now - state.PauseTime;
                    if (state.CollapseAt > 0d) state.CollapseAt += now - state.PauseTime;
                    state.PauseTime = 0d;
                    CurrentState = state;
                }
            }
            else if (state.Beat != Beat.Ready && state.PauseTime == 0d)
            {
                state.PauseTime = now;
                CurrentState = state;
            }
        }

        private void SetBeat(Beat beat, double now, float originX = 0f)
        {
            CourseState state = CurrentState;
            state.Beat = beat;
            state.StartTime = now;
            state.PauseTime = 0d;
            state.OriginX = originX;
            CurrentState = state;
        }

        private static float Elapsed(CourseState state, double now)
            => Mathf.Max(0f, (float)((state.PauseTime > 0d ? state.PauseTime : now) - state.StartTime));

        private static float PincerDuration(float originX) => Mathf.Max(.72f, (ImpactPlateX - originX) / RunSpeed);

        private void FixedUpdate()
        {
            if (!IsStageActive || !OwnsStage || character.Phase != SharedGamePhase.Playing) return;
            double now = StageTime;
            CourseState state = CurrentState;
            float time = Elapsed(state, now);
            Vector2 position = body.position;
            bool missedUpperGap = state.Beat == Beat.UpperChase && position.y < UpperY - 1.1f;
            bool missedBridge = state.Beat == Beat.Bridge && position.x < 1100f * Unit && position.y < BridgeY - .95f;
            if (position.y < -3f || missedUpperGap || missedBridge ||
                HitsWolf(PoseA(state, time)) || HitsWolf(PoseB(state, time)))
            {
                character.TryFailStage();
                return;
            }

            switch (state.Beat)
            {
                case Beat.UpperChase:
                    if (position.x >= 1085f * Unit)
                        SetBeat(Beat.DropGate, now, UpperWolfX(time));
                    break;
                case Beat.DropGate:
                    if (OnFloor(MiddleY) && !movement.IsMovingRight && position.x <= RightCheckpointX)
                    {
                        SaveCheckpoint(Checkpoint.Middle, RightCheckpointX, MiddleY, false);
                        SetBeat(Beat.MiddleChase, now);
                    }
                    break;
                case Beat.MiddleChase:
                    if (MiddleWolfX(time) >= TunnelEntryX)
                        SetBeat(Beat.Tunnel, now);
                    break;
                case Beat.Tunnel:
                    if (OnFloor(BridgeY) && movement.IsMovingRight && position.x >= LeftChaseEntryX)
                        SetBeat(Beat.LowerChase, now);
                    break;
                case Beat.LowerChase:
                    if (position.x >= LeftCheckpointX && OnFloor(BridgeY) && movement.IsMovingRight)
                    {
                        SaveCheckpoint(Checkpoint.Bridge, LeftCheckpointX, BridgeY, true);
                        SetBeat(Beat.Bridge, now, PoseA(state, time).Feet.x);
                    }
                    break;
                case Beat.Bridge:
                    AdvanceBridge(state, now, position.x);
                    if (OnFloor(GalleryY) && !movement.IsMovingRight && position.x <= RightCheckpointX)
                    {
                        SaveCheckpoint(Checkpoint.Gallery, RightCheckpointX, GalleryY, false);
                        SetBeat(Beat.GalleryChase, now);
                    }
                    break;
                case Beat.GalleryChase:
                    if (GalleryWolfX(time) >= TunnelEntryX)
                        SetBeat(Beat.GalleryTunnel, now);
                    break;
                case Beat.GalleryTunnel:
                    if (OnFloor(LowerY) && movement.IsMovingRight && position.x >= LeftCheckpointX)
                    {
                        SaveCheckpoint(Checkpoint.Final, LeftCheckpointX, LowerY, true);
                        SetBeat(Beat.FinalApproach, now);
                    }
                    break;
                case Beat.FinalApproach:
                    if (position.x >= PincerEntry)
                        SetBeat(Beat.Pincer, now, position.x);
                    break;
                case Beat.Pincer:
                    if (time < PincerDuration(state.OriginX)) break;
                    if (playerCollider.bounds.min.y > LowerY + 32f * Unit &&
                        Mathf.Abs(position.x - ImpactPlateX) <= 47f * Unit)
                        SetBeat(Beat.Impact, now, state.OriginX);
                    else
                        character.TryFailStage();
                    break;
                case Beat.Impact:
                    if (OnFloor(LowerY) && position.x > ImpactPlateX - .25f)
                        SetBeat(Beat.ExitOpen, now, state.OriginX);
                    break;
                case Beat.ExitOpen:
                    if (position.x >= FinishX && position.y < LowerY + 2f)
                        character.TryClearStage();
                    break;
            }
        }

        private bool OnFloor(float y) => Mathf.Abs(playerCollider.bounds.min.y - y) < .22f && jump.IsGrounded();

        private void AdvanceBridge(CourseState state, double now, float x)
        {
            if (!crumbleDeck) return;
            if (state.CollapseAt > 0d)
            {
                if (now >= state.CollapseAt) crumbleDeck.enabled = false;
                return;
            }
            Bounds deck = crumbleDeck.bounds;
            if (x < deck.min.x - .12f || x > deck.max.x + .12f || !OnFloor(BridgeY)) return;
            state.CollapseAt = now + CollapseDelay;
            CurrentState = state;
        }

        private void SaveCheckpoint(Checkpoint next, float x, float floor, bool right)
        {
            if (!character.TrySetCheckpoint(new Vector3(x, floor + FootToCenter, transform.position.z), right)) return;
            checkpoint = next;
            permissions.TryRecover(true, default);
        }

        private bool HitsWolf(WolfPose wolf)
        {
            if (!wolf.Dangerous) return false;
            Bounds player = playerCollider.bounds;
            return player.max.x > wolf.Feet.x - WolfHalfWidth && player.min.x < wolf.Feet.x + WolfHalfWidth &&
                player.max.y > wolf.Feet.y + .08f && player.min.y < wolf.Feet.y + WolfHeight;
        }

        private static float UpperWolfX(float time)
        {
            // Distance along the chase timeline, including time spent descending.
            float openingTime = (UpperWolfSprintX - UpperWolfStartX) / UpperWolfOpeningSpeed;
            float x = UpperWolfStartX + UpperWolfOpeningSpeed * Mathf.Min(time, openingTime) +
                UpperWolfSprintSpeed * Mathf.Max(0f, time - openingTime);
            return x;
        }
        private static float MiddleWolfX(float time) => Mathf.Min(TunnelEntryX, MiddleLandingX + MiddleWolfSpeed * time);
        private static float GalleryWolfX(float time) => Mathf.Min(TunnelEntryX, GalleryLandingX + GalleryWolfSpeed * time);

        private const float FallGravity = 28f;
        private static float FallDuration(float top, float bottom) => Mathf.Sqrt(2f * (top - bottom) / FallGravity);

        private static WolfPose Fall(float edge, float top, float bottom, float time)
        {
            float duration = FallDuration(top, bottom);
            float t = Mathf.Min(time, duration);
            return new WolfPose(edge + .65f * t / duration, Mathf.Max(bottom, top - .5f * FallGravity * t * t), true);
        }

        private static WolfPose UpperRoute(float distance)
        {
            if (distance <= UpperGapX) return new WolfPose(distance, UpperY, true);
            float time = (distance - UpperGapX) / UpperWolfSprintSpeed;
            float firstFall = FallDuration(UpperY, LoftY);
            if (time < firstFall) return Fall(UpperGapX, UpperY, LoftY, time);
            float loftStart = UpperGapX + .65f;
            float walk = (LoftEndX - loftStart) / MiddleWolfSpeed;
            time -= firstFall;
            if (time < walk) return new WolfPose(loftStart + MiddleWolfSpeed * time, LoftY, true);
            return Fall(LoftEndX, LoftY, MiddleY, time - walk);
        }

        private static WolfPose PoseA(CourseState state, float time)
        {
            switch (state.Beat)
            {
                case Beat.UpperChase:
                    return UpperRoute(UpperWolfX(time));
                case Beat.DropGate:
                    return UpperRoute(state.OriginX + UpperWolfSprintSpeed * time);
                case Beat.MiddleChase:
                    return new WolfPose(MiddleWolfX(time), MiddleY, true);
                case Beat.LowerChase:
                    float lowerX = 139f * Unit + LowerWolfSpeed * time;
                    return new WolfPose(lowerX, BridgeY, true);
                case Beat.Bridge:
                    float bridgeStart = state.OriginX > .1f ? state.OriginX : 298f * Unit;
                    float bridgeX = bridgeStart + BridgeWolfSpeed * time;
                    return bridgeX <= BridgeGapX ? new WolfPose(bridgeX, BridgeY, true) :
                        Fall(BridgeGapX, BridgeY, GalleryY, (bridgeX - BridgeGapX) / BridgeWolfSpeed);
                case Beat.GalleryChase:
                    return new WolfPose(GalleryWolfX(time), GalleryY, true);
                case Beat.FinalApproach:
                    float aStart = 300f * Unit;
                    float launchX = ImpactPlateX - PincerOffset - PincerSpeedA * PincerDuration(PincerEntry);
                    return new WolfPose(Mathf.Min(launchX, aStart + 183f * Unit * time), LowerY, true);
                case Beat.Pincer:
                    float remaining = Mathf.Max(0f, PincerDuration(state.OriginX) - time);
                    return new WolfPose(ImpactPlateX - PincerOffset - PincerSpeedA * remaining, LowerY, true);
                case Beat.Impact:
                case Beat.ExitOpen:
                    return new WolfPose(ImpactPlateX - PincerOffset - Mathf.Min(time, .4f) * 2.4f, LowerY, true, false, true);
                default:
                    return default;
            }
        }

        private static WolfPose PoseB(CourseState state, float time)
        {
            switch (state.Beat)
            {
                case Beat.Pincer:
                    float remaining = Mathf.Max(0f, PincerDuration(state.OriginX) - time);
                    return new WolfPose(ImpactPlateX + PincerOffset + PincerSpeedB * remaining, LowerY, false);
                case Beat.Impact:
                case Beat.ExitOpen:
                    return new WolfPose(ImpactPlateX + PincerOffset + Mathf.Min(time, .4f) * 2.4f, LowerY, false, false, true);
                default:
                    return default;
            }
        }

        private void LateUpdate()
        {
            CourseState state = IsStageActive ? CurrentState : default;
            double now = IsStageActive ? StageTime : 0d;
            float time = IsStageActive ? Elapsed(state, now) : 0f;
            WolfPose a = state.Beat == Beat.Ready && transform.position.y >= UpperY
                ? new WolfPose(UpperWolfStartX, UpperY, true, false) : PoseA(state, time);
            WolfPose b = PoseB(state, time);
            if (state.Beat is Beat.MiddleChase or Beat.Tunnel && Mathf.Abs(transform.position.y - FootToCenter - LoftY) < .07f)
                usedLoft = true;
            DrawWolf(wolfA, a, time);
            DrawWolf(wolfB, b, time);
            DrawScenery(state, time, state.PauseTime > 0d ? state.PauseTime : now);
            UpdateCamera(state);
            UpdateAudio(state.Beat, a, b);
        }

        private static void DrawWolf(WolfArt art, WolfPose pose, float time)
        {
            if (art == null || !art.sprite) return;
            art.sprite.enabled = pose.Visible;
            if (!pose.Visible) return;
            Transform actor = art.sprite.transform;
            actor.SetPositionAndRotation(new Vector3(pose.Feet.x, pose.Feet.y + (pose.Stunned ? .2f : 0f), 0f),
                Quaternion.Euler(0f, 0f, pose.Stunned ? (pose.Right ? -18f : 18f) : 0f));
            bool ducking = pose.Feet.y == GalleryY && pose.Feet.x > 711f * Unit && pose.Feet.x < 865f * Unit;
            Vector3 scale = actor.localScale;
            scale.y = scale.x * (ducking ? .72f : 1f);
            actor.localScale = scale;
            art.sprite.flipX = !pose.Right;
            if (art.runFrames == null || art.runFrames.Length == 0) return;
            int frame = pose.Stunned ? art.runFrames.Length - 1 : (int)(time * 10f) % art.runFrames.Length;
            art.sprite.sprite = art.runFrames[frame];
        }

        private void DrawScenery(CourseState state, float time, double now)
        {
            Beat beat = state.Beat;
            bool upperGateDown = beat >= Beat.DropGate;
            bool opened = beat == Beat.ExitOpen;
            bool collided = beat is Beat.Impact or Beat.ExitOpen;
            if (dropGate)
            {
                float rise = !upperGateDown ? 2.85f :
                    beat == Beat.DropGate ? Mathf.Lerp(2.85f, 0f, Mathf.Clamp01(time / .26f)) : 0f;
                dropGate.transform.position = dropGateClosed + Vector3.up * rise;
            }
            if (dropGateCollider) dropGateCollider.enabled = upperGateDown && (beat != Beat.DropGate || time >= .26f);
            if (exitGate)
                exitGate.transform.position = exitGateClosed + Vector3.up * (opened ? Mathf.SmoothStep(0f, 3.1f, time / .5f) : 0f);
            if (exitGateCollider) exitGateCollider.enabled = !opened;
            if (upperPlate) upperPlate.transform.position = upperPlateRest + Vector3.down * (upperGateDown ? .08f : 0f);
            if (finalPlate) finalPlate.transform.position = finalPlateRest + Vector3.down * (collided ? .10f : 0f);
            if (hatch)
                hatch.transform.position = hatchClosed + Vector3.up * (beat >= Beat.Pincer ? 2.2f : 0f);
            DrawCheckpoint(middleCheckpointLamp, beat >= Beat.MiddleChase);
            DrawCheckpoint(bridgeCheckpointLamp, beat >= Beat.Bridge);
            DrawCheckpoint(galleryCheckpointLamp, beat >= Beat.GalleryChase);
            DrawCheckpoint(checkpointLamp, beat >= Beat.FinalApproach);
            DrawTunnelLamps(tunnelLamps, state, Beat.Tunnel, time);
            DrawTunnelLamps(galleryLamps, state, Beat.GalleryTunnel, time);
            DrawBridge(state.CollapseAt, now);

            for (int i = 0; i < hatchDust.Length; i++)
            {
                SpriteRenderer dust = hatchDust[i];
                if (!dust) continue;
                bool warning = beat == Beat.FinalApproach || (beat == Beat.Pincer && time < .45f);
                dust.enabled = warning;
                if (!warning) continue;
                float life = Mathf.Repeat(time * 2.5f + i * .32f, 1f);
                dust.transform.position = hatchClosed + new Vector3(-.3f - i * .23f, .18f + life * .54f, 0f);
                dust.transform.localScale = Vector3.one * (.18f + life * .2f);
                dust.color = new Color(.96f, .83f, .99f, 1f - life);
            }

            if (impactFlash)
            {
                impactFlash.enabled = beat == Beat.Impact && time < .36f;
                if (impactFlash.enabled)
                {
                    impactFlash.transform.position = new Vector3(ImpactPlateX, LowerY + .79f, 0f);
                    impactFlash.transform.localScale = Vector3.one * Mathf.Lerp(.55f, 1.25f, time / .2f);
                    impactFlash.color = new Color(1f, .86f, .35f, 1f - time / .36f);
                }
            }
        }

        private static void DrawCheckpoint(SpriteRenderer lamp, bool reached)
        {
            if (lamp) lamp.color = reached ? new Color(1f, .86f, .37f) : new Color(.57f, .47f, .64f);
        }

        private static void DrawTunnelLamps(SpriteRenderer[] lamps, CourseState state, Beat tunnel, float time)
        {
            for (int i = 0; i < lamps.Length; i++)
            {
                if (!lamps[i]) continue;
                bool lit = state.Beat > tunnel || (state.Beat == tunnel && time > i * .48f);
                lamps[i].color = lit ? new Color(.86f, .64f, 1f) : new Color(.42f, .31f, .50f);
            }
        }

        private void DrawBridge(double collapseAt, double now)
        {
            bool armed = collapseAt > 0d;
            float elapsed = (float)(now - collapseAt);
            bool broken = armed && elapsed >= 0f;
            bool shaking = armed && !broken;
            float shift = shaking ? Mathf.Sin(elapsed * 90f) * .055f : 0f;
            if (crumbleDeck) crumbleDeck.enabled = !broken;
            if (crumbleStone)
            {
                crumbleStone.enabled = !broken;
                crumbleStone.transform.position = crumbleRest + Vector3.right * shift;
            }
            if (crumbleCrack)
            {
                crumbleCrack.enabled = !broken;
                crumbleCrack.transform.position = crumbleCrackRest + Vector3.right * shift;
            }
            if (crumbleTimer)
            {
                crumbleTimer.enabled = shaking;
                float remaining = Mathf.Clamp01(-elapsed / CollapseDelay);
                crumbleTimer.transform.position = crumbleTimerRest + Vector3.left * ((1f - remaining) * crumbleTimerScale.x * .5f);
                crumbleTimer.transform.localScale = new Vector3(crumbleTimerScale.x * remaining, crumbleTimerScale.y, crumbleTimerScale.z);
            }
            if (broken && !playedCollapse && elapsed < .7f && stoneImpact)
                impactAudio.PlayOneShot(stoneImpact, .47f);
            playedCollapse = broken;

            for (int i = 0; i < crumbleDust.Length; i++)
            {
                SpriteRenderer dust = crumbleDust[i];
                if (!dust) continue;
                dust.enabled = broken && elapsed < .64f;
                if (!dust.enabled) continue;
                float spread = i - (crumbleDust.Length - 1) * .5f;
                dust.transform.position = crumbleRest + new Vector3(spread * (.24f + elapsed * .46f), -elapsed * elapsed * (2f + i * .6f), 0f);
                dust.color = new Color(.97f, .75f, .56f, 1f - elapsed / .64f);
            }
        }

        private void UpdateCamera(CourseState state)
        {
            if (!stageCamera) return;
            Vector3 position = transform.position;
            bool finale = state.Beat is Beat.FinalApproach or Beat.Pincer or Beat.Impact;
            float size = finale ? Mathf.Max(4.25f, 9.8f / Mathf.Max(.5f, stageCamera.aspect)) : 4.25f;
            float blend = 1f - Mathf.Exp(-8f * Time.deltaTime);
            stageCamera.orthographicSize = cameraNeedsSnap ? size : Mathf.Lerp(stageCamera.orthographicSize, size, blend);
            float halfWidth = stageCamera.orthographicSize * stageCamera.aspect;
            float look = state.Beat is Beat.MiddleChase or Beat.Tunnel or Beat.GalleryChase or Beat.GalleryTunnel ? -1.9f : 1.9f;
            float centerX = finale ? ImpactPlateX : position.x + look;
            float minX = .7f + halfWidth;
            float maxX = 26.9f - halfWidth;
            float centerY = finale ? 1.9f : Mathf.Clamp(position.y + 1.35f, 1.9f, UpperY + 2f);
            Vector3 desired = new Vector3(minX <= maxX ? Mathf.Clamp(centerX, minX, maxX) : 13.8f,
                centerY, stageCamera.transform.position.z);
            bool teleported = (stageCamera.transform.position - desired).sqrMagnitude > 15f * 15f;
            stageCamera.transform.position = cameraNeedsSnap || teleported ? desired :
                Vector3.Lerp(stageCamera.transform.position, desired, blend);
            cameraNeedsSnap = false;

            if (!vista || !vista.sprite) return;
            Vector3 cameraPosition = stageCamera.transform.position;
            Vector2 bounds = vista.sprite.bounds.size;
            float viewWidth = stageCamera.orthographicSize * stageCamera.aspect * 2f;
            float viewHeight = stageCamera.orthographicSize * 2f;
            vista.transform.position = new Vector3(cameraPosition.x + (13.4f - cameraPosition.x) * .18f, cameraPosition.y + .65f, 5f);
            vista.transform.localScale = new Vector3((viewWidth + 12f) / bounds.x, (viewHeight + 2f) / bounds.y, 1f);
        }

        private void OnGUI()
        {
            if (!IsStageActive || character.Phase != SharedGamePhase.Playing || !cueFont || Event.current.type != EventType.Repaint) return;
            CourseState state = CurrentState;
            float x = transform.position.x;
            string cue = state.Beat switch
            {
                Beat.UpperChase when x < 490f * Unit => "1층 · 상자를 뛰어넘어 늑대를 따돌리세요.",
                Beat.UpperChase => "1층 · 끊어진 발판을 뛰어넘으세요.",
                Beat.DropGate => "1층 · 오른쪽 끝에서 아래층으로 내려가세요.",
                Beat.MiddleChase or Beat.Tunnel when usedLoft => "2층 · 윗길을 따라 가시를 넘으세요.",
                Beat.MiddleChase or Beat.Tunnel when x >= 809f * Unit => "2층 · 올라가면 윗길, 계속 달리면 아랫길이에요.",
                Beat.MiddleChase or Beat.Tunnel when x >= 595f * Unit => "2층 · 늑대와 바닥 가시를 넘으세요.",
                Beat.LowerChase => "3층 · 뒤에서 늑대가 다시 쫓아와요.",
                Beat.Bridge when state.CollapseAt > StageTime => "3층 · 발판이 흔들려요. 바로 다시 뛰세요!",
                Beat.Bridge when x < 955f * Unit => "3층 · 가운데 발판을 밟고 건너세요.",
                Beat.GalleryChase or Beat.GalleryTunnel when x > 692f * Unit => "4층 · 천장 가시 밑에서는 뛰지 마세요.",
                Beat.GalleryChase or Beat.GalleryTunnel when x > 470f * Unit => "4층 · 가시를 벗어나면 상자를 뛰어넘으세요.",
                Beat.FinalApproach or Beat.Pincer => "5층 · 두 늑대가 모일 때 돌판 위로 뛰세요.",
                Beat.ExitOpen => "5층 · 출구가 열렸어요!",
                _ => string.Empty
            };
            if (cue.Length == 0) return;
            cueStyle ??= new GUIStyle(GUI.skin.label)
            {
                font = cueFont,
                alignment = TextAnchor.MiddleCenter,
                fontSize = Mathf.Clamp(Screen.height / 42, 15, 26),
                normal = { textColor = new Color(1f, .92f, .76f) }
            };
            float width = Mathf.Min(Screen.width - 24, cueStyle.CalcSize(new GUIContent(cue)).x + 36f);
            Rect rect = new Rect((Screen.width - width) * .5f, Screen.height - 78f, width, 36f);
            Color oldColor = GUI.color;
            GUI.color = new Color(.13f, .09f, .20f, .88f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = oldColor;
            GUI.Label(rect, cue, cueStyle);
        }

        public override void OnDestroy()
        {
            if (character && character.IsLocalPlaytest) character.StageStateChanged -= OnPhaseChanged;
            if (cueFont) Destroy(cueFont);
            base.OnDestroy();
        }

        private void UpdateAudio(Beat beat, WolfPose a, WolfPose b)
        {
            if (beat != lastPresentationBeat && stoneImpact && beat is Beat.DropGate or Beat.Impact)
                impactAudio.PlayOneShot(stoneImpact, beat == Beat.Impact ? .7f : .42f);
            lastPresentationBeat = beat;
            if (!pawstep || character.Phase != SharedGamePhase.Playing || Time.unscaledTime < nextFootstep) return;
            float x = transform.position.x;
            WolfPose nearest = a.Visible && a.Dangerous && (!b.Dangerous || Mathf.Abs(x - a.Feet.x) < Mathf.Abs(x - b.Feet.x)) ? a : b;
            if (!nearest.Visible || !nearest.Dangerous) return;
            float distance = Vector2.Distance(transform.position, nearest.Feet);
            nextFootstep = Time.unscaledTime + Mathf.Lerp(.19f, .31f, distance / 12f);
            if (distance > 14f) return;
            stepsAudio.panStereo = Mathf.Clamp((nearest.Feet.x - x) / 6f, -.8f, .8f);
            stepsAudio.pitch = nearest.Right ? .94f : 1.08f;
            stepsAudio.PlayOneShot(pawstep, Mathf.Lerp(.31f, .06f, distance / 14f));
        }
    }
}
