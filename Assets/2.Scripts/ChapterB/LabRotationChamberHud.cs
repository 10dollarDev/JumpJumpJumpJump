using TMPro;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterB
{
    public sealed class LabRotationChamberHud : MonoBehaviour
    {
        [SerializeField] private LabRotationChamberStage stage;
        [SerializeField] private LabCharacterNetworkController character;
        [SerializeField] private Camera arenaCamera;
        [SerializeField] private TMP_Text boss, lasers, status;
        [SerializeField] private GameObject rolePanel;

        private void LateUpdate()
        {
            Rect frame = stage.CameraArea;
            arenaCamera.orthographicSize = Mathf.Max(frame.height, frame.width / arenaCamera.aspect) * .5f;

            bool choosing = character.Phase == LabGamePhase.WaitingForStageSetup;
            if (rolePanel.activeSelf != choosing) rolePanel.SetActive(choosing);

            int activated = 0;
            byte buttons = stage.ActivatedButtons;
            for (int i = 0; i < 4; i++) activated += (buttons >> i) & 1;

            SetText(boss, $"BOSS  {LabRotationChamberStage.BossHealth - stage.Hits} / {LabRotationChamberStage.BossHealth}     SWITCHES  {activated} / 4");
            SetText(lasers, $"{stage.GetLaserStatus(false)}\n{stage.GetLaserStatus(true)}");
            SetText(status, character.Status);
        }

        private static void SetText(TMP_Text label, string value)
        {
            if (label && label.text != value) label.text = value;
        }
    }
}
