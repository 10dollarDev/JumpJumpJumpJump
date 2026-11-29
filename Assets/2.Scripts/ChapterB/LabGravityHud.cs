using JumpJumpJumpJump.Networking;
using TMPro;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterB
{
    public sealed class LabGravityHud : MonoBehaviour
    {
        [SerializeField] private LabGravityStage stage;
        [SerializeField] private SharedCharacterNetworkController character;
        [SerializeField] private TMP_Text gravity, gates, nextPlayer, status;

        private void Update()
        {
            string direction = stage.GravityUp ? "UP" : "DOWN";
            SetText(gravity, $"GRAVITY  {direction}    {stage.Elapsed:F2}s");
            SetText(gates, stage.BlueOpen ? "GREEN OPEN  /  BLUE OPEN"
                : stage.GreenOpen ? "GREEN OPEN  /  BLUE CLOSED" : "GREEN CLOSED  /  BLUE CLOSED");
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
