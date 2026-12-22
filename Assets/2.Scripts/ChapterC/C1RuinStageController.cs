using System;
using System.Collections.Generic;
using JumpJumpJumpJump.Networking;
using JumpJumpJumpJump.Audio;
using Unity.Netcode;
using UnityEngine;
using static JumpJumpJumpJump.ChapterC.C1CrackedMoonRun;

namespace JumpJumpJumpJump.ChapterC
{
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(SharedCharacterNetworkController), typeof(JumpPermissionManager))]
    public sealed class C1RuinStageController : NetworkBehaviour, IStageJumpInput
    {
        [SerializeField] private DungeonNpcGuide guide;
        [SerializeField] private Camera stageCamera;
        [SerializeField] private SpriteRenderer vista, undergroundVista;
        [SerializeField] private Transform goblin, course;
        [SerializeField] private Sprite[] chickRun = Array.Empty<Sprite>();
        [SerializeField] private Sprite chickJump;

        private struct View : INetworkSerializable, IEquatable<View>
        {
            public int Tick, DropTick, Line, Presses, Red, Blue, Yellow, Green;
            public float Height;
            public byte Activated, Recovered, Failure;

            public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
            {
                serializer.SerializeValue(ref Tick);
                serializer.SerializeValue(ref DropTick);
                serializer.SerializeValue(ref Line);
                serializer.SerializeValue(ref Presses);
                serializer.SerializeValue(ref Red);
                serializer.SerializeValue(ref Blue);
                serializer.SerializeValue(ref Yellow);
                serializer.SerializeValue(ref Green);
                serializer.SerializeValue(ref Height);
                serializer.SerializeValue(ref Activated);
                serializer.SerializeValue(ref Recovered);
                serializer.SerializeValue(ref Failure);
            }

            public bool Equals(View other) => Tick == other.Tick && DropTick == other.DropTick && Line == other.Line
                && Presses == other.Presses && Red == other.Red && Blue == other.Blue && Yellow == other.Yellow
                && Green == other.Green && Height == other.Height && Activated == other.Activated
                && Recovered == other.Recovered && Failure == other.Failure;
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
        private SpriteRenderer chick;
        private Sprite chickIdle;
        private Vector3 startPosition, chickOffset;
        private C1CrackedMoonRun run;
        private C1RuinPresentation presentation;
        private double accumulator;
        private int renderedTick, shownLine = -1;
        private float clock, height;
        private Mistake previousFailure;

        bool IStageJumpInput.CanAcceptJump => run?.CanJump == true;

        private void Awake()
        {
            character = GetComponent<SharedCharacterNetworkController>();
            permissions = GetComponent<JumpPermissionManager>();
            startPosition = transform.position;
            if (transform.Find("Chick Art") is Transform art)
            {
                chick = art.GetComponent<SpriteRenderer>();
                chickOffset = art.localPosition;
                if (chick) chickIdle = chick.sprite;
            }
            if (guide) guide.UseExternalPresentation(character);
            presentation = new C1RuinPresentation(stageCamera, vista, undergroundVista, goblin, course);
            presentation.Draw(0, -1, 0, 0, 0, false);
        }

        private void Start()
        {
            if (character.IsLocalPlaytest) character.StageStateChanged += OnStageStateChanged;
        }

        public override void OnNetworkSpawn() => character.StageStateChanged += OnStageStateChanged;

        public override void OnNetworkDespawn()
        {
            character.StageStateChanged -= OnStageStateChanged;
            inputs.Clear();
            run = null;
        }

        void IStageJumpInput.QueueJumpInput(int slot, bool pressed) => inputs.Enqueue((slot, pressed));

        private void OnStageStateChanged()
        {
            if (character.Phase != SharedGamePhase.Playing)
            {
                inputs.Clear();
                accumulator = 0;
                run?.ReleaseHold();
            }
            if (character.Phase != SharedGamePhase.Loading) return;
            clock = height = 0;
            renderedTick = 0;
            previousFailure = Mistake.None;
            shownLine = -1;
            if (guide) guide.SetExternalLine(null, null);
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
                run = new C1CrackedMoonRun(permissions.PlayerCount);
                run.TeamRecoveryGranted += () => permissions.PlayApprovedEffect(SoundIds.TeamRecovery);
                permissions.PlayApprovedEffect(SoundIds.Npc);
            }
            accumulator += Time.fixedDeltaTime;
            while (accumulator >= StepSeconds && run.Failure == Mistake.None && !run.Cleared)
            {
                accumulator -= StepSeconds;
                float before = run.Distance;
                byte activated = run.Activated;
                Cue line = run.LineId;
                int drop = run.DropTick;
                while (inputs.Count > 0)
                {
                    var input = inputs.Dequeue();
                    if (run.Input(input.Slot, input.Pressed))
                        permissions.PlayApprovedActionSound(input.Slot);
                }
                run.Step();
                PlayRunCues(before, activated, line, drop);
            }

            transform.position = startPosition + Vector3.up * (run.Height * Units - DropOffset(run.Tick, run.DropTick));
            permissions.PublishStageBalances(run.Remaining(0), run.Remaining(1), run.Remaining(2), run.Remaining(3));
            CurrentState = CaptureView();
            if (run.Failure != Mistake.None)
                character.TryFailStage(run.Failure switch
                {
                    Mistake.Fall => SoundIds.Fall,
                    Mistake.Rock or Mistake.Arrow or Mistake.Spikes or Mistake.Volley
                        or Mistake.FallingRock or Mistake.Club => SoundIds.Hit,
                    Mistake.Noise or Mistake.Interrupted or Mistake.WrongWell or Mistake.MissedWell or Mistake.Gate => SoundIds.Incorrect,
                    _ => null
                });
            else if (run.Cleared) character.TryClearStage();
        }

        private void PlayRunCues(float before, byte activated, Cue line, int drop)
        {
            if (run.LineId != line) permissions.PlayApprovedEffect(SoundIds.Npc);
            if (run.Activated != activated)
                permissions.PlayApprovedEffect((run.Activated & 12) == 12 && (activated & 12) != 12 ? SoundIds.Gate : SoundIds.Button);
            if (drop < 0 && run.DropTick >= 0) permissions.PlayApprovedEffect(SoundIds.Success);
            float after = run.Distance;
            bool Crossed(float point) => before < point && after >= point;
            if (run.DropTick < 0)
            {
                for (int i = 0; i < Bridges.Length; i++)
                    if (IsSet(run.Activated, i) && Crossed(BridgeLip(i) - BridgeWarningDistance(i)))
                        permissions.PlayApprovedEffect(SoundIds.Warning);
                return;
            }
            float entry = run.DropTick * PixelsPerTick;
            if (Crossed(entry + 215 - 92) || Crossed(entry + SpikeRise - 75) ||
                Crossed(entry + 940) || Crossed(entry + 1245)) permissions.PlayApprovedEffect(SoundIds.Warning);
            if (Crossed(entry + 215)) permissions.PlayApprovedEffect(SoundIds.Launch);
            for (int i = 0; i < Volley.Length; i += 3)
            {
                var arrow = Volley[i];
                if (Crossed(entry + arrow.Cross - 78 - 92)) permissions.PlayApprovedEffect(SoundIds.Warning);
                if (Crossed(entry + arrow.Cross - 78)) permissions.PlayApprovedEffect(SoundIds.Launch);
            }
        }

        private void LateUpdate()
        {
            if (!IsStageActive) return;
            Present(CurrentState, character.Phase == SharedGamePhase.Playing);
        }

        private View CaptureView() => new()
        {
            Tick = run.Tick, DropTick = run.DropTick, Line = (int)run.LineId, Height = run.Height,
            Activated = run.Activated, Recovered = run.Recovered, Failure = (byte)run.Failure,
            Presses = run.Presses, Red = run.Used(0), Blue = run.Used(1), Yellow = run.Used(2), Green = run.Used(3)
        };

        private void Present(View view, bool playing)
        {
            float target = view.Tick / 120f;
            if (view.Tick < renderedTick || view.Tick == 0 || !playing)
            {
                clock = target;
                height = view.Height;
            }
            else
            {
                clock = Mathf.Clamp(clock + Time.deltaTime, Mathf.Max(0, target - .045f), target + .025f);
                height = Mathf.Lerp(height, view.Height, 1 - Mathf.Exp(-36 * Time.deltaTime));
            }
            renderedTick = view.Tick;
            Mistake mistake = (Mistake)view.Failure;
            int line = view.Tick > 0 ? view.Line : (int)Cue.None;
            if (guide && (shownLine != line || mistake != previousFailure))
            {
                shownLine = line;
                string dialogue = mistake is Mistake.Noise or Mistake.Interrupted ? FailureLine(mistake) : Line((Cue)line);
                guide.SetExternalLine("고블린", dialogue);
            }
            previousFailure = mistake;
            int dropTick = view.Tick > 0 ? view.DropTick : -1;
            float descent = DropOffset(clock * 120, dropTick);
            presentation.Draw(clock * 120, dropTick, height, view.Activated, view.Recovered, playing);
            if (!chick) return;
            chick.transform.position = startPosition + chickOffset + Vector3.up * (height * Units - descent);
            chick.flipX = false;
            int stride = Mathf.FloorToInt(clock * 10);
            chick.sprite = (Mathf.Abs(height) > 3 || (descent > .01f && descent < Depth - .01f)) && chickJump ? chickJump
                : playing && chickRun.Length > 0 ? chickRun[stride % chickRun.Length] : chickIdle;
        }

        private void OnGUI()
        {
            if (!IsStageActive) return;
            View view = CurrentState;
            GUIStyle style = presentation.HudStyle;
            int seconds = view.Tick / 120;
            float width = Mathf.Min(Screen.width - 24f, 600f);
            if (width < 160) return;
            var panel = new Rect((Screen.width - width) * .5f, 14, width, 50);
            GUI.DrawTexture(panel, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, new Color(.21f,.15f,.23f,.87f), 0, 12);
            string split = permissions.PlayerCount switch { 2 => $"{view.Red} / {view.Blue}", 3 => $"{view.Red} / {view.Blue} / {view.Yellow}",
                4 => $"{view.Red} / {view.Blue} / {view.Yellow} / {view.Green}", _ => "–" };
            GUI.Label(panel, $"{seconds / 60}:{seconds % 60:00}   ·   팀 입력 {view.Presses}회   ·   {split}", style);
            if (view.Failure == 0 && character.Phase != SharedGamePhase.Cleared) return;
            panel.y = Screen.height * .28f;
            GUI.DrawTexture(panel, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, new Color(.28f,.17f,.24f,.95f), 0, 12);
            GUI.Label(panel, view.Failure == 0 ? $"유적 정문 도착 · 팀 입력 {view.Presses}회" : FailureLine((Mistake)view.Failure), style);
        }

        public override void OnDestroy()
        {
            if (character && character.IsLocalPlaytest) character.StageStateChanged -= OnStageStateChanged;
            presentation?.Dispose();
            base.OnDestroy();
        }
    }
}
