using System;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace JJJJ.ChapterA.StageA01
{
    public sealed class ParcelStagePreview : MonoBehaviour
    {
        [SerializeField] private Transform runner, parcel, truck;
        [SerializeField] private GameObject goal, turnBarrier;

        private ParcelStageSimulation simulation;
        private Vector3 truckStart;
        private int replay = -1;
        private double accumulator;
        private bool queued, paused, replayFinished;
        private string status;

        public static readonly string[] ReplayLabels =
        {
            "All 3 heights", "Regular", "Low", "High"
        };
        private static readonly int[][] ReplayJumps =
        {
            new[] {45, 133, 227, 315},
            new[] {12, 102, 204, 310},
            new[] {39, 59, 160, 258}
        };

        public static bool ReplayJump(ParcelStageSimulation state)
        {
            return (state.Frame == 0 || state.HasBox) &&
                Array.IndexOf(ReplayJumps[(int)state.CurrentHeight], state.BoxFrame) >= 0;
        }

        public static ParcelThrowHeight[] AllHeights()
        {
            return new[] {ParcelThrowHeight.Regular, ParcelThrowHeight.Low, ParcelThrowHeight.High};
        }

        public void Configure(Transform runnerVisual, Transform parcelVisual, Transform truckVisual,
            GameObject finish, GameObject barrier)
        {
            runner = runnerVisual;
            parcel = parcelVisual;
            truck = truckVisual;
            goal = finish;
            turnBarrier = barrier;
        }

        private void Awake()
        {
            truckStart = truck.position;
            Restart(-1);
        }

        private void Restart(int selectedReplay)
        {
            var order = selectedReplay > 0
                ? new[] {(ParcelThrowHeight)(selectedReplay - 1)}
                : AllHeights();
            if (selectedReplay < 0)
            {
                for (int i = order.Length - 1; i > 0; i--)
                {
                    int j = UnityEngine.Random.Range(0, i + 1);
                    var height = order[i];
                    order[i] = order[j];
                    order[j] = height;
                }
            }

            simulation = new ParcelStageSimulation(order);
            replay = selectedReplay;
            queued = paused = replayFinished = false;
            accumulator = 0;
            status = selectedReplay < 0 ? "Space: jump" : ReplayLabels[selectedReplay];
            RenderState();
        }

        private void Update()
        {
#if ENABLE_INPUT_SYSTEM
            bool pressed = Keyboard.current?.spaceKey.wasPressedThisFrame == true;
#elif ENABLE_LEGACY_INPUT_MANAGER
            bool pressed = Input.GetKeyDown(KeyCode.Space);
#else
            bool pressed = false;
#endif
            if (pressed && replay < 0 && !paused) queued = true;
            if (paused || replayFinished || simulation.Cleared) return;

            accumulator += Math.Min(Time.unscaledDeltaTime, 0.05f);
            while (accumulator >= ParcelStageSimulation.Step)
            {
                bool jump = queued;
                queued = false;
                if (replay >= 0) jump = ReplayJump(simulation);

                simulation.Tick(jump);
                accumulator -= ParcelStageSimulation.Step;
                if (simulation.LastEvent != ParcelEvent.None) status = Describe(simulation.LastEvent);
                if (simulation.Cleared ||
                    (replay > 0 && (simulation.LastEvent == ParcelEvent.Dropped || simulation.Loaded != 0)))
                {
                    replayFinished = true;
                    break;
                }
            }
            RenderState();
        }

        private void RenderState()
        {
            runner.position = new Vector3((float)simulation.X / 100, (float)simulation.Y / 100, 0);
            runner.localScale = new Vector3(simulation.Direction, 1, 1);
            parcel.gameObject.SetActive(simulation.HasBox);
            parcel.position = new Vector3((float)simulation.BoxX / 100, (float)simulation.BoxY / 100, 0);
            bool departed = simulation.DepartureTime >= 0;
            goal.SetActive(departed);
            turnBarrier.SetActive(!departed);
            double travel = departed ? (simulation.Time - simulation.DepartureTime) * 3.1 : 0;
            truck.position = truckStart + Vector3.right * (float)travel;
        }

        private void OnGUI()
        {
            if (simulation == null) return;
            float width = Mathf.Min(650, Screen.width - 24);
            GUILayout.BeginArea(new Rect(12, 12, width, 170), GUI.skin.box);
            GUILayout.Label($"CHAPTER A / STAGE 1    Parcels {simulation.Loaded}/{ParcelStageSimulation.LoadTarget}    Jumps {simulation.JumpsLeft}/{ParcelStageSimulation.JumpLimit}");
            GUILayout.Label(simulation.HasBox
                ? $"Current parcel: {simulation.CurrentHeight}"
                : $"Next parcel: {simulation.CurrentHeight}");
            GUILayout.Label(status);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Jump [Space]") && replay < 0 && !paused) queued = true;
            if (GUILayout.Button(paused ? "Resume" : "Pause")) paused = !paused;
            if (GUILayout.Button("Retry")) Restart(-1);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            for (int i = 0; i < ReplayLabels.Length; i++)
                if (GUILayout.Button(ReplayLabels[i])) Restart(i);
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private static string Describe(ParcelEvent stageEvent)
        {
            switch (stageEvent)
            {
                case ParcelEvent.Launched: return "Parcel launched.";
                case ParcelEvent.Refilled: return "Team jumps refilled.";
                case ParcelEvent.Empty: return "No jumps left. Return to the green refill.";
                case ParcelEvent.Passive: return "Low bounce. The parcel moves away.";
                case ParcelEvent.Center: return "Center hit.";
                case ParcelEvent.Front: return "Front edge. Follow the parcel before jumping.";
                case ParcelEvent.Back: return "Back edge. Jump soon after landing.";
                case ParcelEvent.Far: return "Wide miss.";
                case ParcelEvent.Dropped: return "Dropped. Return to the launcher.";
                case ParcelEvent.Loaded: return "Parcel loaded.";
                case ParcelEvent.Departed: return "Truck departing. The finish is open.";
                case ParcelEvent.Cleared: return "Stage cleared.";
                default: return string.Empty;
            }
        }
    }
}
