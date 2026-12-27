using System;
using JJJJ.ChapterA.StageA03;
using JumpJumpJumpJump.Audio;
using JumpJumpJumpJump.Networking;
using TMPro;
using Unity.Netcode;
using UnityEngine;

namespace JumpJumpJumpJump.WindowCleaning
{
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(SharedCharacterNetworkController), typeof(BoxCollider2D))]
    public sealed class WindowCleaningCourse : NetworkBehaviour
    {
        private struct PaneState : INetworkSerializable, IEquatable<PaneState>
        {
            public byte Players, Index, Recovered;
            public CleaningPhase Phase;
            public ushort Remaining, Slide;
            public uint Stains;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Players);
                serializer.SerializeValue(ref Index);
                serializer.SerializeValue(ref Recovered);
                serializer.SerializeValue(ref Phase);
                serializer.SerializeValue(ref Remaining);
                serializer.SerializeValue(ref Slide);
                serializer.SerializeValue(ref Stains);
            }

            public bool Equals(PaneState other) => Players == other.Players && Index == other.Index &&
                Recovered == other.Recovered && Phase == other.Phase && Remaining == other.Remaining &&
                Slide == other.Slide && Stains == other.Stains;
        }

        [SerializeField] private WindowCleaningStage stage;
        [SerializeField] private BoxCollider2D leftWall, floor;
        [SerializeField] private TMP_Text progress, timer;
        private readonly NetworkVariable<PaneState> paneState = new();
        private SharedCharacterNetworkController character;
        private JumpPermissionManager permissions;
        private PlayerJump jump;
        private BoxCollider2D player;
        private Rigidbody2D body;
        private bool started, leftContact;
        private float returnX;
        private byte displayedPlayers;
        private int displayedWindow = -1, displayedSeconds = -1, displayedCleaned = -1;

        private void Awake()
        {
            character = GetComponent<SharedCharacterNetworkController>();
            permissions = GetComponent<JumpPermissionManager>();
            jump = GetComponent<PlayerJump>();
            player = GetComponent<BoxCollider2D>();
            body = GetComponent<Rigidbody2D>();
        }

        public override void OnNetworkSpawn()
        {
            paneState.OnValueChanged += Receive;
            if (IsServer)
            {
                stage.TryRestorePlayerJump = Recover;
                stage.AttemptStarted += BeginAttempt;
                stage.Finished += Finish;
                stage.StainCleaned += OnStainCleaned;
                stage.StainPartiallyCleaned += OnStainPartiallyCleaned;
                stage.PaneCompleted += OnPaneCompleted;
                character.StageStateChanged += OnStagePhase;
                OnStagePhase();
            }
            else Receive(default, paneState.Value);
        }

        public override void OnNetworkDespawn()
        {
            paneState.OnValueChanged -= Receive;
            character.StageStateChanged -= OnStagePhase;
            stage.AttemptStarted -= BeginAttempt;
            stage.Finished -= Finish;
            stage.StainCleaned -= OnStainCleaned;
            stage.StainPartiallyCleaned -= OnStainPartiallyCleaned;
            stage.PaneCompleted -= OnPaneCompleted;
            stage.TryRestorePlayerJump = null;
        }

        private void OnStagePhase()
        {
            if (character.Phase == SharedGamePhase.Loading)
            {
                started = false;
                leftContact = false;
            }
            if (character.Phase != SharedGamePhase.Playing || started || permissions.PlayerCount < 2) return;
            started = true;
            stage.StartRun(permissions.PlayerCount);
            Publish();
        }

        private void BeginAttempt(int index)
        {
            if (stage.Phase == CleaningPhase.Transition) permissions.PlayApprovedEffect(SoundIds.Slide);
            leftContact = false;
            float bottom = transform.TransformVector(player.offset - Vector2.up * (player.size.y / 2)).y;
            character.RestartStageSection(stage.Spawn.position + Vector3.up * (.015f - bottom));
            character.SetStageSectionPaused(stage.Phase == CleaningPhase.Transition);
            Physics2D.SyncTransforms();
        }

        private bool Recover(int slot)
        {
            int before = permissions.GetRemainingCount(slot);
            return before < permissions.GetCapacity(slot) &&
                permissions.TryRecover(false, (JumpPlayerColor)slot) &&
                permissions.GetRemainingCount(slot) == before + 1;
        }

        private void OnStainCleaned() => permissions.PlayApprovedEffect(SoundIds.Clean);
        private void OnStainPartiallyCleaned() => permissions.PlayApprovedEffect(SoundIds.CleanPartial);
        private void OnPaneCompleted() => permissions.PlayApprovedEffect(SoundIds.Success);

        private void OnCollisionEnter2D(Collision2D collision)
        {
            if (!IsSpawned || !IsServer || stage.Phase != CleaningPhase.Playing || collision.collider != leftWall) return;
            for (int i = 0; i < collision.contactCount; i++)
            {
                if (collision.GetContact(i).normal.x < .5f) continue;
                leftContact = true;
                returnX = body.position.x;
                break;
            }
        }

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || !started || character.Phase != SharedGamePhase.Playing) return;
            bool transitioning = stage.Phase == CleaningPhase.Transition;
            if (!transitioning && !character.IsStageGameplayRunning) return;
            Bounds bounds = player.bounds;
            Vector2 feet = new(bounds.center.x, bounds.min.y);
            bool atFloor = jump.IsGrounded() && Mathf.Abs(feet.y - floor.bounds.max.y) <= .06f;
            if (leftContact && stage.ActivePane.returnAtFloor && !atFloor)
            {
                body.position = new Vector2(returnX, body.position.y);
                body.linearVelocity = new Vector2(0f, body.linearVelocity.y);
            }
            float before = stage.Remaining;
            stage.HostStep(Time.fixedDeltaTime, feet, bounds, leftContact, atFloor);
            if (before > 10f && stage.Remaining <= 10f && stage.Phase is CleaningPhase.Playing or CleaningPhase.Transition)
                permissions.PlayApprovedEffect(SoundIds.Warning);
            if (transitioning && stage.Phase == CleaningPhase.Playing)
                character.SetStageSectionPaused(false);
            Publish();
        }

        private void Finish(CleaningPhase result)
        {
            character.SetStageSectionPaused(false);
            Publish();
            if (result == CleaningPhase.Cleared) character.TryClearStage();
            else character.TryFailStage();
        }

        private void Publish()
        {
            var snapshot = stage.CaptureSnapshot();
            var packed = new PaneState
            {
                Players = (byte)permissions.PlayerCount, Index = (byte)snapshot.windowIndex, Phase = snapshot.phase,
                Remaining = (ushort)Mathf.CeilToInt(snapshot.remaining * 20f),
                Slide = (ushort)Mathf.RoundToInt(snapshot.transitionRemaining * 100f),
            };
            for (int i = 0; i < snapshot.contacts.Length; i++)
                packed.Stains |= (uint)snapshot.contacts[i] << (2 * i);
            for (int i = 0; i < snapshot.refills.Length; i++)
                if (snapshot.refills[i]) packed.Recovered |= (byte)(1 << i);
            paneState.Value = packed;
            Draw(packed);
        }

        private void Receive(PaneState before, PaneState state)
        {
            if (IsServer || state.Players < 2) return;
            WindowCleaningStage.Pane pane = stage.GetPane(state.Index);
            var snapshot = new CleaningSnapshot
            {
                windowIndex = state.Index, phase = state.Phase,
                remaining = state.Remaining / 20f, transitionRemaining = state.Slide / 100f,
                contacts = new int[pane.stains.Length], refills = new bool[pane.refills.Length],
            };
            for (int i = 0; i < snapshot.contacts.Length; i++)
                snapshot.contacts[i] = (int)((state.Stains >> (2 * i)) & 3);
            for (int i = 0; i < snapshot.refills.Length; i++)
                snapshot.refills[i] = (state.Recovered & (1 << i)) != 0;
            stage.ApplySnapshot(snapshot);
            Draw(state);
        }

        private void Draw(PaneState state)
        {
            if (displayedPlayers != state.Players)
            {
                displayedPlayers = state.Players;
                for (int i = 0; i < stage.WindowCount; i++)
                foreach (var refill in stage.GetPane(i).refills)
                    refill.point.Find("Badge").GetComponent<SpriteRenderer>().color =
                        JumpPermissionManager.GetPlayerColor((JumpPlayerColor)(refill.playerSlot % state.Players));
            }
            int seconds = (state.Remaining + 19) / 20;
            if (seconds != displayedSeconds)
            {
                displayedSeconds = seconds;
                timer.text = seconds > 0 ? $"{seconds} s" : "Time is up";
            }
            if (displayedWindow == state.Index && displayedCleaned == stage.CleanedCount) return;
            displayedWindow = state.Index;
            displayedCleaned = stage.CleanedCount;
            progress.text = $"Window {state.Index + 1}/{stage.WindowCount}   ·   Stains {stage.CleanedCount}/{stage.ActivePane.stains.Length}";
        }
    }
}
