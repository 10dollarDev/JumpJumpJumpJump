using System;
using System.Collections.Generic;
using JumpJumpJumpJump.Networking;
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
        [SerializeField] private SpriteRenderer vista;
        [SerializeField] private Transform goblin, course;
        [SerializeField] private Transform[] obstacles = Array.Empty<Transform>();
        [SerializeField] private Transform[] highArrows = Array.Empty<Transform>();
        [SerializeField] private Transform[] refills = Array.Empty<Transform>();
        [SerializeField] private Sprite[] chickRun = Array.Empty<Sprite>();
        [SerializeField] private Sprite chickJump;

        private struct View : INetworkSerializable, IEquatable<View>
        {
            public int Tick, DropTick, Line, Presses, Red, Blue, Yellow, Green;
            public float Height;
            public byte Passed, Recovered, Failure;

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
                serializer.SerializeValue(ref Passed);
                serializer.SerializeValue(ref Recovered);
                serializer.SerializeValue(ref Failure);
            }

            public bool Equals(View other) => Tick == other.Tick && DropTick == other.DropTick && Line == other.Line
                && Presses == other.Presses && Red == other.Red && Blue == other.Blue && Yellow == other.Yellow
                && Green == other.Green && Height == other.Height && Passed == other.Passed
                && Recovered == other.Recovered && Failure == other.Failure;
        }

        private readonly NetworkVariable<View> state = new();
        private readonly Queue<(int Slot, bool Pressed)> inputs = new();
        private SharedCharacterNetworkController character;
        private JumpPermissionManager permissions;
        private SpriteRenderer chick;
        private Sprite chickIdle;
        private Vector3 startPosition, chickOffset;
        private C1CrackedMoonRun run;
        private C1RuinPresentation presentation;
        private double accumulator;
        private int renderedTick, shownLine = -1, previousPassed;
        private float clock, height, failAge;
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
            presentation = new C1RuinPresentation(stageCamera, vista, goblin, course, obstacles, highArrows, refills);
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
            clock = height = failAge = 0;
            renderedTick = previousPassed = 0;
            previousFailure = Mistake.None;
            shownLine = -1;
            if (guide) guide.SetExternalLine(null, null);
            if (!IsServer) return;
            run = null;
            state.Value = default;
        }

        private void FixedUpdate()
        {
            if (!IsSpawned || !IsServer || !character.IsStageGameplayRunning) return;
            if (run == null)
            {
                if (permissions.PlayerCount is < 2 or > 4) return;
                run = new C1CrackedMoonRun(permissions.PlayerCount);
            }
            accumulator += Time.fixedDeltaTime;
            while (accumulator >= StepSeconds && run.Failure == Mistake.None && !run.Cleared)
            {
                accumulator -= StepSeconds;
                while (inputs.Count > 0)
                {
                    var input = inputs.Dequeue();
                    run.Input(input.Slot, input.Pressed);
                }
                run.Step();
            }

            transform.position = startPosition + Vector3.up * (run.Height * Units - DropOffset(run.Time, run.DropTick));
            permissions.PublishStageBalances(run.Stock(0), run.Stock(1), run.Stock(2), run.Stock(3));
            state.Value = new View
            {
                Tick = run.Tick, DropTick = run.DropTick, Line = run.LineId, Height = run.Height,
                Passed = (byte)run.Passed, Recovered = (byte)run.Recovered, Failure = (byte)run.Failure,
                Presses = run.Presses, Red = run.Used(0), Blue = run.Used(1), Yellow = run.Used(2), Green = run.Used(3)
            };
            if (run.Failure != Mistake.None) character.TryFailStage();
            else if (run.Cleared) character.TryClearStage();
        }

        private void LateUpdate()
        {
            if (!IsSpawned) return;
            View view = state.Value;
            float target = view.Tick / 120f;
            bool playing = character.Phase == SharedGamePhase.Playing;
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
            if (mistake == Mistake.None || mistake != previousFailure) failAge = 0;
            else failAge += Time.unscaledDeltaTime;
            if (mistake == Mistake.Noise && previousFailure != mistake) presentation.PlayFeedback(false);
            if (view.Passed == Beats.Length && previousPassed < Beats.Length) presentation.PlayFeedback(true);
            previousFailure = mistake;
            previousPassed = view.Passed;

            int line = view.Tick > 0 ? view.Line : -1;
            if (guide && shownLine != line)
            {
                shownLine = line;
                guide.SetExternalLine("고블린", Line(line));
            }
            float descent = DropOffset(clock, view.Tick > 0 ? view.DropTick : -1);
            presentation.Draw(clock, descent, view.Passed, view.Recovered, mistake, failAge, playing);
            if (!chick) return;
            float fall = mistake is Mistake.Fall or Mistake.WrongMoon or Mistake.WrongStar
                ? Mathf.Min(4.4f, failAge * failAge * 14) : 0;
            chick.transform.position = startPosition + chickOffset + Vector3.up * (height * Units - descent - fall);
            chick.flipX = false;
            int stride = Mathf.FloorToInt(clock * 10);
            chick.sprite = (height > 3 || fall > .1f || (descent > .01f && descent < Depth - .01f)) && chickJump ? chickJump
                : playing && chickRun.Length > 0 ? chickRun[stride % chickRun.Length] : chickIdle;
        }

        private void OnGUI()
        {
            if (!IsSpawned) return;
            View view = state.Value;
            GUIStyle style = presentation.HudStyle;
            int seconds = view.Tick / 120;
            float width = Mathf.Min(Screen.width - 24f, 600f);
            if (width < 160) return;
            var panel = new Rect((Screen.width - width) * .5f, 14, width, 50);
            GUI.DrawTexture(panel, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, new Color(.21f,.15f,.23f,.87f), 0, 12);
            string split = permissions.PlayerCount switch { 2 => $"{view.Red} / {view.Blue}", 3 => $"{view.Red} / {view.Blue} / {view.Yellow}",
                4 => $"{view.Red} / {view.Blue} / {view.Yellow} / {view.Green}", _ => "–" };
            GUI.Label(panel, $"{seconds / 60}:{seconds % 60:00}   ·   팀 입력 {view.Presses}회   ·   {split}   ·   통과 {view.Passed}/{Beats.Length}", style);
            if (view.Failure == 0 && character.Phase != SharedGamePhase.Cleared) return;
            panel.y = Screen.height * .28f;
            GUI.DrawTexture(panel, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, new Color(.28f,.17f,.24f,.95f), 0, 12);
            GUI.Label(panel, view.Failure == 0 ? $"유적 정문 도착 · 팀 입력 {view.Presses}회" : FailureLine((Mistake)view.Failure), style);
        }

        public override void OnDestroy()
        {
            presentation?.Dispose();
            base.OnDestroy();
        }
    }
}
