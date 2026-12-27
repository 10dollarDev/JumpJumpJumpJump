using System;
using System.Collections.Generic;
using JumpJumpJumpJump.Audio;
using JumpJumpJumpJump.Networking;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
namespace JumpJumpJumpJump.ChapterC
{
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(SharedCharacterNetworkController), typeof(JumpPermissionManager))]
    public sealed class C2RedesignedStageController : NetworkBehaviour
    {
        [Serializable]
        private struct SpriteExtent
        {
            public Sprite sprite;
            public float bottom, height;
        }

        private struct Frame : INetworkSerializable, IEquatable<Frame>
        {
            public Vector2 Player;
            public FixedList512Bytes<Vector2> Wolves;
            public int Tick;
            public ushort Facing, Bridges, Armed, Broken;
            public ulong Refills;
            public bool Left, Airborne;
            public C2RedesignedRun.Outcome Result;
            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Player);
                serializer.SerializeValue(ref Tick);
                serializer.SerializeValue(ref Facing);
                serializer.SerializeValue(ref Bridges);
                serializer.SerializeValue(ref Armed);
                serializer.SerializeValue(ref Broken);
                serializer.SerializeValue(ref Refills);
                serializer.SerializeValue(ref Left);
                serializer.SerializeValue(ref Airborne);
                serializer.SerializeValue(ref Result);
                byte count = (byte)Wolves.Length;
                serializer.SerializeValue(ref count);
                if (serializer.IsReader) Wolves.Clear();
                for (int i = 0; i < count; i++)
                {
                    Vector2 position = serializer.IsReader ? default : Wolves[i];
                    serializer.SerializeValue(ref position);
                    if (serializer.IsReader) Wolves.Add(position);
                }
            }
            public bool Equals(Frame other) => Tick == other.Tick && Result == other.Result;
        }
        [SerializeField] private C2RedesignedLayout layout;
        [SerializeField] private Camera stageCamera;
        [SerializeField] private Sprite[] chickRun = Array.Empty<Sprite>();
        [SerializeField] private Sprite chickJump;
        [SerializeField] private Sprite[] redWolf = Array.Empty<Sprite>(), blueWolf = Array.Empty<Sprite>();
        [SerializeField] private Sprite[] recoverySprites = Array.Empty<Sprite>();
        [SerializeField] private SpriteExtent[] spriteExtents = Array.Empty<SpriteExtent>();
        private readonly NetworkVariable<Frame> state = new();
        private readonly Dictionary<Sprite, SpriteExtent> visibleExtents = new();
        private SharedCharacterNetworkController character;
        private JumpPermissionManager permissions;
        private C2RedesignedRun.Course course;
        private C2RedesignedRun run;
        private SpriteRenderer chick;
        private Sprite chickIdle;
        private Vector3 chickOffset;
        private Vector3[] wolfScales;
        private float[] wolfHeights;
        private Color[] collapseColors;
        private double speed;
        private StageCameraFollow.Tracking cameraTracking;
        private bool wolfNearby;
        private int presentedPlayers = -1;
        public void Configure(C2RedesignedLayout maze, Camera camera, Sprite[] running, Sprite jumping,
            Sprite[] red, Sprite[] blue, Sprite[] recoveries)
        {
            layout = maze; stageCamera = camera;
            chickRun = running; chickJump = jumping; redWolf = red; blueWolf = blue; recoverySprites = recoveries;
        }

        private CoursePhysics actor;
        private bool CanPlayJump() => run?.CanJump == true;
        private void Awake()
        {
            actor = new CoursePhysics(this);
            character = GetComponent<SharedCharacterNetworkController>();
            permissions = GetComponent<JumpPermissionManager>();
            if (!layout || !stageCamera || !TryGetComponent(out PlayerMove movement))
            {
                Debug.LogError("C2 is missing the authored maze, stage camera or shared movement.", this);
                enabled = false;
                return;
            }
            course = layout.ReadCourse();
            foreach (SpriteExtent extent in spriteExtents)
                if (extent.sprite && extent.height > 0) visibleExtents[extent.sprite] = extent;
            speed = Math.Round(movement.MoveSpeed / layout.HorizontalUnit, 3);
            Transform art = transform.Find("Chick Art");
            if (art && art.TryGetComponent(out chick))
            {
                chickIdle = chick.sprite;
                chickOffset = art.position - layout.PlayerSpawn.position;
                chickOffset.y = 0;
            }
            wolfScales = Array.ConvertAll(layout.Wolves, wolf => wolf.art.transform.localScale);
            wolfHeights = Array.ConvertAll(layout.Wolves, wolf => ExtentOf(wolf.art.sprite).height);
            collapseColors = Array.ConvertAll(layout.Floors, floor => floor.collapseArt ? floor.collapseArt.color : Color.white);
            Present(default);
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer) actor.Bind(CanPlayJump);
            if (course == null) return;
            character.StageStateChanged += OnStageChanged;
            OnStageChanged();
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer) actor?.Unbind();
            character.StageStateChanged -= OnStageChanged;
            AudioManager.SetStageLoop(SoundIds.WolfFootsteps, false);
            run = null;
        }

        private void OnStageChanged()
        {
            if (!actor.ResetForLoading(character, state, ref run)) return;
            cameraTracking.Reset();
            wolfNearby = false;
        }

        private C2RedesignedRun CreateRun() => new(course, speed);
        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || !character.IsStageGameplayRunning) return;
            if (run == null)
            {
                if (permissions.PlayerCount is < 2 or > 4) return;
                run = CreateRun();
                run.Actor = actor;
                run.Layout = layout;
                run.StartCourse();
            }
            run.Step();
            Frame frame = Capture(run);
            if (state.Value.Tick > 0 && state.Value.Bridges != frame.Bridges) permissions.PlayApprovedEffect(SoundIds.Gate);
            if (state.Value.Broken != frame.Broken) permissions.PlayApprovedEffect(SoundIds.Collision);
            bool nearby = Nearby(frame);
            if (nearby && !wolfNearby) permissions.PlayApprovedEffect(SoundIds.WolfApproach);
            wolfNearby = nearby;
            state.Value = frame;
            character.ReportStageResult(run.Result == C2RedesignedRun.Outcome.Cleared, run.Result switch
            {
                C2RedesignedRun.Outcome.Fall => SoundIds.Fall,
                C2RedesignedRun.Outcome.Wolf or C2RedesignedRun.Outcome.Spikes => SoundIds.Hit,
                _ => null
            });
        }

        private static Frame Capture(C2RedesignedRun run)
        {
            var frame = new Frame
            {
                Tick = run.Tick, Player = Pixels(run.Player), Left = run.Player.Direction < 0,
                Airborne = !run.Player.Grounded, Bridges = run.Bridges, Armed = run.Armed, Broken = run.Broken,
                Refills = run.UsedRefills, Result = run.Result
            };
            for (int i = 0; i < run.Wolves.Length; i++)
            {
                frame.Wolves.Add(Pixels(run.Wolves[i]));
                if (run.Wolves[i].Direction < 0) frame.Facing |= (ushort)(1 << i);
            }
            return frame;
        }

        private static Vector2 Pixels(C2RedesignedRun.Runner actor) => new((float)actor.X, (float)actor.Y);
        private static bool Nearby(Frame frame)
        {
            for (int i = 0; i < frame.Wolves.Length; i++)
            {
                Vector2 delta = frame.Wolves[i] - frame.Player;
                if (Mathf.Abs(delta.x) < 360 && Mathf.Abs(delta.y) < 90) return true;
            }
            return false;
        }

        private void LateUpdate()
        {
            if (course == null || !IsSpawned) return;
            Frame frame = state.Value;
            AudioManager.SetStageLoop(SoundIds.WolfFootsteps, character.IsStageGameplayRunning && Nearby(frame));
            Present(frame);
        }

        private void Present(Frame frame)
        {
            bool ready = frame.Tick == 0;
            Vector2 player = ready ? course.Start : frame.Player;
            if (chick)
            {
                chick.flipX = frame.Left;
                ChickAnimation.ShowSynced(chick, !ready, frame.Airborne, frame.Tick, chickIdle, chickRun, chickJump);
                PlaceAtFeet(chick, layout.World(player.x, player.y) + chickOffset);
            }
            for (int i = 0; i < layout.Wolves.Length; i++)
            {
                var link = layout.Wolves[i];
                Vector2 pos = ready ? course.Wolves[i].Position : frame.Wolves[i];
                link.spawn.position = layout.World(pos.x, pos.y);
                link.art.flipX = ready ? link.direction < 0 : (frame.Facing & (1 << i)) != 0;
                Sprite[] frames = link.kind == C2RedesignedLayout.WolfKind.Red ? redWolf : blueWolf;
                if (frames.Length > 0)
                {
                    Sprite sprite = frames[ready ? 0 : (frame.Tick / 7) % frames.Length];
                    if (sprite && link.art.sprite != sprite)
                    {
                        link.art.sprite = sprite;
                        float scale = wolfHeights[i] / ExtentOf(sprite).height;
                        Vector3 size = wolfScales[i];
                        link.art.transform.localScale = new Vector3(size.x * scale, size.y * scale, size.z);
                    }
                }
                Vector3 feet = link.art.transform.position;
                feet.y = link.spawn.position.y;
                PlaceAtFeet(link.art, feet);
            }
            for (int i = 0; i < layout.Floors.Length; i++)
            {
                var f = layout.Floors[i];
                int bit = 1 << i;
                if (f.bridge)
                {
                    bool raised = (frame.Bridges & bit) != 0;
                    f.bridge.enabled = raised;
                    if (f.bridgeArt) f.bridgeArt.enabled = raised;
                    if (f.bridgeSpikes) f.bridgeSpikes.SetActive(!raised);
                }
                if (f.collapse)
                {
                    f.collapse.gameObject.SetActive((frame.Broken & bit) == 0);
                    if (f.collapseArt)
                        f.collapseArt.color = (frame.Armed & bit) != 0 ? collapseColors[i] * new Color(.85f, .78f, .68f, 1f) : collapseColors[i];
                }
            }
            int playerCount = permissions.PlayerCount;
            for (int i = 0; i < layout.Refills.Length; i++)
            {
                var item = layout.Refills[i];
                item.trigger.gameObject.SetActive((frame.Refills & (1UL << i)) == 0);
                if (playerCount != presentedPlayers && playerCount >= 2)
                {
                    int slot = (int)JumpPermissionManager.ResolveRecoveryColor(item.color, playerCount);
                    if (slot < recoverySprites.Length && recoverySprites[slot] != item.art.sprite)
                    {
                        Vector3 feet = item.art.transform.position;
                        if (item.art.sprite) feet.y = item.art.transform.TransformPoint(Vector3.up * item.art.sprite.bounds.min.y).y;
                        item.art.sprite = recoverySprites[slot];
                        PlaceAtFeet(item.art, feet);
                    }
                }
            }
            presentedPlayers = playerCount;
            Vector3 focus = cameraTracking.Focus(layout.World(player.x, player.y), frame.Left);
            cameraTracking.Follow(stageCamera, focus);
        }

        private SpriteExtent ExtentOf(Sprite sprite)
        {
            if (!sprite) return new SpriteExtent { height = 1f };
            return visibleExtents.TryGetValue(sprite, out SpriteExtent extent) ? extent :
                new SpriteExtent { bottom = sprite.bounds.min.y, height = sprite.bounds.size.y };
        }

        private void PlaceAtFeet(SpriteRenderer art, Vector3 feet)
        {
            if (art.sprite) feet.y -= art.transform.TransformVector(Vector3.up * ExtentOf(art.sprite).bottom).y;
            art.transform.position = feet;
        }

        public override void OnDestroy()
        {
            AudioManager.SetStageLoop(SoundIds.WolfFootsteps, false);
            base.OnDestroy();
        }
    }
}