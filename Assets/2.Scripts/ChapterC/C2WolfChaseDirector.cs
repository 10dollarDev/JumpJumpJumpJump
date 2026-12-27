using System;
using System.Collections.Generic;
using JumpJumpJumpJump.Networking;
using JumpJumpJumpJump.Audio;
using Unity.Netcode;
using UnityEngine;
using static JumpJumpJumpJump.ChapterC.C2MazeRun;

namespace JumpJumpJumpJump.ChapterC
{
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(SharedCharacterNetworkController), typeof(JumpPermissionManager))]
    public sealed class C2WolfChaseDirector : NetworkBehaviour, IStageJumpInput
    {
        [Serializable]
        private sealed class WolfArt
        {
            public Sprite[] runFrames = Array.Empty<Sprite>();
        }

        [SerializeField] private WolfArt wolfA, wolfB;
        [SerializeField] private Camera stageCamera;
        [SerializeField] private GameObject oldCourse;
        [SerializeField] private Sprite[] chickRun = Array.Empty<Sprite>();
        [SerializeField] private Sprite chickJump;

        [Serializable]
        private sealed class FloorArt
        {
            public Transform west, east, pit, returnStair;
            public SpriteRenderer westWall, eastWall, crate, westPlate, eastPlate;
        }

        [SerializeField] private Transform course;
        [SerializeField] private FloorArt[] floorArt;
        [SerializeField] private SpriteRenderer playerStart, background, exit;
        [Serializable]
        private sealed class RefillArt
        {
            public SpriteRenderer sprite;
            [Min(1)] public int floor;
            public JumpPlayerColor color;
        }

        [SerializeField] private SpriteRenderer[] wolves, bridgeArt;
        [SerializeField] private RefillArt[] refillArt;
        [SerializeField] private Sprite[] refillSprites;
        [SerializeField] private Transform[] branchStairs;

        private struct Frame : INetworkSerializable, IEquatable<Frame>
        {
            public Vector2 Player, A, B, C, D;
            public byte Facing, Visible, Floor;
            public ulong Refills;
            public ushort Bridges;
            public int Tick;
            public bool Airborne, Pinched;
            public Outcome Result;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Player);
                serializer.SerializeValue(ref A);
                serializer.SerializeValue(ref B);
                serializer.SerializeValue(ref C);
                serializer.SerializeValue(ref D);
                serializer.SerializeValue(ref Facing);
                serializer.SerializeValue(ref Visible);
                serializer.SerializeValue(ref Floor);
                serializer.SerializeValue(ref Refills);
                serializer.SerializeValue(ref Bridges);
                serializer.SerializeValue(ref Tick);
                serializer.SerializeValue(ref Airborne);
                serializer.SerializeValue(ref Pinched);
                serializer.SerializeValue(ref Result);
            }

            public bool Equals(Frame other) => Tick == other.Tick && Result == other.Result &&
                Player.Equals(other.Player) && A.Equals(other.A) && B.Equals(other.B) && C.Equals(other.C) && D.Equals(other.D) &&
                Facing == other.Facing && Visible == other.Visible && Floor == other.Floor && Refills == other.Refills &&
                Bridges == other.Bridges && Airborne == other.Airborne && Pinched == other.Pinched;
        }

        private const float Units = .025f;
        private const float OriginY = 24f;
        private readonly NetworkVariable<Frame> state = new();
        private readonly Queue<int> pending = new();
        private SharedCharacterNetworkController character;
        private JumpPermissionManager permissions;
        private C2MazeRun run;
        private Frame localFrame;
        private double accumulator;
        private SpriteRenderer chick;
        private Sprite chickIdle;
        private Vector3 chickOffset;
        private CourseLayout layout;
        private Vector3 backdropOffset;
        private Vector2 backdropScale;
        private Font font;
        private GUIStyle cueStyle;
        private bool snapCamera = true;
        private int refillPresentationPlayers;

        bool IStageJumpInput.CanAcceptJump => run?.CanJump == true;
        void IStageJumpInput.QueueJumpInput(int slot, bool pressed)
        {
            if (pressed) pending.Enqueue(slot);
        }

        private void Awake()
        {
            character = GetComponent<SharedCharacterNetworkController>();
            permissions = GetComponent<JumpPermissionManager>();
            Transform art = transform.Find("Chick Art");
            if (art)
            {
                chick = art.GetComponent<SpriteRenderer>();
                if (chick) chickIdle = chick.sprite;
                chickOffset = art.localPosition;
            }

            if (!course || refillArt == null || refillArt.Length > sizeof(ulong) * 8)
            {
                Debug.LogError("C-2 requires an authored course with at most 64 jump refills.", this);
                enabled = false;
                return;
            }
            layout = ReadLayout();
            playerStart.enabled = false;
            if (background)
            {
                backdropOffset = background.transform.position - Point(840, FirstFloorY - 85) - Vector3.forward * 5;
                Vector3 size = background.bounds.size;
                backdropScale = new Vector2(size.x / (1400 * Units), size.y / (720 * Units));
            }
            if (oldCourse) oldCourse.SetActive(false);
            font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Arial" }, 20);
        }

        private void Start()
        {
            if (character.IsLocalPlaytest) character.StageStateChanged += OnStageChanged;
        }

        public override void OnNetworkSpawn() => character.StageStateChanged += OnStageChanged;
        public override void OnNetworkDespawn()
        {
            AudioManager.SetStageLoop(SoundIds.WolfFootsteps, false);
            character.StageStateChanged -= OnStageChanged;
            pending.Clear();
            run = null;
        }

        private void OnStageChanged()
        {
            if (character.Phase != SharedGamePhase.Playing)
            {
                accumulator = 0;
                pending.Clear();
            }
            if (character.Phase != SharedGamePhase.Loading) return;
            snapCamera = true;
            if (character.IsLocalPlaytest || IsServer) run = null;
            if (character.IsLocalPlaytest) localFrame = default;
            else if (IsServer) state.Value = default;
        }

        private void FixedUpdate()
        {
            if ((!character.IsLocalPlaytest && (!IsSpawned || !IsServer)) || !character.IsStageGameplayRunning) return;
            if (run == null)
            {
                if (permissions.PlayerCount is < 2 or > 4) return;
                run = new C2MazeRun(permissions.PlayerCount, layout);
                run.PersonalRecoveryGranted += () => permissions.PlayApprovedEffect(SoundIds.PersonalRecovery);
            }

            accumulator += Time.fixedDeltaTime + 1e-9;
            while (accumulator >= StepSeconds && run.Result == Outcome.Playing)
            {
                accumulator -= StepSeconds;
                while (pending.Count > 0)
                {
                    int slot = pending.Dequeue();
                    if (run.Jump(slot)) permissions.PlayApprovedActionSound(slot);
                }
                run.Step();
            }
            transform.position = Point(run.Player.X, run.Player.Y - 15);
            permissions.PublishStageBalances(run.Remaining(0), run.Remaining(1), run.Remaining(2), run.Remaining(3));
            Frame frame = Capture();
            Frame previous = Current;
            if (previous.Tick > 0 && frame.Bridges != previous.Bridges)
            {
                int changed = previous.Bridges ^ frame.Bridges;
                for (int i = 0; i < layout.Bridges.Length; i++)
                {
                    if ((changed & (1 << i)) == 0) continue;
                    var bridge = layout.Bridges[i];
                    var center = Point((bridge.Left + bridge.Right) / 2, bridge.Y);
                    permissions.PlayApprovedVisibleEffect(SoundIds.Gate,
                        new Bounds(center, new Vector3((float)(bridge.Right - bridge.Left) * Units, .3f, 0f)));
                }
            }
            if (WolfNearby(frame) && !WolfNearby(previous)) permissions.PlayApprovedEffect(SoundIds.WolfApproach);
            if (character.IsLocalPlaytest) localFrame = frame;
            else state.Value = frame;
            if (run.Result == Outcome.Cleared) character.TryClearStage();
            else if (run.Result != Outcome.Playing)
                character.TryFailStage(run.Result == Outcome.Fall ? SoundIds.Fall : SoundIds.Hit);
        }

        private Frame Capture()
        {
            Runner p = run.Player;
            byte facing = (byte)(p.Direction < 0 ? 1 : 0), visible = 0;
            bool front = false, rear = false;
            for (int i = 0; i < run.Wolves.Length; ++i)
            {
                Runner w = run.Wolves[i];
                if (w.Direction < 0) facing |= (byte)(2 << i);
                if (!w.Out) visible |= (byte)(1 << i);
                if (w.Out || w.Floor != p.Floor || Math.Abs(w.Y-p.Y) >= 90) continue;
                double offset = (w.X-p.X)*p.Direction;
                front |= offset is > 0 and < 525 && w.Direction != p.Direction;
                rear |= offset is < 0 and > -525 && w.Direction == p.Direction;
            }
            return new Frame
            {
                Player = Pixels(p), A = Pixels(run.Wolves[0]), B = Pixels(run.Wolves[1]),
                C = Pixels(run.Wolves[2]), D = Pixels(run.Wolves[3]), Facing = facing, Visible = visible,
                Floor = (byte)p.Floor, Tick = run.Tick, Airborne = p.OnStair ? p.Lift > 0 : !p.Grounded, Refills = run.UsedRefills,
                Bridges = run.Bridges, Pinched = front && rear, Result = run.Result
            };
        }

        private Frame Current => character.IsLocalPlaytest ? localFrame : state.Value;
        private static bool WolfNearby(Frame frame)
        {
            if (frame.Tick == 0 || frame.Result != Outcome.Playing) return false;
            for (int i = 0; i < 4; i++)
            {
                if ((frame.Visible & (1 << i)) == 0) continue;
                Vector2 wolf = i switch { 0 => frame.A, 1 => frame.B, 2 => frame.C, _ => frame.D };
                if (Mathf.Abs(wolf.x - frame.Player.x) < 300f && Mathf.Abs(wolf.y - frame.Player.y) < 50f) return true;
            }
            return false;
        }
        private static Vector2 Pixels(Runner actor) => new((float)actor.X, (float)actor.Y);
        private static Vector3 Point(double x, double y) => new((float)x*Units, OriginY-(float)y*Units, 0);
        private static readonly Color[] WolfColors =
        {
            new(1f,.87f,.72f), Color.white, new(.77f,1f,.94f), new(1f,.76f,.83f)
        };
        private void LateUpdate()
        {
            Frame frame = Current;
            AudioManager.SetStageLoop(SoundIds.WolfFootsteps, (IsSpawned || character.IsLocalPlaytest) &&
                character.IsStageGameplayRunning && WolfNearby(frame));
            bool ready = frame.Tick == 0;
            Vector2 player = ready ? SpawnPixels(0) : frame.Player;
            if (chick)
            {
                chick.flipX = (frame.Facing & 1) != 0;
                chick.transform.position = Point(player.x, player.y - 15) + chickOffset;
                chick.sprite = frame.Airborne && chickJump ? chickJump :
                    !ready && chickRun.Length > 0 ? chickRun[(frame.Tick/12)%chickRun.Length] : chickIdle;
            }
            for (int i = 0; i < wolves.Length; ++i)
            {
                SpriteRenderer art = wolves[i];
                Vector2 pos = i switch { 0 => frame.A, 1 => frame.B, 2 => frame.C, _ => frame.D };
                if (ready) pos = SpawnPixels(i + 1);
                art.enabled = ready || (frame.Visible & (1 << i)) != 0;
                art.transform.position = Point(pos.x, pos.y - 25);
                art.flipX = ready ? i is 1 or 3 : (frame.Facing & (2 << i)) != 0;
                Sprite[] frames = (i%2 == 0 ? wolfA : wolfB)?.runFrames;
                if (frames is { Length: >0 }) art.sprite = frames[(frame.Tick / 12) % frames.Length];
            }

            for (int i = 0; i < bridgeArt.Length; ++i) bridgeArt[i].enabled = (frame.Bridges & (1 << i)) != 0;
            UpdateRefillArt(frame.Refills);
            if (!stageCamera) return;
            // Use the authored walls and landings, including the lower return route.
            float left = floorArt[0].westWall.bounds.min.x;
            float right = floorArt[0].eastWall.bounds.max.x;
            float size = Mathf.Min(7.375f, Mathf.Max(.1f, right - left) / (2f * stageCamera.aspect));
            stageCamera.orthographicSize = size;
            float viewWidth = size * stageCamera.aspect;
            float low = Point(0, layout.Floors[^1].Y).y;
            float high = Point(0, layout.Floors[0].Y).y;
            float x = player.x * Units + ((frame.Facing & 1) == 0 ? 2.25f : -2.25f);
            Vector3 target = new(x, Point(0, player.y - 85).y, stageCamera.transform.position.z);
            Vector3 next = snapCamera ? target : Vector3.Lerp(stageCamera.transform.position, target, 1 - Mathf.Exp(-8 * Time.deltaTime));
            next.x = Mathf.Clamp(next.x, left + viewWidth, Mathf.Max(left + viewWidth, right - viewWidth));
            next.y = Mathf.Clamp(next.y, low - 2.4f + size, high + 6.5f - size);
            if (snapCamera || Point(0, player.y).y >= low - .3f)
                stageCamera.transform.position = next;
            snapCamera = false;
            if (background)
            {
                background.transform.position = stageCamera.transform.position + new Vector3(0,0,15) + backdropOffset;
                Fit(background, (2*viewWidth+3) * backdropScale.x, (2*stageCamera.orthographicSize+3) * backdropScale.y);
            }
        }

        private void UpdateRefillArt(ulong collected)
        {
            int playerCount = permissions.PlayerCount;
            bool updateColors = refillPresentationPlayers != playerCount && playerCount is >= 2 and <= 4;
            for (int i = 0; i < refillArt.Length; ++i)
            {
                RefillArt item = refillArt[i];
                item.sprite.enabled = (collected & (1UL << i)) == 0;
                if (!updateColors) continue;
                int slot = (int)JumpPermissionManager.ResolveRecoveryColor(item.color, playerCount);
                item.sprite.sprite = refillSprites[slot];
            }
            if (updateColors) refillPresentationPlayers = playerCount;
        }

        private Vector2 SpawnPixels(int index)
        {
            var point = layout.Spawns[index];
            return new Vector2((float)point.X, (float)point.Y);
        }

        private static double MapX(float x) => Math.Round(x / Units, 3);
        private static double MapY(float y) => Math.Round((OriginY - y) / Units, 3);
        private static (double X, double Y) MapPoint(Transform item, int footOffset = 0) =>
            (MapX(item.position.x), MapY(item.position.y) + footOffset);

        private static Bounds ArtBounds(Transform group)
        {
            SpriteRenderer[] pieces = group.GetComponentsInChildren<SpriteRenderer>();
            Bounds bounds = pieces[0].bounds;
            for (int i = 1; i < pieces.Length; ++i) bounds.Encapsulate(pieces[i].bounds);
            return bounds;
        }

        private static (double X, double Y)[] StairPoints(Transform stair)
        {
            var points = new (double X, double Y)[4];
            for (int i = 0; i < points.Length; ++i) points[i] = MapPoint(stair.GetChild(i));
            return points;
        }

        private CourseLayout ReadLayout()
        {
            int floorCount = floorArt.Length;
            var map = new CourseLayout
            {
                Floors = new Floor[floorCount],
                Crates = new (double, double, double, double)[floorCount],
                Pits = new (double, double, double, double)[floorCount],
                Plates = new (double, double, double, double)[floorCount - 1],
                Bridges = new (double, double, double)[floorCount - 1],
                MainStairs = new (double, double)[floorCount - 1][],
                BranchStairs = new (double, double)[branchStairs.Length][],
                Refills = new (double, double, int, JumpPlayerColor)[refillArt.Length],
                Spawns = new (double, double)[wolves.Length + 1],
                Exit = MapPoint(exit.transform)
            };
            for (int i = 0; i < floorArt.Length; ++i)
            {
                FloorArt art = floorArt[i];
                Bounds west = ArtBounds(art.west);
                Bounds east = art.east ? ArtBounds(art.east) : west;
                map.Floors[i] = new Floor(MapX(west.min.x), MapX(east.max.x), MapX(west.max.x), MapX(east.min.x),
                    MapY(west.max.y), MapY(east.max.y), MapX(art.westWall.bounds.max.x), MapX(art.eastWall.bounds.min.x), ReturnOnEast(i));
                if (art.crate)
                {
                    Bounds box = art.crate.bounds;
                    map.Crates[i] = (MapX(box.center.x), MapY(box.max.y), MapY(box.min.y), MapX(box.extents.x));
                }
                if (art.pit)
                {
                    Bounds pit = ArtBounds(art.pit);
                    map.Pits[i] = (MapX(pit.min.x) + .5, MapX(pit.max.x) - .5, MapY(pit.max.y), MapY(pit.min.y));
                }
                if (i >= bridgeArt.Length) continue;
                Bounds bridge = bridgeArt[i].bounds;
                map.Plates[i] = (MapX(art.westPlate.bounds.center.x), MapX(art.eastPlate.bounds.center.x),
                    MapY(art.westPlate.bounds.max.y), MapY(art.eastPlate.bounds.max.y));
                map.Bridges[i] = (MapX(bridge.min.x), MapX(bridge.max.x), MapY(bridge.max.y) + 1);
                map.MainStairs[i] = StairPoints(art.returnStair);
            }
            for (int i = 0; i < branchStairs.Length; ++i) map.BranchStairs[i] = StairPoints(branchStairs[i]);
            for (int i = 0; i < refillArt.Length; ++i)
            {
                RefillArt item = refillArt[i];
                var point = MapPoint(item.sprite.transform);
                map.Refills[i] = (point.X, point.Y, item.floor - 1, item.color);
            }
            map.Spawns[0] = MapPoint(playerStart.transform, 15);
            for (int i = 0; i < wolves.Length; ++i) map.Spawns[i + 1] = MapPoint(wolves[i].transform, 25);
            return map;
        }

        private static void Fit(SpriteRenderer renderer,float w,float h)
        {
            Vector3 size = renderer.sprite.bounds.size;
            renderer.transform.localScale = new Vector3(w/size.x,h/size.y,1);
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            Frame view = Current;
            cueStyle ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, font = font, fontSize = 18,
                normal = { textColor = new Color(1f,.9f,.76f) } };
            string cue = view.Result switch
            {
                Outcome.Cleared => "유적 탈출!",
                Outcome.Wolf => "늑대에게 잡혔어요.",
                Outcome.Spikes => "구덩이 아래 가시에 닿았어요.",
                Outcome.Fall => "유적 아래로 떨어졌어요.",
                _ when view.Tick < 240 => "앞뒤 늑대가 가까워질 때 한 번 뛰세요.",
                _ when view.Pinched => "앞뒤 늑대 접근",
                _ when view.Floor == 6 => "다리가 닫혀 있으면 공중 회복권을 지나 한 번 더 뛰세요.",
                _ when view.Floor == 10 => "구덩이와 돌턱 사이가 좁아요.",
                _ when view.Floor == layout.Floors.Length - 1 => "출구 협곡 · 절벽 끝에서 뛰고, 공중 회복권을 지나 다시 뛰세요.",
                _ => (view.Floor+1)+"층 · 푸른 돌계단은 아래 회랑, 윗길은 벽에서 반전"
            };
            Rect panel = new((Screen.width-Mathf.Min(550,Screen.width-28))*.5f,Screen.height-66,Mathf.Min(550,Screen.width-28),42);
            GUI.Box(panel,GUIContent.none);
            GUI.Label(panel,cue,cueStyle);
        }

        public override void OnDestroy()
        {
            AudioManager.SetStageLoop(SoundIds.WolfFootsteps, false);
            if (character) character.StageStateChanged -= OnStageChanged;
            if (font) Destroy(font);
            base.OnDestroy();
        }
    }
}
