using System;
using System.Collections.Generic;
using JJJJ.ChapterA.StageA04;
using JumpJumpJumpJump.Networking;
using JumpJumpJumpJump.Audio;
using TMPro;
using Unity.Netcode;
using UnityEngine;

namespace JumpJumpJumpJump.Conveyor
{
    [RequireComponent(typeof(SharedCharacterNetworkController), typeof(JumpPermissionManager))]
    public sealed class ConveyorCourse : NetworkBehaviour, IStageJumpInput
    {
        private struct ViewState : INetworkSerializable, IEquatable<ViewState>
        {
            public int Wave, Frame, Score, Faults, RemainingTicks, ElapsedTicks;
            public ulong Pending, Stomped, FirstColors, LaterColors;
            public bool Ready, Badge, PerfectClear;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Wave);
                serializer.SerializeValue(ref Frame);
                serializer.SerializeValue(ref ElapsedTicks);
                serializer.SerializeValue(ref Score);
                serializer.SerializeValue(ref Faults);
                serializer.SerializeValue(ref RemainingTicks);
                serializer.SerializeValue(ref Pending);
                serializer.SerializeValue(ref Stomped);
                serializer.SerializeValue(ref FirstColors);
                serializer.SerializeValue(ref LaterColors);
                serializer.SerializeValue(ref Ready);
                serializer.SerializeValue(ref Badge);
                serializer.SerializeValue(ref PerfectClear);
            }

            public bool Equals(ViewState other) => Ready == other.Ready && Wave == other.Wave
                && PerfectClear == other.PerfectClear
                && Frame == other.Frame && ElapsedTicks == other.ElapsedTicks && Score == other.Score && Faults == other.Faults
                && RemainingTicks == other.RemainingTicks && Pending == other.Pending && Stomped == other.Stomped
                && FirstColors == other.FirstColors && LaterColors == other.LaterColors && Badge == other.Badge;

            // Each packed word holds 21 three-bit assignments: no mark, or one of four players.
            private const int ColorsPerWord = 21;

            public void SetColor(int index, int slot)
            {
                ulong color = (ulong)(slot + 1) << ((index % ColorsPerWord) * 3);
                if (index < ColorsPerWord) FirstColors |= color;
                else LaterColors |= color;
            }

            public int GetColor(int index)
            {
                ulong word = index < ColorsPerWord ? FirstColors : LaterColors;
                return (int)((word >> ((index % ColorsPerWord) * 3)) & 7UL) - 1;
            }
        }

        private const float UnitsPerPixel = .01f;

        [SerializeField] private Transform parcelLayer;
        [SerializeField] private Sprite[] parcelSprites, recoverySprites, effects;
        [SerializeField] private SpriteRenderer overalls;
        [SerializeField] private Sprite idleOveralls, jumpOveralls;
        [SerializeField] private Transform upperSurface, lowerSurface;
        [SerializeField] private float surfaceTileWidth;
        [SerializeField] private Material spriteMaterial;
        [SerializeField] private SpriteRenderer teamBadge;
        [SerializeField] private SpriteRenderer chick;
        [SerializeField] private Sprite jumper, standing;
        [SerializeField] private TMP_Text scoreLabel, waveLabel, hintLabel;

        private readonly NetworkVariable<ViewState> state = new();
        public int SortableParcelCount => ConveyorStage.SortableParcelCount;
        public int SortedParcelCount => state.Value.Score;
        public bool PerfectClear => state.Value.PerfectClear;
        private readonly Queue<(int slot, bool pressed)> commands = new();
        private SharedCharacterNetworkController character;
        private JumpPermissionManager permissions;
        private PlayerJump jump;
        private ConveyorStage run;
        private SpriteRenderer[] boxes, colors;
        private double accumulator;
        private float visualFrame;
        private const float DropSeconds = .38f;
        private const float BeltSpeed = 1.57f;
        private const float OriginX = 640f;
        private ulong previousPending;
        private readonly List<(SpriteRenderer art, Vector3 start, float time, bool sorted)> drops = new();
        private int visualWave = -1;
        private int lastTick;
        private int shownScore = -1;
        private int shownFaults;
        private float faultNoticeUntil;

        bool IStageJumpInput.CanAcceptJump => run?.CanJump == true;

        private void Awake()
        {
            character = GetComponent<SharedCharacterNetworkController>();
            permissions = GetComponent<JumpPermissionManager>();
            jump = GetComponent<PlayerJump>();
            int capacity = 0;
            foreach (var wave in ConveyorLayout.Waves) capacity = Mathf.Max(capacity, wave.Boxes.Length);
            boxes = new SpriteRenderer[capacity];
            colors = new SpriteRenderer[capacity];

            for (int i = 0; i < capacity; i++)
            {
                boxes[i] = NewSprite(parcelLayer, $"Parcel {i + 1}", parcelSprites[0], 4);
                colors[i] = NewSprite(parcelLayer, $"Recovery mark {i + 1}", recoverySprites[0], 5);

            }
        }

        public override void OnNetworkSpawn()
        {
            character.StageStateChanged += OnStageStateChanged;
        }

        public override void OnNetworkDespawn()
        {
            character.StageStateChanged -= OnStageStateChanged;
        }

        private void OnStageStateChanged()
        {
            if (!IsServer || character.Phase == SharedGamePhase.Playing) return;
            commands.Clear();
            run?.CancelJumpHold();
            accumulator = 0;
            if (character.Phase == SharedGamePhase.Loading)
            {
                SetRun(null);
                state.Value = default;
            }
        }

        void IStageJumpInput.QueueJumpInput(int slot, bool pressed)
        {
            if (commands.Count < 32) commands.Enqueue((slot, pressed));
        }

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || !character.IsStageGameplayRunning) return;
            if (run == null)
            {
                if (permissions.PlayerCount < 2 || permissions.PlayerCount > 4) return;
                var camera = Camera.main;
                float right = camera ? camera.transform.position.x + camera.orthographicSize * camera.aspect : 2.35f * 16f / 9f;
                double edge = OriginX + (right + .1f) / UnitsPerPixel;
                SetRun(new ConveyorStage(permissions.PlayerCount, jump, Physics2D.gravity.y, edge));
            }

            accumulator += Time.fixedDeltaTime;
            while (accumulator >= ConveyorStage.TickSeconds && !run.Failed && !run.Cleared)
            {
                accumulator -= ConveyorStage.TickSeconds;
                Step();
            }

            Publish();
            if (run.Failed) character.TryFailStage();
            else if (run.Cleared) character.TryClearStage();
        }

        private void SetRun(ConveyorStage next)
        {
            if (run != null)
            {
                run.ParcelStomped -= OnStomp;
                run.ParcelRejected -= OnRejected;
                run.TeamRefilled -= OnTeamRefilled;
                run.TeamRecoveryGranted -= OnTeamRecoveryGranted;
            }
            run = next;
            if (run == null) return;
            run.ParcelStomped += OnStomp;
            run.ParcelRejected += OnRejected;
            run.TeamRefilled += OnTeamRefilled;
            run.TeamRecoveryGranted += OnTeamRecoveryGranted;
        }

        private void OnStomp(Stomp hit)
        {
            permissions.PlayApprovedEffect(SoundIds.Stomp);
            PlayEffectRpc(0, WorldPoint(hit.X, run.GetParcel(hit.Index).Top));
            if (hit.Refilled)
            {
                PlayEffectRpc(2, WorldPoint(hit.X, run.GetParcel(hit.Index).Top + 18));
                permissions.PlayApprovedEffect(SoundIds.PersonalRecovery);
            }
        }

        private void OnRejected(Stomp hit)
        {
            permissions.PlayApprovedEffect(SoundIds.Incorrect);
            PlayEffectRpc(1, WorldPoint(hit.X, run.GetParcel(hit.Index).Top));
        }

        private void OnTeamRefilled(int wave) =>
            PlayEffectRpc(2, WorldPoint(run.BadgeX, 24));

        private void OnTeamRecoveryGranted() => permissions.PlayApprovedEffect(SoundIds.TeamRecovery);

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void PlayEffectRpc(int effect, Vector3 position)
        {
            var renderer = NewSprite(parcelLayer, "Conveyor effect", effects[effect], 20);
            renderer.transform.position = position;
            float scale = .8f / renderer.sprite.bounds.size.x;
            renderer.transform.localScale = new Vector3(scale, scale, 1f);
            renderer.enabled = true;
            Destroy(renderer.gameObject, .32f);
        }

        private void Step()
        {
            int next = -1;
            while (commands.Count > 0)
            {
                var (slot, pressed) = commands.Dequeue();
                if (pressed)
                {
                    next = slot;
                    break;
                }
                run.ReleaseJumpHold(slot);
            }

            int wave = run.Wave;
            if (run.Advance(next))
            {
                permissions.PlayApprovedActionSound(next);
            }
            if (run.Wave != wave) permissions.PlayApprovedEffect(SoundIds.Success);
        }

        private void Publish()
        {
            transform.position = WorldPoint(run.X, run.Y);
            var view = new ViewState
            {
                Ready = true, Wave = run.Wave, Frame = run.Frame, ElapsedTicks = run.ElapsedTicks, Score = run.Score, Faults = run.Faults,
                RemainingTicks = run.RemainingTicks, Badge = run.BadgeVisible, PerfectClear = run.PerfectClear
            };
            for (int i = 0; i < run.ParcelCount; i++)
            {
                view.SetColor(i, run.GetColor(i));
                var result = run.GetResult(i);
                if (result == ParcelResult.Pending) view.Pending |= 1UL << i;
                else if (result == ParcelResult.Stomped) view.Stomped |= 1UL << i;
            }
            state.Value = view;
            permissions.PublishStageBalances(run.Balances);
        }

        internal static Vector3 WorldPoint(double x, double y) =>
            new((float)(x - OriginX) * UnitsPerPixel, (float)y * UnitsPerPixel, 0);

        private void LateUpdate()
        {
            ViewState view = state.Value;
            if (!view.Ready || view.ElapsedTicks < lastTick)
            {
                foreach (var drop in drops) Destroy(drop.art.gameObject);
                drops.Clear();
                visualWave = -1;
            }
            lastTick = view.ElapsedTicks;
            float elapsed = view.ElapsedTicks * (float)ConveyorStage.TickSeconds;
            if (view.Ready && (visualWave != view.Wave || view.Frame < visualFrame - 8))
            {
                previousPending = 0;
                visualWave = view.Wave;
                visualFrame = view.Frame;
            }
            else if (view.Ready) visualFrame = Mathf.MoveTowards(visualFrame, view.Frame, Time.deltaTime * 180f);

            ConveyorWave wave = view.Ready ? ConveyorLayout.Waves[view.Wave] : null;
            for (int i = 0; i < boxes.Length; i++)
            {
                bool exists = wave != null && i < wave.Boxes.Length;
                bool visible = exists && (view.Pending & (1UL << i)) != 0;
                ulong bit = 1UL << i;
                if (exists && !visible && (previousPending & bit) != 0)
                {
                    var box = wave.Boxes[i];
                    double xAtContact = ConveyorStage.Center + wave.Speed *
                        (box.Arrival - view.Frame * ConveyorStage.TickSeconds);
                    var art = Instantiate(boxes[i], parcelLayer);
                    art.enabled = true;
                    bool sorted = (view.Stomped & bit) != 0;
                    art.sortingOrder = sorted ? 4 : 8;
                    drops.Add((art, WorldPoint(xAtContact, box.Base), elapsed, sorted));
                }
                boxes[i].enabled = visible;
                colors[i].enabled = false;
                if (!visible) continue;

                var parcel = wave.Boxes[i];
                double x = ConveyorStage.Center + wave.Speed * (parcel.Arrival - visualFrame * ConveyorStage.TickSeconds);
                var sprite = parcelSprites[(int)parcel.Kind];
                float width = (float)parcel.Width * UnitsPerPixel;
                float height = (float)(parcel.Top - parcel.Base) * UnitsPerPixel;
                boxes[i].sprite = sprite;
                boxes[i].transform.position = WorldPoint(x, parcel.Base);
                boxes[i].transform.localScale = new Vector3(width / sprite.rect.width * sprite.pixelsPerUnit,
                    height / sprite.rect.height * sprite.pixelsPerUnit, 1f);
                int slot = view.GetColor(i);
                if (slot < 0) continue;
                var label = recoverySprites[slot];
                float scale = Mathf.Min(width * .72f / label.bounds.size.x, height * .72f / label.bounds.size.y);
                colors[i].enabled = true;
                colors[i].sprite = label;
                colors[i].transform.localScale = new Vector3(scale, scale, 1f);
                colors[i].transform.position = WorldPoint(x, (parcel.Base + parcel.Top) * .5) -
                    (Vector3)(Vector2)label.bounds.center * scale;
            }

            teamBadge.enabled = view.Ready && view.Badge;
            if (teamBadge.enabled)
                teamBadge.transform.position = WorldPoint(Math.Max(ConveyorStage.Center + 12,
                    ConveyorStage.Center + 210 - (visualFrame - (wave.Length - 150)) * 2.1), 24);
            bool airborne = transform.position.y > .02f;
            ChickAnimation.Apply(chick, airborne ? jumper : standing);
            overalls.sprite = airborne ? jumpOveralls : idleOveralls;
            overalls.flipX = chick.flipX;
            overalls.flipY = chick.flipY;
            previousPending = view.Pending;
            upperSurface.localPosition = Vector3.zero;
            lowerSurface.localPosition = Vector3.left * Mathf.Repeat(elapsed * BeltSpeed / lowerSurface.parent.lossyScale.x, surfaceTileWidth);
            UpdateDrops(elapsed);
            DrawLabels(view);
        }

        private void UpdateDrops(float elapsed)
        {
            for (int i = drops.Count - 1; i >= 0; i--)
            {
                var drop = drops[i];
                float age = elapsed - drop.time;
                Vector3 point = drop.start;
                if (drop.sorted)
                {
                    float t = Mathf.Clamp01(age / DropSeconds);
                    point.y = Mathf.Lerp(drop.start.y, -1.42f, t * t);
                    point.x -= Mathf.Max(0, age - DropSeconds) * BeltSpeed;
                }
                else
                {
                    point.x += 1.25f * age;
                    point.y -= 9.2f * age * age;
                    drop.art.transform.rotation = Quaternion.Euler(0, 0, -310 * age);
                }
                if (point.y < -4 || point.x < -16)
                {
                    Destroy(drop.art.gameObject);
                    drops.RemoveAt(i);
                    continue;
                }
                drop.art.transform.position = point;
            }
        }

        private void DrawLabels(ViewState view)
        {
            if (view.Score != shownScore || view.Faults != shownFaults)
            {
                scoreLabel.text = $"Sorted {view.Score} / {ConveyorStage.SortableParcelCount}\nFaults {view.Faults}";
                shownScore = view.Score;
            }
            waveLabel.SetText("Wave {0} / {1}   ·   {2:1} s", view.Wave + 1, ConveyorStage.WaveCount,
                (float)(view.RemainingTicks * ConveyorStage.TickSeconds));
            if (view.Faults > shownFaults) faultNoticeUntil = Time.time + .75f;
            else if (!view.Ready || view.Faults < shownFaults) faultNoticeUntil = 0;
            shownFaults = view.Faults;
            hintLabel.text = Time.time < faultNoticeUntil ? "Restricted parcel · pushed toward EXIT"
                : view.Badge ? "Team recovery incoming"
                : view.Wave == 2 && view.Frame >= 285 && view.Frame <= 430 ? "Bounce on the blue parcel, then jump over the red parcel"
                : view.Wave == 0 ? "Color recovery or clear the red parcel" : string.Empty;
        }

        private SpriteRenderer NewSprite(Transform parent, string name, Sprite sprite, int order)
        {
            var renderer = new GameObject(name).AddComponent<SpriteRenderer>();
            renderer.transform.SetParent(parent, false);
            renderer.sprite = sprite;
            renderer.sharedMaterial = spriteMaterial;
            renderer.sortingOrder = order;
            renderer.enabled = false;
            return renderer;
        }
    }
}
