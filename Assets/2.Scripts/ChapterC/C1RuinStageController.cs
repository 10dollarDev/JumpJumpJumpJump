using System;
using JumpJumpJumpJump.Networking;
using Unity.Netcode;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterC
{
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(SharedCharacterNetworkController), typeof(JumpPermissionManager))]
    public sealed class C1RuinStageController : NetworkBehaviour, IStageJumpInput
    {
        [SerializeField] private DungeonNpcGuide guide;
        [SerializeField] private Camera stageCamera;
        [SerializeField] private SpriteRenderer vista;
        [SerializeField] private Transform goblin, slab, gear;
        [SerializeField] private Transform[] pitTiles, bendTiles, rocks, arrows;
        [SerializeField] private GameObject[] rockDust;
        [SerializeField] private SpriteRenderer[] arrowLights, refills;

        private struct ViewState : INetworkSerializable, IEquatable<ViewState>
        {
            public int Tick, Direction, Dialogue, Pickups;
            public Vector2 Goblin;
            public float Pit, Bend, Tilt, Archery, FirstRock, SecondRock;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Tick);
                serializer.SerializeValue(ref Direction);
                serializer.SerializeValue(ref Dialogue);
                serializer.SerializeValue(ref Pickups);
                serializer.SerializeValue(ref Goblin);
                serializer.SerializeValue(ref Pit);
                serializer.SerializeValue(ref Bend);
                serializer.SerializeValue(ref Tilt);
                serializer.SerializeValue(ref Archery);
                serializer.SerializeValue(ref FirstRock);
                serializer.SerializeValue(ref SecondRock);
            }

            public bool Equals(ViewState other) => Tick == other.Tick && Direction == other.Direction
                && Dialogue == other.Dialogue && Pickups == other.Pickups && Goblin.Equals(other.Goblin)
                && Pit == other.Pit && Bend == other.Bend && Tilt == other.Tilt && Archery == other.Archery
                && FirstRock == other.FirstRock && SecondRock == other.SecondRock;
        }

        private readonly NetworkVariable<ViewState> state = new();
        private SharedCharacterNetworkController character;
        private JumpPermissionManager permissions;
        private SpriteRenderer chick;
        private C1CliffRun run;
        private Vector3[] pitOrigins, bendOrigins;
        private double accumulator;
        private int pendingSlot = -1, renderedDialogue = -2, renderedTick;
        private float renderTime;
        private bool cameraNeedsSnap = true;

        bool IStageJumpInput.CanAcceptJump => run?.CanJump == true;

        private void Awake()
        {
            character = GetComponent<SharedCharacterNetworkController>();
            permissions = GetComponent<JumpPermissionManager>();
            if (transform.Find("Chick Art") is Transform art) chick = art.GetComponent<SpriteRenderer>();
            if (guide) guide.UseExternalPresentation(character);
            pitOrigins = ReadOrigins(pitTiles);
            bendOrigins = ReadOrigins(bendTiles);
        }

        public override void OnNetworkSpawn() => character.StageStateChanged += OnStageStateChanged;

        public override void OnNetworkDespawn()
        {
            character.StageStateChanged -= OnStageStateChanged;
            run = null;
        }

        void IStageJumpInput.QueueJumpInput(int slot, bool pressed)
        {
            if (pressed && pendingSlot < 0) pendingSlot = slot;
        }

        private void OnStageStateChanged()
        {
            if (character.Phase != SharedGamePhase.Playing)
            {
                pendingSlot = -1;
                accumulator = 0;
            }
            if (character.Phase == SharedGamePhase.Loading)
            {
                cameraNeedsSnap = true;
                if (IsServer)
                {
                    run = null;
                    state.Value = default;
                }
            }
        }

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || !character.IsStageGameplayRunning) return;
            if (run == null)
            {
                if (permissions.PlayerCount is < 2 or > 4) return;
                run = new C1CliffRun(permissions.PlayerCount);
            }
            accumulator += Time.fixedDeltaTime;
            while (accumulator >= C1CliffRun.TickSeconds && !run.Failed && !run.Cleared)
            {
                accumulator -= C1CliffRun.TickSeconds;
                if (pendingSlot >= 0)
                {
                    run.PressJump(pendingSlot);
                    pendingSlot = -1;
                }
                run.Step();
            }

            transform.position = C1CliffRun.AvatarPosition(run.Player.X, run.Player.Y);
            permissions.PublishStageBalances(run.GetRights(0), run.GetRights(1), run.GetRights(2), run.GetRights(3));
            state.Value = new ViewState
            {
                Tick = run.Tick, Direction = run.Player.Direction,
                Dialogue = run.DialogueId, Pickups = run.Collected,
                Goblin = new Vector2(run.Goblin.X, run.Goblin.Y),
                Pit = run.PitAt, Bend = run.BendAt, Tilt = run.TiltAt, Archery = run.ArrowAt,
                FirstRock = run.GetRockStart(0), SecondRock = run.GetRockStart(1)
            };
            if (run.Failed) character.TryFailStage();
            else if (run.Cleared) character.TryClearStage();
        }

        private void LateUpdate()
        {
            ViewState snapshot = state.Value;
            bool ready = snapshot.Tick > 0;
            if (renderedTick != snapshot.Tick)
            {
                renderedTick = snapshot.Tick;
                renderTime = snapshot.Tick * C1CliffRun.TickSeconds;
            }
            else if (ready && character.Phase == SharedGamePhase.Playing)
                renderTime = Mathf.Min(renderTime + Time.deltaTime, snapshot.Tick * C1CliffRun.TickSeconds + .043f);

            float elapsed = ready ? renderTime : 0;
            int direction = ready ? snapshot.Direction : -1;
            if (chick) chick.flipX = direction < 0;
            if (goblin)
            {
                Vector3 target = ready
                    ? C1CliffRun.World(snapshot.Goblin.x, snapshot.Goblin.y)
                    : C1CliffRun.World(C1CliffRun.MeetX - 59, C1CliffRun.YardY);
                target.y -= .04f;
                goblin.position = !ready || Vector3.Distance(goblin.position, target) > 3f
                    ? target : Vector3.Lerp(goblin.position, target, 1f - Mathf.Exp(-26f * Time.deltaTime));
            }

            int dialogue = ready ? snapshot.Dialogue : -1;
            if (guide && renderedDialogue != dialogue)
            {
                renderedDialogue = dialogue;
                guide.SetExternalLine("고블린", C1CliffRun.GetLine(dialogue));
            }
            UpdateCourseVisuals(snapshot, elapsed, ready);
            UpdateCamera(direction);
        }

        private void UpdateCourseVisuals(ViewState view, float elapsed, bool ready)
        {
            AnimateTiles(pitTiles, pitOrigins, elapsed, ready ? view.Pit : -1);
            AnimateTiles(bendTiles, bendOrigins, elapsed, ready ? view.Bend : -1);
            if (slab) slab.localRotation = Quaternion.Euler(0, 0, -C1CliffRun.SlabAngle(elapsed, ready ? view.Tilt : -1) * Mathf.Rad2Deg);
            if (gear)
            {
                gear.position = C1CliffRun.World(C1CliffRun.GetGearX(elapsed), C1CliffRun.GearY);
                gear.rotation = Quaternion.Euler(0, 0, -160f * elapsed);
            }
            for (int i = 0; i < C1CliffRun.Rocks.Length; i++)
            {
                float began = !ready ? -1 : i == 0 ? view.FirstRock : view.SecondRock;
                C1CliffRun.RockPose pose = C1CliffRun.GetRockPose(i, elapsed, began);
                bool warning = pose.Phase == C1CliffRun.RockPhase.Warning;
                float shake = warning ? Mathf.Sin(elapsed * 61f) * 3f : 0;
                rocks[i].gameObject.SetActive(pose.Center.y < C1CliffRun.Rocks[i].Y + 270);
                rocks[i].SetPositionAndRotation(C1CliffRun.World(pose.Center.x + shake, pose.Center.y),
                    Quaternion.Euler(0, 0, -pose.Angle * Mathf.Rad2Deg));
                rockDust[i].SetActive(warning);
            }
            for (int i = 0; i < arrows.Length; i++)
            {
                float armed = ready ? view.Archery : -1;
                bool flying = C1CliffRun.TryGetArrow(i, elapsed, armed, out Vector2 point);
                arrows[i].gameObject.SetActive(flying);
                if (flying) arrows[i].position = C1CliffRun.World(point.x, point.y);
                float remaining = armed + C1CliffRun.ArrowDelay(i) - elapsed;
                arrowLights[i].enabled = armed >= 0 && remaining is > -.12f and < .44f;
                if (arrowLights[i].enabled)
                    arrowLights[i].color = Color.Lerp(new Color(1f, .66f, .33f, .3f), Color.white, 1f - Mathf.Clamp01(remaining / .44f));
            }
            for (int i = 0; i < refills.Length; i++)
            {
                refills[i].enabled = (view.Pickups & (1 << i)) == 0;
                C1CliffRun.Refill refill = C1CliffRun.Refills[i];
                int count = permissions.PlayerCount;
                JumpPlayerColor color = count >= 2 ? JumpPermissionManager.ResolveRecoveryColor(refill.Color, count) : refill.Color;
                refills[i].color = JumpPermissionManager.GetPlayerColor(color);
                refills[i].transform.position = C1CliffRun.World(refill.X, refill.Y - 35 + Mathf.Sin(elapsed * 4 + i) * 4);
            }
        }

        private static Vector3[] ReadOrigins(Transform[] tiles)
        {
            if (tiles == null) return Array.Empty<Vector3>();
            var origins = new Vector3[tiles.Length];
            for (int i = 0; i < tiles.Length; i++) origins[i] = tiles[i].position;
            return origins;
        }

        private static void AnimateTiles(Transform[] tiles, Vector3[] origins, float time, float started)
        {
            for (int i = 0; i < origins.Length; i++)
            {
                float age = started < 0 ? 0 : Mathf.Max(0, time - started - i * .045f);
                bool visible = age < 1.06f;
                tiles[i].gameObject.SetActive(visible);
                if (!visible) continue;
                tiles[i].SetPositionAndRotation(origins[i] + Vector3.down * (age * age * (6.2f + i)),
                    Quaternion.Euler(0, 0, age * (i - 1.35f) * 42f));
            }
        }

        private void UpdateCamera(int direction)
        {
            if (!stageCamera) return;
            Transform cameraTransform = stageCamera.transform;
            Vector3 target = new(transform.position.x + direction * 5.3f, transform.position.y + 1.8f, cameraTransform.position.z);
            cameraTransform.position = cameraNeedsSnap || Vector3.Distance(cameraTransform.position, target) > 18f
                ? target : Vector3.Lerp(cameraTransform.position, target, 1f - Mathf.Exp(-8f * Time.deltaTime));
            cameraNeedsSnap = false;
            if (!vista || !vista.sprite) return;
            float height = stageCamera.orthographicSize * 2;
            float width = height * stageCamera.aspect;
            Vector3 cameraPosition = cameraTransform.position;
            float parallax = Mathf.InverseLerp(0, C1CliffRun.World(C1CliffRun.StartX, C1CliffRun.YardY).x, cameraPosition.x);
            vista.transform.position = new Vector3(cameraPosition.x + Mathf.Lerp(2.4f, -2.4f, parallax), cameraPosition.y + .7f, 5);
            Vector2 size = vista.sprite.bounds.size;
            vista.transform.localScale = new Vector3(width * 1.65f / size.x, (height + 2.5f) / size.y, 1);
        }
    }
}
