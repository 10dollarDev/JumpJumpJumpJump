using JumpJumpJumpJump.Networking;
using UnityEngine;

namespace JumpJumpJumpJump.ChapterB
{
    public sealed class LabRoleHud : MonoBehaviour
    {
        [SerializeField] private LabRotationChamberStage stage;
        [SerializeField] private SharedCharacterNetworkController character;
        [SerializeField] private Camera arenaCamera;
        [SerializeField] private GameObject rolePanel;

        private void LateUpdate()
        {
            if (stage && arenaCamera)
            {
                Rect frame = stage.CameraArea;
                arenaCamera.orthographicSize = Mathf.Max(frame.height, frame.width / arenaCamera.aspect) * .5f;
            }

            bool choosing = character.Phase == SharedGamePhase.WaitingForStageSetup;
            if (rolePanel.activeSelf != choosing) rolePanel.SetActive(choosing);
        }
    }
}
