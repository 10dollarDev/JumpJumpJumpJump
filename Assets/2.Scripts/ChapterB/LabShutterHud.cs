using JumpJumpJumpJump.Networking;
using TMPro;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterB
{
    public sealed class LabShutterHud : MonoBehaviour
    {
        [SerializeField] private SharedCharacterNetworkController character;
        [SerializeField] private LabShutterStage stage;
        [SerializeField] private GameObject rolePanel;
        [SerializeField] private TMP_Text currentPhase;
        [SerializeField] private TMP_Text nextPhase;
        [SerializeField] private TMP_Text floor;
        [SerializeField] private TMP_Text status;

        private void Update()
        {
            bool choosing = character.Phase == SharedGamePhase.SelectingShutterOperator;
            if (rolePanel.activeSelf != choosing) rolePanel.SetActive(choosing);

            SetText(currentPhase, "CURRENT  " + stage.CurrentPhase.ToString().ToUpperInvariant());
            SetText(nextPhase, "NEXT  " + stage.NextPhase.ToString().ToUpperInvariant());
            currentPhase.color = PhaseColor(stage.CurrentPhase);
            nextPhase.color = PhaseColor(stage.NextPhase);
            SetText(floor, "FLOOR " + stage.CurrentFloor + " / 3");
            SetText(status, character.Status);
        }

        private static Color PhaseColor(LabPhase value)
            => value == LabPhase.Red ? new Color(1f, .68f, .72f) : new Color(.61f, .81f, 1f);

        private static void SetText(TMP_Text label, string value)
        {
            if (label && label.text != value) label.text = value;
        }
    }
}
