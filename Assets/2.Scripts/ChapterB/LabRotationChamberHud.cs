using UnityEngine;

namespace JumpJumpJumpJump.ChapterB
{
    public sealed class LabRotationChamberHud : MonoBehaviour
    {
        [SerializeField] private LabRotationChamberStage stage;
        [SerializeField] private LabCharacterNetworkController character;
        [SerializeField] private Camera arenaCamera;
        [SerializeField] private GameObject rolePanel;

        private void LateUpdate()
        {
            Rect frame = stage.CameraArea;
            arenaCamera.orthographicSize = Mathf.Max(frame.height, frame.width / arenaCamera.aspect) * .5f;

            bool choosing = character.Phase == LabGamePhase.WaitingForStageSetup;
            if (rolePanel.activeSelf != choosing) rolePanel.SetActive(choosing);
        }
    }
}
