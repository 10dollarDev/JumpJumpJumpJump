using System;
using System.Collections.Generic;
using JumpJumpJumpJump.Networking;
using JumpJumpJumpJump.Audio;
using Unity.Netcode;
using UnityEngine;
using static JumpJumpJumpJump.ChapterC.C4MinecartRun;

namespace JumpJumpJumpJump.ChapterC
{
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(SharedCharacterNetworkController), typeof(JumpPermissionManager))]
    public sealed class C4MinecartStageController : NetworkBehaviour, IStageJumpInput
    {
        private const float CameraSize = 4f;
        private const float SurgeCameraSize = 4.75f;
        private const float JumpShake = .092f, LandingShake = .072f, RockShake = .055f;

        [SerializeField] private Camera stageCamera;
        [SerializeField] private Transform cart, wave, wake, shaftLava, shaftBoulder, overheadRock;
        [SerializeField] private Transform liftRail, downhillRail, recoveryRail;
        [SerializeField] private SpriteRenderer boardSignal, relayRailSignal, relaySparks, speedTrail;
        [SerializeField] private Transform[] boulders = Array.Empty<Transform>();
        [SerializeField] private SpriteRenderer[] rockWarnings = Array.Empty<SpriteRenderer>();
        [SerializeField] private Transform[] breakawayTrestles = Array.Empty<Transform>();
        [SerializeField] private SpriteRenderer[] vents = Array.Empty<SpriteRenderer>();
        [SerializeField] private SpriteRenderer[] ventWarning = Array.Empty<SpriteRenderer>();
        [SerializeField] private Transform[] jumpRefills = Array.Empty<Transform>();
        [SerializeField] private Sprite[] personalRefillSprites = Array.Empty<Sprite>();
        [SerializeField] private Sprite[] chickRun = Array.Empty<Sprite>();
        [SerializeField] private Sprite chickJump;
        [SerializeField] private AudioClip stoneImpact, relayChime;

        private struct View : INetworkSerializable, IEquatable<View>
        {
            internal float X, Y, Speed, CartAngle, Wave, RelayX;
            internal int Tick, Board, ShaftRock, ShaftRefillReady, RockA, LowerRock, RecoveryRock, VentA, VentB, Presses, RelayLand, RelayJump;
            internal int EarlyStalactite, LateStalactite;
            internal int FirstSurge, MergeSurge, LastSurge, Launches, LastCartJump;
            internal byte Direction, Floor, Failed, Shelf, CartAirJumps;
            internal uint CollectedRefills;
            internal bool Looping, LoopMissed, LoopReturning, LoopBoosted;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref X);
                serializer.SerializeValue(ref Y);
                serializer.SerializeValue(ref Speed);
                serializer.SerializeValue(ref CartAngle);
                serializer.SerializeValue(ref Wave);
                serializer.SerializeValue(ref RelayX);
                serializer.SerializeValue(ref Tick);
                serializer.SerializeValue(ref Board);
                serializer.SerializeValue(ref ShaftRock);
                serializer.SerializeValue(ref ShaftRefillReady);
                serializer.SerializeValue(ref RockA);
                serializer.SerializeValue(ref EarlyStalactite);
                serializer.SerializeValue(ref LateStalactite);
                serializer.SerializeValue(ref LowerRock);
                serializer.SerializeValue(ref RecoveryRock);
                serializer.SerializeValue(ref VentA);
                serializer.SerializeValue(ref VentB);
                serializer.SerializeValue(ref FirstSurge);
                serializer.SerializeValue(ref MergeSurge);
                serializer.SerializeValue(ref LastSurge);
                serializer.SerializeValue(ref Launches);
                serializer.SerializeValue(ref LastCartJump);
                serializer.SerializeValue(ref Presses);
                serializer.SerializeValue(ref RelayLand);
                serializer.SerializeValue(ref RelayJump);
                serializer.SerializeValue(ref Direction);
                serializer.SerializeValue(ref Floor);
                serializer.SerializeValue(ref CollectedRefills);
                serializer.SerializeValue(ref Failed);
                serializer.SerializeValue(ref Shelf);
                serializer.SerializeValue(ref CartAirJumps);
                serializer.SerializeValue(ref Looping);
                serializer.SerializeValue(ref LoopMissed);
                serializer.SerializeValue(ref LoopReturning);
                serializer.SerializeValue(ref LoopBoosted);
            }

            public bool Equals(View other) => Tick == other.Tick && X == other.X && Y == other.Y && Speed == other.Speed
                && CartAngle == other.CartAngle && Wave == other.Wave && Board == other.Board && ShaftRock == other.ShaftRock
                && ShaftRefillReady == other.ShaftRefillReady
                && RockA == other.RockA && EarlyStalactite == other.EarlyStalactite && LateStalactite == other.LateStalactite
                && LowerRock == other.LowerRock && RecoveryRock == other.RecoveryRock && VentA == other.VentA
                && VentB == other.VentB && FirstSurge == other.FirstSurge && MergeSurge == other.MergeSurge && LastSurge == other.LastSurge
                && Presses == other.Presses && Launches == other.Launches && Direction == other.Direction && Floor == other.Floor
                && CollectedRefills == other.CollectedRefills && Failed == other.Failed && Shelf == other.Shelf
                && RelayLand == other.RelayLand && RelayJump == other.RelayJump
                && CartAirJumps == other.CartAirJumps && LastCartJump == other.LastCartJump
                && RelayX == other.RelayX && Looping == other.Looping && LoopMissed == other.LoopMissed
                && LoopReturning == other.LoopReturning && LoopBoosted == other.LoopBoosted;
        }

        private readonly NetworkVariable<View> state = new();
        private View localState;
        private bool IsStageActive => character.IsLocalPlaytest || IsSpawned;
        private bool OwnsStage => character.IsLocalPlaytest || IsServer;
        private View CurrentState
        {
            get => character.IsLocalPlaytest ? localState : state.Value;
            set
            {
                if (character.IsLocalPlaytest) localState = value;
                else state.Value = value;
            }
        }
        private readonly Queue<(int Slot, bool Pressed)> inputs = new();
        private SharedCharacterNetworkController character;
        private JumpPermissionManager permissions;
        private C4MinecartRun run;
        private SpriteRenderer chick;
        private Sprite chickIdle;
        private Vector3 chickOffset;
        private Vector3[] trestleOrigins, refillOrigins;
        private readonly SpriteRenderer[,] railRefillArt = new SpriteRenderer[RefillRowCount, 4];
        private readonly Transform[] lowerRocks = new Transform[2];
        private readonly SpriteRenderer[] stalactites = new SpriteRenderer[2];
        private readonly Transform[] stalactiteTrackWarnings = new Transform[2];
        private SpriteRenderer upperBranchCue, lowerBranchCue;
        private Vector3 crestScale, wakeScale, liftOrigin, liftSignalOrigin;
        private SpriteRenderer crestArt, wakeArt;
        private C4LavaSurgeVisual surgeVisual;
        private Sprite roofCap, stalactiteSprite, warningStripe;
        private Texture2D warningTriangle, warningArrow;
        private Vector2 renderedPosition;
        private float renderedWaveX;
        private int lastTick, lastFloor, lastLaunches, lastRelay = -1, nextRumbleTick;
        private int soundedBranches;
        private float impact, rockRumble, cartTilt, surgeImpactAge;
        private Vector3 cameraCenter;
        private bool snap = true;
        private double carry;
        private AudioSource audioSource, lavaAudio;
        private GUIStyle textStyle, surgeStyle, lavaWarningStyle, dialNumberStyle, dialLabelStyle;
        private Font hudFont;
        private static readonly string[] SlotNames = { "빨강", "파랑", "노랑", "초록" };
        private static readonly Color BoardGold = new(1f, .78f, .32f);
        private static readonly Color32 WarningYellow = new(255, 226, 100, 255);
        private static readonly Color32 WarningInk = new(23, 18, 30, 255);
        private static readonly Color RelayReady = new(.46f, .89f, 1f);

        bool IStageJumpInput.CanAcceptJump => run?.CanJump == true;

        private void Awake()
        {
            character = GetComponent<SharedCharacterNetworkController>();
            permissions = GetComponent<JumpPermissionManager>();
            if (stageCamera)
            {
                stageCamera.orthographic = true;
                stageCamera.orthographicSize = CameraSize;
            }
            if (transform.Find("Chick Art") is Transform art)
            {
                chick = art.GetComponent<SpriteRenderer>();
                chickOffset = art.localPosition;
                if (chick) chickIdle = chick.sprite;
            }
            trestleOrigins = Array.ConvertAll(breakawayTrestles, item => item ? item.position : Vector3.zero);
            refillOrigins = Array.ConvertAll(jumpRefills, item => item ? item.position : Vector3.zero);
            if (wave)
            {
                crestArt = wave.GetComponent<SpriteRenderer>();
                crestScale = wave.localScale;
                Shader surgeShader = Resources.Load<Shader>("ChapterC/MinecartEscape/LavaSurge");
                if (crestArt && surgeShader) surgeVisual = new C4LavaSurgeVisual(crestArt, surgeShader);
            }
            if (wake)
            {
                wakeArt = wake.GetComponent<SpriteRenderer>();
                wakeScale = wake.localScale;
            }
            if (liftRail) liftOrigin = liftRail.position;
            BuildShaftCrates();
            BuildLoopRail();
            BuildBranchRails();
            BuildFinalTracks();
            if (relayRailSignal) liftSignalOrigin = relayRailSignal.transform.position;
            BuildSecondRoof();
            BuildStalactiteCourse();
            BuildRailRefills();
            warningTriangle = CreateEdgeWarningGlyph(true);
            warningArrow = CreateEdgeWarningGlyph(false);
            audioSource = gameObject.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;
            GameAudioChannel.AttachSfx(audioSource);
            lavaAudio = gameObject.AddComponent<AudioSource>();
            lavaAudio.playOnAwake = false;
            lavaAudio.pitch = .56f;
            GameAudioChannel.AttachSfx(lavaAudio);
        }

        private void BuildSecondRoof()
        {
            Texture2D stone = Resources.Load<Texture2D>("ChapterC/MinecartEscape/BasaltArch");
            if (!stone) return;
            Rect cap = new(stone.width * .28f, stone.height * .67f, stone.width * .44f, stone.height * .17f);
            roofCap = Sprite.Create(stone, cap, new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect);

            var roof = new GameObject("Low ceiling over cart rail").AddComponent<SpriteRenderer>();
            roof.sprite = roofCap;
            roof.color = new Color(.68f, .54f, .61f);
            roof.sortingOrder = 4;
            Transform span = roof.transform;
            span.SetParent(wave ? wave.parent : null, false);
            span.localScale = new Vector3((SecondRoofRight - SecondRoofLeft) / roofCap.bounds.size.x,
                1.12f / roofCap.bounds.size.y, 1f);
            Vector3 center = new((SecondRoofLeft + SecondRoofRight) * .5f, SecondRoofBottom + .56f, 0f);
            span.position = center;

            if (!relayRailSignal || !relayRailSignal.sprite) return;
            SpriteRenderer stripes = Instantiate(relayRailSignal, span.parent);
            stripes.name = "Low ceiling caution stripes";
            stripes.color = BoardGold;
            stripes.enabled = true;
            stripes.sortingOrder = roof.sortingOrder + 1;
            stripes.transform.SetPositionAndRotation(new Vector3(center.x, SecondRoofBottom + .13f, 0f), Quaternion.identity);
            Vector3 spriteSize = stripes.sprite.bounds.size;
            stripes.transform.localScale = new Vector3((SecondRoofRight - SecondRoofLeft) / spriteSize.x,
                .23f / spriteSize.y, 1f);
        }

        private void BuildShaftCrates()
        {
            if (!shaftLava) return;
            var crate = Resources.Load<GameObject>("ChapterC/MinecartEscape/ShaftCrate");
            if (!crate || !crate.TryGetComponent(out SpriteRenderer art) || !art.sprite) return;
            Vector3 size = art.sprite.bounds.size;
            foreach (Shelf bounds in ShaftCrates)
            {
                Transform barrier = Instantiate(crate, shaftLava.parent).transform;
                barrier.name = "C4 Shaft Crate";
                barrier.localScale = new Vector3((bounds.Right - bounds.Left) / size.x, bounds.Depth / size.y, 1f);
                Vector3 center = new((bounds.Left + bounds.Right) * .5f, bounds.Y - bounds.Depth * .5f, 0f);
                barrier.position = center - barrier.TransformVector(art.sprite.bounds.center);
            }
        }

        private void BuildStalactiteCourse()
        {
            Transform viaduct = recoveryRail ? recoveryRail.parent.Find("03 Lower viaduct and burnt rails") : null;
            Sprite rail = Resources.Load<Sprite>("ChapterC/MinecartEscape/Rail");
            if (viaduct && rail)
            {
                foreach (Transform strip in viaduct)
                    if (strip.name == "Rail" && strip.position.x > StalactiteTrackStart && strip.position.x < StalactiteTrackEnd)
                        SetVisible(strip, false);
                BuildBranch(viaduct, rail, 1, StalactiteTrackStart, StalactiteTrackEnd);
            }
            if (boulders.Length > 1) SetVisible(boulders[1], false);
            if (rockWarnings.Length > 1 && rockWarnings[1]) rockWarnings[1].enabled = false;

            stalactiteSprite = CreateStalactiteSprite();
            warningStripe = CreateWarningStripe();
            for (int i = 0; i < stalactites.Length; i++)
            {
                stalactites[i] = new GameObject("Hanging stalactite").AddComponent<SpriteRenderer>();
                stalactites[i].transform.SetParent(viaduct, false);
                stalactites[i].sprite = stalactiteSprite;
                stalactites[i].sortingOrder = 6;
                stalactiteTrackWarnings[i] = BuildStalactiteTrackWarning(viaduct, i == 0 ? EarlyStalactite : LateStalactite);
            }
        }

        private Transform BuildStalactiteTrackWarning(Transform parent, Trap trap)
        {
            var warning = new GameObject("Stalactite track hatching").transform;
            warning.SetParent(parent, false);
            float halfWidth = StalactiteTrackHalfWidth(trap);
            float start = trap.X - halfWidth;
            float end = trap.X + halfWidth;
            Vector2[] points = Rails[1];
            for (int i = 1; i < points.Length; i++)
            {
                float left = Mathf.Max(start, points[i - 1].x);
                float right = Mathf.Min(end, points[i].x);
                if (right <= left) continue;
                Vector2 from = new(left, RailHeight(1, left, out _));
                Vector2 to = new(right, RailHeight(1, right, out _));
                Vector2 tangent = to - from;
                var segment = new GameObject("Hazard stripes").AddComponent<SpriteRenderer>();
                segment.transform.SetParent(warning, false);
                segment.sprite = warningStripe;
                segment.sortingOrder = 7;
                segment.transform.SetPositionAndRotation((from + to) * .5f + Vector2.up * .09f,
                    Quaternion.Euler(0, 0, Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg));
                segment.transform.localScale = new Vector3((tangent.magnitude + .015f) / warningStripe.bounds.size.x,
                    .23f / warningStripe.bounds.size.y, 1f);
            }
            warning.gameObject.SetActive(false);
            return warning;
        }

        private static Sprite CreateWarningStripe()
        {
            const int width = 128, height = 24;
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    bool outline = x < 3 || x >= width - 3 || y < 3 || y >= height - 3;
                    pixels[y * width + x] = outline || (x + y) % 28 < 14 ? WarningYellow : WarningInk;
                }
            Texture2D texture = CreateWarningTexture(width, height, pixels);
            return Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect);
        }

        private static Texture2D CreateWarningTexture(int width, int height, Color32[] pixels)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }

        private static Sprite CreateStalactiteSprite()
        {
            const int width = 48, height = 96;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[width * height];
            Color32 face = new(154, 109, 101, 255), light = new(181, 134, 115, 255), shade = new(99, 67, 73, 255);
            for (int y = 0; y < height; y++)
            {
                float t = (y + .5f) / height;
                float spread = Mathf.Sqrt(t);
                float left = Mathf.Lerp(.43f, .04f, spread);
                float right = Mathf.Lerp(.46f, .96f, spread);
                float ridge = Mathf.Lerp(.44f, .63f, t);
                for (int x = 0; x < width; x++)
                {
                    float u = (x + .5f) / width;
                    if (u < left || u > right - Mathf.Max(0f, t - .88f)) continue;
                    pixels[y * width + x] = u > ridge ? shade : u < ridge - .09f * spread ? face : light;
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            Sprite sprite = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(.5f, 0f), 100f, 0,
                SpriteMeshType.FullRect);
            sprite.name = "C4 Basalt Stalactite";
            return sprite;
        }

        private void BuildLoopRail()
        {
            if (!downhillRail) return;
            Sprite rail = Resources.Load<Sprite>("ChapterC/MinecartEscape/Rail");
            if (!rail) return;
            foreach (Transform strip in downhillRail)
                if (strip.name == "Rail" && strip.position.x > LoopStart)
                    SetVisible(strip, false);

            BuildBranch(downhillRail, rail, 0, LoopStart, LoopTakeoff);
            const int pieces = 38;
            for (int i = 0; i < pieces; i++)
            {
                Vector2 start = LoopPose((float)i / pieces), end = LoopPose((i + 1f) / pieces);
                AddRailStrip(downhillRail, "Loop rail", rail, start, end, Color.white);
            }
            for (int segment = 1; segment < LoopReturnTrack.Length; segment++)
            {
                Vector2 from = LoopReturnTrack[segment - 1], to = LoopReturnTrack[segment];
                int strips = Mathf.CeilToInt(Vector2.Distance(from, to) / 1.2f);
                for (int i = 0; i < strips; i++)
                    AddRailStrip(downhillRail, "Loop return rail", rail,
                        Vector2.Lerp(from, to, (float)i / strips), Vector2.Lerp(from, to, (i + 1f) / strips),
                        new Color(.96f, .72f, .44f));
            }
            if (relayRailSignal)
            {
                CreateBranchCue(downhillRail, 0, LoopTakeoff - .48f).color = RelayReady;
                CreateBranchCue(downhillRail, 0, LoopReturnJoin).color = BoardGold;
            }
            if (jumpRefills.Length > 1 && jumpRefills[1])
            {
                Transform refill = Instantiate(jumpRefills[1], downhillRail);
                refill.name = "Loop return refill";
                refill.position = new Vector3(LoopReturnJoin - 1.2f, -1.1f, 0f);
            }
        }

        private void BuildBranchRails()
        {
            if (!recoveryRail) return;
            Sprite rail = Resources.Load<Sprite>("ChapterC/MinecartEscape/Rail");
            if (!rail) return;
            foreach (Transform strip in recoveryRail)
                if (strip.name == "Rail" && strip.position.x > UpperGapLeft && strip.position.x < UpperGapRight)
                    SetVisible(strip, false);
            var forks = new GameObject("Boulder bypass rails").transform;
            forks.SetParent(recoveryRail.parent, false);
            BuildBranch(forks, rail, UpperBranch, UpperBranchLeft, UpperBranchEnd);
            BuildBranch(forks, rail, LowerBranch, LowerBranchLeft, ForkMerge);
            BuildBranch(forks, rail, 2, 178f, ForkMerge);

            if (boulders.Length >= 3 && boulders[2])
            {
                for (int i = 0; i < lowerRocks.Length; i++)
                {
                    lowerRocks[i] = Instantiate(boulders[2], boulders[2].parent);
                    lowerRocks[i].name = "Rolling lower rail boulder";
                }
            }
            if (relayRailSignal)
            {
                upperBranchCue = CreateBranchCue(forks, UpperBranch, UpperBranchLeft + .72f);
                lowerBranchCue = CreateBranchCue(forks, LowerBranch, LowerBranchLeft + .72f);
                for (float x = 161f; x < 166f; x += 1.6f)
                    CreateBranchCue(forks, LowerBranch, x).color = BoardGold;
                CreateBranchCue(forks, 2, ForkMerge - .4f);
            }
        }

        private SpriteRenderer CreateBranchCue(Transform parent, int rail, float x)
        {
            SpriteRenderer cue = Instantiate(relayRailSignal, parent);
            cue.name = "Boulder bypass signal";
            cue.transform.localScale *= .48f;
            cue.transform.SetPositionAndRotation(new Vector3(x, CartSurface(rail, x, 0, -1, out _) + .33f), Quaternion.identity);
            return cue;
        }

        private void BuildFinalTracks()
        {
            Sprite rail = Resources.Load<Sprite>("ChapterC/MinecartEscape/Rail");
            if (!liftRail || !rail) return;
            Transform trackRoot = liftRail.parent;
            Rebuild(RelayRail, liftRail, 209.25f, 213.9f);
            Rebuild(RelayRail + 1, trackRoot.Find("07 Exit ramp"), 217.35f, 241f);

            foreach (string name in new[] { "Daylight exit", "Exit stone cornice" })
            {
                Transform decoration = trackRoot.Find(name);
                if (decoration) decoration.position += Vector3.right * (ExitX - 239f);
            }

            if (!relayRailSignal) return;
            float landingCue = DoubleGapLanding + 1.5f;
            relayRailSignal.transform.position = new Vector3(landingCue, RailHeight(RelayRail, landingCue, out _) + .35f);
            CreateBranchCue(trackRoot, RelayRail - 1, DoubleGapTakeoff - 1f).color = RelayReady;
            CreateBranchCue(liftRail, RelayRail, TripleGapTakeoff - 1f).color = RelayReady;

            void Rebuild(int id, Transform group, float oldFirst, float oldLast)
            {
                if (!group) return;
                Vector2[] points = Rails[id];
                foreach (Transform decoration in group)
                {
                    if (decoration.name == "Rail") SetVisible(decoration, false);
                    else if (decoration.name == "Trestle")
                    {
                        Vector3 pose = decoration.position;
                        pose.x = Mathf.Lerp(points[0].x, points[^1].x, Mathf.InverseLerp(oldFirst, oldLast, pose.x));
                        float depth = decoration.GetComponent<SpriteRenderer>().bounds.extents.y;
                        pose.y = RailHeight(id, pose.x, out _) - depth - .22f;
                        decoration.position = pose;
                    }
                }

                for (int i = 1; i < points.Length; i++)
                {
                    Vector2 from = points[i - 1], to = points[i];
                    int pieces = Mathf.CeilToInt((to.x - from.x) / 1.5f);
                    for (int piece = 0; piece < pieces; piece++)
                        AddRailStrip(group, "Final rail", rail, Vector2.Lerp(from, to, (float)piece / pieces),
                            Vector2.Lerp(from, to, (piece + 1f) / pieces), id == RelayRail ? RelayReady : Color.white);
                }
            }
        }

        private static void BuildBranch(Transform parent, Sprite rail, int id, float left, float right)
        {
            int pieces = Mathf.CeilToInt((right - left) / 1.2f);
            for (int i = 0; i < pieces; i++)
            {
                float start = Mathf.Lerp(left, right, (float)i / pieces);
                float end = Mathf.Lerp(left, right, (i + 1f) / pieces);
                AddRailStrip(parent, id == LowerBranch ? "Recovery downhill rail" : "Upper rail", rail,
                    new Vector2(start, CartSurface(id, start, 0, -1, out _)),
                    new Vector2(end, CartSurface(id, end, 0, -1, out _)),
                    id == LowerBranch ? new Color(.98f, .77f, .47f) : new Color(.62f, .89f, .98f));
            }
        }

        private static void AddRailStrip(Transform parent, string label, Sprite sprite, Vector2 start, Vector2 end, Color tint)
        {
            Vector2 tangent = end - start;
            Vector2 normal = new Vector2(-tangent.y, tangent.x).normalized;
            var segment = new GameObject(label).AddComponent<SpriteRenderer>();
            segment.sprite = sprite;
            segment.color = tint;
            segment.sortingOrder = 2;
            segment.transform.SetParent(parent, false);
            segment.transform.SetPositionAndRotation((start + end) * .5f - .16f * normal,
                Quaternion.Euler(0, 0, Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg));
            segment.transform.localScale = new Vector3((tangent.magnitude + .05f) / sprite.bounds.size.x,
                .49f / sprite.bounds.size.y, 1f);
        }

        private void Start()
        {
            if (character.IsLocalPlaytest) character.StageStateChanged += PhaseChanged;
        }

        public override void OnNetworkSpawn() => character.StageStateChanged += PhaseChanged;

        public override void OnNetworkDespawn()
        {
            AudioManager.SetStageLoop(SoundIds.CartTravel, false);
            character.StageStateChanged -= PhaseChanged;
            inputs.Clear();
            run = null;
        }

        void IStageJumpInput.QueueJumpInput(int slot, bool pressed) => inputs.Enqueue((slot, pressed));

        private void PhaseChanged()
        {
            if (character.Phase != SharedGamePhase.Playing)
            {
                AudioManager.SetStageLoop(SoundIds.CartTravel, false);
                inputs.Clear();
                carry = 0;
                run?.ReleaseHold();
            }
            if (character.Phase != SharedGamePhase.Loading) return;
            snap = true;
            lastTick = lastFloor = lastLaunches = nextRumbleTick = 0;
            lastRelay = -1;
            impact = rockRumble = cartTilt = 0;
            if (!OwnsStage) return;
            run = null;
            CurrentState = default;
        }

        private void FixedUpdate()
        {
            if (!IsStageActive || !OwnsStage || !character.IsStageGameplayRunning) return;
            if (run == null)
            {
                if (permissions.PlayerCount is < 2 or > 4) return;
                run = new C4MinecartRun(permissions.PlayerCount);
                soundedBranches = 0;
                run.RecoveryGranted += wholeTeam => permissions.PlayApprovedEffect(
                    wholeTeam ? SoundIds.TeamRecovery : SoundIds.PersonalRecovery);
            }
            carry += Time.fixedDeltaTime;
            while (carry >= StepSeconds && run.Failed == Failure.None && !run.Cleared)
            {
                carry -= StepSeconds;
                float beforeX = run.X;
                bool boosted = run.LoopBoosted;
                int shaftRock = run.ShaftRock, ventA = run.VentA, ventB = run.VentB;
                while (inputs.Count != 0)
                {
                    var input = inputs.Dequeue();
                    if (run.Input(input.Slot, input.Pressed))
                        permissions.PlayApprovedActionSound(input.Slot);
                }
                run.Step();
                if (!boosted && run.LoopBoosted) permissions.PlayApprovedEffect(SoundIds.Success);
                if (shaftRock < 0 && run.ShaftRock >= 0 || ventA < 0 && run.VentA >= 0 || ventB < 0 && run.VentB >= 0)
                    permissions.PlayApprovedEffect(SoundIds.Warning);
                if (run.Riding)
                {
                    bool Crossed(float x) => beforeX < x && run.X >= x;
                    if (Crossed(RockStart(FirstRock) - RockWarningLead) || Crossed(RockStart(EarlyStalactite) - 2.4f) ||
                        Crossed(RockStart(LateStalactite) - 2.4f) || Crossed(LowerRockCue - RockWarningLead) ||
                        Crossed(RecoveryRockCue - RockWarningLead)) permissions.PlayApprovedEffect(SoundIds.Warning);
                    int branch = run.Ground == UpperBranch ? 1 : run.Ground == LowerBranch ? 2 : 0;
                    if (branch != 0 && (soundedBranches & branch) == 0)
                    {
                        soundedBranches |= branch;
                        permissions.PlayApprovedEffect(SoundIds.Button);
                    }
                }
            }

            transform.position = new Vector3(run.X, run.Y + (run.Riding ? .84f : .4f), 0);
            permissions.PublishStageBalances(run.Stock(0), run.Stock(1), run.Stock(2), run.Stock(3));
            CurrentState = new View
            {
                X = run.X, Y = run.Y, Speed = run.Speed, CartAngle = run.CartAngle, Wave = run.WaveX,
                Looping = run.Looping, LoopMissed = run.LoopMissed, LoopReturning = run.LoopReturning, LoopBoosted = run.LoopBoosted,
                Tick = run.Tick, Board = run.BoardTick, ShaftRock = run.ShaftRock, ShaftRefillReady = run.ShaftRefillReadyTick,
                RockA = run.RockA, EarlyStalactite = run.EarlyStalactiteTick, LateStalactite = run.LateStalactiteTick,
                LowerRock = run.LowerRockTick, RecoveryRock = run.RecoveryRockTick,
                VentA = run.VentA, VentB = run.VentB, FirstSurge = run.FirstSurgeTick,
                MergeSurge = run.MergeSurgeTick, LastSurge = run.LastSurgeTick,
                Presses = run.Presses, Launches = run.Launches, Direction = (byte)(run.Direction < 0 ? 1 : 0), Floor = (byte)(run.Ground + 1),
                CollectedRefills = run.CollectedRefills, Failed = (byte)run.Failed, Shelf = (byte)run.ShelfReached,
                RelayLand = run.RelayLandingTick, RelayX = run.RelayLandingX, RelayJump = run.RelayJumpTick,
                CartAirJumps = (byte)run.CartAirJumps, LastCartJump = run.LastCartJumpTick
            };
            if (run.Failed != Failure.None)
                character.TryFailStage(run.Failed == Failure.Fall ? SoundIds.Fall : null);
            else if (run.Cleared) character.TryClearStage();
        }

        private void LateUpdate()
        {
            if (!IsStageActive) return;
            View view = CurrentState;
            bool ready = view.Tick > 0;
            bool riding = ready && view.Board >= 0;
            bool justBoarded = riding && lastTick < view.Board;
            bool playing = character.Phase == SharedGamePhase.Playing;
            AudioManager.SetStageLoop(SoundIds.CartTravel, riding && playing && character.IsStageGameplayRunning &&
                view.Failed == 0 && (view.Floor > 0 || view.Looping || view.LoopReturning));
            if (view.Tick < lastTick) snap = true;
            bool relayContact = riding && view.RelayLand >= 0 && view.RelayLand != lastRelay;
            if (relayContact && !snap && Age(view.Tick, view.RelayLand) < .25f)
            {
                impact = Mathf.Max(impact, LandingShake);
                if (relayChime && audioSource) audioSource.PlayOneShot(relayChime, .68f);
                else PlayImpact(.42f);
            }
            else if (riding && !snap && (lastFloor == 0 && view.Floor > 0 || justBoarded))
            {
                impact = Mathf.Max(impact, LandingShake);
                PlayImpact(.33f);
            }
            if (view.Failed != 0 && playing == false && view.Tick != lastTick) PlayImpact(.54f);
            if (riding && !snap && (view.FirstSurge > lastTick || view.MergeSurge > lastTick || view.LastSurge > lastTick))
                PlayImpact(.27f);
            if (!riding) impact = 0f;
            else if (playing && !snap && view.Launches > lastLaunches) impact = JumpShake;
            if (riding && playing && !snap &&
                (StalactiteSettled(EarlyStalactite, view, view.EarlyStalactite) ||
                StalactiteSettled(LateStalactite, view, view.LateStalactite)))
            {
                impact = Mathf.Max(impact, RockShake);
                PlayImpact(.3f);
            }
            bool landedOnShaft = !riding && view.Floor > 0 && view.Floor != lastFloor;
            lastFloor = view.Floor;
            lastLaunches = view.Launches;
            lastTick = view.Tick;
            lastRelay = riding ? view.RelayLand : -1;

            Vector2 target = ready ? new Vector2(view.X, view.Y) : new Vector2(StartX, StartY);
            float ease = 1 - Mathf.Exp(-26 * Time.unscaledDeltaTime);
            renderedPosition = snap || !ready || landedOnShaft ? target : Vector2.Lerp(renderedPosition, target, ease);
            renderedWaveX = snap || !riding || justBoarded ? view.Wave : Mathf.Lerp(renderedWaveX, view.Wave, ease);
            float clock = view.Tick * StepSeconds;
            float targetTilt = riding ? view.CartAngle : 0f;
            cartTilt = snap ? targetTilt : Mathf.LerpAngle(cartTilt, targetTilt, ease);
            if (cart)
            {
                Vector2 cartFeet = riding ? renderedPosition : new Vector2(BoardingX + .44f, BoardingY);
                Quaternion rotation = Quaternion.Euler(0, 0, cartTilt);
                cart.SetPositionAndRotation((Vector3)cartFeet + rotation * (Vector3.up * .49f), rotation);
            }
            DrawChick(view, riding, playing, clock);
            DrawLift(view, riding);
            DrawHazards(view, riding, ready, clock);
            DrawRouteSignals(view, riding, clock);
            MoveCamera(view, riding, playing);
            if (riding && playing && stoneImpact && view.Tick >= nextRumbleTick)
            {
                float pressure = WavePressure(view);
                if (pressure > .33f)
                {
                    lavaAudio.PlayOneShot(stoneImpact, Mathf.Lerp(.07f, .2f, pressure));
                    nextRumbleTick = view.Tick + Mathf.RoundToInt(Mathf.Lerp(134f, 60f, pressure));
                }
            }
            impact = Mathf.MoveTowards(impact, 0, Time.unscaledDeltaTime * .31f);
            snap = false;
        }

        private void DrawLift(View view, bool riding)
        {
            Vector3 height = Vector3.up * (riding ? LiftOffset(view.Tick, view.Board) : 0f);
            if (liftRail) liftRail.position = liftOrigin + height;
            if (relayRailSignal) relayRailSignal.transform.position = liftSignalOrigin + height;
        }

        private bool StalactiteSettled(Trap rock, View view, int start)
        {
            return start >= 0 && Mathf.Abs(view.X - rock.X) < 8f &&
                Age(view.Tick, start) >= StalactiteFallTime && Age(lastTick, start) < StalactiteFallTime;
        }

        private void DrawChick(View view, bool riding, bool playing, float clock)
        {
            if (!chick) return;
            Quaternion rotation = Quaternion.Euler(0, 0, riding ? cartTilt : 0f);
            Vector3 offset = Vector3.up * (riding ? .89f : .4f) + chickOffset;
            chick.transform.SetPositionAndRotation((Vector3)renderedPosition + rotation * offset, rotation);
            chick.flipX = !riding && view.Direction != 0;
            chick.sprite = !riding && playing && view.Floor == 0 && chickJump ? chickJump
                : !riding && playing && chickRun.Length > 0 ? chickRun[Mathf.FloorToInt(clock * 9) % chickRun.Length] : chickIdle;
        }

        private void DrawHazards(View view, bool riding, bool ready, float clock)
        {
            SetVisible(wave, riding);
            SetVisible(wake, riding);
            float surgeBlend = DrawSurge(view, riding);
            if (riding && wave)
            {
                float heat = WavePressure(view);
                float pulse = .5f + .5f * Mathf.Sin(clock * 10f);
                float surface = WaveSurface(renderedWaveX);
                float crestWidth = crestArt ? crestArt.sprite.bounds.size.x * crestScale.x * 1.65f : 10.5f;
                wave.localScale = new Vector3(crestScale.x * 1.65f, crestScale.y * (1.43f + .15f * pulse), crestScale.z);
                wave.position = new Vector3(renderedWaveX - crestWidth * .5f + .1f, surface + 1.7f + .18f * pulse, 0);
                if (crestArt)
                {
                    Color tint = Color.Lerp(Color.white, new Color(1f, .76f, .54f), heat * pulse * .65f);
                    tint.a = 1f - surgeBlend;
                    crestArt.color = tint;
                }
                if (wake)
                {
                    wake.localScale = new Vector3(wakeScale.x * 1.32f, wakeScale.y * (2.1f + pulse * .24f), wakeScale.z);
                    Vector3 position = new(renderedWaveX - 13.2f, surface - .74f, 0f);
                    if (wakeArt && surgeBlend > 0f)
                    {
                        Vector3 span = Vector3.Scale(wakeArt.sprite.bounds.size, wake.lossyScale);
                        var lowFront = new Vector3(renderedWaveX - span.x * .5f, surface - span.y * .5f + .26f, 0f);
                        position = Vector3.Lerp(position, lowFront, surgeBlend);
                    }
                    wake.position = position;
                    if (wakeArt)
                    {
                        Color tint = Color.Lerp(new Color(.78f, .43f, .37f), Color.white, .48f + heat * .36f);
                        tint.a = Mathf.Lerp(1f, .30f + heat * .32f, surgeBlend);
                        wakeArt.color = tint;
                    }
                }
            }
            if (shaftLava)
            {
                float top = ShaftLavaAt(riding ? view.Board * StepSeconds : clock);
                float height = top - ShaftBottom;
                Vector3 scale = shaftLava.localScale;
                var sprite = shaftLava.GetComponent<SpriteRenderer>().sprite;
                shaftLava.localScale = new Vector3(scale.x, height / sprite.bounds.size.y, scale.z);
                shaftLava.position = new Vector3(ShaftCenter, top - height * .5f, 0);
            }

            bool shaftActive = ready && !riding && TryShaftRock(view.Tick, view.ShaftRock, out _);
            SetVisible(shaftBoulder, shaftActive);
            if (shaftActive && shaftBoulder && TryShaftRock(view.Tick, view.ShaftRock, out Vector2 fall))
                shaftBoulder.SetPositionAndRotation(fall, Quaternion.Euler(0, 0, -clock * 196f));
            DrawRock(0, FirstRock, view.Tick, riding ? view.RockA : -1, riding ? view.X : -100);
            DrawStalactite(0, EarlyStalactite, view, riding, view.EarlyStalactite);
            DrawStalactite(1, LateStalactite, view, riding, view.LateStalactite);
            for (int i = 0; i < lowerRocks.Length; i++)
                DrawForkRock(lowerRocks[i], true, i, view.Tick, riding ? view.LowerRock : -1);
            if (boulders.Length >= 3) DrawForkRock(boulders[2], false, 0, view.Tick, riding ? view.RecoveryRock : -1);
            if (rockWarnings.Length >= 3) TintCue(rockWarnings[2], BoardGold, 0f);
            float overheadAge = ready && riding ? Age(view.Tick, view.RockA) : -1;
            SetVisible(overheadRock, overheadAge is >= 0 and < 1.45f);
            if (overheadRock && overheadRock.gameObject.activeSelf)
            {
                float arc = Mathf.Sin(Mathf.Clamp01(overheadAge / 1.45f) * Mathf.PI);
                overheadRock.SetPositionAndRotation(new Vector3(RoofLeft + overheadAge * 5.7f, RoofBottom + 1.23f + arc * 1.03f),
                    Quaternion.Euler(0, 0, -overheadAge * 285));
            }
            DrawVent(0, FirstVent, view.Tick, ready && riding ? view.VentA : -1);
            DrawVent(1, SecondVent, view.Tick, ready && riding ? view.VentB : -1);

            for (int i = 0; i < breakawayTrestles.Length; i++)
            {
                Transform fragment = breakawayTrestles[i];
                if (!fragment) continue;
                Vector3 origin = trestleOrigins[i];
                float fallDistance = riding ? Mathf.Max(0, view.Wave - origin.x + 1.7f) : 0;
                SetVisible(fragment, fallDistance < 6);
                fragment.SetPositionAndRotation(origin + Vector3.down * (.21f * fallDistance * fallDistance),
                    Quaternion.Euler(0, 0, -12 * fallDistance));
            }
            for (int i = 0; i < jumpRefills.Length; i++)
            {
                Transform refill = jumpRefills[i];
                if (!refill) continue;
                SetVisible(refill, i < 2 && !riding && (i != 0 || view.Tick >= view.ShaftRefillReady));
                Vector3 position = refillOrigins[i];
                if (i == 0) position = new Vector3(ShaftRefillX, ShaftRefillY, position.z);
                refill.position = position + Vector3.up * (Mathf.Sin(clock * 4 + i) * .085f);
            }
            DrawRailRefills(view, clock);
        }

        private void BuildRailRefills()
        {
            if (jumpRefills.Length == 0 || !jumpRefills[^1] || personalRefillSprites.Length < 4) return;
            Transform template = jumpRefills[^1];
            for (int row = 0; row < RefillRowCount; row++)
            {
                for (int position = 0; position < 4; position++)
                {
                    Transform marker = Instantiate(template, template.parent);
                    marker.name = $"Rail refill {row + 1} ({position + 1})";
                    marker.gameObject.SetActive(false);
                    SpriteRenderer sprite = marker.GetComponent<SpriteRenderer>();
                    sprite.color = Color.white;
                    railRefillArt[row, position] = sprite;
                }
            }
        }

        private void DrawRailRefills(View view, float clock)
        {
            int players = permissions.PlayerCount;
            for (int row = 0; row < RefillRowCount; row++)
            {
                for (int position = 0; position < 4; position++)
                {
                    SpriteRenderer marker = railRefillArt[row, position];
                    if (!marker) continue;
                    bool visible = players >= 2 && position < RefillCount(row, players) && (view.CollectedRefills & RefillBit(row, position)) == 0;
                    SetVisible(marker.transform, visible);
                    if (!visible) continue;
                    var refill = RailRefill(row, position, players);
                    marker.sprite = personalRefillSprites[refill.Slot];
                    float y = CartSurface(refill.Rail, refill.X, view.Tick, view.Board, out _);
                    marker.transform.position = new Vector3(refill.X, y + .68f + Mathf.Sin(clock * 4f + position) * .085f);
                }
            }
        }

        private float DrawSurge(View view, bool riding)
        {
            if (surgeVisual == null) return 0f;
            surgeImpactAge = view.Failed == (byte)Failure.Surge ? Mathf.Min(.2f, surgeImpactAge + Time.unscaledDeltaTime) : 0f;
            if (riding && UpcomingSurge(view, out float x, out float height) && height > .035f)
            {
                float rollThrough = Mathf.SmoothStep(0f, 2.35f, surgeImpactAge / .2f);
                x += rollThrough;
                surgeVisual.Draw(x, height, view.X - x, renderedWaveX, view.Tick * StepSeconds + surgeImpactAge, view.Failed == 0);
                return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.035f, .32f, height));
            }
            surgeVisual.Hide();
            return 0f;
        }

        private static bool UpcomingSurge(View view, out float x, out float height) =>
            TrySurge(LastSurgeCue, view.Tick, view.LastSurge, out x, out height) ||
            TrySurge(ForkMerge, view.Tick, view.MergeSurge, out x, out height) ||
            TrySurge(FirstSurgeCue, view.Tick, view.FirstSurge, out x, out height);

        private void DrawStalactite(int index, Trap trap, View view, bool riding, int start)
        {
            if (!stalactites[index]) return;
            SpriteRenderer rock = stalactites[index];
            rock.enabled = riding;
            if (riding)
            {
                Vector2 tip = StalactiteTip(trap, view.Tick, start);
                float ceiling = GroundY(trap.X) + StalactiteCeiling;
                Vector2 size = stalactiteSprite.rect.size / stalactiteSprite.pixelsPerUnit;
                rock.transform.position = tip;
                rock.transform.localScale = new Vector3(trap.Size * 2.55f / size.x, (ceiling - tip.y) / size.y, 1f);
                rock.color = new Color(.88f, .79f, .75f);
            }
            bool warned = riding && view.X >= RockStart(trap) - 2.4f && view.X < trap.X + StalactiteTrackHalfWidth(trap);
            SetVisible(stalactiteTrackWarnings[index], warned);
        }

        private static void DrawForkRock(Transform rock, bool lower, int index, int tick, int at)
        {
            if (!rock) return;
            bool active = TryForkRock(lower, index, tick, at, out Vector2 pose, out float roll);
            SetVisible(rock, active);
            if (active)
            {
                var sprite = rock.GetComponent<SpriteRenderer>().sprite;
                float diameter = 2f * (lower ? LowerRockRadius : RecoveryRockRadius);
                rock.localScale = new Vector3(diameter / sprite.bounds.size.x, diameter / sprite.bounds.size.y, 1f);
                rock.SetPositionAndRotation(pose, Quaternion.Euler(0, 0, 24f + roll * 333f));
            }
        }

        private void DrawRock(int i, Trap trap, int tick, int at, float playerX)
        {
            float age = Age(tick, at);
            if (i < rockWarnings.Length && rockWarnings[i])
            {
                float fromRock = playerX - RockStart(trap);
                float light = fromRock >= -RockWarningLead && (at < 0 || age < RockDropSeconds + .24f)
                    ? (at < 0 ? .55f + .45f * Mathf.Sin(tick * .23f) : 1 - Mathf.Clamp01(age / (RockDropSeconds + .24f))) : 0;
                TintCue(rockWarnings[i], BoardGold, light);
            }
            if (i >= boulders.Length || !boulders[i]) return;
            Transform rock = boulders[i];
            bool active = TryRock(trap, tick, at, out Vector2 pose, out float roll);
            SetVisible(rock, active);
            if (active) rock.SetPositionAndRotation(pose, Quaternion.Euler(0, 0, 42 + roll * 320f));
        }

        private void DrawRouteSignals(View view, bool riding, float clock)
        {
            float boarding = !riding ? (view.Shelf >= Shelves.Length - 2 ? .64f + Mathf.Sin(clock * 8) * .3f : .27f) : 0;
            TintCue(boardSignal, BoardGold, boarding);
            float forkPulse = .64f + Mathf.Sin(clock * 11f) * .28f;
            TintCue(upperBranchCue, RelayReady, riding && view.X > LowerRockCue - 7f && view.X < UpperBranchEnd ? forkPulse : .2f);
            TintCue(lowerBranchCue, BoardGold, riding && view.X > UpperGapLeft - 6f && view.X < ForkMerge ? forkPulse : .2f);
            bool approach = riding && view.X >= Rails[RelayRail - 1][^1].x - 9f && view.RelayJump < 0;
            float contactAge = riding ? Age(view.Tick, view.RelayLand) : -1;
            float flash = contactAge is >= 0 and < .24f ? 1 - contactAge / .24f : 0;
            TintCue(relayRailSignal, RelayReady, Mathf.Max(flash, approach ? .6f : .22f));
            TintCue(relaySparks, RelayReady, flash);
            if (relaySparks && flash > 0)
                relaySparks.transform.position = new Vector3(view.RelayX, CartSurface(RelayRail, view.RelayX, view.Tick, view.Board, out _) + .16f, 0);
            float trail = riding ? Mathf.Max(Mathf.InverseLerp(8.5f, 11.1f, view.Speed) * .53f, WavePressure(view) * .62f) : 0;
            if (riding && view.Floor == 0) trail *= .35f;
            TintCue(speedTrail, new Color(1, .72f, .5f), trail);
            if (speedTrail && trail > 0)
            {
                Vector3 at = new(renderedPosition.x - 2.06f, renderedPosition.y + .32f + Mathf.Sin(clock * 25f) * .07f, 0);
                speedTrail.transform.SetPositionAndRotation(at, Quaternion.Euler(0, 0, cartTilt * .42f));
            }
        }

        private static void TintCue(SpriteRenderer sprite, Color color, float alpha)
        {
            if (!sprite) return;
            sprite.enabled = alpha > .01f;
            if (!sprite.enabled) return;
            color.a = alpha;
            sprite.color = color;
        }

        private void DrawVent(int i, Trap trap, int tick, int at)
        {
            float height = Jet(trap, tick, at);
            float age = Age(tick, at);
            if (i < ventWarning.Length && ventWarning[i])
            {
                ventWarning[i].transform.position = new Vector3(trap.X, GroundY(trap.X) - .24f, 0f);
                Color ember = new(1f,.47f,.12f);
                ventWarning[i].color = Color.Lerp(new Color(.46f,.16f,.13f), ember, age is >= 0 and < 1.7f ? .6f + .4f * Mathf.Sin(age * 22) : .15f);
            }
            if (i >= vents.Length || !vents[i]) return;
            var vent = vents[i];
            vent.enabled = height > .045f;
            if (!vent.enabled) return;
            Vector3 scale = vent.transform.localScale;
            vent.transform.localScale = new Vector3(scale.x, height / vent.sprite.bounds.size.y, scale.z);
            vent.transform.position = new Vector3(trap.X, GroundY(trap.X) + height * .5f, 0);
        }

        private void MoveCamera(View view, bool riding, bool playing)
        {
            if (!stageCamera) return;
            // The recovery branch is playable. Only stop below the local rail surface.
            if (!snap && (character.IsFallRetry || (riding && !view.Looping &&
                renderedPosition.y < WaveSurface(renderedPosition.x) - .85f))) return;
            float dt = Time.unscaledDeltaTime;
            float pressure = riding && playing && !view.Looping ? WavePressure(view) : 0f;
            float surgePressure = 0f;
            if (riding && playing && !view.Looping && UpcomingSurge(view, out float crestX, out _))
            {
                float gap = view.X - crestX;
                surgePressure = Mathf.InverseLerp(10f, 4.3f, gap) * (1f - Mathf.InverseLerp(.35f, 2.7f, -gap));
            }
            float targetSize = Mathf.Lerp(CameraSize, SurgeCameraSize, Mathf.Max(pressure * .55f, surgePressure));
            float zoomRate = targetSize > stageCamera.orthographicSize ? 7f : 4f;
            stageCamera.orthographicSize = snap ? targetSize
                : Mathf.Lerp(stageCamera.orthographicSize, targetSize, 1f - Mathf.Exp(-zoomRate * dt));

            float halfWidth = CameraSize * stageCamera.aspect;
            float horizontalRoom = Mathf.Max(.15f, stageCamera.orthographicSize * stageCamera.aspect - .8f);
            float factor = Mathf.InverseLerp(7, 13, view.Speed);
            float look = 0f;
            if (riding)
            {
                float rock = RockPreview(view.X, FirstRock);
                look = Mathf.Lerp(.42f, .61f, factor) * halfWidth + rock * .4f;
                if (view.LoopReturning) look = -.18f * halfWidth;
                if (renderedPosition.x > 191f) look = halfWidth * .47f;
            }
            look -= pressure * .85f;
            look = Mathf.Lerp(look, -.45f, surgePressure * .88f);
            float boardingLook = Mathf.SmoothStep(0f, .65f, Mathf.InverseLerp(2.8f, 4.1f, renderedPosition.y));
            Vector3 desired = new(riding ? renderedPosition.x + look : ShaftCenter + boardingLook,
                renderedPosition.y + (riding ? .6f : .96f), stageCamera.transform.position.z);
            if (view.Looping)
            {
                desired.x = (LoopStart + LoopExit) * .5f + .6f;
                desired.y = GroundY(LoopStart) + 2.35f;
            }
            float blend = 1 - Mathf.Exp(-14f * dt);
            float verticalBlend = riding && !view.Looping && view.Floor == 0 ? 1 - Mathf.Exp(-5.5f * dt) : blend;
            float followY = Mathf.Lerp(cameraCenter.y, desired.y, verticalBlend);
            cameraCenter = snap ? desired : Vector3.Lerp(cameraCenter, desired, blend);
            if (!snap) cameraCenter.y = followY;
            cameraCenter.x = Mathf.Clamp(cameraCenter.x, renderedPosition.x - horizontalRoom, renderedPosition.x + horizontalRoom);
            cameraCenter.y = Mathf.Clamp(cameraCenter.y, renderedPosition.y - 1.55f, renderedPosition.y + 2.35f);

            float targetRumble = riding && playing ? RollingRockPressure(view) * RockShake : 0f;
            rockRumble = snap || !riding ? targetRumble : Mathf.Lerp(rockRumble, targetRumble, 1f - Mathf.Exp(-10f * dt));
            float clock = Time.unscaledTime;
            float shakeX = rockRumble * .65f * Mathf.Sin(clock * 54f);
            float shakeY = Mathf.Clamp(impact * Mathf.Sin(clock * 87f) +
                (rockRumble + pressure * .014f) * Mathf.Sin(clock * 66f), -.12f, .12f);
            Vector3 framed = cameraCenter + new Vector3(shakeX, shakeY, 0f);
            float extent = stageCamera.orthographicSize * stageCamera.aspect;
            framed.x = Mathf.Clamp(framed.x, ShaftCenter - 7.2f + extent, ExitX + 2f - extent);
            stageCamera.transform.position = framed;
        }

        private static float RollingRockPressure(View view)
        {
            float pressure = 0f;
            if (TryRock(FirstRock, view.Tick, view.RockA, out Vector2 position, out float roll) && roll > 0f)
                Consider(position);
            if (TryForkRock(true, 0, view.Tick, view.LowerRock, out position, out roll) && roll > 0f)
                Consider(position);
            if (TryForkRock(true, 1, view.Tick, view.LowerRock, out position, out roll) && roll > 0f)
                Consider(position);
            if (TryForkRock(false, 0, view.Tick, view.RecoveryRock, out position, out roll) && roll > 0f)
                Consider(position);
            return pressure;

            void Consider(Vector2 rock)
            {
                float ahead = rock.x - view.X;
                if (ahead < 0f) return;
                float closeness = Mathf.InverseLerp(7.5f, 1.4f, ahead);
                float alignment = 1f - Mathf.InverseLerp(2.2f, 5f, Mathf.Abs(rock.y - view.Y));
                pressure = Mathf.Max(pressure, closeness * alignment);
            }
        }

        private static float WavePressure(View view) => Mathf.InverseLerp(CloseWaveDistance + 1f, 2.2f, view.X - view.Wave);

        private static float RockPreview(float x, Trap trap)
        {
            float start = RockStart(trap);
            return Mathf.InverseLerp(start - RockWarningLead - 5, start - RockWarningLead, x)
                * (1 - Mathf.InverseLerp(trap.X - 3f, trap.X + 3f, x));
        }

        private static void SetVisible(Transform target, bool visible)
        {
            if (target && target.gameObject.activeSelf != visible) target.gameObject.SetActive(visible);
        }

        private void PlayImpact(float volume)
        {
            if (stoneImpact && audioSource) audioSource.PlayOneShot(stoneImpact, volume);
        }

        private void DrawHazardWarnings(View view, bool riding)
        {
            if (!stageCamera || view.Tick == 0 || Event.current.type != EventType.Repaint ||
                character.Phase != SharedGamePhase.Playing) return;

            Rect screen = stageCamera.pixelRect;
            float scale = Mathf.Clamp(screen.height / 1080f, .52f, 1.35f);
            var screenCenter = new Vector2(screen.center.x, Screen.height - screen.center.y);
            var halfSize = new Vector2(Mathf.Max(1f, screen.width * .5f - 82f * scale),
                Mathf.Max(1f, screen.height * .5f - 82f * scale));
            bool surgeApproaching = riding && IsSurgeApproaching(view);
            bool finalSurgeBreaking = riding && IsFinalSurgeBreaking(view);
            bool lavaWarning = riding && (surgeApproaching || finalSurgeBreaking || IsRearLavaOffscreen(view));
            if (lavaWarning)
            {
                Vector2 lavaBadge = screenCenter + Vector2.left * halfSize.x;
                DrawEdgeWarning(lavaBadge, Vector2.left, scale);
                if (surgeApproaching || finalSurgeBreaking)
                {
                    var label = new Rect(lavaBadge.x + 44f * scale, lavaBadge.y - 19f * scale, 192f * scale, 38f * scale);
                    Color background = finalSurgeBreaking ? new Color(.45f, .12f, .045f, .98f) : (Color)WarningInk;
                    GUI.DrawTexture(label, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, background, 0, 7f * scale);
                    lavaWarningStyle.fontSize = Mathf.RoundToInt(19f * scale);
                    GUI.Label(label, finalSurgeBreaking ? "용암 파도 덮침" : "뒤에서 용암 파도", lavaWarningStyle);
                }
            }

            Vector2 target = default;
            float nearest = float.PositiveInfinity;
            if (riding)
            {
                ConsiderRock(FirstRock, view.RockA);
                ConsiderStalactite(EarlyStalactite, view.EarlyStalactite);
                ConsiderStalactite(LateStalactite, view.LateStalactite);
                ConsiderFork(true, 0, LowerRockCue, view.LowerRock);
                ConsiderFork(true, 1, LowerRockCue, view.LowerRock);
                ConsiderFork(false, 0, RecoveryRockCue, view.RecoveryRock);
            }
            else if (TryShaftRock(view.Tick, view.ShaftRock, out Vector2 falling) && falling.y >= view.Y + .2f)
                Consider(falling);

            if (float.IsPositiveInfinity(nearest)) return;
            Vector2 offset = new((target.x - .5f) * screen.width, (.5f - target.y) * screen.height);
            float horizontalRatio = Mathf.Abs(offset.x) / halfSize.x;
            float verticalRatio = Mathf.Abs(offset.y) / halfSize.y;
            bool onSide = horizontalRatio >= verticalRatio;
            Vector2 center = screenCenter + offset / Mathf.Max(horizontalRatio, verticalRatio);
            if (lavaWarning && onSide && offset.x < 0f && Mathf.Abs(center.y - screenCenter.y) < 80f * scale)
                center.y = screenCenter.y - 80f * scale;
            Vector2 outward = onSide ? new Vector2(Mathf.Sign(offset.x), 0f) : new Vector2(0f, Mathf.Sign(offset.y));
            DrawEdgeWarning(center, outward, scale);

            void ConsiderRock(Trap rock, int start)
            {
                if (start < 0 && view.X < RockStart(rock) - RockWarningLead) return;
                if (TryRock(rock, view.Tick, start < 0 ? view.Tick : start, out Vector2 pose, out _) &&
                    pose.x >= view.X - .4f) Consider(pose);
            }

            void ConsiderStalactite(Trap rock, int start)
            {
                if (view.X < RockStart(rock) - 2.4f || view.X > rock.X + .25f) return;
                Consider(StalactiteTip(rock, view.Tick, start));
            }

            void ConsiderFork(bool lower, int index, float cue, int start)
            {
                if (start < 0 && view.X < cue - RockWarningLead) return;
                int predicted = view.Tick - Mathf.RoundToInt(index * .32f / StepSeconds) - 1;
                if (TryForkRock(lower, index, view.Tick, start < 0 ? predicted : start, out Vector2 pose, out _) &&
                    pose.x >= view.X - .4f) Consider(pose);
            }

            void Consider(Vector2 position)
            {
                Vector2 delta = position - new Vector2(view.X, view.Y);
                float distance = delta.sqrMagnitude;
                if (distance >= nearest) return;
                Vector3 viewport = stageCamera.WorldToViewportPoint(position);
                if (viewport.x is >= 0f and <= 1f && viewport.y is >= 0f and <= 1f) return;
                nearest = distance;
                target = viewport;
            }
        }

        private bool IsRearLavaOffscreen(View view)
        {
            if (UpcomingSurge(view, out float crestX, out _) && view.X - crestX is > 0f and <= 9f)
                return IsAtLeftEdge(crestX);

            float gap = view.X - view.Wave;
            return gap > WaveContactDistance && gap <= CloseWaveDistance + view.Speed * .45f && IsAtLeftEdge(renderedWaveX);

            bool IsAtLeftEdge(float x) => stageCamera.WorldToViewportPoint(new Vector3(x, WaveSurface(x))).x < .065f;
        }

        private static bool IsSurgeApproaching(View view)
        {
            if (UpcomingSurge(view, out float crestX, out _) && view.X - crestX is > SurgeJumpGap and <= 9f) return true;
            return Soon(FirstSurgeCue, view.FirstSurge, .85f) || Soon(ForkMerge, view.MergeSurge, .85f) ||
                Soon(LastSurgeCue, view.LastSurge, .95f);

            bool Soon(float cue, int start, float lead) => start < 0 && cue - view.X > 0f && cue - view.X <= view.Speed * lead;
        }

        private static bool InFinalJumpZone(View view) => view.X >= TripleGapTakeoff - 6f && view.Floor != RelayRail + 2;

        private static bool IsFinalSurgeBreaking(View view) => InFinalJumpZone(view) &&
            TrySurge(LastSurgeCue, view.Tick, view.LastSurge, out float crestX, out _) &&
            view.X - crestX is >= -1.65f and <= SurgeJumpGap;

        private void DrawEdgeWarning(Vector2 center, Vector2 outward, float scale)
        {
            var border = CenteredSquare(center, 72f * scale);
            var plate = CenteredSquare(center, 67f * scale);
            GUI.DrawTexture(border, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, WarningYellow, 0, 12f * scale);
            GUI.DrawTexture(plate, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, WarningInk, 0, 10f * scale);
            GUI.DrawTexture(CenteredSquare(center, 58f * scale), warningTriangle);

            Vector2 arrow = center + outward * 54f * scale;
            Matrix4x4 matrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(outward.y, outward.x) * Mathf.Rad2Deg, arrow);
            GUI.DrawTexture(CenteredSquare(arrow, 38f * scale), warningArrow);
            GUI.matrix = matrix;
        }

        private static Rect CenteredSquare(Vector2 center, float size) =>
            new(center.x - size * .5f, center.y - size * .5f, size, size);

        private static Texture2D CreateEdgeWarningGlyph(bool triangle)
        {
            const int size = 96;
            var pixels = new Color32[size * size];
            Vector2 upper = new(.27f, .13f), tip = new(.67f, .5f), lower = new(.27f, .87f);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    var point = new Vector2((x + .5f) / size, 1f - (y + .5f) / size);
                    if (triangle)
                    {
                        float width = .48f * Mathf.InverseLerp(.05f, .91f, point.y);
                        if (point.y > .91f || Mathf.Abs(point.x - .5f) > width) continue;
                        bool mark = Mathf.Abs(point.x - .5f) < .06f && point.y is > .36f and < .65f ||
                            (point - new Vector2(.5f, .75f)).sqrMagnitude < .0042f;
                        pixels[y * size + x] = mark ? WarningInk : WarningYellow;
                    }
                    else
                    {
                        float distance = Mathf.Min(DistanceToSegment(point, upper, tip), DistanceToSegment(point, tip, lower));
                        if (distance < .116f) pixels[y * size + x] = distance < .078f ? WarningYellow : WarningInk;
                    }
                }
            return CreateWarningTexture(size, size, pixels);
        }

        private static float DistanceToSegment(Vector2 point, Vector2 from, Vector2 to)
        {
            Vector2 span = to - from;
            return (point - from - span * Mathf.Clamp01(Vector2.Dot(point - from, span) / span.sqrMagnitude)).magnitude;
        }

        private void OnGUI()
        {
            if (!IsStageActive) return;
            if (textStyle == null)
            {
                hudFont = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Apple SD Gothic Neo", "Arial" }, 17);
                textStyle = new GUIStyle(GUI.skin.label) { font = hudFont, fontSize = 17, alignment = TextAnchor.MiddleCenter,
                    normal = { textColor = new Color(1, .92f, .76f) } };
                surgeStyle = new GUIStyle(textStyle) { fontSize = 23 };
                lavaWarningStyle = new GUIStyle(textStyle) { fontStyle = FontStyle.Bold, wordWrap = false,
                    normal = { textColor = WarningYellow } };
                dialNumberStyle = new GUIStyle(textStyle) { fontSize = 24, fontStyle = FontStyle.Bold };
                dialLabelStyle = new GUIStyle(textStyle) { fontSize = 12 };
            }
            View view = CurrentState;
            bool ride = view.Tick > 0 && view.Board >= 0;
            bool rearLavaWarning = ride && WavePressure(view) > .27f;
            bool surgeWarning = false;
            bool loopJumpWarning = ride && view.LoopBoosted && view.X >= LoopTakeoff - 2.8f && view.X < LoopTakeoff;
            bool stalactiteWarning = ride && view.X >= RockStart(EarlyStalactite) - 2.4f && view.X < LateStalactite.X + .5f;
            bool roofWarning = ride && (view.X >= RoofLeft - 3.5f && view.X < RoofRight ||
                view.X >= SecondRoofLeft - 4.5f && view.X < SecondRoofRight);
            string line = ride ? $"수레 탈출   ·   팀 입력 {view.Presses}회" : "발판을 올라 수레로 뛰어들기";
            Color panelColor = new(.19f,.12f,.19f,.9f);
            if (ride && Age(view.Tick, view.Board) < 3.5f) line = "내리막에서 가속 · 오르막에서 감속";
            if (ride && view.X >= RailRefills[0].Landing - 6f && view.X < RailRefills[0].Landing + 1.5f)
                line = "색상 점프권 · 해당 색만 1회 회복";
            if (!ride && view.Shelf == Shelves.Length - 1) line = "수레에 뛰어타기   ·   Space";
            if (!ride && view.Shelf < Shelves.Length - 1) line = "박스를 피해 반대쪽 발판으로 뛰세요";
            if (rearLavaWarning)
            {
                float pulse = .5f + .5f * Mathf.Sin(view.Tick * .085f);
                panelColor = Color.Lerp(panelColor, new Color(.66f, .17f, .085f, .96f), .48f + pulse * .37f);
                line = "뒤에서 용암이 따라옵니다";
            }
            if (ride && view.LoopReturning)
                line = "복귀 선로 · 점프권을 회복하고 다시 도전";
            else if (ride && view.LoopMissed)
                line = "아래 선로 · 끝에서 회전 레일로 복귀";
            else if (loopJumpWarning)
            {
                line = "가속 중 · 선로 끝에서 점프!";
                panelColor = new Color(.09f, .26f, .32f, .94f);
            }
            else if (ride && (view.Looping || view.X >= LoopStart - 6f && view.X < LoopStart))
                line = "회전 레일 · 끝까지 타면 가속";
            else if (roofWarning)
            {
                line = "낮은 천장 · 점프하지 말고 그대로 통과";
                panelColor = new Color(.39f, .24f, .07f, .95f);
            }
            else if (stalactiteWarning)
            {
                line = "낮게 내려온 종유석 · 레일에 붙어 통과";
                panelColor = new Color(.38f, .22f, .075f, .94f);
            }
            else if (ride && view.X >= LowerRockCue - 5f && view.X < UpperBranchLeft + 1f)
                line = "아래 선로에 바위 · 점프해서 위쪽으로";
            else if (ride && view.X >= UpperGapLeft - 5f && view.X < UpperGapLeft)
                line = "갈림길 · 선로 끝에서 뛰면 위쪽으로";
            else if (ride && view.Floor == LowerBranch + 1 && view.X < 166f)
                line = "아래 선로 · 그대로 내려가서 가속";
            else if (ride && view.X >= ForkMerge - 5f && view.X < ForkMerge)
                line = "합류 지점 · 뒤쪽 용암 파도에 대비";
            if (ride && UpcomingSurge(view, out float crestX, out _))
            {
                float gap = view.X - crestX;
                if (gap >= -1.35f)
                {
                    surgeWarning = true;
                    line = gap <= SurgeJumpGap ? "용암 파도 · 밝은 선 위로 점프!" : "뒤에서 용암 파도가 솟아올라요";
                    panelColor = new Color(.62f, .14f, .04f, .94f);
                }
            }
            int combo = ride && InFinalJumpZone(view) ? 3
                : ride && view.X >= DoubleGapTakeoff - 6f && view.RelayLand < 0 ? 2 : 0;
            if (combo > 0 && permissions.PlayerCount >= 2)
            {
                int players = permissions.PlayerCount;
                string first = SlotNames[GapJumpSlot(combo, 0, players)];
                string second = SlotNames[GapJumpSlot(combo, 1, players)];
                int jumped = view.CartAirJumps;
                bool ready = Age(view.Tick, view.LastCartJump) >= (combo == 2 ? .45f : .54f);
                if (jumped == 0)
                {
                    string order = combo == 2 ? $"{first} → {second}" : $"{first} → {second} → {SlotNames[GapJumpSlot(3, 2, players)]}";
                    float takeoff = combo == 2 ? DoubleGapTakeoff : TripleGapTakeoff;
                    line = view.X >= takeoff - 1.1f ? $"{combo}단점프 · {first}, 끝에서 점프!" : $"{combo}단점프 · {order}";
                }
                else if (jumped < combo)
                {
                    string next = SlotNames[GapJumpSlot(combo, jumped, players)];
                    line = ready ? $"{combo}단점프 · {next}, 지금 이어 뛰기!" : $"{combo}단점프 · 다음 {next}";
                }
                else line = $"{combo}단점프 · 앞 선로에 착지";
                panelColor = jumped > 0 && jumped < combo && ready ? new Color(.08f,.35f,.41f,.98f) : new Color(.09f,.23f,.30f,.95f);
            }
            if (view.Failed != 0) line = (Failure)view.Failed switch
            {
                Failure.ShaftLava => "용암이 발판까지 올라왔어요.", Failure.MissedCart => "수레에 착지하지 못했어요.",
                Failure.Roof => "낮은 석문 아래에서는 뛰면 닿아요.", Failure.Jet => "선로 아래 용암이 솟았어요.",
                Failure.Loop => "루프에서 점프해 수레가 선로를 벗어났어요.",
                Failure.Surge => "용암 파도에 휩쓸렸어요",
                Failure.Stalactite => "종유석 아래에서는 레일에 붙어서 달리세요.",
                Failure.Boulder => "굴러오는 돌에 부딪혔어요.", Failure.Wave => "용암 파도에 따라잡혔어요.", _ => "선로에 착지하지 못했어요."
            };
            else if (character.Phase == SharedGamePhase.Cleared) line = $"탈출 성공   ·   팀 입력 {view.Presses}회";
            bool actionWarning = surgeWarning || roofWarning || stalactiteWarning || loopJumpWarning || combo > 0;
            float width = Mathf.Min(actionWarning ? 430f : 370f, Screen.width - 20);
            float top = actionWarning ? Mathf.Min(218f, Screen.height * .21f) : 11f;
            var panel = new Rect((Screen.width - width) * .5f, top, width, actionWarning ? 44f : 38f);
            GUI.DrawTexture(panel, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, panelColor, 0, 9);
            GUI.Label(panel, line, actionWarning ? surgeStyle : textStyle);
            if (ride && view.Failed == 0 && character.Phase != SharedGamePhase.Cleared) DrawSpeed(view);
            DrawHazardWarnings(view, ride);
        }

        private void DrawSpeed(View view)
        {
            if (Event.current.type != EventType.Repaint) return;
            const float KilometersPerHourPerTrackUnit = 10f;
            const int DialMaximum = 160;
            const float Sweep = 190f;
            float speed = view.Speed * KilometersPerHourPerTrackUnit;
            var panel = new Rect((Screen.width - 156f) * .5f, Screen.height - 116f, 156f, 104f);
            GUI.DrawTexture(panel, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0,
                new Color(.12f, .09f, .14f, .96f), 0, 10);
            var hub = new Vector2(panel.center.x, panel.y + 57f);
            for (int mark = 0; mark <= DialMaximum; mark += 10)
            {
                float angle = (mark / (float)DialMaximum - .5f) * Sweep;
                bool major = mark % 40 == 0 || mark == DialMaximum;
                DrawDialMark(hub, angle, 45f, major ? 7f : 4f, major ? 2f : 1f,
                    mark <= speed ? BoardGold : new Color(.55f, .45f, .46f));
                if (!major) continue;
                float radians = angle * Mathf.Deg2Rad;
                var label = hub + new Vector2(Mathf.Sin(radians), -Mathf.Cos(radians)) * 29f;
                GUI.Label(new Rect(label.x - 15f, label.y - 8f, 30f, 16f), mark.ToString(), dialLabelStyle);
            }
            float needle = (Mathf.Clamp01(speed / DialMaximum) - .5f) * Sweep;
            DrawDialMark(hub, needle, 24f, 24f, 2f, new Color(1f, .32f, .16f));
            GUI.DrawTexture(new Rect(hub.x - 3f, hub.y - 3f, 6f, 6f), Texture2D.whiteTexture,
                ScaleMode.StretchToFill, true, 0, BoardGold, 0, 3f);
            GUI.Label(new Rect(panel.x + 30f, panel.yMax - 34f, 60f, 29f), Mathf.RoundToInt(speed).ToString(), dialNumberStyle);
            GUI.Label(new Rect(panel.x + 86f, panel.yMax - 29f, 38f, 23f), "km/h", dialLabelStyle);
        }

        private static void DrawDialMark(Vector2 hub, float angle, float radius, float length, float width, Color color)
        {
            Matrix4x4 matrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(angle, hub);
            GUI.DrawTexture(new Rect(hub.x - width * .5f, hub.y - radius, width, length), Texture2D.whiteTexture,
                ScaleMode.StretchToFill, true, 0, color, 0, 0);
            GUI.matrix = matrix;
        }

        public override void OnDestroy()
        {
            AudioManager.SetStageLoop(SoundIds.CartTravel, false);
            if (character && character.IsLocalPlaytest) character.StageStateChanged -= PhaseChanged;
            if (hudFont) Destroy(hudFont);
            if (roofCap) Destroy(roofCap);
            if (warningTriangle) Destroy(warningTriangle);
            if (warningArrow) Destroy(warningArrow);
            surgeVisual?.Destroy();
            if (warningStripe)
            {
                Destroy(warningStripe.texture);
                Destroy(warningStripe);
            }
            if (stalactiteSprite)
            {
                Destroy(stalactiteSprite.texture);
                Destroy(stalactiteSprite);
            }
            base.OnDestroy();
        }
    }
}
