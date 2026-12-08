using TMPro;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterB
{
    public sealed class LabGravityHud : MonoBehaviour
    {
        [SerializeField] private LabGravityStage stage;
        [SerializeField] private LabCharacterNetworkController character;
        [SerializeField] private TMP_Text gravity, gates, nextPlayer, status;

        private void Update()
        {
            string direction = stage.GravityUp ? "UP" : "DOWN";
            SetText(gravity, $"GRAVITY  {direction}    {stage.Elapsed:F2}s");
            SetText(gates, stage.ShowLaserTiming
                ? $"<color=#FFD28B>{stage.GetLaserStatus(0)}</color>    <color=#FFD28B>{stage.GetLaserStatus(1)}</color>"
                : !stage.GreenOpen ? "GREEN CLOSED"
                : stage.DropClosed ? "DROP FLOOR CLOSED" : "GREEN OPEN");
            SetText(nextPlayer, stage.Mode == LabGravityMode.Relay && stage.LastSlot >= 0
                ? LastSlotLabel(stage.LastSlot) : string.Empty);
            SetText(status, character.Status);
        }

        // 공중에서 가장 최근에 중력을 반전한 참가자의 색을 표시합니다.
        private static string LastSlotLabel(int slot) => slot switch
        {
            0 => "LAST FLIP  RED",
            1 => "LAST FLIP  BLUE",
            2 => "LAST FLIP  YELLOW",
            _ => "LAST FLIP  GREEN"
        };

        private static void SetText(TMP_Text label, string value)
        {
            if (label && label.text != value) label.text = value;
        }
    }
}
