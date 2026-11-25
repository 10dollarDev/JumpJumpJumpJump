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
        private int nextReplayJump;
        private double accumulator;
        private bool queued, paused, replayFinished;
        private string status;

        public static readonly string[] ReplayLabels =
        {
            "Regular clear", "Late / saved", "Late / missed", "Early / saved", "Early / missed"
        };
        public static readonly int[][] ReplayJumps =
        {
            new[] {27,116,215,304,978,1066,1154,1246,1936,2024,2112,2204},
            new[] {49,145,233,325}, new[] {49,116,215,304},
            new[] {0,90,191,295}, new[] {0,116,215,304}
        };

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
            simulation = new ParcelStageSimulation();
            replay = selectedReplay;
            nextReplayJump = 0;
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
                if (replay >= 0)
                {
                    var jumps = ReplayJumps[replay];
                    jump = nextReplayJump < jumps.Length && simulation.Frame == jumps[nextReplayJump];
                    if (jump) nextReplayJump++;
                }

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
            GUILayout.BeginArea(new Rect(12, 12, width, 150), GUI.skin.box);
            GUILayout.Label($"CHAPTER A / STAGE 1    Parcels {simulation.Loaded}/{ParcelStageSimulation.LoadTarget}    Jumps {simulation.JumpsLeft}/{ParcelStageSimulation.JumpLimit}");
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
