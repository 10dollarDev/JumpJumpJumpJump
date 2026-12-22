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
            public ulong Pending, FirstColors, LaterColors;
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
                serializer.SerializeValue(ref FirstColors);
                serializer.SerializeValue(ref LaterColors);
                serializer.SerializeValue(ref Ready);
                serializer.SerializeValue(ref Badge);
                serializer.SerializeValue(ref PerfectClear);
            }

            public bool Equals(ViewState other) => Ready == other.Ready && Wave == other.Wave
                && PerfectClear == other.PerfectClear
                && Frame == other.Frame && ElapsedTicks == other.ElapsedTicks && Score == other.Score && Faults == other.Faults
                && RemainingTicks == other.RemainingTicks && Pending == other.Pending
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
        private ConveyorStage run;
        private SpriteRenderer[] boxes, colors;
        private double accumulator;
        private int holdOwner = -1;
        private float visualFrame;
        private int visualWave = -1;
        private int shownScore = -1;
        private int shownFaults;
        private float faultNoticeUntil;

        bool IStageJumpInput.CanAcceptJump => run?.CanJump == true;

        private void Awake()
        {
            character = GetComponent<SharedCharacterNetworkController>();
            permissions = GetComponent<JumpPermissionManager>();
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
            run?.ReleaseJumpHold();
            holdOwner = -1;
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
                SetRun(new ConveyorStage(permissions.PlayerCount));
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
                if (holdOwner != slot) continue;
                run.ReleaseJumpHold();
                holdOwner = -1;
            }

            int wave = run.Wave;
            if (run.Advance(next))
            {
                holdOwner = next;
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
                if (run.GetResult(i) == ParcelResult.Pending) view.Pending |= 1UL << i;
            }
            state.Value = view;
            permissions.PublishStageBalances(run.GetRights(0), run.GetRights(1),
                run.Players > 2 ? run.GetRights(2) : 0, run.Players > 3 ? run.GetRights(3) : 0);
        }

        internal static Vector3 WorldPoint(double x, double y) =>
            new((float)(x - 640) * UnitsPerPixel, (float)y * UnitsPerPixel, 0);

        private void LateUpdate()
        {
            ViewState view = state.Value;
            if (!view.Ready) visualWave = -1;
            else if (visualWave != view.Wave || view.Frame < visualFrame - 8)
            {
                visualWave = view.Wave;
                visualFrame = view.Frame;
            }
            else visualFrame = Mathf.MoveTowards(visualFrame, view.Frame, Time.deltaTime * 180f);

            ConveyorWave wave = view.Ready ? ConveyorLayout.Waves[view.Wave] : null;
            for (int i = 0; i < boxes.Length; i++)
            {
                bool exists = wave != null && i < wave.Boxes.Length;
                bool visible = exists && (view.Pending & (1UL << i)) != 0;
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
            chick.sprite = airborne ? jumper : standing;
            overalls.sprite = airborne ? jumpOveralls : idleOveralls;
            overalls.flipX = chick.flipX;
            overalls.flipY = chick.flipY;
            float elapsed = view.ElapsedTicks * (float)ConveyorStage.TickSeconds;
            upperSurface.localPosition = Vector3.left * Mathf.Repeat(visualFrame * (float)(wave?.Speed ?? 0) *
                (float)ConveyorStage.TickSeconds * UnitsPerPixel, surfaceTileWidth);
            lowerSurface.localPosition = Vector3.right * Mathf.Repeat(elapsed * 1.57f, surfaceTileWidth);
            DrawLabels(view);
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
                : view.Wave == 4 && view.Frame >= 285 && view.Frame <= 430 ? "Bounce on the blue parcel, then jump over the red parcel"
                : view.Wave == 2 ? "Color recovery or clear the red parcel" : string.Empty;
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


