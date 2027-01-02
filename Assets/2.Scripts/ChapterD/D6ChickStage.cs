using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using static JumpJumpJumpJump.ChapterD.D6ChickRun;

namespace JumpJumpJumpJump.ChapterD
{
    public sealed class D6ChickStage : MonoBehaviour
    {
        [SerializeField, Min(1)] private float sweepSeconds = 4;
        [SerializeField] private D6ChickArt art;
        [SerializeField] private TMP_Text score, best, status, next, turn;
        [SerializeField] private TMP_Text[] seats;
        internal readonly D6ChickRun Run = new(new System.Random());
        internal int LocalSlot { get; set; } = -1;
        internal int ExtraSlot { get; set; } = -1;
        private int lastCount, lastExtra = -1;
        private const string BestKey = "D6.ChickMerge.Best";
        private int high, lastScore = -1, lastTurn = -1, lastLocal = -1;
        private float finished;
        private bool Online => NetworkManager.Singleton && NetworkManager.Singleton.IsListening;

        private void Awake() => high = PlayerPrefs.GetInt(BestKey, 0);
        internal void Tick(double dt) => Run.Advance(dt, sweepSeconds);

        private void Update()
        {
            if (Online) return;
            var keys = Keyboard.current;
            bool space = keys != null && keys.spaceKey.wasPressedThisFrame;
            if (Run.State != Phase.Playing) finished += Time.deltaTime;
            if ((keys != null && keys.rKey.wasPressedThisFrame) ||
                (Run.State == Phase.Overflow && finished >= 1.5f) || (Run.State == Phase.Clear && space))
            {
                Run.Restart();
                finished = 0;
            }
            else if (space) Run.Drop(Run.Turn);
            Tick(Time.deltaTime);
        }

        private void LateUpdate()
        {
            if (lastScore != Run.Score)
            {
                lastScore = Run.Score;
                if (lastScore > high) PlayerPrefs.SetInt(BestKey, high = lastScore);
                score.SetText("{0}", lastScore);
                best.SetText("BEST   {0}", high);
            }
            if (lastTurn != Run.Turn || lastLocal != LocalSlot || lastExtra != ExtraSlot || lastCount != Run.Players)
            {
                lastExtra = ExtraSlot;
                lastCount = Run.Players;
                for (int i = 0; i < seats.Length; i++) seats[i].enabled = i < lastCount;
                lastLocal = LocalSlot;
                lastTurn = Run.Turn;
                if (ExtraSlot == lastTurn) turn.SetText("{0}P   /   F", lastTurn + 1);
                else if (LocalSlot < 0 || LocalSlot == lastTurn) turn.SetText("{0}P   /   SPACE", lastTurn + 1);
                else turn.SetText("{0}P   /   WAIT", lastTurn + 1);
                next.SetText("NEXT   {0}P", Run.NextTurn + 1);
            }
            if (Run.State == Phase.Clear) status.text = "CROWN   CLEAR!";
            else if (Run.State == Phase.Overflow) status.text = "OVERFLOW!";
            else if (Run.Danger > 0) status.SetText("DANGER   {0:1}", Grace - Run.Danger);
            else status.text = "MERGE TO THE CROWN";
            art.SetVerticesDirty();
        }
    }
}
